using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// Keep native menu items for keyboard navigation, accessibility, dismissal and command dispatch.
internal sealed class PetMoreMenuStyle : ToolStripProfessionalRenderer, IDisposable
{
    internal sealed class Category {
        internal string Glyph,Hint;
    }
    internal static void Section(ToolStripMenuItem parent,string name)
    {
        parent.DropDownItems.Add(new ToolStripSeparator{Text=name,AccessibleName=name,AccessibleRole=AccessibleRole.StaticText});
    }
    private const TextFormatFlags Flags=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
        TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
    private Font body,title,caption,icons;
    private float scale;
    private int Px(int value){return (int)Math.Round(value*scale);}
    internal void Attach(ToolStripDropDown popup)
    {
        popup.Renderer=this;popup.BackColor=PetDialogTheme.Rail;popup.ForeColor=PetDialogTheme.Ink;
        var list=popup as ToolStripDropDownMenu;
        if(list!=null){list.ShowImageMargin=false;list.ShowCheckMargin=false;}
        popup.SizeChanged+=delegate{RoundWindow(popup);};
        foreach(var item in popup.Items.OfType<ToolStripMenuItem>())
            if(item.HasDropDownItems)Attach(item.DropDown);
        if(!(popup is PetPopupMenu))popup.Opening+=delegate{LayoutRows(popup);};
    }
    internal void Begin(ToolStripDropDown root,Rectangle monitor)
    {
        float next=LayerWindow.DisplayScale(monitor);
        if(scale!=next){
            Dispose();scale=next;
            body=Face(14,FontStyle.Regular);title=Face(15,FontStyle.Bold);caption=Face(12,FontStyle.Regular);
            icons=new Font("Segoe MDL2 Assets",17*scale,GraphicsUnit.Pixel);
        }
        LayoutRows(root);
    }
    private Font Face(int pixels,FontStyle style){return new Font("Microsoft YaHei UI",pixels*scale,style,GraphicsUnit.Pixel);}
    private void LayoutRows(ToolStripDropDown popup)
    {
        if(body==null)return;
        bool root=popup is PetPopupMenu;
        int width=Px(root?234:168);
        foreach(ToolStripItem item in popup.Items){
            var category=item.Tag as Category;
            string label=category==null?item.Text:category.Hint;
            var font=category==null?body:caption;
            int textWidth=TextRenderer.MeasureText(label,font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding).Width;
            width=Math.Max(width,textWidth+Px(category==null?50:75));
        }
        popup.SuspendLayout();
        try{
            // ToolStripDropDownMenu measures native text columns even for explicitly sized rows.
            popup.MinimumSize=new Size(width+Px(12),0);
            popup.Padding=new Padding(Px(6),Px(6),Px(6),Px(6));
            foreach(ToolStripItem item in popup.Items){
                int height=item.Tag is Category?49:item is ToolStripSeparator?(item.Text.Length==0?9:25):31;
                item.AutoSize=false;item.Margin=new Padding(Px(6),0,Px(6),0);item.Padding=Padding.Empty;
                item.Size=new Size(width,Px(height));
            }
        }finally{popup.ResumeLayout(true);}
        RoundWindow(popup);
    }
    private void RoundWindow(ToolStripDropDown popup)
    {
        if(body==null || popup.Width<2 || popup.Height<2)return;
        using(var path=PetDialogTheme.Rounded(popup.ClientRectangle,Px(12))){
            var old=popup.Region;popup.Region=new Region(path);if(old!=null)old.Dispose();
        }
    }
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(PetDialogTheme.Rail);}
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if(body==null)return;
        var r=e.ToolStrip.ClientRectangle;r.Width--;r.Height--;
        if(r.Width<2 || r.Height<2)return;
        var state=e.Graphics.Save();e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=PetDialogTheme.Rounded(r,Px(12)))
        using(var rim=new Pen(Color.FromArgb(103,96,122),Math.Max(1,scale)))e.Graphics.DrawPath(rim,path);
        e.Graphics.Restore(state);
    }
    private void Label(Graphics g,string text,Font font,Color ink,int x,int y,int w,int h)
    {
        TextRenderer.DrawText(g,text,font,new Rectangle(x,y,Math.Max(1,w),Math.Max(1,h)),ink,Flags);
    }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        if(body==null)return;
        int w=e.Item.Width,h=e.Item.Height,x=Px(10),y=h/2;
        if(e.Item.Text.Length>0){
            int label=TextRenderer.MeasureText(e.Graphics,e.Item.Text,caption,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;
            TextRenderer.DrawText(e.Graphics,e.Item.Text,caption,new Rectangle(x,0,w-x,h),PetDialogTheme.Lavender,
                TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            x+=label+Px(10);
        }
        if(x<w-Px(10))using(var line=new Pen(PetDialogTheme.Line,Math.Max(1,scale)))e.Graphics.DrawLine(line,x,y,w-Px(10),y);
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var item=e.Item as ToolStripMenuItem;
        if(item==null || body==null)return;
        int w=item.Width,h=item.Height;
        if(w<3 || h<3)return;
        var g=e.Graphics;var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var ground=new SolidBrush(PetDialogTheme.Rail))g.FillRectangle(ground,0,0,w,h);
        var category=item.Tag as Category;
        bool hot=item.Enabled && (item.Selected || (item.HasDropDownItems && item.DropDown.Visible));
        Color ink=item.Enabled?PetDialogTheme.Ink:Color.FromArgb(155,149,172);
        if(hot){
            using(var path=PetDialogTheme.Rounded(new Rectangle(1,1,w-2,h-2),Px(8)))
            using(var fill=new SolidBrush(PetDialogTheme.Selected))g.FillPath(fill,path);
        }
        if(category!=null){
            int side=Px(31),x=Px(8),y=(h-side)/2;
            var tile=new Rectangle(x,y,side,side);
            using(var path=PetDialogTheme.Rounded(tile,Px(10)))
            using(var fill=new SolidBrush(hot?PetDialogTheme.Hover:PetDialogTheme.Surface))g.FillPath(fill,path);
            TextRenderer.DrawText(g,category.Glyph,icons,tile,PetDialogTheme.Lavender,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            x=Px(49);
            Label(g,item.Text,title,ink,x,Px(4),w-x-Px(24),Px(23));
            Label(g,category.Hint,caption,PetDialogTheme.Muted,x,Px(26),w-x-Px(23),Px(18));
        }else{
            Label(g,item.Text,body,ink,Px(10),0,w-Px(43),h);
        }
        int right=w-Px(15),mid=h/2;
        using(var pen=new Pen(item.Enabled?PetDialogTheme.Lavender:ink,Math.Max(1.3f,1.5f*scale))){
            pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
            if(item.HasDropDownItems){
                bool left=item.DropDown.Visible && item.DropDown.Right<=item.Owner.Left+Px(2);
                int dx=left?-Px(2):Px(2);
                g.DrawLines(pen,new[]{new Point(right-dx,mid-Px(4)),new Point(right+dx,mid),new Point(right-dx,mid+Px(4))});
            }else if(item.Checked || item.Tag is Func<bool> || item.AccessibleRole==AccessibleRole.CheckButton){
                var box=new Rectangle(right-Px(7),mid-Px(7),Px(14),Px(14));
                using(var path=PetDialogTheme.Rounded(box,Px(4))){
                    if(item.Checked){
                        using(var fill=new SolidBrush(PetDialogTheme.Lavender))g.FillPath(fill,path);
                        pen.Color=PetDialogTheme.Ground;
                        g.DrawLines(pen,new[]{new Point(right-Px(4),mid),new Point(right-Px(1),mid+Px(3)),new Point(right+Px(4),mid-Px(3))});
                    }else{pen.Color=Color.FromArgb(123,115,143);g.DrawPath(pen,path);}
                }
            }
        }
        g.Restore(state);
    }
    // The menu row paints its text and indicators together; native scroll buttons keep their arrows.
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){if(!(e.Item is ToolStripMenuItem))base.OnRenderItemText(e);}
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){if(!(e.Item is ToolStripMenuItem)){e.ArrowColor=PetDialogTheme.Lavender;base.OnRenderArrow(e);}}
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){}
    public void Dispose(){foreach(var font in new[]{body,title,caption,icons})if(font!=null)font.Dispose();}
}
