using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class ChristmasArt
{
    internal static readonly string[] Parts={"全程连播","动作 · 礼盒里的灯串","互动 · 最后一盏，鉴定师来","纪念 · 圣诞合影"};
    internal static readonly Color[] Lamps={Color.FromArgb(255,200,105),Color.FromArgb(133,238,202),Color.FromArgb(249,124,151)};
    internal static string ColorName(int i){return i==1?"薄荷绿":i==2?"莓果红":"暖金";}
    static float Ease(double t){float f=(float)Math.Max(0,Math.Min(1,t));return f*f*(3-2*f);}
    static float Mix(float a,float b,float t){return a+(b-a)*t;}
    static int Alpha(float a){return Math.Min(255,Math.Max(0,(int)(255*a)));}
    static void Disc(Graphics g,Color c,float x,float y,float radius){
        using(var b=new SolidBrush(c))g.FillEllipse(b,x-radius,y-radius,2*radius,2*radius);
    }
    static void Glow(Graphics g,Color c,float x,float y,float radius,float power){
        if(power<=0 || radius<1)return;
        using(var p=new GraphicsPath()){
            p.AddEllipse(x-radius,y-radius,radius*2,radius*2);
            using(var b=new PathGradientBrush(p)){b.CenterPoint=new PointF(x,y);b.CenterColor=Color.FromArgb(Alpha(power),c);b.SurroundColors=new[]{Color.FromArgb(0,c)};g.FillPath(b,p);}
        }
    }
    static void Star(Graphics g,float x,float y,float radius,Color fill,float tilt){
        var pts=new PointF[10];
        for(int i=0;i<10;i++){double a=i*Math.PI/5-Math.PI/2+tilt;float r=i%2==0?radius:radius*.47f;
            pts[i]=new PointF(x+(float)Math.Cos(a)*r,y+(float)Math.Sin(a)*r);}
        using(var b=new SolidBrush(fill))using(var p=new Pen(Color.FromArgb(fill.A,255,239,197),.9f)){
            p.LineJoin=LineJoin.Round;g.FillPolygon(b,pts);g.DrawPolygon(p,pts);}
    }
    internal static int Hit(ChristmasStage stage,PointF p){
        if(stage!=ChristmasStage.Wait && stage!=ChristmasStage.Parked && stage!=ChristmasStage.Dress)return -1;
        if(stage!=ChristmasStage.Parked && p.Y>=16 && p.Y<=35 && p.X>=44 && p.X<110)return Math.Min(2,(int)((p.X-44)/22));
        if(stage==ChristmasStage.Parked && p.X>=38 && p.X<=118 && p.Y>=42 && p.Y<=131)return 3;
        return stage==ChristmasStage.Wait && Math.Abs(p.X-77)<=18 && Math.Abs(p.Y-48)<=18?3:-1;
    }
    private static void Bough(Graphics g,float y,float width,float height,Color dark,Color light){
        using(var p=new GraphicsPath()){
            p.AddBezier(77,y,73,y+height*.43f,77-width*.82f,y+height*.86f,77-width,y+height);
            for(int i=0;i<6;i++){
                float x=77-width+i*width/3;
                p.AddBezier(x,y+height,x+width*.08f,y+height+3,x+width*.22f,y+height-1,x+width/3,y+height-(i==5?0:2));
            }
            p.AddBezier(77+width,y+height,77+width*.6f,y+height*.62f,80,y+height*.36f,77,y);p.CloseFigure();
            using(var b=new LinearGradientBrush(new RectangleF(77-width,y,width*2,height+4),light,dark,65))g.FillPath(b,p);
            using(var pen=new Pen(Color.FromArgb(173,174,227,204),.9f))
                for(int i=0;i<4;i++){float x=77-width*.88f+i*width*.44f;g.DrawLine(pen,x,y+height-1,x+width*.19f,y+height-2.7f);}
        }
    }
    internal static void StrandWire(Graphics g,ChristmasStrand strand,int color){
        DrawWire(g,strand.Wire,strand.Paid,null,false,-1,1,ChristmasStage.Pull,0,color);
    }
    private static void DrawWire(Graphics g,Func<float,PointF> point,float length,Func<float,bool> behind,bool back,
        float grip,float reveal,ChristmasStage stage,float t,int color){
        if(length>0){
            int count=Math.Max(2,(int)(length*96));
            using(var cord=new Pen(Color.FromArgb(Alpha(reveal),66,85,84),1.65f))
            using(var braid=new Pen(Color.FromArgb(Alpha(.85f*reveal),186,184,148),.6f))
            using(var path=new GraphicsPath()){
                float previous=0;PointF p=point(0);
                for(int i=1;i<=count;i++){
                    float next=length*i/count;
                    if(previous<grip && next>grip){next=grip;i--;}
                    PointF q=point(next);
                    if(behind==null || behind((previous+next)*.5f)==back)path.AddLine(p,q);else path.StartFigure();
                    previous=next;p=q;
                }
                cord.LineJoin=braid.LineJoin=LineJoin.Round;
                if(path.PointCount>0){g.DrawPath(cord,path);g.DrawPath(braid,path);}
            }
        }
        for(int i=0;i<12;i++){
            float u=.018f+i*.085f;if(u>length)break;
            if(behind!=null && behind(u)!=back)continue;
            PointF p=point(u);
            bool on=stage==ChristmasStage.Light?u>=1-Ease(t/1.9):
                stage==ChristmasStage.Portrait || (stage==ChristmasStage.Leave && behind!=null);
            Color glass=on?Lamps[color]:i%3==0?Color.FromArgb(239,182,119):i%3==1?Color.FromArgb(126,199,177):Color.FromArgb(213,145,152);
            if(on)Glow(g,glass,p.X,p.Y+2,7,.58f*reveal);
            using(var socket=new Pen(Color.FromArgb(Alpha(reveal),65,83,83),1.35f))g.DrawLine(socket,p.X,p.Y,p.X,p.Y+1.7f);
            using(var fill=new SolidBrush(Color.FromArgb(Alpha(reveal),glass)))g.FillEllipse(fill,p.X-1.65f,p.Y+1,3.3f,4.0f);
            Disc(g,Color.FromArgb(Alpha(reveal*.9f),255,239,207),p.X-.35f,p.Y+2,.6f);
        }
    }
    // Coordinates are shared by the desktop layer, shop hit targets and the two photo exposures.
    internal static void Props(Graphics g,ChristmasStage stage,int age,int color,PointF cursor,bool controls,bool strandOnly=false,PetActions actions=null){
        if(stage==ChristmasStage.Off || (stage==ChristmasStage.Pull && age<ChristmasStrand.SettledAt))return;
        var light=Lamps[color];float t=age/1000f;
        var wrap=stage==ChristmasStage.Dress?new ChristmasWrap(age):null;
        bool floor=stage==ChristmasStage.Pull || (stage==ChristmasStage.Leave && strandOnly);
        float tree=floor?0:wrap==null?1:wrap.TreeOpacity;
        float reveal=1;
        if(stage==ChristmasStage.Leave)reveal=1-Ease(t/1.6);
        if(reveal<.01f)return;
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        var point=wrap!=null?(Func<float,PointF>)wrap.Wire:floor?ChristmasWrap.Floor:(Func<float,PointF>)ChristmasWrap.Branch;
        var behind=wrap!=null?(Func<float,bool>)wrap.Behind:floor?null:(Func<float,bool>)ChristmasWrap.Rear;
        float grip=wrap==null?-1:wrap.Laid;
        if(!floor)DrawWire(g,point,1,behind,true,grip,reveal,stage,t,color);
        if(tree>0){
            var treeState=g.Save();
            if(wrap!=null)g.TranslateTransform(0,wrap.TreeOffset);
            float sceneReveal=reveal;reveal*=tree;
            using(var pot=new SolidBrush(Color.FromArgb(Alpha(reveal),133,83,88)))g.FillPolygon(pot,new[]{new PointF(68,117),new PointF(86,117),new PointF(83,130),new PointF(71,130)});
            Bough(g,72,38,48,Color.FromArgb(Alpha(reveal),24,67,74),Color.FromArgb(Alpha(reveal),64,133,117));
            Bough(g,59,30,45,Color.FromArgb(Alpha(reveal),25,81,82),Color.FromArgb(Alpha(reveal),79,156,135));
            Bough(g,48,21,37,Color.FromArgb(Alpha(reveal),36,93,90),Color.FromArgb(Alpha(reveal),106,176,149));
            for(int i=0;i<7;i++){
                float oy=74+i*6,ox=77+(i%2==0?-1:1)*(5+i*1.9f);
                using(var hook=new Pen(Color.FromArgb(Alpha(reveal*.8f),216,187,126),.7f))g.DrawLine(hook,ox,oy-4,ox,oy);
                Disc(g,Color.FromArgb(Alpha(reveal),i%3==0?Color.FromArgb(222,171,103):Color.FromArgb(183,84,106)),ox,oy+1,2.3f);
                Disc(g,Color.FromArgb(Alpha(.85f*reveal),255,225,194),ox-.7f,oy+.2f,.7f);
            }
            reveal=sceneReveal;g.Restore(treeState);
        }
        if(floor || (wrap!=null && wrap.BoxOpacity>0)){
            var boxState=g.Save();g.TranslateTransform(100,0);
            ChristmasStrand.Box(g,1,reveal*(wrap==null?1:wrap.BoxOpacity));g.Restore(boxState);
        }
        DrawWire(g,point,1,behind,false,grip,reveal,stage,t,color);
        if(wrap!=null && actions!=null && age<ChristmasWrap.ReturnPose)actions.DrawWrappingGloves(g,wrap);
        float star=wrap==null?tree:ChristmasWrap.Ease(age,ChristmasWrap.LastHook,ChristmasWrap.LastHook+550);
        if(star>0){
            var starState=g.Save();if(wrap!=null)g.TranslateTransform(0,wrap.TreeOffset);
            bool lit=stage==ChristmasStage.Portrait || stage==ChristmasStage.Leave || (stage==ChristmasStage.Light && t>1.4);
            float tilt=(float)Math.Max(-.29,Math.Min(.29,(cursor.X-77)/95f));
            if(lit)Glow(g,light,77,48,18,.8f*reveal);
            float pocket=stage==ChristmasStage.Wait?Ease((t-16.5)/1.6):0;
            if(stage!=ChristmasStage.Parked)Star(g,Mix(77,162,pocket),Mix(48,108,pocket)-14*(float)Math.Sin(pocket*Math.PI),
                8.4f*(1-pocket*.8f),Color.FromArgb(Alpha(star*reveal*(1-pocket)),lit?light:Color.FromArgb(173,150,129)),stage==ChristmasStage.Wait?tilt:0);
            g.Restore(starState);
        }
        if(controls && (stage==ChristmasStage.Wait || stage==ChristmasStage.Dress)){
            using(var shape=PixelCallArt.Frame(new RectangleF(43,16,67,19),2))
            using(var bg=new SolidBrush(Color.FromArgb(234,38,41,54)))g.FillPath(bg,shape);
            for(int i=0;i<3;i++){float x=55+i*22;if(color==i)Disc(g,Color.White,x,25.5f,7);Disc(g,Lamps[i],x,25.5f,4.8f);}
        }
        if(stage==ChristmasStage.Portrait){
            float flash=(float)(Math.Exp(-Math.Pow((t-1.55)*10,2))+Math.Exp(-Math.Pow((t-4.35)*10,2)));
            Glow(g,Color.FromArgb(255,237,210),141,78,45,.87f*flash);
            if(t>4.6){float u=Ease((t-4.6)/.55);var print=g.Save();g.TranslateTransform(142,107+7*u);g.RotateTransform(-11);
                using(var sheet=new SolidBrush(Color.FromArgb(Alpha(u),255,247,224)))g.FillRectangle(sheet,-10,-8,20,20);
                using(var ink=new SolidBrush(Color.FromArgb(Alpha(u),62,97,96)))g.FillRectangle(ink,-8,-6,16,11);g.Restore(print);}
        }
        g.Restore(state);
    }
    internal static void FaceLight(Graphics g,Size size,int color,float strength){
        Glow(g,Lamps[color],size.Width*.48f,size.Height*.42f,size.Width*.18f,strength);
    }
    internal static byte[] Photo(Image[] sprites,PetActions actions,string day,int color){
        using(var card=new Bitmap(960,543))
        using(var g=Graphics.FromImage(card)){
            g.Clear(Color.FromArgb(252,246,232));g.ScaleTransform(1.5f,1.5f);g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            for(int i=0;i<2;i++){
                var box=new Rectangle(14+i*311,14,299,267);
                using(var sky=new LinearGradientBrush(box,Color.FromArgb(39,52,71),Color.FromArgb(34,88,82),70))g.FillRectangle(sky,box);
                var state=g.Save();g.SetClip(box);g.TranslateTransform(box.X-27,box.Y+14);g.ScaleTransform(1.29f,1.29f);
                for(int k=0;k<24;k++)Disc(g,Color.FromArgb(145,218,217,191),(k*73)%265,(k*37)%106,.6f+k%3*.3f);
                using(var floor=new SolidBrush(Color.FromArgb(75,23,58,66)))g.FillEllipse(floor,28,157,242,20);
                int age=i==0?1550:4350,ms;var scene=new ChristmasScene();scene.Set(ChristmasPart.Photo,ChristmasStage.Portrait,color,0);
                int pose=scene.Pose(age,out ms);
                using(var pet=actions.DrawClip(pose,ms,sprites,new Size(332,371),true,6+age/(double)PetArt.BeatMilliseconds,0,false))
                    g.DrawImage(pet,103+i*4,1,170,190);
                g.TranslateTransform(0,32);Props(g,ChristmasStage.Light,3500,color,PointF.Empty,false);g.Restore(state);
            }
            using(var font=new Font("Microsoft YaHei UI",14,FontStyle.Bold))using(var small=new Font("Microsoft YaHei UI",10))
            using(var ink=new SolidBrush(Color.FromArgb(62,57,68))){
                g.DrawString("最后一盏，留给你",font,ink,16,290);
                g.DrawString(day+"   /   "+ColorName(color)+"灯串",small,ink,18,329);
            }
            using(var stream=new MemoryStream()){card.Save(stream,ImageFormat.Jpeg);return stream.ToArray();}
        }
    }
}
