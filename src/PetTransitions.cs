using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;

// Both inputs are rendered at the native window size. The maps describe motion in logical
// coordinates, so the same gesture retains its detail on every monitor and pet size.
internal static class PetTransitions
{
    private const int MapWidth=PetInkField.Columns, MapHeight=PetInkField.Rows, MapSize=MapWidth*MapHeight*4;
    private static readonly Lazy<byte[]> Maps=new Lazy<byte[]>(()=>Load("action-flow.gz",24+24*10*MapSize));
    private const int HeldMapStart=30*3+2;
    private static readonly Lazy<byte[]> BeatMaps=new Lazy<byte[]>(()=>Load("beat-flow.gz",(HeldMapStart+2)*MapSize));

    internal static byte[] Load(string name,int length)
    {
        byte[] maps=new byte[length];
        using(var resource=typeof(PetTransitions).Assembly.GetManifestResourceStream(name))
        using(var data=new GZipStream(resource,CompressionMode.Decompress)) {
            int offset=0;
            while(offset<maps.Length) {
                int count=data.Read(maps,offset,maps.Length-offset);
                if(count==0) throw new InvalidDataException("Incomplete animation motion maps");
                offset+=count;
            }
        }
        return maps;
    }
    internal static int RecoveryIndex(int id) {return Maps.Value[id-6];}

    // Ease on and off the key drawing, leaving most of the time for even motion.
    internal static float Travel(float fraction)
    {
        const float ramp=.18f;
        float t=Math.Max(0,Math.Min(1,fraction));
        if(t<ramp)return t*t/(2*ramp*(1-ramp));
        if(t>1-ramp)return 1-(1-t)*(1-t)/(2*ramp*(1-ramp));
        return (t-ramp/2)/(1-ramp);
    }

    private static unsafe byte[] Luminance(Bitmap frame)
    {
        var values=new byte[MapWidth*MapHeight];
        float scale=Math.Min(frame.Width/170f,frame.Height/190f);
        float width=170*scale,height=190*scale;
        using(var small=new Bitmap(MapWidth,MapHeight,PixelFormat.Format32bppPArgb)) {
            using(var g=Graphics.FromImage(small)) {
                g.Clear(Color.FromArgb(56,56,56));
                g.DrawImage(frame,new Rectangle(0,0,MapWidth,MapHeight),
                    (frame.Width-width)/2,(frame.Height-height)/2,width,height,GraphicsUnit.Pixel);
            }
            var data=small.LockBits(new Rectangle(0,0,MapWidth,MapHeight),ImageLockMode.ReadOnly,small.PixelFormat);
            try {
                for(int y=0;y<MapHeight;y++) {
                    byte* p=(byte*)data.Scan0+y*data.Stride;
                    for(int x=0;x<MapWidth;x++,p+=4) values[y*MapWidth+x]=(byte)((p[0]+2*p[1]+p[2])/4);
                }
            } finally {small.UnlockBits(data);}
        }
        return values;
    }

