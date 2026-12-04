using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class PetShopCatalogCard : Button
{
    internal readonly PetShopProduct Product;
    private readonly Font small;
    private string status;
    private bool selected,hot;
    internal static Color Accent(ShopSection section){
        return section==ShopSection.Interface?Color.FromArgb(158,224,211):
            section==ShopSection.Action?PetDialogTheme.Lavender:Color.FromArgb(246,184,196);
    }
    internal PetShopCatalogCard(PetShopProduct product,Font caption){
        Product=product;small=caption;Text=product.Name;AccessibleName=Text;DoubleBuffered=true;
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Dock=DockStyle.Fill;
        Margin=new Padding(0,0,0,4);Cursor=Cursors.Hand;
    }
    internal void Set(bool current,string info){
        if(selected==current && status==info)return;
        selected=current;status=info;AccessibleDescription=PetShopProduct.Sections[(int)Product.Section]+"，"+info;Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;float s=g.DpiX/96f;g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(Parent.BackColor);if(Height<8 || Width<10)return;
        var r=Rectangle.Inflate(ClientRectangle,-1,-1);var accent=Accent(Product.Section);
        using(var path=PetDialogTheme.Rounded(r,(int)(9*s)))
        using(var bg=new SolidBrush(selected?PetDialogTheme.Selected:hot?PetDialogTheme.Hover:PetDialogTheme.Surface)){
            g.FillPath(bg,path);
            if(selected || Focused && ShowFocusCues)using(var pen=new Pen(Color.FromArgb(155,accent),s))g.DrawPath(pen,path);
        }
        var st=g.Save();g.TranslateTransform(11*s,Height/2f-12*s);g.ScaleTransform(s,s);
        using(var p=new Pen(accent,1.65f)){
            p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
            switch(Product.Gear){
                case PetGear.Pixel:
                    g.DrawRectangle(p,1,4,21,15);g.DrawRectangle(p,5,8,9,7);
                    g.DrawLine(p,17,9,19,9);g.DrawLine(p,17,13,19,13);break;
                case PetGear.Call:
                    using(var phone=PetDialogTheme.Rounded(new Rectangle(5,2,14,21),3))g.DrawPath(p,phone);
                    g.DrawLine(p,9,5,15,5);g.DrawLine(p,11,19,13,19);break;
                case PetGear.Christmas:
                    g.DrawPolygon(p,new[]{new Point(12,1),new Point(19,10),new Point(16,10),new Point(22,18),new Point(2,18),new Point(8,10),new Point(5,10)});
                    g.DrawLine(p,12,18,12,23);break;
                default:
                    g.DrawRectangle(p,2,7,20,14);g.DrawLine(p,3,8,12,15);g.DrawLine(p,12,15,21,8);
                    g.DrawLine(p,7,3,17,3);break;
            }
        }
        g.Restore(st);
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
        int x=(int)(45*s),mid=Height/2;
        TextRenderer.DrawText(g,Text,Font,new Rectangle(x,1,Width-x-(int)(7*s),mid+1),PetDialogTheme.Ink,flags|TextFormatFlags.Bottom);
        TextRenderer.DrawText(g,status??"",small,new Rectangle(x,mid+(int)(3*s),Width-x-(int)(6*s),mid-3),selected?accent:PetDialogTheme.Muted,flags);
    }
}
