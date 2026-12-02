using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal enum PetShortcut { Chat, Quiet, Look, Journal, Timer, More }

internal sealed class PetQuickActions : IDisposable
{
    private const int Pad=4, Diameter=40, Step=47, Width=95, Height=166;
    private readonly LayerWindow window;
    private readonly Action<PetShortcut,Point> select;
    private Rectangle bounds;
    private float scale;
    private int paintedHot=-2,paintedAlpha=-1;
    private bool paintedQuiet,paintedTimer,mouseDown;
    private long opened;
    internal bool Open {get;private set;}
    internal Rectangle Bounds {get{return bounds;}}
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    internal PetQuickActions(IntPtr owner,Action<PetShortcut,Point> select)
    {
        this.select=select;
        window=new LayerWindow("曳尔沐 · 快捷操作",owner,true);
        window.HitAt=point=>Open && Hit(point)>=0;
        window.Tapped+=delegate(Point point) {
            int slot=Hit(point);
            if(!Open || slot<0)return;
            if(slot!=(int)PetShortcut.Quiet)Close();
            this.select((PetShortcut)slot,point);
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
    internal static Rectangle Place(Rectangle work,Rectangle pet,float scale,Rectangle chat,Rectangle speech)
    {
        Size size=new Size(Math.Max(1,(int)Math.Round(Width*scale)),Math.Max(1,(int)Math.Round(Height*scale)));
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
        for(int i=0;i<6;i++) {
            float dx=x-(Pad+Diameter/2+i%2*Step),dy=y-(Pad+Diameter/2+i/2*Step);
            if(dx*dx+dy*dy<=Diameter*Diameter/4)return i;
        }
        return -1;
    }
    internal void Update(Rectangle work,Rectangle pet,float dpi,Rectangle chat,Rectangle speech,bool muted,bool timerOpen,long now)
    {
        if(!Open)return;
        if(work.IsEmpty || pet.IsEmpty){Close();return;}
        float nextScale=Math.Min(dpi,Math.Min(work.Width/(float)Width,work.Height/(float)Height));
        var placement=Place(work,pet,nextScale,chat,speech);
        if(window.PointerHeld && scale==nextScale && work.Contains(bounds))placement=bounds;
        bool resize=nextScale!=scale || placement.Size!=bounds.Size;
        bool moved=placement.Location!=bounds.Location;
        scale=nextScale;bounds=placement;
        Point pointer=Cursor.Position;int hot=Hit(pointer);
        bool down=Control.MouseButtons!=MouseButtons.None;
        if((GetAsyncKeyState(27)&0x8000)!=0 || (down && !mouseDown && hot<0 && !pet.Contains(pointer))){Close();return;}
        mouseDown=down;
        int alpha=175+(int)(80*Math.Min(1,Math.Max(0,now-opened)/110.0));
        if(resize || paintedHot!=hot || muted!=paintedQuiet || timerOpen!=paintedTimer || alpha!=paintedAlpha) {
            using(var image=Render(scale,hot,muted,timerOpen))window.Put(image,bounds.Left,bounds.Top,(byte)alpha);
            paintedHot=hot;paintedQuiet=muted;paintedTimer=timerOpen;paintedAlpha=alpha;
        } else if(moved)window.Move(bounds.Left,bounds.Top);
        window.ShowOnDesktop();
    }
    internal static Bitmap Render(float scale,int hot,bool muted,bool timerOpen)
    {
        int w=Math.Max(1,(int)Math.Round(Width*scale)),h=Math.Max(1,(int)Math.Round(Height*scale));
        int samples=Math.Max(1,(int)Math.Ceiling(3/scale));
        using(var high=new Bitmap(w*samples,h*samples,PixelFormat.Format32bppPArgb)) {
            using(var g=Graphics.FromImage(high)) {
                g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAlias;
                g.ScaleTransform(scale*samples,scale*samples);
                for(int i=0;i<6;i++) {
                    var state=g.Save();g.TranslateTransform(Pad+i%2*Step,Pad+i/2*Step);
                    DrawButton(g,(PetShortcut)i,i==hot,(muted && i==(int)PetShortcut.Quiet) || (timerOpen && i==(int)PetShortcut.Timer));
                    g.Restore(state);
                }
                if(hot>=0) {
                    string[] labels={"聊天",muted?"安静中 · 恢复":"安静一下","看一眼","陪伴手记","定时提醒","更多功能"};
                    using(var font=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
                    using(var brush=new SolidBrush(Color.FromArgb(236,24,25,39)))
                    using(var ink=new SolidBrush(Color.FromArgb(249,245,255)))
                    using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}) {
                        float lw=Math.Min(Width-2,g.MeasureString(labels[hot],font).Width+12);
                        var rect=new RectangleF((Width-lw)/2,143,lw,21);
                        using(var path=new GraphicsPath()) {
                            path.AddArc(rect.Left,rect.Top,21,21,90,180);path.AddArc(rect.Right-21,rect.Top,21,21,270,180);
                            path.CloseFigure();g.FillPath(brush,path);
                        }
                        g.DrawString(labels[hot],font,ink,rect,fmt);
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
    private static void DrawButton(Graphics g,PetShortcut id,bool hot,bool active)
    {
        var disc=new RectangleF(1,1,38,38);
        using(var shadow=new SolidBrush(Color.FromArgb(53,15,12,30)))g.FillEllipse(shadow,1,2.8f,39,38);
        bool moonOn=id==PetShortcut.Quiet && active;
        using(var fill=new LinearGradientBrush(disc,moonOn?PetDialogTheme.Lavender:hot || active?Color.FromArgb(253,75,62,100):Color.FromArgb(249,45,44,64),
            moonOn?Color.FromArgb(181,157,217):Color.FromArgb(249,22,24,38),70))g.FillEllipse(fill,disc);
        using(var rim=new Pen(hot?Color.White:Color.FromArgb(237,220,214,241),hot?1.9f:1.45f))g.DrawEllipse(rim,disc);
        using(var p=new Pen(moonOn?PetDialogTheme.Ground:Color.FromArgb(251,246,244,255),1.8f))
        using(var dot=new SolidBrush(moonOn?PetDialogTheme.Selected:Color.FromArgb(236,193,215))) {
            p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
            switch(id) {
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
