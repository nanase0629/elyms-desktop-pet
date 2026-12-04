using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal static class FonsArt
{
    internal static readonly Color Gold=Color.FromArgb(255,212,121);
    private static readonly Bitmap Card=PetShortcutIcons.ReadBitmap("Fons.png");
    internal static void Draw(Graphics g,Rectangle target){
        var state=g.Save();g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        // The item art has a transparent inventory-slot margin on all four sides.
        const float aspect=72f/56;int w=Math.Min(target.Width,(int)(target.Height*aspect)),h=(int)Math.Round(w/aspect);
        g.DrawImage(Card,new Rectangle(target.X+(target.Width-w)/2,target.Y+(target.Height-h)/2,w,h),14,23,72,56,GraphicsUnit.Pixel);
        g.Restore(state);
    }
}

internal sealed class FonsProgress : Control
{
    private long value,maximum=1;
    internal FonsProgress(){
        DoubleBuffered=true;ResizeRedraw=true;Dock=DockStyle.Fill;Margin=Padding.Empty;AccessibleRole=AccessibleRole.ProgressBar;
    }
    internal void Set(long current,long max){
        if(value==current && maximum==max)return;
        value=current;maximum=max;AccessibleDescription=(100*value/maximum)+"%";Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        int h=Math.Max(3,(int)Math.Round(5*g.DpiY/96));
        var track=new Rectangle(0,(Height-h)/2,Width-1,h);
        if(track.Width<=0 || track.Height<=0)return;
        using(var path=PetDialogTheme.Rounded(track,h/2))using(var fill=new SolidBrush(PetDialogTheme.Line))g.FillPath(fill,path);
        track.Width=(int)Math.Round(track.Width*Math.Max(0,Math.Min(1,(double)value/maximum)));
        if(track.Width>0)using(var p=PetDialogTheme.Rounded(track,h/2))using(var fill=new SolidBrush(PetDialogTheme.Lavender))g.FillPath(fill,p);
    }
}

