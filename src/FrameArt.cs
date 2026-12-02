using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

public static class FrameArt
{
    private static readonly Color Ink = Color.FromArgb(40, 51, 74);
    private static readonly Color Cobalt = Color.FromArgb(91, 114, 225);
    private static readonly Color Ice = Color.FromArgb(95, 208, 219);
    private static readonly Color Iris = Color.FromArgb(210, 174, 236);
    private static readonly Color Pearl = Color.FromArgb(247, 248, 255);

    private static GraphicsPath CutPlate(float left, float top, float right, float bottom,
                                         float topCut, float bottomCut)
    {
        GraphicsPath path = new GraphicsPath();
        path.AddPolygon(new PointF[] {
            new PointF(left + topCut, top), new PointF(right - 3, top),
            new PointF(right, top + 3), new PointF(right, bottom - bottomCut),
            new PointF(right - bottomCut, bottom), new PointF(left + 3, bottom),
            new PointF(left, bottom - 3), new PointF(left, top + topCut)
        });
        return path;
    }

    public static Bitmap Portrait(Image source, int width, int height)
    {
        if (source == null) throw new ArgumentNullException("source");
        Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            // The same insignia is centered at each supported size without stretching the face.
            float scale = Math.Min(width / 128f, height / 156f);
            g.TranslateTransform((width - 128 * scale) / 2, (height - 156 * scale) / 2);
            g.ScaleTransform(scale, scale);
            using (GraphicsPath plate = CutPlate(1, 1, 127, 155, 15, 12))
            using (GraphicsPath inside = CutPlate(3, 3, 125, 153, 14, 11))
            using (SolidBrush dark = new SolidBrush(Ink))
            using (LinearGradientBrush glass = new LinearGradientBrush(
                new Rectangle(2, 2, 124, 151), Pearl, Color.FromArgb(206, 218, 244), 58f))
            {
                g.FillPath(dark, plate);
                g.FillPath(glass, inside);
                GraphicsState content = g.Save();
                g.SetClip(inside);
                using (Pen grid = new Pen(Color.FromArgb(37, Cobalt), 0.55f))
                using (Pen register = new Pen(Color.FromArgb(150, Cobalt), 0.9f))
                {
                    for (int x = 6; x <= 120; x += 11)
                        g.DrawLine(grid, x, 4, x, 124);
                    for (int y = 9; y <= 120; y += 11)
                        g.DrawLine(grid, 4, y, 124, y);
                    g.DrawLines(register, new PointF[] {
                        new PointF(8, 45), new PointF(8, 33), new PointF(13, 28), new PointF(19, 28)
                    });
                    for (int y = 50; y <= 82; y += 4)
                        g.DrawLine(register, 8, y, (y - 50) % 16 == 0 ? 13 : 10, y);
                }
                // Default-outfit splash is transparent, with the face off-center in the source.
                RectangleF crop = new RectangleF(source.Width * 0.308f, source.Height * 0.036f,
                                                  source.Width * 0.454f, source.Height * 0.406f);
                g.DrawImage(source, new RectangleF(9, 1, 117, 124), crop, GraphicsUnit.Pixel);
                using (LinearGradientBrush caption = new LinearGradientBrush(
                    new Rectangle(1, 114, 126, 40), Color.FromArgb(41, 56, 89),
                    Color.FromArgb(32, 39, 61), 0f))
                using (Pen aqua = new Pen(Ice, 1.1f))
                using (Pen fine = new Pen(Color.FromArgb(170, Iris), 0.85f))
                {
                    PointF[] seam = { new PointF(1, 117), new PointF(34, 117),
                                      new PointF(40, 121), new PointF(129, 121) };
                    g.FillPolygon(caption, new PointF[] { seam[0], seam[1], seam[2], seam[3],
                                                          new PointF(129, 160), new PointF(1, 160) });
                    g.DrawLines(aqua, seam);
                    g.DrawLine(fine, 90, 124, 115, 124);
                    g.DrawLines(aqua, new PointF[] { new PointF(11, 143), new PointF(14, 143),
                        new PointF(16, 137), new PointF(18, 146), new PointF(20, 141), new PointF(24, 141) });
                }
                using (SolidBrush title = new SolidBrush(Pearl))
                using (SolidBrush sub = new SolidBrush(Color.FromArgb(195, 218, 243)))
                using (Font english = new Font("Segoe UI", 15.2f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font chinese = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    g.DrawString("ELYMS", english, title, 8, 120, StringFormat.GenericTypographic);
                    g.DrawString("\u66F3\u5C14\u6C90", chinese, sub, 29, 138, StringFormat.GenericTypographic);
                }
                g.Restore(content);
                using (Pen rim = new Pen(Color.FromArgb(220, Cobalt), 0.95f))
                using (Pen glint = new Pen(Ice, 1.45f))
                using (Pen tip = new Pen(Iris, 1.45f))
                {
                    g.DrawPath(rim, plate);
                    g.DrawLines(glint, new PointF[] { new PointF(1, 27), new PointF(1, 16),
                        new PointF(16, 1), new PointF(36, 1) });
                    g.DrawLines(tip, new PointF[] { new PointF(100, 155), new PointF(115, 155),
                        new PointF(127, 143), new PointF(127, 136) });
                }
            }
        }
        return result;
    }