    private static int PatchError(byte[] a,byte[] b,int cx,int cy,int dx,int dy,int radius,int baseCost,int cutoff)
    {
        int ax=cx-dx/2,ay=cy-dy/2,bx=ax+dx,by=ay+dy;
        if(Math.Min(ax,bx)<radius || Math.Max(ax,bx)>=MapWidth-radius ||
           Math.Min(ay,by)<radius || Math.Max(ay,by)>=MapHeight-radius)return int.MaxValue;
        int error=baseCost;
        for(int j=-radius;j<=radius && error<cutoff;j+=2) {
            int p=(ay+j)*MapWidth+ax,q=(by+j)*MapWidth+bx;
            for(int i=-radius;i<=radius;i+=2)error+=Math.Min(72,Math.Abs(a[p+i]-b[q+i]));
        }
        return error;
    }
    // Interrupted gestures can start at any drawing, including a partly finished
    // blend. Match small patches of the two actual rendered images once at the cut.
    internal static byte[] MatchScenes(Bitmap from,Bitmap to)
    {
        byte[] a=Luminance(from),b=Luminance(to);
        // Locate the head before tracking individual strands, hands and props.
        // A large prop must not pull the entire registration towards its outline.
        Point head=Point.Empty;
        int bestHead=int.MaxValue;
        for(int dy=-16;dy<=16;dy++)for(int dx=-16;dx<=16;dx++) {
            int error=PatchError(a,b,MapWidth/2,34,dx,dy,14,8*(Math.Abs(dx)+Math.Abs(dy)),bestHead);
            if(error<bestHead){bestHead=error;head=new Point(dx,dy);}
        }
        const int step=8,columns=(MapWidth-1)/step+2,rows=(MapHeight-1)/step+2;
        var shifts=new Point[rows,columns];
        for(int row=1;row<rows-1;row++) for(int col=1;col<columns-1;col++) {
            int cx=col*step,cy=row*step;
            float influence=Math.Max(0,1-Math.Abs(cy-34)/48f);
            int hx=(int)Math.Round(head.X*influence),hy=(int)Math.Round(head.Y*influence);
            int best=int.MaxValue;
            for(int dy=Math.Min(0,hy)-6;dy<=Math.Max(0,hy)+6;dy++)
            for(int dx=Math.Min(0,hx)-6;dx<=Math.Max(0,hx)+6;dx++) {
                int penalty=19*(Math.Abs(dx-hx)+Math.Abs(dy-hy))+5*(Math.Abs(dx)+Math.Abs(dy));
                int error=PatchError(a,b,cx,cy,dx,dy,7,penalty,best);
                if(error<best){best=error;shifts[row,col]=new Point(dx,dy);}
            }
        }
        var map=new byte[MapSize];
        for(int y=0;y<MapHeight;y++) for(int x=0;x<MapWidth;x++) {
            int row=y/step,col=x/step;
            float u=(x%step)/(float)step,v=(y%step)/(float)step;
            Point p=shifts[row,col],q=shifts[row,col+1],r=shifts[row+1,col],s=shifts[row+1,col+1];
            // One map pixel equals eight quarter-logical-pixel units.
            int dx=Math.Max(-127,Math.Min(127,(int)Math.Round(8*((1-v)*(p.X+(q.X-p.X)*u)+v*(r.X+(s.X-r.X)*u)))));
            int dy=Math.Max(-127,Math.Min(127,(int)Math.Round(8*((1-v)*(p.Y+(q.Y-p.Y)*u)+v*(r.Y+(s.Y-r.Y)*u)))));
            int i=(y*MapWidth+x)*4;
            unchecked {map[i]=(byte)dx;map[i+1]=(byte)dy;map[i+2]=(byte)-dx;map[i+3]=(byte)-dy;}
        }
        return map;
    }

    // Use premultiplied samples, including alpha, to keep the silhouette solid on glass.
    private static unsafe int Sample(byte* p,int stride,int dx,int dy,int channel)
    {
        int top=p[channel]*(256-dx)+p[4+channel]*dx;
        int bottom=p[stride+channel]*(256-dx)+p[stride+4+channel]*dx;
        return (top*(256-dy)+bottom*dy+32768)>>16;
    }

    internal static Bitmap Between(Bitmap from,Bitmap to,float progress,int id,int pair)
    {
        return BetweenMapped(from,to,progress,id>=6?Maps.Value:null,id>=6?24+((id-6)*10+pair)*MapSize:0);
    }

    internal static Bitmap BetweenBeats(Bitmap from,Bitmap to,float progress,int id,int pair)
    {
        int index=pair==3?90+(id==14?0:1):id*3+pair;
        return BetweenMapped(from,to,progress,BeatMaps.Value,index*MapSize,true);
    }

    internal static Bitmap BetweenHeld(Bitmap from,Bitmap to,float progress,bool entering)
    {
        return BetweenMapped(from,to,progress,BeatMaps.Value,(HeldMapStart+(entering?0:1))*MapSize,true);
    }

