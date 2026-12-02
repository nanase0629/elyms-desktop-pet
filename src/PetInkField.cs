using System;
using System.Drawing;
using System.Drawing.Imaging;

// Register both silhouettes halfway along their motion. Where only one pose has
// ink, the distance to each contour determines when that pixel changes hands.
internal sealed class PetInkField
{
    internal const int Columns=85,Rows=95;
    internal struct Pixel { internal short ForwardX,ForwardY,BackX,BackY; internal byte Handoff; }
    internal readonly Pixel[] Pixels;
    private readonly byte[] map;
    private readonly int offset;
    private readonly Size size;
    [ThreadStatic] private static PetInkField[] recent;

    internal static PetInkField For(Bitmap from,Bitmap to,byte[] map,int offset)
    {
        if(recent==null)recent=new PetInkField[3];
        for(int i=0;i<recent.Length;i++) {
            var entry=recent[i];
            if(entry==null || entry.map!=map || entry.offset!=offset || entry.size!=from.Size)continue;
            if(i!=0){recent[i]=recent[0];recent[0]=entry;}
            return entry;
        }
        var field=new PetInkField(from,to,map,offset);
        Array.Copy(recent,0,recent,1,recent.Length-1);
        recent[0]=field;
        return field;
    }

    private PetInkField(Bitmap from,Bitmap to,byte[] vectors,int start)
    {
        map=vectors;offset=start;size=from.Size;
        float scale=Math.Min(size.Width/170f,size.Height/190f);
        float left=(size.Width-170*scale)/2,top=(size.Height-190*scale)/2;
        var grid=new short[Columns*Rows*4];
        if(vectors!=null)for(int i=0;i<grid.Length;i++)grid[i]=unchecked((sbyte)vectors[start+i]);
        bool changingStance=RegisterHead(grid,from,to,left,top,scale);
        var oldInk=ProjectedMatte(from,grid,2,left,top,scale);
        var newInk=ProjectedMatte(to,grid,0,left,top,scale);
        var oldDistance=InsideDistance(oldInk);
        var newDistance=InsideDistance(newInk);
        var phase=new byte[Columns*Rows];
        for(int i=0;i<phase.Length;i++) {
            // Let the upper body lead the weight transfer slightly. Connected
            // facial features move together while the hands and hair follow.
            float y=i/Columns/(float)Rows;
            float down=Math.Max(0,Math.Min(1,(y-.36f)/.47f));
            float handoff=changingStance?.37f+.06f*down:.38f+.12f*down;
            if(oldInk[i]!=newInk[i]) {
                float crossing=(oldDistance[i]+1f)/(oldDistance[i]+newDistance[i]+2f);
                // Keep a changing limb attached to its body. Only peripheral
                // shapes such as an umbrella canopy need a broad contour sweep.
                float outside=Math.Min(1,Math.Max(0,(Math.Abs(i%Columns-Columns*.5f)-10)/18));
                float spread=changingStance?.38f+.44f*outside:.59f+.39f*outside;
                handoff+=spread*(.14f+.66f*crossing-handoff);
            }
            phase[i]=(byte)Math.Round(handoff*255);
        }
        Pixels=new Pixel[size.Width*size.Height];
        for(int y=0;y<size.Height;y++) {
            float gy=Math.Max(0,Math.Min(Rows-1,(y+.5f-top)/(2*scale)-.5f));
            int row=(int)gy,next=Math.Min(row+1,Rows-1);
            for(int x=0;x<size.Width;x++) {
                float gx=Math.Max(0,Math.Min(Columns-1,(x+.5f-left)/(2*scale)-.5f));
                int col=(int)gx,right=Math.Min(col+1,Columns-1);
                int a=row*Columns+col,b=row*Columns+right,c=next*Columns+col,d=next*Columns+right;
                float u=gx-col,v=gy-row;
                Pixel p=new Pixel();
                p.ForwardX=Vector(grid,0,a,b,c,d,u,v);
                p.ForwardY=Vector(grid,1,a,b,c,d,u,v);
                p.BackX=Vector(grid,2,a,b,c,d,u,v);
                p.BackY=Vector(grid,3,a,b,c,d,u,v);
                p.Handoff=(byte)Math.Round(Bilinear(phase[a],phase[b],phase[c],phase[d],u,v));
                Pixels[y*size.Width+x]=p;
            }
        }
    }

    private static float Bilinear(int a,int b,int c,int d,float u,float v)
    {
        float above=a+(b-a)*u;
        return above+(c+(d-c)*u-above)*v;
    }
    private static short Vector(short[] map,int n,int a,int b,int c,int d,float u,float v)
    {
        return (short)Math.Round(Bilinear(map[n+4*a],map[n+4*b],map[n+4*c],map[n+4*d],u,v));
    }

