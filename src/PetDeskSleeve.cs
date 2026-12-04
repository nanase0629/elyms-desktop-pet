using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Each side has nine painted directions and registered inbetweens. All cells
// share wrist coordinates. Mixing there keeps one outline even during reversals.
internal sealed class PetDeskSleeve : IDisposable
{
    private const int Grid=9,TileWidth=211,TileHeight=178;
    private readonly Bitmap atlas,frame,stage;
    private readonly int bank,width,height;
    private readonly float sx,sy;
    private readonly byte[][] cells=new byte[Grid*Grid][];
    private readonly Queue<int> loaded=new Queue<int>();
    private readonly int capacity;
    private readonly byte[] ink;
    private readonly short[] fingerMotion;
    private int motionCell=-1;
    private int lastX=-1,lastY=-1;
    private int lastDx=int.MinValue,lastDy=int.MinValue;

    internal PetDeskSleeve(Bitmap atlas,bool keyboard,float scale){
        this.atlas=atlas;bank=keyboard?Grid:0;
        int displayWidth=Math.Max(2,(int)Math.Round(422*scale)),displayHeight=Math.Max(2,(int)Math.Round(356*scale));
        width=Math.Min(TileWidth,displayWidth*3);height=Math.Min(TileHeight,displayHeight*3);
        sx=width/422f;sy=height/356f;
        frame=new Bitmap(displayWidth,displayHeight,PixelFormat.Format32bppPArgb);
        stage=displayWidth==width && displayHeight==height?frame:new Bitmap(width,height,PixelFormat.Format32bppPArgb);
        ink=new byte[width*height*4];
        if(keyboard)fingerMotion=new short[ink.Length];
        capacity=Math.Max(12,Math.Min(cells.Length,6*1024*1024/ink.Length));
    }
    private byte[] Cell(int row,int col){
        int index=row*Grid+col;
        if(cells[index]!=null)return cells[index];
        var bytes=new byte[ink.Length];
        var area=new Rectangle(0,0,width,height);
        using(var scaled=new Bitmap(width,height,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(scaled)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(atlas,area,new Rectangle(col*TileWidth,(row+bank)*TileHeight,TileWidth,TileHeight),GraphicsUnit.Pixel);
            }
            var bits=scaled.LockBits(area,ImageLockMode.ReadOnly,scaled.PixelFormat);
            try{for(int i=0;i<height;i++)Marshal.Copy(IntPtr.Add(bits.Scan0,i*bits.Stride),bytes,i*width*4,width*4);}
            finally{scaled.UnlockBits(bits);}
        }
        if(loaded.Count==capacity)cells[loaded.Dequeue()]=null;
        loaded.Enqueue(index);
        cells[index]=bytes;return bytes;
    }
    private static int Coordinate(float normalized){
        return (int)Math.Round((Math.Max(-1,Math.Min(1,normalized))+1)*(Grid-1)*128);
    }
    private void Select(int u,int v){
        if(u==lastX && v==lastY)return;
        lastX=u;lastY=v;
        if(u%256==0 && v%256==0){Buffer.BlockCopy(Cell(v/256,u/256),0,ink,0,ink.Length);return;}
        int col=Math.Min(u/256,Grid-2),row=Math.Min(v/256,Grid-2),right=col+1,down=row+1;
        int fx=u-col*256,fy=v-row*256;
        var a=Cell(row,col);var b=fx==0?a:Cell(row,right);
        var c=fy==0?a:Cell(down,col);var d=fy==0?b:fx==0?c:Cell(down,right);
        int wd=(fx*fy+128)>>8,wb=fx-wd,wc=fy-wd,wa=256-wb-wc-wd;
        if(fingerMotion!=null){
            PrepareFingerMotion(row*(Grid-1)+col);
            BlendFingers(a,b,c,d,fx,fy,wa,wb,wc,wd);return;
        }
        for(int i=0;i<ink.Length;i++)ink[i]=(byte)((a[i]*wa+b[i]*wb+c[i]*wc+d[i]*wd+128)>>8);
    }
    private static class KeyCalibration {
        internal static readonly short[] Table=Load();
        private static short[] Load(){
            using(var s=typeof(PetDeskSleeve).Assembly.GetManifestResourceStream("InputKeyMotion.bin"))
            using(var r=new System.IO.BinaryReader(s)){
                var values=new short[64*17*17*4];
                for(int i=0;i<values.Length;i++)values[i]=r.ReadInt16();
                return values;
            }
        }
    }
    private void PrepareFingerMotion(int cell){
        if(motionCell==cell)return;motionCell=cell;
        var table=KeyCalibration.Table;
        for(int row=0;row<height;row++){
            float gy=(row+.5f)*16/height;int iy=(int)gy;float fy=gy-iy;
            for(int col=0;col<width;col++){
                float gx=(col+.5f)*16/width;int ix=(int)gx;float fx=gx-ix;
                int src=((cell*17+iy)*17+ix)*4,dst=(row*width+col)*4;
                for(int k=0;k<4;k++,src++){
                    float ab=table[src]+fx*(table[src+4]-table[src]);
                    float cd=table[src+68]+fx*(table[src+72]-table[src+68]);
                    fingerMotion[dst+k]=(short)Math.Round((ab+(cd-ab)*fy)*32*((k&1)==0?sx:sy));
                }
            }
        }
    }
    private unsafe uint Sample(byte* src,int x,int y){
        int col=x>>8,row=y>>8;
        if(col<0 || col>=width-1 || row<0 || row>=height-1)return 0;
        src+=(row*width+col)*4;
        int fx=x&255,fy=y&255,d=(fx*fy+128)>>8,b=fx-d,c=fy-d,a=256-b-c-d;
        uint result=0;
        for(int k=0;k<4;k++,src++)
            result|=(uint)((src[0]*a+src[4]*b+src[width*4]*c+src[width*4+4]*d+128)>>8)<<(8*k);
        return result;
    }
    private unsafe void BlendFingers(byte[] a,byte[] b,byte[] c,byte[] d,int fx,int fy,int wa,int wb,int wc,int wd){
        fixed(byte* pa=a,pb=b,pc=c,pd=d,target=ink)
        fixed(short* motion=fingerMotion){
            for(int row=0;row<height;row++)for(int col=0;col<width;col++){
                int i=(row*width+col)*4;short* m=motion+i;
                int x=(col<<8)-((m[0]*fx+m[2]*fy)>>8),y=(row<<8)-((m[1]*fx+m[3]*fy)>>8);
                uint sa=wa==0?0:Sample(pa,x,y),sb=wb==0?0:Sample(pb,x+m[0],y+m[1]);
                uint sc=wc==0?0:Sample(pc,x+m[2],y+m[3]),sd=wd==0?0:Sample(pd,x+m[0]+m[2],y+m[1]+m[3]);
                for(int k=0;k<4;k++,sa>>=8,sb>>=8,sc>>=8,sd>>=8)
                    target[i+k]=(byte)(((int)(sa&255)*wa+(int)(sb&255)*wb+(int)(sc&255)*wc+(int)(sd&255)*wd+128)>>8);
            }
        }
    }
    // The join and upper sleeve are fixed. The elbow picks up part of the
    // reach; the cuff, glove and mouse travel together in wrist space.
    private static float Influence(float worldY){
        float t=Math.Max(0,Math.Min(1,(worldY-913)/150f));
        return t*t*(3-2*t);
    }
    internal unsafe Bitmap Render(float x,float y,float dx,float dy){
        int u=Coordinate(x),v=Coordinate(y);
        int px=(int)Math.Round(dx*sx*64),py=(int)Math.Round(dy*sy*64);
        if(u==lastX && v==lastY && px==lastDx && py==lastDy)return frame;
        Select(u,v);lastDx=px;lastDy=py;
        var bits=stage.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,stage.PixelFormat);
        try{fixed(byte* src=ink){
            for(int row=0;row<height;row++){
                float world=868+(row+.5f)/sy,source=world;
                // Invert the elbow curve per row, including when the hand is lifting.
                for(int n=0;n<5;n++)source=world-dy*Influence(source);
                float yy=row+(source-world)*sy,xx=-dx*sx*Influence(source);
                int y0=(int)Math.Floor(yy),offset=(int)Math.Floor(xx);
                int fx=(int)((xx-offset)*256),fy=(int)((yy-y0)*256);
                int from=Math.Max(0,-offset),until=Math.Min(width,width-1-offset);
                uint* dst=(uint*)((byte*)bits.Scan0+row*bits.Stride);
                if(y0<0 || y0>=height-1 || until<=from){
                    for(int col=0;col<width;col++)dst[col]=0;
                    continue;
                }
                for(int col=0;col<from;col++)dst[col]=0;
                for(int col=until;col<width;col++)dst[col]=0;
                byte* pixels=src+4*(y0*width+from+offset);
                byte* output=(byte*)(dst+from);
                int w11=(fx*fy+128)>>8,w10=fx-w11,w01=fy-w11,w00=256-w10-w01-w11;
                for(int i=0;i<(until-from)*4;i++,pixels++,output++)
                    *output=(byte)((pixels[0]*w00+pixels[4]*w10+pixels[width*4]*w01+pixels[width*4+4]*w11+128)>>8);
            }
        }}finally{stage.UnlockBits(bits);}
        if(stage!=frame)using(var g=Graphics.FromImage(frame)){
            g.CompositingMode=CompositingMode.SourceCopy;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.DrawImage(stage,new Rectangle(0,0,frame.Width,frame.Height),0,0,width,height,GraphicsUnit.Pixel);
        }
        return frame;
    }
    public void Dispose(){if(stage!=frame)stage.Dispose();frame.Dispose();}
}
