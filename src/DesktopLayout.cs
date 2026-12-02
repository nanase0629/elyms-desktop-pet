using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class DesktopLayout
{
    [StructLayout(LayoutKind.Sequential)] private struct Box {internal int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] private struct Placement {
        internal int Length,Flags,Show;
        internal Point Min,Max;
        internal Box Normal;
    }
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr h,ref Placement placement);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr h,ref Placement placement);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h,out Box box);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h,int command);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr h);
    private WorkApp last;
    private Placement saved;
    private Box arranged;
    private Form picker;
    internal void CancelChoice() {if(picker!=null)picker.DialogResult=DialogResult.Cancel;}

    internal string Choose(WorkWindows windows,IWin32Window owner,bool left)
    {
        if(picker!=null){picker.Activate();return "窗口选择器已经打开了。";}
        var choices=windows.LayoutChoices();
        if(choices.Count==0)return "现在没有可以分屏的普通应用窗口。先打开一个可调整大小的窗口吧。";
        using(var form=new Form {Text=left?"曳尔沐 · 选择靠左的窗口":"曳尔沐 · 选择靠右的窗口",
            Width=500,Height=370,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,TopMost=true,AutoScaleMode=AutoScaleMode.Dpi,
            Padding=new Padding(14),BackColor=Color.FromArgb(30,33,42),ForeColor=Color.WhiteSmoke})
        using(var font=new Font("Microsoft YaHei UI",10)) {
            form.Font=font;
            var list=new ListBox {Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,
                BackColor=Color.FromArgb(41,45,56),ForeColor=form.ForeColor,IntegralHeight=false,HorizontalScrollbar=true};
            foreach(var app in choices)list.Items.Add(windows.LayoutLabel(app));
            var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=43,Padding=new Padding(0,7,0,0),FlowDirection=FlowDirection.RightToLeft};
            var choose=new PetDialogButton{Tone=PetButtonTone.Primary,Text=left?"放到左边":"放到右边",Width=100,Height=30,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(56,78,94),Enabled=false,DialogResult=DialogResult.OK};
            var cancel=new PetDialogButton{Text="取消",Width=72,Height=30,FlatStyle=FlatStyle.Flat,BackColor=list.BackColor,DialogResult=DialogResult.Cancel};
            bar.Controls.Add(choose);bar.Controls.Add(cancel);
            form.Controls.Add(list);form.Controls.Add(bar);form.AcceptButton=choose;form.CancelButton=cancel;
            list.SelectedIndexChanged+=delegate {choose.Enabled=list.SelectedIndex>=0;};
            list.DoubleClick+=delegate {if(choose.Enabled)choose.PerformClick();};
            PetDialogTheme.AddHeading(form,left?"选择靠左的窗口":"选择靠右的窗口","\uE8A7");PetDialogTheme.Apply(form);
            picker=form;
            try {
                if(form.ShowDialog(owner)!=DialogResult.OK || list.SelectedIndex<0)return "好，窗口保持原位。";
            } finally {picker=null;}
            return Move(choices[list.SelectedIndex],left);
        }
    }
    internal string Move(WorkApp target,bool left)
    {
        if(!WorkWindows.LayoutTarget(target) || IsHungAppWindow(target.Handle))return "这个窗口现在无法调整。";
        IntPtr h=target.Handle;
        var previous=new Placement{Length=Marshal.SizeOf(typeof(Placement))};
        if(!GetWindowPlacement(h,ref previous))return "我没能取得窗口原来的位置。";
        var work=Screen.FromHandle(h).WorkingArea;
        int split=work.Left+work.Width/2;
        var area=Rectangle.FromLTRB(left?work.Left:split,work.Top,left?split:work.Right,work.Bottom);
        if(previous.Show==3)ShowWindow(h,9);
        Box actual;
        if(!SetWindowPos(h,IntPtr.Zero,area.X,area.Y,area.Width,area.Height,0x14) || !GetWindowRect(h,out actual)) {
            if(WorkWindows.LayoutTarget(target))SetWindowPlacement(h,ref previous);
            return "Windows 没能完成这次分屏。";
        }
        last=target;saved=previous;arranged=actual;
        if(Math.Abs(actual.Left-area.Left)>10 || Math.Abs(actual.Right-area.Right)>10 ||
           Math.Abs(actual.Top-area.Top)>10 || Math.Abs(actual.Bottom-area.Bottom)>10)
            return "选中的窗口调整了位置，应用自身限制了窗口尺寸。可以撤销分屏。";
        return "选中的窗口已经放到屏幕"+(left?"左半边":"右半边")+"。可以撤销分屏。";
    }
    internal string Undo()
    {
        if(last==null)return "这次还没有需要撤销的分屏。";
        Box current;
        if(!WorkWindows.LayoutTarget(last) || IsHungAppWindow(last.Handle) ||
           !GetWindowRect(last.Handle,out current) || !current.Equals(arranged)) {
            last=null;return "那个窗口已经关闭或换了位置，我保留了你后来的调整。";
        }
        if(!SetWindowPlacement(last.Handle,ref saved))return "Windows 没能恢复这个窗口的位置。";
        last=null;return "窗口已经回到分屏前的位置了。";
    }
}
