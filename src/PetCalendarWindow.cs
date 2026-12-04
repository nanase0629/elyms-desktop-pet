using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

internal sealed class PetCalendarWindow : Form
{
    private readonly CompanionMemory memory;
    private readonly Func<DateTime> today;
    private readonly Func<DateGesture,bool> play;
    private readonly Action bundle;
    private readonly Label month=new PetHeading(),heading=new PetHeading(),detail=new PetHeading(),note=new PetHeading();
    private readonly DayButton[] cells=new DayButton[42];
    private readonly PetShelfChoice kind=new PetShelfChoice(),repeat=new PetShelfChoice();
    private readonly PetDialogButton byDay=(PetDialogButton)Button("所选日期"),all=(PetDialogButton)Button("我的日期");
    private readonly ListBox entries=new ListBox{IntegralHeight=false,AccessibleName="日期事项"};
    private readonly TextBox nameBox=new TextBox{MaxLength=60,AccessibleName="日期名称"};
    private readonly DateTimePicker dateBox=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="yyyy 年 MM 月 dd 日",AccessibleName="日期"};
    private readonly Button preview=Button("播放节日动作"),extra=Button("圣诞套装"),edit=Button("编辑"),remove=Button("删除"),mute=Button("关闭当天祝福");
    private readonly TableLayoutPanel agenda=Rows(),editor=Rows();
    private readonly Font strong=new Font("Microsoft YaHei UI",14,FontStyle.Bold),uiFont=new Font("Microsoft YaHei UI",9.5f);
    private readonly Timer timer=new Timer{Interval=15000};
    private readonly Icon petIcon;
    private DateTime selected,renderedToday;
    private bool filling,editing,allDates;
    private string editingId;
    internal PetCalendarWindow(CompanionMemory ledger,Func<DateTime> localDay,Func<DateGesture,bool> start,Action openBundle){
        memory=ledger;today=localDay;play=start;bundle=openBundle;selected=today().Date;
        Text="曳尔沐 · 陪伴日历";StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;
        AutoScaleDimensions=new SizeF(96,96);Font=uiFont;ClientSize=new Size(756,452);MinimumSize=new Size(728,480);DoubleBuffered=true;
        dateBox.MinDate=new DateTime(1901,1,1);dateBox.MaxDate=new DateTime(2100,12,31);
        using(var s=typeof(PetCalendarWindow).Assembly.GetManifestResourceStream("Journal.ico"))if(s!=null){petIcon=new Icon(s);Icon=petIcon;}
        var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=2,RowCount=1};
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,59));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,41));
        var left=Rows();left.Padding=new Padding(0,0,14,0);
        var nav=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,Margin=Padding.Empty};
        nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foreach(int w in new[]{40,58,40})nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,w));
        month.Font=strong;month.TextAlign=ContentAlignment.MiddleLeft;month.Dock=DockStyle.Fill;
        nav.Controls.Add(month,0,0);var prev=Button("‹");prev.AccessibleName="上个月";var next=Button("›");next.AccessibleName="下个月";var current=Button("今天");
        nav.Controls.Add(prev,1,0);nav.Controls.Add(current,2,0);nav.Controls.Add(next,3,0);
        prev.Click+=delegate{MoveMonth(-1);};next.Click+=delegate{MoveMonth(1);};current.Click+=delegate{SelectDay(today());};
        Row(left,nav,48);
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,ColumnCount=7,RowCount=7};
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,29));
        for(int i=0;i<7;i++){grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/7));var label=new Label{Text="一二三四五六日"[i].ToString(),TextAlign=ContentAlignment.MiddleCenter,Dock=DockStyle.Fill,ForeColor=PetDialogTheme.Muted};grid.Controls.Add(label,i,0);}
        for(int i=0;i<6;i++)grid.RowStyles.Add(new RowStyle(SizeType.Percent,100f/6));
        for(int i=0;i<cells.Length;i++){var cell=new DayButton();cells[i]=cell;grid.Controls.Add(cell,i%7,1+i/7);cell.Click+=delegate{SelectDay(cell.Day);};}
        Row(left,grid,0);root.Controls.Add(left,0,0);
        var side=Rows();side.Padding=new Padding(13,8,11,8);side.BackColor=PetDialogTheme.Rail;root.Controls.Add(side,1,0);
        heading.Dock=DockStyle.Fill;heading.Font=strong;heading.TextAlign=ContentAlignment.MiddleLeft;Row(side,heading,40);
        var content=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};content.Controls.Add(agenda);content.Controls.Add(editor);Row(side,content,0);
        Row(agenda,Buttons(byDay,all),36);byDay.Click+=delegate{SetScope(false);};all.Click+=delegate{SetScope(true);};
        entries.DrawMode=DrawMode.OwnerDrawFixed;entries.ItemHeight=38;entries.DrawItem+=PaintItem;
        Row(agenda,entries,0);Row(agenda,detail,44);Row(agenda,preview,34);Row(agenda,extra,34);Row(agenda,mute,32);
        var add=Button("＋ 添加日期");((PetDialogButton)add).Tone=PetButtonTone.Primary;
        Row(agenda,Buttons(add,edit,remove),40);
        entries.SelectedIndexChanged+=delegate{UpdateDetail();};
        preview.Click+=delegate{var e=Selected;if(e!=null && !play(e.Gesture))detail.Text="请先显示桌宠并恢复播放。";};
        extra.Click+=delegate{if(Selected!=null && Selected.Christmas)bundle();};
        mute.Click+=delegate{var e=Selected;if(e!=null && !memory.MuteDate(e.Id,!memory.DatesBook.Muted.Contains(e.Id)))detail.Text=memory.Error;};
        add.Click+=delegate{BeginEdit(null);};edit.Click+=delegate{if(Selected!=null)BeginEdit(memory.DatesBook.Dates.FirstOrDefault(d=>d.Id==Selected.Id));};
        remove.Click+=delegate{var e=Selected;if(e!=null && e.Personal && PetDialogTheme.Confirm(this,"删除日期","删除「"+e.Title+"」以后，这个日期将不再送出祝福。","删除") && !memory.RemoveDate(e.Id))detail.Text=memory.Error;};
        Row(editor,Caption("名称"),24);Row(editor,nameBox,34);Row(editor,Caption("类别"),24);Row(editor,kind,34);
        kind.Items.AddRange(PetCalendar.Kinds);Row(editor,Caption("起始日期"),24);Row(editor,dateBox,34);
        Row(editor,Caption("重复"),24);Row(editor,repeat,34);repeat.Items.AddRange(PetCalendar.Repeats);Row(editor,note,0);
        var cancel=Button("取消");var save=Button("保存日期");((PetDialogButton)save).Tone=PetButtonTone.Primary;Row(editor,Buttons(cancel,save),40);
        repeat.SelectedIndexChanged+=delegate{EditorHint();};dateBox.ValueChanged+=delegate{EditorHint();};
        cancel.Click+=delegate{EndEdit();};save.Click+=delegate{
            string id;if(!memory.TrySaveDate(editingId,nameBox.Text,dateBox.Value.Date,kind.SelectedIndex,repeat.SelectedIndex,out id)){
                note.Text=String.IsNullOrWhiteSpace(nameBox.Text)?"请填写日期名称。":memory.Error??"日期无法保存，请检查日期与重复方式。";return;}
            if(!memory.DatesOn(selected).Any(x=>x.Id==id))selected=dateBox.Value.Date;
            allDates=false;EndEdit();RefreshList(id);
        };
        Controls.Add(root);PetDialogTheme.Apply(this);nameBox.BorderStyle=BorderStyle.None;editor.Visible=false;
        detail.ForeColor=note.ForeColor=PetDialogTheme.Muted;detail.TextAlign=note.TextAlign=ContentAlignment.MiddleLeft;
        memory.CalendarChanged+=Reload;memory.WardrobeChanged+=Reload;
        timer.Tick+=delegate{if(renderedToday!=today().Date)Reload();};timer.Start();
        Deactivate+=delegate{if(TopMost)TopMost=false;};Reload();
    }
    private PetCalendar.Occasion Selected {get{return entries.SelectedItem as PetCalendar.Occasion;}}
    private static Button Button(string title){return new PetDialogButton{Text=title,Dock=DockStyle.Fill,Margin=new Padding(2),MinimumSize=new Size(22,24),AutoEllipsis=true};}
    private void SetScope(bool showAll){allDates=showAll;RefreshList(null);}
    private void PaintItem(object sender,DrawItemEventArgs e){
        if(e.Index<0 || e.Index>=entries.Items.Count)return;
        var item=(PetCalendar.Occasion)entries.Items[e.Index];var r=Rectangle.Inflate(e.Bounds,-3,-2);
        var g=e.Graphics;using(var clear=new SolidBrush(entries.BackColor))g.FillRectangle(clear,e.Bounds);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var p=PetDialogTheme.Rounded(r,7))
        using(var fill=new SolidBrush((e.State&DrawItemState.Selected)!=0?PetDialogTheme.Selected:PetDialogTheme.Rail))g.FillPath(fill,p);
        int dot=Math.Max(5,r.Height/5);using(var b=new SolidBrush(item.Personal?PetDialogTheme.Blush:PetDialogTheme.Lavender))
            g.FillEllipse(b,r.Left+8,r.Top+(r.Height-dot)/2,dot,dot);
        TextRenderer.DrawText(g,item.Label,Font,new Rectangle(r.X+21,r.Y,r.Width-24,r.Height),PetDialogTheme.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    }
    private static Label Caption(string value){return new PetHeading{Text=value,Dock=DockStyle.Fill,ForeColor=PetDialogTheme.Muted,TextAlign=ContentAlignment.MiddleLeft};}
    private static TableLayoutPanel Rows(){return new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,Margin=Padding.Empty};}
    private static void Row(TableLayoutPanel panel,Control c,int height){
        int i=panel.RowStyles.Count;panel.RowCount=i+1;panel.RowStyles.Add(new RowStyle(height==0?SizeType.Percent:SizeType.Absolute,height==0?100:height));
        c.Dock=DockStyle.Fill;panel.Controls.Add(c,0,i);
    }
    private static Control Buttons(params Button[] buttons){
        var row=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=buttons.Length,Margin=Padding.Empty};
        for(int i=0;i<buttons.Length;i++){row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/buttons.Length));row.Controls.Add(buttons[i],i,0);}return row;
    }
    private void MoveMonth(int delta){
        var m=selected.AddMonths(delta);if(m.Year>=1901 && m.Year<=2100)SelectDay(m);
    }
    private void SelectDay(DateTime date){
        if(date.Year<1901 || date.Year>2100)return;
        selected=date.Date;if(editing)dateBox.Value=selected;else allDates=false;Reload();
    }
    private void Reload(){
        renderedToday=today().Date;month.Text=selected.ToString("yyyy 年 M 月");
        DateTime first=new DateTime(selected.Year,selected.Month,1);first=first.AddDays(-(((int)first.DayOfWeek+6)%7));
        for(int i=0;i<42;i++){
            var d=first.AddDays(i);var hits=memory.DatesOn(d);cells[i].Set(d,d==selected,d==renderedToday,d.Month==selected.Month,hits);
        }
        if(!editing)RefreshList(Selected==null?null:Selected.Id);
    }
    private void RefreshList(string keep){
        filling=true;entries.BeginUpdate();entries.Items.Clear();
        byDay.Tone=allDates?PetButtonTone.Normal:PetButtonTone.Primary;all.Tone=allDates?PetButtonTone.Primary:PetButtonTone.Normal;all.Invalidate();byDay.Invalidate();
        var items=allDates?memory.DatesBook.Dates.OrderBy(x=>x.Start).Select(PetCalendar.Personal).ToArray():memory.DatesOn(selected);
        entries.Items.AddRange(items);
        if(items.Length>0)entries.SelectedIndex=Math.Max(0,Array.FindIndex(items,x=>x.Id==keep));
        entries.EndUpdate();filling=false;UpdateDetail();
    }
    private void UpdateDetail(){
        if(filling || editing)return;
        var e=Selected;heading.Text=allDates?"我的日期":selected.ToString("M 月 d 日 · ddd",CultureInfo.GetCultureInfo("zh-CN"));
        detail.Text=e==null?(allDates?"还没有自定义日期。":"这一天还没有事项。"):"节日动作 · "+PetCalendar.Gestures[(int)e.Gesture];
        if(e!=null && e.Personal){var d=memory.DatesBook.Dates.First(x=>x.Id==e.Id);detail.Text=d.Start+"  ·  "+PetCalendar.Repeats[d.Repeat]+"\n"+detail.Text;}
        bool hasBundle=e!=null && e.Christmas;
        preview.Enabled=mute.Enabled=e!=null;edit.Enabled=remove.Enabled=e!=null && e.Personal;extra.Visible=hasBundle;
        agenda.RowStyles[4].Height=hasBundle?34:0;extra.Text=memory.HasChristmas?"播放已购圣诞套装":"查看圣诞套装 · "+memory.GearPrice(PetGear.Christmas)+" 方斯";
        mute.Text=e!=null && memory.DatesBook.Muted.Contains(e.Id)?"开启当天祝福":"关闭当天祝福";
    }
    private void BeginEdit(CompanionMemory.CalendarDate e){
        editing=true;editingId=e==null?null:e.Id;heading.Text=e==null?"添加重要日期":"编辑日期";
        DateTime d;if(e==null || !PetCalendar.Parse(e.Start,out d))d=selected;
        dateBox.Value=d;nameBox.Text=e==null?"":e.Title;kind.SelectedIndex=e==null?0:e.Kind;repeat.SelectedIndex=e==null?1:e.Repeat;
        agenda.Visible=false;editor.Visible=true;EditorHint();nameBox.Focus();
    }
    private void EditorHint(){
        if(!editing)return;var d=dateBox.Value.Date;
        note.Text=repeat.SelectedIndex==2?"农历 "+PetCalendar.LunarLabel(d)+(PetCalendar.LunarKey(d)<0?"，逢相同闰月触发。":"，每年这一天送上祝福。"):
            repeat.SelectedIndex==1 && d.Month==2 && d.Day==29?"每逢闰年的 2 月 29 日送上祝福。":"当天打开桌宠时送上祝福。";
    }
    private void EndEdit(){editing=false;editor.Visible=false;agenda.Visible=true;Reload();}
    protected override void Dispose(bool disposing){
        if(disposing){memory.CalendarChanged-=Reload;memory.WardrobeChanged-=Reload;timer.Dispose();}
        base.Dispose(disposing);if(disposing){strong.Dispose();uiFont.Dispose();if(petIcon!=null)petIcon.Dispose();}
    }
    private sealed class DayButton : Button {
        internal DateTime Day;private bool chosen,current,inside;private string title;
        internal DayButton(){Dock=DockStyle.Fill;Margin=new Padding(1);FlatStyle=FlatStyle.Flat;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        internal void Set(DateTime d,bool pick,bool now,bool same,PetCalendar.Occasion[] hits){
            Day=d;chosen=pick;current=now;inside=same;title=hits.Length==0?"":hits[0].Title;
            AccessibleName=PetCalendar.Stamp(d)+" "+String.Join("、",hits.Select(x=>x.Title));Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(PetDialogTheme.Ground);g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=Rectangle.Inflate(ClientRectangle,-1,-1);if(r.Width<5 || r.Height<5)return;
            using(var p=PetDialogTheme.Rounded(r,8)){
                using(var brush=new SolidBrush(chosen?PetDialogTheme.Selected:ClientRectangle.Contains(PointToClient(Cursor.Position))?PetDialogTheme.Hover:PetDialogTheme.Surface))g.FillPath(brush,p);
                if(current || Focused)using(var line=new Pen(PetDialogTheme.Lavender))g.DrawPath(line,p);
            }
            var ink=inside?PetDialogTheme.Ink:Color.FromArgb(134,130,150);
            var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding;
            var n=r;if(title.Length!=0)n.Height=r.Height/2+2;TextRenderer.DrawText(g,Day.Day.ToString(),Font,n,ink,flags);
            if(title.Length!=0)TextRenderer.DrawText(g,title,Font,new Rectangle(r.X,r.Y+n.Height-1,r.Width,r.Height-n.Height),PetDialogTheme.Lavender,flags);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
    }
}
