using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class PetEdgeTravel
{
    internal const int Sit=46,Lean=47,Peek=49;
    internal const int SeatMotionMs=12800,ExtraSeatedMs=25000;
    internal static bool Contains(int id){return id==Sit || id==Lean || id==Peek;}
    internal static float MotionPhase(int id,int ms)
    {
        if(id!=Sit)return ms/(float)PetActions.All[id].Milliseconds;
        // Extend the fully seated part of the choreography. Breathing and swinging
        // use elapsed milliseconds directly and continue throughout this hold.
        int extraPlayed=Math.Max(0,Math.Min(ExtraSeatedMs,ms-SeatMotionMs/2));
        return (ms-extraPlayed)/(float)SeatMotionMs;
    }
    internal static float Rise(float t,float a,float b)
    {
        float u=Math.Max(0,Math.Min(1,(t-a)/(b-a)));
        return u*u*(3-2*u);
    }
    internal static float Contact(int id,float t)
    {
        return Rise(t,.145f,.30f)*(1-Rise(t,.71f,.855f));
    }
    private int active=-1,previousMs;
    private PointF offset,start;
    private long releasedAt;
    internal bool Left {get;private set;}
    internal bool Away {get{return active>=0 || Math.Abs(offset.X)+Math.Abs(offset.Y)>.5f;}}
    internal void Reset(){active=-1;offset=start=PointF.Empty;}
    private Rectangle lastMonitor,lastWork;
    private int barTop;
    private IntPtr barHandle;
    internal IntPtr SeatedTaskbar {get{return active==Sit?barHandle:IntPtr.Zero;}}
    internal int BarTop {get{return barTop;}}
    internal float LegRoom {get;private set;}
    private long nextBarCheck;
    [StructLayout(LayoutKind.Sequential)] private struct Box {internal int Left,Top,Right,Bottom;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string type,string name);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window,out Box box);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    internal static int TaskbarTop(Rectangle monitor,Rectangle work)
    {
        int top;
        FindBottomBar(monitor,work,out top);
        return top;
    }
    internal int BottomSurface(Rectangle monitor,Rectangle work,long now)
    {
        if(now>=nextBarCheck || lastMonitor!=monitor || lastWork!=work) {
            barHandle=FindBottomBar(monitor,work,out barTop);
            nextBarCheck=now+700;lastMonitor=monitor;lastWork=work;
        }
        return barTop;
    }
    private static IntPtr FindBottomBar(Rectangle monitor,Rectangle work,out int top)
    {
        foreach(string type in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}) {
            IntPtr h=IntPtr.Zero;
            while((h=FindWindowEx(IntPtr.Zero,h,type,null))!=IntPtr.Zero) {
                Box b;
                if(!IsWindowVisible(h) || !GetWindowRect(h,out b))continue;
                if(b.Top>monitor.Top+monitor.Height/2 && b.Top<monitor.Bottom-2 && Math.Abs(b.Bottom-monitor.Bottom)<=2 &&
                   Math.Min(monitor.Right,b.Right)-Math.Max(monitor.Left,b.Left)>monitor.Width*.65){top=b.Top;return h;}
            }
        }
        top=Math.Min(work.Bottom,monitor.Bottom);
        return IntPtr.Zero;
    }
    internal Point Place(int id,int ms,long now,Point home,Size size,Rectangle monitor,Rectangle work,float standingAtLedge=0)
    {
        if(!Contains(id)) {
            if(active>=0){active=-1;start=offset;releasedAt=now;}
            float remaining=1-Rise(now-releasedAt,0,850);
            offset=new PointF(start.X*remaining,start.Y*remaining);
        } else {
            if(id!=active || ms<previousMs) {
                if(active<0 && !Away)offset=PointF.Empty;
                active=id;start=offset;
                Left=home.X+offset.X+size.Width*.5<monitor.Left+monitor.Width*.5;
            }
            previousMs=ms;
            float t=MotionPhase(id,ms);
            float enter=Math.Max(standingAtLedge,Rise(t,0,id==Sit?.16f:.26f)),weight=enter*(1-Rise(t,id==Sit?.845f:.76f,.985f));
            float unit=Math.Min(size.Width/170f,size.Height/190f);
            int targetX=Math.Max(monitor.Left,Math.Min(monitor.Right-size.Width,home.X)), targetY=home.Y;
            if(id==Sit) {
                // Reach the ledge on her feet first, then hand her weight to
                // the palms/hips while the knees bend and the boots drop.
                float support=166-37*Contact(id,t);
                // Keep space for the knee even on an auto-hidden or extremely thin bar.
                int seat=Math.Min(BottomSurface(monitor,work,now),monitor.Bottom-(int)Math.Ceiling(12*unit+2));
                LegRoom=(monitor.Bottom-seat-2)/unit;
                targetY=Math.Max(monitor.Top,seat-(int)Math.Round((size.Height-190*unit)*.5+support*unit));
            } else {
                targetX=Left?monitor.Left:monitor.Right-size.Width;
                targetY=Math.Max(monitor.Top,Math.Min(home.Y,monitor.Bottom-(int)Math.Round((size.Height-190*unit)*.5+167*unit)));
            }
            offset=new PointF(start.X*(1-enter)+(targetX-home.X)*weight,start.Y*(1-enter)+(targetY-home.Y)*weight);
        }
        return new Point(home.X+(int)Math.Round(offset.X),home.Y+(int)Math.Round(offset.Y));
    }
}

