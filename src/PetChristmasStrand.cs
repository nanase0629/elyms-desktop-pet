using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// All anchors use the puppet's original 170 by 190 drawing, including the outlet on the reel.
internal sealed class ChristmasStrand
{
    internal const int Pickup=1350, Pass=2800, SecondPickup=3890, PutDown=5510, SettledAt=5930, Duration=6600;
    private const float FirstLength=.61f;
    private struct Key
    {
        internal int Ms;
        internal float X,Y,Tilt,Left,Right;
        internal Key(int ms,float x,float y,float tilt,float left,float right){
            Ms=ms;X=x;Y=y;Tilt=tilt;Left=left;Right=right;
        }
    }
    // Arms travel on arcs about the shoulders. The feet keep their purchase as her weight shifts.
    private static readonly Key[] Keys={
        new Key(0,0,0,0,165,15), new Key(360,-1,1,-1,164,17),
        new Key(Pickup,-4,9,-6,126,41), new Key(1530,-4,9,-6,126,41),
        new Key(2180,0,1,1,222,-52), new Key(Pass,1,-2,2,322,-140),
        new Key(3020,1,-2,2,322,-140), new Key(3440,-1,1,-2,230,-106),
        new Key(SecondPickup,-4,9,-6,126,-94), new Key(4030,-4,9,-6,126,-94),
        new Key(4780,2,0,3,225,-52), new Key(4940,2,0,3,227,-49),
        new Key(PutDown,1,8,1,134,50), new Key(5680,1,8,1,134,50),
        new Key(6250,0,0,0,165,15)
    };
    internal struct Limb
    {
        internal PointF Shoulder,Palm;
        private PointF origin;
        private float ux,uy,alongX,alongY,acrossX,acrossY;
        internal Limb(bool left,PointF joint,PointF palm){
            Shoulder=joint;Palm=palm;
            origin=new PointF(left?74:105,115);
            // The contact is inside the ink of the gloved fingers, not the sleeve or the wrist.
            float x=(left?52:125)-origin.X,y=(left?117:116)-origin.Y;
            float length=(float)Math.Sqrt(x*x+y*y);
            ux=x/length;uy=y/length;
            alongX=(palm.X-joint.X)/length;alongY=(palm.Y-joint.Y)/length;
            float stretch=(float)Math.Sqrt(alongX*alongX+alongY*alongY);
            acrossX=-alongY/stretch;acrossY=alongX/stretch;
        }
        internal PointF Map(float x,float y){
            x-=origin.X;y-=origin.Y;
            float a=x*ux+y*uy,b=y*ux-x*uy;
            return new PointF(Shoulder.X+a*alongX+b*acrossX,Shoulder.Y+a*alongY+b*acrossY);
        }
    }
    private readonly float shiftX,shiftY,cos,sin;
    internal readonly Limb Left,Right;
    internal readonly float Paid;
    private readonly PointF tip,guide;
    private readonly bool second;
    internal static readonly PointF Outlet=new ChristmasStrand(Pickup,true).Left.Palm;
    internal static readonly ChristmasStrand Settled=new ChristmasStrand(Duration);
    internal ChristmasStrand(int ms):this(ms,false){}
    private ChristmasStrand(int ms,bool jointsOnly){
        int i=1;while(i<Keys.Length-1 && ms>Keys[i].Ms)i++;
        Key a=Keys[i-1],b=Keys[i];float f=Ease(ms,a.Ms,b.Ms);
        shiftX=Mix(a.X,b.X,f);shiftY=Mix(a.Y,b.Y,f);
        double r=Mix(a.Tilt,b.Tilt,f)*Math.PI/180;
        cos=(float)Math.Cos(r);sin=(float)Math.Sin(r);
        PointF ls=Body(74,115),rs=Body(105,115);
        PointF lp=Polar(ls,22,Mix(a.Left,b.Left,f)),rp=Polar(rs,21,Mix(a.Right,b.Right,f));
        float exchange=Ease(ms,2180,Pass)*(1-Ease(ms,3020,3440));
        rp=Lerp(rp,lp,exchange);
        Left=new Limb(true,ls,lp);Right=new Limb(false,rs,rp);
        if(jointsOnly)return;
        float first=.35f*Ease(ms,1530,2180)+.26f*Ease(ms,2180,Pass);
        Paid=first+(1-FirstLength)*Ease(ms,4030,4780);
        second=ms>=SecondPickup;
        tip=ms<Pickup?Outlet:ms<Pass?lp:rp;
        guide=second?lp:Outlet;
        if(ms>=PutDown){
            // Both gloves open above the package. The slack drops before the hands come back up.
            var release=new ChristmasStrand(PutDown,true);
            float drop=Ease(ms,PutDown,SettledAt);
            tip=Lerp(release.Right.Palm,new PointF(release.Right.Palm.X+2,163),drop);
            guide=Lerp(release.Left.Palm,new PointF(release.Left.Palm.X-4,159),drop);
        }
    }
    private static float Mix(float a,float b,float u){return a+(b-a)*u;}
    private static PointF Lerp(PointF a,PointF b,float u){return new PointF(Mix(a.X,b.X,u),Mix(a.Y,b.Y,u));}
    private static float Ease(int ms,int a,int b){return PetEdgeTravel.Rise(ms,a,b);}
    private static PointF Polar(PointF p,float length,float angle){
        double r=angle*Math.PI/180;
        return new PointF(p.X+length*(float)Math.Cos(r),p.Y+length*(float)Math.Sin(r));
    }
    internal PointF Body(float x,float y){
        x-=87;y-=136;
        return new PointF(87+shiftX+cos*x-sin*y,136+shiftY+sin*x+cos*y);
    }
    private static PointF Drape(PointF a,PointF b,float u,float length){
        if(u<=0)return a;if(u>=1)return b;
        PointF p=Lerp(a,b,u);
        float dx=a.X-b.X,dy=a.Y-b.Y;
        float slack=Math.Max(0,length-(float)Math.Sqrt(dx*dx+dy*dy));
        float sag=4*u*(1-u)*slack*.61f;
        float y=Math.Min(164,p.Y+sag);
        // When the cable reaches the floor the excess forms a loose loop beside the box.
        float onFloor=Math.Max(0,p.Y+sag-160);
        p.X+=(float)Math.Sin(u*2*Math.PI)*onFloor*.84f;
        p.Y=y-Math.Min(5,onFloor*.43f)*(float)(.5-.5*Math.Cos(u*2*Math.PI));return p;
    }
    // u measures material from the free end. Bulbs keep the same positions on the cable.
    internal PointF Wire(float u){
        if(Paid<=0)return Outlet;
        u=Math.Min(Paid,Math.Max(0,u));
        if(!second || Paid<=FirstLength)
            return Drape(tip,Outlet,u/Paid,Paid*116);
        if(u<=FirstLength)return Drape(tip,guide,u/FirstLength,FirstLength*116);
        return Drape(guide,Outlet,(u-FirstLength)/(Paid-FirstLength),(Paid-FirstLength)*116);
    }
    internal static void Box(Graphics g,float paid,float opacity){
        var o=Outlet;float x=o.X-16,y=o.Y-1;
        int alpha=(int)(255*Math.Max(0,Math.Min(1,opacity)));if(alpha==0)return;
        using(var shadow=new SolidBrush(Color.FromArgb(alpha/3,33,36,50)))
        using(var inner=new SolidBrush(Color.FromArgb(alpha,60,59,72)))
        using(var paper=new SolidBrush(Color.FromArgb(alpha,96,149,139)))
        using(var side=new SolidBrush(Color.FromArgb(alpha,57,105,103)))
        using(var ribbon=new SolidBrush(Color.FromArgb(alpha,225,170,139)))
        using(var wood=new SolidBrush(Color.FromArgb(alpha,194,146,107)))
        using(var thread=new Pen(Color.FromArgb(alpha,72,82,83),1.1f))
        using(var rim=new Pen(Color.FromArgb(alpha,230,207,168),1)){
            g.FillEllipse(shadow,x-3,162,37,4);
            var opening=new[]{new PointF(x,y+3),new PointF(x+7,y-1),new PointF(x+32,y+1),new PointF(x+25,y+6)};
            g.FillPolygon(inner,opening);
            g.FillEllipse(wood,o.X-6,o.Y-3,13,7);
            for(int i=0;i<4;i++){float k=(i+paid*2)%4;g.DrawArc(thread,o.X-5+k*1.5f,o.Y-2,5,5,180,160);}
            g.FillPolygon(paper,new[]{opening[0],opening[3],new PointF(x+25,164),new PointF(x+1,161)});
            g.FillPolygon(side,new[]{opening[3],opening[2],new PointF(x+31,160),new PointF(x+25,164)});
            g.FillPolygon(ribbon,new[]{new PointF(x+9,y+5),new PointF(x+13,y+5.5f),new PointF(x+13,162.5f),new PointF(x+9,162)});
            g.DrawLines(rim,new[]{opening[0],opening[3],opening[2]});
        }
    }
}
