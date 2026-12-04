using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed class PetShortcutEditor : Form
{
    private readonly PetShortcutCatalog catalog;
    private readonly List<PetShortcutItem> chosen;
    private readonly PetScrollList available=new PetScrollList(),pinned=new PetScrollList();
    private readonly TextBox search=new PetSearchInput();
    internal bool PixelSkin;
    private readonly PetDialogButton add=Button("添加"),remove=Button("移除"),up=Button("上移"),down=Button("下移");
    private readonly Label count=new Label(),message=new Label();
    private readonly Font ui=new Font("Microsoft YaHei UI",10),detail=new Font("Microsoft YaHei UI",8);
    private static PetDialogButton Button(string caption){return new PetDialogButton{Text=caption,AutoSize=true};}
    internal PetShortcutEditor(PetShortcutCatalog source,string current,Func<string,bool> apply)
    {
        catalog=source;chosen=catalog.Read(current);
        Font=ui;Text="曳尔沐 · 自定义快捷按钮";StartPosition=FormStartPosition.CenterScreen;ShowInTaskbar=true;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(620,463);MinimumSize=new Size(570,450);
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=6,Padding=new Padding(14,8,14,10)};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        foreach(int h in new[]{27,40,0,42,26,40})grid.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        grid.Controls.Add(new Label{Text="可添加的功能",Dock=DockStyle.Fill},0,0);count.Dock=DockStyle.Fill;grid.Controls.Add(count,1,0);
        search.AccessibleName="搜索功能或分类";
        grid.Controls.Add(new PetShortcutSearch(search){Dock=DockStyle.Fill,Margin=new Padding(2,1,6,5)},0,1);
        grid.Controls.Add(new Label{Text="按这里的顺序显示",TextAlign=ContentAlignment.MiddleLeft,ForeColor=PetDialogTheme.Muted,Dock=DockStyle.Fill},1,1);
        AddList(grid,available,"可添加的功能",0);AddList(grid,pinned,"我的快捷按钮",1);
        var left=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};left.Controls.Add(add);grid.Controls.Add(left,0,3);
        var right=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};right.Controls.AddRange(new Control[]{remove,up,down});grid.Controls.Add(right,1,3);
        message.Dock=DockStyle.Fill;message.ForeColor=PetDialogTheme.Muted;message.Text="「＋」和「更多功能」始终可用。";grid.Controls.Add(message,0,4);grid.SetColumnSpan(message,2);
        var defaults=Button("恢复默认");var cancel=Button("取消");var save=Button("保存");save.Tone=PetButtonTone.Primary;
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
        bottom.Controls.AddRange(new Control[]{save,cancel,defaults});grid.Controls.Add(bottom,0,5);grid.SetColumnSpan(bottom,2);
        Controls.Add(grid);PetDialogTheme.AddHeading(this,"自定义快捷按钮","\uE713");PetDialogTheme.Apply(this);
        search.BorderStyle=BorderStyle.None;
        available.BackColor=pinned.BackColor=PetDialogTheme.Surface;
        cancel.Click+=delegate{Close();};CancelButton=cancel;
        save.Click+=delegate{if(apply(String.Join(",",chosen.Select(x=>x.Id))))Close();else message.Text="保存失败，调整仍在这里，可以重试。";};
        defaults.Click+=delegate{chosen.Clear();chosen.AddRange(catalog.Read(PetShortcutCatalog.DefaultOrder));RefreshLists(null,null);};
        add.Click+=delegate{AddSelected();};remove.Click+=delegate{RemoveSelected();};
        up.Click+=delegate{MoveSelected(-1);};down.Click+=delegate{MoveSelected(1);};
        available.DoubleClick+=delegate{AddSelected();};pinned.DoubleClick+=delegate{RemoveSelected();};
        available.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;AddSelected();}};
        pinned.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Delete){e.SuppressKeyPress=true;RemoveSelected();}};
        available.SelectedIndexChanged+=delegate{EnableActions();};pinned.SelectedIndexChanged+=delegate{EnableActions();};
        search.TextChanged+=delegate{RefreshAvailable(null);EnableActions();};
        Deactivate+=delegate{if(TopMost)TopMost=false;};RefreshLists(null,null);
    }
    private void AddList(TableLayoutPanel grid,PetScrollList list,string name,int col){
        list.AccessibleName=name;list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=43;
        list.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0 || e.Index>=list.Items.Count)return;
            var item=(PetShortcutItem)list.Items[e.Index];bool selected=(e.State&DrawItemState.Selected)!=0;
            using(var fill=new SolidBrush(selected?PetDialogTheme.Selected:PetDialogTheme.Surface))e.Graphics.FillRectangle(fill,e.Bounds);
            var b=Rectangle.Inflate(e.Bounds,-6,0);int line=(int)(b.Height*.56);
            var g=e.Graphics;var state=g.Save();float size=Math.Min(b.Height*.73f,38*g.DpiX/96);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TranslateTransform(b.Left,b.Top+(b.Height-size)/2);g.ScaleTransform(size/40,size/40);
            PetQuickActions.DrawStyledButton(g,item,false,false,PixelSkin);g.Restore(state);
            int inset=(int)Math.Ceiling(size+7);b.X+=inset;b.Width=Math.Max(1,b.Width-inset);
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(e.Graphics,item.Title,ui,new Rectangle(b.X,b.Y,b.Width,line),PetDialogTheme.Ink,flags);
            TextRenderer.DrawText(e.Graphics,item.Group,detail,new Rectangle(b.X,b.Y+line,b.Width,b.Height-line),PetDialogTheme.Muted,flags);
        };
        var host=new PetListScroll(list,PetDialogTheme.Surface){Margin=new Padding(2,2,5,2)};grid.Controls.Add(host,col,2);
    }
    private void RefreshAvailable(PetShortcutItem focus){
        string query=search.Text.Trim();available.BeginUpdate();
        try{available.Items.Clear();foreach(var item in catalog.Options)
            if(!chosen.Contains(item) && (item.Title+" "+item.Group).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)available.Items.Add(item);
            if(focus!=null)available.SelectedItem=focus;
        }finally{available.EndUpdate();}
        available.Invalidate();
    }
    private void RefreshLists(PetShortcutItem pick,PetShortcutItem candidate){
        pinned.BeginUpdate();
        try{pinned.Items.Clear();pinned.Items.AddRange(chosen.ToArray());if(pick!=null)pinned.SelectedItem=pick;}
        finally{pinned.EndUpdate();}
        RefreshAvailable(candidate);count.Text="我的快捷按钮 · "+chosen.Count;EnableActions();
    }
    private void EnableActions(){
        int i=pinned.SelectedIndex;add.Enabled=available.SelectedItem!=null;remove.Enabled=i>=0;up.Enabled=i>0;down.Enabled=i>=0 && i+1<chosen.Count;
    }
    private void AddSelected(){var item=available.SelectedItem as PetShortcutItem;if(item==null)return;chosen.Add(item);RefreshLists(item,null);}
    private void RemoveSelected(){var item=pinned.SelectedItem as PetShortcutItem;if(item==null)return;int pos=pinned.SelectedIndex;chosen.Remove(item);
        RefreshLists(chosen.Count==0?null:chosen[Math.Min(pos,chosen.Count-1)],item);}
    private void MoveSelected(int offset){int i=pinned.SelectedIndex,j=i+offset;if(i<0||j<0||j>=chosen.Count)return;var item=chosen[i];
        chosen.RemoveAt(i);chosen.Insert(j,item);RefreshLists(item,null);}
    protected override void Dispose(bool disposing){base.Dispose(disposing);if(disposing){detail.Dispose();ui.Dispose();}}
}

