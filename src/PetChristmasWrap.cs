using System;
using System.Drawing;

// Scene space is 300 x 190. Material zero is the loose plug at the end of the first act.
internal sealed class ChristmasWrap
{
    internal const int Pickup=1050, Exchange=1990, FirstHook=3500, LastHook=9320;
    internal const int ReturnPose=10500, SeatStart=11100, Duration=13200;
    internal readonly int Age;
    internal readonly float Laid,ActorX,Bend,Tilt,Stride,Step,TreeOffset,TreeOpacity,BoxOpacity;
    internal readonly PointF Left,Right;
    internal readonly bool NearHand;
    private readonly float gathered;
    internal static float Ease(int t,int a,int b){return PetEdgeTravel.Rise(t,a,b);}
    static float Mix(float a,float b,float f){return a+(b-a)*f;}
    static PointF Mix(PointF a,PointF b,float f){return new PointF(Mix(a.X,b.X,f),Mix(a.Y,b.Y,f));}
    static float Sin(double a){return (float)Math.Sin(a);}
    static float Cos(double a){return (float)Math.Cos(a);}
    internal static int SeatMs(int age){return (int)(6480*Ease(age,SeatStart,Duration));}
    internal static float WalkToLedge(int age){return Ease(age,2300,3000);}
    internal static PointF Branch(float u){
        double angle=u*6*Math.PI;
        float radius=30-26*u;
        return new PointF(77+radius*Cos(angle),112-55*u+(2+radius*.085f)*Sin(angle));
    }
    internal static bool Rear(float u){return Sin(6*Math.PI*u)<0;}
    internal static PointF Floor(float u){PointF p=ChristmasStrand.Settled.Wire(u);p.X+=100;return p;}
    internal PointF Hook(float u){var p=Branch(u);p.Y+=TreeOffset;return p;}
    internal ChristmasWrap(int age){
        Age=age;
        Laid=(Ease(age,FirstHook,5520)+Ease(age,5680,7480)+Ease(age,7640,LastHook))/3;
        TreeOffset=37*(1-PetEdgeTravel.Contact(PetEdgeTravel.Sit,PetEdgeTravel.MotionPhase(PetEdgeTravel.Sit,SeatMs(age))));
        TreeOpacity=Ease(age,3000,3450);
        BoxOpacity=1-Ease(age,Exchange,2300);
        float crouch=Ease(age,200,Pickup),carry=Ease(age,Exchange+130,FirstHook);
        gathered=Ease(age,Pickup+100,Exchange);
        float home=Ease(age,LastHook+240,ReturnPose);
        float angle=Laid*(float)(6*Math.PI);
        var hook=Hook(Laid);
        ActorX=Mix(Mix(100,hook.X-52-5*Sin(angle),carry),100,home);
        float windBend=Math.Max(-9,Math.Min(17,hook.Y-115));
        Bend=Mix(23*crouch*(1-gathered),windBend,carry)*(1-home);
        Tilt=Mix(4*crouch*(1-gathered),-4+2*Sin(angle),carry)*(1-home);
        Stride=Sin(Math.PI*carry)+.75f*Math.Abs(Sin(angle))*(1-home)+Sin(Math.PI*home);
        Step=carry*2+Laid*6+home*3;
        PointF restL=new PointF(ActorX+53,119),restR=new PointF(ActorX+125,117);
        var meeting=new PointF(190,108);
        if(age<=Exchange){
            Left=Mix(Mix(restL,Floor(1),crouch),meeting,gathered);
            Right=Mix(Mix(restR,Floor(0),crouch),meeting,gathered);
        }else{
            var bundle=new PointF(ActorX+94-12*Ease(age,7480,8550),112+Bend*.56f+2*Sin(angle));
            Left=Mix(Mix(meeting,hook,carry),restL,home);
            Right=Mix(Mix(meeting,bundle,carry),restR,home);
        }
        NearHand=age<FirstHook || !Rear(Laid) || Laid>=1;
    }
    internal PointF Body(float x,float y){
        double a=Tilt*Math.PI/180;
        // The fringe follows her shoulders; the ends of her hair brush the floor as she crouches.
        float down=Bend*(1-PetEdgeTravel.Rise(y,116,166));
        x-=87;y-=136;
        return new PointF(87+x*Cos(a)-y*Sin(a),136+down+x*Sin(a)+y*Cos(a));
    }
    internal ChristmasStrand.Limb Arm(bool left){
        PointF palm=left?Left:Right;palm.X-=ActorX;
        return new ChristmasStrand.Limb(left,Body(left?74:105,115),palm);
    }
    private static PointF Loose(float u,float length,PointF hand,PointF bundle){
        if(u<=0)return hand;if(u>=1)return bundle;
        // Reserve a real length of wire between the hands as the loose coil runs out.
        float fraction=Math.Min(1,.29f/Math.Max(.001f,length));
        float lead=Math.Min(1,u/fraction);
        PointF p=Mix(hand,bundle,lead);
        p.Y+=Sin(lead*Math.PI)*10*length;
        if(u>fraction){
            float v=(u-fraction)/(1-fraction),coil=(length-.29f)/.71f;
            double angle=v*4*Math.PI;
            p.X+=9*coil*Sin(angle);
            p.Y+=10*coil*(1-Cos(angle))+2.5f*coil*Sin(Math.PI*v);
        }
        return p;
    }
    internal PointF Wire(float u){
        if(Age<=Pickup+100)return Floor(u);
        if(Age<=Exchange){
            // Both ends lift with their palms; the middle comes off the floor a little later.
            var meeting=new PointF(190,108);
            return Mix(Floor(u),Loose(u,1,meeting,meeting),gathered);
        }
        if(Laid>0 && u<=Laid)return Hook(u);
        var tail=Mix(Right,Left,Ease(Age,LastHook-660,LastHook));
        return Loose((u-Laid)/(1-Laid),1-Laid,Left,tail);
    }
    internal bool Behind(float u){
        if(u<=Laid)return Rear(u);
        return Age>=FirstHook && !NearHand && u-Laid<.065f*(1-Laid);
    }
}
