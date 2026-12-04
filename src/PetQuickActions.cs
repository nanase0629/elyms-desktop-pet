using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal enum PetShortcut { Chat, Quiet, Look, Journal, Timer, More, Wallet, Edit, Command, Shop }

internal sealed class PetQuickActions : IDisposable
{
    private const int Pad=4, Diameter=40, Step=47;
    private readonly LayerWindow window;
    private readonly Action<PetShortcutItem,Point> select;
    private PetShortcutItem[] buttons=new PetShortcutItem[0];
    private static int Columns(int count){return count<=8?2:(int)Math.Ceiling(Math.Sqrt(count));}
    private static Size LayoutSize(int count){
        int cols=Columns(count),rows=(count+cols-1)/cols;
        return new Size((cols-1)*Step+Diameter+Pad*2,(rows-1)*Step+Diameter+Pad*2+24);
    }
    internal void SetButtons(PetShortcutItem[] next){buttons=next;paintedHot=-2;}
    private Rectangle bounds;
    private float scale;
    private int paintedHot=-2,paintedAlpha=-1;
    private bool paintedQuiet,paintedTimer,mouseDown;
    internal bool PixelSkin;
    private bool paintedPixel;
    private long opened;
    internal bool Open {get;private set;}
    internal Rectangle Bounds {get{return bounds;}}
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    internal PetQuickActions(IntPtr owner,Action<PetShortcutItem,Point> select)
    {
        this.select=select;
        window=new LayerWindow("曳尔沐 · 快捷操作",owner,true);
        window.HitAt=point=>Open && Hit(point)>=0;
        window.Tapped+=delegate(Point point) {
            int slot=Hit(point);
            if(!Open || slot<0)return;
            var item=buttons[slot];
            if(item.Kind!=PetShortcut.Quiet)Close();
            this.select(item,point);
        };
        window.SetInteractive(true);
    }
    internal void Show(long now)
    {
        opened=now;Open=true;paintedHot=-2;mouseDown=Control.MouseButtons!=MouseButtons.None;
    }
    internal void Close()
    {
        if(!Open)return;
        Open=false;window.Hide();
    }
    private static Rectangle ClampRect(Rectangle rect,Rectangle work)
    {
        rect.X=PetAnchors.Fit(rect.X,work.Left,work.Right-rect.Width);
        rect.Y=PetAnchors.Fit(rect.Y,work.Top,work.Bottom-rect.Height);
        return rect;
    }
    private static long Overlap(Rectangle a,Rectangle b)
    {
        Rectangle overlap=Rectangle.Intersect(a,b);return (long)overlap.Width*overlap.Height;
    }
    internal static Rectangle Place(Rectangle work,Rectangle pet,float scale,Rectangle chat,Rectangle speech,int count)
    {
        Size grid=LayoutSize(count);
        Size size=new Size(Math.Max(1,(int)Math.Round(grid.Width*scale)),Math.Max(1,(int)Math.Round(grid.Height*scale)));
        int gap=(int)Math.Ceiling(6*scale);
        Rectangle body=Rectangle.FromLTRB(pet.Left+pet.Width/6,pet.Top+pet.Height/16,pet.Right-pet.Width/6,pet.Bottom-pet.Height/15);
        int midX=body.Left+(body.Width-size.Width)/2,midY=body.Top+(body.Height-size.Height)/2+gap;
        int left=body.Left-gap-size.Width,right=body.Right+gap;
        var xs=new List<int>{left,right,midX};
        var ys=new List<int>{midY,body.Top-gap-size.Height,body.Bottom+gap};
        foreach(Rectangle obstacle in new[]{chat,speech})if(!obstacle.IsEmpty) {
            xs.Add(obstacle.Left-gap-size.Width);xs.Add(obstacle.Right+gap);
            ys.Add(obstacle.Top-gap-size.Height);ys.Add(obstacle.Bottom+gap);
        }
        long best=long.MaxValue;Rectangle chosen=Rectangle.Empty;
        foreach(int x in xs)foreach(int y in ys) {
            var rect=ClampRect(new Rectangle(new Point(x,y),size),work);
            long near=Math.Min(Math.Abs(rect.X-left),Math.Abs(rect.X-right))+Math.Abs(rect.Y-midY);
            long score=(Overlap(rect,body)+Overlap(rect,chat)+Overlap(rect,speech))*10000+near;
            if(score<best){best=score;chosen=rect;}
        }
        return chosen;
    }
    private int Hit(Point screen)
    {
        if(scale<=0)return -1;
        float x=(screen.X-bounds.X)/scale,y=(screen.Y-bounds.Y)/scale;
        int cols=Columns(buttons.Length);
        for(int i=0;i<buttons.Length;i++) {
            float dx=x-(Pad+Diameter/2+i%cols*Step),dy=y-(Pad+Diameter/2+i/cols*Step);
            if(dx*dx+dy*dy<=Diameter*Diameter/4)return i;
        }
        return -1;
    }
    internal void Update(Rectangle work,Rectangle pet,float dpi,Rectangle chat,Rectangle speech,bool muted,bool timerOpen,long now)
    {
        if(!Open)return;
        if(work.IsEmpty || pet.IsEmpty){Close();return;}
        Size grid=LayoutSize(buttons.Length);
        float nextScale=Math.Min(dpi,Math.Min(work.Width/(float)grid.Width,work.Height/(float)grid.Height));
        var placement=Place(work,pet,nextScale,chat,speech,buttons.Length);
        if(window.PointerHeld && scale==nextScale && work.Contains(bounds))placement=bounds;
        bool resize=nextScale!=scale || placement.Size!=bounds.Size;
        bool moved=placement.Location!=bounds.Location;
        scale=nextScale;bounds=placement;
        Point pointer=Cursor.Position;int hot=Hit(pointer);
        bool down=Control.MouseButtons!=MouseButtons.None;
        if((GetAsyncKeyState(27)&0x8000)!=0 || (down && !mouseDown && hot<0 && !pet.Contains(pointer))){Close();return;}
        mouseDown=down;
        int alpha=175+(int)(80*Math.Min(1,Math.Max(0,now-opened)/110.0));
        if(resize || paintedPixel!=PixelSkin || paintedHot!=hot || muted!=paintedQuiet || timerOpen!=paintedTimer || alpha!=paintedAlpha) {
            using(var image=RenderStyled(buttons,scale,hot,muted,timerOpen,PixelSkin))window.Put(image,bounds.Left,bounds.Top,(byte)alpha);
            paintedPixel=PixelSkin;
            paintedHot=hot;paintedQuiet=muted;paintedTimer=timerOpen;paintedAlpha=alpha;
        } else if(moved)window.Move(bounds.Left,bounds.Top);
        window.ShowOnDesktop();
    }
    internal static Bitmap Render(PetShortcutItem[] items,float scale,int hot,bool muted,bool timerOpen)
    {return RenderStyled(items,scale,hot,muted,timerOpen,false);}
    internal static Bitmap RenderStyled(PetShortcutItem[] items,float scale,int hot,bool muted,bool timerOpen,bool pixel)
    {
        Size grid=LayoutSize(items.Length);int cols=Columns(items.Length);
        int w=Math.Max(1,(int)Math.Round(grid.Width*scale)),h=Math.Max(1,(int)Math.Round(grid.Height*scale));
        int samples=Math.Max(1,(int)Math.Ceiling(3/scale));
        using(var high=new Bitmap(w*samples,h*samples,PixelFormat.Format32bppPArgb)) {
            using(var g=Graphics.FromImage(high)) {
                g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAlias;
                g.ScaleTransform(scale*samples,scale*samples);
                for(int i=0;i<items.Length;i++) {
                    var state=g.Save();g.TranslateTransform(Pad+i%cols*Step,Pad+i/cols*Step);
                    DrawStyledButton(g,items[i],i==hot,(muted && items[i].Kind==PetShortcut.Quiet) || (timerOpen && items[i].Kind==PetShortcut.Timer),pixel);
                    g.Restore(state);
                }
                if(hot>=0) {
                    string label=items[hot].Kind==PetShortcut.Quiet && muted?"安静中 · 恢复":items[hot].Title;
                    using(var font=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
                    using(var brush=new SolidBrush(Color.FromArgb(236,24,25,39)))
                    using(var ink=new SolidBrush(Color.FromArgb(249,245,255)))
                    using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter}) {
                        float lw=Math.Min(grid.Width-2,g.MeasureString(label,font).Width+12);
                        var rect=new RectangleF((grid.Width-lw)/2,grid.Height-23,lw,21);
                        using(var path=new GraphicsPath()) {
                            path.AddArc(rect.Left,rect.Top,21,21,90,180);path.AddArc(rect.Right-21,rect.Top,21,21,270,180);
                            path.CloseFigure();g.FillPath(brush,path);
                        }
                        g.DrawString(label,font,ink,rect,fmt);
                    }
                }
            }
            var result=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(result)) {
                g.CompositingMode=CompositingMode.SourceCopy;g.PixelOffsetMode=PixelOffsetMode.Half;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(high,new Rectangle(0,0,w,h),0,0,high.Width,high.Height,GraphicsUnit.Pixel);
            }
            return result;
        }
    }
    internal static void DrawButton(Graphics g,PetShortcutItem item,bool hot,bool active)
    {DrawStyledButton(g,item,hot,active,false);}
    internal static void DrawStyledButton(Graphics g,PetShortcutItem item,bool hot,bool active,bool pixel)
    {
        if(pixel){
            var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var shape=PixelCallArt.Frame(new RectangleF(2,2,36,36),3))
            using(var rim=new Pen(active||hot?Color.White:PixelCallArt.Mint,PixelCallArt.Rim))
            using(var face=new SolidBrush(active||hot?PetDialogTheme.Selected:PixelCallArt.Panel)){
                g.FillPath(face,shape);g.DrawPath(rim,shape);
            }
            PetShortcutIcons.DrawPixel(g,item);
            g.Restore(state);return;
        }
        PetShortcut id=item.Kind;
        var disc=new RectangleF(1,1,38,38);
        using(var shadow=new SolidBrush(Color.FromArgb(53,15,12,30)))g.FillEllipse(shadow,1,2.8f,39,38);
        bool moonOn=id==PetShortcut.Quiet && active;
        using(var fill=new LinearGradientBrush(disc,moonOn?PetDialogTheme.Lavender:hot || active?Color.FromArgb(253,75,62,100):Color.FromArgb(249,45,44,64),
            moonOn?Color.FromArgb(181,157,217):Color.FromArgb(249,22,24,38),70))g.FillEllipse(fill,disc);
        using(var rim=new Pen(hot?Color.White:Color.FromArgb(237,220,214,241),hot?1.9f:1.45f))g.DrawEllipse(rim,disc);
        DrawGlyph(g,item,moonOn?PetDialogTheme.Ground:Color.FromArgb(251,246,244,255),moonOn?PetDialogTheme.Selected:Color.FromArgb(236,193,215));
    }
    private static void DrawGlyph(Graphics g,PetShortcutItem item,Color ink,Color accent){
        var id=item.Kind;
        using(var p=new Pen(ink,1.8f))
        using(var dot=new SolidBrush(accent)) {
            p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
            switch(id) {
                case PetShortcut.Shop:
                    using(var bag=PetDialogTheme.Rounded(new Rectangle(10,15,20,15),3))g.DrawPath(p,bag);
                    g.DrawArc(p,15,9,10,12,180,180);g.FillEllipse(dot,18.5f,20,3,3);break;
                case PetShortcut.Wallet:
                    using(var wallet=PetDialogTheme.Rounded(new Rectangle(9,13,22,16),3))g.DrawPath(p,wallet);
                    g.DrawLine(p,12,12,25,9);g.DrawLine(p,25,9,26,12);
                    g.DrawLine(p,25,19,31,19);g.DrawLine(p,25,23,31,23);g.DrawArc(p,23,19,4,4,90,180);break;
                case PetShortcut.Edit:
                    g.DrawLine(p,12,20,28,20);g.DrawLine(p,20,12,20,28);break;
                case PetShortcut.Command:
                    PetShortcutIcons.Draw(g,item.IconIndex,new Rectangle(8,8,24,24));
                    break;
                case PetShortcut.Chat:
                    using(var b=new GraphicsPath()) {
                        b.AddArc(10,11,7,7,180,90);b.AddArc(23,11,7,7,270,90);
                        b.AddArc(23,19,7,7,0,90);b.AddLine(22,26,17,26);b.AddLine(17,26,13,30);b.AddLine(13,30,13,25);
                        b.AddArc(10,19,7,7,105,75);b.CloseFigure();g.DrawPath(p,b);
                    }
                    g.FillEllipse(dot,18.5f,17.5f,3,3);break;
                case PetShortcut.Quiet:
                    using(var moon=new GraphicsPath()) {
                        moon.AddBezier(23,10,15,10,11,15,11,21);moon.AddBezier(11,21,11,31,24,33,29,23);
                        moon.AddBezier(29,23,20,26,16,17,23,10);moon.CloseFigure();g.DrawPath(p,moon);
                    }
                    g.FillEllipse(dot,26,13,2.4f,2.4f);break;
                case PetShortcut.Look:
                    g.DrawBezier(p,8.5f,20,15,9,25,9,31.5f,20);g.DrawBezier(p,31.5f,20,25,31,15,31,8.5f,20);
                    g.DrawEllipse(p,16.5f,16.5f,7,7);break;
                case PetShortcut.Journal:
                    g.DrawRectangle(p,12,10.5f,17,20);g.DrawLine(p,16,11,16,30);
                    g.DrawLine(p,20,16,25,16);g.DrawLine(p,20,20,24,20);break;
                case PetShortcut.Timer:
                    g.DrawEllipse(p,11,13,18,18);g.DrawLine(p,17.5f,9.5f,22.5f,9.5f);g.DrawLine(p,20,10,20,13);
                    g.DrawLine(p,20,22,24,18);g.FillEllipse(dot,18.6f,20.6f,2.8f,2.8f);break;
                case PetShortcut.More:
                    using(var light=new SolidBrush(p.Color))for(int x=11;x<=25;x+=7)g.FillEllipse(light,x,18,4,4);break;
            }
        }
    }
    public void Dispose(){Open=false;window.Dispose();}
}
