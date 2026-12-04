using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Text;

// Face landmark on the original character artwork in its 170 x 190 logical canvas.
internal static class PetAnchors
{
    internal static Rectangle Cheeks(Rectangle mascot)
    {
        float s = Math.Min(mascot.Width / 170f, mascot.Height / 190f);
        float x = mascot.X + (mascot.Width - 170 * s) / 2, y = mascot.Y + (mascot.Height - 190 * s) / 2;
        return Rectangle.FromLTRB((int)Math.Round(x + 46 * s), (int)Math.Round(y + 68 * s),
                                  (int)Math.Round(x + 133 * s), (int)Math.Round(y + 70 * s));
    }

    internal static bool PlaceOnLeft(Rectangle area, Rectangle face, int width, int gap)
    {
        int left = face.Left - area.Left, right = area.Right - face.Right;
        return left > right || (left == right && left >= width + gap);
    }

    internal static int Fit(int value, int start, int end)
    {
        return Math.Max(start, Math.Min(value, end));
    }
}

internal static class WorkBubble
{
    private const float FontPixels=19, Side=4, InsetLeft=18, InsetRight=18;
    private const float TopSpace=4, BottomSpace=5, TailDepth=9, VerticalPadding=18;
    // Use at least four samples per logical pixel for small CJK outlines.
    // Dense displays already supply part or all of that resolution.
    private static int TextSamples(float dpi) {return Math.Max(1,Math.Min(4,(int)Math.Ceiling(4/dpi)));}
    internal static Size Measure(string text,Size screen,float dpi)
    {
        int maxWidth=Math.Max(1,Math.Min((int)Math.Ceiling(352*dpi),screen.Width-(int)Math.Ceiling(8*dpi)));
        using(var surface=new Bitmap(1,1))
        using(var g=Graphics.FromImage(surface)) {
            SizeF block=LayoutText(g,text,dpi*TextSamples(dpi),maxWidth/dpi,Single.PositiveInfinity,null);
            return new Size(Math.Min(maxWidth,(int)Math.Ceiling((block.Width+Side*2+InsetLeft+InsetRight+1)*dpi)),
                Math.Max(1,Math.Min(screen.Height,(int)Math.Ceiling((block.Height+VerticalPadding+TopSpace+BottomSpace+TailDepth)*dpi))));
        }
    }
    internal static Rectangle Place(Rectangle host, Rectangle mascot, float scale, Size size)
    {
        int pad=Math.Max(1,(int)Math.Round(4*scale));
        float unit=Math.Min(mascot.Width/170f,mascot.Height/190f);
        int origin=mascot.Y+(int)Math.Round((mascot.Height-190*unit)/2);
        int w=Math.Max(1,Math.Min(size.Width,host.Width-2*pad)),h=Math.Max(1,Math.Min(size.Height,host.Height-2*pad));
        int x=mascot.X+(mascot.Width-w)/2;
        int above=origin+(int)Math.Round(12*unit)-pad-h;
        int below=origin+(int)Math.Round(174*unit)+pad;
        int y=above>=host.Top+pad?above:below;
        return new Rectangle(PetAnchors.Fit(x, host.Left + pad, host.Right - w - pad),
                             PetAnchors.Fit(y, host.Top + pad, host.Bottom - h - pad), w, h);
    }

    internal static Bitmap Draw(string text, int width, int height, float dpi, bool dark)
    {
        return DrawAnchored(text,width,height,dpi,dark,new Point(width/2,height));
    }

    internal static Point TailAnchor(Rectangle bounds,Rectangle mascot)
    {
        Rectangle face=PetAnchors.Cheeks(mascot);
        float target=(face.Left+face.Width/2f-bounds.Left)/Math.Max(1,bounds.Width);
        // On a clamped screen edge, move the pointer in small steps so walking does not repaint every frame.
        int step=Math.Max(1,Math.Min(7,(int)Math.Round(target*8)));
        return new Point((int)Math.Round(bounds.Width*step/8f),face.Top+face.Height/2<bounds.Top+bounds.Height/2?0:bounds.Height);
    }

