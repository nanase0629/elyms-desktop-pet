using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

internal sealed class WardrobePreview : Control
{
    private readonly Image[] sprites;
    private readonly PetActions actions=new PetActions();
    internal readonly ChristmasPreview Holiday;
    private readonly Timer timer=new Timer{Interval=40};
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly Font label=new Font("Microsoft YaHei UI",9),heading=new Font("Microsoft YaHei UI",10,FontStyle.Bold);
    private static readonly Color Ink=Color.FromArgb(54,49,77),Muted=Color.FromArgb(91,86,111);
    private PetGear gear,owned;
    private long started;
    private int elapsed;
    private bool held;
    private Point origin,offset;
    private Rectangle actor,actorArea;
    private Bitmap skin;
    private float skinDpi;
    internal bool Original{get;private set;}
    internal WardrobePreview(Image[] sprites){
        this.sprites=sprites;DoubleBuffered=true;ResizeRedraw=true;TabStop=true;
        Holiday=new ChristmasPreview(sprites,actions){Dock=DockStyle.Fill,Visible=false};Controls.Add(Holiday);
        timer.Tick+=delegate{
            elapsed=(int)Math.Min(Duration,clock.ElapsedMilliseconds-started);
            if(elapsed>=Duration && !held)timer.Stop();
            Invalidate(actorArea.IsEmpty?ClientRectangle:actorArea);
        };
    }
    private int Duration{get{return PetActions.All[PetActions.AnswerPhone].Milliseconds;}}
    internal void ShowProduct(PetGear item,PetGear purchases,bool reset){
        bool changed=gear!=item;gear=item;owned=purchases;
        Holiday.Visible=item==PetGear.Christmas;
        if(changed || reset){
            held=false;Capture=false;offset=Point.Empty;actor=Rectangle.Empty;actorArea=Rectangle.Empty;
            Original=false;DropSkin();timer.Stop();elapsed=0;
            if((gear & PetGear.Call)!=0)Replay();
            if(item==PetGear.Christmas)Holiday.Play(ChristmasPart.Together);
        }
        AccessibleName=gear==PetGear.Christmas?"圣诞套装 · 灯串、点星与双格合影":gear==PetGear.Pixel?"掌机界面样式预览":gear==PetGear.Call?"接住来电动作预览":"套装内容与预览";
        AccessibleDescription=gear==PetGear.Collection?String.Join("，",Array.ConvertAll(
            Array.FindAll(PetShopProduct.All,x=>x.Section!=ShopSection.Bundle && (x.Gear & gear)==x.Gear),
            x=>PetShopProduct.Sections[(int)x.Section]+"："+x.Name+" "+CompanionMemory.GearListPrice(x.Gear)+" 方斯")):"";
        Invalidate();
    }
    internal void ToggleComparison(){
        if((gear & PetGear.Pixel)==0)return;
        Original=!Original;DropSkin();Invalidate();
    }
    internal void Replay(){
        if((gear & PetGear.Call)==0)return;
        elapsed=0;started=clock.ElapsedMilliseconds;timer.Start();Invalidate();
    }
    private void DropSkin(){if(skin!=null){skin.Dispose();skin=null;}}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left || actor.IsEmpty || !actor.Contains(e.Location))return;
        Focus();held=true;Capture=true;origin=new Point(e.X-offset.X,e.Y-offset.Y);timer.Start();Invalidate(actorArea);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);Cursor=held || actor.Contains(e.Location)?Cursors.Hand:Cursors.Default;
        if(held){offset=new Point(e.X-origin.X,e.Y-origin.Y);Invalidate(actorArea);}
    }
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);held=false;Capture=false;Invalidate(actorArea);}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){held=false;Invalidate();}}
    private static void Stage(Graphics g,Rectangle r,Color a,Color b){
        using(var path=PetDialogTheme.Rounded(r,12))
        using(var fill=new LinearGradientBrush(r,a,b,62f))g.FillPath(fill,path);
    }
    private Rectangle Header(Graphics g,Rectangle r,PetShopProduct item,bool bundle,float dpi){
        int pad=(int)Math.Round(13*dpi);
        var first=new Rectangle(r.Left+pad,r.Top+pad/2,r.Width-2*pad,(int)(24*dpi));
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
        string name=bundle?PetShopProduct.Sections[(int)item.Section]+"  ·  "+item.Name+(Original && item.Section==ShopSection.Interface?"（原版对照）":""):item.Section==ShopSection.Interface?
            (Original?"原版界面":"掌机界面"):"动作预览";
        TextRenderer.DrawText(g,name,heading,first,Ink,flags);
        int y=first.Bottom;
        if(bundle){
            var row=new Rectangle(first.X,y,first.Width,(int)(20*dpi));
            string status="单价 "+CompanionMemory.GearListPrice(item.Gear)+" 方斯"+(item.IsOwned(owned)?"  ·  已购买":"");
            TextRenderer.DrawText(g,status,label,row,Muted,flags);y=row.Bottom;
        }
        return Rectangle.FromLTRB(r.Left+pad,y+pad/3,r.Right-pad,r.Bottom-pad);
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(PetDialogTheme.Ground);actor=Rectangle.Empty;actorArea=Rectangle.Empty;
        if(Width<48 || Height<48 || gear==PetGear.None)return;
        var panel=new Rectangle(0,0,Width-1,Height-1);float dpi=g.DpiX/96f;bool bundle=gear==PetGear.Collection;
        int half=(panel.Width-(int)(8*dpi))/2;g.SmoothingMode=SmoothingMode.AntiAlias;
        foreach(var item in PetShopProduct.All){
            if(item.Section==ShopSection.Bundle || (item.Gear & gear)!=item.Gear)continue;
            bool ui=item.Section==ShopSection.Interface;
            var r=bundle?new Rectangle(ui?0:panel.Right-half,0,half,panel.Height):panel;
            Stage(g,r,ui?Color.FromArgb(226,245,239):Color.FromArgb(250,241,236),ui?Color.FromArgb(228,225,246):Color.FromArgb(225,217,241));
            var body=Header(g,r,item,bundle,dpi);
            if(body.Width<20 || body.Height<20)continue;
            if(ui){
                if(skin==null || skin.Size!=body.Size || skinDpi!=dpi){
                    DropSkin();skin=InterfaceSample(body.Size,bundle,dpi,!Original);skinDpi=dpi;
                }
                g.DrawImageUnscaled(skin,body.Location);
            }else DrawAction(g,body,dpi);
        }
    }
    private void DrawAction(Graphics g,Rectangle body,float dpi){
        actorArea=body;var state=g.Save();g.SetClip(body);
        int h=Math.Min(body.Height,Math.Min((int)(245*dpi),(int)(body.Width*1.08f))),w=Math.Max(1,h*170/190);
        int x=Math.Max(body.Left,Math.Min(body.Right-w,body.X+(body.Width-w)/2+offset.X));
        int y=Math.Max(body.Top,Math.Min(body.Bottom-h,body.Y+(body.Height-h)/2+offset.Y));
        actor=new Rectangle(x,y,w,h);
        double frame=6+(held?clock.ElapsedMilliseconds:elapsed)/(double)PetArt.BeatMilliseconds;
        using(var image=held?actions.Held(sprites[4],actor.Size,frame,0,elapsed):
            actions.DrawClip(PetActions.AnswerPhone,elapsed,sprites,actor.Size,false,frame,0,true)){
            if(!held)PetCallMotion.DrawCall(image,elapsed);g.DrawImageUnscaled(image,actor.Location);
        }
        g.Restore(state);
    }
    private Bitmap InterfaceSample(Size size,bool compact,float dpi,bool pixel){
        var image=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
        int width=compact?205:380,height=compact?204:184;
        float s=Math.Min(size.Width/(float)width,Math.Min(size.Height/(float)height,1.28f*dpi));
        using(var g=Graphics.FromImage(image)){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform((size.Width-width*s)/2,(size.Height-height*s)/2);g.ScaleTransform(s,s);
            LabelAt(g,"聊天气泡",2,0);
            string line=compact?"鉴定师，收到啦。":"鉴定师，收到你的消息了。";
            float bs=compact?.81f:.95f,actual=Math.Max(1.2f,s*bs);
            var measured=WorkBubble.Measure(line,new Size((int)(width*actual/bs),1000),actual);
            using(var b=WorkBubble.DrawStyled(line,measured.Width,measured.Height,actual,true,new Point(measured.Width/4,measured.Height),pixel))
                g.DrawImage(b,new RectangleF(0,20,b.Width*bs/actual,b.Height*bs/actual));
            int mid=compact?83:101;LabelAt(g,"快捷按钮",2,mid);
            var kinds=new[]{PetShortcut.Chat,PetShortcut.Look,PetShortcut.Timer};
            for(int i=0;i<kinds.Length;i++){
                var st=g.Save();g.TranslateTransform(1+i*40,mid+21);g.ScaleTransform(.83f,.83f);
                PetQuickActions.DrawStyledButton(g,new PetShortcutItem{Kind=kinds[i]},false,false,pixel);g.Restore(st);
            }
            int sendX=compact?132:260,sendY=compact?mid:0;
            LabelAt(g,"发送键",sendX,sendY);var button=new Rectangle(sendX,sendY+24,68,27);
            using(var outline=pixel?PixelCallArt.Frame(button,2):PetDialogTheme.Rounded(button,13))
            using(var fill=new SolidBrush(PetDialogTheme.Lavender))
            using(var ink=new SolidBrush(PetDialogTheme.Ground))using(var pen=new Pen(ink,1.5f))
            using(var font=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel)){
                g.FillPath(fill,outline);PetConversationForm.DrawSendGlyph(g,pixel,pen,button.Left+12,button.Top+13,1);
                g.DrawString("发送",font,ink,button.Left+24,button.Top+4);
            }
            int fx=compact?1:202,fy=compact?146:mid;LabelAt(g,"方斯到账",fx,fy);
            using(var f=FonsToast.RenderStyled(10,Math.Max(1.2f,s),pixel,12))
                g.DrawImage(f,new RectangleF(fx,fy+21,f.Width/Math.Max(1.2f,s),f.Height/Math.Max(1.2f,s)));
        }return image;
    }
    private static void LabelAt(Graphics g,string text,int x,int y){
        using(var face=new Font("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(Muted))g.DrawString(text,face,brush,x,y);
    }
    protected override void Dispose(bool disposing){if(disposing){timer.Dispose();actions.Dispose();DropSkin();label.Dispose();heading.Dispose();}base.Dispose(disposing);}
}
