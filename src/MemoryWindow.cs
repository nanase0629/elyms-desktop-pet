using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class MemoryWindow : Form
{
    private readonly CompanionMemory memory;
    private readonly Func<int> appCount;
    private readonly CheckBox recording=new CheckBox(), titles=new CheckBox(),share=new CheckBox(),topics=new CheckBox();
    private readonly Label info=new Label(),pageTitle=new PetHeading(),countLabel=new Label(),empty=new Label();
    private readonly PetScrollList category=new PetScrollList();
    private readonly JournalList list=new JournalList();
    private readonly PetListScroll entryHost;
    private readonly TableLayoutPanel preferences=new TableLayoutPanel();
    private readonly Panel album=new Panel{Dock=DockStyle.Fill};
    private readonly ComboBox photos=new PetShelfChoice{Dock=DockStyle.Top,AccessibleName="选择圣诞合影"};
    private readonly PictureBox photo=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="圣诞双格拍立得"};
    private readonly Button forget,clear;
    private readonly Font ui,heading,glyph,small;
    private readonly Icon journalIcon;
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    private bool loading;
    internal event Action Changed;
    private static readonly string[] Pages={"活动记录","你说的便签","未完话题","闲聊片段","猜谜手稿","最近对话","约定与跟进","主动发言反馈","圣诞合影","记录设置"};
    private static readonly string[] Icons={"\uE823","\uE70B","\uE8BD","\uE8F2","\uE11B","\uE8BD","\uE823","\uE8E1","\uE722","\uE713"};
    private static readonly string[] EmptyText={
        "还没有活动记录\n在已允许的应用里停留一会儿，这里就会记下一段。",
        "这页还没有便签\n聊天时说「记住……」，就能留下一条。",
        "暂时没有未完的话题","这里还没有闲聊片段","还没有猜谜手稿","还没有保存的对话","还没有约定。可以在聊天中提起接下来要做的事。","右键聊天记录里的主动发言，可以反馈语气或话题。"};
    private sealed class Row
    {
        public object Value;public string Caption;
        public override string ToString(){return Caption;}
    }
    private sealed class JournalList : PetScrollList
    {
        private int measuredWidth;
        private bool scheduled;
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if(!IsHandleCreated || scheduled || measuredWidth==ClientSize.Width)return;
            // Rebuilding inside WM_SIZE can append native rows twice while WinForms creates the handle.
            scheduled=true;
            BeginInvoke((Action)delegate{
                scheduled=false;
                if(IsDisposed || !IsHandleCreated || measuredWidth==ClientSize.Width)return;
                measuredWidth=ClientSize.Width;
                if(Items.Count==0)return;
                int top=TopIndex;RefreshItems();
                TopIndex=Math.Max(0,Math.Min(top,Items.Count-1));
            });
        }
    }

    internal MemoryWindow(CompanionMemory store,Action<IWin32Window> choose,Func<int> count)
    {
        memory=store;appCount=count;
        Text="曳尔沐 · 陪伴手记";StartPosition=FormStartPosition.CenterScreen;ShowInTaskbar=true;
        using(var stream=typeof(MemoryWindow).Assembly.GetManifestResourceStream("Journal.ico"))
            if(stream!=null){journalIcon=new Icon(stream);Icon=journalIcon;}
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(696,422);MinimumSize=new Size(600,404);MinimizeBox=true;
        ui=new Font("Microsoft YaHei UI",10);heading=new Font("Microsoft YaHei UI",16,FontStyle.Bold);
        small=new Font("Microsoft YaHei UI",9);glyph=new Font("Segoe MDL2 Assets",12);Font=ui;

        var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,172));shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));Controls.Add(shell);
        var rail=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,BackColor=PetDialogTheme.Rail,
            Margin=Padding.Empty,Padding=new Padding(12,10,12,14)};
        rail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute,58));rail.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute,46));
        var name=PetDialogTheme.Heading("陪伴手记",heading);name.Padding=new Padding(6,0,0,0);
        rail.Controls.Add(name,0,0);shell.Controls.Add(rail,0,0);
        var identity=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(3,4,0,3)};
        var portrait=new PetConversationForm.Portrait{Dock=DockStyle.Left,Width=40,TabStop=false,AccessibleName="曳尔沐头像"};
        var signature=PetDialogTheme.Heading("曳尔沐",ui);signature.ForeColor=PetDialogTheme.Lavender;
        signature.Padding=new Padding(9,0,0,0);identity.Controls.Add(signature);identity.Controls.Add(portrait);rail.Controls.Add(identity,0,2);
        category.Dock=DockStyle.Fill;category.Margin=Padding.Empty;category.AccessibleName="手记分类";
        category.DrawMode=DrawMode.OwnerDrawFixed;category.ItemHeight=40;category.IntegralHeight=false;
        category.Items.AddRange(Pages);category.DrawItem+=DrawCategory;rail.Controls.Add(new PetListScroll(category,PetDialogTheme.Rail),0,1);
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(20,12,20,12),
            ColumnCount=1,RowCount=4};
        shell.Controls.Add(body,1,0);
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,38));body.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,100));body.RowStyles.Add(new RowStyle(SizeType.Absolute,49));
        pageTitle.Dock=DockStyle.Fill;pageTitle.Margin=Padding.Empty;pageTitle.Font=heading;pageTitle.TextAlign=ContentAlignment.MiddleLeft;
        body.Controls.Add(pageTitle,0,0);countLabel.Dock=DockStyle.Fill;countLabel.Margin=Padding.Empty;
        countLabel.Font=small;countLabel.ForeColor=PetDialogTheme.Muted;body.Controls.Add(countLabel,0,1);
        var pages=new PetDialogCard{Dock=DockStyle.Fill,BackColor=PetDialogTheme.Surface,Margin=Padding.Empty,Padding=new Padding(11)};
        body.Controls.Add(pages,0,2);
        list.Dock=DockStyle.Fill;list.IntegralHeight=false;list.AccessibleName="手记条目";
        list.DrawMode=DrawMode.OwnerDrawVariable;list.DrawItem+=DrawEntry;list.MeasureItem+=MeasureEntry;
        entryHost=new PetListScroll(list,PetDialogTheme.Surface);pages.Controls.Add(entryHost);
        empty.Dock=DockStyle.Fill;empty.TextAlign=ContentAlignment.MiddleCenter;empty.ForeColor=PetDialogTheme.Muted;
        pages.Controls.Add(empty);
        preferences.Dock=DockStyle.Fill;preferences.AutoScroll=true;preferences.ColumnCount=1;preferences.RowCount=7;
        preferences.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int height in new[]{36,36,42,42,44,40})preferences.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
        preferences.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        pages.Controls.Add(preferences);
        album.Controls.Add(photo);album.Controls.Add(photos);pages.Controls.Add(album);photos.SelectedIndexChanged+=delegate{ShowPhoto();};
        ConfigureBox(recording,"记录已允许应用的前台时段（近 30 天）",0);
        ConfigureBox(titles,"记下窗口短标题，便于找回文档或页面",1);
        ConfigureBox(share,"允许模型参考相关便签。活动记录仅在我问起手记时分享。",2);
        ConfigureBox(topics,"保存近期原话、早期摘要、未完话题和猜谜进度，允许她偶尔接着聊",3);
        var allow=ButtonFor("允许的应用…",delegate {choose(this);RefreshSettings();});
        allow.Anchor=AnchorStyles.Left;preferences.Controls.Add(allow,0,4);
        info.ForeColor=PetDialogTheme.Muted;info.Font=small;info.Dock=DockStyle.Fill;preferences.Controls.Add(info,0,5);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,
            Padding=new Padding(0,8,0,0),Margin=Padding.Empty,WrapContents=false};
        var done=ButtonFor("完成",delegate {Close();});done.Tone=PetButtonTone.Primary;bar.Controls.Add(done);CancelButton=done;
        clear=ButtonFor("清空手记",delegate {
            if(!PetDialogTheme.Confirm(this,"清空手记","清除对话、活动、便签、话题、猜谜手稿和圣诞合影等手记内容？","清空全部"))return;
            memory.Clear();Notify();
        });
        ((PetDialogButton)clear).Tone=PetButtonTone.Danger;bar.Controls.Add(clear);
        forget=ButtonFor("忘记选中项",delegate {
            if(category.SelectedIndex==8){if(photos.SelectedItem!=null){memory.Forget(photos.SelectedItem);Notify();}return;}
            var row=list.SelectedItem as Row;if(row!=null){memory.Forget(row.Value);Notify();}});
        bar.Controls.Add(forget);body.Controls.Add(bar,0,3);
        list.SelectedIndexChanged+=delegate {forget.Enabled=list.SelectedItem!=null && memory.CanEdit;};
        category.SelectedIndexChanged+=delegate {Fill();};
        PetDialogTheme.Apply(this);category.BackColor=PetDialogTheme.Rail;
        category.SelectedIndex=0;RefreshSettings();
        memory.ChristmasPhotosChanged+=RefreshAlbum;
        Activated+=delegate {
            RaiseIfCovered();
            if(!loading)RefreshSettings(true);
        };
        Deactivate+=delegate {if(TopMost)TopMost=false;};
    }
    internal void ShowAgreements(){category.SelectedIndex=6;Fill();}
    private void RefreshAlbum(){if(category.SelectedIndex==8)Fill(true);}
    private void ShowPhoto(){
        var selected=photos.SelectedItem as CompanionMemory.ChristmasPhoto;
        var old=photo.Image;photo.Image=null;if(old!=null)old.Dispose();
        if(selected==null)return;
        try{using(var s=new MemoryStream(Convert.FromBase64String(selected.Jpeg)))using(var image=Image.FromStream(s))photo.Image=new Bitmap(image);}
        catch(FormatException){countLabel.Text="这张合影暂时无法读取。";}catch(ArgumentException){countLabel.Text="这张合影暂时无法读取。";}
    }
    internal void Reveal()
    {
        if(!Visible)Show();
        if(WindowState==FormWindowState.Minimized)ShowWindow(Handle,9); // SW_RESTORE also restores maximized placement.
        else if(!IsWindowVisible(Handle))ShowWindow(Handle,5);
        BringToFront();Activate();RaiseIfCovered();
    }
    private void RaiseIfCovered()
    {
        if(WindowState!=FormWindowState.Minimized && TargetWindow.CoveredByTopmost(Handle,
            PointToScreen(new Point(ClientSize.Width/2,ClientSize.Height/2))))TopMost=true;
    }
    private static PetDialogButton ButtonFor(string text,Action click)
    {
        var b=new PetDialogButton{Text=text,AutoSize=true};b.Click+=delegate {click();};return b;
    }
    private void ConfigureBox(CheckBox box,string title,int row)
    {
        box.Text=title;box.Dock=DockStyle.Fill;preferences.Controls.Add(box,0,row);
        box.CheckedChanged+=delegate {
            if(loading)return;
            if(box==topics){memory.SetTopicTracking(topics.Checked);Notify();return;}
            if(box==titles && !titles.Checked) {
                bool confirmed;loading=true;
                try {confirmed=PetDialogTheme.Confirm(this,"关闭窗口标题","也会抹去已保存的窗口标题。应用和时段会保留。","关闭并抹去");}
                finally {loading=false;}
                if(!confirmed){RefreshSettings();return;}
            }
            memory.Configure(recording.Checked,titles.Checked,share.Checked);Notify();
        };
    }
    private void DrawCategory(object sender,DrawItemEventArgs e)
    {
        if(e.Index<0)return;
        var r=Rectangle.Inflate(e.Bounds,-1,-2);bool selected=(e.State&DrawItemState.Selected)!=0;
        using(var fill=new SolidBrush(PetDialogTheme.Rail))e.Graphics.FillRectangle(fill,e.Bounds);
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(selected)using(var path=PetDialogTheme.Rounded(r,8))using(var brush=new SolidBrush(PetDialogTheme.Selected))e.Graphics.FillPath(brush,path);
        int iconWidth=e.Bounds.Height;
        var icon=new Rectangle(r.X,r.Y,iconWidth,r.Height);
        var label=Rectangle.FromLTRB(icon.Right,r.Top,r.Right,r.Bottom);
        TextRenderer.DrawText(e.Graphics,Icons[e.Index],glyph,icon,selected?PetDialogTheme.Lavender:PetDialogTheme.Muted,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        e.Graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var brush=new SolidBrush(selected?PetDialogTheme.Ink:PetDialogTheme.Muted))
        using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
            e.Graphics.DrawString(Pages[e.Index],ui,brush,label,fmt);
        if(category.Focused && ShowFocusCues && selected)e.DrawFocusRectangle();
    }
    private void MeasureEntry(object sender,MeasureItemEventArgs e)
    {
        if(e.Index<0 || e.Index>=list.Items.Count)return;
        int inset=(int)Math.Ceiling(ui.GetHeight(e.Graphics));
        var size=e.Graphics.MeasureString(list.Items[e.Index].ToString(),ui,
            Math.Max(32,list.ClientSize.Width-inset*2));
        e.ItemHeight=Math.Min(255,Math.Max(inset*2,(int)Math.Ceiling(size.Height)+inset));
    }
    private void DrawEntry(object sender,DrawItemEventArgs e)
    {
        if(e.Index<0 || e.Index>=list.Items.Count)return;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        using(var fill=new SolidBrush(selected?PetDialogTheme.Selected:PetDialogTheme.Surface))e.Graphics.FillRectangle(fill,e.Bounds);
        int inset=(int)Math.Ceiling(ui.GetHeight(e.Graphics));
        var r=new Rectangle(e.Bounds.X+inset,e.Bounds.Y+inset/2,Math.Max(1,e.Bounds.Width-inset*2),e.Bounds.Height-inset/2);
        e.Graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var ink=new SolidBrush(PetDialogTheme.Ink))e.Graphics.DrawString(list.Items[e.Index].ToString(),ui,ink,r);
        using(var pen=new Pen(PetDialogTheme.Line))e.Graphics.DrawLine(pen,r.X,e.Bounds.Bottom-1,e.Bounds.Right-inset,e.Bounds.Bottom-1);
        if(list.Focused && ShowFocusCues && selected)e.DrawFocusRectangle();
    }
    private void Notify(){if(Changed!=null)Changed();RefreshSettings();}
    private void RefreshSettings(bool preservePosition=false)
    {
        loading=true;
        recording.Checked=memory.Recording;titles.Checked=memory.Titles;share.Checked=memory.Share;topics.Checked=memory.TrackTopics;
        recording.Enabled=titles.Enabled=share.Enabled=topics.Enabled=memory.CanEdit;
        info.Text="已允许 "+appCount()+" 个应用  ·  Windows 当前账户加密保存";
        loading=false;Fill(preservePosition);
    }
    private void Fill(bool preservePosition=false)
    {
        int index=category.SelectedIndex;if(index<0)return;
        bool settings=index==Pages.Length-1;
        pageTitle.Text=Pages[index];preferences.Visible=settings;forget.Visible=!settings;clear.Visible=settings;clear.Enabled=memory.CanEdit;
        album.Visible=index==8;
        if(index==8){
            entryHost.Visible=false;var prior=photos.SelectedItem;
            photos.Items.Clear();photos.Items.AddRange(memory.Holiday.Photos.AsEnumerable().Reverse().ToArray());
            if(photos.Items.Count>0){photos.SelectedIndex=preservePosition && prior!=null && photos.Items.Contains(prior)?photos.Items.IndexOf(prior):0;}
            album.Visible=photos.Items.Count>0;empty.Visible=!album.Visible;empty.Text="还没有合影。圣诞套装的两次快门结束后，照片会夹在这里。";
            countLabel.Text=photos.Items.Count+" 张双格拍立得";forget.Enabled=photos.SelectedItem!=null && memory.CanEdit;return;
        }
        if(settings){entryHost.Visible=empty.Visible=false;countLabel.Text=memory.Error??"选择曳尔沐可以记住的内容";return;}
        var selected=preservePosition?list.SelectedItem as Row:null;
        int top=preservePosition?list.TopIndex:0;
        list.BeginUpdate();
        try {
            list.Items.Clear();
            if(category.SelectedIndex==1){foreach(var n in memory.Notes)list.Items.Add(new Row{Value=n,Caption=n});}
            else if(category.SelectedIndex==2){foreach(var t in memory.Topics)list.Items.Add(new Row{Value=t,Caption=t.Summary});}
            else if(category.SelectedIndex==3){foreach(var t in memory.Moments)list.Items.Add(new Row{Value=t,Caption=t.RecallText.Replace("\n","　")});}
            else if(category.SelectedIndex==5){
                foreach(var line in memory.ArchivedDialogue.Concat(memory.RecentDialogue).Reverse())
                    list.Items.Add(new Row{Value=line,Caption=line.SpokenAt+"　"+(line.Role=="user"?"你":"曳尔沐")+"　"+line.Text});
                var digest=memory.Digest;
                if(digest!=null)list.Items.Add(new Row{Value=digest,Caption="早期对话摘要　"+digest.Context});
            }
            else if(index==6){foreach(var a in memory.Agreements.Reverse())list.Items.Add(new Row{Value=a,Caption=(a.Closed?"已结束":a.Asked?"已跟进":"待跟进")+"　"+a.Subject+"　"+new DateTime(a.EarliestUtc,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm")});}
            else if(index==7){foreach(var p in memory.LinePreferences)list.Items.Add(new Row{Value=p,Caption=(p.Voice?"喜欢的语气":"少提的话题")+"　"+p.Text});}
            else if(category.SelectedIndex==4){
                var riddle=memory.RiddleForReview;
                if(riddle!=null) {
                    string stage=String.IsNullOrEmpty(riddle.CardId)?"还没开题":riddle.Finished?
                        (riddle.Solved?"你猜中了":"已揭晓答案"):"已给出 "+riddle.Shown+" / 3 条线索";
                    string note=riddle.OptedOut?"　·　仅在你开口时继续":riddle.NextDifficulty>0?"　·　下题加难":
                        riddle.NextDifficulty<0?"　·　下题放轻松些":"";
                    list.Items.Add(new Row{Value=riddle,Caption="三条线索猜游戏　·　"+stage+note});
                }
            }
            else foreach(var v in memory.Visits)list.Items.Add(new Row{Value=v,Caption=memory.VisitText(v)});
            if(selected!=null)foreach(Row row in list.Items) {
                if(Object.Equals(selected.Value,row.Value) || (row.Value is PetRiddleState &&
                    selected.Value is PetRiddleState && ((PetRiddleState)selected.Value).CardId==((PetRiddleState)row.Value).CardId)) {
                    list.SelectedItem=row;break;
                }
            }
            if(list.Items.Count>0)list.TopIndex=Math.Max(0,Math.Min(top,list.Items.Count-1));
        } finally {list.EndUpdate();}
        forget.Enabled=list.SelectedItem!=null && memory.CanEdit;
        bool any=list.Items.Count>0;entryHost.Visible=any;entryHost.Sync();empty.Visible=!any;empty.Text=EmptyText[index];
        string retention=index==0?"近 30 天  ·  ":index==1?"保留至手动删除  ·  ":"";
        countLabel.Text=memory.Error??(retention+list.Items.Count+" 条");

    }
    protected override void Dispose(bool disposing){if(disposing){memory.ChristmasPhotosChanged-=RefreshAlbum;if(photo.Image!=null){photo.Image.Dispose();photo.Image=null;}}
        base.Dispose(disposing);if(disposing){ui.Dispose();heading.Dispose();small.Dispose();glyph.Dispose();if(journalIcon!=null)journalIcon.Dispose();}}
}
