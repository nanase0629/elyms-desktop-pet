using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Keyboard packets expose only the make/break flag to animation code.
// Character codes and scan codes have no fields here and are never decoded.
internal sealed class PetDeskInput : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Device {internal ushort Page,Usage; internal uint Flags; internal IntPtr Target;}
    [StructLayout(LayoutKind.Sequential)]
    private struct Header {internal uint Type,Size; internal IntPtr Device,Param;}
    [StructLayout(LayoutKind.Explicit,Size=24)]
    private struct Mouse {
        [FieldOffset(0)] internal ushort MotionFlags;
        [FieldOffset(4)] internal ushort Buttons;
        [FieldOffset(6)] internal short Wheel;
        [FieldOffset(12)] internal int X;
        [FieldOffset(16)] internal int Y;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MousePacket {internal Header Header; internal Mouse Mouse;}
    [StructLayout(LayoutKind.Explicit,Size=24)]
    private struct KeyTransition {[FieldOffset(2)] internal ushort Flags;}
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardPacket {internal Header Header; internal KeyTransition Transition;}
    [DllImport("user32.dll",SetLastError=true)]
    private static extern bool RegisterRawInputDevices([In] Device[] devices,uint count,uint size);
    [DllImport("user32.dll",EntryPoint="GetRawInputData")]
    private static extern uint ReadHeader(IntPtr input,uint command,out Header header,ref uint size,uint headerSize);
    [DllImport("user32.dll",EntryPoint="GetRawInputData")]
    private static extern uint ReadMouse(IntPtr input,uint command,out MousePacket packet,ref uint size,uint headerSize);
    [DllImport("user32.dll",EntryPoint="GetRawInputData")]
    private static extern uint ReadKeyboard(IntPtr input,uint command,out KeyboardPacket packet,ref uint size,uint headerSize);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    private static readonly uint HeaderBytes=(uint)Marshal.SizeOf(typeof(Header)),MouseBytes=(uint)Marshal.SizeOf(typeof(MousePacket));
    private static readonly uint KeyboardBytes=(uint)Marshal.SizeOf(typeof(KeyboardPacket));
    private readonly Stopwatch clock;
    internal readonly PetDeskMotion Motion=new PetDeskMotion();
    internal bool Enabled {get;private set;}
    internal PetDeskInput(Stopwatch clock){this.clock=clock;}

    internal bool Enable(bool value)
    {
        if(value==Enabled)return true;
        if(value && Handle==IntPtr.Zero)CreateHandle(new CreateParams{Parent=new IntPtr(-3),Caption="Elyms input desk"});
        uint flags=value?0x100u:1u;  // INPUTSINK or REMOVE; legacy input is always delivered normally.
        IntPtr target=value?Handle:IntPtr.Zero;
        var devices=new[]{new Device{Page=1,Usage=6,Flags=flags,Target=target},new Device{Page=1,Usage=2,Flags=flags,Target=target}};
        bool ok=RegisterRawInputDevices(devices,2,(uint)Marshal.SizeOf(typeof(Device)));
        Enabled=value && ok;
        Motion.Reset();
        if(!Enabled && Handle!=IntPtr.Zero)DestroyHandle();
        return ok;
    }

    private static bool Down(Keys key){return GetAsyncKeyState((int)key)<0;}
    // These seven controls correspond to the seven painted caps on her pad.
    // All other keys share a single anonymous tapping gesture.
    private static int PadMask()
    {
        int mask=0;
        if(Down(Keys.ShiftKey))mask|=1;
        if(Down(Keys.W)||Down(Keys.Up))mask|=2;
        if(Down(Keys.ControlKey))mask|=4;
        if(Down(Keys.A)||Down(Keys.Left))mask|=8;
        if(Down(Keys.S)||Down(Keys.Down))mask|=16;
        if(Down(Keys.D)||Down(Keys.Right))mask|=32;
        if(Down(Keys.Space))mask|=64;
        return mask;
    }
    internal void Advance(long now){
        Motion.SyncHeld(now,PadMask());
        Motion.Advance(now);
    }

    protected override void WndProc(ref Message message)
    {
        if(Enabled && message.Msg==0xff) {
            uint bytes=HeaderBytes; Header header;
            if(ReadHeader(message.LParam,0x10000005,out header,ref bytes,HeaderBytes)==HeaderBytes) {
                long now=clock.ElapsedMilliseconds;
                if(header.Type==1){
                    KeyboardPacket packet;bytes=KeyboardBytes;
                    uint copied=ReadKeyboard(message.LParam,0x10000003,out packet,ref bytes,HeaderBytes);
                    if(copied>=HeaderBytes+16 && copied<=KeyboardBytes){
                        int held=PadMask();
                        if((packet.Transition.Flags&1)==0)Motion.Keyboard(now,held);
                        else Motion.SyncHeld(now,held);
                    }
                }
                else if(header.Type==0) {
                    MousePacket packet;bytes=MouseBytes;
                    if(ReadMouse(message.LParam,0x10000003,out packet,ref bytes,HeaderBytes)==MouseBytes) {
                        var m=packet.Mouse;
                        Motion.Mouse(now,m.X,m.Y,(m.MotionFlags&1)!=0,m.Buttons,m.Wheel);
                    }
                }
            }
        }
        base.WndProc(ref message);
    }
    public void Dispose(){Enable(false);if(Handle!=IntPtr.Zero)DestroyHandle();}
}

