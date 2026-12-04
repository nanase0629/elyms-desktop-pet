using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

internal sealed class ChristmasPreview : Control
{
    private readonly ChristmasScene scene=new ChristmasScene();
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly Timer timer=new Timer{Interval=33};
    private readonly Image[] sprites;
    private readonly PetActions actions;
    private RectangleF stage;
    private PointF pointer=new PointF(77,48);
    private Image card;
    internal ChristmasPart Part {get{return scene.Part;}}
    internal int ColorIndex {get{return scene.Color;}}
    internal ChristmasPreview(Image[] images,PetActions poses){
        sprites=images;actions=poses;DoubleBuffered=true;ResizeRedraw=true;TabStop=true;AccessibleName="圣诞套装互动试玩";
        timer.Tick+=delegate{
            scene.Advance(clock.ElapsedMilliseconds);
            if(scene.Stage==ChristmasStage.Off || scene.Stage==ChristmasStage.Parked)timer.Stop();
            Invalidate();
        };
        VisibleChanged+=delegate{if(Visible && scene.Performing)timer.Start();else timer.Stop();};
    }
    internal void Play(ChristmasPart part){
        if(card!=null){card.Dispose();card=null;}
        scene.Set(part,ChristmasScene.First(part),scene.Color,clock.ElapsedMilliseconds);if(Visible)timer.Start();Invalidate();
    }
    private void Interact(int hit){
        if(hit<0)return;
        if(hit==3)scene.Tap(clock.ElapsedMilliseconds);else scene.Choose(hit,clock.ElapsedMilliseconds);
        timer.Start();Invalidate();
    }
    private PointF Local(Point p){float s=stage.Width/300;return s<=0?PointF.Empty:new PointF((p.X-stage.X)/s,(p.Y-stage.Y)/s);}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);pointer=Local(e.Location);
        Cursor=ChristmasArt.Hit(scene.Stage,pointer)>=0?Cursors.Hand:Cursors.Default;}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();Interact(ChristmasArt.Hit(scene.Stage,Local(e.Location)));}}
    protected override bool IsInputKey(Keys k){return k==Keys.Left || k==Keys.Right || base.IsInputKey(k);}
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);
        if(e.KeyCode==Keys.Left || e.KeyCode==Keys.Right)Interact((scene.Color+(e.KeyCode==Keys.Right?1:2))%3);
        else if(e.KeyCode==Keys.Space || e.KeyCode==Keys.Enter)Interact(3);else return;e.Handled=true;}
    protected override void OnPaint(PaintEventArgs e){
        if(Width<30 || Height<40)return;
        var g=e.Graphics;g.Clear(PetDialogTheme.Ground);g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        var r=Rectangle.Inflate(ClientRectangle,-1,-1);float dpi=g.DpiX/96;
        using(var shape=PetDialogTheme.Rounded(r,12))
        using(var sky=new LinearGradientBrush(r,Color.FromArgb(30,40,62),Color.FromArgb(39,83,81),60)){
            g.SetClip(shape);g.FillPath(sky,shape);
        }
        using(var snow=new SolidBrush(Color.FromArgb(130,226,228,210)))
            for(int i=0;i<42;i++){float k=(1+i%3*.4f)*dpi;g.FillEllipse(snow,(i*113+9)%Width,(i*61+13)%Height,k,k);}
        var phase=scene.Stage;int age=scene.Age(clock.ElapsedMilliseconds);
        bool hasCard=(scene.Part==ChristmasPart.Together || scene.Part==ChristmasPart.Photo) &&
            (phase==ChristmasStage.Off || phase==ChristmasStage.Leave);
        var wrap=phase==ChristmasStage.Dress?new ChristmasWrap(age):null;
        bool treeChapter=phase!=ChristmasStage.Pull && scene.Part!=ChristmasPart.Strand;
        float viewHeight=scene.Part==ChristmasPart.Strand?191:213;
        float caption=30*dpi,s=Math.Min(Width/310f,(Height-caption)/viewHeight);if(s<=0)return;
        float lower=treeChapter?(wrap==null?37:37-wrap.TreeOffset):0;
        stage=new RectangleF((Width-300*s)/2,(Height-caption-viewHeight*s)/2+lower*s,300*s,185*s);
        if(hasCard){
            if(card==null){using(var stream=new MemoryStream(ChristmasArt.Photo(sprites,actions,DateTime.Now.ToString("yyyy-MM-dd"),scene.Color)))
                using(var source=Image.FromStream(stream))card=new Bitmap(source);}
            float fit=Math.Min((Width-16*dpi)/card.Width,(Height-caption-7*dpi)/card.Height);
            g.DrawImage(card,(Width-card.Width*fit)/2,4*dpi,card.Width*fit,card.Height*fit);
        }else{
            var state=g.Save();g.TranslateTransform(stage.X,stage.Y);g.ScaleTransform(s,s);
            float floor=phase==ChristmasStage.Pull || scene.Part==ChristmasPart.Strand?166:wrap!=null?130+wrap.TreeOffset:130;
            using(var ledge=new Pen(Color.FromArgb(104,174,211,192),1))g.DrawLine(ledge,-400,floor,700,floor);
            int ms;int id=scene.Pose(clock.ElapsedMilliseconds,out ms);
            var px=new Size(Math.Max(1,(int)(170*s)),Math.Max(1,(int)(190*s)));
            double frame=6+age/(double)PetArt.BeatMilliseconds;
            using(var pet=wrap!=null && age<ChristmasWrap.SeatStart?actions.DrawWrapping(wrap,px,false,sprites,false,frame):
                phase==ChristmasStage.Pull?actions.DrawChristmasStrand(age,px,false,scene.Color,sprites,false,frame):
                actions.DrawClip(id,ms,sprites,px,false,frame,0,true))g.DrawImage(pet,wrap!=null?wrap.ActorX:100,0,170,190);
            ChristmasArt.Props(g,phase,age,scene.Color,pointer,true,scene.Part==ChristmasPart.Strand,actions);g.Restore(state);
        }
        string hint=phase==ChristmasStage.Wait?"选一种灯色，再点树尖的星星":phase==ChristmasStage.Parked?"点小树，继续上次的点灯":phase==ChristmasStage.Dress?"正在绕灯串 · 可以先选灯色":hasCard?"双格合影 · 试玩样张":
            phase==ChristmasStage.Pull?"礼盒里的灯串":phase==ChristmasStage.Light?ChristmasArt.ColorName(scene.Color)+" · 树灯点亮了":phase==ChristmasStage.Portrait?"圣诞合影 · 两次快门":"灯串已收好";
        TextRenderer.DrawText(g,hint,Font,new Rectangle(4,Height-(int)caption,Width-8,(int)caption),Color.FromArgb(243,235,215),
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        g.ResetClip();
    }
    protected override void Dispose(bool disposing){if(disposing){timer.Dispose();if(card!=null)card.Dispose();}base.Dispose(disposing);}
}