    // The pink clip is attached to the same temple in the original drawings.
    // Connected ink and a soft position prior reject scattered accent particles.
    private static unsafe PointF? HairClip(Bitmap image,float left,float top,float scale)
    {
        const int width=126,height=102;
        var mask=new bool[width*height];
        var bits=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try {
            for(int y=0;y<height;y++)for(int x=0;x<width;x++) {
                int xx=Math.Min(image.Width-1,(int)(left+(22+x)*scale)),yy=Math.Min(image.Height-1,(int)(top+(7+y)*scale));
                byte* p=(byte*)bits.Scan0+yy*bits.Stride+xx*4;
                mask[y*width+x]=p[3]>175 && p[2]>140 && p[2]-p[1]>28 && p[0]-p[1]>14 && p[2]-p[0]>1 && p[2]-p[0]<69;
            }
        } finally {image.UnlockBits(bits);}
        int[] queue=new int[mask.Length];
        double best=0;PointF? clip=null;
        for(int i=0;i<mask.Length;i++) {
            if(!mask[i])continue;
            int count=1,sx=0,sy=0;queue[0]=i;mask[i]=false;
            for(int k=0;k<count;k++) {
                int x=queue[k]%width,y=queue[k]/width;sx+=x;sy+=y;
                for(int row=Math.Max(0,y-1);row<=Math.Min(height-1,y+1);row++)
                for(int col=Math.Max(0,x-1);col<=Math.Min(width-1,x+1);col++) {
                    int pos=row*width+col;
                    if(mask[pos]) {mask[pos]=false;queue[count++]=pos;}
                }
            }
            if(count<5 || count>270)continue;
            float cx=22+sx/(float)count,cy=7+sy/(float)count;
            double score=count/(1+Math.Pow((cx-104)/33,2)+Math.Pow((cy-47)/38,2));
            if(score>best){best=score;clip=new PointF(cx,cy);}
        }
        return clip;
    }

    private static bool RegisterHead(short[] grid,Bitmap a,Bitmap b,float left,float top,float scale)
    {
        var first=HairClip(a,left,top,scale);var second=HairClip(b,left,top,scale);
        if(!first.HasValue || !second.HasValue)return false;
        float dx=second.Value.X-first.Value.X,dy=second.Value.Y-first.Value.Y;
        if(Math.Abs(dx)>46 || Math.Abs(dy)>68)return false;
        float mx=first.Value.X+dx/2,my=first.Value.Y+dy/2;
        int pinIndex=4*(Math.Min(Rows-1,(int)(my/2))*Columns+Math.Min(Columns-1,(int)(mx/2)));
        var old=new short[4];Array.Copy(grid,pinIndex,old,0,4);
        for(int y=0;y<Rows;y++)for(int x=0;x<Columns;x++) {
            float across=Math.Max(0,Math.Min(1,(Math.Abs(2*x+1-mx+15)-28)/55));
            float down=Math.Max(0,Math.Min(1,(2*y+1-my-16)/Math.Max(50,166-my-16)));
            float spine=1-down*down*(3-2*down);
            float weight=(1-across*across*(3-2*across))*(.35f+.65f*spine);
            if(weight==0)continue;
            int pos=(y*Columns+x)*4;
            for(int k=0;k<4;k++) {
                float displacement=(k%2==0?dx:dy)*(k<2?4:-4)*spine;
                // Carry the shoulders with the head, easing the displacement to zero
                // at the planted foot. A short falloff can fold a deep crouch in half.
                float slack=9+24*down;
                float target=displacement+spine*Math.Max(-slack,Math.Min(slack,grid[pos+k]-old[k]));
                grid[pos+k]=(short)Math.Round(grid[pos+k]+weight*(target-grid[pos+k]));
            }
        }
        return Math.Abs(dx)>18 || Math.Abs(dy)>16;
    }

    private static unsafe bool[] ProjectedMatte(Bitmap image,short[] grid,int direction,float left,float top,float scale)
    {
        var matte=new bool[Columns*Rows];
        var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try {
            for(int y=0;y<Rows;y++) for(int x=0;x<Columns;x++) {
                int i=y*Columns+x, index=4*i+direction;
                float dx=grid[index]*.125f,dy=grid[index+1]*.125f;
                int px=Math.Max(0,Math.Min(image.Width-1,(int)(left+(2*x+1+dx)*scale)));
                int py=Math.Max(0,Math.Min(image.Height-1,(int)(top+(2*y+1+dy)*scale)));
                matte[i]=((byte*)data.Scan0)[py*data.Stride+px*4+3]>=128;
            }
        } finally { image.UnlockBits(data); }
        return matte;
    }

    // Unsigned chamfer distance to the closest opposite side of the matte.
    private static int[] InsideDistance(bool[] ink)
    {
        var dist=new int[ink.Length];
        for(int i=0;i<dist.Length;i++)dist[i]=1024;
        for(int direction=1;direction>=-1;direction-=2) {
            for(int k=0;k<dist.Length;k++) {
                int i=direction==1?k:dist.Length-1-k;
                int x=i%Columns,y=i/Columns,prevX=x-direction,prevY=y-direction;
                if(prevX>=0 && prevX<Columns) Relax(dist,ink,i,i-direction,3);
                if(prevY<0 || prevY>=Rows)continue;
                int above=i-direction*Columns;
                Relax(dist,ink,i,above,3);
                if(x>0)Relax(dist,ink,i,above-1,4);
                if(x+1<Columns)Relax(dist,ink,i,above+1,4);
            }
        }
        return dist;
    }
    private static void Relax(int[] dist,bool[] ink,int i,int neighbor,int cost)
    {
        int value=ink[i]==ink[neighbor]?dist[neighbor]+cost:cost/2;
        if(value<dist[i])dist[i]=value;
    }
}
