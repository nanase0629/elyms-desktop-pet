using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed class PetPlayground
{
    internal const int Swing=42, Bubbles=44, Peek=45;
    internal static readonly string[] Instructions={
        "在秋千旁左右划动鼠标，推她荡高一点。",null,
        "把鼠标移到她吹出的泡泡上。","等她捂住眼睛，把鼠标移开，再回到她身边。"
    };
    internal static bool Contains(int id) {return id==Swing || id==Bubbles || id==Peek;}
    private int active=-1,previousMs=-1,lastPop=-1;
    private Point previousPointer;
    private PointF previousLocal,popPoint;
    private Size previousSize;
    private float travelX,energy,target,eventTime,lastMotion;
    private bool outside;
    internal void Reset() { active=-1; }
    internal PetPlayground Snapshot() {return (PetPlayground)MemberwiseClone();}
    internal float Energy(int id) {return active==id?energy:0;}
    internal float Since(int id,float time) {return active==id?time-eventTime:100;}
    internal bool Engaged(int id,float time) {return active==id && time-eventTime<2.7f && time-lastMotion<2.7f;}
    internal bool Popped(int cycle) {return active==Bubbles && lastPop==cycle;}
    internal PointF PopPoint {get{return popPoint;}}

    internal static int BubbleAt(float time,out PointF center,out float radius)
    {
        float emitted=Math.Max(0,time-1.45f)/2.45f;
        int cycle=(int)emitted;
        float u=emitted-cycle;
        center=new PointF(97+41*u+5*(float)Math.Sin(Math.PI*2*u+cycle)*u,
            87-52*u+3*(float)Math.Sin(2*Math.PI*u));
        radius=(3.3f+6*u)*Math.Min(1,u*10);
        return cycle;
    }
    internal bool Sample(int id,int ms,int extra,Point pointer,Rectangle box)
    {
        float scale=Math.Min(box.Width/170f,box.Height/190f);
        if(scale<=0 || !Contains(id))return false;
        var pos=new PointF(85+(pointer.X-box.X-box.Width*.5f)/scale,95+(pointer.Y-box.Y-box.Height*.5f)/scale);
        int playMs=ms+extra;
        float sec=playMs*.001f;
        if(id!=active || playMs<previousMs) {
            active=id;previousMs=-1;eventTime=lastMotion=-100;lastPop=-1;energy=target=travelX=0;outside=false;
        }
        bool continuous=previousMs>=0 && playMs-previousMs<=240 && previousSize==box.Size;
        float dt=continuous?(playMs-previousMs)*.001f:0;
        energy+=(target-energy)*(1-(float)Math.Exp(-dt/.18));
        target*=(float)Math.Exp(-dt/2.8);
        float t=ms/(float)PetActions.All[id].Milliseconds;
        float recovery=id==Peek?1.62f:id==Bubbles?1.02f:.96f;
        bool inPlay=t>=.12f && ms+1000*recovery<=.88f*PetActions.All[id].Milliseconds;
        float before=eventTime;
        bool near=Nearby(pos);
        float dx=continuous?(pointer.X-previousPointer.X)/scale:0;
        float dy=continuous?(pointer.Y-previousPointer.Y)/scale:0;
        if(near && (dx!=0 || dy!=0))lastMotion=sec;
        if(!inPlay || !continuous || !near || !Nearby(previousLocal)) travelX=0;
        else if(Math.Abs(dx)<115 && Math.Abs(dy)<100) {
            if(dx!=0) travelX=dx*travelX<0?dx:travelX+dx;
            if(id==Swing && dx!=0 && Math.Abs(travelX)>=23 && sec-eventTime>=.38f) {
                target=Math.Min(1.5f,target+.73f);eventTime=sec;travelX=0;
            }
        }
        if(inPlay && id==Bubbles && sec>=1.45f) {
            PointF c;float r;int cycle=BubbleAt(sec,out c,out r);
            float x=pos.X-c.X,y=pos.Y-c.Y;
            if(r>2 && lastPop!=cycle && x*x+y*y<=(r+2)*(r+2)) {
                lastPop=cycle;popPoint=c;eventTime=sec;
            }
        }
        if(inPlay && id==Peek) {
            if(!near)outside=true;
            else if(outside && pos.X>=36 && pos.X<=140 && pos.Y>=20 && pos.Y<=171 &&
                    (dx!=0 || dy!=0) && sec-eventTime>1.75f) {eventTime=sec;outside=false;}
        }
        previousMs=playMs;previousLocal=pos;previousPointer=pointer;previousSize=box.Size;
        return before!=eventTime;
    }
    private static bool Nearby(PointF p) {return p.X>=-8 && p.X<=178 && p.Y>=0 && p.Y<=190;}
}

