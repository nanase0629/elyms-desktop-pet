using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

internal static class DeskArmChecks
{
    private const BindingFlags Methods=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static object Call(object target,string name,params object[] args){return target.GetType().GetMethod(name,Methods).Invoke(target,args);}
    private static byte[] Pixels(Bitmap image,Rectangle box){
        var data=image.LockBits(box,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{
            byte[] bytes=new byte[box.Width*box.Height*4];
            for(int y=0;y<box.Height;y++)Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),bytes,y*box.Width*4,box.Width*4);
            return bytes;
        }finally{image.UnlockBits(data);}
    }
    private static double Delta(byte[] a,byte[] b){
        double sum=0;
        for(int i=0;i<a.Length;i+=4)
            sum+=Math.Max(Math.Abs(a[i]-b[i]),Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2])));
        return sum/(a.Length/4);
    }
    private static Rectangle Region(RectangleF art,int l,int t,int r,int b){
        double s=art.Width/1254.0,x=art.Left,y=art.Top;
        return Rectangle.FromLTRB((int)Math.Ceiling(x+l*s),(int)Math.Ceiling(y+t*s),(int)(x+r*s),(int)(y+b*s));
    }
    private static RectangleF Bounds(object art,Size size){
        return (RectangleF)art.GetType().GetMethod("ArtworkBounds",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{size});
    }
    private static bool Replay(Assembly app,bool keyboard,Size size,int step,string folder){
        object pose=Activator.CreateInstance(app.GetType("PetDeskMotion"),true);
        using(var art=(IDisposable)Activator.CreateInstance(app.GetType("PetDeskArt"),true)){
            var bounds=Bounds(art,size);
            var seam=keyboard?Region(bounds,786,804,934,864):Region(bounds,374,804,526,864);
            var cuff=keyboard?Region(bounds,772,900,1004,1085):Region(bounds,226,900,470,1080);
            byte[] start=null,last=null,rest=null;double attachment=0,jump=0,movement=0;
            for(int now=0;now<=2080;now+=step){
                if(keyboard){
                    Call(pose,"SyncHeld",(long)now,now<160 || now>=1536?0:now<920?((now-160)/80%2==0?8:32):64);
                }else{
                    if(now>=step && now/96!=(now-step)/96 && now<900){
                        int n=now/96;int dx=n==1?72:(n%2==0?-44:44);
                        // Bursts of small relative packets like a high-polling mouse.
                        for(int j=0;j<4;j++)Call(pose,"Mouse",(long)now-4+j,dx/4,0,false,(ushort)0,(short)0);
                    }
                    if(now>=928 && now-step<928)Call(pose,"Mouse",(long)now,310,125,false,(ushort)0,(short)0);
                }
                Call(pose,"Advance",(long)now);
                using(var image=(Bitmap)Call(art,"Draw",size,pose,(long)now)){
                    if(folder!=null)image.Save(Path.Combine(folder,(keyboard?"k":"m")+now.ToString("D4")+".png"));
                    byte[] s=Pixels(image,seam),c=Pixels(image,cuff);
                    if(start==null){start=s;rest=c;} else {
                        attachment=Math.Max(attachment,Delta(start,s));jump=Math.Max(jump,Delta(last,c));
                        movement=Math.Max(movement,Delta(rest,c));
                    }
                    last=c;
                }
            }
            Console.WriteLine("{0} {1}px {2}ms | shoulder change {3:F2} | peak consecutive cuff change {4:F2} | total cuff movement {5:F2}",
                keyboard?"keyboard":"mouse",size.Width,step,attachment,jump,movement);
            return attachment<1 && jump<(keyboard?13:10)*step/16.0 && movement>6;
        }
    }
    private static float Axis(object pose,string name){
        return (float)pose.GetType().GetField(name,Methods).GetValue(pose);
    }
    private static PointF WeightedCenter(Bitmap image,Rectangle region,Bitmap previous){
        double sx=0,sy=0,total=0;
        var current=Pixels(image,region);
        var old=previous==null?null:Pixels(previous,region);
        for(int y=0;y<region.Height;y++)for(int x=0;x<region.Width;x++){
            int i=(y*region.Width+x)*4;
            // The dark glove and the changed click pixels give independent
            // measurements of the painted movement and of its overlay.
            int weight=old==null?(current[i+3]>200?Math.Max(0,115-Math.Max(current[i],Math.Max(current[i+1],current[i+2]))):0):
                Math.Abs(current[i+1]-old[i+1]);
            sx+=x*weight;sy+=y*weight;total+=weight;
        }
        if(total<20)throw new Exception("Mouse feature missing from rendered frame");
        return new PointF((float)(sx/total),(float)(sy/total));
    }
    private static bool FacingPlayer(Assembly app){
        var size=new Size(458,531);
        using(var art=(IDisposable)Activator.CreateInstance(app.GetType("PetDeskArt"),true)){
            var bounds=Bounds(art,size);
            Rectangle glove=Region(bounds,192,978,462,1168),click=Region(bounds,150,998,496,1217);
            foreach(bool absolute in new[]{false,true}){
                var hand=new PointF[4];var flash=new PointF[4];
                var directions=new[]{new Point(-1,0),new Point(1,0),new Point(0,-1),new Point(0,1)};
                for(int i=0;i<directions.Length;i++){
                    object pose=Activator.CreateInstance(app.GetType("PetDeskMotion"),true);
                    Point d=directions[i];
                    int x=absolute?32767+d.X*32767:d.X*460;
                    int y=absolute?32767+d.Y*32767:d.Y*460;
                    Call(pose,"Mouse",0L,x,y,absolute,(ushort)0,(short)0);
                    for(int t=0;t<=512;t+=16)Call(pose,"Advance",(long)t);
                    using(var plain=(Bitmap)Call(art,"Draw",size,pose,512L)){
                        hand[i]=WeightedCenter(plain,glove,null);
                        Call(pose,"Mouse",512L,0,0,false,(ushort)1,(short)0);
                        Call(pose,"Advance",512L);
                        using(var lit=(Bitmap)Call(art,"Draw",size,pose,512L))flash[i]=WeightedCenter(lit,click,plain);
                    }
                }
                Console.WriteLine("{0} mouse | reversed glove span {1:F1}, {2:F1} | click span {3:F1}, {4:F1}",
                    absolute?"absolute":"relative",hand[0].X-hand[1].X,hand[2].Y-hand[3].Y,
                    flash[0].X-flash[1].X,flash[2].Y-flash[3].Y);
                if(hand[0].X-hand[1].X<5 || hand[2].Y-hand[3].Y<2 ||
                   flash[0].X-flash[1].X<5 || flash[2].Y-flash[3].Y<2)return false;
            }
            return true;
        }
    }
    private static int HeadWidth(Bitmap frame){
        // Locate the forelock and pink hair clip independently in each drawing.
        // Sample the silhouette around the eyes, excluding the desk and loose hair.
        int w=frame.Width,h=frame.Height,top=-1;
        byte[] pixels=Pixels(frame,new Rectangle(0,0,w,h));
        var clip=new System.Collections.Generic.List<int>();
        for(int y=0;y<h*.55;y++){
            int solid=0;
            for(int x=0;x<w;x++){
                int i=(w*y+x)*4;
                if(pixels[i+3]<=180)continue;
                solid++;
                if(x>w*.52 && x<w*.82 && pixels[i+2]>180 && pixels[i+2]-pixels[i+1]>43 && pixels[i]-pixels[i+1]>16)clip.Add(y);
            }
            if(top<0 && solid>Math.Max(3,w*.015))top=y;
        }
        if(top<0 || clip.Count==0)throw new Exception("Head landmarks missing");
        int marker=clip[clip.Count/2];var widths=new int[13];
        for(int j=0;j<widths.Length;j++){
            int y=(int)Math.Round(top+(marker-top)*(1.68+j*.26/12));
            int first=0,last=w-1;
            while(first<w && pixels[(w*y+first)*4+3]<=155)first++;
            while(last>first && pixels[(w*y+last)*4+3]<=155)last--;
            widths[j]=last-first+1;
        }
        Array.Sort(widths);return widths[widths.Length/2];
    }
    private static bool SameCharacterScale(Assembly app){
        var pose=Activator.CreateInstance(app.GetType("PetDeskMotion"),true);
        var idle=app.GetType("PetArt").GetMethod("Companion",BindingFlags.Static|BindingFlags.NonPublic);
        using(var art=(IDisposable)Activator.CreateInstance(app.GetType("PetDeskArt"),true))
        using(var stream=app.GetManifestResourceStream("PetAtlas.png"))
        using(var atlas=new Bitmap(stream))
        using(var sprite=atlas.Clone(new Rectangle(80,0,455,622),PixelFormat.Format32bppPArgb)){
            foreach(int width in new[]{183,360,686}){
                var size=new Size(width,(int)Math.Round(width*1.16));
                using(var standing=(Bitmap)idle.Invoke(null,new object[]{sprite,null,width,size.Height,0.0,0,false,30.0}))
                using(var seated=(Bitmap)Call(art,"Draw",size,pose,0L)){
                    int a=HeadWidth(standing),b=HeadWidth(seated);
                    Console.WriteLine("{0}px head width | idle {1}, desk {2}",width,a,b);
                    if(Math.Abs(a-b)>Math.Max(3,.055*a))return false;
                }
            }
        }
        return true;
    }
    private static bool Typing(Assembly app){
        var pose=Activator.CreateInstance(app.GetType("PetDeskMotion"),true);
        float peak=0;bool lit=false;
        var lights=pose.GetType().GetProperty("LitKeys",Methods);
        for(int t=0;t<1600;t+=16){
            if(t%128==0)Call(pose,"Keyboard",(long)t,0);
            Call(pose,"Advance",(long)t);
            peak=Math.Max(peak,Math.Abs(Axis(pose,"KeyX")));
            lit|=(int)lights.GetValue(pose,null)!=0;
        }
        Console.WriteLine("anonymous typing peak lateral reach {0:F2}",peak);
        bool ok=lit && peak>0 && peak<12;
        var centers=(Point[])app.GetType("PetDeskKeys").GetField("Centers",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        for(int k=0;k<7;k++){
            Call(pose,"Reset");Call(pose,"SyncHeld",0L,1<<k);
            for(int t=0;t<=1056;t+=16)Call(pose,"Advance",(long)t);
            ok&=(int)lights.GetValue(pose,null)==(1<<k) &&
                Math.Abs(Axis(pose,"KeyX")-(centers[k].X-centers[4].X))<.1 &&
                Math.Abs(Axis(pose,"KeyY")-(centers[k].Y-centers[4].Y))<.1;
        }
        return ok;
    }
    private static bool Gaze(Assembly app){
        // A display to the left and above the primary checks signed desktop coordinates.
        var monitor=new Rectangle(-1600,-200,1600,980);
        var pet=new Rectangle(-1000,130,320,370);
        var motion=Activator.CreateInstance(app.GetType("PetDeskMotion"),true);
        using(var art=(IDisposable)Activator.CreateInstance(app.GetType("PetDeskArt"),true)){
            var bounds=Bounds(art,pet.Size);
            var center=new Point(pet.X+(int)(bounds.Left+bounds.Width*648/1254),
                pet.Y+(int)(bounds.Top+bounds.Height*534/1254));
            var eye=Region(bounds,500,483,788,582);
            var fringe=Region(bounds,460,80,828,396);
            var lower=Region(bounds,350,810,930,1150);
            long now=0;
            Action<Point,int> look=(point,frames)=>{
                for(int i=0;i<frames;i++){Call(motion,"LookAt",point,pet,monitor,now);now+=16;}
            };
            look(center,30);
            using(var neutral=(Bitmap)Call(art,"Draw",pet.Size,motion,0L))
            using(var blink=(Bitmap)Call(art,"Draw",pet.Size,motion,4700L)){
                look(new Point(center.X+125,center.Y),60);
                using(var near=(Bitmap)Call(art,"Draw",pet.Size,motion,0L))
                using(var nearBlink=(Bitmap)Call(art,"Draw",pet.Size,motion,4700L)){
                    if(Axis(motion,"EyeX")<.58 || Math.Abs(Axis(motion,"HeadX"))>.001 ||
                       Delta(Pixels(near,eye),Pixels(neutral,eye))<.8 ||
                       Delta(Pixels(near,fringe),Pixels(neutral,fringe))!=0 ||
                       Delta(Pixels(blink,eye),Pixels(nearBlink,eye))!=0 ||
                       Delta(Pixels(near,eye),Pixels(nearBlink,eye))<3)return false;
                }
                var far=new Point(monitor.Left,monitor.Top);
                look(far,8);
                if(Axis(motion,"EyeX")>=Axis(motion,"HeadX") || !(bool)Call(motion,"Moving",now))return false;
                look(far,150);
                float hx=Axis(motion,"HeadX"),hy=Axis(motion,"HeadY");
                if(hx>-.5 || hy>-.25 || (bool)Call(motion,"Moving",now))return false;
                look(new Point(far.X-350,far.Y-400),40);
                if(Axis(motion,"HeadX")!=hx || Axis(motion,"HeadY")!=hy)return false;
                using(var edge=(Bitmap)Call(art,"Draw",pet.Size,motion,0L)){
                    if(Delta(Pixels(edge,fringe),Pixels(neutral,fringe))<2 ||
                       Delta(Pixels(edge,lower),Pixels(neutral,lower))!=0)return false;
                }
                look(new Point(monitor.Right-1,monitor.Bottom-1),150);
                if(Axis(motion,"HeadX")<.5 || Axis(motion,"HeadY")<.25)return false;
                look(center,150);
                if(Axis(motion,"EyeX")!=0 || Axis(motion,"HeadY")!=0)return false;
                look(far,30);Call(motion,"Reset");
                foreach(string axis in new[]{"HeadX","HeadY","EyeX","EyeY"})if(Axis(motion,axis)!=0)return false;
            }
            Console.WriteLine("Gaze: near eyes, delayed far head, blink alignment, fixed shoulders, negative display, outside edge, return and disable passed");
            return true;
        }
    }
    private static int Main(string[] args){
        var app=Assembly.LoadFrom(Path.GetFullPath(args[0]));bool pass=true;
        string output=args.Length>1?args[1]:null;if(output!=null)Directory.CreateDirectory(output);
        foreach(bool keys in new[]{false,true}){
            pass&=Replay(app,keys,new Size(360,416),16,output);
            pass&=Replay(app,keys,new Size(183,212),32,null);
        }
        pass&=Typing(app);
        pass&=FacingPlayer(app);
        pass&=SameCharacterScale(app);
        pass&=Gaze(app);
        return pass?0:1;
    }
}
