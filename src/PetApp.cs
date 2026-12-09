using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("曳尔沐 · 数海桌宠")]
[assembly: AssemblyDescription("可拖动的曳尔沐桌宠、工作陪伴与窗口识图")]
[assembly: AssemblyProduct("Elyms Frame")]
[assembly: AssemblyVersion("5.18.0.0")]

internal static class PetApp
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length==1 && args[0]=="--mcp-stdio")return PetSkillsServer.Run();
        if(args.Length==1 && args[0]=="--use-local-model"){try{CompanionConfig.ActivateInstalledLocal();return 0;}catch(Exception){return 3;}}
        if(args.Length==1 && args[0]=="--enable-local-look"){
            try{
                if(!CompanionConfig.Load().LocalMode)return 3;
                new WorkWindows().RememberLocalLook(true);return 0;
            }catch(IOException){return 3;}catch(UnauthorizedAccessException){return 3;}
        }
        if(args.Length==2 && args[0]=="--capture-work") return WorkCaptureProcess.Run(args[1]);
        bool setup=args.Length==1 && args[0]=="--setup";
        bool openChat=args.Length==1 && args[0]=="--chat";
        bool openWeixin=args.Length==1 && args[0]=="--weixin";
        if(setup || openChat || openWeixin) {
            try { using(EventWaitHandle signal=EventWaitHandle.OpenExisting(setup?@"Local\ElymsFrame.Setup.v3":openWeixin?@"Local\ElymsFrame.Weixin.v1":@"Local\ElymsFrame.Chat.v3")) signal.Set(); return 0; }
            catch(WaitHandleCannotBeOpenedException) { }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==1 && args[0]=="--work-window-fixture") return WorkChecks.RunFixture();
        if(args.Length==2 && args[0]=="--work-checks") return WorkChecks.Run(args[1]);
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PetAtlas.png"))
        using (Bitmap atlas = new Bitmap(stream))
        {
            Image[] sprites = new Image[5];
            try
            {
                // The four drawings share an eye-line and foot-line within 627px atlas cells.
                for (int i = 0; i < 4; i++)
                {
                    Rectangle crop = new Rectangle((i % 2) * 627 + 80, (i / 2) * 627, 455, 622);
                    sprites[i] = atlas.Clone(crop, PixelFormat.Format32bppPArgb);
                }
                using(Stream streamLift=Assembly.GetExecutingAssembly().GetManifestResourceStream("PetLift.png"))
                using(Bitmap lift=new Bitmap(streamLift))
                    sprites[4]=lift.Clone(new Rectangle(40,3,1054,1208),PixelFormat.Format32bppPArgb);
                if (args.Length == 2 && args[0] == "--render")
                {
                    PetPreview.Save(sprites, args[1]);
                    return 0;
                }
                if (args.Length == 2 && args[0] == "--self-test") return PetChecks.Run(sprites, args[1]);
                if (!setup && !openChat && !openWeixin && args.Length != 0 && !(args.Length == 2 && args[0] == "--verification-log")) return 2;
                bool first;
                using (Mutex gate = new Mutex(true, @"Local\ElymsFrame.15be8d24", out first))
                {
                    if (!first) {
                        if(args.Length==0) {
                            try {using(EventWaitHandle show=EventWaitHandle.OpenExisting(@"Local\ElymsFrame.Chat.v3")) show.Set();}
                            catch(WaitHandleCannotBeOpenedException) { }
                        }
                        return 0;
                    }
                    try
                    {
                        using (PetContext context = new PetContext(sprites, args.Length == 2 ? args[1] : null,setup,openChat))
                        {
                            if(openWeixin)context.OpenWeixin();
                            Application.Run(context);
                        }
                    }
                    finally { gate.ReleaseMutex(); }
                }
            }
            finally { foreach (Image sprite in sprites) if (sprite != null) sprite.Dispose(); }
        }
        return 0;
    }
}

internal sealed class PetContext : ApplicationContext
{
    private const int MotionInterval = 16, RestInterval = 52, WorldInterval = 105;
    private readonly LayerWindow[] edges = new LayerWindow[4];
    private readonly LayerWindow[] patterns = new LayerWindow[2];
    private readonly LayerWindow pet = new LayerWindow("Elyms pet");
    private readonly PetPrefs settings = PetPrefs.Load();
    private readonly WorkWindows apps;
    private readonly CompanionCoach coach;
    private readonly PetActions actions=new PetActions();
    private readonly PetWalk walk=new PetWalk(new Random());
    private readonly PetEdgeTravel edgeTravel=new PetEdgeTravel();
    private Rectangle monitorBounds;
    private readonly PetWalkArt walkingArt;
    private bool wasWalking, bubbleDark;
    private readonly EventWaitHandle setupSignal,chatSignal,weixinSignal;
    internal void OpenWeixin(){weixinSignal.Set();}
    private readonly Image[] master;
    private readonly Image[] scaled;
    private readonly string logPath;
    private readonly PetPopupMenu menu;
    private readonly PetShortcutCatalog quickCatalog;
    private PetShortcutEditor quickEditor;
    private readonly PetQuickActions shortcuts;
    private readonly FonsToast fonsToast;
    private PetWardrobeWindow wardrobe;
    private readonly ChristmasDesktop christmas;
    private DateGesture? dateGesture;
    private long dateGestureStarted;
    private bool playingCall;
    private long callAge=-1;
    private readonly NotifyIcon tray;
    private readonly Icon icon;
    private readonly PetFrameTimer timer = new PetFrameTimer();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly PetDeskInput deskInput;
    private readonly PetDeskArt deskArt=new PetDeskArt();
    private bool wasDesk;
    private bool menuOpen, dark, wasNear, verified;
    private IntPtr lastTarget;
    private Rectangle lastBounds;
    private Rectangle lastPetRect;
    private Rectangle companionAnchor;
    private Point? dragPosition;
    private long dragSample,liftedAt;
    private int landingFrame=7;
    private int landingElapsed,previousMode=-1,blendElapsed,blendDuration;
    private long lastLandingDraw,lastBlendDraw;
    private bool retargetPose,wasLanding,wasHeld,directEntry;
    private int previousAction=-1,previousActionTime,retractingAction=-1;
    private Bitmap previousScene,blendFrom,blendVia;
    private Bitmap motionSample,olderMotionSample;
    private long presentedAt,motionSampleAt,olderMotionAt;
    private byte[] exitVelocity;
    private int velocityInterval;
    private byte[] blendMap,gameEntryMap;
    private float pullVelocity;
    private IntPtr displayHost;
    private Rectangle desktopBounds,workBounds;
    private int? previewSizePercent;
    private float desktopScale=1;
    private Size spriteSize;
    private float lastScale;
    private int lastStrength = -1, greeting;
    private long lastStackCheck, lastGreeting = -30000;
    private long activeMilliseconds, lastActiveTick;
    private long nextWorldTick,lastPoseBeat=-1;
    private int verifiedFrames;
    private string lastReport;

    internal PetContext(Image[] images, string log,bool setup,bool openChat)
        : this(images,log,setup,openChat,new WorkWindows(),null,@"Local\ElymsFrame") {}