    internal static unsafe Bitmap BetweenMapped(Bitmap from,Bitmap to,float progress,byte[] maps,int start,bool drawnBeats=false)
    {
        int w=from.Width,h=from.Height;
        var rect=new Rectangle(0,0,w,h);
        var fmt=PixelFormat.Format32bppPArgb;
        if(progress<=0)return from.Clone(rect,fmt);
        if(progress>=1)return to.Clone(rect,fmt);
        var field=PetInkField.For(from,to,maps,start);
        var result=new Bitmap(w,h,fmt);
        float scale=Math.Min(w/170f,h/190f);
        // Keep travelling for the entire tween, transferring each stroke once.
        // The contour guide lets an outgoing prop retract from the outside in.
        float span=drawnBeats?.28f:.29f;
        int* exposure=stackalloc int[256];
        int* contour=stackalloc int[256];
        int* detail=stackalloc int[256];
        for(int i=0;i<256;i++) {
            float u=Math.Max(0,Math.Min(1,(progress-i/255f)/span+.5f));
            exposure[i]=(int)Math.Round(256*u*u*(3-2*u));
            float tone=Math.Max(0,Math.Min(1,(progress-i/255f)/.36f+.5f));
            detail[i]=(int)Math.Round(256*tone*tone*(3-2*tone));
            float edge=Math.Max(0,Math.Min(1,(progress-i/255f)/.027f+.5f));
            contour[i]=(int)Math.Round(256*edge*edge*(3-2*edge));
        }
        int fromShift=(int)Math.Round(16384*scale*progress),toShift=(int)Math.Round(16384*scale*(1-progress));
        int toMid=(int)Math.Round(32*scale*(.5f-progress));
        int shading=(int)Math.Round(256*progress);
        BitmapData a=null,b=null,d=null;
        try {
            a=from.LockBits(rect,ImageLockMode.ReadOnly,fmt);
            b=to.LockBits(rect,ImageLockMode.ReadOnly,fmt);
            d=result.LockBits(rect,ImageLockMode.WriteOnly,fmt);
            fixed(PetInkField.Pixel* pixels=field.Pixels) {
                for(int y=0;y<h;y++) {
                    PetInkField.Pixel* ink=pixels+y*w;
                    byte* dest=(byte*)d.Scan0+y*d.Stride;
                    for(int x=0;x<w;x++,dest+=4,ink++) {
                        // The map follows landmarks at the midpoint. Locate that
                        // midpoint from this frame's position before pulling the ink.
                        int mx=Math.Max(0,Math.Min(w-1,x+(((ink->ForwardX-ink->BackX)*toMid+128)>>8)));
                        int my=Math.Max(0,Math.Min(h-1,y+(((ink->ForwardY-ink->BackY)*toMid+128)>>8)));
                        PetInkField.Pixel* track=pixels+my*w+mx;
                        int ax=(x<<8)+((track->BackX*fromShift+128)>>8),ay=(y<<8)+((track->BackY*fromShift+128)>>8);
                        int bx=(x<<8)+((track->ForwardX*toShift+128)>>8),by=(y<<8)+((track->ForwardY*toShift+128)>>8);
                        int mix=exposure[track->Handoff];
                        // The outer border is transparent; clamp before fetching the four neighbours.
                        ax=Math.Max(0,Math.Min((w-1)*256-1,ax)); bx=Math.Max(0,Math.Min((w-1)*256-1,bx));
                        ay=Math.Max(0,Math.Min((h-1)*256-1,ay)); by=Math.Max(0,Math.Min((h-1)*256-1,by));
                        byte* pa=(byte*)a.Scan0+(ay>>8)*a.Stride+(ax>>8)*4;
                        byte* pb=(byte*)b.Scan0+(by>>8)*b.Stride+(bx>>8)*4;
                        if((mix>0 && mix<256) || (pa[3]>120 && pb[3]>120)) {
                            // Matched opaque tones (hair shading, fabric, skin) can
                            // travel the whole time; reserve a short handoff for edges.
                            int ua=ax&255,va=ay&255,ub=bx&255,vb=by&255;
                            int aa=Sample(pa,a.Stride,ua,va,3),ab=Sample(pb,b.Stride,ub,vb,3);
                            int difference=0;
                            for(int c=0;c<3;c++)difference=Math.Max(difference,Math.Abs(Sample(pa,a.Stride,ua,va,c)-Sample(pb,b.Stride,ub,vb,c)));
                            int agreement=Math.Max(0,Math.Min(256,(60-difference)*6));
                            int motion=Math.Abs(track->ForwardX)+Math.Abs(track->ForwardY);
                            int stability=Math.Max(0,Math.Min(256,(40-motion)*10));
                            int opaque=Math.Max(0,Math.Min(256,(Math.Min(aa,ab)-177)*4));
                            mix+=((detail[track->Handoff]-mix)*stability*opaque)>>16;
                            mix+=((shading-mix)*agreement*opaque)>>16;
                            int contrast=Math.Min(256,Math.Max(0,(Math.Abs(aa-ab)-32)*3));
                            mix+=((contour[track->Handoff]-mix)*contrast)>>8;
                        }
                        if(mix==0 || mix==256) {
                            byte* source=mix==0?pa:pb;
                            int stride=mix==0?a.Stride:b.Stride;
                            int u=(mix==0?ax:bx)&255,v=(mix==0?ay:by)&255;
                            for(int c=0;c<4;c++)dest[c]=(byte)Sample(source,stride,u,v,c);
                        } else for(int c=0;c<4;c++) {
                            int old=Sample(pa,a.Stride,ax&255,ay&255,c);
                            int next=Sample(pb,b.Stride,bx&255,by&255,c);
                            dest[c]=(byte)((old*(256-mix)+next*mix+128)>>8);
                        }
                    }
                }
            }
        } finally {
            if(d!=null) result.UnlockBits(d);
            if(b!=null) to.UnlockBits(b);
            if(a!=null) from.UnlockBits(a);
        }
        return result;
    }

