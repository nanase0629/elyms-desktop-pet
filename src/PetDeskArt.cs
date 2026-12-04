using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Coordinates are on the original 1254px painting. The seated player faces us,
// so D is on the viewer's left and the space bar is nearest her body.
internal static class PetDeskKeys
{
    internal static readonly Point[] Centers={
        new Point(956,1163),new Point(884,1163),new Point(813,1163),
        new Point(950,1121),new Point(880,1121),new Point(811,1121),new Point(880,1079)
    };
    internal static readonly string[] Labels={"⇧","W","⌃","A","S","D",""};
    internal static readonly Point Rest=new Point(880,1121);
}

internal sealed class PetDeskArt : IDisposable
{
    private Bitmap atlas,armSheet,body;
    private PetDeskSleeve mouseArm,keyArm;
    private PetDeskFace face;
    private Size size;
    private float scale,left,top;
    private RectangleF Box(float x,float y,float w,float h){return new RectangleF(left+x*scale,top+y*scale,w*scale,h*scale);}

    private static void Quality(Graphics g){
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.SmoothingMode=SmoothingMode.AntiAlias;
    }
    internal static RectangleF ArtworkBounds(Size target){
        float unit=Math.Min(target.Width/170f,target.Height/190f);
        // The desk painting is a seated portrait. Match its head to the idle
        // sprite and register the desk edge to that sprite's standing surface.
        float side=131*unit;
        return new RectangleF((target.Width-side)/2+3.5f*unit,
            (target.Height-190*unit)/2+169*unit-side,side,side);
    }
    private void Prepare(Size target){
        if(body!=null && target==size)return;
        if(atlas==null)atlas=PetShortcutIcons.ReadBitmap("InputDesk.png");
        if(armSheet==null)armSheet=PetShortcutIcons.ReadBitmap("InputArms.png");
        DropSize();size=target;
        RectangleF bounds=ArtworkBounds(size);
        scale=bounds.Width/1254;left=bounds.X;top=bounds.Y;
        body=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(body)){
            Quality(g);g.DrawImage(atlas,Box(0,0,1254,1254),new Rectangle(0,0,1254,1254),GraphicsUnit.Pixel);
            using(var ink=new SolidBrush(Color.FromArgb(202,78,66,102)))
            using(var font=new Font("Segoe UI",Math.Max(1,19*scale),FontStyle.Bold,GraphicsUnit.Pixel))
            using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
                for(int i=0;i<6;i++){
                    var p=PetDeskKeys.Centers[i];
                    var state=g.Save();
                    g.TranslateTransform(left+p.X*scale,top+p.Y*scale);g.RotateTransform(180);
                    g.DrawString(PetDeskKeys.Labels[i],font,ink,new RectangleF(-24*scale,-14*scale,48*scale,28*scale),format);
                    g.Restore(state);
                }
            }
        }
        mouseArm=new PetDeskSleeve(armSheet,false,scale);
        keyArm=new PetDeskSleeve(armSheet,true,scale);
        face=new PetDeskFace(atlas,bounds);
    }

    internal Bitmap Draw(Size target,PetDeskMotion pose,long now){
        Prepare(target);
        var result=body.Clone(new Rectangle(Point.Empty,size),PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(result)){
            Quality(g);
            face.Draw(g,pose,now%4870>=4690 && now%4870<4820);
            for(int i=0;i<7;i++)if((pose.LitKeys&(1<<i))!=0){
                Point p=PetDeskKeys.Centers[i];
                float w=i==6?166:44;
                using(var lit=new SolidBrush(Color.FromArgb(92,138,229,230)))
                    g.FillRectangle(lit,Box(p.X-w/2,p.Y-7,w,14));
                using(var pen=new Pen(Color.FromArgb(235,106,209,227),Math.Max(.7f,4*scale)))
                    g.DrawLine(pen,left+(p.X-w/2)*scale,top+(p.Y+11)*scale,left+(p.X+w/2)*scale,top+(p.Y+11)*scale);
            }
            // Her desk faces the user. Turn motion on the tabletop through
            // 180 degrees, including the directional drawing and feedback.
            float handX=-pose.MouseX,handY=-pose.MouseY;
            float mx=handX*36,my=handY*16;
            float press=2*Math.Max(pose.LeftClick,pose.RightClick)-pose.Scroll;
            g.DrawImageUnscaled(mouseArm.Render(handX,handY,mx,my+press),
                (int)Math.Round(left+172*scale),(int)Math.Round(top+868*scale));
            g.DrawImageUnscaled(keyArm.Render(pose.KeyX/69,pose.KeyY/42,pose.KeyX,pose.KeyY-4*(1-pose.Pressure)),
                (int)Math.Round(left+684*scale),(int)Math.Round(top+868*scale));
            DrawMouseFeedback(g,pose,335+mx,1131+my+press);
        }
        return result;
    }
    private void DrawMouseFeedback(Graphics g,PetDeskMotion pose,float x,float y){
        float amount=Math.Max(pose.LeftClick,pose.RightClick);
        if(amount>.01f){
            bool right=pose.RightClick>pose.LeftClick;
            var color=right?Color.FromArgb(255,164,217):Color.FromArgb(114,236,248);
            using(var pen=new Pen(Color.FromArgb((int)(amount*242),color),Math.Max(1,6*scale)))
                g.DrawArc(pen,Box(x-54,y-29,110,76),right?83:3,94);
        }
        if(Math.Abs(pose.Scroll)>.03f){
            float tip=pose.Scroll>0?13:-13;
            var center=new PointF(left+x*scale,top+(y-24)*scale);
            using(var pen=new Pen(Color.FromArgb((int)(240*Math.Abs(pose.Scroll)),191,246,247),Math.Max(1,7*scale))){
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawLines(pen,new[]{new PointF(center.X-13*scale,center.Y),new PointF(center.X,center.Y+tip*scale),new PointF(center.X+13*scale,center.Y)});
            }
        }
    }
    private void DropSize(){
        if(body!=null)body.Dispose();body=null;
        if(mouseArm!=null)mouseArm.Dispose();if(keyArm!=null)keyArm.Dispose();
        mouseArm=keyArm=null;
        if(face!=null)face.Dispose();face=null;
    }
    public void Dispose(){
        DropSize();if(atlas!=null)atlas.Dispose();if(armSheet!=null)armSheet.Dispose();atlas=armSheet=null;
    }
}
