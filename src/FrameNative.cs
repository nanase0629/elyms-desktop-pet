using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed class PetGesture
{
    public bool Held { get; private set; }
    public bool Dragging { get; private set; }
    private Point anchor, start;
    private Size threshold;

    public void Begin(Point pointer, Point window, Size dragDistance)
    {
        anchor = pointer;
        start = window;
        threshold = dragDistance;
        Held = true;
        Dragging = false;
    }

    public bool Update(Point pointer, out Point position)
    {
        int dx = pointer.X - anchor.X, dy = pointer.Y - anchor.Y;
        position = new Point(start.X + dx, start.Y + dy);
        if (Held && (Math.Abs(dx) >= threshold.Width || Math.Abs(dy) >= threshold.Height)) Dragging = true;
        return Held && Dragging;
    }

    public void Reset() { Held = false; Dragging = false; }
}

internal sealed class LayerWindow : NativeWindow, IDisposable
{
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
    private const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4;
    private const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80;
    private const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3;
    private const uint KeepGeometryAndFocus = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE;
    private static readonly IntPtr Topmost = new IntPtr(-1), NotTopmost = new IntPtr(-2);
    private readonly bool isPet;
    private readonly bool acceptsInput;
    private bool interactive;
    private readonly PetGesture gesture = new PetGesture();
    private IntPtr pressForeground, interactionHost;
    private int pressId = -1; // Zero is the legacy mouse fallback; pointer IDs are positive.
    private static bool triedPointer;
    public bool PointerHeld { get { return gesture.Held; } }
    public event Action<Point> DragMoved, DragFinished;
    public event Action Clicked, DragCancelled;
    internal event Action<Point> Tapped;
    internal Func<Point,bool> HitAt;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint headerSize;
        public int width, height;
        public ushort planes, bitsPerPixel;
        public uint compression, imageSize;
        public int pixelsPerMeterX, pixelsPerMeterY;
        public uint colorsUsed, colorsImportant, firstColor;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction
    {
        public byte operation, flags, opacity, alphaFormat;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr device);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr device, ref BitmapInfo info,
        uint usage, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr device, IntPtr obj);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr device);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref Point position,
        ref Size size, IntPtr source, ref Point origin, uint key, ref BlendFunction blend, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int mode);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool EnableMouseInPointer(bool enabled);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr GetCapture();
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point,uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attribute, out int value, int size);

    public LayerWindow(string name = "Elyms frame") : this(name,IntPtr.Zero) {}
    internal LayerWindow(string name,IntPtr owner) : this(name,owner,false) {}
    internal LayerWindow(string name,IntPtr owner,bool buttonLayer)
    {
        isPet = name == "Elyms pet";
        acceptsInput=isPet || buttonLayer;
        CreateHandle(new CreateParams
        {
            Caption = name, Parent = owner,
            Style = WS_POPUP,
            ExStyle = WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_LAYERED,
            Width = 1, Height = 1
        });
    }

    public IntPtr NativeHandle { get { return Handle; } }
    public bool Visible { get { return Handle != IntPtr.Zero && IsWindowVisible(Handle); } }

    // Uploads and positions the surface. Raise() makes a new or hidden window visible.
    public void Put(Bitmap pixels, int x, int y, byte opacity = 255)
    {
        PutClipped(pixels,x,y,opacity,Int32.MaxValue);
    }
    internal void PutClipped(Bitmap pixels,int x,int y,byte opacity,int maxHeight)
    {
        if (pixels == null) throw new ArgumentNullException("pixels");
        if (Handle == IntPtr.Zero) throw new ObjectDisposedException("LayerWindow");
        int height=Math.Min(pixels.Height,Math.Max(1,maxHeight));

        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) throw new Win32Exception();
        IntPtr dib = IntPtr.Zero;
        IntPtr original = IntPtr.Zero;
        try
        {
            BitmapInfo info = new BitmapInfo { headerSize = 40, width = pixels.Width,
                height = -height, planes = 1, bitsPerPixel = 32 };
            IntPtr data;
            dib = CreateDIBSection(dc, ref info, 0, out data, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero || data == IntPtr.Zero) throw new Win32Exception();

            // GDI+ writes a top-down, premultiplied BGRA image directly into the DIB.
            using (Bitmap surface = new Bitmap(pixels.Width, height, checked(pixels.Width * 4),
                PixelFormat.Format32bppPArgb, data))
            using (Graphics graphics = Graphics.FromImage(surface))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.DrawImage(pixels, new Rectangle(0,0,pixels.Width,height), 0, 0,
                    pixels.Width, height, GraphicsUnit.Pixel);
                graphics.Flush(FlushIntention.Sync);
            }

            original = SelectObject(dc, dib);
            if (original == IntPtr.Zero || original == new IntPtr(-1)) throw new Win32Exception();
            Point position = new Point(x, y), origin = Point.Empty;
            Size size = new Size(pixels.Width,height);
            BlendFunction blend = new BlendFunction { opacity = opacity, alphaFormat = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref position, ref size, dc,
                ref origin, 0, ref blend, 2)) throw new Win32Exception();
        }
        finally
        {
            if (original != IntPtr.Zero && original != new IntPtr(-1)) SelectObject(dc, original);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
        }
    }

    public void Move(int x, int y)
    {
        if (!SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER))
            throw new Win32Exception();
    }

    public void Raise()
    {
        if (!SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, KeepGeometryAndFocus | SWP_SHOWWINDOW))
            throw new Win32Exception();
    }

    private static bool IsTopmost(IntPtr hwnd) { return (GetWindowLong(hwnd, -20) & 8) != 0; }

    public static float DisplayScale(Rectangle workingArea)
    {
        Point center = new Point(workingArea.Left + workingArea.Width / 2, workingArea.Top + workingArea.Height / 2);
        uint x,y;
        return GetDpiForMonitor(MonitorFromPoint(center,2),0,out x,out y)==0 && x>=48 && x<=960 ? x/96f : 1f;
    }

    // Standalone companion windows belong to the interactive desktop. Border and
    // pattern windows still use the foreground-verified RaiseAbove path below.
    public void ShowOnDesktop()
    {
        if(Visible && IsTopmost(Handle)) {
            IntPtr foreground=GetAncestor(GetForegroundWindow(),2);
            uint pid;
            if(foreground==IntPtr.Zero || foreground==Handle || !IsTopmost(foreground) ||
                GetWindowThreadProcessId(foreground,out pid)==0 || pid==GetCurrentProcessId() ||
                !NeedsRaiseAbove(foreground)) return;
        }
        if(!SetWindowPos(Handle,Topmost,0,0,0,0,KeepGeometryAndFocus|SWP_SHOWWINDOW))
            throw new Win32Exception();
    }

    private static bool IsCurrentForeground(IntPtr target)
    {
        return target != IntPtr.Zero && GetAncestor(GetForegroundWindow(), 2) == target;
    }
    private IntPtr lastBar;
    private long nextBarOrderCheck;
    internal void KeepAboveTaskbar(IntPtr bar,long now)
    {
        if(bar==lastBar && now<nextBarOrderCheck)return;
        lastBar=bar;nextBarOrderCheck=now+100;
        if(!IsWindowVisible(bar) || !IsTopmost(bar))return;
        // Explorer can raise the bar while the editor still owns keyboard focus.
        // Insert immediately above that shell window, preserving higher menus and flyouts.
        for(IntPtr h=GetWindow(Handle,GW_HWNDPREV);h!=IntPtr.Zero;h=GetWindow(h,GW_HWNDPREV)) {
            if(h!=bar)continue;
            IntPtr before=GetWindow(bar,GW_HWNDPREV);
            if(before==Handle)return;
            if(before==IntPtr.Zero || !IsTopmost(before))before=Topmost;
            SetWindowPos(Handle,before,0,0,0,0,KeepGeometryAndFocus);
            return;
        }
    }

    // The target comes from TargetWindow.Current. A short two-way walk normally
    // finds our layer adjacent to it without traversing the entire desktop.
    public bool NeedsRaiseAbove(IntPtr target)
    {
        if (Handle == IntPtr.Zero || !IsCurrentForeground(target)) return false;
        if (!Visible || IsTopmost(Handle) != IsTopmost(target)) return true;
        IntPtr higher = target, lower = target;
        for (int step = 0; step < 128 && (higher != IntPtr.Zero || lower != IntPtr.Zero); step++)
        {
            if (higher != IntPtr.Zero) higher = GetWindow(higher, GW_HWNDPREV);
            if (higher == Handle) return false;
            if (lower != IntPtr.Zero) lower = GetWindow(lower, GW_HWNDNEXT);
            if (lower == Handle) return true;
        }
        // The windows may have moved during the walk. Leave their order alone.
        return false;
    }

    public void RaiseAbove(IntPtr target)
    {
        if (!IsCurrentForeground(target)) { Hide(); return; }
        if (isPet) interactionHost = target;
        bool targetTopmost = IsTopmost(target);
        if (IsTopmost(Handle) != targetTopmost)
        {
            if (!SetWindowPos(Handle, targetTopmost ? Topmost : NotTopmost,
                0, 0, 0, 0, KeepGeometryAndFocus)) throw new Win32Exception();
        }
        if (!IsCurrentForeground(target)) { Hide(); return; }

        IntPtr preceding = GetWindow(target, GW_HWNDPREV);
        uint flags = KeepGeometryAndFocus | SWP_SHOWWINDOW;
        if (preceding == Handle)
            flags |= SWP_NOZORDER;
        else if (preceding == IntPtr.Zero || IsTopmost(preceding) != targetTopmost)
            preceding = targetTopmost ? Topmost : IntPtr.Zero;
        // In particular, retain any menus or utility windows already above the target.
        if (!SetWindowPos(Handle, preceding, 0, 0, 0, 0, flags))
        {
            int error = Marshal.GetLastWin32Error();
            if (error == 1400) { Hide(); return; } // A window in the order just closed.
            throw new Win32Exception(error);
        }
    }

    public void Hide()
    {
        CancelPress();
        interactionHost = IntPtr.Zero;
        if (Handle == IntPtr.Zero) return;
        if (IsTopmost(Handle))
        {
            if (!SetWindowPos(Handle, NotTopmost, 0, 0, 0, 0, KeepGeometryAndFocus | SWP_HIDEWINDOW))
                throw new Win32Exception();
        }
        else if (Visible) ShowWindow(Handle, 0);
    }
    public void Dispose() { CancelPress(); if (Handle != IntPtr.Zero) DestroyHandle(); }

    public void SetInteractive(bool enabled)
    {
        if (interactive == enabled) return;
        if (!acceptsInput) throw new InvalidOperationException("This overlay is click-through.");
        if (!triedPointer && enabled)
        {
            triedPointer = true;
            // WM_POINTER implicitly captures just the initiating contact, even over
            // transparent pixels. Other helper windows still use WinForms defaults.
            EnableMouseInPointer(true);
        }
        bool resetContact = gesture.Held && Visible;
        CancelPress();
        if (resetContact) ShowWindow(Handle, 0);
        int style = GetWindowLong(Handle, -20);
        int updated = enabled ? style & ~WS_EX_TRANSPARENT : style | WS_EX_TRANSPARENT;
        if (SetWindowLong(Handle, -20, updated) == 0) throw new Win32Exception();
        interactive = enabled;
        uint flags = KeepGeometryAndFocus | SWP_NOZORDER | 0x20; // SWP_FRAMECHANGED
        if (resetContact) flags |= SWP_SHOWWINDOW;
        if (!SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, flags)) throw new Win32Exception();
    }

    private static Point MessagePoint(IntPtr packed)
    {
        int bits = unchecked((int)packed.ToInt64());
        return new Point(unchecked((short)bits), unchecked((short)(bits >> 16)));
    }

    private void Press(Point pointer, int id)
    {
        if (gesture.Held) return;
        Point origin = Point.Empty;
        if (!ClientToScreen(Handle, ref origin)) return;
        if (id == 0)
        {
            SetCapture(Handle);
            if (GetCapture() != Handle) return;
        }
        uint dpi = GetDpiForWindow(Handle);
        Size threshold = new Size(Math.Max(1, GetSystemMetricsForDpi(68, dpi)), Math.Max(1, GetSystemMetricsForDpi(69, dpi)));
        pressForeground = GetAncestor(GetForegroundWindow(), 2);
        if ((pressForeground == IntPtr.Zero || pressForeground == Handle) && interactionHost != IntPtr.Zero)
            pressForeground = interactionHost;
        pressId = id;
        gesture.Begin(pointer, origin, threshold);
    }

    private void ClearPress()
    {
        bool legacy = pressId == 0;
        gesture.Reset();
        pressId = -1;
        pressForeground = IntPtr.Zero;
        if (legacy && GetCapture() == Handle) ReleaseCapture();
    }

    private void CancelPress()
    {
        if (!gesture.Held) return;
        ClearPress();
        if (DragCancelled != null) DragCancelled();
    }

    private bool IsGestureForeground(IntPtr hwnd)
    {
        IntPtr root = GetAncestor(hwnd, 2);
        // Our own non-activating layer can momentarily appear as the active
        // window while an activation notification is being resolved. Keyboard
        // focus returning to the original host does not revoke pointer capture.
        return root == IntPtr.Zero || root == Handle || root == pressForeground;
    }

    public bool IsInputTransition(IntPtr host)
    {
        if (!isPet || !interactive || !Visible || host == IntPtr.Zero || host != interactionHost) return false;
        IntPtr active = GetAncestor(GetForegroundWindow(), 2);
        return active == Handle || (gesture.Held && active == IntPtr.Zero);
    }

    public static bool CanAccompanyChat(IntPtr chat, IntPtr host)
    {
        return IsForegroundChatWithHost(GetForegroundWindow(), chat, host);
    }

    private static bool IsForegroundChatWithHost(IntPtr foreground, IntPtr chat, IntPtr host)
    {
        if (chat == IntPtr.Zero || host == IntPtr.Zero || chat == host || GetAncestor(foreground, 2) != chat)
            return false;
        uint pid;
        if (GetWindowThreadProcessId(chat, out pid) == 0 || pid != GetCurrentProcessId()) return false;
        if (GetAncestor(host, 2) != host || !IsWindowVisible(host) || IsIconic(host) ||
            !IsWindowVisible(chat) || IsIconic(chat)) return false;
        int cloaked;
        return DwmGetWindowAttribute(host, 14, out cloaked, sizeof(int)) == 0 && cloaked == 0;
    }

    private void ContinuePress(Point pointer, int id, bool release)
    {
        if (!gesture.Held || pressId != id) return;
        if (!IsGestureForeground(GetForegroundWindow())) { CancelPress(); return; }
        Point proposed;
        bool moving = gesture.Update(pointer, out proposed);
        if (moving && DragMoved != null) DragMoved(proposed);
        if (!release || !gesture.Held) return;
        ClearPress();
        if (moving) { if (DragFinished != null) DragFinished(proposed); }
        else {
            if(Clicked!=null)Clicked();
            if(Tapped!=null)Tapped(pointer);
        }
    }

    private bool HandlePetInput(ref Message m)
    {
        int message = m.Msg;
        if (message == 0x245 || message == 0x246 || message == 0x247 || message == 0x24C ||
            message == 0x249 || message == 0x24A) // WM_POINTERUPDATE/DOWN/UP/CAPTURECHANGED/ENTER/LEAVE
        {
            long packed = m.WParam.ToInt64();
            int id = (int)(packed & 0xFFFF);
            int flags = (int)((packed >> 16) & 0xFFFF);
            if (message == 0x24C || (flags & 0x8000) != 0)
            {
                if (pressId == id) CancelPress();
            }
            else if (message == 0x246 && (flags & 0x10) != 0) Press(MessagePoint(m.LParam), id);
            else if (message == 0x245 || message == 0x247) ContinuePress(MessagePoint(m.LParam), id, message == 0x247);
            m.Result = IntPtr.Zero;
            return true;
        }
        if (message == 0x200 || message == 0x201 || message == 0x202 || message == 0x203)
        {
            Point p = MessagePoint(m.LParam);
            if (ClientToScreen(Handle, ref p))
            {
                if (message == 0x201 || message == 0x203) Press(p, 0);
                else if (pressId == 0 && message == 0x200 && (m.WParam.ToInt64() & 1) == 0) CancelPress();
                else ContinuePress(p, 0, message == 0x202);
            }
            m.Result = IntPtr.Zero;
            return true;
        }
        return false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21 || m.Msg == 0x24B) { m.Result = new IntPtr(3); return; } // Mouse/pointer no-activate
        if (m.Msg == 0x84) { m.Result = new IntPtr(interactive && (HitAt==null || HitAt(MessagePoint(m.LParam))) ? 1 : -1); return; }
        if (interactive)
        {
            if (m.Msg == 0x1F || m.Msg == 0x82 || (m.Msg == 0x215 && pressId == 0) ||
                (m.Msg == 0x18 && m.WParam == IntPtr.Zero) ||
                (m.Msg == 8 && !IsGestureForeground(m.WParam)) ||
                (m.Msg == 0x1C && m.WParam == IntPtr.Zero && !IsGestureForeground(GetForegroundWindow()))) CancelPress();
            if (HandlePetInput(ref m)) return;
        }
        base.WndProc(ref m);
    }
}

