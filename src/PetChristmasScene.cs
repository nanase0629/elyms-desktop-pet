using System;

// The shop and the desktop run the same clock. Only the desktop attaches a journal checkpoint.
internal sealed class ChristmasScene
{
    internal ChristmasStage Stage {get;private set;}
    internal ChristmasPart Part {get;private set;}
    internal int Color {get;private set;}
    internal long Since {get;private set;}
    internal Func<ChristmasStage,int,bool> Checkpoint;
    internal bool Performing {get{return Stage!=ChristmasStage.Off && Stage!=ChristmasStage.Parked;}}
    internal int Age(long now){return (int)Math.Min(86400000,Math.Max(0,now-Since));}
    internal static ChristmasStage First(ChristmasPart part){
        return part==ChristmasPart.Tree?ChristmasStage.Dress:part==ChristmasPart.Photo?ChristmasStage.Portrait:ChristmasStage.Pull;
    }
    internal void Set(ChristmasPart part,ChristmasStage stage,int color,long now){
        Part=part;Stage=stage;Color=Math.Max(0,Math.Min(2,color));Since=now;
    }
    private bool Change(ChristmasStage next,int color,long now){
        if(Checkpoint!=null && !Checkpoint(next,color)){Stage=ChristmasStage.Off;return false;}
        Set(Part,next,color,now);return true;
    }
    internal bool Choose(int color,long now){
        return (Stage==ChristmasStage.Wait || Stage==ChristmasStage.Dress) && color>=0 && color<=2 && Change(Stage,color,Stage==ChristmasStage.Dress?Since:now);
    }
    internal bool Tap(long now){
        if(Stage==ChristmasStage.Parked)return Change(ChristmasStage.Wait,Color,now);
        return Stage==ChristmasStage.Wait && Change(ChristmasStage.Light,Color,now);
    }
    internal void Hide(long now){if(Stage!=ChristmasStage.Off)Change(ChristmasStage.Off,Color,now);}
    internal void Advance(long now){
        int t=Age(now);
        switch(Stage){
            case ChristmasStage.Pull:if(t>=ChristmasStrand.Duration)Change(Part==ChristmasPart.Strand?ChristmasStage.Leave:ChristmasStage.Dress,Color,now);break;
            case ChristmasStage.Dress:if(t>=ChristmasWrap.Duration)Change(ChristmasStage.Wait,Color,now);break;
            case ChristmasStage.Wait:if(t>=18500)Change(ChristmasStage.Parked,Color,now);break;
            case ChristmasStage.Light:if(t>=4100)Change(Part==ChristmasPart.Together?ChristmasStage.Portrait:ChristmasStage.Leave,Color,now);break;
            case ChristmasStage.Portrait:if(t>=6200)Change(ChristmasStage.Leave,Color,now);break;
            case ChristmasStage.Leave:if(t>=1600)Change(ChristmasStage.Off,Color,now);break;
        }
    }
    internal int Pose(long now,out int ms){
        int t=Age(now);ms=t;
        switch(Stage){
            case ChristmasStage.Pull:return -1; // The articulated hands and reel are rendered together.
            case ChristmasStage.Dress:ms=ChristmasWrap.SeatMs(t);return PetEdgeTravel.Sit;
            case ChristmasStage.Wait:ms=t<16500?6480+t:22980+(int)((Math.Min(t,18500)-16500)*7.1);return PetEdgeTravel.Sit;
            case ChristmasStage.Light:ms=t<2000?24700+t:26700+(int)((t-2000)*5.2);return PetEdgeTravel.Sit;
            case ChristmasStage.Portrait:
                // First she glances sideways. On the second exposure she poses for the camera.
                if(t<2400){ms=900+(int)(t*.8);return 39;}
                ms=Math.Min(6000,t-2400+550);return 36;
            case ChristmasStage.Leave:ms=Part==ChristmasPart.Strand?t:1000+t;return 20;
            default:return -1;
        }
    }
    internal string Description {
        get {switch(Stage){
            case ChristmasStage.Pull:return "正弯腰从脚边的礼盒里抽灯串，换一只手接住线头，再慢慢放好。";
            case ChristmasStage.Dress:return "正把刚才抽出的灯串拾起来，从下往上一圈圈绕到圣诞树枝上。";
            case ChristmasStage.Wait:case ChristmasStage.Parked:return "树尖的最后一盏灯还在等鉴定师来点。";
            case ChristmasStage.Light:return "鉴定师刚亲手点亮了"+ChristmasArt.ColorName(Color)+"的小树。";
            case ChristmasStage.Portrait:return "正在圣诞树旁拍两格合影。";
            default:return "";
        }}
    }
}