    internal static Bitmap DrawAnchored(string text,int width,int height,float dpi,bool dark,Point tip)
    {return DrawStyled(text,width,height,dpi,dark,tip,false);}
    internal static Bitmap DrawStyled(string text,int width,int height,float dpi,bool dark,Point tip,bool pixel)
    {
        var result=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
        if(String.IsNullOrWhiteSpace(text)) return result;
        if(!(dpi>0) || Single.IsInfinity(dpi))dpi=1;
        float s=Math.Min(dpi,Math.Min(width/56f,height/44f));
        float w=width/s,h=height/s;
        bool above=tip.Y==0;
        var panel=new RectangleF(Side,TopSpace+(above?TailDepth:0),w-2*Side,h-TopSpace-BottomSpace-TailDepth);
        int samples=TextSamples(s);
        using(var surface=new Bitmap(width*samples,height*samples,PixelFormat.Format32bppPArgb)) {
            using(var g=Graphics.FromImage(surface))
            using(var shell=Shell(panel,tip.X/s,above))
            using(var ink=new SolidBrush(Color.FromArgb(245,243,251))) {
                g.PageUnit=GraphicsUnit.Pixel;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(s*samples,s*samples);
                if(pixel)PixelCallArt.Speech(g,panel,tip.X/s,above);else DrawSpeechShell(g,panel,shell,dark);
                g.ResetTransform();
                LayoutText(g,text,s*samples,w,panel.Height,ink,panel.Top);
            }
            using(var g=Graphics.FromImage(result)) {
                g.CompositingMode=CompositingMode.SourceCopy;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(surface,new Rectangle(0,0,width,height),0,0,surface.Width,surface.Height,GraphicsUnit.Pixel);
            }
        }
        return result;
    }