internal sealed class PetDeskMotion
{
    internal static int ActionId {get{return PetActions.All.Length+3;}}
    internal bool Moving(long now){return gazeSettling || now-lastTap<550 || now-lastMouse<2200 || now-lastWheel<220 || now-lastLeft<200 || now-lastRight<200;}
    private long lastTap,lastMouse,lastWheel,lastLeft,lastRight,lastStep;
    private int mask,handKey,sequence,wheelSign;
    private float aimX,aimY,mouseVX,mouseVY,keyVX,keyVY;
    private bool left,right,anonymousTap;
    internal float MouseX,MouseY,KeyX,KeyY,Pressure;
    internal int LitKeys {get;private set;}
    internal float LeftClick,RightClick,Scroll;
    internal float EyeX,EyeY,HeadX,HeadY;
    private bool gazeSettling;
    private long lastLook;
    private static readonly int[] TapOrder={3,1,5,4};
    internal PetDeskMotion(){Reset();}
    internal void Reset(){
        lastTap=lastMouse=lastWheel=lastLeft=lastRight=-10000;lastStep=-1;
        mask=sequence=LitKeys=0;handKey=1;left=right=anonymousTap=false;wheelSign=0;
        keyVX=keyVY=mouseVX=mouseVY=0;
        MouseX=MouseY=KeyX=KeyY=Pressure=aimX=aimY=LeftClick=RightClick=Scroll=0;
        EyeX=EyeY=HeadX=HeadY=0;lastLook=-1;gazeSettling=false;
    }
    private static float Ramp(float from,float to,float value){
        float t=Math.Max(0,Math.Min(1,(value-from)/(to-from)));
        return t*t*(3-2*t);
    }
    internal void LookAt(Point pointer,Rectangle pet,Rectangle monitor,long now){
        if(pet.Width<=0 || pet.Height<=0 || monitor.Width<=0 || monitor.Height<=0)return;
        var art=PetDeskArt.ArtworkBounds(pet.Size);
        int x=Math.Max(monitor.Left,Math.Min(monitor.Right-1,pointer.X));
        int y=Math.Max(monitor.Top,Math.Min(monitor.Bottom-1,pointer.Y));
        float dx=x-(pet.Left+art.X+art.Width*648/1254),dy=y-(pet.Top+art.Y+art.Height*534/1254);
        float distance=(float)Math.Sqrt(dx*dx+dy*dy),norm=Math.Max(1,distance);
        float eyes=Ramp(.07f*art.Width,.83f*art.Width,distance);
        float screen=Math.Min(monitor.Width,monitor.Height);
        float edge=Math.Min(Math.Min(x-monitor.Left,monitor.Right-1-x),Math.Min(y-monitor.Top,monitor.Bottom-1-y));
        float start=Math.Max(.68f*art.Width,.12f*screen);
        float end=Math.Max(start+.8f*art.Width,.54f*screen);
        float head=Ramp(start,end-.16f*(end-start)*(1-Ramp(0,.10f*screen,edge)),distance);
        long dt=lastLook<0?16:Math.Max(0,Math.Min(120,now-lastLook));lastLook=now;
        float eyeStep=(float)(1-Math.Exp(-dt/72.0)),headStep=(float)(1-Math.Exp(-dt/230.0));
        gazeSettling=false;
        Track(ref EyeX,eyes*dx/norm,eyeStep);Track(ref EyeY,eyes*dy/norm,eyeStep);
        Track(ref HeadX,head*dx/norm,headStep);Track(ref HeadY,head*dy/norm,headStep);
    }
    private void Track(ref float value,float target,float step){
        value+=(target-value)*step;
        if(Math.Abs(target-value)<.002f)value=target;
        else gazeSettling=true;
    }
    internal void SyncHeld(long now,int current){
        if(mask!=current)Keyboard(now,current);
    }
    internal void Keyboard(long now,int current){
        int pressed=current&~mask,previous=mask;mask=current;
        if(pressed!=0){
            for(int i=0;i<7;i++)if((pressed&(1<<i))!=0)handKey=i;
        } else if(previous!=current){
            if(current!=0 && (current&(1<<handKey))==0)
                for(int i=0;i<7;i++)if((current&(1<<i))!=0)handKey=i;
            return;
        } else if(now-lastTap<100)return;
        else if(current==0){handKey=TapOrder[sequence];sequence=(sequence+1)%TapOrder.Length;}
        anonymousTap=current==0;
        lastTap=now;
    }
    internal void Mouse(long now,int x,int y,bool absolute,ushort buttons,short wheel){
        if(absolute || x!=0 || y!=0){
            aimX=Clamp(absolute?2*x/65535f-1:aimX+x*.0026f);
            aimY=Clamp(absolute?2*y/65535f-1:aimY+y*.0035f);
            lastMouse=now;
        }
        if((buttons&1)!=0){left=true;lastLeft=now;} if((buttons&2)!=0)left=false;
        if((buttons&4)!=0){right=true;lastRight=now;} if((buttons&8)!=0)right=false;
        if((buttons&0xc00)!=0 && wheel!=0){wheelSign=Math.Sign(wheel);lastWheel=now;}
    }
    private static float Clamp(float x){return Math.Max(-1,Math.Min(1,x));}
    private static float Fade(long age,int ms){return Math.Max(0,1-age/(float)ms);}
    // A critically damped follower retains velocity across a reversal and
    // settles monotonically on a held target, independent of render cadence.
    private static void Follow(ref float value,ref float velocity,float target,long dt,float tau,float decay){
        float offset=value-target,rate=velocity+offset/tau;
        value=target+(offset+rate*dt)*decay;
        velocity=(velocity-rate*dt/tau)*decay;
    }
    internal void Advance(long now){
        long dt=lastStep<0?16:Math.Max(0,Math.Min(120,now-lastStep));lastStep=now;
        const float mouseTime=64,keyTime=96;
        float mouseDecay=(float)Math.Exp(-dt/mouseTime),keyDecay=(float)Math.Exp(-dt/keyTime);
        float press=(float)(1-Math.Exp(-dt/19.0));
        if(now-lastMouse>650){float relax=(float)Math.Exp(-dt/420.0);aimX*=relax;aimY*=relax;}
        Follow(ref MouseX,ref mouseVX,aimX,dt,mouseTime,mouseDecay);
        Follow(ref MouseY,ref mouseVY,aimY,dt,mouseTime,mouseDecay);
        float flash=Fade(now-lastTap,150);
        LitKeys=mask | (flash>0?1<<handKey:0);
        bool striking=mask!=0 || now-lastTap<85;
        Pressure+=((mask!=0?1:flash)-Pressure)*press;
        var contact=striking?PetDeskKeys.Centers[handKey]:PetDeskKeys.Rest;
        // Unmapped typing is a light rhythm near the resting fingers.
        // Only an actual mapped key asks the wrist to reach across the pad.
        float reach=anonymousTap?.14f:1;
        Follow(ref KeyX,ref keyVX,(contact.X-PetDeskKeys.Rest.X)*reach,dt,keyTime,keyDecay);
        Follow(ref KeyY,ref keyVY,(contact.Y-PetDeskKeys.Rest.Y)*reach,dt,keyTime,keyDecay);
        LeftClick=left?1:Fade(now-lastLeft,145);RightClick=right?1:Fade(now-lastRight,145);
        Scroll=wheelSign*Fade(now-lastWheel,165);
    }
}
