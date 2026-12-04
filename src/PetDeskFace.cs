using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Sample the original portrait, including its painted blink. The neck anchors
// the head turn and the iris displacement falls to zero at each eye socket.
internal sealed class PetDeskFace : IDisposable
{
    private readonly int x,y,textureWidth,textureHeight;
    private readonly float left,top,scale,textureScale;
    private readonly Bitmap frame;
    private readonly byte[] open,closed;
    private int oldEx=int.MinValue,oldEy,oldHx,oldHy;
    private bool oldBlink;

    internal PetDeskFace(Bitmap atlas,RectangleF art){
        scale=art.Width/1254;left=art.Left;top=art.Top;
        x=(int)Math.Floor(left);y=(int)Math.Floor(top-36*scale);
        frame=new Bitmap((int)Math.Ceiling(art.Right)-x,(int)Math.Ceiling(top+760*scale)-y,PixelFormat.Format32bppPArgb);
        textureScale=Math.Min(1,scale*1.5f);
        textureWidth=(int)Math.Ceiling(1254*textureScale)+2;
        textureHeight=(int)Math.Ceiling(772*textureScale)+2;
        using(var texture=new Bitmap(textureWidth,textureHeight,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(texture)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(atlas,new RectangleF(1,1,1254*textureScale,1254*textureScale),new Rectangle(0,0,1254,1254),GraphicsUnit.Pixel);
                open=Read(texture);
                g.DrawImage(atlas,new RectangleF(1+444*textureScale,1+442*textureScale,391*textureScale,175*textureScale),
                    new Rectangle(0,1254,391,175),GraphicsUnit.Pixel);
                closed=Read(texture);
            }
        }
    }
    private static byte[] Read(Bitmap bitmap){
        var data=new byte[bitmap.Width*bitmap.Height*4];
        var bits=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,bitmap.PixelFormat);
        try{for(int row=0;row<bitmap.Height;row++)Marshal.Copy(IntPtr.Add(bits.Scan0,row*bits.Stride),data,row*bitmap.Width*4,bitmap.Width*4);}
        finally{bitmap.UnlockBits(bits);}
        return data;
    }
    private static float Smooth(float t){t=Math.Max(0,Math.Min(1,t));return t*t*(3-2*t);}
    private void MoveIris(ref float u,ref float v,float eyeX,float eyeY){
        bool nearLeft=u<648;
        float cx=nearLeft?560:737,cy=nearLeft?544:521;
        float nx=(u-cx)/55f,ny=(v-cy+(u-cx)*.09f)/34f;
        float weight=1-Smooth((nx*nx+ny*ny-.20f)/.80f);
        u-=eyeX*13*weight;v-=eyeY*7*weight;
    }
    internal void Draw(Graphics g,PetDeskMotion motion,bool blink){
        int ex=blink?0:(int)Math.Round(motion.EyeX*128),ey=blink?0:(int)Math.Round(motion.EyeY*128);
        int hx=(int)Math.Round(motion.HeadX*128),hy=(int)Math.Round(motion.HeadY*128);
        if(ex!=oldEx || ey!=oldEy || hx!=oldHx || hy!=oldHy || blink!=oldBlink){
            Paint(ex/128f,ey/128f,hx/128f,hy/128f,blink);
            oldEx=ex;oldEy=ey;oldHx=hx;oldHy=hy;oldBlink=blink;
        }
        var mode=g.CompositingMode;
        g.CompositingMode=CompositingMode.SourceCopy;
        g.DrawImageUnscaled(frame,x,y);
        g.CompositingMode=mode;
    }
    private unsafe void Paint(float eyeX,float eyeY,float headX,float headY,bool blink){
        var bits=frame.LockBits(new Rectangle(0,0,frame.Width,frame.Height),ImageLockMode.WriteOnly,frame.PixelFormat);
        try{fixed(byte* src=blink?closed:open){
            for(int row=0;row<frame.Height;row++){
                float py=(y+row+.5f-top)/scale;
                float turn=1-Smooth((py-622)/126);
                double tilt=headX*.026*turn;
                float cos=(float)Math.Cos(tilt),sin=(float)Math.Sin(tilt);
                float px=(x+.5f-left)/scale-643-headX*13*turn;
                float yy=py-680-headY*16*turn;
                float startX=643+cos*px+sin*yy,startY=680-sin*px+cos*yy;
                float stepX=cos/scale,stepY=-sin/scale;
                byte* dst=(byte*)bits.Scan0+row*bits.Stride;
                for(int col=0;col<frame.Width;col++,dst+=4){
                    float u=startX+col*stepX,v=startY+col*stepY;
                    if(!blink && v>482 && v<580 && u>504 && u<795)MoveIris(ref u,ref v,eyeX,eyeY);
                    float tx=u*textureScale+.5f,ty=v*textureScale+.5f;
                    if(tx<0 || ty<0 || tx>=textureWidth-1 || ty>=textureHeight-1){*(uint*)dst=0;continue;}
                    int ix=(int)tx,iy=(int)ty,fx=(int)((tx-ix)*256),fy=(int)((ty-iy)*256);
                    int d=(fx*fy+128)>>8,b=fx-d,c=fy-d,a=256-b-c-d;
                    byte* p=src+(iy*textureWidth+ix)*4;
                    for(int k=0;k<4;k++,p++)dst[k]=(byte)((p[0]*a+p[4]*b+p[textureWidth*4]*c+p[textureWidth*4+4]*d+128)>>8);
                }
            }
        }}finally{frame.UnlockBits(bits);}
    }
    public void Dispose(){frame.Dispose();}
}
