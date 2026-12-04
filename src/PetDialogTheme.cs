using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class PetDialogTheme
{
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    internal static void RevealUtility(Form form)
    {
        if(!form.Visible)form.Show();
        if(form.WindowState==FormWindowState.Minimized)ShowWindow(form.Handle,9);
        if(!IsWindowVisible(form.Handle))ShowWindow(form.Handle,5);
        form.BringToFront();
        if(TargetWindow.CoveredByTopmost(form.Handle,form.PointToScreen(new Point(form.ClientSize.Width/2,form.ClientSize.Height/2))))
            form.TopMost=true;
        form.BringToFront();form.Activate();
    }
    internal static readonly Color Ground=Color.FromArgb(25,25,35),Rail=Color.FromArgb(33,32,46),
        Surface=Color.FromArgb(40,39,55),Hover=Color.FromArgb(56,52,73),Selected=Color.FromArgb(67,58,91),
        Line=Color.FromArgb(66,62,81),Ink=Color.FromArgb(245,240,251),Muted=Color.FromArgb(192,184,205),
        Lavender=Color.FromArgb(216,198,247),Blush=Color.FromArgb(245,185,200);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr h,string sub,string id);
    internal static void Apply(Form form)
    {
        form.BackColor=Ground;form.ForeColor=Ink;
        form.HandleCreated+=delegate {
            int dark=1,round=2,caption=ColorTranslator.ToWin32(Rail),border=ColorTranslator.ToWin32(Line);
            DwmSetWindowAttribute(form.Handle,20,ref dark,4);DwmSetWindowAttribute(form.Handle,33,ref round,4);
            DwmSetWindowAttribute(form.Handle,35,ref caption,4);DwmSetWindowAttribute(form.Handle,34,ref border,4);
        };
        foreach(Control child in form.Controls)StyleControl(child);
    }
    private static void StyleControl(Control c)
    {
        var text=c as TextBoxBase;var list=c as ListBox;var combo=c as ComboBox;var number=c as NumericUpDown;
        if(text!=null || combo!=null || list!=null || number!=null) {
            c.BackColor=Surface;c.ForeColor=Ink;
            if(list!=null)list.BorderStyle=BorderStyle.None;
            if(text!=null)text.BorderStyle=BorderStyle.FixedSingle;
            if(combo!=null)combo.FlatStyle=FlatStyle.Flat;
            c.HandleCreated+=delegate {SetWindowTheme(c.Handle,"DarkMode_Explorer",null);};
        }
        if(c is CheckBox){c.ForeColor=Ink;((CheckBox)c).FlatStyle=FlatStyle.Flat;}
        foreach(Control child in c.Controls)StyleControl(child);
    }
    internal static GraphicsPath Rounded(Rectangle r,int radius)
    {
        var path=new GraphicsPath();int d=Math.Max(1,Math.Min(2*radius,Math.Min(r.Width,r.Height)));
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    internal static Label Heading(string text,Font font)
    {
        return new PetHeading{Text=text,Font=font,ForeColor=Ink,TextAlign=ContentAlignment.MiddleLeft,Dock=DockStyle.Fill,Margin=Padding.Empty};
    }
    internal static void AddHeading(Form form,string title,string symbol)
    {
        var bar=new Panel{Dock=DockStyle.Top,Height=58,BackColor=Rail,Padding=new Padding(17,9,16,7)};
        var face=new Font("Microsoft YaHei UI",15,FontStyle.Bold);
        var icons=new Font("Segoe MDL2 Assets",16);
        var name=Heading(title,face);name.Padding=new Padding(9,0,0,0);
        var mark=new Label{Text=symbol,Width=36,Dock=DockStyle.Left,Font=icons,ForeColor=Lavender,
            TextAlign=ContentAlignment.MiddleCenter,UseCompatibleTextRendering=false};
        bar.Controls.Add(name);bar.Controls.Add(mark);form.Controls.Add(bar);
        bar.Disposed+=delegate {icons.Dispose();face.Dispose();};
    }
    internal static bool Confirm(IWin32Window owner,string title,string message,string action)
    {
        using(var ui=new Font("Microsoft YaHei UI",10))using(var heading=new Font("Microsoft YaHei UI",14,FontStyle.Bold))
        using(var form=new Form{Text="曳尔沐 · "+title,Font=ui,ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,
            FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
            AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(390,170)}) {
            var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(18,10,18,12)};
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,36));grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,40));grid.Controls.Add(Heading(title,heading),0,0);
            grid.Controls.Add(new Label{Text=message,Dock=DockStyle.Fill,ForeColor=Muted,TextAlign=ContentAlignment.MiddleLeft},0,1);
            var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
            var ok=new PetDialogButton{Text=action,Tone=PetButtonTone.Danger,DialogResult=DialogResult.OK,AutoSize=true};
            var cancel=new PetDialogButton{Text="取消",DialogResult=DialogResult.Cancel};
            bar.Controls.Add(ok);bar.Controls.Add(cancel);grid.Controls.Add(bar,0,2);form.Controls.Add(grid);
            form.AcceptButton=cancel;form.CancelButton=cancel;form.ActiveControl=cancel;Apply(form);
            return form.ShowDialog(owner)==DialogResult.OK;
        }
    }
}

