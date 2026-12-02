using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

// A Windows Forms timer normally receives low-priority WM_TIMER messages. Wake
// for the actual frame deadline, but keep all painting and events on the UI thread.
internal sealed class PetFrameTimer : System.Windows.Forms.Timer
{
    [DllImport("kernel32.dll", EntryPoint="CreateWaitableTimerExW")]
    private static extern SafeWaitHandle CreateTimer(IntPtr attributes, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period,
        IntPtr completion, IntPtr argument, bool resume);
    [DllImport("kernel32.dll")]
    private static extern bool CancelWaitableTimer(SafeWaitHandle timer);

    private sealed class FrameSignal : WaitHandle
    {
        internal FrameSignal(SafeWaitHandle handle) { SafeWaitHandle=handle; }
    }

    private FrameSignal signal;
    private RegisteredWaitHandle registration;
    private SynchronizationContext ui;
    private volatile bool active;
    private bool useFormsTimer;
    private int pending;

    public override bool Enabled
    {
        get { return active || base.Enabled; }
        set {
            if (value==Enabled) return;
            if (value && signal==null && !useFormsTimer) {
                const uint highResolution=2, access=0x00100002; // SYNCHRONIZE | TIMER_MODIFY_STATE
                var handle=CreateTimer(IntPtr.Zero,IntPtr.Zero,highResolution,access);
                if (handle.IsInvalid) { handle.Dispose();useFormsTimer=true; }
                else {
                    signal=new FrameSignal(handle);
                    ui=SynchronizationContext.Current as WindowsFormsSynchronizationContext ??
                        new WindowsFormsSynchronizationContext();
                    registration=ThreadPool.RegisterWaitForSingleObject(signal,Deadline,null,Timeout.Infinite,false);
                }
            }
            if (useFormsTimer) { base.Enabled=value;return; }
            active=value;
            if (value) Arm();
            else if(signal!=null) CancelWaitableTimer(signal.SafeWaitHandle);
        }
    }

    internal void SetInterval(int milliseconds)
    {
        if (milliseconds==Interval) return;
        Interval=milliseconds;
        if (active) Arm();
    }

    private void Arm()
    {
        long due=-10000L*Interval;
        if (SetWaitableTimer(signal.SafeWaitHandle,ref due,Interval,IntPtr.Zero,IntPtr.Zero,false)) return;
        active=false;
        CancelWaitableTimer(signal.SafeWaitHandle);
        useFormsTimer=true;
        base.Enabled=true;
    }

    private void Deadline(object state,bool timedOut)
    {
        // At most one frame can be queued or painting, even while the UI is busy.
        if (!active || Interlocked.CompareExchange(ref pending,1,0)!=0) return;
        try { ui.Post(Deliver,null); }
        catch (InvalidAsynchronousStateException) { Interlocked.Exchange(ref pending,0); }
        catch (InvalidOperationException) { Interlocked.Exchange(ref pending,0); }
    }

    private void Deliver(object state)
    {
        try { if (active) OnTick(EventArgs.Empty); }
        finally { Interlocked.Exchange(ref pending,0); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            Enabled=false;
            if (registration!=null) {registration.Unregister(null);registration=null;}
            if (signal!=null) {signal.Dispose();signal=null;}
        }
        base.Dispose(disposing);
    }
}