    internal PetContext(Image[] images,string log,bool setup,bool openChat,WorkWindows windows,CompanionCoach companion,string channel)
    {
        deskInput=new PetDeskInput(clock);
        setupSignal=new EventWaitHandle(false,EventResetMode.AutoReset,channel+".Setup.v3");
        weixinSignal=new EventWaitHandle(false,EventResetMode.AutoReset,channel+".Weixin.v1");
        chatSignal=new EventWaitHandle(false,EventResetMode.AutoReset,channel+".Chat.v3");
        master = images;
        walkingArt = new PetWalkArt((Bitmap)images[0]);
        scaled = new Image[images.Length];
        logPath = log;
        apps=windows;
        coach=companion??new CompanionCoach(apps);
        christmas=new ChristmasDesktop(pet.NativeHandle,coach.WardrobeLedger,()=>clock.ElapsedMilliseconds,
            (color,day)=>ChristmasArt.Photo(master,actions,day,color),coach.ChristmasThought,coach.ChristmasError);
        coach.ChristmasState=()=>christmas.Scene.Performing?christmas.Scene.Description:"";
        coach.PlayDateGesture=StartDateGesture;
        coach.CalendarReady=()=>!settings.Paused && settings.ShowPet && !dateGesture.HasValue && !pet.PointerHeld && !menuOpen && !shortcuts.Open && !christmas.Scene.Performing && !edgeTravel.Away;
        coach.OpenDateBundle=OpenDateBundle;
        coach.ChristmasInvitation=day=>coach.LocalComments && !settings.Paused && settings.ShowPet && !pet.PointerHeld && !shortcuts.Open && !menuOpen &&
            christmas.Scene.Stage==ChristmasStage.Off && christmas.Invite(day);
        fonsToast=new FonsToast(pet.NativeHandle);
        coach.FonsEarned+=ShowFonsReward;
        coach.ShopRequested+=OpenShop;
        coach.IncomingCall+=AutoPlayCall;
        coach.WardrobeLedger.WardrobeChanged+=ApplyWardrobe;
        menu=coach.MoreMenu;
        var ui=SynchronizationContext.Current??new WindowsFormsSynchronizationContext();
        shortcuts=new PetQuickActions(pet.NativeHandle,delegate(PetShortcutItem item,Point at){
            ui.Post(delegate(object unused){
                if(pet.NativeHandle==IntPtr.Zero)return;
                if(item.Kind==PetShortcut.Command){if(item.Menu.Enabled)item.Menu.PerformClick();}
                else RunShortcut(item.Kind,at);
            },null);
        });
        coach.ChatOpened+=delegate {shortcuts.Close();if(!settings.KeyMouseSync)actions.React(PetActions.AnswerPhone,clock.ElapsedMilliseconds);};
        coach.GestureRequested+=delegate(int id) {actions.React(id,clock.ElapsedMilliseconds);};
        ApplyWardrobe();
        pet.SetInteractive(settings.DragEnabled);
        pet.DragMoved += delegate(Point proposed) {
            shortcuts.Close();
            dateGesture=null;
            if(christmas.Scene.Performing)christmas.Scene.Hide(clock.ElapsedMilliseconds);
            if(lastPetRect.IsEmpty) return;
            long time=clock.ElapsedMilliseconds;
            edgeTravel.Reset();
            actions.Interrupt(time);
            Screen display=DragDisplay(proposed);
            UseDisplay(display);
            Point next=Confine(proposed,PlacementArea(desktopBounds,lastPetRect.Size),lastPetRect.Size);
            Point before=dragPosition??lastPetRect.Location;
            double dt=dragPosition.HasValue?Clamp(time-dragSample,8,120):40;
            float sample=(float)Clamp((next.X-before.X)*1000.0/dt/Math.Max(0.5,desktopScale),-720,720);
            pullVelocity=dragPosition.HasValue?0.45f*pullVelocity+0.55f*sample:sample;
            dragPosition=next;
            dragSample=time; landingFrame=7;
            if(previousScene!=null && previousScene.Size==lastPetRect.Size &&
               (next.Y+lastPetRect.Height>desktopBounds.Bottom || lastPetRect.Bottom>desktopBounds.Bottom))
                PutPetFrame(previousScene,next,255,desktopBounds.Bottom-next.Y);
            else pet.Move(next.X,next.Y);
            coach.Draw(displayHost,workBounds,new Rectangle(next,lastPetRect.Size),desktopScale,dark);
        };
        pet.DragFinished += delegate(Point proposed) {
            if(!lastPetRect.IsEmpty) {
                Screen display=DragDisplay(proposed);
                UseDisplay(display);
                Point placed=Confine(proposed,PlacementArea(desktopBounds,lastPetRect.Size),lastPetRect.Size);
                settings.DisplayName=display.DeviceName;
                Pin(placed);
                lastPetRect.Location=placed;
                settings.Roam=false;
                walk.Reset(clock.ElapsedMilliseconds);
                landingFrame=0;
                landingElapsed=0;lastLandingDraw=clock.ElapsedMilliseconds;retargetPose=true;
                coach.Landed(displayHost);
                if(!settings.Save()) tray.ShowBalloonTip(2200,"曳尔沐","本次已固定位置，保存位置到磁盘时失败。",ToolTipIcon.Info);
            }
            dragPosition=null;
        };
        pet.DragCancelled+=delegate {dragPosition=null;pullVelocity=0;};
        pet.Clicked+=delegate {
            if(menu.Visible){menu.Close();return;}
            if(shortcuts.Open){shortcuts.Close();return;}
            if(!settings.ShowPet || settings.Paused || companionAnchor.IsEmpty)return;
            shortcuts.Show(clock.ElapsedMilliseconds);
            coach.ShortcutsOpened(displayHost);
            coach.Draw(displayHost,workBounds,companionAnchor,desktopScale,bubbleDark);
            UpdateShortcuts();
        };
        for (int i = 0; i < edges.Length; i++) edges[i] = new LayerWindow("Elyms edge");
        for (int i = 0; i < patterns.Length; i++) patterns[i] = new LayerWindow("Elyms chat pattern");
        icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray = new NotifyIcon { Text = "曳尔沐 · 数海桌宠", Icon = icon, ContextMenuStrip = menu, Visible = true };
        tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) coach.OpenChat(companionAnchor); };
        AddMenu();
        quickCatalog=new PetShortcutCatalog(menu.Items);
        shortcuts.SetButtons(quickCatalog.Buttons(settings.QuickOrder));
        menu.ApplyMoreStyle();
        menu.Opening += delegate { shortcuts.Close();menuOpen = true; RefreshMenu(menu.Items); };
        menu.Closed += delegate { menuOpen = false; };
        timer.SetInterval(RestInterval);
        timer.Tick += delegate { Tick(); };
        timer.Start();
        if(setup) setupSignal.Set();
        Tick();
        if(openChat) chatSignal.Set();
    }

    private static int Px(double value, float scale) { return (int)Math.Round(value * scale); }
    private static double Clamp(double value, double min, double max) { return Math.Max(min, Math.Min(max, value)); }
    private static Point Confine(Point p,Rectangle bounds,Size size)
    {
        return new Point((int)Clamp(p.X,bounds.X,bounds.Right-size.Width),(int)Clamp(p.Y,bounds.Y,bounds.Bottom-size.Height));
    }
    private void UseDisplay(Screen display)
    {
        monitorBounds=display.Bounds;
        workBounds=display.WorkingArea;
        desktopBounds=Rectangle.FromLTRB(workBounds.Left,workBounds.Top,workBounds.Right,display.Bounds.Bottom);
        desktopScale=LayerWindow.DisplayScale(display.Bounds);
    }
    private static Rectangle PlacementArea(Rectangle screen,Size canvas)
    {
        // Standing boots end at y=166 on the 170 x 190 stage. The idle
        // platform and transparent margin below them may extend past the panel.
        double unit=Math.Min(canvas.Width/170d,canvas.Height/190d);
        int shoeLine=(int)Math.Round((canvas.Height-190*unit)/2+166*unit);
        return Rectangle.FromLTRB(screen.Left,screen.Top,screen.Right,screen.Bottom+canvas.Height-shoeLine);
    }
    private void Pin(Point p)
    {
        settings.TaskbarDock=false;
        var area=PlacementArea(desktopBounds,lastPetRect.Size);
        settings.DockX=(int)Clamp(Math.Round(10000.0*(p.X-area.Left)/Math.Max(1,area.Width-lastPetRect.Width)),0,10000);
        settings.DockY=(int)Clamp(Math.Round(10000.0*(p.Y-area.Top)/Math.Max(1,area.Height-lastPetRect.Height)),0,10000);
    }

    private Screen DragDisplay(Point proposed)
    {
        return Screen.FromPoint(new Point(proposed.X+lastPetRect.Width/2,proposed.Y+lastPetRect.Height/2));
    }

    private Screen PetDisplay(Rectangle initialHost)
    {
        if(dragPosition.HasValue) return DragDisplay(dragPosition.Value);
        if(!lastPetRect.IsEmpty) return Screen.FromRectangle(lastPetRect);
        foreach(Screen display in Screen.AllScreens)
            if(String.Equals(display.DeviceName,settings.DisplayName,StringComparison.OrdinalIgnoreCase)) return display;
        return initialHost.IsEmpty?Screen.FromPoint(Cursor.Position):Screen.FromRectangle(initialHost);
    }

    private void UpdateShortcuts()
    {
        if(shortcuts.Open)shortcuts.Update(workBounds,companionAnchor,desktopScale,coach.ChatBounds,coach.SpeechBounds,
            !coach.LocalComments,coach.RemindersVisible,clock.ElapsedMilliseconds);
        if(fonsToast.Active)fonsToast.Update(clock.ElapsedMilliseconds,desktopScale,workBounds,companionAnchor,
            coach.ChatBounds,coach.SpeechBounds,shortcuts.Open?shortcuts.Bounds:Rectangle.Empty);
    }
    private void ShowFonsReward(long amount){
        if(!settings.Paused && settings.ShowPet)fonsToast.Add(amount,clock.ElapsedMilliseconds);
    }
    private void RunShortcut(PetShortcut item,Point at)
    {
        switch(item) {
            case PetShortcut.Chat: coach.OpenChat(companionAnchor);break;
            case PetShortcut.Quiet: coach.ToggleLocal();UpdateShortcuts();break;
            case PetShortcut.Look: coach.ArmLook();break;
            case PetShortcut.Journal: coach.ShowMemory();break;
            case PetShortcut.Timer: shortcuts.Close();coach.ShowReminders();break;
            case PetShortcut.Wallet: coach.OpenFons();break;
            case PetShortcut.Shop: OpenShop();break;
            case PetShortcut.Edit: EditShortcuts();break;
            case PetShortcut.More:
                menu.ShowFromPet(at,workBounds,lastPetRect,Math.Max(4,Px(8,desktopScale)));
                break;
        }
    }
    private void EditShortcuts()
    {
        if(quickEditor==null || quickEditor.IsDisposed)
            quickEditor=new PetShortcutEditor(quickCatalog,settings.QuickOrder,delegate(string order){
                string prior=settings.QuickOrder;settings.QuickOrder=order;
                if(!settings.Save()){settings.QuickOrder=prior;return false;}
                shortcuts.SetButtons(quickCatalog.Buttons(settings.QuickOrder));return true;
            });
        PetDialogTheme.RevealUtility(quickEditor);
        quickEditor.PixelSkin=shortcuts.PixelSkin;quickEditor.Invalidate(true);
    }
    private void OpenShop(){OpenWardrobe(false);}
    private bool StartDateGesture(DateGesture gesture){
        if(settings.Paused || !settings.ShowPet || pet.PointerHeld)return false;
        long now=clock.ElapsedMilliseconds;
        if(christmas.Scene.Performing)christmas.Scene.Hide(now);
        walk.Stop(now);actions.Interrupt(now);playingCall=false;greeting=0;
        dateGesture=gesture;dateGestureStarted=now;retargetPose=true;return true;
    }
    private void OpenDateBundle(){
        if(!coach.WardrobeLedger.HasChristmas){OpenShop();wardrobe.SelectChristmas();return;}
        if(settings.Paused || !settings.ShowPet){coach.ChristmasError("请先显示桌宠并恢复播放。");return;}
        if(christmas.Start(ChristmasPart.Together,0)){dateGesture=null;walk.Stop(clock.ElapsedMilliseconds);actions.Interrupt(clock.ElapsedMilliseconds);retargetPose=true;}
    }
    private void OpenWardrobe(bool closet){
        if(wardrobe==null || wardrobe.IsDisposed){
            wardrobe=new PetWardrobeWindow(coach.WardrobeLedger,master,PlayCall);
            wardrobe.StopChristmas+=delegate{christmas.Scene.Hide(clock.ElapsedMilliseconds);christmas.Hide();};
            wardrobe.PlayChristmas+=delegate(ChristmasPart part,int color){
                if(settings.Paused || !settings.ShowPet){coach.ChristmasError("请先显示桌宠再播放。");return;}
                bool resume=part==christmas.Scene.Part && christmas.Scene.Stage==ChristmasStage.Parked;
                if(resume?christmas.Scene.Tap(clock.ElapsedMilliseconds):christmas.Start(part,color)){
                    dateGesture=null;
                    wardrobe.Hide();walk.Stop(clock.ElapsedMilliseconds);actions.Interrupt(clock.ElapsedMilliseconds);retargetPose=true;
                }
            };
        }
        wardrobe.SwitchView(closet);PetDialogTheme.RevealUtility(wardrobe);
    }
    private void ApplyWardrobe(){
        var gear=coach.WardrobeLedger.WornGear;
        fonsToast.PixelSkin=shortcuts.PixelSkin=(gear & PetGear.Pixel)!=0;
        if(quickEditor!=null && !quickEditor.IsDisposed){quickEditor.PixelSkin=shortcuts.PixelSkin;quickEditor.Invalidate(true);}
        coach.RefreshSkin();
    }
    private bool AutoPlayCall(){
        if(christmas.Scene.Performing || pet.PointerHeld || edgeTravel.Away || menuOpen || shortcuts.Open || settings.Paused || !settings.ShowPet)return false;
        PlayCall();return playingCall;
    }
    private void PlayCall(){
        if((coach.WardrobeLedger.OwnedGear & PetGear.Call)==0){OpenShop();return;}
        PlayAction(PetActions.AnswerPhone);playingCall=true;
    }
    private void AddMenu()
    {
        ToolStripMenuItem companion=menu.Category(new ToolStripMenuItem("聊天与陪伴"),"\uE8BD","聊天、手记、画像与提醒");
        PetMoreMenuStyle.Section(companion,"聊天");
        companion.DropDownItems.Add("和曳尔沐聊天", null, delegate {coach.OpenChat(companionAnchor);});
        companion.DropDownItems.Add("微信私聊…",null,delegate {coach.ShowWeixin();});
        companion.DropDownItems.Add("微信草稿…",null,delegate {coach.ShowWeixinDrafts();});
        companion.DropDownItems.Add("和曳尔沐打招呼", null, delegate { Greet(); });
        ToolStripMenuItem local=new ToolStripMenuItem("主动说说话",null,delegate {coach.ToggleLocal();});
        local.Tag=(Func<bool>)delegate{return coach.LocalComments;}; companion.DropDownItems.Add(local);
        PetMoreMenuStyle.Section(companion,"手记与提醒");
        companion.DropDownItems.Add("陪伴手记…",null,delegate {coach.ShowMemory();});
        companion.DropDownItems.Add(coach.AgreementsMenu());
        companion.DropDownItems.Add("伊波恩的小金库…",null,delegate {coach.OpenFons();});
        companion.DropDownItems.Add(coach.FeedbackMenu());
        companion.DropDownItems.Add(coach.ProfileMenu());
        companion.DropDownItems.Add(coach.ReminderMenu());
        companion.DropDownItems.Add("陪伴日历…",null,delegate{coach.ShowCalendar();});
        menu.Category(new ToolStripMenuItem("方斯商店",null,delegate{OpenShop();}),"\uE719","界面皮肤、角色动作与主题套装");
        var actionMenu=PetActions.Menu(PlayAction);actionMenu.DropDownItems.Add("接住来电",null,delegate{PlayCall();});
        menu.Category(actionMenu,"\uE768","日常动作、小游戏与屏幕互动");
        ToolStripMenuItem appearance=menu.Category(new ToolStripMenuItem("外观与位置"),"\uE91B","桌宠大小、移动与停靠");
        PetMoreMenuStyle.Section(appearance,"外观");
        Choice(appearance.DropDownItems,"键鼠同步",delegate{SetDeskMode(!settings.KeyMouseSync);},delegate{return settings.KeyMouseSync;})
            .ToolTipText="在小桌前陪你敲键、移动鼠标、点击和滚轮。只在本机驱动动画。";
        appearance.DropDownItems.Add("主题与动作",null,delegate{OpenWardrobe(true);});
        appearance.DropDownItems.Add("自定义快捷按钮…",null,delegate{EditShortcuts();});
        appearance.DropDownItems.Add(SizeMenu());
        appearance.DropDownItems.Add("聊天窗口透明度…",null,delegate {coach.EditChatTransparency();});
        var mode=new ToolStripMenuItem("桌宠状态");appearance.DropDownItems.Add(mode);
        int[] modes = {0,2,3};
        string[] modeNames = {"日常", "陪读", "小憩"};
        for (int i = 0; i < modes.Length; i++)
        {
            int value = modes[i];
            Choice(mode.DropDownItems, modeNames[i], delegate { SetDeskMode(false); settings.PetMode = value; greeting = 0; retargetPose=true; actions.Interrupt(clock.ElapsedMilliseconds); }, delegate { return !settings.KeyMouseSync && settings.PetMode == value; });
        }
        var texture=new ToolStripMenuItem("聊天底纹");appearance.DropDownItems.Add(texture);
        ChoiceSet(texture, new string[] {"关闭","柔和","清晰"}, delegate(int v){ settings.PatternStrength=v; }, delegate(int v){ return settings.PatternStrength==v; });
        Choice(appearance.DropDownItems, "显示桌宠", delegate { settings.ShowPet = !settings.ShowPet; }, delegate { return settings.ShowPet; });
        PetMoreMenuStyle.Section(appearance,"移动与停靠");
        Choice(appearance.DropDownItems, "在附近散步", delegate {
            settings.NearbyWalk=!settings.NearbyWalk;
            settings.Roam=false;
            if(!settings.TaskbarDock)PinCurrent();
            walk.Reset(clock.ElapsedMilliseconds);
        }, delegate { return settings.NearbyWalk; });
        Choice(appearance.DropDownItems, "沿屏幕边缘巡游", delegate {
            settings.Roam=!settings.Roam;
            settings.NearbyWalk=false;
            if(settings.Roam) {settings.DockX=settings.DockY=-1;settings.TaskbarDock=false;} else PinCurrent();
            walk.Reset(clock.ElapsedMilliseconds);
        }, delegate { return settings.Roam; });
        Choice(appearance.DropDownItems, "桌宠靠左", delegate { settings.OnLeft = !settings.OnLeft; settings.DockX=settings.DockY=-1; settings.TaskbarDock=false; walk.Reset(clock.ElapsedMilliseconds); }, delegate { return settings.OnLeft; });
        Choice(appearance.DropDownItems, "允许拖动和点击桌宠", delegate {settings.DragEnabled=!settings.DragEnabled;pet.SetInteractive(settings.DragEnabled);},delegate{return settings.DragEnabled;});
        appearance.DropDownItems.Add(BottomMenuItem());
        var watch=menu.Category(new ToolStripMenuItem("屏幕观察"),"\uE7B3","主动看屏与应用权限");
        watch.DropDownItems.Add("框选对话"+(coach.RegionShortcutAvailable?"  Ctrl+Shift+F8":""),null,delegate {coach.BeginRegion(false);});
        watch.DropDownItems.Add("看一眼工作窗口",null,delegate {coach.ArmLook();});
        PetMoreMenuStyle.Section(watch,"观察设置");
        ToolStripMenuItem active=new ToolStripMenuItem(coach.AutoLookLabel,null,delegate {coach.ToggleAuto();}){Name="AutoLook"};
        active.Tag=(Func<bool>)delegate{return coach.Automatic;};watch.DropDownItems.Add(active);
        watch.DropDownOpening+=delegate{active.Text=coach.AutoLookLabel;};
        watch.DropDownItems.Add("允许观察的应用…",null,delegate {coach.ChooseApps();});
        menu.Category(coach.BuildDesktopMenu(true),"\uE7F4","打开应用、音量与窗口分屏");
        var tools=coach.BuildSkillsMenu(true);
        tools.Text="模型与工具";
        tools.DropDownItems.Insert(0,new ToolStripMenuItem("模型设置（本地 / API）…",null,delegate {coach.Configure();}));
        menu.Category(tools,"\uE774","模型连接、MCP 与 Codex");
        menu.Items.Add(new ToolStripSeparator());
        var visibility=menu.Items.Add("隐藏桌宠与装饰",null,delegate {settings.Paused=!settings.Paused;SaveOptions();});
        menu.Opening+=delegate{visibility.Text=settings.Paused?"恢复桌宠与装饰":"隐藏桌宠与装饰";};
        menu.Items.Add("退出桌宠", null, delegate { ExitThread(); });
    }

    private void PinCurrent()
    {
        if(lastPetRect.IsEmpty || desktopBounds.IsEmpty) return;
        settings.DisplayName=Screen.FromRectangle(lastPetRect).DeviceName;
        Pin(lastPetRect.Location);
    }
    private ToolStripMenuItem SizeMenu()
    {
        var sizes=new ToolStripMenuItem("桌宠大小");
        ChoiceSet(sizes,new[]{"小","标准","大"},delegate(int v){settings.PetSize=v;settings.CustomSizePercent=0;},
            delegate(int v){return settings.CustomSizePercent==0 && settings.PetSize==v;});
        sizes.DropDownItems.Add(new ToolStripSeparator());
        Choice(sizes.DropDownItems,"自定义大小…",EditSize,delegate{return settings.CustomSizePercent!=0;});
        var custom=sizes.DropDownItems[sizes.DropDownItems.Count-1];
        sizes.DropDownOpening+=delegate {
            custom.Text=settings.CustomSizePercent==0?"自定义大小…":"自定义大小…（"+settings.CustomSizePercent+"%）";
            RefreshMenu(sizes.DropDownItems);
        };
        return sizes;
    }
    private ToolStripMenuItem BottomMenuItem()
    {
        return new ToolStripMenuItem("贴到任务栏上沿",null,delegate {
            PinCurrent();
            if(edgeTravel.Away){actions.Interrupt(clock.ElapsedMilliseconds);edgeTravel.Reset();retargetPose=true;}
            if(settings.DockX<0)settings.DockX=settings.OnLeft?0:10000;
            settings.DockY=10000;
            settings.TaskbarDock=true;
            settings.Roam=false;
            walk.Reset(clock.ElapsedMilliseconds);
            SaveOptions();
        });
    }
    private void EditSize()
    {
        using(var dialog=new PetSizeDialog(settings.SizePercent,delegate(int percent){previewSizePercent=percent;})) {
            try {
                dialog.Near(lastPetRect);
                if(dialog.ShowDialog()==DialogResult.OK) settings.CustomSizePercent=dialog.Percent;
            } finally {previewSizePercent=null;}
        }
    }

    private void ChoiceSet(ToolStripMenuItem parent, string[] labels, Action<int> select, Func<int,bool> selected)
    {
        for (int i=0; i<labels.Length; i++)
        {
            int v=i;
            Choice(parent.DropDownItems, labels[i], delegate { select(v); }, delegate { return selected(v); });
        }
    }

    private ToolStripMenuItem Choice(ToolStripItemCollection items, string label, Action select, Func<bool> selected)
    {
        ToolStripMenuItem item = new ToolStripMenuItem(label, null, delegate {
            select();
            SaveOptions();
        });
        item.Tag = selected;
        items.Add(item);
        return item;
    }
    private void SetDeskMode(bool enabled)
    {
        if(settings.KeyMouseSync==enabled)return;
        settings.KeyMouseSync=enabled;
        if(enabled){
            long now=clock.ElapsedMilliseconds;
            walk.Stop(now);
            actions.Interrupt(now);
        } else deskInput.Enable(false);
        greeting=0;
        retargetPose=true;
    }
    private void SaveOptions()
    {
        if(!settings.Save())
            tray.ShowBalloonTip(2200,"曳尔沐","设置已在本次运行中生效，保存到磁盘时失败。",ToolTipIcon.Info);
    }

    private static void RefreshMenu(ToolStripItemCollection items)
    {
        foreach (ToolStripItem entry in items)
        {
            ToolStripMenuItem item = entry as ToolStripMenuItem;
            if (item == null) continue;
            Func<bool> read = item.Tag as Func<bool>;
            if (read != null) item.Checked = read();
            if (item.HasDropDownItems) RefreshMenu(item.DropDownItems);
        }
    }

    private void Greet()
    {
        greeting = 25;
        lastGreeting = clock.ElapsedMilliseconds;
    }
    private void PlayAction(int id)
    {
        if(!PetActions.Available(id))return;
        dateGesture=null;
        if(christmas.Scene.Performing)christmas.Scene.Hide(clock.ElapsedMilliseconds);
        playingCall=false;
        long now=clock.ElapsedMilliseconds;
        greeting=0;lastGreeting=now;
        retargetPose=actions.Playing || retargetPose;
        actions.Play(id,now);
    }

    private void Tick()
    {
        if(settings.Paused || !settings.ShowPet || !settings.KeyMouseSync)deskInput.Enable(false);
        if(weixinSignal.WaitOne(0)){shortcuts.Close();coach.ShowWeixin();return;}
        if(setupSignal.WaitOne(0)) {shortcuts.Close();coach.Setup();return;}
        if(chatSignal.WaitOne(0)) {
            coach.OpenChat(companionAnchor);
            if(logPath!=null) {
                try {File.AppendAllText(logPath,"chat signaled; managed visible="+(coach.ChatHandle!=IntPtr.Zero)+Environment.NewLine);}
                catch(IOException){} catch(UnauthorizedAccessException){}
            }
            return;
        }
        long now=clock.ElapsedMilliseconds;
        if(coach.ChatHandle==IntPtr.Zero && !settings.Paused && settings.ShowPet && !shortcuts.Open && !menuOpen)
            activeMilliseconds+=Math.Min(300,now-lastActiveTick);
        lastActiveTick=now;
        if(now<nextWorldTick && !settings.Paused && settings.ShowPet && !desktopBounds.IsEmpty) {
            try {
                bool followingWalk=walk.Moving;
                DrawPet(desktopBounds,desktopScale);
                timer.SetInterval(MotionActive?MotionInterval:RestInterval);
                if(followingWalk || walk.Moving || edgeTravel.Away) coach.Draw(displayHost,workBounds,companionAnchor,desktopScale,bubbleDark);
                UpdateShortcuts();
            }
            catch(Win32Exception ex) {Report("pet draw error "+ex.NativeErrorCode,false);}
            return;
        }
        // Keep the observation clock independent of both visual refresh rates.
        nextWorldTick=nextWorldTick<=now && now-nextWorldTick<WorldInterval
            ? nextWorldTick+WorldInterval : now+WorldInterval;
        if(settings.Paused) {
            walk.Stop(now);
            actions.Interrupt(now);
            HideAll();
            coach.Hidden();
            lastTarget=IntPtr.Zero;
            wasNear=false;
            timer.SetInterval(250);
            return;
        }

        IntPtr target;
        Rectangle bounds;
        float scale;
        bool codex=TargetWindow.Current(out target,out bounds,out scale);
        bool theme=PetPrefs.IsDark();
        bubbleDark=theme;
        try { UpdateBorders(codex && !menuOpen,target,bounds,scale,theme,now); }
        catch(Win32Exception ex) { HideBorders(); lastTarget=IntPtr.Zero; Report("border error "+ex.NativeErrorCode,false); }
        if(!settings.ShowPet) {
            christmas.Hide();
            shortcuts.Close();
            fonsToast.Hide();
            walk.Stop(now);
            actions.Interrupt(now);
            if(pet.Visible) pet.Hide();
            coach.Hidden();
            wasNear=false;
            timer.SetInterval(250);
            return;
        }

        WorkApp observed=null;
        Rectangle appBounds;
        float appScale;
        bool allowed=!menuOpen && apps.TryForeground(out observed,out appBounds,out appScale);
        // The desktop anchor is never supplied to Observe or to a capture request.
        coach.Observe(allowed?observed:null,allowed && codex,0);
        displayHost=allowed?observed.Handle:pet.NativeHandle;
        try {
            UseDisplay(PetDisplay(codex?bounds:Rectangle.Empty));
            DrawPet(desktopBounds,desktopScale);
            timer.SetInterval(MotionActive?MotionInterval:RestInterval);
            coach.FollowChat(companionAnchor);
            coach.Present(displayHost,settings.PetMode,0,pet.PointerHeld);
            coach.Draw(displayHost,workBounds,companionAnchor,desktopScale,theme);
            UpdateShortcuts();
            if(!verified && logPath!=null && pet.Visible && ++verifiedFrames>=8)
                Report("v5.18.0 visible: persistent desktop companion; draggable="+settings.DragEnabled,true);
        }
        catch(Win32Exception ex) { Report("pet draw error "+ex.NativeErrorCode,false); }
    }
    private bool MotionActive {get{return (deskInput.Enabled && deskInput.Motion.Moving(clock.ElapsedMilliseconds)) || dateGesture.HasValue || christmas.Scene.Performing || fonsToast.Active || edgeTravel.Away || walk.Moving || actions.Playing || greeting>0 || landingFrame<7 || blendFrom!=null || (pet.PointerHeld && dragPosition.HasValue);}}

    private void UpdateBorders(bool codex,IntPtr target,Rectangle bounds,float scale,bool theme,long now)
    {
        if(!codex) {
            if(lastTarget!=IntPtr.Zero) HideBorders();
            lastTarget=IntPtr.Zero;
            return;
        }
        bool enter=lastTarget!=target;
        bool resize=bounds.Size!=lastBounds.Size || Math.Abs(scale-lastScale)>0.001;
        DrawStatic(target,bounds,scale,enter,resize,bounds.Location!=lastBounds.Location,theme);
        if(enter || now-lastStackCheck>=650) {
            lastStackCheck=now;
            foreach(LayerWindow edge in edges) if(edge.NeedsRaiseAbove(target)) edge.RaiseAbove(target);
            if(settings.PatternStrength>0)
                foreach(LayerWindow pattern in patterns) if(pattern.NeedsRaiseAbove(target)) pattern.RaiseAbove(target);
        }
        lastTarget=target; lastBounds=bounds; lastScale=scale; dark=theme; lastStrength=settings.PatternStrength;
    }

    private void DrawStatic(IntPtr target, Rectangle b,float s,bool enter,bool resize,bool moved,bool theme)
    {
        if (enter || resize || moved)
        {
            int t=Px(10,s);
            Rectangle[] rims = {new Rectangle(b.X,b.Y,b.Width,t),new Rectangle(b.Right-t,b.Y,t,b.Height),
                new Rectangle(b.X,b.Bottom-t,b.Width,t),new Rectangle(b.X,b.Y,t,b.Height)};
            for(int i=0;i<4;i++)
            {
                Rectangle r=rims[i];
                if(resize || !edges[i].Visible)
                    using(Bitmap art=FrameArt.Edge(i,r.Width,r.Height,s)) edges[i].Put(art,r.X,r.Y);
                else if(moved) edges[i].Move(r.X,r.Y);
                if(enter || !edges[i].Visible) edges[i].RaiseAbove(target);
            }
        }
        int strength=settings.PatternStrength;
        if(strength == 0) { foreach(LayerWindow p in patterns) if(p.Visible) p.Hide(); return; }
        if(!enter && !resize && !moved && theme==dark && strength==lastStrength) return;
        double w=b.Width/s, h=b.Height/s;
        double sidebar=w>=950 ? Clamp(w*0.195,215,300) : 0;
        double gutter=Math.Max(0,(w-sidebar-880)/2);
        double inset=Clamp(gutter*0.76+12,10,Math.Max(12,gutter));
        int stripWidth=Px(Clamp((w-sidebar)*0.13,58,165),s);
        int top=Px(h>=500?64:44,s);
        int end=Px(h>=550?97:59,s);
        int height=Math.Max(1,b.Height-top-end);
        for(int i=0;i<2;i++)
        {
            int x=i==0 ? b.X+Px(sidebar+inset,s) : b.Right-Px(inset,s)-stripWidth;
            int y=b.Y+top;
            if(resize || !patterns[i].Visible || theme!=dark || lastStrength!=strength)
                using(Bitmap art=PetArt.Pattern(i==0,stripWidth,height,s,theme,strength)) patterns[i].Put(art,x,y);
            else if(moved) patterns[i].Move(x,y);
            if(enter || !patterns[i].Visible) patterns[i].RaiseAbove(target);
        }
    }

    private void DrawPet(Rectangle b,float s)
    {
        double w=b.Width/s,h=b.Height/s;
        int percent=previewSizePercent??settings.CustomSizePercent;
        double adapt=Math.Min(1,w/790);
        double size=percent==0?Clamp((settings.PetSize==0?132:settings.PetSize==2?237:183)*adapt,88,Math.Min(w*.32,h*.47)):
            Clamp(183*adapt,88,Math.Min(w*.32,h*.47))*percent/100;
        size=Math.Min(size,Math.Min(w,h/1.16));
        Size desired=new Size(Math.Max(1,Px(size,s)),Math.Max(1,Px(size*1.16,s)));
        long now=clock.ElapsedMilliseconds;
        bool actualMonitor=b==desktopBounds && !monitorBounds.IsEmpty;
        christmas.Scene.Advance(now);
        if(dateGesture.HasValue && now-dateGestureStarted>=actions.DateGestureDuration(dateGesture.Value))dateGesture=null;
        Rectangle monitor=actualMonitor?monitorBounds:b,work=actualMonitor?workBounds:b;
        bool taskbarDock=settings.TaskbarDock && !settings.Roam && settings.DockX>=0;
        int floor=taskbarDock?edgeTravel.BottomSurface(monitor,work,now):b.Bottom;
        Rectangle placement=PlacementArea(Rectangle.FromLTRB(b.Left,b.Top,b.Right,floor),desired);
        PrepareSprites(desired);
        int selected=settings.PetMode!=0 ? settings.PetMode : coach.Pose;
        // An idle lap glides within the margin. Pausing travel keeps the pet at its perch.
        bool deskRequested=settings.KeyMouseSync;
        bool wander=!deskRequested && settings.Roam && settings.PetMode==0;
        double a=activeMilliseconds/1000.0;
        double vertical=wander ? (1-Math.Cos(a*2*Math.PI/52))/2 : 0;
        double drift=wander ? (1-Math.Cos(a*2*Math.PI/17))*6 : 0;
        int inset=Px(11+drift,s), top=Px(Clamp(h*0.105,52,105),s);
        int range=Math.Max(0,placement.Height-top-desired.Height);
        int x=settings.OnLeft?b.X+inset:b.Right-desired.Width-inset;
        int y=b.Y+top+(int)(range*vertical);
        if(settings.DockX>=0 && settings.DockY>=0 && !settings.Roam) {
            x=b.X+(int)Math.Round((b.Width-desired.Width)*settings.DockX/10000.0);
            y=taskbarDock?placement.Bottom-desired.Height:b.Y+(int)Math.Round((placement.Height-desired.Height)*settings.DockY/10000.0);
        }
        Point home=Confine(new Point(x,y),placement,desired);
        var christmasStage=christmas.Scene.Stage;
        if(christmas.Scene.Part!=ChristmasPart.Strand &&
            (christmasStage==ChristmasStage.Light || christmasStage==ChristmasStage.Portrait || christmasStage==ChristmasStage.Leave)){
            int age=christmas.Scene.Age(now);
            float weight=christmasStage==ChristmasStage.Leave?1-PetEdgeTravel.Rise(age,0,1600):
                christmasStage==ChristmasStage.Portrait && christmas.Scene.Part==ChristmasPart.Photo?PetEdgeTravel.Rise(age,0,1000):1;
            float unit=Math.Min(desired.Width/170f,desired.Height/190f);
            int ledge=edgeTravel.BottomSurface(monitor,work,now)-(int)Math.Round((desired.Height-190*unit)/2+166*unit);
            home.Y+=(int)Math.Round((ledge-home.Y)*weight);
            if(christmasStage==ChristmasStage.Portrait)home.X+=(int)((home.X+desired.Width/2<monitor.Left+monitor.Width/2?-1:1)*7*unit*
                PetEdgeTravel.Rise(age,300,1550)*(1-PetEdgeTravel.Rise(age,4900,6200)));
        }
        bool eligible=!deskRequested && !dateGesture.HasValue && !christmas.Scene.Performing && settings.NearbyWalk && !settings.Roam && settings.PetMode==0 &&
            (selected==0 || selected==2) && greeting==0 && !actions.Playing && !edgeTravel.Away && !pet.PointerHeld &&
            landingFrame>=7 && !coach.ChatDisplayed && !menuOpen && !shortcuts.Open;
        var walkArea=placement;
        if((taskbarDock || settings.DockY==10000) && !settings.Roam)
            walkArea=Rectangle.FromLTRB(placement.Left,home.Y,placement.Right,placement.Bottom);
        walk.Advance(now,eligible,home,walkArea,desired,s);
        if(wasWalking && !walk.Moving && !actions.Playing) actions.Interrupt(now);
        x=home.X+Px(walk.Offset.X,s); y=home.Y+Px(walk.Offset.Y,s);
        if(pet.PointerHeld && !lastPetRect.IsEmpty && (dragPosition.HasValue || !edgeTravel.Away)) {
            Point pinned=Confine(dragPosition??lastPetRect.Location,PlacementArea(b,desired),desired);
            x=pinned.X; y=pinned.Y;
        }
        Rectangle area=new Rectangle(x,y,desired.Width,desired.Height);
        Point pointer=Cursor.Position;
        Rectangle approach=edgeTravel.Away && !lastPetRect.IsEmpty?lastPetRect:area;
        approach.Inflate(Px(28,s),Px(24,s));
        bool near=approach.Contains(pointer);
        if(near && !wasNear && !deskRequested && !dateGesture.HasValue && selected==0 && !walk.Moving && !actions.Playing && clock.ElapsedMilliseconds-lastGreeting>=8000) Greet();
        wasNear=near;
        long beat=now/PetArt.BeatMilliseconds;
        double animationFrame=6+now/(double)PetArt.BeatMilliseconds;
        int mode=greeting>0 ? 1 : selected;
        // Compare the pose we will actually draw. A focused or talking pet
        // must not restart the entrance blend on every calendar frame.
        if(dateGesture.HasValue || deskRequested) mode=0;
        Image pose=mode==1?scaled[2]:mode==2?scaled[3]:scaled[0];
        long sinceMove=Math.Max(0,clock.ElapsedMilliseconds-dragSample);
        float velocity=(float)(pullVelocity*Math.Exp(-sinceMove/260.0));
        Bitmap scene;
        bool held=pet.PointerHeld && dragPosition.HasValue;
        bool landing=!held && landingFrame<7;
        int playing=-1;
        Rectangle holidayAnchor=area;
        int elapsed=0;
        bool playedTogether=false;
        bool showDesk=false;
        bool change=retargetPose || held!=wasHeld || wasWalking!=walk.Moving ||
            (mode!=previousMode && !landing && !held && !walk.Moving) || (wasLanding && !landing);
        if(held) {
            if(!wasHeld)liftedAt=now;
            scene=actions.Held(scaled[4],desired,animationFrame,velocity,now-liftedAt);
        } else if(landing) {
            landingElapsed+= (int)Math.Max(0,Math.Min(85,now-lastLandingDraw));
            lastLandingDraw=now;
            scene=actions.Release(scaled,desired,animationFrame,pullVelocity,landingElapsed);
            if(landingElapsed>=PetActions.LandingMilliseconds) landingFrame=7;
        } else if(walk.Moving) {
            scene=walkingArt.Draw(desired,animationFrame,walk.Phase,walk.Weight,walk.Direction);
        } else {
            bool focused=settings.PetMode==2;
            double workMinutes=coach.WorkMinutes;
            if(blendVia!=null && PetPlayground.Contains(retractingAction) && blendElapsed<blendDuration/2)actions.HoldIncoming(now);
            actions.AllowEdgeAmbient=!coach.ChatDisplayed && !shortcuts.Open;
            if(dateGesture.HasValue) elapsed=(int)(now-dateGestureStarted);
            else if(christmas.Scene.Performing){playing=christmas.Scene.Pose(now,out elapsed);mode=0;}
            else{
                playing=actions.Resolve(now,!deskRequested && (mode==0 || mode==2) && !menuOpen && !pet.PointerHeld,
                    DateTime.Now,workMinutes,focused,mode);
                elapsed=playing>=0?actions.Elapsed(now):0;
            }
            area.Location=edgeTravel.Place(playing,elapsed,now,area.Location,desired,monitor,work,
                christmasStage==ChristmasStage.Dress?ChristmasWrap.WalkToLedge(christmas.Scene.Age(now)):0);
            holidayAnchor=area;
            bool holidayMirror=area.Left+area.Width/2<monitor.Left+monitor.Width/2;
            var wrap=christmasStage==ChristmasStage.Dress && christmas.Scene.Age(now)<ChristmasWrap.SeatStart?
                new ChristmasWrap(christmas.Scene.Age(now)):null;
            if(wrap!=null){
                float unit=Math.Min(desired.Width/170f,desired.Height/190f);
                area.Offset((int)Math.Round((holidayMirror?-1:1)*(wrap.ActorX-100)*unit),0);
            }
            if(playing!=previousAction || retargetPose) {
                directEntry=playing>=0 && previousScene!=null && previousScene.Size==desired && (previousAction>=0 || change);
                change|=directEntry;
            }
            if(playing==PetPoseSheet.CursorWatch) actions.AimAtPointer(pointer,area,now);
            if(PetPlayground.Contains(playing) && blendVia==null && !menuOpen && !pet.PointerHeld)
                playedTogether=actions.PlaygroundPointer(playing,actions.Elapsed(now),pointer,area);
            showDesk=deskRequested && !dateGesture.HasValue && !christmas.Scene.Performing && playing<0 && !edgeTravel.Away;
            if(showDesk){
                bool listen=!menuOpen && !shortcuts.Open && !pet.PointerHeld;
                if(listen && !deskInput.Enable(true)){
                    SetDeskMode(false);SaveOptions();showDesk=false;
                    tray.ShowBalloonTip(3500,"键鼠同步","Windows 未能开启键鼠同步，可以从菜单重新开启。",ToolTipIcon.Info);
                } else if(listen){
                    deskInput.Advance(now);
                    deskInput.Motion.LookAt(pointer,area,monitor,now);
                }
                else deskInput.Enable(false);
            }
            scene=showDesk?deskArt.Draw(desired,deskInput.Motion,now):
                dateGesture.HasValue?actions.DrawDateGesture(dateGesture.Value,elapsed,desired,scaled,!settings.OnLeft,animationFrame):
                wrap!=null?actions.DrawWrapping(wrap,desired,holidayMirror,scaled,!settings.OnLeft,animationFrame):
                christmasStage==ChristmasStage.Pull?actions.DrawChristmasStrand(elapsed,desired,holidayMirror,christmas.Scene.Color,scaled,!settings.OnLeft,animationFrame):
                PetEdgeTravel.Contains(playing)?actions.EdgeArt.DrawAtSurface(playing,elapsed,scaled,desired,edgeTravel.Left,animationFrame,mode,walkingArt,!settings.OnLeft,edgeTravel.LegRoom):
                playing>=0?actions.DrawClip(playing,elapsed,scaled,desired,!settings.OnLeft,animationFrame,mode,!directEntry):
                PetArt.Companion(pose,scaled[1],desired.Width,desired.Height,animationFrame,mode,!settings.OnLeft,coach.SpeechBeat);
        }
        if(!showDesk)deskInput.Enable(false);
        change|=showDesk!=wasDesk;
        wasDesk=showDesk;
        int retract=-1;
        if(change && blendFrom==null && PetPlayground.Contains(previousAction) && playing>=0 && playing!=previousAction &&
           actions.CanFinishPlay(previousAction))retract=previousAction;
        if(change && blendFrom==null && previousAction>=6 && previousAction<PetPoseSheet.SeaAtlasStart && playing>=0 && previousAction!=playing) {
            var outgoing=PetActions.All[previousAction];
            if(previousActionTime>=outgoing.Body*outgoing.Strike && previousActionTime<outgoing.LowerAt)
                retract=previousAction;
        }
        lastPetRect=area;
        if(menuOpen)menu.UpdatePet(work,area,Math.Max(4,Px(8,s)));
        companionAnchor=area;
        if(PetEdgeTravel.Contains(playing))companionAnchor.Offset(Point.Round(PetEdgeArt.Shift(playing,elapsed,area.Size,edgeTravel.Left)));
        byte opacity=!settings.DragEnabled && area.Contains(pointer)?(byte)116:(byte)255;
        if(playing!=PetActions.AnswerPhone || held || landing)playingCall=false;
        callAge=playingCall?actions.Elapsed(now):-1;
        PresentPose(scene,area,opacity,now,change,held,landing,retract,animationFrame,
            taskbarDock && !held && !edgeTravel.Away?floor:b.Bottom);
        previousActionTime=playing<0?0:elapsed;
        previousMode=mode;previousAction=playing;wasHeld=held;wasLanding=landing;retargetPose=false;
        wasWalking=walk.Moving;
        pet.ShowOnDesktop();
        christmas.Draw(holidayAnchor,monitor,work,now,actions);
        if(edgeTravel.SeatedTaskbar!=IntPtr.Zero && area.Bottom>edgeTravel.BarTop)
            pet.KeepAboveTaskbar(edgeTravel.SeatedTaskbar,now);
        bool showingOutgoing=blendVia!=null && (gameEntryMap==null || blendElapsed<blendDuration*.75);
        int displayedAction=held?4:landing?5:walk.Moving?PetWalk.ActionId:showDesk?PetDeskMotion.ActionId:showingOutgoing?retractingAction:
            playing>=0?playing:mode==0?PetActions.All.Length:mode;
        coach.ShownAction(dateGesture.HasValue && !held && !landing && !walk.Moving?PetCalendar.ActionBase+(int)dateGesture.Value:
            playingCall && displayedAction==PetActions.AnswerPhone && callAge<PetCallMotion.CallMs?PetCallMotion.ActionId:displayedAction);
        if(playedTogether && displayedAction==playing) coach.PlayedTogether(playing);
        if(beat!=lastPoseBeat && greeting>0) greeting--;
        lastPoseBeat=beat;
    }
    private void PresentPose(Bitmap scene,Rectangle area,byte opacity,long now,bool change,bool held,bool landing,int retract,double frame,int screenBottom)
    {
        // Greetings, work-state changes and manual interruptions can bypass the clip timeline.
        // On these edges start from the exact image that made it to the layered window.
        if(change || (blendFrom!=null && blendFrom.Size!=scene.Size)) {
            exitVelocity=null;gameEntryMap=null;
            if(blendFrom!=null) {blendFrom.Dispose();blendFrom=null;blendMap=null;}
            if(blendVia!=null) {blendVia.Dispose();blendVia=null;retractingAction=-1;}
            if(change && previousScene!=null && previousScene.Size==scene.Size) {
                blendFrom=previousScene;previousScene=null;blendElapsed=0;lastBlendDraw=now;
                bool useLatest=presentedAt-motionSampleAt>=42;
                var sample=useLatest?motionSample:olderMotionSample;
                velocityInterval=(int)(presentedAt-(useLatest?motionSampleAt:olderMotionAt));
                if(sample!=null && sample.Size==scene.Size && velocityInterval>=25 && velocityInterval<=165 &&
                   now-presentedAt<150)exitVelocity=PetTransitions.MatchScenes(sample,blendFrom);
                if(retract>=0) {
                    // Put down the outgoing prop before raising a different one.
                    blendVia=PetPlayground.Contains(retract)?actions.FinishPlay(0,680,scaled,scene.Size,!settings.OnLeft,frame,previousMode):
                        actions.LoweredPose(retract,scaled,scene.Size,!settings.OnLeft,frame);
                    retractingAction=retract;
                }
                blendMap=PetTransitions.MatchScenes(blendFrom,blendVia??scene);
                blendDuration=PetPlayground.Contains(retract)?680:blendVia!=null?300:held?240:landing?190:(walk.Moving || wasWalking)?300:460;
            }
        }
        if(blendFrom!=null) {
            blendElapsed+=(int)Math.Max(0,Math.Min(85,now-lastBlendDraw));
            lastBlendDraw=now;
            bool gameExit=blendVia!=null && PetPlayground.Contains(retractingAction);
            if(gameExit && blendElapsed>0 && actions.CanFinishPlay(retractingAction)) {
                blendVia.Dispose();
                blendVia=actions.FinishPlay(blendElapsed,blendDuration,scaled,scene.Size,!settings.OnLeft,frame,previousMode);
            }
            if(gameExit && blendElapsed>=blendDuration/2) {
                // Both performances keep moving while the departing weight transfers
                // directly onto the arriving pose. No intermediate idle drawing.
                float entry=(blendElapsed-blendDuration/2)/(float)(blendDuration-blendDuration/2);
                if(entry<1) {
                    if(gameEntryMap==null)gameEntryMap=PetTransitions.MatchScenes(blendVia,scene);
                    using(var target=scene)scene=PetTransitions.BetweenMapped(blendVia,target,PetTransitions.Travel(entry),gameEntryMap,0);
                } else {
                    blendFrom.Dispose();blendFrom=null;blendVia.Dispose();blendVia=null;retractingAction=-1;
                    gameEntryMap=null;exitVelocity=null;blendMap=null;
                }
            } else {
                if(blendVia!=null && blendElapsed>=blendDuration) {
                    exitVelocity=null;
                    blendFrom.Dispose();blendFrom=blendVia;blendVia=null;retractingAction=-1;
                    blendElapsed-=blendDuration;blendDuration=270;
                    blendMap=PetTransitions.MatchScenes(blendFrom,scene);
                }
                if(blendElapsed<blendDuration) {
                    float t=gameExit?Math.Min(1,blendElapsed/85f):blendElapsed/(float)blendDuration;
                    float coast=Math.Min(1.45f,(float)(82*(1-Math.Exp(-blendElapsed/82.0)))/Math.Max(1,velocityInterval));
                    using(var moving=exitVelocity!=null && blendElapsed>0 && t<1?PetTransitions.Coast(blendFrom,exitVelocity,coast):null)
                    using(var target=scene) scene=PetTransitions.BetweenMapped(moving??blendFrom,blendVia??target,PetTransitions.Travel(t),blendMap,0);
                } else {blendFrom.Dispose();blendFrom=null;blendMap=null;}
            }
        }
        if(previousScene!=null && (motionSample==null || presentedAt-motionSampleAt>=66)) {
            if(olderMotionSample!=null)olderMotionSample.Dispose();
            olderMotionSample=motionSample;olderMotionAt=motionSampleAt;
            motionSample=previousScene;motionSampleAt=presentedAt;
        } else if(previousScene!=null)previousScene.Dispose();
        presentedAt=now;
        previousScene=scene;
        PutPetFrame(scene,area.Location,opacity,screenBottom-area.Y);
    }
    private void PutPetFrame(Bitmap raw,Point at,byte opacity,int clip){
        var holiday=christmas.Scene;
        if(holiday.Stage==ChristmasStage.Light){
            int age=holiday.Age(clock.ElapsedMilliseconds);
            float light=PetEdgeTravel.Rise(age,0,700)*(1-PetEdgeTravel.Rise(age,3650,4100));
            using(var lit=new Bitmap(raw.Width,raw.Height,PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(lit)){
                    g.DrawImageUnscaled(raw,0,0);
                    ChristmasArt.FaceLight(g,lit.Size,holiday.Color,.19f*light);
                }
                pet.PutClipped(lit,at.X,at.Y,opacity,clip);
            }return;
        }
        if(callAge<0 || callAge>=PetCallMotion.CallMs){pet.PutClipped(raw,at.X,at.Y,opacity,clip);return;}
        using(var painted=raw.Clone(new Rectangle(Point.Empty,raw.Size),PixelFormat.Format32bppPArgb)){
            PetCallMotion.DrawCall(painted,callAge);
            pet.PutClipped(painted,at.X,at.Y,opacity,clip);
        }
    }

    private void PrepareSprites(Size desired)
    {
        if(spriteSize==desired) return;
        for(int i=0;i<scaled.Length;i++)
        {
            int height=Math.Min(master[i].Height,desired.Height);
            int width=(int)Math.Round(master[i].Width*(height/(double)master[i].Height));
            Bitmap output=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            using(Graphics g=Graphics.FromImage(output))
            {
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(master[i],new Rectangle(0,0,width,height),0,0,master[i].Width,master[i].Height,GraphicsUnit.Pixel);
            }
            if(scaled[i]!=null) scaled[i].Dispose();
            scaled[i]=output;
        }
        spriteSize=desired;
    }

    private void Report(string message,bool done)
    {
        if(verified || logPath==null || lastReport==message) return;
        try { File.AppendAllText(logPath,message+Environment.NewLine); lastReport=message; verified=done; }
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
    }
    private void HideBorders()
    {
        foreach(LayerWindow e in edges) if(e.Visible) e.Hide();
        foreach(LayerWindow p in patterns) if(p.Visible) p.Hide();
    }
    private void HideAll()
    {
        christmas.Hide();
        shortcuts.Close();
        fonsToast.Hide();
        HideBorders();
        if(pet.Visible) pet.Hide();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            timer.Stop(); timer.Dispose();
            deskInput.Dispose();deskArt.Dispose();
            if(quickEditor!=null)quickEditor.Dispose();
            shortcuts.Dispose();
            coach.FonsEarned-=ShowFonsReward;fonsToast.Dispose();
            coach.WardrobeLedger.WardrobeChanged-=ApplyWardrobe;coach.ShopRequested-=OpenShop;coach.IncomingCall-=AutoPlayCall;
            if(wardrobe!=null)wardrobe.Dispose();
            coach.ChristmasState=null;coach.ChristmasInvitation=null;christmas.Dispose();
            coach.PlayDateGesture=null;coach.CalendarReady=null;coach.OpenDateBundle=null;
            tray.Visible=false;tray.Dispose();
            coach.Dispose(); actions.Dispose(); walkingArt.Dispose();
            weixinSignal.Dispose();
            setupSignal.Dispose();
            chatSignal.Dispose();
            icon.Dispose();
            foreach(LayerWindow e in edges) e.Dispose();
            foreach(LayerWindow p in patterns) p.Dispose();
            pet.Dispose();
            if(previousScene!=null)previousScene.Dispose();
            if(motionSample!=null)motionSample.Dispose();
            if(olderMotionSample!=null)olderMotionSample.Dispose();
            if(blendFrom!=null)blendFrom.Dispose();
            if(blendVia!=null)blendVia.Dispose();
            foreach(Image image in scaled) if(image!=null) image.Dispose();
        }
        base.Dispose(disposing);
    }
}