internal sealed class PetFonsWindow : Form
{
    private readonly CompanionMemory ledger;
    private readonly Func<string> status;
    private readonly Font ui=new Font("Microsoft YaHei UI",10),small=new Font("Microsoft YaHei UI",9),
        title=new Font("Microsoft YaHei UI",11,FontStyle.Bold),figure=new Font("Segoe UI",24,FontStyle.Bold),
        incomeFace=new Font("Segoe UI Semibold",17);
    private readonly Label balance,income,total,remaining,jobState,jobLine,jobReward,hint;
    private readonly Label[] times=new Label[CompanionMemory.FonsKinds.Length];
    private readonly FonsProgress activityBar=new FonsProgress{AccessibleName="下笔方斯进度"},jobBar=new FonsProgress{AccessibleName="委托进度"};
    private readonly PetDialogButton accept=new PetDialogButton{Text="接下委托",AutoSize=true,Tone=PetButtonTone.Primary},
        decline=new PetDialogButton{Text="放下委托",AutoSize=true},toggle=new PetDialogButton{AutoSize=true};
    private readonly TableLayoutPanel jobGrid;
    private readonly FlowLayoutPanel jobButtons;
    private readonly Timer timer=new Timer{Interval=1000};
    private readonly ToolTip tips=new ToolTip();
    private static Label Caption(string text,Font face,Color color,bool right=false){
        return new Label{Text=text,Font=face,ForeColor=color,Margin=Padding.Empty,Dock=DockStyle.Fill,AutoEllipsis=true,
            TextAlign=right?ContentAlignment.MiddleRight:ContentAlignment.MiddleLeft};
    }
    private static TableLayoutPanel Grid(params float[] columns){
        var g=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=Padding.Empty,ColumnCount=columns.Length};
        foreach(float percent in columns)g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,percent));
        return g;
    }
    private static void Rows(TableLayoutPanel grid,params int[] heights){
        grid.RowCount=heights.Length;foreach(int h in heights)grid.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
    }
    private static PetDialogCard Card(Color color){
        return new PetDialogCard{BackColor=color,Outline=false,Dock=DockStyle.Fill,Padding=new Padding(14,6,14,7),Margin=new Padding(0,0,0,8)};
    }
    internal PetFonsWindow(CompanionMemory memory,Func<string> state,Action switchOn)
        :this(memory,state,switchOn,null){}
    internal PetFonsWindow(CompanionMemory memory,Func<string> state,Action switchOn,Action openShop)
    {
        ledger=memory;status=state;Font=ui;Text="曳尔沐 · 伊波恩的小金库";StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(556,475);MinimumSize=new Size(535,515);
        Deactivate+=delegate{if(TopMost)TopMost=false;};ShowInTaskbar=true;
        var grid=Grid(100);grid.Padding=new Padding(16,10,16,7);Rows(grid,86,124,0,40);
        var hero=Card(Color.FromArgb(43,39,49));var values=Grid(64,36);Rows(values,24,0);
        var art=new Panel{Width=62,Dock=DockStyle.Left};art.Paint+=delegate(object o,PaintEventArgs e){FonsArt.Draw(e.Graphics,Rectangle.Inflate(art.ClientRectangle,-4,-3));};
        values.Controls.Add(Caption("方斯余额",small,PetDialogTheme.Muted),0,0);
        values.Controls.Add(balance=Caption("",figure,PetDialogTheme.Ink),0,1);
        values.Controls.Add(Caption("今日入账",small,PetDialogTheme.Muted,true),1,0);
        values.Controls.Add(income=Caption("",incomeFace,FonsArt.Gold,true),1,1);
        hero.Controls.Add(values);hero.Controls.Add(art);grid.Controls.Add(hero,0,0);

        var progress=Card(PetDialogTheme.Rail);var detail=Grid(53,47);Rows(detail,25,25,12,0);
        detail.Controls.Add(Caption("今日活动",title,PetDialogTheme.Ink),0,0);detail.Controls.Add(total=Caption("",ui,PetDialogTheme.Ink,true),1,0);
        detail.Controls.Add(Caption("下一笔奖励  +10 方斯",small,PetDialogTheme.Lavender),0,1);
        detail.Controls.Add(remaining=Caption("",small,PetDialogTheme.Muted,true),1,1);
        detail.Controls.Add(activityBar,0,2);detail.SetColumnSpan(activityBar,2);
        var categories=Grid(25,25,25,25);Rows(categories,0);
        for(int i=0;i<times.Length;i++){times[i]=Caption("",small,PetDialogTheme.Muted);categories.Controls.Add(times[i],i,0);}
        detail.Controls.Add(categories,0,3);detail.SetColumnSpan(categories,2);progress.Controls.Add(detail);grid.Controls.Add(progress,0,1);

        var job=Card(PetDialogTheme.Rail);jobGrid=Grid(65,35);Rows(jobGrid,27,0,12,36);
        jobGrid.Controls.Add(Caption("曳尔沐的委托",title,PetDialogTheme.Ink),0,0);
        jobGrid.Controls.Add(jobState=Caption("",small,PetDialogTheme.Lavender,true),1,0);
        jobGrid.Controls.Add(jobLine=Caption("",ui,PetDialogTheme.Ink),0,1);jobGrid.SetColumnSpan(jobLine,2);
        jobGrid.Controls.Add(jobBar,0,2);jobGrid.SetColumnSpan(jobBar,2);
        jobButtons=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};
        accept.Margin=new Padding(0,1,5,0);decline.Margin=accept.Margin;jobButtons.Controls.AddRange(new Control[]{accept,decline});
        jobGrid.Controls.Add(jobButtons,0,3);jobGrid.Controls.Add(jobReward=Caption("",small,FonsArt.Gold,true),1,3);
        job.Controls.Add(jobGrid);grid.Controls.Add(job,0,2);

        var footer=Grid(54,25,21);Rows(footer,0);footer.Controls.Add(hint=Caption("",small,PetDialogTheme.Muted),0,0);
        toggle.Anchor=AnchorStyles.Right;footer.Controls.Add(toggle,1,0);
        var shop=new PetDialogButton{Text="逛商店",Tone=PetButtonTone.Primary,Anchor=AnchorStyles.Right,Visible=openShop!=null};
        shop.Click+=delegate{if(openShop!=null)openShop();};footer.Controls.Add(shop,2,0);grid.Controls.Add(footer,0,3);
        Controls.Add(grid);PetDialogTheme.AddHeading(this,"伊波恩的小金库","\uE8C7");PetDialogTheme.Apply(this);
        accept.Click+=delegate{ledger.ChangeFonsCommission(true);RefreshBook();};decline.Click+=delegate{ledger.ChangeFonsCommission(false);RefreshBook();};
        toggle.Click+=delegate{switchOn();RefreshBook();};timer.Tick+=delegate{RefreshBook();};timer.Start();RefreshBook();
    }
    private static string Duration(long ms){
        long seconds=ms/1000,minutes=seconds/60;
        if(seconds==0 || seconds%60==0)return minutes+"分钟";
        return (minutes>0?minutes+"分":"")+(seconds%60)+"秒";
    }
    private void RefreshBook()
    {
        var book=ledger.Wallet;var today=ledger.FonsToday;var c=ledger.CurrentCommission;
        balance.Text=book.Balance.ToString("N0");income.Text="+"+today.Earned.ToString("N0");
        total.Text="有效 "+Duration(today.Time.Values.Sum());remaining.Text="还差 "+Duration(CompanionMemory.FonsStepMs-book.CarryMs);
        activityBar.Set(book.CarryMs,CompanionMemory.FonsStepMs);
        for(int i=0;i<times.Length;i++){
            string kind=CompanionMemory.FonsKinds[i];long ms;today.Time.TryGetValue(kind,out ms);
            times[i].Text=kind+"  "+(ms==0?"—":Duration(ms));
        }
        bool offered=c!=null && c.Status=="可接取", active=c!=null && c.Status=="进行中",complete=c!=null && c.Status=="已完成";
        jobState.Text=c==null?"暂无委托":active?"进行中  ·  +30 方斯":c.Status;jobBar.Visible=active;
        if(active)jobBar.Set(c.ProgressMs,CompanionMemory.FonsGoalMs);
        jobLine.Text=c==null?"收到新委托时，会放在这里。":active || offered?c.Line:
            complete?c.Kind+"委托已完成，奖励已入账。":"已放下"+c.Kind+"委托，日常方斯照常累计。";
        tips.SetToolTip(jobLine,jobLine.Text);
        jobReward.Text=offered?"15 分钟  ·  +30 方斯":active?Duration(c.ProgressMs)+" / 15分":complete?"+30 方斯":"";
        accept.Visible=offered;decline.Visible=offered||active;accept.Enabled=decline.Enabled=ledger.CanEdit;
        jobButtons.Visible=offered||active;
        // A closed commission only needs its title and receipt.
        jobGrid.RowStyles[2].Height=active?12*Font.Height/17f:0;
        jobGrid.RowStyles[3].Height=offered||active||complete?Math.Max(36,decline.PreferredSize.Height+3):0;
        hint.Text=ledger.Error??status();tips.SetToolTip(hint,hint.Text);toggle.Text=book.Enabled?"暂停自动累计":"恢复自动累计";toggle.Enabled=ledger.CanEdit;
    }
    protected override void Dispose(bool disposing){
        if(disposing){timer.Dispose();tips.Dispose();}base.Dispose(disposing);
        if(disposing){ui.Dispose();small.Dispose();title.Dispose();figure.Dispose();incomeFace.Dispose();}
    }
}
