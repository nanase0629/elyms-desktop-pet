using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class RegionHotkey : NativeWindow, IDisposable
{
    [DllImport("user32.dll",SetLastError=true)] private static extern bool RegisterHotKey(IntPtr handle,int id,uint mods,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr handle,int id);
    private readonly Action select;
    internal readonly bool Registered;
    internal RegionHotkey(Action action)
    {
        select=action;CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
        Registered=RegisterHotKey(Handle,1,0x4000|2|4,(uint)Keys.F8);
    }
    protected override void WndProc(ref Message msg)
    {
        if(msg.Msg==0x0312 && msg.WParam.ToInt32()==1){select();return;}
        base.WndProc(ref msg);
    }
    public void Dispose(){if(Registered)UnregisterHotKey(Handle,1);DestroyHandle();}
}

internal sealed class PetRegionPicker : Form
{
    private readonly Image snapshot;
    private Point origin,tip;
    private bool dragging;
    internal Rectangle Selection {get;private set;}
    internal PetRegionPicker(Image image,Rectangle desktop)
    {
        snapshot=image;Text="框选对话 · 在窗口预览中拖动以选取，Esc 取消";PetDialogTheme.Apply(this);
        StartPosition=FormStartPosition.Manual;MinimizeBox=false;MaximizeBox=false;ShowInTaskbar=false;TopMost=true;
        FormBorderStyle=FormBorderStyle.FixedToolWindow;DoubleBuffered=true;KeyPreview=true;Cursor=Cursors.Cross;
        double scale=Math.Min(1,Math.Min((desktop.Width-48.0)/image.Width,(desktop.Height-96.0)/image.Height));
        ClientSize=new Size(Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale)));
        Location=new Point(desktop.Left+(desktop.Width-Width)/2,desktop.Top+(desktop.Height-Height)/2);
    }
    internal static Rectangle MapSelection(Point from,Point to,Size client,Size pixels)
    {
        if(client.Width<=0 || client.Height<=0)return Rectangle.Empty;
        Rectangle r=Rectangle.Intersect(new Rectangle(Point.Empty,client),Rectangle.FromLTRB(Math.Min(from.X,to.X),Math.Min(from.Y,to.Y),Math.Max(from.X,to.X),Math.Max(from.Y,to.Y)));
        if(r.Width<6 || r.Height<6)return Rectangle.Empty;
        return Rectangle.FromLTRB((int)((long)r.Left*pixels.Width/client.Width),(int)((long)r.Top*pixels.Height/client.Height),
            (int)Math.Ceiling(r.Right*(double)pixels.Width/client.Width),(int)Math.Ceiling(r.Bottom*(double)pixels.Height/client.Height));
    }
    internal static byte[] Crop(Image source,Rectangle rect)
    {
        if(rect.IsEmpty || !new Rectangle(Point.Empty,source.Size).Contains(rect))throw new ArgumentException("选区超出窗口。");
        using(var image=new Bitmap(source))
        using(var part=image.Clone(rect,PixelFormat.Format24bppRgb))
        using(var stream=new MemoryStream()){part.Save(stream,ImageFormat.Jpeg);return stream.ToArray();}
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(snapshot,ClientRectangle);
        if(!dragging)return;
        Rectangle r=Rectangle.FromLTRB(Math.Min(origin.X,tip.X),Math.Min(origin.Y,tip.Y),Math.Max(origin.X,tip.X),Math.Max(origin.Y,tip.Y));
        using(var shade=new Region(ClientRectangle))
        using(var brush=new SolidBrush(Color.FromArgb(125,15,12,24)))
        using(var edge=new Pen(PetDialogTheme.Lavender,2)){
            shade.Exclude(r);e.Graphics.FillRegion(brush,shade);e.Graphics.DrawRectangle(edge,r);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){origin=tip=e.Location;dragging=true;Capture=true;}}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(dragging){tip=e.Location;Invalidate();}}
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);if(!dragging || e.Button!=MouseButtons.Left)return;
        dragging=false;Capture=false;Selection=MapSelection(origin,e.Location,ClientSize,snapshot.Size);
        if(!Selection.IsEmpty)DialogResult=DialogResult.OK;else Invalidate();
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys){
        if(keys==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
        return base.ProcessCmdKey(ref msg,keys);
    }
}
