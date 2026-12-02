using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed partial class PetPoseSheet
{
    internal const int Knock=38, CursorWatch=39, Peel=40, FogHeart=41;
    private PointF gaze;
    private long lastLook=-1;

    internal void AimAt(Point pointer,Rectangle area,long now)
    {
        float s=Math.Min(area.Width/170f,area.Height/190f);
        if(s<=0)return;
        float x=(pointer.X-area.X-area.Width*.5f)/s-5;
        float y=(pointer.Y-area.Y-area.Height*.5f)/s+27;
        float distance=(float)Math.Sqrt(x*x+y*y+42*42);
        float follow=lastLook<0?1:1-(float)Math.Exp(-Math.Max(0,now-lastLook)/105.0);
        gaze.X+=(x/distance-gaze.X)*follow;
        gaze.Y+=(y/distance-gaze.Y)*follow;
        lastLook=now;
    }

    // Move ink only inside the two eye openings, with zero displacement at their outlines.
    private unsafe Bitmap EyesFollowing(Bitmap pose,float weight,Size size)
    {
        var result=pose.Clone(new Rectangle(Point.Empty,size),PixelFormat.Format32bppPArgb);
        if(weight<=0 || (gaze.X==0 && gaze.Y==0))return result;
        float s=Math.Min(size.Width/170f,size.Height/190f);
        float cx=(size.Width-170*s)*.5f,cy=(size.Height-190*s)*.5f;
        var rect=new Rectangle(Point.Empty,size);
        var src=pose.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try {
            var dst=result.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
            try {
                foreach(float eye in EyeCenters) {
                    float ex=cx+eye*s,ey=cy+68.6f*s,rx=5.8f*s,ry=4.5f*s;
                    for(int y=Math.Max(1,(int)(ey-ry));y<Math.Min(size.Height-1,ey+ry);y++)
                        for(int x=Math.Max(1,(int)(ex-rx));x<Math.Min(size.Width-1,ex+rx);x++) {
                            float nx=(x+.5f-ex)/rx,ny=(y+.5f-ey)/ry;
                            float fall=1-nx*nx-ny*ny;
                            if(fall<=0)continue;
                            float u=x-2.4f*s*gaze.X*weight*fall,v=y-1.8f*s*gaze.Y*weight*fall;
                            int ix=(int)u,iy=(int)v;
                            float fx=u-ix,fy=v-iy;
                            byte* a=(byte*)src.Scan0+iy*src.Stride+ix*4;
                            byte* b=a+src.Stride;
                            byte* d=(byte*)dst.Scan0+y*dst.Stride+x*4;
                            for(int c=0;c<4;c++)
                                d[c]=(byte)((a[c]+(a[4+c]-a[c])*fx)*(1-fy)+(b[c]+(b[4+c]-b[c])*fx)*fy+.5f);
                        }
                }
            } finally {result.UnlockBits(dst);}
        } finally {pose.UnlockBits(src);}
        return result;
    }
    private static readonly float[] EyeCenters={79.7f,100.3f};

    private void WallMotion(int id,float t,out float dx,out float dy,out float tilt)
    {
        float ready=Arc(t,.13f,.26f,.31f,.47f);
        float contact=Arc(t,.33f,.49f,.70f,.85f);
        dx=dy=tilt=0;
        switch(id) {
            case Knock:
                float tap=Arc(t,.425f,.484f,.49f,.535f)+Arc(t,.545f,.594f,.605f,.66f);
                dy=1.7f*ready-2.4f*tap;
                tilt=2.4f*ready-1.7f*tap;
                break;
            case CursorWatch:
                dx=6.5f*gaze.X*contact;dy=(3.5f*gaze.Y-1)*contact;
                tilt=4.5f*gaze.X*contact;
                break;
            case Peel:
                tilt=1.7f*ready-2.4f*contact;
                dy=2*ready-1.3f*contact;
                break;
            case FogHeart:
                tilt=-1.3f*ready;
                break;
        }
    }

    private static void GlassAccent(Graphics g,int id,float t)
    {
        switch(id) {
            case Knock:
                KnockRing(g,t,.48f,61,84,22);
                KnockRing(g,t,.595f,62,84,17);
                break;
            case Peel: PaperCorner(g,t);break;
            case FogHeart: Breath(g,t);break;
        }
    }
    private static void KnockRing(Graphics g,float t,float impact,float x,float y,float radius)
    {
        float q=(t-impact)/.16f;
        if(q<=0 || q>=1)return;
        float alpha=(1-q)*(1-q),r=2+radius*(1-(1-q)*(1-q));
        using(var rim=new Pen(Tint(Deep,.52f*alpha),2.3f))
        using(var line=new Pen(Tint(Foam,.96f*alpha),1.15f)) {
            g.DrawEllipse(rim,x-r,y-r*.88f,2*r,1.76f*r);
            g.DrawEllipse(line,x-r,y-r*.88f,2*r,1.76f*r);
            g.DrawArc(line,x-r-2,y-r*.88f-2,2*r+4,1.76f*r+4,202,68);
        }
    }

    private static void PaperCorner(Graphics g,float t)
    {
        float open=Arc(t,.30f,.50f,.70f,.85f);
        if(open<.015f)return;
        // The lower seam stays on the glass while the free corner follows the pinching fingers.
        PointF seam=new PointF(126,121), end=new PointF(151,121);
        PointF hand=new PointF(126+3*open,121-51*open);
        PointF ridge=new PointF(151+4*open,121-36*open);
        PointF mid=new PointF(hand.X+5*open,hand.Y+12*open);
        using(var cavity=new GraphicsPath())
        using(var border=new Pen(Tint(Aqua,.89f*open),1.15f)) {
            cavity.AddPolygon(new[]{seam,end,ridge,mid});
            using(var sea=new LinearGradientBrush(new PointF(128,80),new PointF(144,123),
                      Tint(Color.FromArgb(49,50,112),open),Tint(Color.FromArgb(12,94,125),open)))
                g.FillPath(sea,cavity);
            var saved=g.Save();
            g.SetClip(cavity,CombineMode.Intersect);
            using(var water=new Pen(Tint(Aqua,.78f*open),1))
                for(int i=0;i<4;i++) {
                    float y=101+i*5+2*Sin(t*20+i);
                    g.DrawBezier(water,121,y,134,y-6,144,y+4,159,y-2);
                }
            for(int i=0;i<5;i++)
                Star(g,135+(i*7)%18,92+(i*5)%22,1.1f,open*(.55f+.35f*Sin(t*22+i)));
            g.Restore(saved);
            using(var fold=new GraphicsPath()) {
                fold.AddPolygon(new[]{hand,mid,ridge});
                using(var paper=new LinearGradientBrush(hand,ridge,Tint(Foam,open),Tint(Violet,.89f*open)))
                    g.FillPath(paper,fold);
            }
            g.DrawLines(border,new[]{hand,ridge,end,seam});
        }
    }

    private static readonly PointF HeartStart=new PointF(70.5f,76);
    private static void TraceWithFeetPlanted(Graphics g,Bitmap figure,RectangleF box,float t)
    {
        PointF tip=HeartPoint(Rise(t,.49f,.69f));
        float dx=tip.X-HeartStart.X,dy=tip.Y-HeartStart.Y;
        if(Math.Abs(dx)+Math.Abs(dy)<.02f) {g.DrawImage(figure,box);return;}
        // The head and hand travel together. Only the fabric below the waist bends;
        // the shoes are pinned and the face keeps its drawn proportions.
        float scale=figure.Height/box.Height;
        float[] levels={box.Top,106,166,box.Bottom};
        for(int i=0;i<3;i++) {
            float y=levels[i],next=levels[i+1],a=i<2?1:0,b=i==0?1:0;
            PointF[] dest={new PointF(box.Left+dx*a,y+dy*a),new PointF(box.Right+dx*a,y+dy*a),
                new PointF(box.Left+dx*b,next+dy*b)};
            g.DrawImage(figure,dest,new RectangleF(0,(y-box.Top)*scale,figure.Width,(next-y)*scale),GraphicsUnit.Pixel);
        }
    }
    // Start and finish at the notch. The fingertip follows this very same curve.
    private static PointF HeartPoint(float fraction)
    {
        if(fraction<=0 || fraction>=1)return HeartStart;
        double a=fraction*2*Math.PI;
        double sn=Math.Sin(a);
        double y=13*Math.Cos(a)-5*Math.Cos(2*a)-2*Math.Cos(3*a)-Math.Cos(4*a);
        return new PointF(HeartStart.X+(float)(8*sn*sn*sn),HeartStart.Y+(float)((5-y)*.44));
    }
    private static void Breath(Graphics g,float t)
    {
        float alpha=Arc(t,.20f,.40f,.72f,.92f);
        if(alpha<=0)return;
        float grown=Rise(t,.20f,.43f);
        float w=17+16*grown,h=11+13*grown;
        using(var fog=new GraphicsPath()) {
            fog.AddEllipse(HeartStart.X-w*.5f,78-h*.5f,w,h);
            using(var mist=new PathGradientBrush(fog)) {
                mist.CenterColor=Tint(Color.FromArgb(186,225,239),.82f*alpha);
                mist.SurroundColors=new[]{Color.Transparent};
                g.FillPath(mist,fog);
            }
        }
        float drawn=Rise(t,.49f,.69f);
        if(drawn<.002f)return;
        int steps=Math.Max(2,(int)Math.Ceiling(48*drawn));
        var points=new PointF[steps+1];
        for(int i=0;i<=steps;i++)points[i]=HeartPoint(drawn*i/steps);
        using(var groove=new Pen(Tint(Color.FromArgb(71,100,133),.85f*alpha),2.35f))
        using(var glint=new Pen(Tint(Foam,.96f*alpha),1.15f)) {
            groove.LineJoin=glint.LineJoin=LineJoin.Round;
            groove.StartCap=groove.EndCap=glint.StartCap=glint.EndCap=LineCap.Round;
            g.DrawLines(groove,points);g.DrawLines(glint,points);
        }
    }
}