internal static class TargetWindow
{
    private const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    private const int AppModelErrorNoPackage = 15700;
    private static readonly Regex InstalledHost = new Regex(
        @"\AOpenAI\.Codex_(?<version>[0-9]{1,5}(?:\.[0-9]{1,5}){3})_(?:x64|x86|arm64|arm|neutral)__2p2nqsd0c76g0\\app\\(?:ChatGPT|Codex)\.exe\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static IntPtr lastWindow;
    private static uint lastPid;
    private static int lastCheck;
    private static bool lastMatch;

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int left, top, right, bottom; }
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder buffer, int length);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attr, out Edges value, int size);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attr, out int value, int size);
    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint rights, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackageFamilyName(IntPtr process, ref uint length, StringBuilder name);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private static bool IsInstalledHost(string path)
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (String.IsNullOrEmpty(programFiles)) return false;
        string root = Path.Combine(programFiles, "WindowsApps") + Path.DirectorySeparatorChar;
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
        Match parsed = InstalledHost.Match(path.Substring(root.Length));
        if (!parsed.Success) return false;
        Version version;
        return Version.TryParse(parsed.Groups["version"].Value, out version) &&
            version.Major <= UInt16.MaxValue && version.Minor <= UInt16.MaxValue &&
            version.Build <= UInt16.MaxValue && version.Revision <= UInt16.MaxValue;
    }

    private static bool Matches(IntPtr hwnd, uint pid)
    {
        StringBuilder className = new StringBuilder(64);
        if (GetClassName(hwnd, className, className.Capacity) == 0 ||
            className.ToString() != "Chrome_WidgetWin_1") return false;

        IntPtr process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (process == IntPtr.Zero) return false;
        try
        {
            StringBuilder family = new StringBuilder(128);
            uint count = (uint)family.Capacity;
            int identity = GetPackageFamilyName(process, ref count, family);
            if (identity != 0 && identity != AppModelErrorNoPackage) return false;
            if (identity == 0 && !Family.Equals(family.ToString(), StringComparison.OrdinalIgnoreCase)) return false;
            StringBuilder path = new StringBuilder(4096);
            int length = path.Capacity;
            if (!QueryFullProcessImageName(process, 0, path, ref length)) return false;
            string imagePath = path.ToString();
            if (identity == AppModelErrorNoPackage) return IsInstalledHost(imagePath);
            string name = Path.GetFileName(imagePath);
            return "ChatGPT.exe".Equals(name, StringComparison.OrdinalIgnoreCase) ||
                "Codex.exe".Equals(name, StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseHandle(process); }
    }

    public static bool Current(out IntPtr hwnd, out Rectangle bounds, out float scale)
    {
        hwnd = IntPtr.Zero;
        bounds = Rectangle.Empty;
        scale = 1;
        IntPtr window = GetAncestor(GetForegroundWindow(), 2); // GA_ROOT
        if (window == IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window)) return false;

        uint pid;
        if (GetWindowThreadProcessId(window, out pid) == 0) return false;
        int now = Environment.TickCount;
        if (window != lastWindow || pid != lastPid || unchecked((uint)(now - lastCheck)) > 10000)
        {
            lastMatch = Matches(window, pid);
            lastWindow = window;
            lastPid = pid;
            lastCheck = now;
        }
        if (!lastMatch || (GetWindowLong(window, -20) & 0x80) != 0) return false;
        IntPtr owner = GetWindow(window, 4); // GW_OWNER
        if (owner != IntPtr.Zero && !IsWindowEnabled(owner)) return false;
        int cloaked;
        if (DwmGetWindowAttribute(window, 14, out cloaked, 4) != 0 || cloaked != 0) return false;
        Edges edges;
        if (DwmGetWindowAttribute(window, 9, out edges, 16) != 0) return false;
        uint dpi = GetDpiForWindow(window);
        if (dpi == 0) return false;
        float ratio = dpi / 96f;
        Rectangle rect = Rectangle.FromLTRB(edges.left, edges.top, edges.right, edges.bottom);
        if (rect.Width < 400 * ratio || rect.Height < 260 * ratio) return false;
        hwnd = window;
        bounds = rect;
        scale = ratio;
        return true;
    }

    public static IntPtr WindowAt(Point point) { return WindowFromPoint(point); }
    internal static bool CoveredByTopmost(IntPtr window,Point point)
    {
        var covering=GetAncestor(WindowFromPoint(point),2);
        return covering!=IntPtr.Zero && covering!=window && (GetWindowLong(covering,-20)&8)!=0;
    }
}
