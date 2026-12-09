using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal enum WeixinDraftKind { Group, Moment, Comment }

internal sealed class WeixinDraftWindow : Form
{
    private readonly Func<CompanionConfig> model;
    private readonly Action<string> copy;
    private readonly Action openWeixin;
    private readonly PetDialogButton[] tabs=new PetDialogButton[3];
    private readonly string[] materials=new string[3],drafts=new string[3];
    private readonly TextBox material=Editor("素材",4000),draft=Editor("草稿正文",8000);
    private readonly Label prompt=Caption(),notice=Caption();
    private readonly PetDialogButton generate=new PetDialogButton{AutoSize=true,Margin=Padding.Empty};
    private readonly PetDialogButton handoff=new PetDialogButton{Text="复制并打开微信",AutoSize=true,Tone=PetButtonTone.Primary,Margin=Padding.Empty};
    private readonly Font bodyFont=new Font("Microsoft YaHei UI",10),titleFont=new Font("Microsoft YaHei UI",15,FontStyle.Bold);
    private WeixinDraftKind kind;
    private CancellationTokenSource writing;

    internal WeixinDraftWindow(Func<CompanionConfig> model):this(model,Clipboard.SetText,OpenClient){}
    internal WeixinDraftWindow(Func<CompanionConfig> model,Action<string> copy,Action openWeixin)
    {
        this.model=model;this.copy=copy;this.openWeixin=openWeixin;
        Text="曳尔沐 · 微信草稿";StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Font=bodyFont;
        ClientSize=new Size(490,450);MinimumSize=new Size(452,452);MaximizeBox=false;
        using(var stream=typeof(WeixinDraftWindow).Assembly.GetManifestResourceStream("Journal.ico"))
            if(stream!=null)using(var ico=new Icon(stream))Icon=(Icon)ico.Clone();
        var page=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18,12,18,16),ColumnCount=1,RowCount=7};
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in new[]{50,40,33})page.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        page.RowStyles.Add(new RowStyle(SizeType.Percent,45));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute,32));page.RowStyles.Add(new RowStyle(SizeType.Percent,55));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute,72));Controls.Add(page);
        var head=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
        var portrait=new PetConversationForm.Portrait{Dock=DockStyle.Left,Width=39,Margin=Padding.Empty,TabStop=false,AccessibleName="曳尔沐头像"};
        var title=PetDialogTheme.Heading("微信草稿",titleFont);title.Padding=new Padding(10,0,0,0);
        head.Controls.Add(title);head.Controls.Add(portrait);page.Controls.Add(head,0,0);

        var strip=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0,4,0,1)};
        string[] labels={"群聊回复","朋友圈动态","朋友圈评论"};
        for(int i=0;i<tabs.Length;i++){
            var choice=(WeixinDraftKind)i;
            var button=new PetDialogButton{Text=labels[i],Dock=DockStyle.Fill,Margin=new Padding(i==0?0:4,0,i==2?0:4,0)};
            strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));strip.Controls.Add(button,i,0);
            button.Click+=delegate{SelectKind(choice);};tabs[i]=button;
        }
        page.Controls.Add(strip,0,1);page.Controls.Add(prompt,0,2);page.Controls.Add(Frame(material),0,3);
        var outputTitle=Caption();outputTitle.Text="曳尔沐的草稿 · 可编辑";
        page.Controls.Add(outputTitle,0,4);page.Controls.Add(Frame(draft),0,5);
        var footer=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,ColumnCount=2,RowCount=2};
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent,100));footer.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
        notice.ForeColor=PetDialogTheme.Muted;footer.Controls.Add(notice,0,0);footer.SetColumnSpan(notice,2);
        generate.Anchor=AnchorStyles.Left;handoff.Anchor=AnchorStyles.Right;
        footer.Controls.Add(generate,0,1);footer.Controls.Add(handoff,1,1);page.Controls.Add(footer,0,6);
        PetDialogTheme.Apply(this);
        foreach(var box in new[]{material,draft}){box.BorderStyle=BorderStyle.None;box.BackColor=PetDialogTheme.Surface;}
        material.TextChanged+=delegate{RefreshButtons();};draft.TextChanged+=delegate{RefreshButtons();};
        generate.Click+=delegate{if(writing!=null)CancelWriting();else Generate();};
        handoff.Click+=delegate{Handoff();};
        VisibleChanged+=delegate{if(Visible)ShowHint();};
        SelectKind(WeixinDraftKind.Group);
    }
    private static Label Caption(){return new Label{Dock=DockStyle.Fill,Margin=Padding.Empty,TextAlign=ContentAlignment.MiddleLeft};}
    private static TextBox Editor(string name,int limit){
        return new TextBox{AccessibleName=name,Dock=DockStyle.Fill,Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,MaxLength=limit};
    }
    private static PetDialogCard Frame(TextBox box){
        var card=new PetDialogCard{BackColor=PetDialogTheme.Surface,Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(12,9,10,9)};
        card.Controls.Add(box);return card;
    }
    private void SelectKind(WeixinDraftKind next){
        CancelWriting();materials[(int)kind]=material.Text;drafts[(int)kind]=draft.Text;
        kind=next;material.Text=materials[(int)kind]??"";draft.Text=drafts[(int)kind]??"";
        prompt.Text=kind==WeixinDraftKind.Group?"想回复的群消息":kind==WeixinDraftKind.Comment?"朋友发的动态或照片描述":"想分享什么？可以留空，让她自己想一句";
        material.AccessibleName=prompt.Text;
        for(int i=0;i<tabs.Length;i++){
            tabs[i].Tone=i==(int)kind?PetButtonTone.Primary:PetButtonTone.Normal;tabs[i].Invalidate();
        }
        ShowHint();RefreshButtons();
    }
    private void ShowHint(){
        var cfg=model();
        notice.Text=cfg==null || !cfg.Ready?"生成草稿前，先在桌宠的模型设置中连接模型。":
            cfg.LocalMode?"本地模型拟稿，在专用微信号里粘贴并发送。":"填写的素材将交给已配置的模型 API，发布时请核对微信号。";
    }
    private void RefreshButtons(){
        generate.Text=writing!=null?"取消生成":String.IsNullOrWhiteSpace(draft.Text)?"生成草稿":"重新拟稿";
        generate.Enabled=writing!=null || kind==WeixinDraftKind.Moment || !String.IsNullOrWhiteSpace(material.Text);
        handoff.Enabled=writing==null && !String.IsNullOrWhiteSpace(draft.Text);
        material.ReadOnly=draft.ReadOnly=writing!=null;
    }
    private void CancelWriting(){
        var current=writing;
        if(current==null)return;
        writing=null;current.Cancel();ShowHint();RefreshButtons();
    }
    private async void Generate(){
        var mine=new CancellationTokenSource();writing=mine;RefreshButtons();notice.Text="曳尔沐正在拟稿…";
        try{
            string text=await CompanionApi.WriteWeixinDraft(model(),kind,material.Text,mine.Token);
            if(writing!=mine || IsDisposed)return;
            draft.Text=text;notice.Text="可以直接编辑。检查好后，复制到专用号发送。";
        }catch(OperationCanceledException){
            if(writing==mine && !IsDisposed)notice.Text="生成超时，可以再试一次。";
        }catch(Exception ex){
            if(writing==mine && !IsDisposed)notice.Text="未能生成草稿。"+ex.Message;
        }finally{
            if(writing==mine){writing=null;if(!IsDisposed)RefreshButtons();}
            mine.Dispose();
        }
    }
    private void Handoff(){
        if(writing!=null || String.IsNullOrWhiteSpace(draft.Text))return;
        try{copy(draft.Text);}
        catch(Exception){notice.Text="剪贴板暂不可用，可在正文框中选中并复制。";return;}
        try{openWeixin();notice.Text="已复制。请在专用号核对群聊或朋友圈，再粘贴发送。";WindowState=FormWindowState.Minimized;}
        catch(Exception){notice.Text="草稿已复制。请自行打开专用微信号，粘贴后发送。";}
    }
    internal static void OpenClient(){
        // Only open the client. The draft and its destination stay out of launch arguments.
        foreach(var baseDir in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86})
            foreach(string client in new[]{@"Tencent\Weixin\Weixin.exe",@"Tencent\WeChat\WeChat.exe"}){
                string path=Path.Combine(Environment.GetFolderPath(baseDir),client);
                if(File.Exists(path)){using(Process.Start(new ProcessStartInfo(path){UseShellExecute=true})){}return;}
            }
        using(Process.Start(new ProcessStartInfo("weixin://"){UseShellExecute=true})){}
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;CancelWriting();Hide();}
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing){
        if(disposing && writing!=null){var pending=writing;writing=null;pending.Cancel();}
        base.Dispose(disposing);
        if(disposing){bodyFont.Dispose();titleFont.Dispose();}
    }
}
