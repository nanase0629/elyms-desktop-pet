using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

internal static class PixelCallArt
{
    internal static readonly Color Mint = Color.FromArgb(169, 225, 214);
    internal static readonly Color Violet = Color.FromArgb(203, 187, 236);
    internal static readonly Color Panel = Color.FromArgb(37, 37, 57);
    internal const float Rim = 2.5f;

    internal static GraphicsPath Frame(RectangleF r, float step)
    {
        return Outline(r, step, null, false);
    }

    private static GraphicsPath Outline(RectangleF r, float step, float? pointer, bool up)
    {
        float s = Math.Min(step, Math.Min(r.Width, r.Height) / 5);
        float left = r.Left, right = r.Right, top = r.Top, bottom = r.Bottom;
        var corners = new List<PointF>(32) { new PointF(left + 2*s, top) };
        if (pointer.HasValue && up) AddPointer(corners, pointer.Value, top, true);
        corners.AddRange(new[] {
            new PointF(right-2*s, top), new PointF(right-2*s, top+s), new PointF(right-s, top+s),
            new PointF(right-s, top+2*s), new PointF(right, top+2*s), new PointF(right, bottom-2*s),
            new PointF(right-s, bottom-2*s), new PointF(right-s, bottom-s), new PointF(right-2*s, bottom-s),
            new PointF(right-2*s, bottom)
        });
        if (pointer.HasValue && !up) AddPointer(corners, pointer.Value, bottom, false);
        corners.AddRange(new[] {
            new PointF(left+2*s, bottom), new PointF(left+2*s, bottom-s), new PointF(left+s, bottom-s),
            new PointF(left+s, bottom-2*s), new PointF(left, bottom-2*s), new PointF(left, top+2*s),
            new PointF(left+s, top+2*s), new PointF(left+s, top+s), new PointF(left+2*s, top+s)
        });
        var path = new GraphicsPath();
        path.AddPolygon(corners.ToArray());
        return path;
    }

    private static void AddPointer(List<PointF> corners, float x, float y, bool up)
    {
        // Trace both sides in the same winding as the frame so there is no seam at the mouth.
        float dir = up ? -1 : 1;
        corners.AddRange(new[] {
            new PointF(x+8*dir, y), new PointF(x+8*dir, y+3*dir),
            new PointF(x+5*dir, y+3*dir), new PointF(x+5*dir, y+6*dir),
            new PointF(x+2*dir, y+6*dir), new PointF(x+2*dir, y+9*dir),
            new PointF(x-2*dir, y+9*dir), new PointF(x-2*dir, y+6*dir),
            new PointF(x-5*dir, y+6*dir), new PointF(x-5*dir, y+3*dir),
            new PointF(x-8*dir, y+3*dir), new PointF(x-8*dir, y)
        });
    }

    internal static void Speech(Graphics g, RectangleF r, float x, bool up)
    {
        x = Math.Max(r.Left+15, Math.Min(r.Right-15, (float)Math.Round(x)));
        using (var shape = Outline(r, 3, x, up))
        using (var body = new SolidBrush(Panel))
        using (var border = new Pen(Mint, Rim))
        using (var accent = new SolidBrush(Violet)) {
            g.FillPath(body, shape);
            g.DrawPath(border, shape);
            g.FillRectangle(accent, r.Right-16, r.Top+5, 5, 2);
            g.FillRectangle(accent, r.Right-11, r.Top+7, 2, 3);
        }
    }

    internal static void MailGlyph(Graphics g, RectangleF box, Color ink)
    {
        // A 16 by 12 logical-pixel envelope, with a two-pixel stroke on every side.
        var state = g.Save();
        g.TranslateTransform(box.Left, box.Top);
        g.ScaleTransform(box.Width/16f, box.Height/12f);
        g.SmoothingMode = SmoothingMode.None;
        using (var line = new SolidBrush(ink)) {
            g.FillRectangle(line, 1, 0, 14, 2);
            g.FillRectangle(line, 1, 10, 14, 2);
            g.FillRectangle(line, 0, 1, 2, 10);
            g.FillRectangle(line, 14, 1, 2, 10);
            for (int i = 0; i < 4; i++) {
                g.FillRectangle(line, 1+2*i, 2+i, 2, 2);
                g.FillRectangle(line, 13-2*i, 2+i, 2, 2);
            }
        }
        g.Restore(state);
    }
}
