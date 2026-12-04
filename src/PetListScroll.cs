using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal class PetScrollList : ListBox
{
    internal event Action ViewChanged;
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        switch(m.Msg){
            case 0xb:
                if(m.WParam!=IntPtr.Zero && ViewChanged!=null)ViewChanged();
                break;
            case 0x115: case 0x20a: case 0x100: case 0x102: case 0x201: case 0x200: case 0x186: case 0x197: case 5:
                if(ViewChanged!=null && (m.Msg!=0x200 || Capture))ViewChanged();
                break;
        }
    }
}

// Leave native list navigation, accessibility and variable-height item scrolling intact.
// The viewport clips the native non-client scrollbar; the thumb addresses the same TopIndex.
internal sealed class PetListScroll : Panel
{
    private readonly Panel viewport=new Panel{Margin=Padding.Empty};
    private readonly PetScrollList view;
    private readonly Rail rail;
    private bool sizing;
    internal PetListScroll(PetScrollList list,Color surface)
    {
        view=list;BackColor=viewport.BackColor=surface;Dock=DockStyle.Fill;Margin=Padding.Empty;
        view.Dock=DockStyle.None;view.BorderStyle=BorderStyle.None;view.IntegralHeight=false;view.ScrollAlwaysVisible=true;
        rail=new Rail(view,surface);viewport.Controls.Add(view);Controls.Add(viewport);Controls.Add(rail);
        view.ViewChanged+=rail.Invalidate;
        view.HandleCreated+=delegate{if(IsHandleCreated)BeginInvoke((Action)PerformLayout);};
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if(view==null || rail==null || sizing)return;
        sizing=true;
        try{
            int nonclient=view.IsHandleCreated?Math.Max(0,view.Width-view.ClientSize.Width):SystemInformation.VerticalScrollBarWidth;
            int reserve=Math.Max(nonclient,Math.Max(SystemInformation.VerticalScrollBarWidth,(int)Math.Round(Font.Height*.85)));
            int width=Math.Max(1,ClientSize.Width-reserve);
            viewport.SetBounds(0,0,width,ClientSize.Height);rail.SetBounds(width,0,reserve,ClientSize.Height);
            view.SetBounds(0,0,width+nonclient,viewport.Height);
            if(view.IsHandleCreated && view.ClientSize.Width!=width)view.Width+=width-view.ClientSize.Width;
            rail.Invalidate();
        }finally{sizing=false;}
    }
    internal void Sync(){rail.Invalidate();}
    private sealed class Rail : Control
    {
        [StructLayout(LayoutKind.Sequential)] private struct ScrollInfo {internal uint Size,Mask;internal int Min,Max;internal uint Page;internal int Pos,Track;}
        [DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr window,int bar,ref ScrollInfo data);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window,int msg,IntPtr wp,IntPtr lp);
        private readonly PetScrollList list;
        private int grab=-1;private bool hot;
        internal Rail(PetScrollList view,Color surface){
            list=view;BackColor=surface;TabStop=false;AccessibleRole=AccessibleRole.ScrollBar;AccessibleName=view.AccessibleName+"滚动条";
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        private int Range(out int page)
        {
            page=0;if(!list.IsHandleCreated || list.Items.Count<2 || list.ClientSize.Height<=0)return 0;
            var info=new ScrollInfo{Size=(uint)Marshal.SizeOf(typeof(ScrollInfo)),Mask=3};
            if(GetScrollInfo(list.Handle,1,ref info) && info.Page>0){page=(int)info.Page;return Math.Max(0,info.Max-info.Min-page+1);}
            int remaining=list.ClientSize.Height;
            for(int i=list.Items.Count-1;i>=0;i--){int h=list.GetItemHeight(i);if(remaining<h)break;remaining-=h;page++;}
            page=Math.Max(1,page);return Math.Max(0,list.Items.Count-page);
        }
        private Rectangle Thumb(int range,int page)
        {
            if(range<=0 || Height<=4)return Rectangle.Empty;
            int space=Height-4;
            int length=Math.Min(space,Math.Max((int)(Width*1.6),(int)Math.Round(space*(page/(double)(page+range)))));
            int y=2+(int)Math.Round((space-length)*Math.Min(range,Math.Max(0,list.TopIndex))/(double)range);
            int w=Math.Min(Width,Math.Max(3,(int)Math.Round(Width*((hot || Capture) ? .35 : .23))));
            return new Rectangle((Width-w)/2,y,w,length);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);int page;int range=Range(out page);var r=Thumb(range,page);if(r.IsEmpty)return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=PetDialogTheme.Rounded(r,Math.Max(1,r.Width/2)))
            using(var fill=new SolidBrush(Capture?PetDialogTheme.Lavender:hot?Color.FromArgb(158,145,180):Color.FromArgb(108,101,125)))e.Graphics.FillPath(fill,path);
        }
        private void Seek(int y,int range,int page){
            var thumb=Thumb(range,page);int travel=Height-4-thumb.Height;if(range==0||travel<=0)return;
            list.TopIndex=(int)Math.Round(range*Math.Max(0,Math.Min(travel,y-grab-2))/(double)travel);Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);int page;int range=Range(out page);if(e.Button!=MouseButtons.Left||range==0)return;
            var r=Thumb(range,page);grab=e.Y>=r.Top && e.Y<r.Bottom?e.Y-r.Top:r.Height/2;Capture=true;Seek(e.Y,range,page);
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(grab>=0 && Capture){int page;int range=Range(out page);Seek(e.Y,range,page);}}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(e.Button==MouseButtons.Left)Capture=false;}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){grab=-1;Invalidate();}}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
        protected override void OnMouseWheel(MouseEventArgs e){
            if(list.IsHandleCreated)SendMessage(list.Handle,0x20a,new IntPtr(e.Delta<<16),IntPtr.Zero);
            var handled=e as HandledMouseEventArgs;if(handled!=null)handled.Handled=true;
        }
    }
}
