using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

internal sealed class PetActions : IDisposable
{
    internal const int Stretch=8, AnswerPhone=10, Radio=11, SortFiles=13;
    internal sealed class Clip
    {
        internal readonly string Name;
        internal readonly int Milliseconds,Body,ReturnAt,Hold,FirstBeat,SecondBeat,LowerAt,Retract,Afterbeat;
        internal readonly float Strike, Step, Lift, Angle, Stretch;
        internal readonly bool DetailBeforeStrike;
        internal Clip(string name,int ms,float strike=-1,float step=0,float lift=0,float angle=0,float stretch=0,bool detailBeforeStrike=false,bool continuous=false)
        {
            Name=name; Body=ms; Strike=strike<0?.42f:strike; Step=step; Lift=lift; Angle=angle; Stretch=stretch;
            DetailBeforeStrike=detailBeforeStrike;
            if(continuous) {Milliseconds=ms;LowerAt=ms;return;}
            bool illustrated=strike>=0;
            ReturnAt=illustrated?(int)(ms*.735):Math.Min(ms,1900);
            Hold=illustrated?Math.Max(280,Math.Min(650,(ms-2200)/3)):0;
            FirstBeat=850+(int)(ms*.39);
            SecondBeat=1100+(int)(ms*.35);
            LowerAt=ReturnAt+Hold+FirstBeat+SecondBeat;
            Retract=illustrated?(int)(900+ms*.13):1100;
            Afterbeat=illustrated?260:0;
            Milliseconds=LowerAt+Retract+Afterbeat+(illustrated?1550:1250);
        }
    }
    // Slot numbers also index the shared art atlases. Retired slots stay empty.
    internal static readonly Clip[] All = {
        new Clip("日常巡视",4000), new Clip("挥手问好",3000), new Clip("看平板",4000),
        new Clip("闭眼小憩",4500), new Clip("被拎起来",2600), new Clip("落地站稳",1050),
        new Clip("捧杯喝茶",4600,.38f,0,1,-2,.015f), new Clip("咬一口饼干",3400,.46f,2,3,3,-.03f),
        new Clip("伸个懒腰",3900,.38f,0,1,-2,.030f), new Clip("打哈欠",4500,.45f,-1,-2,-5,-.035f),
        new Clip("接听来电",4200,.35f,-3,0,-4), new Clip("对讲机报到",3600,.42f,2,1,2),
        new Clip("给文件盖章",2900,.43f,1,-6,4,-.055f), new Clip("整理档案",4100,.51f,-2,1,-2),
        new Clip("折纸鹤",4200,.53f,-2,2,-3,detailBeforeStrike:true), new Clip("放纸飞机",3000,.40f,8,5,7),
        new Clip("画一颗星",4100,.54f,0,2,-2,detailBeforeStrike:true), new Clip("拍张照片",3500,.43f,0,2,2),
        new Clip("双手比心",3500,.40f,0,4,-3), new Clip("六队敬礼",2800,.33f,0,2,1,.035f),
        new Clip("鞠躬致意",3700,.42f,1,-4,3,-.075f), new Clip("和你击掌",2700,.40f,-5,5,-7,.035f),
        new Clip("跳格子",3000,.35f,10,6,7), new Clip("踢毽子",3200,.41f,-4,9,-6),
        new Clip("抛接星星",3200,.56f,2,-2,4,-.045f), new Clip("转身起舞",3500,.49f,5,7,9),
        new Clip("撑开小伞",4200,.38f,0,-1,-3), new Clip("戴耳机听歌",4600,.40f,2,3,5),
        new Clip("给花浇水",4300,.43f,4,-1,4), new Clip("捉萤火虫",4400,.53f,6,-1,4,-.035f),
        null,new Clip("踏浪跃迁",6500,continuous:true),
        new Clip("打捞记忆碎片",7600,continuous:true),new Clip("循标返航",6900,continuous:true),
        new Clip("在吗在吗·递礼物",6700,continuous:true),new Clip("神秘来电",7100,continuous:true),
        new Clip("对镜自拍",6200,continuous:true),new Clip("即刻落槌·举牌",5900,continuous:true),
        new Clip("叩叩屏幕",5600,continuous:true),new Clip("偷瞄光标",8200,continuous:true),
        new Clip("掀开桌面一角",7100,continuous:true),new Clip("在雾上画心",7500,continuous:true),
        new Clip("推她荡秋千",14800,continuous:true),null,
        new Clip("戳泡泡",12500,continuous:true),new Clip("和她躲猫猫",11200,continuous:true),
        new Clip("坐在任务栏上晃腿",PetEdgeTravel.SeatMotionMs+PetEdgeTravel.ExtraSeatedMs,continuous:true),new Clip("侧靠屏幕边缘",10600,continuous:true),
        null,new Clip("从屏幕边探头",9100,continuous:true)
    };
    private static readonly string[] Groups = {"基础动作","休息片刻","六队值班","手作与留影","和你互动","活动一下","桌边日常","数据海漫游","海特洛日常","屏幕那一侧","一起玩","屏幕边缘"};
    internal readonly PetEdgeArt EdgeArt=new PetEdgeArt();
    internal bool AllowEdgeAmbient=true;
    private readonly Random random;
    private readonly PetPoseSheet sea=new PetPoseSheet(PetPoseSheet.SeaAtlasStart,"data-sea");
    private readonly PetPoseSheet game=new PetPoseSheet(PetPoseSheet.Gift,"game-actions");
    private readonly PetPoseSheet wall=new PetPoseSheet(PetPoseSheet.Knock,"fourth-wall");
    private readonly PetPoseSheet park=new PetPoseSheet(PetPlayground.Swing,"playground");
    private readonly PetPlayground playInput=new PetPlayground();
    private int extraPlayMs;
    private int exitGame=-1,exitGameMs,exitGameExtra;
    private PetPlayground exitInput;
    internal bool CanFinishPlay(int id)
    {
        return PetPlayground.Contains(id) && id==exitGame && exitInput!=null &&
            exitGameMs>All[id].Milliseconds*.12 && exitGameMs<All[id].Milliseconds*.92;
    }
    internal void HoldIncoming(long now) {lastAdvance=now;}
    internal Bitmap FinishPlay(int ms,int limit,Image[] sprites,Size size,bool left,double frame,int mode)
    {
        int advance=(int)(340*(1-Math.Exp(-ms/340.0)));
        return park.DrawPlay(exitGame,exitGameMs+advance,exitGameExtra,sprites,size,left,frame,mode,false,exitInput,Math.Min(1,ms/(float)limit));
    }
    internal bool PlaygroundPointer(int id,int ms,Point pointer,Rectangle area)
    {return playInput.Sample(id,ms,id==current?extraPlayMs:0,pointer,area);}
    internal void AimAtPointer(Point pointer,Rectangle area,long now) {wall.AimAt(pointer,area,now);}
    private readonly int[] recent={-1,-1,-1,-1};
    private readonly double[] weights=new double[All.Length];
    private int current=-1, pending=-1, duration, shown;
    private long lastAdvance, nextAuto=2600;
    private Bitmap sheet, first, second,recovery;
    private Bitmap follow,finish;
    private Bitmap liftedLeft,liftedRight;
    private int beatId=-1;
    private readonly byte[][] basicMaps=new byte[6*10][];
    private int loaded=-1;
    internal PetActions() : this(new Random()) {}
    internal PetActions(Random random) {this.random=random;}
    internal bool Playing {get{return current>=0;}}

