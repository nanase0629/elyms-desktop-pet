using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

public static class PetPreview
{
    private static readonly Color LightSurface = Color.FromArgb(243, 245, 253);
    private static readonly Color LightInk = Color.FromArgb(40, 51, 74);
    private static readonly Color DarkSurface = Color.FromArgb(23, 29, 46);
    private static readonly Color DarkInk = Color.FromArgb(232, 235, 244);

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        GraphicsPath path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void Text(Graphics g, string text, RectangleF box, Font font, Color ink, StringAlignment alignment)
    {
        using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
        using (Brush brush = new SolidBrush(ink))
        {
            format.Alignment = alignment;
            format.LineAlignment = StringAlignment.Center;
            format.FormatFlags |= StringFormatFlags.NoWrap;
            g.DrawString(text, font, brush, box, format);
        }
    }

    private static void Pose(Graphics g, Image[] sprites, int cx, int y,
                             int mode, int frame, bool left, string caption, Font font, Color ink)
    {
        const int width = 178, height = 214;
        Image pose = mode == 1 ? sprites[2] : mode == 2 ? sprites[3] : sprites[0];
        using (Bitmap art = PetArt.Pet(pose, sprites[1], width, height, frame, mode, left))
            g.DrawImageUnscaled(art, cx - width / 2, y);
        Text(g, caption, new RectangleF(cx - 85, y + height + 17, 170, 35), font, ink, StringAlignment.Center);
    }

    private static void Panel(Graphics g, Rectangle bounds, Image[] sprites, bool dark,
                              Font title, Font poseLabel)
    {
        Color surface = dark ? DarkSurface : LightSurface;
        Color ink = dark ? DarkInk : LightInk;
        using (GraphicsPath outline = Rounded(bounds, 18))
        using (Brush background = new SolidBrush(surface))
        using (Pen stroke = new Pen(dark ? Color.FromArgb(51, 61, 87) : Color.FromArgb(204, 210, 231), 1))
        {
            g.FillPath(background, outline);
            GraphicsState panel = g.Save();
            g.SetClip(outline);
            // These are the two actual side patterns composited over the actual theme background.
            const int stripWidth = 98;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                using (Bitmap strip = PetArt.Pattern(left, stripWidth, bounds.Height, 1.25f, dark, 2))
                    g.DrawImageUnscaled(strip, left ? bounds.Left : bounds.Right - stripWidth, bounds.Top);
            }
            Text(g, dark ? "深色底纹" : "浅色底纹",
                new RectangleF(bounds.Left, bounds.Top + 32, bounds.Width, 44), title, ink, StringAlignment.Center);
            int centerLeft = bounds.Left + (int)(bounds.Width * .265);
            int centerRight = bounds.Left + (int)(bounds.Width * .735);
            int top = bounds.Top + 107;
            if (dark)
            {
                Pose(g, sprites, centerLeft, top, 2, 10, false, "专注", poseLabel, ink);
                Pose(g, sprites, centerRight, top, 3, 5, true, "小憩", poseLabel, ink);
            }
            else
            {
                Pose(g, sprites, centerLeft, top, 0, 2, false, "巡游", poseLabel, ink);
                Pose(g, sprites, centerRight, top, 1, 6, true, "招手", poseLabel, ink);
            }
            g.Restore(panel);
            g.DrawPath(stroke, outline);
        }
    }

    public static void Save(Image[] sprites, string dest)
    {
        if (sprites == null || (sprites.Length != 4 && sprites.Length != 5) || Array.Exists(sprites, image => image == null))
            throw new ArgumentException("Four standard pose images and an optional held pose are supported.", "sprites");
        using (Bitmap sheet = new Bitmap(1140, 554, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(sheet))
        using (Font heading = new Font("Microsoft YaHei UI", 43, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font subhead = new Font("Microsoft YaHei UI", 23, FontStyle.Regular, GraphicsUnit.Pixel))
        using (Font label = new Font("Microsoft YaHei UI", 22, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font caption = new Font("Microsoft YaHei UI", 21, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            g.Clear(Color.FromArgb(251, 251, 254));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Text(g, "曳尔沐", new RectangleF(38, 24, 280, 72), heading, LightInk, StringAlignment.Near);
            Text(g, "桌宠与聊天底纹", new RectangleF(520, 36, 583, 54), subhead,
                Color.FromArgb(83, 95, 146), StringAlignment.Far);
            Panel(g, new Rectangle(38, 114, 522, 401), sprites, false, label, caption);
            Panel(g, new Rectangle(580, 114, 522, 401), sprites, true, label, caption);
            sheet.Save(dest, ImageFormat.Png);
        }
    }
}