internal sealed class PetShortcutSearch : Panel
{
    private readonly TextBox input;
    internal PetShortcutSearch(TextBox input){
        this.input=input;DoubleBuffered=true;ResizeRedraw=true;Controls.Add(input);
        input.GotFocus+=delegate{Invalidate();};input.LostFocus+=delegate{Invalidate();};
        MouseDown+=delegate{input.Focus();};
    }
    protected override void OnLayout(LayoutEventArgs e){
        base.OnLayout(e);if(input==null)return;
        int inset=(int)(Height*.96);
        input.SetBounds(inset,Math.Max(1,(Height-input.PreferredHeight)/2),Math.Max(1,Width-inset-Height/3),input.PreferredHeight);
    }
    protected override void OnPaintBackground(PaintEventArgs e){
        var g=e.Graphics;g.Clear(PetDialogTheme.Ground);if(Width<2||Height<2)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=PetDialogTheme.Rounded(new Rectangle(1,1,Width-3,Height-3),Height/2))
        using(var fill=new SolidBrush(PetDialogTheme.Surface))
        using(var rim=new Pen(input.Focused?PetDialogTheme.Lavender:PetDialogTheme.Line)){
            g.FillPath(fill,path);g.DrawPath(rim,path);
        }
        float u=Height/32f;
        using(var p=new Pen(PetDialogTheme.Muted,1.5f*u)){p.StartCap=p.EndCap=LineCap.Round;
            g.DrawEllipse(p,11*u,10*u,9*u,9*u);g.DrawLine(p,19*u,18*u,23*u,22*u);}
    }
}

internal sealed class PetSearchInput : TextBox
{
    private bool composing;
    protected override void WndProc(ref Message m){
        const int Paint=0x0f,PrintClient=0x318,StartComposition=0x10d,EndComposition=0x10e;
        if(m.Msg==StartComposition){composing=true;Invalidate();}
        if(m.Msg==EndComposition){composing=false;Invalidate();}
        base.WndProc(ref m);
        if((m.Msg!=Paint && m.Msg!=PrintClient)||TextLength!=0||composing||!IsHandleCreated)return;
        using(var g=m.Msg==PrintClient && m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):Graphics.FromHwnd(Handle)){
            var area=ClientRectangle;area.X+=3;area.Width=Math.Max(0,area.Width-3);
            TextRenderer.DrawText(g,"搜索功能或分类",Font,area,PetDialogTheme.Muted,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
    }
}