internal sealed class PetEdgeArt : IDisposable
{
    private Bitmap atlas;
    private readonly ImageAttributes sample=new ImageAttributes();
    private readonly byte[][] maps=new byte[24][];
    private Size lastSize;
    internal PetEdgeArt(){sample.SetWrapMode(WrapMode.TileFlipXY);}
    public void Dispose(){if(atlas!=null)atlas.Dispose();sample.Dispose();}
    private static float Sin(double v){return (float)Math.Sin(v);}
    internal static PointF Shift(int id,int ms,Size size,bool left)
    {
        float t=PetEdgeTravel.MotionPhase(id,ms),contact=PetEdgeTravel.Contact(id,t);
        float unit=Math.Min(size.Width/170f,size.Height/190f);
        if(id==PetEdgeTravel.Sit)return PointF.Empty;
        float grip=id==PetEdgeTravel.Lean?(left?52:124):(left?60:112);
        float dx=(left?0:size.Width)-(size.Width-170*unit)/2-grip*unit;
        if(id==PetEdgeTravel.Peek)dx+=(left?-1:1)*unit*17*PetEdgeTravel.Rise(t,.37f,.45f)*(1-PetEdgeTravel.Rise(t,.47f,.56f));
        return new PointF(contact*dx,0);
    }
    private void Band(Graphics g,int pose,float left,float right,float top,float bottom,float dx0,float dy0,float dx1,float dy1)
    {
        var src=new RectangleF(pose%3*510+3*left,pose/3*570+3*top,3*(right-left),3*(bottom-top));
        g.DrawImage(atlas,new[]{new PointF(left+dx0,top+dy0),new PointF(right+dx0,top+dy0),new PointF(left+dx1,bottom+dy1)},src,GraphicsUnit.Pixel,sample);
    }
    private byte[] seatedPixels;
    private const int legTextureWidth=510,legTextureTop=390;
    private const float kneeY=131,bendLength=11;
    private void LoadLegTexture()
    {
        using(var patch=atlas.Clone(new Rectangle(0,legTextureTop,legTextureWidth,126),PixelFormat.Format32bppPArgb)) {
            var data=patch.LockBits(new Rectangle(Point.Empty,patch.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try {
                seatedPixels=new byte[patch.Height*legTextureWidth*4];
                for(int y=0;y<patch.Height;y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),seatedPixels,y*legTextureWidth*4,legTextureWidth*4);
            } finally {patch.UnlockBits(data);}
        }
    }
    // Follow a short arc through the knee, then a straight shin. Each cross section
    // turns with the curve, so the top meets the skirt and the boot keeps its volume.
    private static PointF Bend(float outward,float down,double angle)
    {
        if(angle<.001)return new PointF(outward,down);
        double radius=bendLength/angle,theta=Math.Min(down,bendLength)/radius;
        double sn=Math.Sin(theta),cs=Math.Cos(theta),tail=Math.Max(0,down-bendLength);
        return new PointF((float)(radius*(1-cs)+tail*sn+outward*cs),
                          (float)(radius*sn+tail*cs-outward*sn));
    }
    private static double RestingBend(float room,float projection)
    {
        if(room>=40)return 0;
        double lo=0,hi=1.82;
        // The inside edges of the knee, calf, and sole bound the hanging artwork.
        for(int i=0;i<10;i++) {
            double a=(lo+hi)*.5;
            float reach=Math.Max(Bend(-5,7*projection,a).Y,
                        Math.Max(Bend(-2,18*projection,a).Y,Bend(0,38*projection,a).Y));
            if(reach+kneeY-129>room)lo=a;else hi=a;
        }
        return hi;
    }
    private static unsafe void LegTriangle(BitmapData dest,byte* tex,PointF a,PointF b,PointF c,
        PointF ta,PointF tb,PointF tc)
    {
        float bx=b.X-a.X,by=b.Y-a.Y,cx=c.X-a.X,cy=c.Y-a.Y,det=bx*cy-by*cx;
        if(Math.Abs(det)<.0001f)return;
        int left=Math.Max(0,(int)Math.Floor(Math.Min(a.X,Math.Min(b.X,c.X)))),
            right=Math.Min(dest.Width,(int)Math.Ceiling(Math.Max(a.X,Math.Max(b.X,c.X)))),
            top=Math.Max(0,(int)Math.Floor(Math.Min(a.Y,Math.Min(b.Y,c.Y)))),
            bottom=Math.Min(dest.Height,(int)Math.Ceiling(Math.Max(a.Y,Math.Max(b.Y,c.Y))));
        for(int y=top;y<bottom;y++)for(int x=left;x<right;x++) {
            float px=x+.5f-a.X,py=y+.5f-a.Y,u=(px*cy-py*cx)/det,v=(bx*py-by*px)/det;
            if(u<-.0001f || v<-.0001f || u+v>1.0001f)continue;
            float sx=(ta.X+u*(tb.X-ta.X)+v*(tc.X-ta.X))*3-.5f,
                  sy=(ta.Y+u*(tb.Y-ta.Y)+v*(tc.Y-ta.Y))*3-legTextureTop-.5f;
            int ix=(int)sx,iy=(int)sy;
            byte* p=tex+4*(legTextureWidth*iy+ix);
            byte* q=p+legTextureWidth*4;
            if((p[3]|p[7]|q[3]|q[7])==0)continue;
            float fx=sx-ix,fy=sy-iy;
            byte* dst=(byte*)dest.Scan0+y*dest.Stride+4*x;
            for(int i=0;i<4;i++)
                dst[i]=(byte)((1-fy)*(p[i]+fx*(p[4+i]-p[i]))+fy*(q[i]+fx*(q[4+i]-q[i]))+.5f);
        }
    }
    private struct LegRow {internal PointF A,B,TexA,TexB;}
    private static LegRow Row(int side,float y,float projection,double angle,float unit,Size size)
    {
        float kneeX=side<0?76:92,x0=side<0?60:85,x1=side<0?85:109;
        float ox=(size.Width-170*unit)/2+kneeX*unit,oy=(size.Height-190*unit)/2+kneeY*unit;
        var p=Bend(side*(x0-kneeX),(y-kneeY)*projection,angle);
        var q=Bend(side*(x1-kneeX),(y-kneeY)*projection,angle);
        return new LegRow {A=new PointF(ox+side*p.X*unit,oy+p.Y*unit),B=new PointF(ox+side*q.X*unit,oy+q.Y*unit),
                           TexA=new PointF(x0,y),TexB=new PointF(x1,y)};
    }
    private unsafe void SeatedLegs(Bitmap frame,float room,double sec)
    {
        if(seatedPixels==null)LoadLegTexture();
        float unit=Math.Min(frame.Width/170f,frame.Height/190f);
        float projection=Math.Max(.82f,Math.Min(1,room/40));
        double resting=RestingBend(room,projection);
        var data=frame.LockBits(new Rectangle(Point.Empty,frame.Size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
        try {fixed(byte* tex=seatedPixels) {
            for(int side=-1;side<=1;side+=2) {
                double beat=(1+Math.Sin(sec*3.5+side*1.1))*.5;
                double angle=resting+Math.Min(.26,1.92-resting)*beat;
                var lower=Row(side,171,projection,angle,unit,frame.Size);
                for(int y=169;y>=kneeY;y-=2) {
                    var upper=Row(side,y,projection,angle,unit,frame.Size);
                    LegTriangle(data,tex,upper.A,upper.B,lower.A,upper.TexA,upper.TexB,lower.TexA);
                    LegTriangle(data,tex,lower.B,lower.A,upper.B,lower.TexB,lower.TexA,upper.TexB);
                    lower=upper;
                }
            }
        }} finally {frame.UnlockBits(data);}
    }
    private Bitmap Figure(int pose,Size size,double sec,float seatRoom)
    {
        if(atlas==null)using(var stream=typeof(PetEdgeArt).Assembly.GetManifestResourceStream("desktop-edges.png"))
            using(var source=new Bitmap(stream))atlas=new Bitmap(source);
        var frame=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
        if(pose==0)SeatedLegs(frame,seatRoom,sec);
        using(var g=Graphics.FromImage(frame)) {
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            float unit=Math.Min(size.Width/170f,size.Height/190f);
            g.TranslateTransform((size.Width-170*unit)/2,(size.Height-190*unit)/2);g.ScaleTransform(unit,unit);
            float breath=Sin(sec*2.1);
            if(pose==0) {
                Band(g,pose,0,170,0,kneeY,1.3f*breath,-.7f*breath,0,0);
            } else if(pose==3) {
                float hip=5.6f*Sin(sec*2.7),foot=10*Sin(sec*2.7-.43);
                Band(g,pose,0,170,0,25,0,0,0,0);
                Band(g,pose,0,170,25,115,0,0,hip,-Math.Abs(hip)*.15f);
                Band(g,pose,0,170,115,190,hip,-Math.Abs(hip)*.15f,foot,-Math.Abs(foot)*.25f);
            } else {
                int dir=(pose==1 || pose==4)?1:-1;
                float joint=pose<3?80:94;
                float nod=pose<3?1.7f*breath:dir*(4+5*Sin(sec*2.2));
                Band(g,pose,0,170,0,joint,nod,-.7f*breath,0,0);
                Band(g,pose,0,170,joint,128,0,0,-dir*1.25f*breath,0);
                Band(g,pose,0,170,128,190,-dir*1.25f*breath,0,0,0);
            }
        }
        return frame;
    }
    private static Bitmap Approach(Image[] sprites,Size size,bool faceLeft,double frame,int mode,PetWalkArt walk,double phase,float stride,int direction)
    {
        if(walk==null || mode!=0)return PetActions.Rest(sprites,size,faceLeft,frame,mode);
        if(stride>=1)return walk.Draw(size,frame,phase,1,direction);
        using(var rest=PetActions.Rest(sprites,size,faceLeft,frame,mode))
        using(var stepping=walk.Draw(size,frame,phase,stride,direction))
            return PetTransitions.BetweenMapped(rest,stepping,stride,null,0);
    }
    internal Bitmap Draw(int id,int ms,Image[] sprites,Size size,bool left,double frame,int mode,PetWalkArt walk,bool faceLeft)
    {
        return DrawAtSurface(id,ms,sprites,size,left,frame,mode,walk,faceLeft,Single.PositiveInfinity);
    }
    internal Bitmap DrawAtSurface(int id,int ms,Image[] sprites,Size size,bool left,double frame,int mode,PetWalkArt walk,bool faceLeft,float seatRoom)
    {
        float t=PetEdgeTravel.MotionPhase(id,ms),contact=PetEdgeTravel.Contact(id,t);
        if(t<=0 || t>=.985f)return PetActions.Rest(sprites,size,faceLeft,frame,mode);
        int pose=id==PetEdgeTravel.Sit?0:id==PetEdgeTravel.Lean?(left?1:2):left?4:5;
        double sec=ms*.001;
        float stride=PetEdgeTravel.Rise(t,0,.045f)*(1-PetEdgeTravel.Rise(t,.93f,.985f));
        using(var approach=contact>=1?null:Approach(sprites,size,faceLeft,frame,mode,walk,sec*10,stride,(t<.5f)==left?-1:1))
        using(var figure=contact<=0?null:Figure(pose,size,sec,seatRoom)) {
            if(contact<=0)return (Bitmap)approach.Clone();
            int index=pose*4+mode;
            if(lastSize!=size){Array.Clear(maps,0,maps.Length);lastSize=size;}
            if(contact<1 && maps[index]==null)maps[index]=PetTransitions.MatchScenes(approach,figure);
            using(var tween=contact>=1?null:PetTransitions.BetweenMapped(approach,figure,contact,maps[index],0)) {
                var shift=Shift(id,ms,size,left);
                var ink=tween??figure;
                if(shift.IsEmpty)return (Bitmap)ink.Clone();
                var result=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(result)) {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    g.DrawImage(ink,new RectangleF(shift.X,shift.Y,size.Width,size.Height));
                }
                return result;
            }
        }
    }
}
