using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

internal sealed class FonsToast : IDisposable
{
    private const int Lifetime=2350;
    private readonly LayerWindow window;
    private long started,amount;
    private Bitmap face;
    private float renderedScale;
    internal bool PixelSkin;
    private bool paintedPixel;
    private int revealStep=-1;
    private Point position;
    private int lastAlpha=-1;
    internal bool Active{get{return amount>0;}}
    internal FonsToast(IntPtr owner){window=new LayerWindow("曳尔沐 · 方斯到账",owner);}
    internal void Add(long delta,long now){
        if(delta<=0)return;
        amount=(now-started<Lifetime?amount:0)+delta;started=now;
        ReleaseFace();
    }
    private static long Overlap(Rectangle a,Rectangle b){
        var r=Rectangle.Intersect(a,b);return (long)r.Width*r.Height;
    }
    internal static Rectangle Place(Size size,Rectangle work,Rectangle pet,Rectangle chat,Rectangle bubble,Rectangle shortcuts,int gap){
        int mid=pet.Top+pet.Height/3-size.Height/2,left=pet.Left+pet.Width/8-gap-size.Width,right=pet.Right-pet.Width/8+gap;
        int center=pet.Left+(pet.Width-size.Width)/2;
        var body=Rectangle.Inflate(pet,-pet.Width/8,-pet.Height/12);
        Rectangle best=Rectangle.Empty;long score=long.MaxValue;
        foreach(int y in new[]{mid,pet.Top-size.Height-gap,pet.Bottom+gap,mid-size.Height-gap,mid+size.Height+gap})
        foreach(int x in new[]{left,right,center}){
            var r=new Rectangle(PetAnchors.Fit(x,work.Left,work.Right-size.Width),PetAnchors.Fit(y,work.Top,work.Bottom-size.Height),size.Width,size.Height);
            long cost=(Overlap(r,body)+Overlap(r,chat)+Overlap(r,bubble)+Overlap(r,shortcuts))*100000+
                Math.Abs(r.Y-mid)*3L+Math.Min(Math.Abs(r.X-left),Math.Abs(r.X-right));
            if(cost<score){score=cost;best=r;}
        }
        return best;
    }
    internal void Update(long now,float scale,Rectangle work,Rectangle pet,Rectangle chat,Rectangle speech,Rectangle shortcuts){
        if(!Active)return;
        long age=Math.Max(0,now-started);
        if(age>=Lifetime || work.IsEmpty || pet.IsEmpty){Hide();return;}
        int step=PixelSkin?(int)Math.Min(12,age/48):12;
        if(face==null || renderedScale!=scale || paintedPixel!=PixelSkin || revealStep!=step){
            ReleaseFace();face=RenderStyled(amount,scale,PixelSkin,step);renderedScale=scale;paintedPixel=PixelSkin;revealStep=step;
        }
        var r=Place(face.Size,work,pet,chat,speech,shortcuts,(int)Math.Ceiling(7*scale));
        double enter=Math.Min(1,age/230d),exit=Math.Max(0,(age-1680)/670d);
        double drift=8*(1-enter)*(1-enter)-12*exit*exit;
        r.Y=PetAnchors.Fit(r.Y+(int)Math.Round(drift*scale),work.Top,work.Bottom-r.Height);
        int alpha=(int)Math.Round(255*(1-Math.Pow(1-enter,2))*(1-exit*exit));
        if(alpha!=lastAlpha){window.Put(face,r.X,r.Y,(byte)alpha);lastAlpha=alpha;}
        else if(r.Location!=position)window.Move(r.X,r.Y);
        position=r.Location;window.ShowOnDesktop();
    }
    internal static Bitmap Render(long value,float scale){
        return RenderStyled(value,scale,false,12);
    }
    internal static Bitmap RenderStyled(long value,float scale,bool pixel,int reveal){
        string number="+"+value.ToString("N0");
        using(var numberFont=new Font("Segoe UI",20,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var unitFont=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var sample=new Bitmap(1,1))using(var measure=Graphics.FromImage(sample)){
            float numberWidth=(float)Math.Ceiling(measure.MeasureString(number,numberFont,PointF.Empty,StringFormat.GenericTypographic).Width);
            int width=93+(int)numberWidth,height=41;
            var pixels=new Bitmap(Math.Max(1,(int)Math.Ceiling(width*scale)),Math.Max(1,(int)Math.Ceiling(height*scale)),PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(pixels)){
                g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                var box=new Rectangle(2,2,width-5,height-6);
                using(var path=pixel?PixelCallArt.Frame(box,3):PetDialogTheme.Rounded(box,14))
                using(var panel=new LinearGradientBrush(box,pixel?PixelCallArt.Panel:Color.FromArgb(248,55,46,47),Color.FromArgb(246,31,29,42),6))
                using(var rim=new Pen(pixel?PixelCallArt.Mint:Color.FromArgb(180,203,172,123),pixel?PixelCallArt.Rim:1)){
                    g.FillPath(panel,path);g.DrawPath(rim,path);
                }
                FonsArt.Draw(g,new Rectangle(9,5,37,30));
                using(var ink=new SolidBrush(FonsArt.Gold))using(var pale=new SolidBrush(PetDialogTheme.Ink))
                using(var format=new StringFormat(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap}){
                    var state=g.Save();
                    if(pixel)g.SetClip(new RectangleF(49,0,Math.Min(1,(reveal+1)/(float)number.Length)*(numberWidth+5),38));
                    g.DrawString(number,numberFont,ink,new RectangleF(50,1,numberWidth+3,36),format);g.Restore(state);
                    g.DrawString("方斯",unitFont,pale,new RectangleF(55+numberWidth,2,32,35),format);
                }
            }
            return pixels;
        }
    }
    private void ReleaseFace(){if(face!=null){face.Dispose();face=null;}lastAlpha=-1;}
    internal void Hide(){amount=0;if(window.Visible)window.Hide();ReleaseFace();}
    public void Dispose(){Hide();window.Dispose();}
}
