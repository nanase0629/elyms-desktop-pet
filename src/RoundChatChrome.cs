using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The edit controls need a regular Win32 window. Give that window the fully
// covered pixels, and let four non-activating owned layers paint only the
// partially covered pixels of its curved silhouette. The surfaces never overlap.
internal sealed class RoundChatChrome : IDisposable
{
    private readonly LayerWindow[] corners = new LayerWindow[4];
    private Rectangle lastBounds;
    private int lastRadius;
    private byte lastAlpha;
    private Color lastColor;
    private Size regionSize;
    private int regionRadius;

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr handle,int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr handle);

    private static byte Coverage(int radius,int x,int y)
    {
        int a=radius-x,b=radius-y,rr=radius*radius;
        if(a*a+b*b<=rr) return 255;
        if((a-1)*(a-1)+(b-1)*(b-1)>=rr) return 0;
        // The arc intersects this pixel. Sample on a 16 x 16 subpixel grid.
        const int samples=16, scale=2*samples;
        long squaredRadius=(long)rr*scale*scale;
        int inside=0;
        for(int sy=0;sy<samples;sy++) {
            int dy=b*scale-(2*sy+1);
            for(int sx=0;sx<samples;sx++) {
                int dx=a*scale-(2*sx+1);
                if((long)dx*dx+(long)dy*dy<=squaredRadius) inside++;
            }
        }
        return (byte)((255*inside+samples*samples/2)/(samples*samples));
    }

    internal static Bitmap CornerBitmap(int radius,int index,Color color)
    {
        var bitmap=new Bitmap(radius,radius,PixelFormat.Format32bppPArgb);
        for(int y=0;y<radius;y++) for(int x=0;x<radius;x++) {
            byte coverage=Coverage(radius,x,y);
            if(coverage==0 || coverage==255) continue;
            int px=(index&1)==0?x:radius-1-x;
            int py=(index&2)==0?y:radius-1-y;
            bitmap.SetPixel(px,py,Color.FromArgb(coverage,color));
        }
        return bitmap;
    }

    private static Region CoreRegion(Size size,int radius)
    {
        var region=new Region(new Rectangle(Point.Empty,size));
        for(int y=0;y<radius;y++) {
            int inset=0;
            while(inset<radius && Coverage(radius,inset,y)<255) inset++;
            if(inset==0) continue;
            foreach(int row in new[]{y,size.Height-1-y}) {
                region.Exclude(new Rectangle(0,row,inset,1));
                region.Exclude(new Rectangle(size.Width-inset,row,inset,1));
            }
        }
        return region;
    }

    internal void Sync(Form owner,int radius,Color color,byte alpha)
    {
        IntPtr handle=owner.Handle;
        if(!owner.Visible || !IsWindowVisible(handle) || IsIconic(handle)) {
            foreach(var tile in corners)
                if(tile!=null && tile.Visible) ShowWindow(tile.NativeHandle,0);
            return;
        }
        Rectangle bounds=owner.Bounds;
        radius=Math.Min(radius,Math.Min(bounds.Width,bounds.Height)/2);
        if(radius<1) return;
        bool repaint=radius!=lastRadius || alpha!=lastAlpha || color!=lastColor;
        if(bounds.Size!=regionSize || regionRadius!=radius) {
            Region old=owner.Region;
            owner.Region=CoreRegion(bounds.Size,radius);
            if(old!=null) old.Dispose();
            regionSize=bounds.Size; regionRadius=radius;
        }
        for(int i=0;i<corners.Length;i++) {
            if(corners[i]==null) corners[i]=new LayerWindow("Elyms chat corner "+i,handle);
            LayerWindow tile=corners[i];
            int x=(i&1)==0?bounds.Left:bounds.Right-radius;
            int y=(i&2)==0?bounds.Top:bounds.Bottom-radius;
            if(repaint) {
                using(var bitmap=CornerBitmap(radius,i,color)) tile.Put(bitmap,x,y,alpha);
            } else if(bounds!=lastBounds) tile.Move(x,y);
            // Ownership keeps the corner in the same z-order band and virtual
            // desktop as the chat. Never activate it or raise it independently.
            if(!tile.Visible) ShowWindow(tile.NativeHandle,8);
        }
        lastBounds=bounds; lastRadius=radius; lastAlpha=alpha; lastColor=color;
    }

    public void Dispose()
    {
        foreach(var tile in corners) if(tile!=null) tile.Dispose();
    }
}