    // Carry the last actually displayed movement into an interruption. The input is
    // one image and its measured displacement: there is only one outline to sample.
    internal static unsafe Bitmap Coast(Bitmap source,byte[] flow,float travel)
    {
        int w=source.Width,h=source.Height;
        float s=Math.Min(w/170f,h/190f),left=(w-170*s)/2,top=(h-190*s)/2;
        var rect=new Rectangle(0,0,w,h);
        var result=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        var a=source.LockBits(rect,ImageLockMode.ReadOnly,source.PixelFormat);
        try {
            var dest=result.LockBits(rect,ImageLockMode.WriteOnly,result.PixelFormat);
            try {
                int gain=(int)Math.Round(64*s*travel);
                for(int y=0;y<h;y++) {
                    float gy=Math.Max(0,Math.Min(MapHeight-1,(y+.5f-top)/(2*s)-.5f));
                    int row=(int)gy,row2=Math.Min(row+1,MapHeight-1),v=(int)((gy-row)*256);
                    byte* d=(byte*)dest.Scan0+y*dest.Stride;
                    for(int x=0;x<w;x++,d+=4) {
                        float gx=Math.Max(0,Math.Min(MapWidth-1,(x+.5f-left)/(2*s)-.5f));
                        int col=(int)gx,r=Math.Min(col+1,MapWidth-1),u=(int)((gx-col)*256);
                        int i=(row*MapWidth+col)*4,j=(row*MapWidth+r)*4,k=(row2*MapWidth+col)*4,l=(row2*MapWidth+r)*4;
                        int sx=x<<8,sy=y<<8;
                        for(int c=0;c<2;c++) {
                            int above=(sbyte)flow[i+c]*(256-u)+(sbyte)flow[j+c]*u;
                            int below=(sbyte)flow[k+c]*(256-u)+(sbyte)flow[l+c]*u;
                            int shift=(((above*(256-v)+below*v)>>8)*gain)>>8;
                            if(c==0)sx-=shift;else sy-=shift;
                        }
                        sx=Math.Max(0,Math.Min((w-1)*256-1,sx));sy=Math.Max(0,Math.Min((h-1)*256-1,sy));
                        byte* p=(byte*)a.Scan0+(sy>>8)*a.Stride+(sx>>8)*4;
                        for(int c=0;c<4;c++)d[c]=(byte)Sample(p,a.Stride,sx&255,sy&255,c);
                    }
                }
            } finally {result.UnlockBits(dest);}
        } finally {source.UnlockBits(a);}
        return result;
    }
}
