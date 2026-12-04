using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed class PetConversationForm : Form
{
    public event Action<string> Submitted;
    public event Action LookRequested, QuietRequested, EndRegionRequested;
    internal event Action<string,bool,string> InitiativeFeedback;
    private bool regionActive;

    private static readonly Color Night=PetDialogTheme.Ground,Ink=PetDialogTheme.Ink,Muted=PetDialogTheme.Muted,
        Iris=PetDialogTheme.Lavender,Ice=PetDialogTheme.Blush;
    private static readonly Color FrameRim=Color.FromArgb(196,184,216);
    private const int FrameRadius=18;
    private readonly BubbleTranscript transcript = new BubbleTranscript();
    private const int BodyLineHeight=27;
    private readonly MessageInput draft = new MessageInput();
    internal bool HasDraft {get {return draft.Composing || draft.TextLength>0;}}
    private readonly Label state = new Label(), usage=new Label();
    private readonly GlassButton moon,more;
    private readonly Icon windowIcon;
    private readonly ToolTip tips = new ToolTip();
    private readonly Button send, look;
    internal bool PixelSkin;
    private readonly Font bodyFont, nameFont, chineseBodyFont, chineseNameFont, titleFont, uiFont, smallFont;
    private readonly TableLayoutPanel layout, heading, composer;
    private readonly Panel historyPanel, inputFrame;
    private readonly PetPrefs preferences=PetPrefs.Load();
    private readonly TransparencySlider transparency=new TransparencySlider();
    private readonly Label transparencyValue=new Label();
    private readonly TableLayoutPanel footer, transparencyBar;
    private readonly System.Windows.Forms.Timer saveTransparency=new System.Windows.Forms.Timer {Interval=350};
    private bool transparencyPending;
    private readonly PetPopupMenu options = new PetPopupMenu();
    internal PetPopupMenu MoreMenu {get{return options;}}
    private bool composeAtTop;
    private int headingRow = 0, historyRow = 1, composerRow = 2;
    private Rectangle lastAnchor;
    private Size lastSize;
    private readonly List<ChatLine> history = new List<ChatLine>();
    private readonly int uiThread;
    private readonly SynchronizationContext ui;
    private int historyCharacters;
    private bool busy;
    private bool raisedForOpening;
    private RoundChatChrome chrome;
    private bool syncingChrome;
    private bool arrangingHistory, reflowQueued;
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd,int mode);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

    private sealed class ChatLine
    {
        public string Name, Text;
        public int Start;
        public bool Initiative, ScreenDerived;
        public float Left,Width;
        public int Characters { get { return Name.Length + Text.Length + 2; } }
    }

    private class NativeText : RichTextBox
    {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern IntPtr LoadLibraryEx(string name, IntPtr file, uint flags);
        private static readonly IntPtr richEdit = LoadLibraryEx("msftedit.dll", IntPtr.Zero, 0x800); // System32
        protected override CreateParams CreateParams
        {
            get {
                var p = base.CreateParams;
                if (richEdit != IntPtr.Zero) p.ClassName = "RICHEDIT50W";
                return p;
            }
        }
    }

    // Paint the native RichEdit viewport and the translucent speech shapes into one
    // surface. RichEdit still owns line breaking, hit tests, selection and copying.
    private sealed class BubbleTranscript : NativeText
    {
        internal Action<Graphics> Tint;
        internal Action Reflow;
        [StructLayout(LayoutKind.Sequential)]
        private unsafe struct PaintInfo {
            public IntPtr dc;public int erase,left,top,right,bottom,restore,update;
            public fixed byte reserved[32];
        }
        [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr hwnd,out PaintInfo paint);
        [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr hwnd,ref PaintInfo paint);
        private void PaintViewport(IntPtr dc)
        {
            if(ClientSize.Width<1 || ClientSize.Height<1 || dc==IntPtr.Zero)return;
            using(var target=Graphics.FromHdc(dc))
            using(var surface=BufferedGraphicsManager.Current.Allocate(target,ClientRectangle)){
                var g=surface.Graphics;
                g.Clear(BackColor);
                var screen=g.GetHdc();
                try{
                    var print=Message.Create(Handle,0x318,screen,new IntPtr(12)); // WM_PRINTCLIENT
                    base.WndProc(ref print);
                }finally{g.ReleaseHdc(screen);}
                if(Tint!=null)Tint(g);
                surface.Render(target);
            }
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==15 && m.WParam==IntPtr.Zero){
                PaintInfo ps;IntPtr dc=BeginPaint(Handle,out ps);
                try{PaintViewport(dc);}finally{EndPaint(Handle,ref ps);}
                return;
            }
            if((m.Msg==0x317 || m.Msg==0x318) && m.WParam!=IntPtr.Zero){
                if(m.Msg==0x317)base.WndProc(ref m);
                PaintViewport(m.WParam);return;
            }
            base.WndProc(ref m);
            if(m.Msg==0x115 || m.Msg==0x20a || m.Msg==0x4de)Invalidate();
            if(Reflow!=null && (m.Msg==0x4e1 || (m.Msg==0x20a && (m.WParam.ToInt64()&8)!=0)))Reflow();
        }
    }

    private sealed class MessageInput : NativeText
    {
        private const int EmSetTextMode = 0x400 + 89, EmSetEditStyle = 0x400 + 204;
        private const int PlainText = 1, UseTextServices = 0x10000;
        protected override void OnHandleCreated(EventArgs e)
        {
            // Configure the empty editor before WinForms restores its text and font.
            SendMessage(Handle, EmSetTextMode, new IntPtr(PlainText), IntPtr.Zero);
            SendMessage(Handle, EmSetEditStyle, new IntPtr(UseTextServices), new IntPtr(UseTextServices));
            base.OnHandleCreated(e);
            SetWindowTheme(Handle, "DarkMode_Explorer", null);
        }
        internal bool Composing { get; private set; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x10D) Composing = true; // WM_IME_STARTCOMPOSITION
            base.WndProc(ref m);
            if (m.Msg == 0x10E || m.Msg == 8) Composing = false; // IME end or focus lost
            if (m.Msg == 7 || m.Msg == 8) Invalidate(); // Repaint the whole cue when focus changes.
            if (m.Msg == 0xF && !Focused && !Composing && TextLength == 0)
                using (Graphics g = CreateGraphics())
                    TextRenderer.DrawText(g, "给曳尔沐发消息…", Font, ClientRectangle, Muted,
                        TextFormatFlags.NoPadding | TextFormatFlags.Top | TextFormatFlags.Left);
        }
    }

    // Native paragraph units are twips, independent of the monitor DPI.
    [StructLayout(LayoutKind.Explicit,Size=188)]
    private struct ParagraphSpacing
    {
        [FieldOffset(0)] public uint Size;
        [FieldOffset(4)] public uint Mask;
        [FieldOffset(12)] public int StartIndent;
        [FieldOffset(16)] public int RightIndent;
        [FieldOffset(156)] public int SpaceBefore;
        [FieldOffset(160)] public int SpaceAfter;
        [FieldOffset(164)] public int LineSpacing;
        [FieldOffset(170)] public byte LineRule;
    }
    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    private static extern IntPtr SetParagraphFormat(IntPtr handle,int message,IntPtr wParam,ref ParagraphSpacing value);

    public PetConversationForm()
    {
        uiThread = Thread.CurrentThread.ManagedThreadId;
        SuspendLayout();
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        bodyFont = ElymsTypography.Body();
        nameFont = ElymsTypography.Sender();
        chineseBodyFont = ElymsTypography.Chinese(bodyFont);
        chineseNameFont = ElymsTypography.Chinese(nameFont);
        titleFont = new Font("Microsoft YaHei UI",16,FontStyle.Bold);
        uiFont = ElymsTypography.Ui();
        smallFont = ElymsTypography.Caption();
        Font = uiFont;
        Text = "曳尔沐 · 对话";
        using(var stream=typeof(PetConversationForm).Assembly.GetManifestResourceStream("Journal.ico"))
            if(stream!=null){windowIcon=new Icon(stream);Icon=windowIcon;}
        AccessibleName = Text;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        BackColor = Night;
        ForeColor = Ink;
        MinimumSize = new Size(348, 324);
        ClientSize = new Size(476, 424);
        // Native layered-window alpha blends the actual windows behind the whole
        // form, including the RichEdit and the IME-capable message input.
        Opacity = (100-preferences.ChatTransparency)/100d;

        layout = new FrameLayout {Dock=DockStyle.Fill,BackColor=Night,ColumnCount=1,RowCount=3,
            Margin=Padding.Empty,Padding=Padding.Empty};
        layout.Padding = new Padding(17, 10, 17, 14);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,94));
        Controls.Add(layout);

        heading = Grid(5,1);
        heading.Margin = Padding.Empty;
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,53));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,34));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,34));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,33));
        heading.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var avatar = new Portrait {Dock=DockStyle.Fill, Margin=new Padding(0,7,7,7), AccessibleName="曳尔沐头像"};
        heading.Controls.Add(avatar,0,0);
        var identity = Grid(1,2);
        identity.Margin = new Padding(3,4,2,4);
        identity.RowStyles.Add(new RowStyle(SizeType.Percent,62)); identity.RowStyles.Add(new RowStyle(SizeType.Percent,38));
        identity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var title = new PetHeading {Text="曳尔沐", Font=titleFont, Dock=DockStyle.Fill,
            BackColor=Color.Transparent, TextAlign=ContentAlignment.BottomLeft, Margin=Padding.Empty};
        identity.Controls.Add(title,0,0);
        state.Dock=DockStyle.Fill; state.Margin=Padding.Empty; state.Font=smallFont;
        state.ForeColor=Muted; state.BackColor=Color.Transparent;
        state.AutoEllipsis=true; state.TextAlign=ContentAlignment.TopLeft;
        state.AccessibleName="当前状态"; state.Text="准备就绪";
        identity.Controls.Add(state,0,1); heading.Controls.Add(identity,1,0);
        foreach(Control grip in new Control[]{heading,avatar,title,state,identity}) grip.MouseDown+=DragTitle;

        more=(GlassButton)MakeButton("更多功能",Glyph.More,delegate{
            options.ShowFromChat(more,lastAnchor);
            more.Selected=options.Visible;more.Invalidate();
        });
        options.Closed+=delegate{more.Selected=false;more.Invalidate();};
        var close=MakeButton("关闭对话",Glyph.Close,delegate {Close();});
        moon=(GlassButton)MakeButton("安静一下",Glyph.Moon,delegate {if(QuietRequested!=null)QuietRequested();});
        heading.Controls.Add(moon,2,0);heading.Controls.Add(more,3,0);heading.Controls.Add(close,4,0);
        SetQuiet(false);
        tips.SetToolTip(more,"更多功能"); tips.SetToolTip(close,"关闭对话 (Esc)");
        layout.Controls.Add(heading,0,0);

        transcript.AccessibleName="对话记录"; transcript.Dock=DockStyle.Fill;
        transcript.BorderStyle=BorderStyle.None; transcript.BackColor=Night; transcript.ForeColor=Ink; transcript.Font=bodyFont;
        transcript.ReadOnly=true; transcript.HideSelection=false; transcript.DetectUrls=false;
        transcript.WordWrap=true; transcript.ScrollBars=RichTextBoxScrollBars.Vertical; transcript.ShortcutsEnabled=true;
        transcript.HandleCreated+=delegate {SetWindowTheme(transcript.Handle,"DarkMode_Explorer",null);};
        transcript.Tint=PaintSpeechShapes;
        transcript.MouseUp+=ShowFeedbackAt;
        transcript.Reflow=QueueHistoryLayout;
        transcript.SelectionChanged+=delegate {transcript.Invalidate();};
        transcript.ClientSizeChanged+=delegate {QueueHistoryLayout();};
        historyPanel = new Panel {BackColor=Night, Dock=DockStyle.Fill,Padding=new Padding(1,2,1,2),
            Margin=new Padding(0,5,0,7)};
        historyPanel.Controls.Add(transcript);layout.Controls.Add(historyPanel,0,1);

        inputFrame = new PetDialogCard {Outline=false,BackColor=Color.FromArgb(38,36,51),Dock=DockStyle.Fill,
            Padding=new Padding(13,8,10,6),Margin=Padding.Empty};
        composer=Grid(1,2);
        composer.BackColor=inputFrame.BackColor;
        composer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        composer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        composer.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
        draft.AccessibleName="消息输入框"; draft.AccessibleDescription="Enter 发送，Shift+Enter 换行；手动对话单独计费";
        draft.Dock=DockStyle.Fill; draft.Multiline=true; draft.AcceptsTab=false; draft.DetectUrls=false;
        draft.BorderStyle=BorderStyle.None; draft.BackColor=inputFrame.BackColor; draft.ForeColor=Ink; draft.Font=bodyFont;
        draft.Margin=new Padding(0,2,0,0); draft.ScrollBars=RichTextBoxScrollBars.None; draft.KeyDown+=OnDraftKey;
        inputFrame.MouseDown+=delegate(object source,MouseEventArgs e){if(e.Button==MouseButtons.Left)draft.Focus();};
        composer.Controls.Add(draft,0,0);
        footer=Grid(3,1);footer.BackColor=inputFrame.BackColor;
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,84));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,79));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        look=MakeButton("看一眼",Glyph.Eye,delegate {
            if(regionActive){if(EndRegionRequested!=null)EndRegionRequested();}
            else if(LookRequested!=null)LookRequested();
        });
        footer.Controls.Add(look,0,0);
        usage.Dock=DockStyle.Fill;usage.Margin=new Padding(6,0,3,0);usage.TextAlign=ContentAlignment.MiddleLeft;
        usage.ForeColor=Muted;usage.Font=smallFont;usage.AutoEllipsis=true;usage.Text="Shift+Enter 换行";
        footer.Controls.Add(usage,1,0);
        send=MakeButton("发送",Glyph.Send,SubmitDraft); footer.Controls.Add(send,2,0);
        tips.SetToolTip(send,"发送消息 (Enter)"); tips.SetToolTip(look,"手动看一眼已允许的工作窗口");
        var toolsRow=new Panel {Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=inputFrame.BackColor};
        transparencyBar=CreateTransparencyBar();
        transparencyBar.Visible=false;
        toolsRow.Controls.Add(footer);toolsRow.Controls.Add(transparencyBar);
        composer.Controls.Add(toolsRow,0,1); inputFrame.Controls.Add(composer); layout.Controls.Add(inputFrame,0,2);
        draft.TextChanged+=delegate {RefreshButtons();};
        RefreshButtons();
        ResumeLayout(true);
        ui=SynchronizationContext.Current??new WindowsFormsSynchronizationContext();
    }

    private static TableLayoutPanel Grid(int columns,int rows)
    {
        return new TableLayoutPanel {Dock=DockStyle.Fill,BackColor=Night,ColumnCount=columns,RowCount=rows,
            Margin=Padding.Empty,Padding=Padding.Empty};
    }
    private sealed class TransparencySlider:TrackBar
    {
        [StructLayout(LayoutKind.Sequential)] private struct SliderRect {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll",EntryPoint="SendMessageW")]
        private static extern IntPtr GetThumbRect(IntPtr hwnd,int message,IntPtr unused,out SliderRect rect);
        internal TransparencySlider()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
                ControlStyles.ResizeRedraw,true);
        }
        protected override void OnValueChanged(EventArgs e){base.OnValueChanged(e);Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.Clear(BackColor);
            SliderRect thumb;GetThumbRect(Handle,0x419,IntPtr.Zero,out thumb); // TBM_GETTHUMBRECT
            float scale=g.DpiX/96f, x=(thumb.Left+thumb.Right)/2f,y=(thumb.Top+thumb.Bottom)/2f;
            float inset=(thumb.Right-thumb.Left)/2f+2*scale;
            if(Width<=2*inset)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var rail=new Pen(PetDialogTheme.Line,3*scale))
            using(var fill=new Pen(Iris,3*scale))
            using(var knob=new SolidBrush(Iris)){
                rail.StartCap=rail.EndCap=fill.StartCap=fill.EndCap=LineCap.Round;
                g.DrawLine(rail,inset,y,Width-inset,y);
                if(x>inset)g.DrawLine(fill,inset,y,x,y);
                g.FillEllipse(knob,x-5*scale,y-5*scale,10*scale,10*scale);
                if(Focused && ShowFocusCues)
                    using(var focus=new Pen(Iris,scale))g.DrawEllipse(focus,x-7*scale,y-7*scale,14*scale,14*scale);
            }
        }
    }
    private TableLayoutPanel CreateTransparencyBar()
    {
        var bar=Grid(4,1);
        bar.BackColor=inputFrame.BackColor;
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,85));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,48));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,52));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        transparencyValue.Dock=DockStyle.Fill;
        transparencyValue.Margin=Padding.Empty;
        transparencyValue.TextAlign=ContentAlignment.MiddleLeft;
        transparencyValue.ForeColor=Ink;
        transparencyValue.Text="透明度 "+preferences.ChatTransparency+"%";
        bar.Controls.Add(transparencyValue,0,0);
        transparency.AccessibleName="聊天窗口透明度";
        transparency.AccessibleDescription="向左减少透明度，0% 为完全不透明";
        transparency.Maximum=PetPrefs.MaxChatTransparency;
        transparency.Value=preferences.ChatTransparency;
        transparency.TickStyle=TickStyle.None;
        transparency.AutoSize=false;
        transparency.Dock=DockStyle.Fill;
        transparency.Margin=new Padding(0,4,4,0);
        transparency.BackColor=bar.BackColor;
        transparency.ValueChanged+=delegate {
            int percent=transparency.Value;
            Opacity=(100-percent)/100d;
            SyncChrome();
            transparencyValue.Text="透明度 "+percent+"%";
            transparencyPending=true;
            saveTransparency.Stop();
            saveTransparency.Start();
        };
        saveTransparency.Tick+=delegate {CommitTransparency();};
        bar.Controls.Add(transparency,1,0);
        var reset=new PetDialogButton {Text="默认",AccessibleName="恢复默认透明度",MinimumSize=Size.Empty,
            Dock=DockStyle.Fill,Margin=new Padding(1,1,2,1),Font=smallFont};
        reset.Click+=delegate {transparency.Value=PetPrefs.DefaultChatTransparency;};
        tips.SetToolTip(reset,"恢复到 "+PetPrefs.DefaultChatTransparency+"% 透明度");
        bar.Controls.Add(reset,2,0);
        var done=new PetDialogButton {Text="完成",Tone=PetButtonTone.Primary,MinimumSize=Size.Empty,
            Dock=DockStyle.Fill,Margin=new Padding(2,1,0,1),Font=smallFont};
        done.Click+=delegate {CloseTransparency();};
        bar.Controls.Add(done,3,0);
        return bar;
    }
    internal void EditTransparency()
    {
        footer.Hide();
        transparencyBar.Show();
        transparencyBar.BringToFront();
        transparency.Focus();
    }
    private void CommitTransparency()
    {
        saveTransparency.Stop();
        if(!transparencyPending)return;
        preferences.ChatTransparency=transparency.Value;
        transparencyPending=!preferences.Save();
        if(transparencyPending && Visible && !Disposing)
            tips.Show("本次调整已生效，保存到磁盘时失败。",transparencyValue,3000);
    }
    private void CloseTransparency()
    {
        CommitTransparency();
        transparencyBar.Hide();
        footer.Show();
        if(Visible)draft.Focus();
    }
    // Keep the small outer margin resizable while the rest of the window is custom chrome.
    private sealed class FrameLayout:TableLayoutPanel
    {
        internal FrameLayout()
        {
            DoubleBuffered=true;
            SetStyle(ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if(Width<4 || Height<4)return;
            uint dpi=IsHandleCreated?GetDpiForWindow(Handle):0;
            float scale=(dpi==0?e.Graphics.DpiX:dpi)/96f;
            float inset=1.5f*scale;
            float radius=(float)Math.Round(FrameRadius*scale);
            // The window region clips the outside of this ring. Its fractional
            // edge pixels are drawn by RoundChatChrome in the same rim color.
            var cutout=new RectangleF(inset,inset,Width-2*inset,Height-2*inset);
            var owner=FindForm() as PetConversationForm;
            if(owner!=null && owner.PixelSkin){
                using(var frame=PixelCallArt.Frame(RectangleF.Inflate(cutout,-2*scale,-2*scale),3*scale))
                using(var pen=new Pen(Color.FromArgb(205,PixelCallArt.Mint),2*scale))e.Graphics.DrawPath(pen,frame);
                return;
            }
            using(var ring=new GraphicsPath(FillMode.Alternate))
            using(var inner=Rounded(cutout,radius-inset))
            using(var brush=new SolidBrush(FrameRim)){
                ring.AddRectangle(new Rectangle(-1,-1,Width+2,Height+2));
                ring.AddPath(inner,false);
                var graphics=e.Graphics;
                var state=graphics.Save();
                graphics.SmoothingMode=SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode=PixelOffsetMode.Half;
                graphics.FillPath(brush,ring);
                graphics.Restore(state);
            }
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x84 && ResizeEdge(this,m.LParam)!=0) {m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
    }
    private static int ResizeEdge(Control control,IntPtr packed)
    {
        long value=packed.ToInt64();
        Point p=control.PointToClient(new Point((short)(value&65535),(short)((value>>16)&65535)));
        const int edge=6;
        bool left=p.X<edge,right=p.X>=control.Width-edge,top=p.Y<edge,bottom=p.Y>=control.Height-edge;
        if(top) return left?13:right?14:12;
        if(bottom) return left?16:right?17:15;
        return left?10:right?11:0;
    }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if(m.Msg==0x47 || m.Msg==0x2e0) SyncChrome(); // position, size, or monitor DPI changed
        if(m.Msg==0x2e0){
            if(layout!=null)layout.Invalidate();
            QueueHistoryLayout();
        }
        if(m.Msg==0x84 && m.Result==new IntPtr(1) && WindowState==FormWindowState.Normal) {
            int edge=ResizeEdge(this,m.LParam);
            if(edge!=0)m.Result=new IntPtr(edge);
        }
    }
    private Button MakeButton(string text,Glyph glyph,Action action)
    {
        var button=new GlassButton(glyph){Text=text,AccessibleName=text,Dock=DockStyle.Fill,Margin=Padding.Empty,Font=uiFont};
        button.Click+=delegate {action();};
        return button;
    }
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr h,string sub,string list);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    private void DragTitle(object sender,MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left)return;
        ReleaseCapture(); SendMessage(Handle,0xa1,new IntPtr(2),IntPtr.Zero);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key)
    {
        if(key==Keys.Escape && !draft.Composing && !options.Visible) {
            if(transparencyBar.Visible)CloseTransparency();else Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
    private static GraphicsPath Rounded(RectangleF r,float radius)
    {
        var p=new GraphicsPath();
        if(r.Width<=1 || r.Height<=1) {p.AddRectangle(r);return p;}
        float diameter=Math.Min(Math.Min(r.Width,r.Height),2*radius);
        p.AddArc(r.X,r.Y,diameter,diameter,180,90);p.AddArc(r.Right-diameter,r.Y,diameter,diameter,270,90);
        p.AddArc(r.Right-diameter,r.Bottom-diameter,diameter,diameter,0,90);p.AddArc(r.X,r.Bottom-diameter,diameter,diameter,90,90);p.CloseFigure();
        return p;
    }
    private void SyncChrome()
    {
        if(syncingChrome || !IsHandleCreated || Disposing || IsDisposed) return;
        syncingChrome=true;
        try {
            if(chrome==null) chrome=new RoundChatChrome();
            chrome.Sync(this,(int)Math.Round(FrameRadius*DeviceScale()),FrameRim,(byte)(Opacity*255));
        } finally {syncingChrome=false;}
    }
    private float DeviceScale()
    {
        if(IsHandleCreated) {
            uint dpi=GetDpiForWindow(Handle);
            if(dpi>0) return dpi/96f;
        }
        using(var g=CreateGraphics()) return g.DpiX/96f;
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        if(chrome!=null) {chrome.Dispose();chrome=null;}
        base.OnHandleDestroyed(e);
    }

    private enum Glyph {More,Close,Eye,Send,Moon}
    internal static void DrawSendGlyph(Graphics g,bool pixel,Pen pen,float cx,float cy,float s){
        if(pixel)PixelCallArt.MailGlyph(g,new RectangleF(cx-8*s,cy-6*s,16*s,12*s),pen.Color);
        else{
            g.DrawLine(pen,cx,cy+5*s,cx,cy-5*s);
            g.DrawLines(pen,new[]{new PointF(cx-4*s,cy-s),new PointF(cx,cy-5*s),new PointF(cx+4*s,cy-s)});
        }
    }
    private sealed class GlassButton:Button
    {
        private readonly Glyph symbol;
        private bool over,pressed;
        internal bool Selected;
        internal GlassButton(Glyph glyph)
        {
            symbol=glyph;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            BackColor=Night;UseVisualStyleBackColor=false;Cursor=Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e){over=true;base.OnMouseEnter(e);Invalidate();}
        protected override void OnMouseLeave(EventArgs e){over=pressed=false;base.OnMouseLeave(e);Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){pressed=true;base.OnMouseDown(e);Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){pressed=false;base.OnMouseUp(e);Invalidate();}
        protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<2 || Height<2)return;
            var g=e.Graphics;
            float s=g.DpiX/96f, h=Math.Min(Height-2,30*s),y=(Height-h)/2;
            bool icon=symbol==Glyph.More||symbol==Glyph.Close||symbol==Glyph.Moon;
            g.Clear(Parent==null?Night:Parent.BackColor);
            float w=icon?Math.Min(Width-2,h):Width-2;
            var rect=new RectangleF((Width-w)/2,y,w,h);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool accent=Enabled && (symbol==Glyph.Send || Selected);
            Color color=!Enabled?Muted:accent?Night:Ink;
            Color bg=accent?(pressed?Color.FromArgb(181,157,217):over?Color.FromArgb(234,220,255):Iris):
                pressed?PetDialogTheme.Selected:over?PetDialogTheme.Hover:icon?PetDialogTheme.Rail:symbol==Glyph.Send?PetDialogTheme.Hover:Color.Transparent;
            if(symbol==Glyph.More){color=Iris;bg=Selected||pressed?PetDialogTheme.Selected:over?PetDialogTheme.Hover:PetDialogTheme.Surface;}
            var host=FindForm() as PetConversationForm;bool pixel=host!=null && host.PixelSkin;
            using(var shape=pixel?PixelCallArt.Frame(rect,2*s):Rounded(rect,symbol==Glyph.More?9*s:h/2)) {
                if(bg.A>0)using(var brush=new SolidBrush(bg))g.FillPath(brush,shape);
                if(Focused&&ShowFocusCues)using(var focus=new Pen(accent && symbol!=Glyph.More?Night:Iris,1))g.DrawPath(focus,shape);
            }
            float cx=icon?Width/2f:rect.Left+13*s,cy=Height/2f;
            using(var pen=new Pen(color,1.55f*s))
            using(var solid=new SolidBrush(color))
            {
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                if(symbol==Glyph.More) {
                    for(int k=-1;k<=1;k++)g.FillEllipse(solid,cx+(k*5-1.5f)*s,cy-1.5f*s,3*s,3*s);
                } else if(symbol==Glyph.Close) {
                    g.DrawLine(pen,cx-4.5f*s,cy-4.5f*s,cx+4.5f*s,cy+4.5f*s);
                    g.DrawLine(pen,cx+4.5f*s,cy-4.5f*s,cx-4.5f*s,cy+4.5f*s);
                } else if(symbol==Glyph.Moon) {
                    using(var crescent=new GraphicsPath()){
                        crescent.AddBezier(cx+2*s,cy-6*s,cx-8*s,cy-5*s,cx-7*s,cy+7*s,cx+1*s,cy+6*s);
                        crescent.AddBezier(cx+1*s,cy+6*s,cx+4*s,cy+6*s,cx+6*s,cy+4*s,cx+7*s,cy+2*s);
                        crescent.AddBezier(cx+7*s,cy+2*s,cx,cy+4*s,cx-2*s,cy-2*s,cx+2*s,cy-6*s);
                        g.DrawPath(pen,crescent);
                    }
                } else if(symbol==Glyph.Eye) {
                    using(var eye=new GraphicsPath()) {
                        eye.AddBezier(cx-7*s,cy,cx-2*s,cy-6*s,cx+2*s,cy-6*s,cx+7*s,cy);
                        eye.AddBezier(cx+7*s,cy,cx+2*s,cy+6*s,cx-2*s,cy+6*s,cx-7*s,cy);g.DrawPath(pen,eye);
                    }
                    g.FillEllipse(solid,cx-2*s,cy-2*s,4*s,4*s);
                } else {
                    DrawSendGlyph(g,pixel,pen,cx,cy,s);
                }
            }
            if(!icon) {
                int left=(int)Math.Round(24*s);
                TextRenderer.DrawText(g,Text,Font,new Rectangle(left,0,Math.Max(0,Width-left-3),Height),
                    color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            }
        }
    }
    internal sealed class Portrait:Control
    {
        private readonly Image face;
        private Bitmap avatar;
        internal Portrait()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            BackColor=Color.Transparent;
            using(Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("PetAtlas.png"))
                if(stream!=null)using(var atlas=new Bitmap(stream))
                    face=atlas.Clone(new Rectangle(154,72,338,338),System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            int diameter=Math.Min(Width,Height)-2;
            if(diameter<2) return;
            if(avatar==null || avatar.Width!=diameter) {
                if(avatar!=null) avatar.Dispose();
                avatar=RenderPortrait(diameter);
            }
            e.Graphics.DrawImageUnscaled(avatar,(Width-diameter)/2,(Height-diameter)/2);
        }
        private Bitmap RenderPortrait(int diameter)
        {
            // GDI+ clips images on a pixel boundary. Downsample the circular crop
            // once at its actual display size, including its narrow painted rim.
            const int samples=4;
            var format=System.Drawing.Imaging.PixelFormat.Format32bppPArgb;
            using(var hi=new Bitmap(diameter*samples,diameter*samples,format)) {
                using(var g=Graphics.FromImage(hi)) {
                    g.ScaleTransform(samples,samples);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    float stroke=Math.Max(.8f,diameter/48f);
                    var rect=new RectangleF(stroke/2,stroke/2,diameter-stroke,diameter-stroke);
                    using(var circle=new GraphicsPath())
                    using(var bg=new LinearGradientBrush(rect,Color.FromArgb(91,112,132),Color.FromArgb(50,66,81),45f))
                    using(var border=new Pen(Color.FromArgb(161,177,194),stroke)) {
                        circle.AddEllipse(rect);g.FillPath(bg,circle);
                        if(face!=null) {
                            var saved=g.Save();g.SetClip(circle);
                            g.DrawImage(face,rect);g.Restore(saved);
                        }
                        g.DrawPath(border,circle);
                    }
                }
                var result=new Bitmap(diameter,diameter,format);
                using(var g=Graphics.FromImage(result)) {
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(hi,new Rectangle(0,0,diameter,diameter),0,0,hi.Width,hi.Height,GraphicsUnit.Pixel);
                }
                return result;
            }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) {
                if(avatar!=null) avatar.Dispose();
                if(face!=null) face.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    private void OnDraftKey(object sender, KeyEventArgs e)
    {
        if (draft.Composing || e.KeyCode != Keys.Enter || e.Modifiers != Keys.None) return;
        e.Handled = true;
        e.SuppressKeyPress = true;
        SubmitDraft();
    }

    private void SubmitDraft()
    {
        if (busy || draft.Composing || Submitted == null || String.IsNullOrWhiteSpace(draft.Text)) return;
        string value = draft.Text;
        draft.Clear();
        Submitted(value);
    }

    private void RefreshButtons()
    {
        // Reading RichTextBox.Text streams the document and can commit an active
        // conversion. Query only its length while the IME is editing the draft.
        send.Enabled = !busy && draft.TextLength != 0;
        look.Enabled = regionActive || !busy;
    }

    internal void SetRegion(bool active)
    {
        regionActive=active;look.Text=active?"清除选区":"看一眼";look.AccessibleName=look.Text;
        tips.SetToolTip(look,active?"清除临时图片，返回普通聊天":"手动看一眼已允许的工作窗口");RefreshButtons();
    }
    private void ShowFeedbackAt(object sender,MouseEventArgs args)
    {
        if(args.Button!=MouseButtons.Right)return;
        int index=transcript.GetCharIndexFromPosition(args.Location);
        var line=history.FindLast(x=>x.Start<=index);
        if(line==null || !line.Initiative)return;
        var menu=new ContextMenuStrip();var style=new PetMoreMenuStyle();style.Attach(menu);
        foreach(string key in new[]{"这句很像她","这个话题少提","现在别打扰"}){
            string value=key;menu.Items.Add(value,null,delegate{if(InitiativeFeedback!=null)InitiativeFeedback(line.Text,line.ScreenDerived,value);});
        }
        style.Begin(menu,Screen.FromControl(transcript).WorkingArea);
        menu.Closed+=delegate{BeginInvoke(new Action(delegate{menu.Dispose();style.Dispose();}));};menu.Show(transcript,args.Location);
    }

    private bool Dispatch(Action work)
    {
        if (Disposing || IsDisposed) return true;
        if (Thread.CurrentThread.ManagedThreadId == uiThread) return false;
        ui.Post(delegate { if (!Disposing && !IsDisposed) work(); }, null);
        return true;
    }

    internal void Status(string text)
    {
        if (Dispatch(delegate { Status(text); })) return;
        string full=text??String.Empty;
        string[] parts=full.Split(new[]{'·'},StringSplitOptions.RemoveEmptyEntries);
        string connection=parts.Length>=2?parts[1].Trim():full;
        state.Text=(moon.Selected?"安静中  ·  ":"")+connection;
        usage.Text=parts.Length>=2?(full.Contains("本地推理")?"本地推理":parts[0].Trim()):"Shift+Enter 换行";
        tips.SetToolTip(usage,(full.Contains("本地推理")?"本机处理，无 API 费用。":usage.Text+"。手动请求按厂商用量单独计费。")+"Enter 发送，Shift+Enter 换行。");
        state.AccessibleDescription=full;
        tips.SetToolTip(state,full+(full.Contains("本地推理")?"\n聊天、主动发言和获准的截图由本机模型处理。":"\n自动调用没有每日金额上限。能核价的 DeepSeek 用量显示人民币估算，其他请求单列，实际费用以厂商账单为准。"));
    }
    internal void SetQuiet(bool muted)
    {
        moon.Selected=muted;moon.AccessibleName=muted?"恢复主动发言":"安静一下";
        moon.AccessibleDescription=muted?"安静模式已开启":"主动发言已开启";
        tips.SetToolTip(moon,muted?"安静中 · 点击恢复主动发言":"安静一下 · 暂停主动发言和主动看屏");
        moon.Invalidate();
    }

    internal void Busy(bool value)
    {
        if (Dispatch(delegate { Busy(value); })) return;
        busy = value;
        RefreshButtons();
    }

    private void AppendLine(ChatLine line)
    {
        line.Start=transcript.TextLength;
        transcript.SelectionStart = line.Start;
        transcript.SelectionLength = 0;
        bool user=line.Name=="你",system=line.Name=="系统";
        transcript.SelectionAlignment=user?HorizontalAlignment.Right:HorizontalAlignment.Left;
        transcript.SelectionIndent=0;transcript.SelectionRightIndent=0;
        transcript.SelectionColor = system?Muted:user?Ice:Iris;
        AppendWithFonts(line.Name,nameFont,chineseNameFont);
        transcript.SelectionAlignment=HorizontalAlignment.Left;
        transcript.SelectionColor = system?Muted:Ink;
        AppendWithFonts(line.Text,bodyFont,chineseBodyFont);
        using(var g=transcript.CreateGraphics()) ArrangeLine(line,g,DeviceScale());
    }

    private void ArrangeLine(ChatLine line,Graphics g,float scale)
    {
        float available=transcript.ClientSize.Width/(scale*transcript.ZoomFactor);
        if(available<40)return;
        bool system=line.Name=="系统",user=line.Name=="你";
        float inset=system?3:12;
        float max=system?available-5:Math.Min(available-12,Math.Max(105,available*.86f));
        float content=0;
        if(!system)foreach(string part in line.Text.Split('\n')){
            if(part.Length>180){content=max;break;}
            var flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.ExpandTabs;
            content=Math.Max(content,TextRenderer.MeasureText(g,part,chineseBodyFont,Size.Empty,flags).Width/scale);
            if(content+2*inset>=max)break;
        }
        line.Width=system?max:Math.Min(max,Math.Max(39,content+2*inset+5));
        line.Left=user?available-2-line.Width:2;
        var format=new ParagraphSpacing{Size=188,Mask=3|0x40|0x80|0x100,
            StartIndent=(int)Math.Round((line.Left+inset)*15),
            RightIndent=(int)Math.Round(Math.Max(0,available-line.Left-line.Width+inset-3)*15),
            LineRule=4,LineSpacing=270,SpaceBefore=line.Start==0?15:225,SpaceAfter=105};
        transcript.Select(line.Start,line.Name.Length);
        SetParagraphFormat(transcript.Handle,0x447,IntPtr.Zero,ref format);
        format.LineSpacing=BodyLineHeight*15;format.SpaceBefore=0;format.SpaceAfter=0;
        transcript.Select(line.Start+line.Name.Length+1,line.Text.Length);
        SetParagraphFormat(transcript.Handle,0x447,IntPtr.Zero,ref format);
    }

    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    private static extern IntPtr ScrollPosition(IntPtr hwnd,int message,IntPtr unused,ref Point point);
    private void QueueHistoryLayout()
    {
        if(reflowQueued || history.Count==0 || !transcript.IsHandleCreated || Disposing || IsDisposed)return;
        reflowQueued=true;
        transcript.BeginInvoke((Action)delegate {
            reflowQueued=false;
            if(transcript.IsDisposed || !transcript.IsHandleCreated || history.Count==0)return;
            int start=transcript.SelectionStart,length=transcript.SelectionLength;
            var scroll=new Point();
            ScrollPosition(transcript.Handle,0x4dd,IntPtr.Zero,ref scroll);
            arrangingHistory=true;
            try{
                using(var g=transcript.CreateGraphics()){
                    float scale=DeviceScale();
                    foreach(var line in history)ArrangeLine(line,g,scale);
                }
                transcript.Select(start,length);
                ScrollPosition(transcript.Handle,0x4de,IntPtr.Zero,ref scroll);
            }finally{arrangingHistory=false;transcript.Invalidate();}
        });
    }

    private void PaintSpeechShapes(Graphics g)
    {
        if(arrangingHistory || history.Count==0 || !transcript.IsHandleCreated)return;
        float scale=DeviceScale()*transcript.ZoomFactor;
        var saved=g.Save();
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        // Two light washes over the native text surface preserve the Windows selection highlight.
        using(var petWash=new SolidBrush(Color.FromArgb(34,129,144,180)))
        using(var userWash=new SolidBrush(Color.FromArgb(35,160,121,181))){
            foreach(var line in history){
                if(line.Name=="系统" || line.Width<=0)continue;
                int body=line.Start+line.Name.Length+1;
                float top=transcript.GetPositionFromCharIndex(body).Y/scale-4;
                float end=transcript.GetPositionFromCharIndex(body+line.Text.Length).Y/scale;
                float bottom=end+BodyLineHeight+4;
                if(bottom+5<0 || top>transcript.ClientSize.Height/scale || bottom<=top)continue;
                bool user=line.Name=="你";
                var rect=new RectangleF(line.Left,top,line.Width,bottom-top);
                using(var shape=PixelSkin?PixelCallArt.Frame(rect,2):WorkBubble.Shell(rect,user?rect.Right-19:rect.Left+19,false,13,5,4)){
                    g.FillPath(user?userWash:petWash,shape);
                    if(PixelSkin)using(var edge=new Pen(Color.FromArgb(132,user?PixelCallArt.Violet:PixelCallArt.Mint),2))g.DrawPath(edge,shape);
                }
            }
        }
        g.Restore(saved);
    }

    private void AppendWithFonts(string text,Font primary,Font chinese)
    {
        int offset=transcript.TextLength;
        transcript.SelectionFont=primary;
        transcript.AppendText(text+"\n");
        ElymsTypography.EachRun(text,delegate(int start,int length,bool han) {
            transcript.Select(offset+start,length);
            transcript.SelectionFont=han?chinese:primary;
        });
        transcript.Select(transcript.TextLength,0);
    }

    internal void AddLine(string senderName,string text){AddMessage(senderName,text,false,false);}
    internal void AddInitiative(string text,bool screen){AddMessage("曳尔沐",text,true,screen);}
    private void AddMessage(string senderName, string text,bool initiative,bool screen)
    {
        if (Dispatch(delegate { AddMessage(senderName, text,initiative,screen); })) return;
        if (String.IsNullOrWhiteSpace(text)) return;
        var message = new ChatLine {
            Name = String.IsNullOrWhiteSpace(senderName) ? "消息" : senderName.Trim(),Initiative=initiative,ScreenDerived=screen,
            Text = text.Replace("\r\n", "\n").Replace('\r', '\n')
        };
        history.Add(message);
        historyCharacters += message.Characters;
        int trimmed = 0;
        while (history.Count > 1 && historyCharacters > 120000)
        {
            trimmed += history[0].Characters;
            historyCharacters -= history[0].Characters;
            history.RemoveAt(0);
        }
        int start = transcript.SelectionStart, length = transcript.SelectionLength;
        if (trimmed > 0)
        {
            transcript.Select(0,trimmed);
            // MSFTEDIT rejects EM_REPLACESEL on a read-only document.
            transcript.ReadOnly=false;
            try{transcript.SelectedText=String.Empty;}finally{transcript.ReadOnly=true;}
            for(int i=0;i<history.Count-1;i++)history[i].Start-=trimmed;
            if(history.Count>1)
                using(var g=transcript.CreateGraphics())ArrangeLine(history[0],g,DeviceScale());
        }
        AppendLine(message);
        if (length > 0)
        {
            int a = Math.Min(transcript.TextLength, Math.Max(0, start - trimmed));
            int b = Math.Min(transcript.TextLength, Math.Max(a, start + length - trimmed));
            transcript.Select(a, b - a);
        }
        else
        {
            transcript.Select(transcript.TextLength, 0);
            transcript.ScrollToCaret();
        }
        transcript.Invalidate();
    }

    internal void Reveal(Rectangle anchor)
    {
        if (Dispatch(delegate { Reveal(anchor); })) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        if (!anchor.IsEmpty) DockToPet(anchor);
        else if (!Visible) CenterToScreen();
        if (!Visible) Show();
        // Explorer or a launcher can start the tray process with SW_HIDE. In that
        // case the shell can override the first ShowWindow despite Form.Visible.
        if (!IsWindowVisible(Handle)) ShowWindow(Handle,5);
        SyncChrome();
        // Font and non-client metrics can change on the first show on a different monitor.
        if (!anchor.IsEmpty) DockToPet(anchor);
        BringToFront();
        Point center = PointToScreen(new Point(ClientSize.Width / 2, ClientSize.Height / 2));
        // A normal window can have input focus yet remain wholly behind a topmost
        // editor. Match that band only until the user leaves this explicitly opened chat.
        if (TargetWindow.CoveredByTopmost(Handle,center))
        {
            raisedForOpening = true;
            TopMost = true;
        }
        BringToFront();
        Activate();
        draft.Focus();
    }

    internal void Follow(Rectangle anchor)
    {
        if (!Visible || anchor.IsEmpty || WindowState != FormWindowState.Normal) return;
        if (anchor != lastAnchor || Size != lastSize) DockToPet(anchor);
    }

    private void DockToPet(Rectangle anchor)
    {
        if (WindowState != FormWindowState.Normal) return;
        Rectangle area = Screen.FromRectangle(anchor).WorkingArea;
        Rectangle face = PetAnchors.Cheeks(anchor);
        int mouth = (face.Top + face.Bottom) / 2;
        bool atTop = mouth < area.Top + area.Height / 2;
        bool tightTop = atTop && mouth-area.Top < (int)Math.Round(120*DeviceScale());
        int newHeader=tightTop?1:0;
        int newHistory=atTop?2:1;
        int newComposer=atTop?(tightTop?0:1):2;
        if(composeAtTop!=atTop || newHeader!=headingRow) {
            layout.SuspendLayout();
            float headingHeight=layout.RowStyles[headingRow].Height;
            float composerHeight=layout.RowStyles[composerRow].Height;
            headingRow=newHeader; historyRow=newHistory; composerRow=newComposer;
            layout.SetRow(heading,headingRow);layout.SetRow(historyPanel,historyRow);layout.SetRow(inputFrame,composerRow);
            layout.RowStyles[headingRow].SizeType=SizeType.Absolute; layout.RowStyles[headingRow].Height=headingHeight;
            layout.RowStyles[composerRow].SizeType=SizeType.Absolute; layout.RowStyles[composerRow].Height=composerHeight;
            layout.RowStyles[historyRow].SizeType=SizeType.Percent; layout.RowStyles[historyRow].Height=100;
            layout.ResumeLayout(true);composeAtTop=atTop;
        }
        int gap = Math.Max(2, Font.Height / 7);
        bool leftSide = PetAnchors.PlaceOnLeft(area, face, Width, gap);
        int x = leftSide ? face.Left - gap - Width : face.Right + gap;
        int draftOffset = Visible ? draft.PointToScreen(new Point(0, draft.ClientSize.Height / 2)).Y - Top :
            (atTop ? Font.Height * 5 : Height - Font.Height * 4);
        int y = mouth - draftOffset;
        if (Math.Max(face.Left - area.Left, area.Right - face.Right) < Width / 2) {
            // On a narrow portrait display keep the face clear by docking above or below it.
            x = (face.Left + face.Right - Width) / 2;
            y = atTop ? mouth + gap : mouth - Height - gap;
        }
        Location = new Point(PetAnchors.Fit(x, area.Left, area.Right - Width),
                             PetAnchors.Fit(y, area.Top, area.Bottom - Height));
        lastAnchor = anchor;
        lastSize = Size;
    }

    private void RestoreWindowOrder()
    {
        if (!raisedForOpening) return;
        raisedForOpening = false;
        TopMost = false;
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        RestoreWindowOrder();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SyncChrome();
        if (!Visible) {
            if(transparencyBar!=null)CloseTransparency();
            RestoreWindowOrder();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !Disposing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing && !IsDisposed)CommitTransparency();
        base.Dispose(disposing);
        if (disposing)
        {
            saveTransparency.Dispose();tips.Dispose(); options.Dispose(); smallFont.Dispose();
            history.Clear();
            bodyFont.Dispose();
            nameFont.Dispose();
            chineseBodyFont.Dispose();
            chineseNameFont.Dispose();
            titleFont.Dispose();
            uiFont.Dispose();
            if(windowIcon!=null)windowIcon.Dispose();
        }
    }
}
