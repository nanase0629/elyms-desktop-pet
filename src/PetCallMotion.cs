using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class PetCallMotion
{
    // Use the pose shown this frame as the origin of the incoming envelope.
    private static unsafe bool Face(Bitmap scene,out PointF center,out float tilt){
        center=PointF.Empty;tilt=0;int w=scene.Width,h=scene.Height,step=Math.Max(1,w/130);
        var data=scene.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{
            int crown=-1,streak=0;long hairX=0,hairCount=0;
            for(int y=step;y<h*.69f;y+=step){
                byte* p=(byte*)data.Scan0+y*data.Stride;int n=0;long sum=0;
                for(int x=0;x<w;x+=step){
                    byte* c=p+4*x;
                    if(c[3]>220 && c[2]>120 && c[0]-c[2]>3 && c[0]-c[1]>4 && Math.Abs(c[2]-c[1])<15){n++;sum+=x;}
                }
                if(crown<0){
                    streak=n*step>w*.14f?streak+1:0;
                    if(streak>=3)crown=y-2*step;
                }
                if(crown>=0){hairX+=sum;hairCount+=n;if(y-crown>h*.085f)break;}
            }
            if(crown<0 || hairCount==0)return false;
            float headX=hairX/(float)hairCount,headY=crown+h*.20f;
            int left=Math.Max(0,(int)(headX-w*.17f)),right=Math.Min(w,(int)(headX+w*.17f));
            int first=Math.Max(0,(int)(headY-h*.07f)),last=Math.Min(h,(int)(headY+h*.09f)),best=0,row=first;
            int[] weights=new int[(last-first)/step+1];
            for(int y=first;y<last;y+=step){
                byte* p=(byte*)data.Scan0+y*data.Stride;
                for(int x=left;x<right;x+=step)if(Skin(p+4*x))weights[(y-first)/step]++;
            }
            // Only sample the upper face, outside the handset and hands.
            int firstBand=-1;
            for(int i=0;i<weights.Length;i++){
                int score=weights[i]*2+(i>0?weights[i-1]:0)+(i+1<weights.Length?weights[i+1]:0);
                if(firstBand<0 && score*step>=w*.32f)firstBand=i;
                if(firstBand>=0 && (i-firstBand)*step>h*.09f)break;
                if(score>best){best=score;row=first+i*step;}
            }
            if(best*step<w*.21){center=new PointF(headX,headY);return true;}
            double sx=0,sy=0,xx=0,xy=0,count=0;
            for(int y=Math.Max(0,row-h/19);y<Math.Min(h,row+h/19+1);y+=step){
                byte* p=(byte*)data.Scan0+y*data.Stride;
                for(int x=left;x<right;x+=step)if(Skin(p+4*x)){sx+=x;sy+=y;xx+=(double)x*x;xy+=(double)x*y;count++;}
            }
            if(count<2)return false;
            center=new PointF((float)(sx/count),(float)(sy/count));
            tilt=(float)Math.Max(-18,Math.Min(18,Math.Atan2(xy-sx*sy/count,Math.Max(1,xx-sx*sx/count))*180/Math.PI));
            return true;
        }finally{scene.UnlockBits(data);}
    }
    private static unsafe bool Skin(byte* p){return p[3]>215 && p[2]>173 && p[1]>122 && p[2]-p[1]>8 && p[2]-p[0]>7 && p[1]>=p[0]-13;}
    internal const int CallMs=3400;
    internal static int ActionId{get{return PetActions.All.Length+2;}}
    internal static void DrawCall(Bitmap scene,long callMs){
        if(callMs<0 || callMs>=CallMs)return;
        PointF face;float tilt;if(!Face(scene,out face,out tilt))return;
        using(var g=Graphics.FromImage(scene)){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform(face.X,face.Y);
            float unit=Math.Min(scene.Width/170f,scene.Height/190f);g.ScaleTransform(unit,unit);
            g.RotateTransform(tilt*.4f);
            double t=callMs/(double)CallMs;
            if(t<.22){
                using(var light=new Pen(Color.FromArgb((int)(110+120*Math.Pow(Math.Sin(t*9*Math.PI),2)),253,217,142),1.3f)){
                    light.StartCap=light.EndCap=LineCap.Round;
                    g.DrawArc(light,-34,-5,12,15,190,68);g.DrawArc(light,-31,-3,9,12,195,52);}
            }else{
                double flight=Math.Min(1,(t-.22)/.41),leave=Math.Max(0,(t-.83)/.17);
                float eased=(float)(flight*flight*(3-2*flight));
                float x=-24+36*eased,y=(float)(9-13*Math.Sin(Math.PI*flight)+15*eased+3*leave);
                float scale=(float)Math.Min(1,(t-.22)*12)*(float)(1-leave*leave);
                if(scale>.01f){g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
                    g.RotateTransform((float)(-9-17*Math.Sin(2*Math.PI*flight)));
                    DrawLetter(g,(float)Math.Max(0,Math.Min(1,(t-.59)/.17)));}
            }
        }
    }
    private static void DrawLetter(Graphics g,float open){
        // The folded stationery is drawn on the transparent character frame.
        // The flap lifts before the edge of the note slides into view.
        var blush=Color.FromArgb(231,206,222);var fold=Color.FromArgb(147,114,155);
        using(var paper=new LinearGradientBrush(new RectangleF(-10,-7,20,16),Color.FromArgb(255,251,240),blush,82))
        using(var seam=new Pen(fold,.85f))
        using(var inner=new SolidBrush(Color.FromArgb(222,196,220)))
        using(var ivory=new SolidBrush(Color.FromArgb(255,252,243)))
        using(var seal=new SolidBrush(Color.FromArgb(170,99,148)))
        using(var path=new GraphicsPath()){
            seam.LineJoin=LineJoin.Round;seam.StartCap=seam.EndCap=LineCap.Round;
            PointF left=new PointF(-10,-5),right=new PointF(10,-5),tip=new PointF(.5f,1.6f-13*open);
            var flap=new[]{left,tip,right};
            if(tip.Y<-5){g.FillPolygon(inner,flap);g.DrawPolygon(seam,flap);}
            if(open>.45f){
                float lift=(open-.45f)*7;var note=new RectangleF(-7.5f,-5-lift,15,7);
                g.FillRectangle(ivory,note);g.DrawLine(seam,-5.7f,note.Y+2,1,note.Y+2);
            }
            path.AddLine(left,right);path.AddLine(10,-5,10,5.8f);path.AddBezier(10,5.8f,10,7,9.6f,7,8.5f,7);
            path.AddLine(8.5f,7,-8.5f,7);path.AddBezier(-8.5f,7,-9.8f,7,-10,6.8f,-10,5.8f);path.CloseFigure();
            g.FillPath(paper,path);g.DrawPath(seam,path);
            g.DrawLine(seam,-9,5.8f,-3,.9f);g.DrawLine(seam,9,5.8f,3,.9f);
            if(tip.Y>=-5){g.FillPolygon(ivory,flap);g.DrawLines(seam,flap);g.FillEllipse(seal,tip.X-1.3f,tip.Y-1,2.6f,2.1f);}
        }
    }
}
