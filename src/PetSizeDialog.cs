using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class PetSizeDialog : Form
{
    private readonly TrackBar slider=new TrackBar();
    private readonly NumericUpDown number=new NumericUpDown();
    private readonly Font ui=ElymsTypography.Ui();
    private Rectangle anchor;
    internal int Percent {get{return (int)number.Value;}}

    internal PetSizeDialog(int initial,Action<int> preview)
    {
        Text="曳尔沐 · 桌宠大小";
        Font=ui;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false;MinimizeBox=false;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;
        BackColor=Color.FromArgb(28,33,45);ForeColor=Color.FromArgb(233,239,248);
        ClientSize=new Size(356,229);
        var label=new Label {Text="角色大小",AutoSize=true,Location=new Point(19,20)};
        number.SetBounds(225,15,79,28);
        number.Minimum=PetPrefs.MinSizePercent;number.Maximum=PetPrefs.MaxSizePercent;number.Value=initial;
        number.ForeColor=ForeColor;number.BackColor=Color.FromArgb(40,47,61);number.TextAlign=HorizontalAlignment.Right;
        number.AccessibleName="角色大小百分比";
        var unit=new Label {Text="%",AutoSize=true,Location=new Point(311,20)};
        slider.SetBounds(13,52,329,42);slider.Minimum=PetPrefs.MinSizePercent;slider.Maximum=PetPrefs.MaxSizePercent;
        slider.TickFrequency=25;slider.SmallChange=1;slider.LargeChange=10;slider.Value=initial;slider.AccessibleName="角色大小";
        var note=new Label {Text="50% – 250%   ·   标准大小为 100%",AutoSize=true,Location=new Point(19,93),
            ForeColor=Color.FromArgb(179,194,211)};
        var cancel=ButtonFor("取消",173,DialogResult.Cancel);
        var save=ButtonFor("保存",259,DialogResult.OK);
        save.BackColor=Color.FromArgb(60,87,101);
        // A typed percentage validates on focus change, including a click on Save.
        slider.ValueChanged+=delegate {if(number.Value!=slider.Value)number.Value=slider.Value;};
        number.ValueChanged+=delegate {slider.Value=Percent;preview(Percent);};
        Controls.AddRange(new Control[]{label,number,unit,slider,note,cancel,save});
        foreach(Control control in Controls)control.Top+=58;
        AcceptButton=save;CancelButton=cancel;
        PetDialogTheme.AddHeading(this,"桌宠大小","\uE740");PetDialogTheme.Apply(this);
        slider.BackColor=BackColor;note.ForeColor=PetDialogTheme.Muted;
    }
    private Button ButtonFor(string title,int x,DialogResult result)
    {
        var button=new PetDialogButton {Tone=result==DialogResult.OK?PetButtonTone.Primary:PetButtonTone.Normal,Text=title,DialogResult=result,Location=new Point(x,125),Size=new Size(78,30),
            FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(47,55,71),ForeColor=ForeColor};
        button.FlatAppearance.BorderSize=0;
        return button;
    }
    internal void Near(Rectangle pet)
    {
        anchor=pet.IsEmpty?new Rectangle(Cursor.Position,Size.Empty):pet;
        Locate();
    }
    private void Locate()
    {
        var work=Screen.FromRectangle(anchor).WorkingArea;
        int x=anchor.Left-Width-12;
        if(x<work.Left)x=anchor.Right+12;
        Location=new Point(PetAnchors.Fit(x,work.Left,work.Right-Width),
            PetAnchors.Fit(anchor.Top+(anchor.Height-Height)/2,work.Top,work.Bottom-Height));
    }
    protected override void OnLoad(EventArgs e){base.OnLoad(e);Locate();}
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if(disposing)ui.Dispose();
    }
}
