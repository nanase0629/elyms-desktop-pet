using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class WeixinWindow : Form
{
    private enum Pairing { None, Request, Scan, Confirm, Pin, Verify }
    private readonly WeixinChannel channel;
    private readonly WeixinApi api;
    private readonly Action openChat;
    private readonly Panel qr=new Panel{Size=new Size(218,218),Anchor=AnchorStyles.None,Margin=new Padding(0,10,0,0),AccessibleName="微信绑定二维码"};
    private readonly TextBox pin=new TextBox{Dock=DockStyle.Top,MaxLength=12,AccessibleName="手机微信显示的验证码",TabIndex=0};
    private readonly PetDialogCard pinBox=new PetDialogCard{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(12,8,12,8),Margin=new Padding(0,12,0,0),BackColor=PetDialogTheme.Ground};
    private readonly Label detail=new Label{AutoSize=true,Dock=DockStyle.Top,Margin=new Padding(0,12,0,0),ForeColor=PetDialogTheme.Muted};
    private readonly StatusPill status=new StatusPill();
    private readonly PetDialogButton primary=new PetDialogButton{Tone=PetButtonTone.Primary,AutoSize=true,Margin=Padding.Empty};
    private readonly PetDialogButton secondary=new PetDialogButton{AutoSize=true,Margin=Padding.Empty};
    private readonly Font bodyFace=new Font("Microsoft YaHei UI",10),titleFace=new Font("Microsoft YaHei UI",16,FontStyle.Bold),
        nameFace=new Font("Microsoft YaHei UI",13,FontStyle.Bold),smallFace=new Font("Microsoft YaHei UI",9);
    private readonly Icon windowIcon;
    private CancellationTokenSource binding;
    private TaskCompletionSource<string> pinEntry;
    private Pairing step;
    private string message;
    private string[] modules;

    internal WeixinWindow(WeixinChannel channel,WeixinApi api,Action openChat,Action openDrafts)
    {
        this.channel=channel;this.api=api;this.openChat=openChat;
        Text="曳尔沐 · 微信私聊";StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Font=bodyFace;
        AutoSize=true;AutoSizeMode=AutoSizeMode.GrowAndShrink;
        using(var stream=typeof(WeixinWindow).Assembly.GetManifestResourceStream("Journal.ico"))
            if(stream!=null){windowIcon=new Icon(stream);Icon=windowIcon;}

        var layout=Rows();layout.Padding=new Padding(20,16,20,16);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,360));
        var heading=new TableLayoutPanel{Dock=DockStyle.Fill,Height=34,ColumnCount=2,RowCount=1,Margin=new Padding(0,0,0,12)};
        heading.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,36));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var mark=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
        int icon=PetShortcutIcons.Choose("微信私聊",null);
        mark.Paint+=delegate(object sender,PaintEventArgs e){
            int size=Math.Min(mark.Height,mark.Width)*3/4;
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
            PetShortcutIcons.Draw(e.Graphics,icon,new Rectangle(0,(mark.Height-size)/2,size,size));
        };
        heading.Controls.Add(mark,0,0);heading.Controls.Add(PetDialogTheme.Heading("微信私聊",titleFace),1,0);AddRow(layout,heading);
        var card=new PetDialogCard{Dock=DockStyle.Fill,Padding=new Padding(16),Margin=Padding.Empty,
            BackColor=PetDialogTheme.Rail,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink};
        var inside=Rows();inside.Dock=DockStyle.Top;inside.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var identity=new TableLayoutPanel{Height=44,Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
        identity.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        identity.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,44));identity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));identity.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        identity.Controls.Add(new PetConversationForm.Portrait{Dock=DockStyle.Fill,Margin=Padding.Empty,TabStop=false,AccessibleName="曳尔沐头像"},0,0);
        var name=PetDialogTheme.Heading("曳尔沐",nameFace);name.Padding=new Padding(10,0,0,0);identity.Controls.Add(name,1,0);
        status.Font=smallFace;identity.Controls.Add(status,2,0);
        AddRow(inside,identity);AddRow(inside,detail);AddRow(inside,qr);
        pinBox.Controls.Add(pin);AddRow(inside,pinBox);
        card.Controls.Add(inside);AddRow(layout,card);

        var footer=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=3,RowCount=1,Margin=new Padding(0,14,0,0)};
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        secondary.Anchor=AnchorStyles.Left;primary.Anchor=AnchorStyles.Right;
        secondary.Font=primary.Font=smallFace;secondary.TabIndex=2;primary.TabIndex=1;
        var drafts=new PetDialogButton{Text="微信草稿",AutoSize=true,Font=smallFace,Margin=new Padding(4,0,4,0),Anchor=AnchorStyles.Right};
        drafts.Click+=delegate{openDrafts();};
        footer.Controls.Add(secondary,0,0);footer.Controls.Add(drafts,1,0);footer.Controls.Add(primary,2,0);
        AddRow(layout,footer);Controls.Add(layout);
        PetDialogTheme.Apply(this);pin.BorderStyle=BorderStyle.None;pin.BackColor=pinBox.BackColor;
        qr.Paint+=delegate(object sender,PaintEventArgs e){PaintQr(e.Graphics,qr.ClientRectangle,modules);};
        primary.Click+=delegate{
            if(step==Pairing.Pin){SubmitPin();return;}
            if(binding!=null)return;
            if(channel.Bound){Close();openChat();}else BeginBinding();
        };
        secondary.Click+=delegate{
            if(binding!=null){binding.Cancel();return;}
            if(channel.Bound && PetDialogTheme.Confirm(this,"解除微信绑定","这台电脑将停止从微信收发消息。","解除绑定")){
                try{message=null;channel.Unbind();}catch(Exception){message="未能删除本机绑定记录，请重试。";RefreshStatus();}
            }
        };
        pin.TextChanged+=delegate{if(step==Pairing.Pin)primary.Enabled=ValidPin();};
        channel.Changed+=RefreshStatus;
        RefreshStatus();
    }
    private static TableLayoutPanel Rows(){
        return new TableLayoutPanel{ColumnCount=1,RowCount=0,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Margin=Padding.Empty};
    }
    private static void AddRow(TableLayoutPanel grid,Control child){
        int row=grid.RowCount++;grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.Controls.Add(child,0,row);
    }
    private bool ValidPin(){return pin.Text.Trim().Length>0 && pin.Text.Trim().All(c=>c>='0' && c<='9');}
    private void SubmitPin(){if(pinEntry!=null && ValidPin())pinEntry.TrySetResult(pin.Text.Trim());}
    private void SetStep(Pairing value){step=value;RefreshStatus();}
    private void RefreshStatus()
    {
        if(IsDisposed || Disposing)return;
        bool bound=channel.Bound,pairing=step!=Pairing.None,code=step==Pairing.Pin;
        string label,hint;Color color=PetDialogTheme.Lavender;
        switch(step){
            case Pairing.Request:label="获取中";hint="正在向微信获取绑定二维码…";break;
            case Pairing.Scan:label="待扫码";hint="用手机微信扫描下方二维码。";break;
            case Pairing.Confirm:label="已扫码";hint="请在手机微信上确认绑定。";break;
            case Pairing.Pin:label="待验证";hint="输入手机微信上显示的数字验证码。";break;
            case Pairing.Verify:label="验证中";hint="验证码已提交，正在等待微信确认。";break;
            default:
                switch(channel.State){
                    case WeixinLinkState.Online:label="已连接";color=PixelCallArt.Mint;hint="在微信里打开 ClawBot，就能接着桌面上的话题聊。";break;
                    case WeixinLinkState.Replying:label="回复中";color=PixelCallArt.Mint;hint="曳尔沐正在回复你从微信发来的消息。";break;
                    case WeixinLinkState.Connecting:label="连接中";hint="正在连接已绑定的微信。";break;
                    case WeixinLinkState.Retrying:label="重连中";color=Color.FromArgb(240,204,151);hint=channel.Status;break;
                    case WeixinLinkState.Attention:label="需要处理";color=PetDialogTheme.Blush;hint=channel.Status;break;
                    default:label="未绑定";color=PetDialogTheme.Muted;hint="用本人的微信扫码，即可在手机上和曳尔沐接着聊。";break;
                }
                if(message!=null)hint=message;
                break;
        }
        SuspendLayout();
        status.ShowState(label,color);detail.Text=hint;
        qr.Visible=step==Pairing.Scan && modules!=null;pinBox.Visible=code;
        primary.Visible=!pairing || code;primary.Enabled=!code || ValidPin();
        primary.Text=code?"确认验证码":bound?"打开桌面对话":"获取绑定二维码";
        secondary.Visible=pairing || bound;secondary.Text=pairing?"取消扫码":"解除绑定";
        AcceptButton=!pairing || code?primary:null;
        ResumeLayout(true);qr.Invalidate();
        if(Visible && WindowState==FormWindowState.Normal){
            Rectangle area=Screen.FromControl(this).WorkingArea;
            if(Bottom>area.Bottom)Top=Math.Max(area.Top,area.Bottom-Height);
        }
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        if(keyData==Keys.Enter && step==Pairing.Pin){SubmitPin();return true;}
        if(keyData==Keys.Escape){if(binding!=null)binding.Cancel();else Close();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void Dispose(bool disposing){
        if(disposing){channel.Changed-=RefreshStatus;if(binding!=null)binding.Cancel();}
        base.Dispose(disposing);
        if(disposing){if(windowIcon!=null)windowIcon.Dispose();bodyFace.Dispose();titleFace.Dispose();nameFace.Dispose();smallFace.Dispose();}
    }
    private sealed class StatusPill : Label{
        private Color ink;
        internal StatusPill(){
            AutoSize=true;Anchor=AnchorStyles.Right;Margin=Padding.Empty;Padding=new Padding(18,4,9,4);
            TextAlign=ContentAlignment.MiddleCenter;UseMnemonic=false;
        }
        internal void ShowState(string label,Color color){Text=label;ForeColor=ink=color;AccessibleName="微信连接状态："+label;Invalidate();}
        protected override void OnPaintBackground(PaintEventArgs e){
            base.OnPaintBackground(e);
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var rect=ClientRectangle;rect.Inflate(-1,-1);
            if(rect.Width<2 || rect.Height<2)return;
            using(var path=PetDialogTheme.Rounded(rect,rect.Height/2))
            using(var tint=new SolidBrush(Color.FromArgb(26,ink)))
            using(var dot=new SolidBrush(ink)){
                g.FillPath(tint,path);
                float size=Padding.Left/3f;g.FillEllipse(dot,Padding.Left/2f-size/2,(Height-size)/2,size,size);
            }
        }
    }
    private static void PaintQr(Graphics g,Rectangle bounds,string[] rows)
    {
        if(rows==null)return;
        int n=rows.Length,cell=Math.Min(bounds.Width,bounds.Height)/(n+8);
        if(cell<1)return;
        int size=cell*(n+8),x=(bounds.Width-size)/2,y=(bounds.Height-size)/2;
        g.FillRectangle(Brushes.White,x,y,size,size);
        for(int r=0;r<n;r++)for(int c=0;c<n;c++)if(rows[r][c]=='1')
            g.FillRectangle(Brushes.Black,x+(c+4)*cell,y+(r+4)*cell,cell,cell);
    }
    internal static async Task<string[]> Matrix(string link,CancellationToken token)
    {
        if(String.IsNullOrWhiteSpace(link) || link.Length>2048)throw new InvalidOperationException("微信没有返回可显示的绑定码。");
        using(var child=new Process{StartInfo=PetHarnessTurn.StartInfo("weixin-qr.cjs")}){
            child.Start();child.BeginErrorReadLine();
            using(token.Register(delegate{try{if(!child.HasExited)child.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
                var read=child.StandardOutput.ReadToEndAsync();
                await child.StandardInput.WriteAsync(link);child.StandardInput.Close();
                string[] rows=(await read).Trim().Split('\n');token.ThrowIfCancellationRequested();
                if(rows.Length<21 || rows.Length>177 || rows.Any(r=>r.Length!=rows.Length || r.Any(c=>c!='0' && c!='1')))
                    throw new InvalidOperationException("二维码组件未就绪，请检查桌宠安装。");
                return rows;
            }
        }
    }
    private async void BeginBinding()
    {
        var mine=new CancellationTokenSource(TimeSpan.FromMinutes(8));binding=mine;
        var token=mine.Token;message=null;SetStep(Pairing.Request);
        string end=null;
        try{
            string origin=WeixinApi.Origin;
            var seed=await api.Call(origin,"get_bot_qrcode?bot_type=3",new {local_token_list=new string[0]},null,token);
            string code=WeixinApi.Field(seed,"qrcode");
            if(code.Length==0)throw new InvalidOperationException("微信没有签发绑定码。");
            modules=await Matrix(WeixinApi.Field(seed,"qrcode_img_content"),token);
            token.ThrowIfCancellationRequested();SetStep(Pairing.Scan);
            string verify=null;
            while(true){
                string route="get_qrcode_status?qrcode="+Uri.EscapeDataString(code)+(verify==null?"":"&verify_code="+Uri.EscapeDataString(verify));
                Dictionary<string,object> data;
                try{data=await api.Call(origin,route,null,null,token);}
                catch(TaskCanceledException){token.ThrowIfCancellationRequested();continue;}
                token.ThrowIfCancellationRequested();
                string state=WeixinApi.Field(data,"status");
                if(state=="confirmed"){channel.Bind(WeixinChannel.Confirmed(data,origin));break;}
                if(state=="expired" || state=="verify_code_blocked"){end="绑定码已失效，请重新获取。";break;}
                if(state=="binded_redirect"){end="微信提示已有绑定，请在手机端管理原绑定后重试。";break;}
                if(state.Contains("need_verifycode")){
                    var entry=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    pinEntry=entry;pin.Clear();SetStep(Pairing.Pin);pin.Focus();
                    using(token.Register(()=>entry.TrySetCanceled()))verify=await entry.Task;
                    pinEntry=null;pin.Clear();SetStep(Pairing.Verify);
                }else if(state=="scaned_but_redirect"){
                    origin=WeixinApi.Endpoint("https://"+WeixinApi.Field(data,"redirect_host"));verify=null;
                }else if(state=="scaned"){SetStep(Pairing.Confirm);verify=null;}
                else if(state!="wait")throw new InvalidOperationException("微信返回了未识别的绑定状态，请重新获取二维码。");
                await Task.Delay(700,token);
            }
        }catch(OperationCanceledException){end="本次扫码已结束，可以重新获取。";}
        catch(Exception ex){end=ex is InvalidOperationException || ex is WeixinAccessException?ex.Message:"暂时连接不到微信，请检查网络并重试。";}
        finally{
            binding=null;mine.Dispose();modules=null;pinEntry=null;
            if(!IsDisposed && !Disposing){pin.Clear();message=end;SetStep(Pairing.None);}
        }
    }
}
