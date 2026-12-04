using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal enum ShopSection { Interface, Action, Bundle }

internal sealed class PetShopProduct
{
    internal readonly string Name,Description;
    internal readonly ShopSection Section;
    internal readonly PetGear Gear;
    internal static readonly string[] Sections={"界面皮肤","角色动作","主题套装"};
    internal static readonly PetShopProduct[] All={
        new PetShopProduct("掌机界面",ShopSection.Interface,PetGear.Pixel,"为聊天气泡、快捷按钮、发送键和方斯提示换上掌机像素样式。"),
        new PetShopProduct("接住来电",ShopSection.Action,PetGear.Call,"曳尔沐接起手机，伸手接住信笺。可点播，也可在主动聊天时触发。"),
        new PetShopProduct("掌机来信套装",ShopSection.Bundle,PetGear.Collection,"掌机像素界面和接电话动作可以分别启用。已买过的单品会自动抵扣。"),
        new PetShopProduct("平安夜，最后一盏留给你",ShopSection.Bundle,PetGear.Christmas,"拉出灯串、亲手点亮小树，再把双格合影夹进陪伴手记。")
    };
    private PetShopProduct(string name,ShopSection section,PetGear gear,string description){
        Name=name;Section=section;Gear=gear;Description=description;
    }
    public override string ToString(){return Name;}
    internal bool IsOwned(PetGear owned){return (owned & Gear)==Gear;}
}

