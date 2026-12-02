using System;
using System.Runtime.InteropServices;

// MMDevice and endpointvolume.h. Unused methods are retained in COM vtable order.
internal static class DesktopAudio
{
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class Enumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices {
        void EnumAudioEndpoints(int flow,int state,out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice {
        void Activate(ref Guid iid,int context,IntPtr args,[MarshalAs(UnmanagedType.Interface)] out IVolume volume);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVolume {
        void RegisterControlChangeNotify(IntPtr cb);
        void UnregisterControlChangeNotify(IntPtr cb);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float db,IntPtr origin);
        void SetMasterVolumeLevelScalar(float level,IntPtr origin);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel,float db,IntPtr origin);
        void SetChannelVolumeLevelScalar(uint channel,float level,IntPtr origin);
        void GetChannelVolumeLevel(uint channel,out float db);
        void GetChannelVolumeLevelScalar(uint channel,out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted,IntPtr origin);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }

    internal static string Apply(DesktopCommand command,int percent)
    {
        IDevices devices=null;IDevice device=null;IVolume volume=null;
        try {
            devices=(IDevices)new Enumerator();
            devices.GetDefaultAudioEndpoint(0,1,out device); // render, multimedia
            Guid iid=typeof(IVolume).GUID;
            device.Activate(ref iid,23,IntPtr.Zero,out volume);
            float level;volume.GetMasterVolumeLevelScalar(out level);
            if(command==DesktopCommand.Louder || command==DesktopCommand.Quieter || command==DesktopCommand.SetVolume) {
                float newLevel=percent/100f;
                if(command==DesktopCommand.Louder)newLevel=Math.Min(1,level+.1f);
                if(command==DesktopCommand.Quieter)newLevel=Math.Max(0,level-.1f);
                volume.SetMasterVolumeLevelScalar(newLevel,IntPtr.Zero);
            } else if(command==DesktopCommand.Mute || command==DesktopCommand.Unmute)
                volume.SetMute(command==DesktopCommand.Mute,IntPtr.Zero);
            bool muted;volume.GetMute(out muted);volume.GetMasterVolumeLevelScalar(out level);
            return "系统音量是 "+Math.Round(100*level)+"%"+(muted?"，当前已静音。":"，当前已启用声音。");
        } catch(COMException) {return "我没能连接到 Windows 当前的播放设备。";}
        finally {
            if(volume!=null)Marshal.ReleaseComObject(volume);
            if(device!=null)Marshal.ReleaseComObject(device);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
    }
}