internal sealed class PetHeading : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var rect=new RectangleF(Padding.Left,Padding.Top,Math.Max(0,Width-Padding.Horizontal),Math.Max(0,Height-Padding.Vertical));
        using(var brush=new SolidBrush(ForeColor))
        using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
            e.Graphics.DrawString(Text,Font,brush,rect,fmt);
    }
}
internal enum PetButtonTone { Normal, Primary, Danger }
internal sealed class PetDialogCard : Panel
{
    internal bool Outline=true;
    internal PetDialogCard(){DoubleBuffered=true;}
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(Parent==null?PetDialogTheme.Ground:Parent.BackColor);
        var r=new Rectangle(0,0,Width-1,Height-1);if(r.Width<2 || r.Height<2)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=PetDialogTheme.Rounded(r,Math.Max(8,Padding.Left)))
        using(var fill=new SolidBrush(BackColor))using(var rim=new Pen(PetDialogTheme.Line)){
            g.FillPath(fill,path);if(Outline)g.DrawPath(rim,path);
        }
    }
}
internal sealed class PetDialogButton : Button
{
    internal PetButtonTone Tone;
    private bool hot,down;
    internal PetDialogButton()
    {
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;DoubleBuffered=true;
        MinimumSize=new Size(68,32);Size=new Size(78,32);Padding=new Padding(7,2,7,2);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=down=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(Parent==null?PetDialogTheme.Ground:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        bool primary=Enabled && Tone==PetButtonTone.Primary;
        Color fill=primary?(down?Color.FromArgb(178,157,211):hot?Color.FromArgb(234,220,255):PetDialogTheme.Lavender):
            down?PetDialogTheme.Selected:hot && Enabled?PetDialogTheme.Hover:PetDialogTheme.Surface;
        Color ink=!Enabled?Color.FromArgb(152,144,165):primary?PetDialogTheme.Ground:Tone==PetButtonTone.Danger?PetDialogTheme.Blush:PetDialogTheme.Ink;
        var r=Rectangle.Inflate(ClientRectangle,-1,-1);
        using(var path=PetDialogTheme.Rounded(r,Math.Max(4,Height/4)))using(var brush=new SolidBrush(fill)){
            g.FillPath(brush,path);
            if(Focused && ShowFocusCues)using(var pen=new Pen(primary?PetDialogTheme.Selected:PetDialogTheme.Lavender,2))g.DrawPath(pen,path);
        }
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var brush=new SolidBrush(ink))
        using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
            g.DrawString(Text,Font,brush,r,fmt);
    }
}
