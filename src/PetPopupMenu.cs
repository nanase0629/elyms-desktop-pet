using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class PetPopupMenu : ContextMenuStrip
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    private Rectangle pet,work;
    private int gap;
    private Point button;
    private Control chatButton;
    private PetMoreMenuStyle moreStyle;

    internal ToolStripMenuItem Category(ToolStripMenuItem item,string glyph,string hint)
    {
        item.Tag=new PetMoreMenuStyle.Category{Glyph=glyph,Hint=hint};item.AccessibleDescription=hint;
        Items.Add(item);return item;
    }
    internal void ApplyMoreStyle()
    {
        moreStyle=new PetMoreMenuStyle();moreStyle.Attach(this);
        WatchChildren(this);
        moreStyle.Begin(this,Screen.FromPoint(Cursor.Position).WorkingArea);
    }
    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        if(moreStyle!=null)moreStyle.Begin(this,work.IsEmpty?Screen.FromPoint(Cursor.Position).WorkingArea:work);
        base.OnOpening(e);
    }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if(disposing && moreStyle!=null){moreStyle.Dispose();moreStyle=null;}
    }

    internal void ShowFromPet(Point location,Rectangle workArea,Rectangle petBounds,int clearance)
    {
        work=workArea;pet=petBounds;gap=clearance;button=location;
        try {Show(RootLocation(GetPreferredSize(Size.Empty)));}
        finally {if(!Visible)work=pet=Rectangle.Empty;}
        // The layered pet intentionally does not take focus. Its menu is interactive.
        if(Visible)SetForegroundWindow(Handle);
    }
    internal void ShowFromChat(Control owner,Rectangle petBounds)
    {
        if(Visible){Close();return;}
        chatButton=owner;work=Screen.FromControl(owner).WorkingArea;pet=petBounds;
        gap=(int)Math.Round(8*LayerWindow.DisplayScale(work));
        try{Show(owner,new Point(owner.Width,owner.Height),ToolStripDropDownDirection.BelowLeft);}
        finally{if(!Visible){chatButton=null;work=pet=Rectangle.Empty;}}
    }
    private void WatchChildren(ToolStripDropDown parent)
    {
        foreach(var item in parent.Items.OfType<ToolStripMenuItem>()){
            if(!item.HasDropDownItems)continue;
            var child=item.DropDown;
            child.Opened+=delegate {if(!pet.IsEmpty)PlaceChild(child);};
            WatchChildren(child);
        }
    }
    protected override void OnOpened(EventArgs e)
    {
        // The actual window may be a different size after native layout on this monitor.
        if(chatButton!=null || !pet.IsEmpty)Location=RootLocation(Size);
        base.OnOpened(e);
    }
    protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
    {
        chatButton=null;work=pet=Rectangle.Empty;base.OnClosed(e);
    }
    private Point RootLocation(Size size)
    {
        if(chatButton!=null){
            var anchor=chatButton.RectangleToScreen(chatButton.ClientRectangle);
            var below=new Point(anchor.Right-size.Width,anchor.Bottom);
            var above=new Point(below.X,anchor.Top-size.Height);
            var obstacle=pet.IsEmpty?Rectangle.Empty:Rectangle.Inflate(pet,gap,gap);
            foreach(var at in new[]{below,above}){
                var bounds=new Rectangle(at,size);
                if(work.Contains(bounds) && !bounds.IntersectsWith(obstacle))return at;
            }
            return Place(work,pet,gap,size,anchor,below,new[]{anchor});
        }
        if(pet.IsEmpty || work.IsEmpty)return button;
        var natural=new Point(button.X<pet.Left+pet.Width/2?button.X-size.Width:button.X,button.Y);
        return Place(work,pet,gap,size,new Rectangle(button,new Size(1,1)),natural,new Rectangle[0]);
    }
    private void PlaceChild(ToolStripDropDown child)
    {
        var item=child.OwnerItem;
        var parent=item.Owner as ToolStripDropDown;
        var row=parent.RectangleToScreen(item.Bounds);
        var ancestors=new List<Rectangle>();
        for(var p=parent;p!=null;p=p.OwnerItem==null?null:p.OwnerItem.Owner as ToolStripDropDown)
            ancestors.Add(p.Bounds);
        var natural=child.Bounds.Location;
        var position=Place(work,pet,gap,child.Size,row,natural,ancestors);
        // Setting DropDown.Location asks WinForms to recompute its default cascade.
        // Move the existing menu HWND and keep its capture, focus and z-order.
        if(position!=child.Location)SetWindowPos(child.Handle,IntPtr.Zero,position.X,position.Y,0,0,0x15);
        item.Invalidate();
    }
    internal void UpdatePet(Rectangle workArea,Rectangle petBounds,int clearance)
    {
        if(chatButton!=null)workArea=Screen.FromControl(chatButton).WorkingArea;
        if(pet.IsEmpty || !Visible || (workArea==work && petBounds==pet && clearance==gap))return;
        work=workArea;pet=petBounds;gap=clearance;
        var before=Location;
        if(!work.Contains(Bounds) || pet.IntersectsWith(Bounds))Location=RootLocation(Size);
        // Only move an open menu if the character actually reaches it. Leave the
        // pointer target stable as the rest of an edge animation plays.
        UpdateOpenChildren(this,Location!=before);
    }
    private void UpdateOpenChildren(ToolStripDropDown parent,bool parentMoved)
    {
        foreach(var item in parent.Items.OfType<ToolStripMenuItem>()){
            if(!item.HasDropDownItems || !item.DropDown.Visible)continue;
            var child=item.DropDown;var before=child.Location;
            if(parentMoved || !work.Contains(child.Bounds) || pet.IntersectsWith(child.Bounds))PlaceChild(child);
            UpdateOpenChildren(child,child.Location!=before);
        }
    }
    private static long Area(Rectangle a,Rectangle b)
    {
        var overlap=Rectangle.Intersect(a,b);return (long)overlap.Width*overlap.Height;
    }
    private static long Distance(Rectangle a,Rectangle b)
    {
        long x=Math.Max(0,Math.Max(a.Left-b.Right,b.Left-a.Right));
        long y=Math.Max(0,Math.Max(a.Top-b.Bottom,b.Top-a.Bottom));return x*x+y*y;
    }
    internal static Point Place(Rectangle work,Rectangle pet,int gap,Size size,Rectangle anchor,Point natural,IList<Rectangle> parents)
    {
        var clearance=Rectangle.Inflate(pet,gap,gap);
        var xs=new HashSet<int>{natural.X,anchor.Left-size.Width,anchor.Right};
        var ys=new HashSet<int>{natural.Y,anchor.Top,anchor.Bottom-size.Height};
        foreach(var obstacle in parents.Concat(new[]{pet,clearance})){
            xs.Add(obstacle.Left-size.Width);xs.Add(obstacle.Right);
            ys.Add(obstacle.Top-size.Height);ys.Add(obstacle.Bottom);
        }
        // A horizontal or vertical slide reaches an obstacle edge or the working-area
        // edge before it needs to cross anything. Include both axes for corner cases.
        var candidates=from x in xs from y in ys select new Rectangle(
            PetAnchors.Fit(x,work.Left,work.Right-size.Width),
            PetAnchors.Fit(y,work.Top,work.Bottom-size.Height),size.Width,size.Height);
        return candidates.OrderBy(r=>Area(r,pet))
            .ThenBy(r=>parents.Sum(p=>Area(r,Rectangle.Inflate(p,-2,-2))))
            .ThenBy(r=>Area(r,clearance))
            .ThenBy(r=>parents.Count==0 || r.Right<=parents[0].Left+2 || r.Left>=parents[0].Right-2?0:1)
            .ThenBy(r=>Distance(r,anchor))
            .ThenBy(r=>Math.Abs(r.X-natural.X)+(long)Math.Abs(r.Y-natural.Y)).First().Location;
    }
    protected override void WndProc(ref Message message)
    {
        const int WM_ACTIVATEAPP=0x1c;
        bool left=message.Msg==WM_ACTIVATEAPP && message.WParam==IntPtr.Zero && Visible;
        base.WndProc(ref message);
        if(left && Visible)Close(ToolStripDropDownCloseReason.AppFocusChange);
    }
}