internal sealed partial class PetPoseSheet
{
    private PetPlayPuppet puppet;
    internal PetPlayPuppet Puppet {get{return puppet??(puppet=new PetPlayPuppet());}}
    internal Bitmap DrawStrand(int age,Size size,bool mirror,int color){
        return Puppet.DrawStrand(age,size,mirror,color);
    }
    internal Bitmap DrawPlay(int id,int ms,int extra,Image[] sprites,Size size,bool faceLeft,double frame,int mode,bool enterFromRest,PetPlayground input,float release=0)
    {
        float t=ms/(float)PetActions.All[id].Milliseconds,time=(ms+extra)*.001f;
        if(t>=.985f)return PetActions.Rest(sprites,size,faceLeft,frame,mode);
        if(puppet==null)puppet=new PetPlayPuppet();
        int j=id-PetPlayground.Swing;
        float show=Arc(t,.05f,.18f,.84f,.95f),age=input.Since(id,time);
        show*=1-Rise(release,0,.80f);
        float phase=Sin(time*2.85),angle=0,dy=0,mix=0;
        switch(id) {
            case PetPlayground.Swing:
                angle=(4.7f+4.8f*input.Energy(id))*phase*show;
                mix=show*Step(.5f+.48f*phase);break;
            case PetPlayground.Bubbles:
                // At emission the ring returns to her lips; she follows the
                // departing bubble with her wrist before bringing it back.
                float follow=.5f-.5f*Cos((time-1.45f)*2*Math.PI/2.45f);
                float pop=Arc(age,0,.19f,.67f,1.02f);
                mix=show*(.4f*follow*follow+(1-.4f*follow*follow)*pop);dy=-1.9f*mix;break;
            case PetPlayground.Peek:
                float peek=.5f+.5f*Sin(time*1.7);
                float greet=Arc(age,0,.24f,1.13f,1.62f);
                mix=show*(.22f*peek*peek+(1-.22f*peek*peek)*greet);dy=-2.3f*mix;break;
        }
        // Leave the same seated/standing drawing on both sides of the idle morph.
        mix*=Arc(t,.12f,.20f,.82f,.88f);
        Bitmap figure=puppet.Draw(id,size,time,show,mix,phase);
        try {
            if((enterFromRest && t<.12f) || t>.88f) {
                using(var rest=PetActions.Rest(sprites,size,faceLeft,frame,mode)) {
                    float ink=t<.12f?Rise(t,0,.12f):1-Rise(t,.88f,.985f);
                    var transition=Morph(rest,figure,j,mode,ink);
                    figure.Dispose();figure=transition;
                }
            }
            var result=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(result)) {
                g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                float s=Math.Min(size.Width/170f,size.Height/190f);
                float left=(size.Width/s-170)*.5f,top=(size.Height/s-190)*.5f;
                g.TranslateTransform(left*s,top*s);g.ScaleTransform(s,s);
                var bounds=new RectangleF(-left,-top,size.Width/s,size.Height/s);
                if(id==PetPlayground.Swing) SwingScene(g,figure,bounds,angle,show);
                else {
                    float sway=.45f*show*Sin(time*2);
                    var p=g.Save();
                    g.TranslateTransform(0,dy+sway);
                    g.DrawImage(figure,bounds);g.Restore(p);
                    if(id==PetPlayground.Bubbles) Soap(g,time,age,show,input);
                    if(id==PetPlayground.Peek && mix>0) {
                        for(int k=0;k<3;k++)Star(g,124+k*4,67-k%2*5,1.3f+k*.15f,mix*Arc(age,0,.24f,.65f,1));
                    }
                }
            }
            return result;
        } finally {figure.Dispose();}
    }

    private static PointF OnSwing(float x,float y,float angle)
    {
        double a=angle*Math.PI/180;
        return new PointF(85+(x-85)*Cos(a)-(y-9)*Sin(a),9+(x-85)*Sin(a)+(y-9)*Cos(a));
    }
    private static void SwingScene(Graphics g,Bitmap figure,RectangleF bounds,float angle,float show)
    {
        const float seat=137;
        using(var cable=new Pen(Tint(Deep,show),2.55f))
        using(var braid=new Pen(Tint(Foam,show),.95f))
        using(var wood=new SolidBrush(Tint(Color.FromArgb(65,129,152),show)))
        using(var trim=new Pen(Tint(Aqua,show),1.2f)) {
            for(int side=-1;side<=1;side+=2) {
                float x=86+side*25;
                PointF anchor=new PointF(86+side*25,9),lower=OnSwing(x,seat,angle);
                g.DrawLine(cable,anchor,lower);g.DrawLine(braid,anchor,lower);
                g.DrawEllipse(trim,anchor.X-2,anchor.Y-2,4,4);
            }
            var state=g.Save();
            g.TranslateTransform(85,9);g.RotateTransform(angle);g.TranslateTransform(-85,-9);
            g.FillRectangle(wood,52,seat,69,4);
            g.DrawImage(figure,bounds);
            // Front segments stay visible over the hair, with a gap for each gloved fist.
            for(int side=-1;side<=1;side+=2) {
                float x=86+side*25,hand=102;
                var anchor=OnSwing(86+side*25,9,-angle);
                g.DrawLine(cable,anchor,new PointF(x,hand-5));g.DrawLine(braid,anchor,new PointF(x,hand-5));
                g.DrawLine(cable,x,hand+5,x,seat);g.DrawLine(braid,x,hand+5,x,seat);
                float start=side<0?52:103;
                g.FillRectangle(wood,start,seat,18,4);g.DrawLine(trim,start,seat,start+18,seat);
            }
            g.Restore(state);
        }
    }
    private static void Soap(Graphics g,float time,float age,float show,PetPlayground input)
    {
        PointF c;float r;int cycle=PetPlayground.BubbleAt(time,out c,out r);
        if(!input.Popped(cycle) && r>.25f) {
            float fade=show*(1-Rise(r,8.65f,9.3f));
            using(var wash=new SolidBrush(Tint(Aqua,.16f*fade)))
            using(var rim=new Pen(Tint(Violet,.92f*fade),1.35f))
            using(var glint=new Pen(Tint(Foam,fade),1.45f)) {
                g.FillEllipse(wash,c.X-r,c.Y-r,2*r,2*r);g.DrawEllipse(rim,c.X-r,c.Y-r,2*r,2*r);
                g.DrawArc(glint,c.X-r*.72f,c.Y-r*.72f,1.44f*r,1.44f*r,204,69);
            }
        }
        if(age<0 || age>.57f)return;
        var p=input.PopPoint;
        float q=Rise(age,0,.57f);
        for(int i=0;i<6;i++) {
            double a=i*Math.PI/3+.23;
            Star(g,p.X+(6+9*q)*Cos(a),p.Y+(6+9*q)*Sin(a),1.6f-q,show*(1-q));
        }
    }
}
