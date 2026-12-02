using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Each atlas registers its figures to the same idle pose. Draw effects after morphing
// so sparks, waves and camera marks never become part of a face-to-face transition.
internal sealed partial class PetPoseSheet : IDisposable
{
    internal const int SeaAtlasStart=30, Surf=31, Salvage=32, Beacon=33;
    private const int Count=4, MapSize=PetInkField.Columns*PetInkField.Rows*4;
    private readonly Lazy<byte[]> flow;
    private readonly string resource;
    private readonly int firstId;
    private readonly Bitmap[] poses=new Bitmap[Count*2];
    private Size cached;
    private static readonly Color Aqua=Color.FromArgb(113,238,249), Violet=Color.FromArgb(202,178,255),
        Foam=Color.FromArgb(225,255,253), Deep=Color.FromArgb(32,113,163);

    internal PetPoseSheet(int firstId,string resource)
    {
        this.firstId=firstId;
        this.resource=resource;
        flow=new Lazy<byte[]>(()=>PetTransitions.Load(resource+"-flow.gz",Count*9*MapSize));
    }

    private void Prepare(Size size)
    {
        if(cached==size) return;
        Dispose();
        using(var stream=typeof(PetPoseSheet).Assembly.GetManifestResourceStream(resource+".png"))
        using(var sheet=new Bitmap(stream)) {
            int w=sheet.Width/Count,h=sheet.Height/2;
            float s=Math.Min(size.Width/170f,size.Height/190f);
            var target=new RectangleF((size.Width-170*s)/2,(size.Height-190*s)/2,170*s,190*s);
            for(int i=0;i<poses.Length;i++) {
                poses[i]=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(poses[i])) {
                    g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    g.DrawImage(sheet,target,new RectangleF(i%Count*w,i/Count*h,w,h),GraphicsUnit.Pixel);
                }
            }
        }
        cached=size;
    }
    public void Dispose()
    {
        if(puppet!=null){puppet.Dispose();puppet=null;}
        for(int i=0;i<poses.Length;i++) if(poses[i]!=null) {poses[i].Dispose();poses[i]=null;}
        cached=Size.Empty;
    }
    private static float Step(float x)
    {
        x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);
    }
    private static float Rise(float t,float a,float b) {return Step((t-a)/(b-a));}
    private static float Arc(float t,float a,float b,float c,float d) {return Rise(t,a,b)*(1-Rise(t,c,d));}
    private static float Sin(double t) {return (float)Math.Sin(t);}
    private static float Cos(double t) {return (float)Math.Cos(t);}
    private static Color Tint(Color c,float opacity) {return Color.FromArgb((int)(255*Math.Max(0,Math.Min(1,opacity))),c);}

    internal Bitmap Draw(int id,float t,Image[] sprites,Size size,bool faceLeft,double frame,int mode,bool enterFromRest)
    {
        // Give the viewer time to move the cursor once she has leaned in.
        if(id==CursorWatch)
            t=t<.24f?t*.49f/.24f:t<.78f?.49f+(t-.24f)*.21f/.54f:.70f+(t-.78f)*.30f/.22f;
        if(t>=.975f)return PetActions.Rest(sprites,size,faceLeft,frame,mode);
        Prepare(size);
        int j=id-firstId;
        Bitmap first=poses[j],second=poses[j+Count],figure;
        Bitmap tween=null;
        if(t<.19f && enterFromRest) {
            using(var rest=PetActions.Rest(sprites,size,faceLeft,frame,mode))
                tween=Morph(rest,first,j,mode,Rise(t,0,.19f));
        } else if(id>=MysteryCall && t>=.70f) {
            // Retract the hands and props before returning to the current idle mode.
            if(t<.85f)
                tween=Morph(first,second,j,4,1-Rise(t,.70f,.85f));
            else using(var rest=PetActions.Rest(sprites,size,faceLeft,frame,mode))
                tween=Morph(rest,first,j,mode,1-Rise(t,.85f,.975f));
        } else if(t>.79f) {
            using(var rest=PetActions.Rest(sprites,size,faceLeft,frame,mode))
                tween=Morph(second,rest,j,5+mode,Rise(t,.79f,.975f));
        } else if(id!=CursorWatch && t>.19f && t<.70f) {
            float travel=.90f*Rise(t,.19f,.49f)+.10f*Rise(t,.34f,.70f);
            tween=Morph(first,second,j,4,travel);
        } else if(id==CursorWatch && t>.30f && t<.49f) {
            tween=Morph(first,second,j,4,Rise(t,.30f,.49f));
        }
        figure=tween??(t<.49f?first:second);
        if(id==CursorWatch && t>=.49f && t<.70f) {
            float look=Arc(t,.49f,.53f,.66f,.70f);
            tween=EyesFollowing(second,look,size);
            figure=tween;
        }
        try {return Stage(id,t,figure,size,faceLeft,frame);}
        finally {if(tween!=null)tween.Dispose();}
    }
    private Bitmap Morph(Bitmap from,Bitmap to,int j,int pair,float mix)
    {
        return PetTransitions.BetweenMapped(from,to,mix,flow.Value,(j*9+pair)*MapSize,true);
    }

    private Bitmap Stage(int id,float t,Bitmap figure,Size size,bool faceLeft,double frame)
    {
        var result=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
        float s=Math.Min(size.Width/170f,size.Height/190f);
        float left=(size.Width/s-170)/2,top=(size.Height/s-190)/2;
        float a=Arc(t,.045f,.29f,.74f,.97f),swim=Arc(t,.30f,.52f,.67f,.88f);
        float direction=faceLeft?-1:1;
        float dx=0,dy=0,tilt=0;
        switch(id) {
            case Surf:
                float hop=Sin(Math.PI*Rise(t,.27f,.79f));
                dx=direction*(12*Arc(t,.34f,.63f,.74f,.93f)-5*Arc(t,.12f,.27f,.31f,.47f));
                dy=3*Arc(t,.12f,.25f,.26f,.38f)-10*hop+2*Arc(t,.71f,.78f,.79f,.87f);
                tilt=direction*(-4*hop+2*Arc(t,.69f,.78f,.79f,.89f));break;
            case Salvage:
                dy=3*Arc(t,.12f,.25f,.31f,.50f)-2*swim;tilt=2*Arc(t,.12f,.25f,.32f,.51f);break;
            case Beacon:
                dx=4*swim;tilt=-2*Arc(t,.14f,.26f,.30f,.44f)+2*swim;break;
            case Gift: case MysteryCall: case Selfie: case Bid:
                GameMotion(id,t,out dx,out dy,out tilt);break;
            case Knock: case CursorWatch: case Peel: case FogHeart:
                WallMotion(id,t,out dx,out dy,out tilt);break;
        }
        using(var g=Graphics.FromImage(result)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.TranslateTransform(left*s,top*s);g.ScaleTransform(s,s);
            if(t>.12f && t<.88f) {
                using(var ink=new SolidBrush(Tint(Deep,.14f*Arc(t,.12f,.22f,.77f,.88f))))
                    g.FillEllipse(ink,57,167,57,5);
            }
            if(id==Surf) Wave(g,t,a,false,direction);
            if(id==Salvage) Pool(g,t,a);
            if(id==Beacon) Route(g,t,a,false);
            var state=g.Save();
            g.TranslateTransform(85+dx,168+dy);g.RotateTransform(tilt+.46f*a*Sin(frame*.17));
            g.TranslateTransform(-85,-168);
            var bounds=new RectangleF(-left,-top,size.Width/s,size.Height/s);
            if(id==FogHeart) TraceWithFeetPlanted(g,figure,bounds,t);
            else g.DrawImage(figure,bounds);
            if(id>=Gift && id<=Bid) GameAccent(g,id,t);
            g.Restore(state);
            if(id>=Knock) GlassAccent(g,id,t);
            if(id==Surf) Wave(g,t,a,true,direction);
            if(id==Salvage) Fragment(g,t);
            if(id==Beacon) Route(g,t,a,true);
        }
        return result;
    }
    private static void Wave(Graphics g,float t,float a,bool front,float dir)
    {
        if(a<=0)return;
        var st=g.Save();
        if(dir<0){g.TranslateTransform(170,0);g.ScaleTransform(-1,1);}
        float x=16+51*Rise(t,.12f,.78f),lift=12*Sin(Math.PI*Rise(t,.2f,.84f));
        using(var crest=new Pen(Tint(front?Foam:Aqua,a*(front?.9f:.72f)),front?1.5f:2))
        using(var surf=new SolidBrush(Tint(Deep,.37f*a)))
        using(var wave=new GraphicsPath()) {
            float y=160-lift;
            wave.AddBezier(x,168,x+24,171,x+30,y+5,x+43,y-1);
            wave.AddBezier(x+43,y-1,x+55,y-8,x+63,y-3,x+60,y+1);
            wave.AddBezier(x+60,y+1,x+61,y-3,x+52,y-2,x+52,y+3);
            if(!front) {
                wave.AddBezier(x+52,y+3,x+53,165,x+66,171,x+85,168);
                wave.AddBezier(x+85,168,x+68,177,x+26,164,x,168);
                wave.CloseFigure();g.FillPath(surf,wave);
            } else {
                g.DrawPath(crest,wave);
                using(var trail=new Pen(Tint(Aqua,.72f*a),1.1f))
                    g.DrawBezier(trail,x+11,171,x+32,170,x+36,y+6,x+47,y+4);
            }
            for(int i=0;i<4;i++) {
                float q=(t*2+i*.25f)%1;
                using(var spray=new Pen(Tint(Aqua,a*Sin(Math.PI*q)),1.4f))
                    g.DrawLine(spray,x+45+23*q,154-lift-5*Sin(q*Math.PI)-2*i,x+48+23*q,153-lift-5*Sin(q*Math.PI)-2*i);
            }
        }
        g.Restore(st);
    }
    private static void Pool(Graphics g,float t,float a)
    {
        if(a<=0)return;
        for(int i=0;i<3;i++) {
            float q=(t*1.7f+i/3f)%1,r=8+27*q;
            using(var p=new Pen(Tint(i==1?Violet:Aqua,a*.78f*Sin(Math.PI*q)),1.25f))
                g.DrawArc(p,81-r,153-r*.18f,2*r,r*.36f,20+i*80,225);
        }
    }
    private static void Fragment(Graphics g,float t)
    {
        float progress=Rise(t,.17f,.47f),alpha=Arc(t,.12f,.22f,.36f,.49f);
        float x=81+6*progress+5*Sin(Math.PI*progress),y=149-58*progress;
        using(var fill=new SolidBrush(Tint(Aqua,.87f*alpha)))
        using(var edge=new Pen(Tint(Foam,alpha),1.2f)) {
            var gem=new[]{new PointF(x,y-5),new PointF(x+4,y),new PointF(x,y+6),new PointF(x-4,y)};
            g.FillPolygon(fill,gem);g.DrawPolygon(edge,gem);
        }
        float shine=Arc(t,.46f,.54f,.66f,.78f);
        for(int i=0;i<3;i++) {
            float q=(t*2+i*.32f)%1;
            Star(g,85+Cos(i*2.2)*(7+7*q),88+Sin(i*2.2)*(6+6*q),2.6f,shine*Sin(Math.PI*q));
        }
    }
    private static readonly PointF[] RoutePoints={new PointF(117,88),new PointF(125,79),new PointF(136,79),new PointF(150,64)};
    private static void Route(Graphics g,float t,float a,bool front)
    {
        if(a<=0)return;
        var end=RoutePoints[RoutePoints.Length-1];
        if(!front) {
            float q=(t*2.4f)%1,r=4+9*q;
            using(var p=new Pen(Tint(Violet,.82f*a*Sin(Math.PI*q)),1.25f))g.DrawEllipse(p,end.X-r,end.Y-r,2*r,2*r);
            return;
        }
        float reveal=3*Rise(t,.31f,.57f);
        using(var p=new Pen(Tint(Aqua,.90f*a),1.25f))
        using(var dot=new SolidBrush(Tint(Foam,a))) {
            for(int i=0;i<3;i++) {
                float q=Math.Max(0,Math.Min(1,reveal-i));
                if(q==0)break;
                var start=RoutePoints[i];var next=RoutePoints[i+1];
                var tip=new PointF(start.X+(next.X-start.X)*q,start.Y+(next.Y-start.Y)*q);
                g.DrawLine(p,start,tip);g.FillRectangle(dot,tip.X-1.35f,tip.Y-1.35f,2.7f,2.7f);
            }
        }
        if(t>.54f) {
            float pos=3*(1-Rise(t,.54f,.77f));int i=Math.Min(2,(int)pos);
            PointF u=RoutePoints[i],v=RoutePoints[i+1];float q=pos-i;
            Star(g,u.X+(v.X-u.X)*q,u.Y+(v.Y-u.Y)*q,3.6f,Arc(t,.54f,.58f,.75f,.82f));
        }
    }
    private static void Star(Graphics g,float x,float y,float r,float alpha)
    {
        using(var p=new Pen(Tint(Foam,alpha),1.25f)) {
            g.DrawLine(p,x-r,y,x+r,y);g.DrawLine(p,x,y-r,x,y+r);
        }
    }
}
