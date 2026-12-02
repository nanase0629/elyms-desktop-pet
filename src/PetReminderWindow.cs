using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class PetReminderWindow : Form
{
    private readonly PetReminders reminders;
    private readonly Font ui=new Font("Microsoft YaHei UI",10),small=new Font("Microsoft YaHei UI",9),
        title=new Font("Microsoft YaHei UI",17,FontStyle.Bold),itemFont=new Font("Microsoft YaHei UI",11,FontStyle.Bold),
        clockFont=new Font("Segoe UI Semibold",18);
    private readonly ToolTip tips=new ToolTip();
    private readonly TableLayoutPanel page=Grid(1,false),stack=Grid(1,false),editor=Grid(1,false);
    private readonly Panel viewport=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Margin=Padding.Empty};
    private readonly Label heading=new PetHeading(),summary=new PetHeading(),status=new Label(),timeLabel=new PetHeading();
    private readonly Button compose=new PetDialogButton{Tone=PetButtonTone.Primary},save=new PetDialogButton{Text="保存提醒",Tone=PetButtonTone.Primary};
    private readonly TextBox subject=EntryField("提醒事项",60),minutes=EntryField("分钟",6),clock=EntryField("提醒钟点",5);
    private readonly Button dateButton=new PetDialogButton{AccessibleName="选择日期"};
    private readonly TableLayoutPanel timeLine=Grid(2);
    private readonly Control duration,clockBox;
    private readonly ReminderChoice[] choices=new ReminderChoice[4];
    private readonly Timer dateTick=new Timer{Interval=30000};
    private DateTime date=DateTime.Today,renderedDay;
    private readonly Icon journalIcon;
    private bool editing;
    private int kind,listHeight,formHeight;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string text);

    internal PetReminderWindow(PetReminders store){
        reminders=store;Text="曳尔沐 · 定时提醒";StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Font=ui;ForeColor=PetDialogTheme.Ink;
        using(var s=typeof(PetReminderWindow).Assembly.GetManifestResourceStream("Journal.ico"))if(s!=null){journalIcon=new Icon(s);Icon=journalIcon;}
        ClientSize=new Size(504,106+80*Math.Min(5,Math.Max(2,store.Items.Count())));
        MinimumSize=new Size(446,265);MaximizeBox=false;DoubleBuffered=true;
        page.Padding=new Padding(20,10,20,12);page.RowStyles.Add(new RowStyle(SizeType.Absolute,72));page.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var header=Grid(3);header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,50));header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110));
        header.Controls.Add(new PetConversationForm.Portrait{Dock=DockStyle.Fill,Margin=new Padding(0,0,6,6),TabStop=false,AccessibleName="曳尔沐头像"},0,0);
        var names=Grid(1,false);names.Margin=new Padding(5,4,4,9);names.RowStyles.Add(new RowStyle(SizeType.Percent,63));names.RowStyles.Add(new RowStyle(SizeType.Percent,37));
        LabelStyle(heading,title,PetDialogTheme.Ink);LabelStyle(summary,small,PetDialogTheme.Muted);
        names.Controls.Add(heading,0,0);names.Controls.Add(summary,0,1);header.Controls.Add(names,1,0);
        compose.Anchor=AnchorStyles.Right;compose.Size=new Size(104,36);compose.Margin=new Padding(0,0,0,6);compose.Name="compose";
        header.Controls.Add(compose,2,0);page.Controls.Add(header,0,0);
        var body=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};body.Controls.Add(viewport);body.Controls.Add(editor);page.Controls.Add(body,0,1);Controls.Add(page);
        stack.Dock=DockStyle.Top;stack.AutoSize=true;stack.AutoSizeMode=AutoSizeMode.GrowAndShrink;viewport.Controls.Add(stack);
        foreach(int h in new[]{28,46,36,44,34,44,0,52})editor.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        editor.Controls.Add(Caption("提醒事项"),0,0);
        editor.Controls.Add(FieldShell(subject,null),0,1);
        subject.HandleCreated+=delegate{SendMessage(subject.Handle,0x1501,new IntPtr(1),"例如，去窗边看看远处");};
        editor.Controls.Add(Caption("提醒方式"),0,2);
        var modes=Grid(4);modes.BackColor=PetDialogTheme.Surface;modes.Padding=new Padding(3);
        var modesCard=new PetDialogCard{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=PetDialogTheme.Surface,Outline=false,Padding=new Padding(6,2,6,2)};
        modesCard.Controls.Add(modes);editor.Controls.Add(modesCard,0,3);
        string[] texts={"间隔重复","倒计时","指定日期","每天定时"};
        for(int i=0;i<texts.Length;i++){
            int index=i;modes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            var option=new ReminderChoice{Text=texts[i],Name="mode"+i,Margin=Padding.Empty,Dock=DockStyle.Fill,Font=ui};
            choices[i]=option;modes.Controls.Add(option,i,0);
            option.CheckedChanged+=delegate{if(option.Checked){kind=index;UpdateTiming();}};
        }
        LabelStyle(timeLabel,small,PetDialogTheme.Muted);editor.Controls.Add(timeLabel,0,4);
        var timing=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};editor.Controls.Add(timing,0,5);
        timeLine.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,58));timeLine.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,42));
        minutes.Text="20";clock.Text=DateTime.Now.AddHours(1).ToString("HH:mm",CultureInfo.InvariantCulture);
        date=DateTime.Now.AddHours(1).Date;
        duration=FieldShell(minutes,"分钟");clockBox=FieldShell(clock,null);
        dateButton.Dock=DockStyle.Fill;dateButton.Margin=new Padding(0,0,8,0);dateButton.Click+=delegate{PickDate();};
        timeLine.Controls.Add(dateButton,0,0);timeLine.Controls.Add(clockBox,1,0);timing.Controls.Add(timeLine);timing.Controls.Add(duration);
        var foot=Grid(2);foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foot.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110));
        LabelStyle(status,small,PetDialogTheme.Blush);status.AutoEllipsis=false;foot.Controls.Add(status,0,0);
        save.Anchor=AnchorStyles.Right;save.Size=new Size(104,36);save.Name="save";save.Margin=Padding.Empty;foot.Controls.Add(save,1,0);editor.Controls.Add(foot,0,7);
        choices[0].Checked=true;compose.Click+=delegate{ShowEditor(!editing);};save.Click+=delegate{SaveReminder();};
        PetDialogTheme.Apply(this);
        foreach(var field in new[]{subject,minutes,clock}){
            field.BorderStyle=BorderStyle.None;field.BackColor=PetDialogTheme.Surface;field.ForeColor=PetDialogTheme.Ink;
            field.TextChanged+=delegate{status.Text="";};
        }
        heading.Text="定时提醒";compose.Text="＋ 新建提醒";editor.Visible=false;
        reminders.Changed+=Reload;dateTick.Tick+=delegate{if(renderedDay!=DateTime.Today)Reload();};
        Shown+=delegate{Reload();dateTick.Start();};Reload();
    }
    private static TableLayoutPanel Grid(int cols,bool singleRow=true){
        var table=new TableLayoutPanel{ColumnCount=cols,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=Padding.Empty};
        if(cols==1)table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        if(singleRow)table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        return table;
    }
    private static TextBox EntryField(string name,int length){
        return new TextBox{Name=name,AccessibleName=name,MaxLength=length,BorderStyle=BorderStyle.None,Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=Padding.Empty};
    }
    private static void LabelStyle(Label label,Font font,Color color){
        label.Font=font;label.ForeColor=color;label.Dock=DockStyle.Fill;label.Margin=Padding.Empty;label.TextAlign=ContentAlignment.MiddleLeft;
        label.UseMnemonic=false;label.AutoEllipsis=true;
    }
    private Label Caption(string text,ContentAlignment align=ContentAlignment.MiddleLeft){
        Label label=align==ContentAlignment.MiddleLeft?(Label)new PetHeading():new Label();
        label.Text=text;LabelStyle(label,small,PetDialogTheme.Muted);label.TextAlign=align;return label;
    }
    private Control FieldShell(TextBox input,string unit){
        var shell=new PetDialogCard{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(13,4,13,4),BackColor=PetDialogTheme.Surface,Outline=false};
        var line=Grid(unit==null?1:2);line.Controls.Add(input,0,0);
        if(unit!=null){line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,40));line.Controls.Add(Caption(unit,ContentAlignment.MiddleRight),1,0);}
        shell.Controls.Add(line);input.Enter+=delegate{shell.Outline=true;shell.Invalidate();};input.Leave+=delegate{shell.Outline=false;shell.Invalidate();};
        line.Click+=delegate{input.Focus();};shell.Click+=delegate{input.Focus();};return shell;
    }
    private int Px(int logical){using(var graphics=CreateGraphics())return (int)Math.Round(logical*graphics.DpiX/96f);}
    private void UpdateTiming(){
        status.Text="";
        timeLabel.Text=new[]{"重复间隔","多久以后","日期与时间","每天的提醒时间"}[kind];
        duration.Visible=kind<2;timeLine.Visible=kind>=2;dateButton.Visible=kind==2;
        timeLine.ColumnStyles[0].Width=kind==2?58:0;timeLine.ColumnStyles[1].Width=kind==2?42:100;
        dateButton.Text=date.ToString("yyyy-MM-dd")+"   ▾";
    }
    private void PickDate(){
        var calendar=new MonthCalendar{MaxSelectionCount=1,ShowTodayCircle=true};calendar.SetDate(date);
        var host=new ToolStripControlHost(calendar){AutoSize=false,Size=calendar.SingleMonthSize,Margin=Padding.Empty,Padding=Padding.Empty};
        var popup=new ToolStripDropDown{Name="reminderCalendar",Padding=Padding.Empty};popup.Items.Add(host);
        calendar.DateSelected+=delegate(object sender,DateRangeEventArgs e){date=e.Start;dateButton.Text=date.ToString("yyyy-MM-dd")+"   ▾";popup.Close();};
        popup.Closed+=delegate{BeginInvoke((Action)popup.Dispose);};
        popup.Show(dateButton,new Point(0,dateButton.Height));calendar.Focus();
    }
    private void ShowEditor(bool show){
        if(editing==show)return;
        if(show)listHeight=ClientSize.Height;else formHeight=ClientSize.Height;
        MinimumSize=new Size(MinimumSize.Width,Px(show?421:265));
        ClientSize=new Size(ClientSize.Width,show?(formHeight!=0?formHeight:Px(406)):Math.Max(Px(232),listHeight));
        editing=show;editor.Visible=show;viewport.Visible=!show;heading.Text=show?"新建提醒":"定时提醒";compose.Text=show?"返回列表":"＋ 新建提醒";
        ((PetDialogButton)compose).Tone=show?PetButtonTone.Normal:PetButtonTone.Primary;compose.Invalidate();
        status.Text="";AcceptButton=show?save:null;
        if(show){
            var area=Screen.FromControl(this).WorkingArea;
            if(Bottom>area.Bottom)Top=Math.Max(area.Top,area.Bottom-Height);
            subject.Focus();
        }else compose.Focus();
    }
    private void SaveReminder(){
        try{
            var now=DateTime.UtcNow;PetReminders.Entry entry;
            if(kind<2){
                int n;if(!Int32.TryParse(minutes.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out n) || n<1 || n>525600){status.Text="请输入 1 至 525600 之间的整数分钟。";minutes.Focus();return;}
                entry=reminders.Add(subject.Text,kind==0?n:0,now.AddMinutes(n),now);
            }else{
                DateTime t;if(!DateTime.TryParseExact(clock.Text.Trim(),new[]{"H:mm","HH:mm"},CultureInfo.InvariantCulture,DateTimeStyles.None,out t)){status.Text="请按 24 小时制输入钟点，例如 21:30。";clock.Focus();return;}
                entry=kind==3?reminders.AddDaily(subject.Text,t.ToString("HH:mm",CultureInfo.InvariantCulture),now):
                    reminders.Add(subject.Text,0,(date.Date+t.TimeOfDay).ToUniversalTime(),now);
            }
            subject.Clear();ShowEditor(false);
            var added=stack.Controls.Find(entry.Id,false).FirstOrDefault();if(added!=null)viewport.ScrollControlIntoView(added);
        }catch(Exception ex){status.Text=ex.Message;}
    }
    private void Reload(){
        renderedDay=DateTime.Today;
        var items=reminders.Items.ToArray();int active=items.Count(x=>!x.Paused),paused=items.Length-active;
        summary.Text=items.Length==0?"暂无提醒":active+" 项启用"+(paused>0?"   ·   "+paused+" 项暂停":"");
        int scroll=-viewport.AutoScrollPosition.Y;
        Control focusedRow=stack.Controls.Cast<Control>().FirstOrDefault(c=>c.ContainsFocus);
        string actionName=focusedRow==null?null:focusedRow.Controls.Find("remove",true).Any(c=>c.Focused)?"remove":"pause";
        string focusedId=focusedRow==null?null:focusedRow.Name;
        viewport.SuspendLayout();stack.SuspendLayout();
        tips.RemoveAll();
        foreach(Control c in stack.Controls.Cast<Control>().ToArray())c.Dispose();
        stack.RowStyles.Clear();stack.RowCount=0;
        if(items.Length==0 || reminders.Error!=null){
            var empty=Caption(reminders.Error??"还没有安排，点「新建提醒」添加第一条。",ContentAlignment.MiddleCenter);empty.Dock=DockStyle.Top;empty.Height=Px(84);stack.Controls.Add(empty,0,0);
        }
        foreach(var item in items){
            int i=stack.RowCount++;stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));var row=BuildRow(item);
            if(IsHandleCreated){float scale=Px(96)/96f;if(scale!=1)row.Scale(new SizeF(scale,scale));}
            stack.Controls.Add(row,0,i);
        }
        stack.ResumeLayout(true);viewport.ResumeLayout(true);viewport.AutoScrollPosition=new Point(0,scroll);
        if(focusedId!=null){
            var replacement=stack.Controls.Find(focusedId,false).FirstOrDefault();
            var button=replacement==null?null:replacement.Controls.Find(actionName,true).FirstOrDefault();
            if(button!=null)button.Focus();else compose.Focus();
        }
    }
    private Control BuildRow(PetReminders.Entry entry){
        var row=new PetDialogCard{Name=entry.Id,AccessibleName=entry.Subject,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right,Height=72,
            Margin=new Padding(0,0,0,8),Padding=new Padding(14,8,10,8),BackColor=PetDialogTheme.Rail,Outline=false};
        var line=Grid(5);line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,83));line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,15));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,38));line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,38));
        var due=new DateTime(entry.DueUtc,DateTimeKind.Utc).ToLocalTime();
        string day=due.Date==renderedDay?"今天":due.Date==renderedDay.AddDays(1)?"明天":due.Date==renderedDay.AddDays(-1)?"昨天":due.ToString("MM-dd");
        var times=Grid(1,false);times.RowStyles.Add(new RowStyle(SizeType.Percent,61));times.RowStyles.Add(new RowStyle(SizeType.Percent,39));
        var at=new PetHeading{Text=entry.Paused?"—":due.ToString("HH:mm")};LabelStyle(at,clockFont,entry.Paused?PetDialogTheme.Muted:PetDialogTheme.Lavender);times.Controls.Add(at,0,0);
        var when=Caption(entry.Paused?"已暂停":day);times.Controls.Add(when,0,1);line.Controls.Add(times,0,0);
        var divider=new Panel{Width=1,Height=30,Anchor=AnchorStyles.Left,Margin=Padding.Empty,BackColor=PetDialogTheme.Line};line.Controls.Add(divider,1,0);
        var words=Grid(1,false);words.RowStyles.Add(new RowStyle(SizeType.Percent,55));words.RowStyles.Add(new RowStyle(SizeType.Percent,45));
        var name=new PetHeading{Text=entry.Subject};LabelStyle(name,itemFont,entry.Paused?PetDialogTheme.Muted:PetDialogTheme.Ink);tips.SetToolTip(name,entry.Subject);words.Controls.Add(name,0,0);
        var repeat=Caption(entry.DailyTime!=null?"每天 "+entry.DailyTime:entry.EveryMinutes==0?"仅提醒一次":
            entry.EveryMinutes%60==0?"每 "+entry.EveryMinutes/60+" 小时":"每 "+entry.EveryMinutes+" 分钟");
        words.Controls.Add(repeat,0,1);line.Controls.Add(words,2,0);
        var pause=RowButton(entry.Paused?"恢复":"暂停",entry.Subject,entry.Paused?"play":"pause");pause.Name="pause";
        var remove=RowButton("删除",entry.Subject,"remove");remove.Name="remove";
        pause.Click+=delegate{Change(()=>reminders.SetPaused(entry,!entry.Paused,DateTime.UtcNow));};
        remove.Click+=delegate{Change(()=>reminders.Remove(entry));};
        line.Controls.Add(pause,3,0);line.Controls.Add(remove,4,0);row.Controls.Add(line);return row;
    }
    private Button RowButton(string action,string subjectText,string glyph){
        var b=new ReminderGlyph(glyph){AccessibleName=action+" · "+subjectText,Size=new Size(32,32),Anchor=AnchorStyles.Right,Margin=Padding.Empty};
        tips.SetToolTip(b,action);return b;
    }
    private void Change(Action edit){
        try{edit();}catch(Exception ex){summary.Text=ex.Message;}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape && editing){ShowEditor(false);return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            reminders.Changed-=Reload;dateTick.Dispose();tips.Dispose();
        }
        base.Dispose(disposing);
        if(disposing){if(journalIcon!=null)journalIcon.Dispose();ui.Dispose();small.Dispose();title.Dispose();itemFont.Dispose();clockFont.Dispose();}
    }

    private sealed class ReminderChoice : RadioButton{
        internal ReminderChoice(){Appearance=Appearance.Button;FlatStyle=FlatStyle.Flat;Cursor=Cursors.Hand;DoubleBuffered=true;FlatAppearance.BorderSize=0;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(PetDialogTheme.Surface);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Checked || (Focused && ShowFocusCues)){
                using(var path=PetDialogTheme.Rounded(Rectangle.Inflate(ClientRectangle,-1,-1),8))using(var brush=new SolidBrush(PetDialogTheme.Selected)){
                    if(Checked)g.FillPath(brush,path);if(Focused && ShowFocusCues)using(var p=new Pen(PetDialogTheme.Lavender))g.DrawPath(p,path);
                }
            }
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,Checked?PetDialogTheme.Ink:PetDialogTheme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        }
    }
    private sealed class ReminderGlyph : Button{
        private readonly string symbol;private bool hot;
        internal ReminderGlyph(string glyph){symbol=glyph;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;DoubleBuffered=true;Cursor=Cursors.Hand;}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(PetDialogTheme.Rail);g.SmoothingMode=SmoothingMode.AntiAlias;
            var rect=Rectangle.Inflate(ClientRectangle,-1,-1);
            if(rect.Width<=0 || rect.Height<=0)return;
            using(var shape=PetDialogTheme.Rounded(rect,Height/3))using(var fill=new SolidBrush(hot?PetDialogTheme.Hover:PetDialogTheme.Surface)){
                g.FillPath(fill,shape);if(Focused && ShowFocusCues)using(var p=new Pen(PetDialogTheme.Lavender))g.DrawPath(p,shape);
            }
            var state=g.Save();g.TranslateTransform(Width/2f,Height/2f);g.ScaleTransform(Width/32f,Height/32f);
            using(var pen=new Pen(symbol=="remove" && hot?PetDialogTheme.Blush:PetDialogTheme.Muted,1.5f)){
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                if(symbol=="remove"){
                    g.DrawLine(pen,-6,-4,6,-4);g.DrawLine(pen,-2,-6,2,-6);g.DrawLines(pen,new[]{new Point(-4,-2),new Point(-3,6),new Point(3,6),new Point(4,-2)});
                    g.DrawLine(pen,-1,-1,-1,3);g.DrawLine(pen,1,-1,1,3);
                }else if(symbol=="play")g.DrawPolygon(pen,new[]{new Point(-3,-5),new Point(5,0),new Point(-3,5)});
                else{pen.Width=2.1f;g.DrawLine(pen,-2.7f,-5,-2.7f,5);g.DrawLine(pen,2.7f,-5,2.7f,5);}
            }g.Restore(state);
        }
    }
}

