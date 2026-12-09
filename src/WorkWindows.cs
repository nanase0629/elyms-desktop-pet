using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal sealed class WorkApp
{
    public IntPtr Handle;
    public uint ProcessId;
    public string Path;
    public string Label { get { return Path!=null && Path.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0 ? "Codex" : System.IO.Path.GetFileNameWithoutExtension(Path); } }
    public override string ToString() { return Label + "    ·    " + Path; }
}

internal sealed partial class WorkWindows
{
    private delegate bool EnumProc(IntPtr window, IntPtr arg);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int L,T,R,B; }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc call,IntPtr arg);
#if ELYMS_SYNTHETIC_FOREGROUND
    // Defined only by the offline fixture build. The getter stays zero outside the fixture.
    private static IntPtr GetForegroundWindow() { return WorkChecks.SyntheticForeground; }
#else
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
#endif
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] private static extern int GetWindowTextLengthW(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr h,StringBuilder text,int capacity);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint rights,bool inherit,uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h,int flags,StringBuilder path,ref int length);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out int value,int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out Rect value,int size);
    private readonly string file;
    private const string LocalLookMarker="# Elyms:local-auto-look";
    internal bool LocalAutoLook {get;private set;}
    private volatile HashSet<string> allowed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly uint OwnPid=(uint)Process.GetCurrentProcess().Id;
    private IntPtr cachedHwnd;
    private uint cachedPid;
    private string cachedPath;
    private long cacheTime;
    private readonly Stopwatch clock=Stopwatch.StartNew();

    internal WorkWindows() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ElymsFrame","apps.txt")) {}
    internal WorkWindows(string configPath)
    {
        file=configPath;
        try { if(File.Exists(file)) foreach(string line in File.ReadAllLines(file)){
            if(line==LocalLookMarker)LocalAutoLook=true;
            else if(Path.IsPathRooted(line))allowed.Add(line);
        } }
        catch(IOException){} catch(UnauthorizedAccessException){}
    }
    internal int Count { get { return allowed.Count; } }
    internal IEnumerable<string> AllowedPaths { get { return allowed.ToArray(); } }
    internal string MemoryFile {get{return Path.Combine(Path.GetDirectoryName(file),"companion-memory-v1.bin");}}
    internal bool TryMemoryTitle(WorkApp app,out string title)
    {
        title=null;
        if(!CaptureTarget(app)) return false;
        var text=new StringBuilder(512);
        GetWindowTextW(app.Handle,text,text.Capacity);
        if(!CaptureTarget(app)) return false;
        title=text.ToString();return true;
    }
    private static string Exe(uint pid)
    {
        if(pid==0 || pid==OwnPid) return null;
        IntPtr p=OpenProcess(0x1000,false,pid);
        if(p==IntPtr.Zero) return null;
        try {
            int n=4096; StringBuilder b=new StringBuilder(n);
            if(!QueryFullProcessImageName(p,0,b,ref n)) return null;
            string path=b.ToString();
            // A single ApplicationFrameHost path can own windows from unrelated Store apps.
            return String.Equals(Path.GetFileName(path),"ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase)?null:path;
        }
        finally { CloseHandle(p); }
    }

    internal bool TryForeground(out WorkApp app,out Rectangle bounds,out float scale)
    {
        app=null; bounds=Rectangle.Empty; scale=1;
        if(allowed.Count==0) return false;
        IntPtr h=GetForegroundWindow();
        uint pid; GetWindowThreadProcessId(h,out pid);
        if(h==IntPtr.Zero || pid==OwnPid || IsIconic(h) || !IsWindowVisible(h) || (GetWindowLong(h,-20)&0x80)!=0) return false;
        if(h!=cachedHwnd || pid!=cachedPid || clock.ElapsedMilliseconds-cacheTime>5000)
        {
            cachedPath=Exe(pid); cachedHwnd=h; cachedPid=pid; cacheTime=clock.ElapsedMilliseconds;
        }
        if(cachedPath==null || !allowed.Contains(cachedPath)) return false;
        int cloaked; Rect r;
        if(DwmGetWindowAttribute(h,14,out cloaked,4)!=0 || cloaked!=0 || DwmGetWindowAttribute(h,9,out r,16)!=0) return false;
        uint dpi=GetDpiForWindow(h);
        if(dpi==0 || r.R-r.L<160 || r.B-r.T<120) return false;
        scale=dpi/96f; bounds=Rectangle.FromLTRB(r.L,r.T,r.R,r.B); app=new WorkApp{Handle=h,Path=cachedPath};
        return true;
    }
    internal bool IsAllowedNow(WorkApp expected)
    {
        return CaptureTarget(expected);
    }
    internal static bool PetHasFocus(){
        uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);return pid==OwnPid;
    }
    internal static bool LayoutTarget(WorkApp expected)
    {
        if(expected==null || !IsWindowVisible(expected.Handle) || IsIconic(expected.Handle))return false;
        uint pid;GetWindowThreadProcessId(expected.Handle,out pid);
        int style=GetWindowLong(expected.Handle,-16),cloaked;
        return pid==expected.ProcessId && (style&0x40000)!=0 && (style&0x40000000)==0 &&
            (GetWindowLong(expected.Handle,-20)&0x80)==0 &&
            (DwmGetWindowAttribute(expected.Handle,14,out cloaked,4)!=0 || cloaked==0) &&
            String.Equals(Exe(pid),expected.Path,StringComparison.OrdinalIgnoreCase);
    }
    internal List<WorkApp> LayoutChoices()
    {
        var choices=new List<WorkApp>();
        EnumWindows(delegate(IntPtr h,IntPtr unused) {
            if(!IsWindowVisible(h) || IsIconic(h) || (GetWindowLong(h,-16)&0x40000)==0)return true;
            uint pid;GetWindowThreadProcessId(h,out pid);
            string path=Exe(pid);
            if(path!=null) {
                var app=new WorkApp{Handle=h,Path=path,ProcessId=pid};
                if(LayoutTarget(app))choices.Add(app);
            }
            return true;
        },IntPtr.Zero);
        return choices;
    }
    internal string LayoutLabel(WorkApp app)
    {
        if(allowed.Contains(app.Path) && LayoutTarget(app)) {
            var title=new StringBuilder(100);GetWindowTextW(app.Handle,title,title.Capacity);
            if(title.Length>0)return app.Label+"   ·   "+title;
        }
        Rect r;
        if(GetWindowRect(app.Handle,out r))
            return app.Label+"   ·   "+(r.R-r.L)+" × "+(r.B-r.T)+"   ("+r.L+", "+r.T+")";
        return app.Label;
    }
    private static List<string> OpenApps()
    {
        HashSet<string> paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        EnumWindows(delegate(IntPtr h,IntPtr arg) {
            if(!IsWindowVisible(h) || GetWindowTextLengthW(h)==0 || (GetWindowLong(h,-20)&0x80)!=0) return true;
            uint pid; GetWindowThreadProcessId(h,out pid);
            string path=Exe(pid);
            if(!String.IsNullOrEmpty(path)) paths.Add(path);
            return true;
        },IntPtr.Zero);
        return paths.ToList();
    }
    internal bool Choose(IWin32Window owner,string destination,ref bool automatic,bool localMode=false)
    {
        using(Form form=new Form {Text="允许曳尔沐观察的应用",ClientSize=new Size(615,462),StartPosition=FormStartPosition.CenterScreen,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi})
        using(Font font=new Font("Microsoft YaHei UI",9))
        {
            form.Font=font;
            Label help=new Label {Text="勾选的应用可用于看屏和活动手记。手记在本机记录前台应用、短标题和时段；「看一眼」或主动看屏会把对应窗口画面发给模型。取消勾选会移除该应用的手记。",Dock=DockStyle.Top,Height=67,Padding=new Padding(18,10,18,2),ForeColor=PetDialogTheme.Muted};
            CheckedListBox list=new CheckedListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true,CheckOnClick=true,IntegralHeight=false};
            foreach(string path in OpenApps().Concat(allowed).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p=>Path.GetFileName(p)))
                list.Items.Add(new WorkApp{Path=path},allowed.Contains(path));
            FlowLayoutPanel bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=49,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(5)};
            Button save=new PetDialogButton{Tone=PetButtonTone.Primary,Text="保存",DialogResult=DialogResult.OK,Width=85},cancel=new PetDialogButton{Text="取消",DialogResult=DialogResult.Cancel,Width=85};
            bar.Controls.Add(save); bar.Controls.Add(cancel);
            CheckBox periodic=new CheckBox{Dock=DockStyle.Bottom,Height=42,Padding=new Padding(12,0,0,0),
                Text=String.IsNullOrEmpty(destination)?"主动看屏需要支持图片的模型":localMode?"本地主动看屏 · 记住开关，画面有变化时约 45–65 秒可看一次":"本次运行主动看屏，至少间隔 "+PetBudget.AutomaticInterval.TotalMinutes+" 分钟，发给 "+destination,
                Enabled=!String.IsNullOrEmpty(destination),Checked=automatic && !String.IsNullOrEmpty(destination)};
            var listFrame=new Panel{Dock=DockStyle.Fill,Padding=new Padding(18,6,18,6),BackColor=PetDialogTheme.Surface};listFrame.Controls.Add(list);
            form.Controls.Add(listFrame); form.Controls.Add(help); form.Controls.Add(periodic); form.Controls.Add(bar); form.CancelButton=cancel; form.AcceptButton=save;
            PetDialogTheme.AddHeading(form,"允许的应用","\uE72E");PetDialogTheme.Apply(form);
            if(form.ShowDialog(owner)!=DialogResult.OK) return false;
            string[] names=list.CheckedItems.Cast<WorkApp>().Select(a=>a.Path).ToArray();
            automatic=periodic.Checked && names.Length>0;
            SaveList(names,names.Length>0 && (localMode?automatic:LocalAutoLook));
            return true;
        }
    }
    internal void RememberLocalLook(bool enabled)
    {
        if(enabled && Count==0)throw new IOException("请先选择允许观察的应用。");
        if(enabled!=LocalAutoLook)SaveList(allowed.ToArray(),enabled);
    }
    private void SaveList(string[] names,bool localAutoLook)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,localAutoLook?names.Concat(new[]{LocalLookMarker}):names,new UTF8Encoding(false));
            if(File.Exists(file))File.Replace(tmp,file,null,true);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        allowed=new HashSet<string>(names,StringComparer.OrdinalIgnoreCase);LocalAutoLook=localAutoLook;
    }
    private bool CaptureTarget(WorkApp app)
    {
        if(app==null || !allowed.Contains(app.Path) || app.Handle==IntPtr.Zero ||
           GetForegroundWindow()!=app.Handle || !IsWindowVisible(app.Handle) ||
           IsIconic(app.Handle) || (GetWindowLong(app.Handle,-20)&0x80)!=0) return false;
        uint pid;
        GetWindowThreadProcessId(app.Handle,out pid);
        int cloaked;
        return DwmGetWindowAttribute(app.Handle,14,out cloaked,4)==0 && cloaked==0 &&
            String.Equals(Exe(pid),app.Path,StringComparison.OrdinalIgnoreCase);
    }
    // Capture only the named HWND's own surface. Desktop pixels are never a fallback.
    internal byte[] Capture(WorkApp app,out byte[] signature)
    {
        signature=null;
        if(!CaptureTarget(app)) return null;
        Rect r; if(!GetWindowRect(app.Handle,out r)) return null;
        int width=r.R-r.L,height=r.B-r.T;
        if(width<80 || height<70 || width>16384 || height>16384 || (long)width*height>36000000) return null;
        using(Bitmap full=new Bitmap(width,height,PixelFormat.Format24bppRgb))
        {
            using(Graphics g=Graphics.FromImage(full)) {
                IntPtr dc=g.GetHdc(); bool success;
                try { success=PrintWindow(app.Handle,dc,2); } finally { g.ReleaseHdc(dc); }
                if(!success || !CaptureTarget(app)) return null;
            }
            int min=255,max=0; byte[] key=new byte[32*24];
            for(int y=0;y<24;y++) for(int x=0;x<32;x++) {
                Color c=full.GetPixel((2*x+1)*width/64,(2*y+1)*height/48);
                byte gray=(byte)((3*c.R+6*c.G+c.B)/10); key[32*y+x]=gray;
                min=Math.Min(min,gray); max=Math.Max(max,gray);
            }
            if(max-min<9) return null;
            double factor=Math.Min(1,1280.0/Math.Max(width,height));
            using(Bitmap small=new Bitmap(Math.Max(1,(int)(width*factor)),Math.Max(1,(int)(height*factor))))
            using(Graphics g=Graphics.FromImage(small))
            using(MemoryStream output=new MemoryStream())
            {
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(full,new Rectangle(0,0,small.Width,small.Height),new Rectangle(0,0,width,height),GraphicsUnit.Pixel);
                small.Save(output,ImageFormat.Jpeg);
                if(!CaptureTarget(app)) return null;
                signature=key; return output.ToArray();
            }
        }
    }
    internal static bool Changed(byte[] previous,byte[] current)
    {
        if(previous==null || current==null || previous.Length!=current.Length) return true;
        int changed=0;
        for(int i=0;i<current.Length;i++) if(Math.Abs(previous[i]-current[i])>13) changed++;
        return changed>=12;
    }
}
