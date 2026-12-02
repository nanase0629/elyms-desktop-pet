using System;
using System.Drawing;

internal sealed partial class PetPoseSheet
{
    internal const int Gift=34, MysteryCall=35, Selfie=36, Bid=37;

    private static void GameMotion(int id,float t,out float dx,out float dy,out float tilt)
    {
        float prep=Arc(t,.12f,.25f,.30f,.46f);
        float show=Arc(t,.32f,.49f,.68f,.84f);
        dx=dy=tilt=0;
        switch(id) {
            case Gift:
                dx=-2*prep+2*show;
                dy=-1.2f*prep+2.8f*show;
                tilt=-2.5f*prep+2.0f*show;
                break;
            case MysteryCall:
                // Two small rings, then hold still to listen.
                float ring=Arc(t,.16f,.20f,.28f,.32f)*Sin((t-.16f)*87);
                dx=.85f*ring;
                tilt=.55f*ring-2.3f*show+.9f*Arc(t,.53f,.57f,.61f,.65f);
                break;
            case Selfie:
                dx=1.5f*prep-2.4f*show;
                dy=-2.3f*show;
                tilt=2*prep-3.3f*show;
                break;
            case Bid:
                float bounce=Sin(Math.PI*Rise(t,.32f,.53f));
                dy=2*prep-4.8f*bounce-1.8f*show;
                tilt=-1.9f*prep+2.6f*show;
                break;
        }
    }

    private static void GameAccent(Graphics g,int id,float t)
    {
        switch(id) {
            case Gift:
                // The ribbon catches the light as the parcel reaches the viewer.
                Star(g,102,111,2.8f,Arc(t,.47f,.52f,.55f,.61f));
                Star(g,78,120,1.8f,Arc(t,.53f,.58f,.61f,.67f));
                break;
            case MysteryCall:
                for(int i=0;i<2;i++) {
                    float q=(t-.14f-i*.09f)/.11f;
                    if(q<=0 || q>=1) continue;
                    float radius=7+7*q;
                    using(var p=new Pen(Tint(Aqua,.90f*Sin(Math.PI*q)),1.45f))
                        g.DrawArc(p,66-radius,92-radius,2*radius,2*radius,145,68);
                }
                break;
            case Selfie:
                float focus=Arc(t,.36f,.46f,.57f,.65f);
                if(focus>0) {
                    float close=3*Rise(t,.36f,.53f);
                    using(var pen=new Pen(Tint(Violet,.88f*focus),1.3f)) {
                        for(int i=0;i<4;i++) {
                            int sx=i%2==0?1:-1,sy=i<2?1:-1;
                            float x=88-sx*(24-close),y=69-sy*(19-close);
                            g.DrawLines(pen,new[]{new PointF(x+sx*5,y),new PointF(x,y),new PointF(x,y+sy*5)});
                        }
                    }
                }
                Star(g,48,57,3.4f,Arc(t,.536f,.553f,.565f,.594f));
                break;
            case Bid:
                float up=Arc(t,.47f,.51f,.55f,.65f);
                if(up>0) {
                    using(var p=new Pen(Tint(Aqua,up),1.5f)) {
                        g.DrawLine(p,40,49,36,48);
                        g.DrawLine(p,43,42,40,39);
                        g.DrawLine(p,50,39,49,36);
                    }
                }
                break;
        }
    }
}