    internal static bool Available(int id) {return id>=0 && id<All.Length && All[id]!=null;}

    internal static ToolStripMenuItem Menu(Action<int> play)
    {
        var root=new ToolStripMenuItem("动作点播");
        int id=0;
        for(int group=0;group<Groups.Length;group++) {
            var submenu=new ToolStripMenuItem(Groups[group]);
            root.DropDownItems.Add(submenu);
            int count=group==0?6:4;
            for(int j=0;j<count;j++,id++) {
                if(!Available(id))continue;
                int choice=id;
                var item=submenu.DropDownItems.Add(All[id].Name,null,delegate {play(choice);});
                if(PetPlayground.Contains(id)) item.ToolTipText=PetPlayground.Instructions[id-PetPlayground.Swing];
            }
        }
        return root;
    }
    internal void Play(int id,long now)
    {
        if(id<0 || id>=All.Length) throw new ArgumentOutOfRangeException("id");
        if(!Available(id))return;
        if(PetPlayground.Contains(current) && current!=id) {
            exitGame=current;exitGameMs=Elapsed(now);exitGameExtra=extraPlayMs;exitInput=playInput.Snapshot();
        } else {exitGame=-1;exitInput=null;}
        pending=-1;current=id; lastAdvance=now;shown=0; duration=All[id].Milliseconds;
        playInput.Reset();extraPlayMs=0;
    }
    internal void React(int id,long now)
    {
        if(!Available(id))return;
        if(current>=0) {
            if(current!=id) pending=id;
            return;
        }
        Play(id,now);
    }
    internal void Interrupt(long now)
    {
        current=-1; pending=-1; nextAuto=now+3500;
    }
    private static double Peak(double hour,double center,double radius)
    {
        double distance=Math.Abs(hour-center);
        return Ease((float)(1-Math.Min(distance,24-distance)/radius));
    }
    private int NextAmbient(DateTime local,double workMinutes,bool focused,int baseMode)
    {
        double hour=local.TimeOfDay.TotalHours;
        double meal=Math.Max(Peak(hour,8,1.6),Math.Max(Peak(hour,12.25,1.65),Peak(hour,18.5,1.8)));
        double night=Peak(hour,1.5,6.5);
        double office=Math.Max(Peak(hour,10.25,2.5),Peak(hour,15,3.25));
        double work=focused?1:Math.Min(1,workMinutes/12);
        double rest=Ease((float)((workMinutes-26)/16));
        double sum=0;
        for(int id=2;id<All.Length;id++) {
            if(!Available(id))continue;
            double w=1;
            switch(id) {
                case 2: w=.25+.35*office+work;break;
                case 11: case 12: case 13: w=.65+1.5*office+6*work;break;
                case 3: w=.15+2*night;break;
                case 9: w=.45+13*night+1.2*rest;break;
                case 4: case 5: w=0;break;
                case 6: case 7: w=.9+13*meal+(id==6?3*rest:0);break;
                case 8: w=1+7*rest+.7*night;break;
                case 27: case 29: w=1+2.5*night;break;
                case 21: case 22: case 23: case 25: w=(1-.75*night)*(1-.65*work);break;
                case PetPoseSheet.Surf: w=(1.4-.8*night)*(1-.55*work);break;
                case PetPoseSheet.Salvage: w=1.1+.8*night;break;
                case PetPoseSheet.Beacon: w=1.1+.45*office;break;
                case PetPoseSheet.Gift: w=.72+.5*rest;break;
                case PetPoseSheet.MysteryCall: w=.65+.6*office;break;
                case PetPoseSheet.Selfie: case PetPoseSheet.Bid: w=(1.15-.6*night)*(1-.6*work);break;
                case PetPoseSheet.Knock: case PetPoseSheet.Peel: w=.70*(1-.65*work);break;
                case PetPoseSheet.CursorWatch: w=.90*(1-.45*work);break;
                case PetPoseSheet.FogHeart: w=.65+.35*night;break;
                case PetPlayground.Swing: case PetPlayground.Bubbles: case PetPlayground.Peek:
                    w=.85*(1-.62*work)*(1-.42*night);break;
                case PetEdgeTravel.Sit: case PetEdgeTravel.Lean: case PetEdgeTravel.Peek:
                    w=AllowEdgeAmbient?(id==PetEdgeTravel.Sit || id==PetEdgeTravel.Lean?.95+.50*rest:.58)*(1-.7*work):0;break;
            }
            if(focused && id!=6 && id!=7 && id!=8 && id!=9 && id!=11 && id!=12 && id!=13 && id!=14 && id!=16 && id!=27 && id!=28 && id!=PetPoseSheet.Salvage) w=0;
            if(id==baseMode || Array.IndexOf(recent,id)>=0) w=0;
            weights[id]=w;sum+=w;
        }
        double pick=random.NextDouble()*sum;
        int choice=2;
        while(choice<All.Length-1 && (pick-=weights[choice])>=0) choice++;
        Array.Copy(recent,0,recent,1,recent.Length-1);
        recent[0]=choice;
        return choice;
    }
    internal int Resolve(long now,bool allowAmbient,DateTime local,double workMinutes,bool focused,int baseMode)
    {
        if(current>=6 && pending>=0) {
            Clip outgoing=All[current];
            if(Elapsed(now)>=outgoing.LowerAt+outgoing.Retract+outgoing.Afterbeat) {
                // The prop is lowered. Hand this pose to the next gesture before returning to idle.
                Play(pending,now);
                return current;
            }
        }
        if(current>=0 && shown>=duration) {
            current=-1;
            if(pending>=0) {Play(pending,now);return current;}
            nextAuto=now+(focused?random.Next(4000,9001):random.Next(1800,5001));
        }
        if(current<0 && allowAmbient && now>=nextAuto) {
            current=NextAmbient(local,workMinutes,focused,baseMode);lastAdvance=now;shown=0;
            playInput.Reset();extraPlayMs=0;
            duration=(int)(All[current].Milliseconds*(.94+.18*random.NextDouble()));
        }
        if(current>=0) {
            // WinForms can stall while a menu, expensive redraw or foreground app is busy.
            // Resume from the last presented pose instead of skipping a whole closing gesture.
            int step=(int)Math.Max(0,Math.Min(85,now-lastAdvance));
            // Keep a live game in its middle section while the player is participating.
            // Its physical time still advances, so ropes and bubbles keep moving.
            if(PetPlayground.Contains(current) && pending<0 && shown>=duration*.40 && shown<duration*.81 &&
               playInput.Engaged(current,(Elapsed(now)+extraPlayMs)*.001f))
                extraPlayMs+=step;
            else shown=Math.Min(duration,shown+step);
            lastAdvance=now;
        }
        return current;
    }
    internal int Elapsed(long now)
    {
        return (int)((long)shown*All[current].Milliseconds/duration);
    }