internal sealed class PetWardrobeWindow : Form
{
    private readonly CompanionMemory ledger;
    private readonly Label balance,title,description,price,kind,empty,manifest,ownership;
    private readonly PetDialogButton shop,ownedTab,primary,playLive,compare,replay,back;
    private readonly CheckBox automatic;
    private readonly FlowLayoutPanel chapters;
    private readonly PetDialogButton[] chapterButtons=new PetDialogButton[ChristmasArt.Parts.Length];
    private ChristmasPart chapter;
    internal event Action<ChristmasPart,int> PlayChristmas;
    internal event Action StopChristmas;
    private readonly PetShopCatalogCard[] cards=new PetShopCatalogCard[PetShopProduct.All.Length];
    private readonly Label[] groups=new Label[3];
    private readonly TableLayoutPanel catalog,detail;
    private readonly Panel emptyPane;
    private readonly WardrobePreview preview;
    private readonly Font ui=new Font("Microsoft YaHei UI",10),large=new Font("Microsoft YaHei UI",17,FontStyle.Bold),
        caption=new Font("Microsoft YaHei UI",9),strong=new Font("Microsoft YaHei UI",10,FontStyle.Bold);
    private PetShopProduct product;
    private bool purchased,refreshing;
    private static Label Caption(Font font,Color ink){
        return new Label{Font=font,ForeColor=ink,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=Padding.Empty,AutoEllipsis=true};
    }
    private static PetDialogButton Btn(string text){
        return new PetDialogButton{Text=text,AutoSize=true,Margin=new Padding(0,2,6,2)};
    }
    private static TableLayoutPanel Rows(params int[] heights){
        var g=new TableLayoutPanel{ColumnCount=1,RowCount=heights.Length,Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=Padding.Empty};
        g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in heights)g.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));return g;
    }
    private static TableLayoutPanel Pair(float left){
        var p=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
        p.ColumnStyles.Add(new ColumnStyle(left>0?SizeType.Absolute:SizeType.Percent,left>0?left:100));
        p.ColumnStyles.Add(new ColumnStyle(left>0?SizeType.Percent:SizeType.AutoSize,left>0?100:0));p.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        return p;
    }
    private static Panel Surface(Color color,int pad){
        return new PetDialogCard{BackColor=color,Padding=new Padding(pad),Margin=Padding.Empty,Dock=DockStyle.Fill,Outline=false};
    }
    internal PetWardrobeWindow(CompanionMemory memory,Image[] art,Action play){
        ledger=memory;Font=ui;Text="曳尔沐 · 方斯商店";StartPosition=FormStartPosition.CenterScreen;ShowInTaskbar=true;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(862,532);MinimumSize=new Size(740,482);
        var root=Rows(56,0);root.Padding=new Padding(15,5,15,14);
        var header=Pair(0);header.Padding=new Padding(3,0,3,5);root.Controls.Add(header,0,0);
        var brand=Caption(large,PetDialogTheme.Ink);brand.Text="方斯商店";header.Controls.Add(brand,0,0);
        var purse=new FlowLayoutPanel{Anchor=AnchorStyles.Right,AutoSize=true,WrapContents=false,Margin=Padding.Empty};
        var coin=new Panel{Width=28,Height=28,Margin=new Padding(0,1,5,0)};
        coin.Paint+=delegate(object sender,PaintEventArgs e){FonsArt.Draw(e.Graphics,coin.ClientRectangle);};
        balance=Caption(strong,FonsArt.Gold);balance.AutoSize=true;balance.Anchor=AnchorStyles.None;balance.Dock=DockStyle.None;
        balance.AccessibleName="方斯余额";purse.Controls.Add(coin);purse.Controls.Add(balance);header.Controls.Add(purse,1,0);
        var body=Pair(245);root.Controls.Add(body,0,1);
        var rail=Surface(PetDialogTheme.Rail,11);rail.Margin=new Padding(0,0,11,0);body.Controls.Add(rail,0,0);
        var browse=Rows(43,0);rail.Controls.Add(browse);
        var tabs=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
        tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        shop=Btn("全部商品");ownedTab=Btn("已购买");
        foreach(var tab in new[]{shop,ownedTab}){tab.AutoSize=false;tab.Dock=DockStyle.Fill;tab.Margin=new Padding(1,1,2,7);}
        tabs.Controls.Add(shop,0,0);tabs.Controls.Add(ownedTab,1,0);browse.Controls.Add(tabs,0,0);
        var scroller=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Margin=Padding.Empty};browse.Controls.Add(scroller,0,1);
        catalog=new TableLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,ColumnCount=1,Margin=Padding.Empty};
        catalog.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));scroller.Controls.Add(catalog);
        for(int i=0;i<groups.Length;i++){
            var section=(ShopSection)i;
            var group=Caption(caption,PetShopCatalogCard.Accent(section));group.Text=PetShopProduct.Sections[i];group.Padding=new Padding(3,0,0,0);
            groups[i]=group;AddToCatalog(group,25);
            foreach(var item in PetShopProduct.All.Where(x=>x.Section==section)){
                var card=new PetShopCatalogCard(item,caption){Font=strong};cards[Array.IndexOf(PetShopProduct.All,item)]=card;
                card.Click+=delegate{SelectProduct(item);};AddToCatalog(card,51);
            }
        }
        var page=Surface(PetDialogTheme.Rail,14);body.Controls.Add(page,1,0);
        detail=Rows(22,36,44,0,40,46);page.Controls.Add(detail);
        kind=Caption(caption,PetDialogTheme.Lavender);title=Caption(large,PetDialogTheme.Ink);
        description=Caption(ui,PetDialogTheme.Muted);description.TextAlign=ContentAlignment.TopLeft;
        detail.Controls.Add(kind,0,0);detail.Controls.Add(title,0,1);detail.Controls.Add(description,0,2);
        var stage=Rows(0,0);stage.RowStyles[1].SizeType=SizeType.Absolute;stage.RowStyles[1].Height=0;
        detail.Controls.Add(stage,0,3);preview=new WardrobePreview(art){Dock=DockStyle.Fill,Margin=Padding.Empty};
        stage.Controls.Add(preview,0,0);manifest=Caption(caption,PetDialogTheme.Muted);stage.Controls.Add(manifest,0,1);
        var demos=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,WrapContents=false,Padding=new Padding(0,2,0,0)};
        chapters=new FlowLayoutPanel{AccessibleName="圣诞套装内容",AutoSize=true,WrapContents=false,Margin=Padding.Empty};
        string[] names={"全程","灯串","点灯","合影"};
        for(int i=0;i<chapterButtons.Length;i++){
            var part=(ChristmasPart)i;
            var button=new PetDialogButton{Text=names[i],AccessibleName=ChristmasArt.Parts[i],MinimumSize=new Size(38,30),
                Size=new Size(42,32),Font=caption,Padding=Padding.Empty,Margin=new Padding(0,2,3,2)};
            button.Click+=delegate{SetChapter(part);preview.Holiday.Play(part);};
            chapters.Controls.Add(button);chapterButtons[i]=button;
        }
        compare=Btn("对照原界面");replay=Btn("重播动作");playLive=Btn("桌面点播");
        demos.Controls.AddRange(new Control[]{chapters,replay,compare,playLive});detail.Controls.Add(demos,0,4);
        var checkout=Pair(0);checkout.BackColor=PetDialogTheme.Surface;checkout.Padding=new Padding(9,2,5,2);
        var status=Rows(0,0);price=Caption(strong,FonsArt.Gold);ownership=Caption(caption,PetDialogTheme.Muted);
        status.Controls.Add(price,0,0);status.Controls.Add(ownership,0,1);checkout.Controls.Add(status,0,0);
        var buttons=new FlowLayoutPanel{AutoSize=true,Anchor=AnchorStyles.Right,WrapContents=false,Margin=Padding.Empty};
        automatic=new CheckBox{AutoSize=true,Margin=new Padding(0,8,8,0),Font=caption};
        primary=Btn("");primary.Tone=PetButtonTone.Primary;buttons.Controls.Add(automatic);buttons.Controls.Add(primary);
        checkout.Controls.Add(buttons,1,0);detail.Controls.Add(checkout,0,5);
        emptyPane=new Panel{Dock=DockStyle.Fill};var emptyBody=Rows(0,40,42,0);
        empty=Caption(strong,PetDialogTheme.Muted);empty.TextAlign=ContentAlignment.MiddleCenter;empty.Text="还没有已购买的商品";
        back=Btn("浏览全部商品");back.Anchor=AnchorStyles.None;emptyBody.Controls.Add(empty,0,1);emptyBody.Controls.Add(back,0,2);
        emptyPane.Controls.Add(emptyBody);page.Controls.Add(emptyPane);
        Controls.Add(root);PetDialogTheme.Apply(this);
        shop.Click+=delegate{SwitchView(false);};ownedTab.Click+=delegate{SwitchView(true);};back.Click+=delegate{SwitchView(false);};
        compare.Click+=delegate{preview.ToggleComparison();UpdateDemoLabels();};
        replay.Click+=delegate{if(IsChristmas)preview.Holiday.Play(chapter);else preview.Replay();};
        primary.Click+=delegate{ActivateSelection();};
        playLive.Click+=delegate{if(IsChristmas){if(StopChristmas!=null)StopChristmas();RefreshPage(false);}else play();};
        automatic.CheckedChanged+=delegate{if(!refreshing && !(IsChristmas?ledger.SaveChristmas(b=>b.Invites=automatic.Checked):ledger.AllowCall(automatic.Checked)))ShowFailure();};
        ledger.WardrobeChanged+=RefreshCurrent;ledger.FonsEarned+=BalanceChanged;
        Deactivate+=delegate{if(TopMost)TopMost=false;};SwitchView(false);
    }
    private void AddToCatalog(Control control,int height){
        int row=catalog.RowCount++;control.Height=height-control.Margin.Vertical;control.MinimumSize=new Size(0,control.Height);
        catalog.RowStyles.Add(new RowStyle(SizeType.AutoSize));catalog.Controls.Add(control,0,row);
    }
    private void SetChapter(ChristmasPart part){
        chapter=part;
        for(int i=0;i<chapterButtons.Length;i++){
            chapterButtons[i].Tone=i==(int)part?PetButtonTone.Primary:PetButtonTone.Normal;chapterButtons[i].Invalidate();
        }
    }
    internal void SwitchView(bool ownedOnly){purchased=ownedOnly;RefreshPage(false);}
    private void SelectProduct(PetShopProduct item){if(product==item)return;product=item;RefreshPage(true);}
    internal void SelectChristmas(){
        purchased=false;product=PetShopProduct.All.First(x=>x.Gear==PetGear.Christmas);RefreshPage(true);
    }
    private bool IsChristmas{get{return product!=null && product.Gear==PetGear.Christmas;}}
    private void RefreshCurrent(){RefreshPage(false);}
    private void BalanceChanged(long ignored){RefreshPage(false);}
    private void UpdateDemoLabels(){compare.Text=preview.Original?"返回掌机界面":"对照原界面";}
    private string StateOf(PetShopProduct item){
        int cost=ledger.GearPrice(item.Gear);
        if(cost>0)return (cost<CompanionMemory.GearListPrice(item.Gear)?"补齐  ":"")+cost+" 方斯";
        if(item.Gear==PetGear.Christmas)return "已购买";
        if(item.Gear==PetGear.Collection && (ledger.WornGear & item.Gear)!=PetGear.None && (ledger.WornGear & item.Gear)!=item.Gear)return "部分已启用";
        return (ledger.WornGear & item.Gear)==item.Gear?"已启用":"已购买";
    }
    private void RefreshPage(bool resetPreview){
        refreshing=true;
        try{
            PetGear worn=ledger.WornGear,owned=ledger.OwnedGear;
            var visible=PetShopProduct.All.Where(x=>!purchased || x.IsOwned(owned)).ToArray();
            if(!visible.Contains(product)){product=visible.FirstOrDefault();resetPreview=true;}
            shop.Tone=purchased?PetButtonTone.Normal:PetButtonTone.Primary;ownedTab.Tone=purchased?PetButtonTone.Primary:PetButtonTone.Normal;
            shop.Invalidate();ownedTab.Invalidate();balance.Text="余额  "+ledger.Wallet.Balance.ToString("N0")+" 方斯";
            catalog.SuspendLayout();
            try{
                for(int i=0;i<groups.Length;i++)groups[i].Visible=visible.Any(x=>(int)x.Section==i);
                foreach(var card in cards){
                    card.Visible=visible.Contains(card.Product);card.Set(card.Product==product,StateOf(card.Product));
                }
            }finally{catalog.ResumeLayout(true);}
            detail.Visible=product!=null;emptyPane.Visible=product==null;
            if(product==null){preview.ShowProduct(PetGear.None,owned,false);return;}
            var gear=product.Gear;int cost=ledger.GearPrice(gear),full=CompanionMemory.GearListPrice(gear);
            bool wearing=(worn & gear)==gear,bundle=product.Section==ShopSection.Bundle;
            kind.Text=PetShopProduct.Sections[(int)product.Section];kind.ForeColor=PetShopCatalogCard.Accent(product.Section);
            title.Text=product.Name;description.Text=product.Description;
            manifest.Text=IsChristmas?"动作 · 礼盒灯串     互动 · 点亮小树     纪念 · 圣诞合影":"";
            var stage=(TableLayoutPanel)manifest.Parent;stage.RowStyles[1].Height=IsChristmas?manifest.Font.Height+7:0;
            price.Text=StateOf(product);
            ownership.Text=cost>0?(cost<full?"已购单品已抵扣":cost>ledger.Wallet.Balance?"还差 "+(cost-ledger.Wallet.Balance)+" 方斯":"可购买"):
                IsChristmas?"可在桌面播放":wearing?"正在使用":bundle?"可分别启用单品":"可启用";
            primary.Enabled=ledger.CanEdit && cost<=ledger.Wallet.Balance;
            primary.Text=cost>0?(cost<full?"补齐套装":"购买"+(bundle?"套装":"商品")):
                wearing?(bundle?"全部关闭":"关闭"):(bundle?"全部启用":"启用");
            automatic.Visible=playLive.Visible=product.Section==ShopSection.Action && cost==0;
            playLive.Text="桌面点播";automatic.Enabled=ledger.CanEdit && (worn & PetGear.Call)!=0;
            automatic.Checked=ledger.Wallet.AutoCall;
            compare.Visible=(gear & PetGear.Pixel)!=0;replay.Visible=(gear & PetGear.Call)!=0;
            chapters.Visible=IsChristmas;replay.Text=IsChristmas?"重新试玩":"重播动作";
            automatic.Text=IsChristmas?"圣诞节主动邀我点灯":"主动聊天时偶尔使用";
            if(IsChristmas){
                if(resetPreview)SetChapter(ChristmasPart.Together);
                replay.Visible=true;automatic.Visible=cost==0;automatic.Enabled=ledger.CanEdit;automatic.Checked=ledger.Holiday.Invites;
                if(cost==0){primary.Text="在桌面播放";playLive.Visible=ledger.Holiday.Stage!=0;playLive.Text="收起小树";}
            }
            preview.ShowProduct(gear,owned,resetPreview);UpdateDemoLabels();
        }finally{refreshing=false;}
    }
    private void ActivateSelection(){
        if(product==null)return;PetGear gear=product.Gear;
        if(IsChristmas && ledger.HasChristmas){if(PlayChristmas!=null)PlayChristmas(chapter,preview.Holiday.ColorIndex);return;}
        bool ok=ledger.GearPrice(gear)>0?ledger.BuyGear(gear):ledger.WearGear(gear,(ledger.WornGear & gear)!=gear);
        if(!ok)ShowFailure();
    }
    private void ShowFailure(){RefreshPage(false);ownership.Text=ledger.Error??"本次操作未保存，请再试一次。";}
    protected override void Dispose(bool disposing){
        if(disposing){ledger.WardrobeChanged-=RefreshCurrent;ledger.FonsEarned-=BalanceChanged;}
        base.Dispose(disposing);if(disposing){caption.Dispose();strong.Dispose();large.Dispose();ui.Dispose();}
    }
}

internal sealed class PetShelfChoice : ComboBox
{
    internal PetShelfChoice(){
        DropDownStyle=ComboBoxStyle.DropDownList;DrawMode=DrawMode.OwnerDrawFixed;FlatStyle=FlatStyle.Flat;
        BackColor=PetDialogTheme.Surface;ForeColor=PetDialogTheme.Ink;
    }
    protected override void OnDrawItem(DrawItemEventArgs e){
        bool selected=(e.State & DrawItemState.Selected)!=0 && (e.State & DrawItemState.ComboBoxEdit)==0;
        using(var fill=new SolidBrush(selected?PetDialogTheme.Selected:PetDialogTheme.Surface))e.Graphics.FillRectangle(fill,e.Bounds);
        string text=e.Index>=0?GetItemText(Items[e.Index]):Text;
        TextRenderer.DrawText(e.Graphics,text,Font,Rectangle.Inflate(e.Bounds,-4,0),PetDialogTheme.Ink,
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        base.OnDrawItem(e);
    }
}