    public static Bitmap Edge(int edge, int width, int height, float dpiScale)
    {
        if (edge < 0 || edge > 3) throw new ArgumentOutOfRangeException("edge");
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0)
            throw new ArgumentOutOfRangeException("dpiScale");
        Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        bool horizontal = edge == 0 || edge == 2;
        float length = (horizontal ? width : height) / dpiScale;
        float depth = (horizontal ? height : width) / dpiScale;
        using (Graphics g = Graphics.FromImage(result))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Local X follows the perimeter clockwise. Local Y points toward the client.
            if (edge == 1) { g.TranslateTransform(width, 0); g.RotateTransform(90); }
            if (edge == 2) { g.TranslateTransform(width, height); g.RotateTransform(180); }
            if (edge == 3) { g.TranslateTransform(0, height); g.RotateTransform(270); }
            g.ScaleTransform(dpiScale, dpiScale);
            float rail = Math.Min(depth * 0.36f, 2.1f);
            float detail = Math.Min(depth - 0.45f, 6.2f);
            using (Pen shadow = new Pen(Color.FromArgb(165, Ink), 1.9f))
            using (Pen track = new Pen(Color.FromArgb(214, Cobalt), 1f))
            using (Pen inner = new Pen(Color.FromArgb(106, Iris), 0.72f))
            using (Pen cyan = new Pen(Color.FromArgb(228, Ice), 1.1f))
            using (Pen iris = new Pen(Color.FromArgb(225, Iris), 1.0f))
            {
                g.DrawLine(shadow, 0, rail + 0.6f, length, rail + 0.6f);
                g.DrawLine(track, 0, rail, length, rail);
                if (depth >= 3)
                    g.DrawLine(inner, 0, Math.Min(depth - 0.5f, rail + 2), length, Math.Min(depth - 0.5f, rail + 2));
                float cap = Math.Min(length * 0.12f, 43);
                g.DrawLine(cyan, 0, rail, cap, rail);
                g.DrawLine(iris, length - cap, rail, length, rail);
                if (depth >= 4 && length >= 90)
                {
                    for (float x = 48; x < length - 30; x += 118)
                    {
                        for (int j = 0; j < 3; ++j)
                        {
                            float tick = x + j * 4;
                            g.DrawLine(inner, tick, rail, tick + 1.6f,
                                       j == 0 ? detail : (detail + rail) / 2);
                        }
                    }
                }
                if (length >= 170 && depth >= 4)
                {
                    float x = length * (edge == 0 || edge == 1 ? 0.72f : 0.31f);
                    g.DrawLines(cyan, new PointF[] { new PointF(x - 24, rail),
                        new PointF(x - 15, rail), new PointF(x - 11, detail),
                        new PointF(x + 6, detail), new PointF(x + 10, rail), new PointF(x + 21, rail) });
                    g.DrawLine(iris, x + 25, rail, x + 31, rail);
                }
            }
        }
        return result;
    }
}