    private void LoadPair(int id)
    {
        if(loaded==id)return;
        if(sheet==null) {
            using(var stream=typeof(PetActions).Assembly.GetManifestResourceStream("PetActions.png")) {
                if(stream==null) throw new InvalidDataException("Missing animation atlas");
                using(var source=new Bitmap(stream)) {
                    if(source.Width%4!=0 || source.Height%12!=0) throw new InvalidDataException("Invalid animation atlas");
                    // Decode once; switching performances then copies two small rectangles from memory.
                    sheet=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppPArgb);
                    using(var g=Graphics.FromImage(sheet)) {
                        g.CompositingMode=CompositingMode.SourceCopy;g.DrawImageUnscaled(source,0,0);
                    }
                }
            }
        }
        if(first!=null)first.Dispose();
        if(second!=null)second.Dispose();
        if(recovery!=null)recovery.Dispose();
        int cell=id-6,w=sheet.Width/4,h=sheet.Height/12;
        var tile=new Rectangle(cell%4*w,cell/4*2*h,w,h);
        first=sheet.Clone(tile,PixelFormat.Format32bppPArgb);
        tile.Y+=h;
        second=sheet.Clone(tile,PixelFormat.Format32bppPArgb);
        int exitTile=PetTransitions.RecoveryIndex(id);
        recovery=exitTile==cell?null:sheet.Clone(new Rectangle(exitTile%4*w,exitTile/4*2*h,w,h),PixelFormat.Format32bppPArgb);
        loaded=id;
    }

    private static float Ease(float x) {x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);}
    private static void LoadStrip(string name,out Bitmap a,out Bitmap b)
    {
        using(var stream=typeof(PetActions).Assembly.GetManifestResourceStream(name))
        using(var strip=new Bitmap(stream)) {
            var tile=new Rectangle(0,0,strip.Width/2,strip.Height);
            a=strip.Clone(tile,PixelFormat.Format32bppPArgb);
            tile.X+=tile.Width;
            b=strip.Clone(tile,PixelFormat.Format32bppPArgb);
        }
    }
    private Bitmap BeatImage(int id,bool last)
    {
        if(id!=beatId) {
            Bitmap a,b;
            LoadStrip("beat-"+id+".png",out a,out b);
            if(follow!=null)follow.Dispose();
            if(finish!=null)finish.Dispose();
            follow=a;finish=b;beatId=id;
        }
        return last?finish:follow;
    }
    private Bitmap Blend(Bitmap from,Bitmap to,float progress,int id,int pair)
    {
        if(id>=6)return PetTransitions.Between(from,to,progress,id,pair);
        int index=id*10+pair;
        if(basicMaps[index]==null)basicMaps[index]=PetTransitions.MatchScenes(from,to);
        return PetTransitions.BetweenMapped(from,to,progress,basicMaps[index],0);
    }
    internal Bitmap Draw(int id,int elapsed,Image[] sprites,Size size,bool faceLeft)
    {
        return DrawLive(id,elapsed,sprites,size,faceLeft,elapsed/(double)PetArt.BeatMilliseconds,0);
    }
    internal static Bitmap Rest(Image[] sprites,Size size,bool faceLeft,double frame,int mode)
    {
        return PetArt.Companion(sprites[mode==1?2:mode==2?3:0],sprites[1],size.Width,size.Height,frame,mode,faceLeft,-1);
    }
    private Size strandMapSize;
    private bool strandMapMirror,strandMapFacing;
    private byte[] strandRestMap;
    private byte[] wrapRestMap;
    private readonly PetDateArt dateArt=new PetDateArt();
    internal int DateGestureDuration(DateGesture gesture){ return dateArt.DurationOf(gesture); }
    internal Bitmap DrawDateGesture(DateGesture gesture,int age,Size size,Image[] sprites,bool faceLeft,double frame){
        return dateArt.Draw(gesture,age,size,sprites,faceLeft,frame);
    }
    private Size wrapMapSize;
    private bool wrapMapMirror,wrapMapFacing;
    internal void DrawWrappingGloves(Graphics g,ChristmasWrap pose){park.Puppet.WrappingGloves(g,pose);}
    internal Bitmap DrawWrapping(ChristmasWrap pose,Size size,bool mirror,Image[] sprites,bool faceLeft,double frame){
        var body=park.Puppet.WrapBody(pose,size,mirror);
        float ink=ChristmasWrap.Ease(pose.Age,0,500)*(1-ChristmasWrap.Ease(pose.Age,ChristmasWrap.ReturnPose,ChristmasWrap.SeatStart));
        if(ink>=1)return body;
        using(body)
        using(var rest=Rest(sprites,size,faceLeft,frame,0)){
            if(ink<=0)return (Bitmap)rest.Clone();
            if(wrapRestMap==null || size!=wrapMapSize || mirror!=wrapMapMirror || faceLeft!=wrapMapFacing){
                wrapRestMap=PetTransitions.MatchScenes(rest,body);wrapMapSize=size;wrapMapMirror=mirror;wrapMapFacing=faceLeft;
            }
            return PetTransitions.BetweenMapped(rest,body,ink,wrapRestMap,0);
        }
    }
    internal Bitmap DrawChristmasStrand(int age,Size size,bool mirror,int color,Image[] sprites,bool faceLeft,double frame){
        Bitmap figure=park.DrawStrand(age,size,mirror,color);
        if(age<=ChristmasStrand.SettledAt)return figure;
        using(figure)
        using(var rest=Rest(sprites,size,faceLeft,frame,0)){
            if(strandRestMap==null || strandMapSize!=size || strandMapMirror!=mirror || strandMapFacing!=faceLeft){
                strandRestMap=PetTransitions.MatchScenes(figure,rest);
                strandMapSize=size;strandMapMirror=mirror;strandMapFacing=faceLeft;
            }
            float t=PetEdgeTravel.Rise(age,ChristmasStrand.SettledAt,ChristmasStrand.Duration-35);
            return t>=1?(Bitmap)rest.Clone():PetTransitions.BetweenMapped(figure,rest,t,strandRestMap,0);
        }
    }
    internal Bitmap DrawLive(int id,int elapsed,Image[] sprites,Size size,bool faceLeft,double frame,int mode)
    {
        return DrawClip(id,elapsed,sprites,size,faceLeft,frame,mode,true);
    }
    internal Bitmap DrawClip(int id,int elapsed,Image[] sprites,Size size,bool faceLeft,double frame,int mode,bool enterFromRest)
    {
        if(!Available(id))return Rest(sprites,size,faceLeft,frame,mode);
        Clip clip=All[id];
        int remaining=clip.Milliseconds-elapsed;
        if((elapsed<=0 && enterFromRest) || remaining<=55) return Rest(sprites,size,faceLeft,frame,mode);
        if(PetEdgeTravel.Contains(id))return EdgeArt.Draw(id,elapsed,sprites,size,faceLeft,frame,mode,null,faceLeft);
        if(PetPlayground.Contains(id))
            return park.DrawPlay(id,elapsed,id==current?extraPlayMs:0,sprites,size,faceLeft,frame,mode,enterFromRest,playInput);
        if(id>=PetPoseSheet.SeaAtlasStart) {
            var sheetForClip=id>=PetPoseSheet.Knock?wall:id>=PetPoseSheet.Gift?game:sea;
            return sheetForClip.Draw(id,elapsed/(float)clip.Milliseconds,sprites,size,faceLeft,frame,mode,enterFromRest);
        }
        float onset=clip.ReturnAt/(float)clip.Body;
        // Start the follow-through as soon as the weight lands. The authored pause
        // gives that first motion more time, rather than pinning the hand in place.
        int extra=elapsed-clip.ReturnAt;
        int firstTravel=clip.Hold+clip.FirstBeat;
        float lastBeat=onset+(1-onset)*.65f;
        if(extra>=0 && elapsed<clip.LowerAt) {
            bool secondBeat=extra>=firstTravel;
            float u=secondBeat?(extra-firstTravel)/(float)clip.SecondBeat:extra/(float)firstTravel;
            float travel=onset+(lastBeat-onset)*Ease(extra/(float)(firstTravel+clip.SecondBeat));
            float mix=PetTransitions.Travel(u);
            return DrawBetweenBeats(id,travel,sprites,size,faceLeft,frame,secondBeat?3:1,secondBeat?4:3,secondBeat?1:0,mix,0);
        }
        int tail=elapsed-clip.LowerAt;
        if(tail>=0) {
            if(tail<clip.Retract) {
                float progress=PetTransitions.Travel(tail/(float)clip.Retract);
                return DrawBetweenBeats(id,lastBeat+(1-lastBeat)*progress,sprites,size,faceLeft,frame,4,2,2,progress,progress);
            }
            int settle=tail-clip.Retract;
            float progressToRest=Ease(settle/(float)(clip.Milliseconds-clip.LowerAt-clip.Retract-55));
            using(var lowered=DrawPose(id,1,sprites,size,faceLeft,frame,2,1))
            using(var rest=Rest(sprites,size,faceLeft,frame,mode))
                return Blend(lowered,rest,progressToRest,id,6+mode);
        }
        float t=elapsed/(float)clip.Body;
        // Let the weight arrive at the accent with zero velocity before its hold.
        float brakeAt=onset*.82f;
        if(t>brakeAt) {
            float u=(t-brakeAt)/(onset-brakeAt);
            t=brakeAt+(onset-brakeAt)*(u+u*u*(1-u));
        }
        float entryLength=Math.Min(940f,clip.Body*.27f);
        float entry=PetTransitions.Travel(elapsed/entryLength);
        if(enterFromRest && entry<1)
            using(var rest=Rest(sprites,size,faceLeft,frame,mode))
            using(var pose=DrawPose(id,t,sprites,size,faceLeft,frame,0,0))
                return Blend(rest,pose,entry,id,mode);
        float changeStart=Math.Max(entryLength/clip.Body,clip.Strike-.14f);
        float changeEnd=Math.Min(.70f,Math.Max(clip.Strike+.16f,changeStart+.27f));
        float change=PetTransitions.Travel((t-changeStart)/(changeEnd-changeStart));
        if(id<6 || change<=0 || change>=1) return DrawPose(id,t,sprites,size,faceLeft,frame,change>=1?1:0,0);
        using(var before=DrawPose(id,t,sprites,size,faceLeft,frame,0,0))
        using(var after=DrawPose(id,t,sprites,size,faceLeft,frame,1,0))
            return clip.DetailBeforeStrike?PetTransitions.BetweenBeats(before,after,change,id,3):Blend(before,after,change,id,4);
    }

    private Bitmap DrawBetweenBeats(int id,float t,Image[] sprites,Size size,bool faceLeft,double frame,
                                    int from,int to,int pair,float mix,float recoveryProgress)
    {
        if(mix<=0 || mix>=1)return DrawPose(id,t,sprites,size,faceLeft,frame,mix<=0?from:to,recoveryProgress);
        using(var a=DrawPose(id,t,sprites,size,faceLeft,frame,from,recoveryProgress))
        using(var b=DrawPose(id,t,sprites,size,faceLeft,frame,to,recoveryProgress))
            return PetTransitions.BetweenBeats(a,b,mix,id,pair);
    }

    internal Bitmap LoweredPose(int id,Image[] sprites,Size size,bool faceLeft,double frame)
    {
        return DrawPose(id,1,sprites,size,faceLeft,frame,2,1);
    }
    private Bitmap DrawPose(int id,float t,Image[] sprites,Size size,bool faceLeft,double frame,int keyIndex,float recoveryProgress)
    {
        Clip clip=All[id];
        // For the crafts, finish creasing the paper or drawing the stroke before
        // the original illustration that already shows the completed object.
        if(clip.DetailBeforeStrike) {
            if(keyIndex==1)keyIndex=3;
            else if(keyIndex==3)keyIndex=1;
        }
        Bitmap key;
        if(keyIndex>=3) key=BeatImage(id,keyIndex==4);
        else {
            if(id<4) return Rest(sprites,size,faceLeft,frame,id);
            if(id==4) return keyIndex==2?Land(sprites,size,recoveryProgress,0):
                PetArt.HeldAt(sprites[4],size.Width,size.Height,frame,(float)(270*Math.Sin(t*Math.PI*2)));
            if(id==5) return Land(sprites,size,t,140*(1-t));
            LoadPair(id);
            key=keyIndex==2?(recovery??first):keyIndex==1?second:first;
        }
        var image=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(image)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            float scale=Math.Min(size.Width/170f,size.Height/190f);
            g.TranslateTransform((size.Width-170*scale)/2,(size.Height-190*scale)/2);g.ScaleTransform(scale,scale);
            PetArt.Platform(g,frame,0,169);
            float hit=Ease((t-clip.Strike+.10f)/.20f);
            // Settle the weight over her feet before changing back to the live standing drawing.
            float recover=1-Ease((t-.57f)/.22f);
            float anticipation= (float)Math.Sin(Math.PI*Math.Min(1,t/clip.Strike));
            float action=hit*recover;
            float beat=(float)Math.Sin(t*2*Math.PI);
            float hop=(id==22 || id==23 || id==25)?(float)Math.Sin(Math.PI*Ease((t-.18f)/.55f)):action;
            float sway=id==27?(float)Math.Sin(5*Math.PI*t)*action:0;
            var pose=g.Save();
            // A little compression on contact grounds the landing before the raised foot comes down.
            bool onFeet=id==22 || id==23 || id==25 || id==29;
            float settle=onFeet?(float)Math.Sin(Math.PI*recoveryProgress)*(1-recoveryProgress):0;
            // Breathing carries across every key, including the pause with a prop in hand.
            float breath=(float)Math.Sin((frame%32)*2*Math.PI/32);
            g.TranslateTransform(85+clip.Step*(action-.25f*anticipation)+3*sway,170-clip.Lift*hop-.85f*beat+1.8f*settle-.42f*breath);
            g.RotateTransform(clip.Angle*(action-.32f*anticipation)+4*sway+.32f*breath);
            float stretch=1+clip.Stretch*action+.012f*beat-.035f*settle;
            // The turning artwork itself shows her in profile.
            g.ScaleTransform(1/stretch,stretch);
            float h=keyIndex==2 ? PoseHeights.Value[PetTransitions.RecoveryIndex(id)+6,0] :
                PoseHeights.Value[id,keyIndex<=1 ? keyIndex : keyIndex-1];
            float w=h*key.Width/key.Height;
            g.DrawImage(key,new RectangleF(-w/2,-h,w,h));
            g.Restore(pose);
            float fx=(t-clip.Strike)/(1-clip.Strike);
            if(fx>=0 && fx<.96f) Accent(g,id,fx);
        }
        return image;
    }
    private static readonly Lazy<int[,]> PoseHeights=new Lazy<int[,]>(LoadPoseHeights);
    private static int[,] LoadPoseHeights()
    {
        var heights=new int[All.Length,4];
        for(int id=0;id<All.Length;id++)
            for(int k=0;k<4;k++) heights[id,k]=168;
        using(var reader=new StreamReader(typeof(PetActions).Assembly.GetManifestResourceStream("pose-heights.csv"))) {
            string row;
            while((row=reader.ReadLine())!=null) {
                if(row.Length==0 || row[0]=='#')continue;
                var cells=row.Split(',');
                int id=int.Parse(cells[0],System.Globalization.CultureInfo.InvariantCulture);
                for(int k=0;k<4;k++) heights[id,k]=int.Parse(cells[k+1],System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        return heights;
    }
    internal Bitmap Land(Image[] sprites,Size size,float t,float velocity)
    {
        float stage=Math.Min(6,Math.Max(0,t)*6);
        float shift=Ease((t-.18f)/.56f);
        if(shift<=0 || shift>=1)
            return PetArt.LandingAt(sprites[shift<=0?4:0],size.Width,size.Height,stage,velocity);
        using(var held=PetArt.LandingAt(sprites[4],size.Width,size.Height,stage,velocity))
        using(var standing=PetArt.LandingAt(sprites[0],size.Width,size.Height,stage,velocity))
            return Blend(held,standing,shift,5,4);
    }
    internal Bitmap Held(Image original,Size size,double frame,float velocity,long elapsed)
    {
        if(elapsed<850)return PetArt.HeldAt(original,size.Width,size.Height,frame,velocity);
        if(liftedLeft==null)LoadStrip("lifted.png",out liftedLeft,out liftedRight);
        long time=elapsed-850;
        bool entering=time<820;
        float mix=entering?Ease(time/820f):
            (1-(float)Math.Cos(2*Math.PI*((time-820)%4200)/4200))*.5f;
        Image start=entering?original:liftedLeft,end=entering?liftedLeft:liftedRight;
        if(mix<.001f || mix>.999f)
            return PetArt.HeldAt(mix<.001f?start:end,size.Width,size.Height,frame,velocity);
        using(var a=PetArt.HeldAt(start,size.Width,size.Height,frame,velocity))
        using(var b=PetArt.HeldAt(end,size.Width,size.Height,frame,velocity))
            return PetTransitions.BetweenHeld(a,b,mix,entering);
    }
    internal const int LandingMilliseconds=2100;
    internal Bitmap Release(Image[] sprites,Size size,double frame,float velocity,int elapsed)
    {
        if(elapsed<230)return Land(sprites,size,elapsed/900f,velocity);
        if(elapsed<690) {
            using(var landed=Land(sprites,size,elapsed/900f,velocity))
            using(var crouch=DrawPose(5,1,sprites,size,false,frame,3,0))
                return PetTransitions.BetweenBeats(landed,crouch,Ease((elapsed-230)/460f),5,0);
        }
        if(elapsed<1480)
            return DrawBetweenBeats(5,1,sprites,size,false,frame,3,4,1,Ease((elapsed-720)/710f),0);
        return DrawBetweenBeats(5,1,sprites,size,false,frame,4,2,2,Ease((elapsed-1530)/570f),1);
    }

    private static void Spark(Graphics g,Pen p,float x,float y,float r)
    {
        g.DrawLine(p,x-r,y,x+r,y);g.DrawLine(p,x,y-r,x,y+r);
    }
    private static void Accent(Graphics g,int id,float u)
    {
        float fade=(float)Math.Sin(Math.PI*Math.Min(1,u/.96f));
        float rise=1-(1-u)*(1-u);
        int a=(int)(194*fade);
        using(var ice=new Pen(Color.FromArgb(a,148,229,246),1.45f))
        using(var lilac=new Pen(Color.FromArgb(a,228,185,245),1.4f))
        using(var gold=new Pen(Color.FromArgb(a,255,216,142),1.5f)) {
            ice.StartCap=ice.EndCap=lilac.StartCap=lilac.EndCap=gold.StartCap=gold.EndCap=LineCap.Round;
            float x,y,r;
            switch(id) {
                case 6: case 9: // steam and a sleepy exhale
                    x=id==6?75:117; y=id==6?77:65;
                    for(int i=0;i<2;i++)g.DrawBezier(ice,x+i*6,y-7*rise,x-5+i*6,y-9-9*rise,x+6+i*6,y-10-12*rise,x+i*6,y-14-12*rise);
                    break;
                case 7:
                    for(int i=0;i<3;i++)Spark(g,gold,53-i*4-4*u,87+i*3+13*u*u,1.4f);break;
                case 8:
                    g.DrawArc(gold,36,22-4*rise,24,17,180,65);g.DrawArc(gold,107,22-4*rise,24,17,294,65);break;
                case 10: case 11:
                    for(int i=0;i<3;i++){r=6+4*i+5*rise;g.DrawArc(ice,48-r,72-r,r*2,r*2,170,82);}break;
                case 12:
                    g.DrawEllipse(gold,74-12*rise,100-3*rise,17+24*rise,4+6*rise);break;
                case 13: g.DrawLine(ice,94,98-7*rise,109,95-7*rise);g.DrawLine(ice,96,101-7*rise,105,99-7*rise);break;
                case 14: Spark(g,lilac,51,81-4*rise,3+2*fade);break;
                case 15:
                    g.DrawBezier(ice,115,89,123,90,130,78,140+10*rise,70-6*rise);break;
                case 16: Spark(g,gold,96,91,2+3*fade);break;
                case 17:
                    for(int i=0;i<6;i++) {
                        double ang=i*Math.PI/3;float dx=(float)Math.Cos(ang),dy=(float)Math.Sin(ang);
                        g.DrawLine(gold,65+dx*7,78+dy*7,65+dx*(8+7*fade),78+dy*(8+7*fade));
                    }break;
                case 18:
                    x=118+3*rise;y=73-14*rise;
                    g.DrawBezier(lilac,x,y,x-12,y-8,x-5,y-13,x,y-6);g.DrawBezier(lilac,x,y-6,x+6,y-13,x+10,y-8,x,y);break;
                case 19: Spark(g,ice,53,63,2+4*fade);break;
                case 20: g.DrawArc(lilac,112,58+4*rise,12,16,302,88);break;
                case 21: for(int i=0;i<3;i++)g.DrawLine(gold,47-i*2,75+i*4,39-i*3-3*rise,71+i*6);break;
                case 22: case 23: g.DrawArc(ice,id==22?41:92,134-5*rise,38+9*rise,20,id==22?63:222,71);break;
                case 24: Spark(g,gold,59,56-11*(float)Math.Sin(Math.PI*u),2+2*fade);break;
                case 25: g.DrawArc(lilac,38,123,96,18,15+220*u,90);break;
                case 26: for(int i=0;i<3;i++)g.DrawLine(ice,35+i*35,24+14*rise+i%2*5,32+i*35,30+14*rise+i%2*5);break;
                case 27:
                    x=120+4*rise;y=65-12*rise;g.DrawEllipse(lilac,x-3,y,5,3);g.DrawLine(lilac,x+2,y+1,x+2,y-10);g.DrawLine(lilac,x+2,y-10,x+6,y-8);break;
                case 28: for(int i=0;i<3;i++){x=107+i*3+5*rise;y=125+i*3+11*rise;g.DrawLine(ice,x,y,x+1.4f,y+3);}break;
                case 29: x=118+8*(float)Math.Cos(5*u);y=83-9*(float)Math.Sin(6*u);Spark(g,gold,x,y,1.5f+2.6f*fade);break;
            }
        }
    }
    public void Dispose()
    {
        EdgeArt.Dispose();
        dateArt.Dispose();
        sea.Dispose();
        game.Dispose();
        wall.Dispose();
        park.Dispose();
        if(first!=null)first.Dispose();if(second!=null)second.Dispose();
        if(recovery!=null)recovery.Dispose();
        if(follow!=null)follow.Dispose();
        if(finish!=null)finish.Dispose();
        if(liftedLeft!=null)liftedLeft.Dispose();
        if(liftedRight!=null)liftedRight.Dispose();
        if(sheet!=null)sheet.Dispose();
    }
}
