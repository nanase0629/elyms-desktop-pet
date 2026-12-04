using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

internal sealed class ChristmasDesktop : IDisposable
{
    internal readonly ChristmasScene Scene=new ChristmasScene();
    private readonly CompanionMemory memory;
    private readonly LayerWindow layer;
    private readonly Func<long> clock;
    private readonly Func<int,string,byte[]> photo;
    private readonly Action<string> thought,error;
    private string run;
    private Rectangle bounds;
    private float unit;
    private bool mirror;
    private long lastPaint=-1000;
    private ChristmasStage painted;
    internal ChristmasDesktop(IntPtr owner,CompanionMemory ledger,Func<long> time,Func<int,string,byte[]> takePhoto,Action<string> speak,Action<string> report){
        memory=ledger;clock=time;photo=takePhoto;thought=speak;error=report;
        layer=new LayerWindow("曳尔沐 · 圣诞灯串",owner,true);
        layer.SetInteractive(true);layer.HitAt=p=>Hit(p)>=0;
        layer.Tapped+=Touch;Scene.Checkpoint=Save;
        var book=memory.Holiday;
        if(memory.HasChristmas && book.Run!=null && Enum.IsDefined(typeof(ChristmasStage),book.Stage) && Enum.IsDefined(typeof(ChristmasPart),book.Part)){
            var stage=(ChristmasStage)book.Stage;
            run=book.Run;Scene.Set((ChristmasPart)book.Part,stage==ChristmasStage.Wait?ChristmasStage.Parked:stage,book.Color,clock());
        }
    }
    internal bool Start(ChristmasPart part,int color){return Begin(part,color,0);}
    internal bool Invite(DateTime local){
        return memory.CanInviteChristmas(local) && Begin(ChristmasPart.Together,0,local.Year);
    }
    private bool Begin(ChristmasPart part,int color,int inviteYear){
        if(!memory.HasChristmas || color<0 || color>2)return false;
        var stage=inviteYear!=0?ChristmasStage.Parked:ChristmasScene.First(part);
        string id=Guid.NewGuid().ToString("N");
        if(!memory.SaveChristmas(b=>{b.Run=id;b.Stage=(int)stage;b.Part=(int)part;b.Color=color;
            if(inviteYear!=0)b.InviteYear=inviteYear;})){error(memory.Error);return false;}
        run=id;Scene.Set(part,stage,color,clock());lastPaint=-1000;return true;
    }
    private bool Save(ChristmasStage next,int color){
        var prior=Scene.Stage;var book=memory.Holiday;
        if(run!=book.Run || !memory.HasChristmas)return false;
        string today=DateTime.Now.ToString("yyyy-MM-dd");
        CompanionMemory.ChristmasPhoto card=null;
        if(prior==ChristmasStage.Portrait && next==ChristmasStage.Leave && !book.Photos.Exists(p=>p.Id==run)){
            card=new CompanionMemory.ChristmasPhoto{Id=run,Day=today,Color=color,Jpeg=Convert.ToBase64String(photo(color,today))};
        }
        bool ok=memory.SaveChristmas(b=>{
            b.Color=color;b.Stage=(int)next;
            if(next==ChristmasStage.Light){b.LastLitDay=today;b.LastLitColor=color;}
            if(card!=null)b.Photos.Add(card);
            if(next==ChristmasStage.Off)b.Run=null;
        });
        if(!ok){error(memory.Error);return false;}
        lastPaint=-1000;return true;
    }
    private PointF Local(Point p){
        float x=(p.X-bounds.X)/unit;
        return new PointF(mirror?300-x:x,(p.Y-bounds.Y)/unit);
    }
    private int Hit(Point p){return bounds.Contains(p)&&unit>0?ChristmasArt.Hit(Scene.Stage,Local(p)):-1;}
    private void Touch(Point p){
        int hit=Hit(p);
        if(hit==3){
            if(Scene.Tap(clock()) && Scene.Stage==ChristmasStage.Light)thought(Scene.Description+"从刚发生的小事自然接一句。");
        }else if(hit>=0)Scene.Choose(hit,clock());
    }
    internal void Hide(){if(layer.Visible)layer.Hide();bounds=Rectangle.Empty;}
    internal void Draw(Rectangle actor,Rectangle screen,Rectangle work,long now,PetActions actions){
        if(Scene.Stage!=ChristmasStage.Off && (run!=memory.Holiday.Run || !memory.HasChristmas))
            Scene.Set(Scene.Part,ChristmasStage.Off,Scene.Color,now);
        if(Scene.Stage==ChristmasStage.Off || (Scene.Stage==ChristmasStage.Pull && Scene.Age(now)<ChristmasStrand.SettledAt)){Hide();return;}
        unit=Math.Min(actor.Width/170f,actor.Height/190f);if(unit<=0)return;
        bool flip=actor.Left+actor.Width/2<screen.Left+screen.Width/2;
        int w=(int)Math.Ceiling(300*unit),h=(int)Math.Ceiling(171*unit);
        int x=actor.Left-(int)Math.Round((flip?30:100)*unit)+(actor.Width-(int)(170*unit))/2;
        int y=actor.Top+(actor.Height-(int)(190*unit))/2;
        if(Scene.Stage==ChristmasStage.Parked || Scene.Stage==ChristmasStage.Portrait ||
           Scene.Stage==ChristmasStage.Light || (Scene.Stage==ChristmasStage.Leave && Scene.Part!=ChristmasPart.Strand))
            y=Math.Min(work.Bottom,screen.Bottom)-(int)Math.Ceiling(130*unit);
        var next=new Rectangle(x,y,w,h);
        bool redraw=!layer.Visible || next.Size!=bounds.Size || painted!=Scene.Stage || mirror!=flip ||
            Scene.Stage==ChristmasStage.Dress || (Scene.Stage!=ChristmasStage.Parked && now-lastPaint>=30) || lastPaint<0;
        mirror=flip;
        if(redraw){
            bounds=next;using(var bitmap=new Bitmap(w,h,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(bitmap)){
                g.ScaleTransform(unit,unit);
                if(flip){g.TranslateTransform(300,0);g.ScaleTransform(-1,1);}
                ChristmasArt.Props(g,Scene.Stage,Scene.Age(now),Scene.Color,Local(Cursor.Position),true,Scene.Part==ChristmasPart.Strand,actions);
                layer.Put(bitmap,x,y);
            }
            painted=Scene.Stage;lastPaint=now;
        }else if(next.Location!=bounds.Location){layer.Move(x,y);bounds=next;}
        layer.ShowOnDesktop();
    }
    public void Dispose(){layer.Dispose();}
}