    // Build the pointer into the outline so the translucent fill has no join across its base.
    internal static GraphicsPath Shell(RectangleF r,float x,bool above,float radiusLimit=26,float wingLimit=10,float depth=TailDepth)
    {
        float radius=Math.Min(radiusLimit,Math.Min(r.Width,r.Height)*.44f),d=2*radius;
        float wing=Math.Min(wingLimit,(r.Width-d)/4);
        x=Math.Max(r.Left+radius+wing,Math.Min(r.Right-radius-wing,x));
        float y=r.Bottom;
        var p=new GraphicsPath();
        p.AddArc(r.Left,r.Top,d,d,180,90);
        p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,y-d,d,d,0,90);
        p.AddLine(r.Right-radius,y,x+wing,y);
        p.AddBezier(x+wing,y,x+wing*.50f,y,x+1.5f,y+depth,x,y+depth);
        p.AddBezier(x,y+depth,x-1.5f,y+depth,x-wing*.60f,y,x-wing,y);
        p.AddArc(r.Left,y-d,d,d,90,90);
        p.CloseFigure();
        if(above)using(var flip=new Matrix(1,0,0,-1,0,r.Top+r.Bottom))p.Transform(flip);
        return p;
    }

    private static void DrawSpeechShell(Graphics g,RectangleF panel,GraphicsPath shell,bool dark)
    {
        int alpha=dark?248:251;
        using(var body=new LinearGradientBrush(panel,Color.FromArgb(alpha,37,36,47),Color.FromArgb(alpha,24,25,34),70f))
        using(var edge=new Pen(Color.FromArgb(222,39,37,49),4.6f))
        using(var pearl=new Pen(Color.FromArgb(247,244,252),2.2f)) {
            body.WrapMode=WrapMode.TileFlipXY;
            g.FillPath(body,shell);
            // The narrow outer edge keeps the same pearl rim visible on a white window.
            edge.LineJoin=pearl.LineJoin=LineJoin.Round;
            g.DrawPath(edge,shell);
            g.DrawPath(pearl,shell);
        }
    }

    private static SizeF LayoutText(Graphics g,string text,float pixelsPerDip,float width,float height,Brush ink,float originY=0)
    {
        g.PageUnit=GraphicsUnit.Pixel;
        g.TextRenderingHint=TextRenderingHint.AntiAlias;
        float size=Math.Min(FontPixels,Math.Max(8,(height-5)/1.5f))*pixelsPerDip;
        using(var font=ElymsTypography.Speech(size))
        using(var chinese=ElymsTypography.Chinese(font))
        using(var format=new StringFormat(StringFormat.GenericTypographic)) {
            format.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.MeasureTrailingSpaces;
            float lineHeight=Math.Max(font.GetHeight(g),chinese.GetHeight(g))*1.10f;
            int count=ink==null?4:Math.Max(1,Math.Min(4,(int)((height-8)*pixelsPerDip/lineHeight)));
            var lines=Fit(g,text,Math.Max(1,width-2*Side-InsetLeft-InsetRight)*pixelsPerDip,count,font,chinese,format);
            // A short spoken sentence looks more natural on two similar lines than with a tiny trailing stub.
            if(lines.Count==2 && text.IndexOf('\n')<0 && text.IndexOf('\r')<0 && !lines[1].EndsWith("…")) {
                float first=LayoutLine(g,lines[0],font,chinese,format),second=LayoutLine(g,lines[1],font,chinese,format);
                if(second<first*.52f) {
                    var balanced=Fit(g,text,(first+second)*.58f,2,font,chinese,format);
                    if(balanced.Count==2 && !balanced[1].EndsWith("…") && balanced[1].Length>0 &&
                        "，。、！？：；）】》”’!?.,:;".IndexOf(balanced[1][0])<0)lines=balanced;
                }
            }
            float totalHeight=Math.Max(1,lines.Count)*lineHeight;
            float top=ink==null?0:originY*pixelsPerDip+Math.Max(2*pixelsPerDip,(height*pixelsPerDip-totalHeight)/2);
            float widest=0;
            for(int i=0;i<lines.Count;i++)
                widest=Math.Max(widest,LayoutLine(g,lines[i],font,chinese,format,ink,(Side+InsetLeft)*pixelsPerDip,top+i*lineHeight));
            return new SizeF(widest/pixelsPerDip,totalHeight/pixelsPerDip);
        }
    }

    private static float Ascent(Font font)
    {
        return font.Size*font.FontFamily.GetCellAscent(font.Style)/font.FontFamily.GetEmHeight(font.Style);
    }

    private static float LayoutLine(Graphics g,string text,Font font,Font chinese,StringFormat fmt,
                                    Brush ink=null,float x=0,float y=0)
    {
        float width=0, baseline=ink==null?0:Math.Max(Ascent(font),Ascent(chinese));
        ElymsTypography.EachRun(text,delegate(int start,int length,bool han) {
            string part=text.Substring(start,length);
            Font face=han?chinese:font;
            if(ink!=null) g.DrawString(part,face,ink,x+width,y+baseline-Ascent(face),fmt);
            width+=g.MeasureString(part,face,Int32.MaxValue,fmt).Width;
        });
        return width;
    }

    private static List<string> Fit(Graphics g, string text, float width, int max, Font font, Font chinese, StringFormat fmt)
    {
        // Keep combining marks and paired surrogate characters together when shortening the last line.
        List<string> units = new List<string>();
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text.Trim());
        while (units.Count < 400 && elements.MoveNext())
        {
            string e = elements.GetTextElement();
            if (e == "\r" || e == "\r\n") e = "\n";
            else if (e != "\n" && Char.IsWhiteSpace(e, 0)) e = " ";
            if ((e == " " || e == "\n") && units.Count > 0 && units[units.Count - 1] == e) continue;
            units.Add(e);
        }
        bool moreText = elements.MoveNext();
        List<string> lines = new List<string>();
        int pos = 0;
        while (pos < units.Count && lines.Count < max)
        {
            while (pos < units.Count && (units[pos] == " " || units[pos] == "\n")) pos++;
            if (pos == units.Count) break;
            int start = pos, lastBreak = -1;
            StringBuilder line = new StringBuilder();
            while (pos < units.Count && units[pos] != "\n")
            {
                line.Append(units[pos]);
                if (LayoutLine(g,line.ToString(),font,chinese,fmt) > width && pos > start) break;
                if (units[pos] == " ") lastBreak = pos;
                pos++;
            }
            if (pos < units.Count && units[pos] != "\n" && lastBreak > start &&
                Char.IsLetterOrDigit(units[pos], 0) && units[pos][0] < 128)
                pos = lastBreak + 1;
            string value = String.Concat(units.GetRange(start, pos - start)).TrimEnd();
            if (lines.Count + 1 == max && (pos < units.Count || moreText))
            {
                List<string> tail = units.GetRange(start, pos - start);
                while (tail.Count > 0 && LayoutLine(g,String.Concat(tail).TrimEnd()+"…",font,chinese,fmt) > width)
                    tail.RemoveAt(tail.Count - 1);
                value = String.Concat(tail).TrimEnd() + "…";
            }
            lines.Add(value);
        }
        return lines;
    }
}
