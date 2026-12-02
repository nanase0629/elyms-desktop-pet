using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// The hands, hand-held props and legs have their own ink. A joint moves that
// ink continuously; exposing the face never requires replacing the body.
internal sealed class PetPlayPuppet : IDisposable
{
    private Bitmap atlas;
    private readonly ImageAttributes sampling=new ImageAttributes();
    internal PetPlayPuppet() {sampling.SetWrapMode(WrapMode.TileFlipXY);}
    public void Dispose() {if(atlas!=null)atlas.Dispose();sampling.Dispose();}
    private static float Sin(double r) {return (float)Math.Sin(r);}
    private static float Cos(double r) {return (float)Math.Cos(r);}
    private struct Arm
    {
        internal PointF Joint;
        internal float Angle,Reach;
        internal PointF Tip(float x,float y)
        {
            double r=Angle*Math.PI/180;
            float u=x-Joint.X,v=(y-Joint.Y)*Reach;
            return new PointF(Joint.X+u*Cos(r)-v*Sin(r),Joint.Y+u*Sin(r)+v*Cos(r));
        }
    }
    private static Arm GetArm(int j,int side,float pose,float activity,float time)
    {
        if(j==2)return new Arm {Joint=new PointF(side<0?73:105,113),
            Angle=side*activity*(side<0?3*Sin(time*2.55):9*Sin((time-1.45f)*2*Math.PI/2.45f))+
                side*(side<0?8:28)*pose,Reach=1};
        return new Arm {Joint=new PointF(side<0?76:101,106),
            Angle=-side*(side<0?43:38)*(1-pose)+side*3*Sin(time*3)*pose,
            Reach=1.53f-.53f*pose};
    }
    private void Band(Graphics g,int col,int layer,RectangleF box,PointF a,PointF b,PointF c)
    {
        g.DrawImage(atlas,new[]{a,b,c},new RectangleF(col*340+box.X*2,layer*380+box.Y*2,box.Width*2,box.Height*2),
            GraphicsUnit.Pixel,sampling);
    }
    private void Leg(Graphics g,int j,int side,float kneeX,float kneeY,float footX,float footY)
    {
        // Both affine sections share their knee line while hip and ankle travel on different arcs.
        const float x=62,w=49,hip=124,knee=144,bottom=171;
        int layer=side<0?3:4;
        Band(g,j,layer,new RectangleF(x,hip,w,knee-hip),new PointF(x,hip),new PointF(x+w,hip),
            new PointF(x+kneeX,knee+kneeY));
        Band(g,j,layer,new RectangleF(x,knee,w,bottom-knee),new PointF(x+kneeX,knee+kneeY),
            new PointF(x+w+kneeX,knee+kneeY),new PointF(x+footX,bottom+footY));
    }
    internal Bitmap Draw(int id,Size size,float time,float weight,float pose,float phase)
    {
        if(atlas==null)using(var stream=typeof(PetPlayPuppet).Assembly.GetManifestResourceStream("play-parts.png"))
            using(var source=new Bitmap(stream))atlas=new Bitmap(source);
        int j=id-PetPlayground.Swing;
        var result=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(result)) {
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            float scale=Math.Min(size.Width/170f,size.Height/190f);
            g.TranslateTransform((size.Width-170*scale)/2,(size.Height-190*scale)/2);g.ScaleTransform(scale,scale);
            if(j==3) {
                g.TranslateTransform(87,168);g.RotateTransform(weight*(1.4f*Sin(time*2.6)+2.6f*pose));
                g.TranslateTransform(-87,-168);
            }
            Band(g,j,0,new RectangleF(0,0,170,190),PointF.Empty,new PointF(170,0),new PointF(0,190));
            if(j==0 || j==2) {
                float openness=j==0?weight*(.5f+.5f*phase):pose;
                float cx=j==0?86.7f:89.7f,cy=j==0?82.9f:87.5f;
                var mouth=new RectangleF(j==0?81.1f:82.6f,j==0?80.3f:80f,12,10);
                float w=j==0?4.6f+1.4f*openness:1.65f+4.35f*openness;
                float h=j==0?1.0f+3.8f*openness:2.55f+2.4f*openness;
                Band(g,j,5,mouth,new PointF(cx-w,cy-h),new PointF(cx+w,cy-h),new PointF(cx-w,cy+h));
            }
            for(int side=-1;side<=1;side+=2) {
                if(j==0) {
                    float lift=weight*(.5f+.5f*Sin(time*2.85+.56+side*.17));
                    float kick=-11*lift+2.6f*phase*weight;
                    Leg(g,j,side,kick*.32f,-3*lift,kick,-10*lift);
                }
                if(j>0) {
                    var arm=GetArm(j,side,pose,weight,time);
                    var box=new RectangleF(39,73,94,59);
                    Band(g,j,side<0?1:2,box,arm.Tip(box.Left,box.Top),arm.Tip(box.Right,box.Top),arm.Tip(box.Left,box.Bottom));
                }
            }
        }
        return result;
    }
}
