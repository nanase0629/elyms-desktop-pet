using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Offsets are logical desktop pixels relative to the user's chosen perch.
internal sealed class PetWalk
{
    internal static int ActionId { get { return PetActions.All.Length + 1; } }
    private readonly Random random;
    private PointF start, target;
    private long due = 1400, lastTick;
    private double elapsed, duration, lead;
    private int steps;
    internal PointF Offset { get; private set; }
    internal bool Moving { get; private set; }
    internal double Phase { get; private set; }
    internal float Weight { get; private set; }
    internal int Direction { get; private set; }

    internal PetWalk(Random random) { this.random = random; }

    internal void Reset(long now)
    {
        Offset = PointF.Empty;
        Moving = false;
        Weight = 0;
        due = now + 1800;
    }

    internal void Stop(long now)
    {
        if (!Moving) return;
        Moving = false;
        Weight = 0;
        due = now + random.Next(10000, 23001);
    }

    private static float Limit(float v, float lo, float hi) { return Math.Max(lo, Math.Min(hi, v)); }

    internal void Advance(long now, bool eligible, Point home, Rectangle workArea, Size size, float dpi)
    {
        float left = Math.Max(-72, (workArea.Left - home.X) / dpi);
        float right = Math.Min(72, (workArea.Right - size.Width - home.X) / dpi);
        float top = Math.Max(-16, (workArea.Top - home.Y) / dpi);
        float bottom = Math.Min(16, (workArea.Bottom - size.Height - home.Y) / dpi);
        Offset = new PointF(Limit(Offset.X, left, right), Limit(Offset.Y, top, bottom));
        if (!eligible || (Moving && (target.X < left || target.X > right || target.Y < top || target.Y > bottom))) {
            Stop(now);
            return;
        }
        if (!Moving) {
            if (now < due) return;
            float roomLeft = Offset.X - left, roomRight = right - Offset.X;
            if (Math.Max(roomLeft, roomRight) < 12) { due = now + 4000; return; }
            Direction = roomLeft < 26 ? 1 : roomRight < 26 ? -1 : random.Next(2) == 0 ? -1 : 1;
            start = Offset;
            target = new PointF(
                Limit(start.X + Direction * random.Next(35, 70), left, right),
                Limit(start.Y + random.Next(-10, 11), top, bottom));
            // Occasionally stroll back to the original perch.
            if (Math.Abs(start.X) >= 26 && random.Next(3) == 0) target = PointF.Empty;
            Direction = target.X >= start.X ? 1 : -1;
            float stride = Math.Max(5, size.Width / dpi / 170f * 9);
            steps = Math.Max(2, (int)Math.Round(Math.Abs(target.X - start.X) / stride));
            duration = 460 + steps * random.Next(310, 386);
            lead = random.Next(2) * Math.PI;
            lastTick = now;
            elapsed = 0;
            Moving = true;
        }
        elapsed += Math.Max(0, Math.Min(90, now - lastTick));
        lastTick = now;
        double t = Math.Min(1, elapsed / duration);
        // Ease the first and last fifth, keeping a steady cadence in the middle.
        const double ramp = .2;
        double travel = t < ramp ? t*t/(2*ramp) : t > 1-ramp ?
            (1-ramp) - (1-t)*(1-t)/(2*ramp) : t-ramp/2;
        float p = (float)(travel / (1-ramp));
        Offset = new PointF(start.X + (target.X-start.X)*p, start.Y + (target.Y-start.Y)*p);
        Phase = lead + p * steps * Math.PI;
        float edge = (float)Math.Min(1, Math.Min(t, 1-t) / ramp);
        Weight = edge * edge * (3-2*edge);
        if (t >= 1) { Offset = target; Stop(now); }
    }
}

// Keep the costume, clip and hair on their original side when changing direction.
internal sealed class PetWalkArt : IDisposable
{
    private const int BootsX = 194, BootsY = 500, BootsWidth = 112, BootsHeight = 118;
    private readonly Bitmap body, leftBoot, rightBoot;

    internal PetWalkArt(Bitmap original)
    {
        body = new Bitmap(455, 622, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(body)) {
            g.DrawImage(original, new Rectangle(0, 0, body.Width, body.Height),
                0, 0, original.Width, original.Height, GraphicsUnit.Pixel);
        }
        leftBoot = new Bitmap(BootsWidth, BootsHeight, PixelFormat.Format32bppPArgb);
        rightBoot = new Bitmap(BootsWidth, BootsHeight, PixelFormat.Format32bppPArgb);
        for (int row = 0; row < BootsHeight; row++) {
            int left = Math.Max(197, 211 - row / 2), right = Math.Min(303, 292 + row / 2);
            for (int x = left; x <= right; x++) {
                Color c = body.GetPixel(x, BootsY + row);
                if (c.A == 0) continue;
                (x < 252 ? leftBoot : rightBoot).SetPixel(x - BootsX, row, c);
                body.SetPixel(x, BootsY + row, Color.Transparent);
            }
        }
    }

    internal Bitmap Draw(Size size, double frame, double phase, float weight, int direction)
    {
        var scene = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(scene)) {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float scale = Math.Min(size.Width/170f, size.Height/190f);
            g.TranslateTransform((size.Width-170*scale)/2, (size.Height-190*scale)/2);
            g.ScaleTransform(scale, scale);
            PetArt.Platform(g, frame, 0, 169);
            float swing = (float)Math.Sin(phase);
            float lift = (float)Math.Cos(phase);
            float spring = weight * swing * swing;
            g.TranslateTransform(85 + weight * swing * .65f, 169 - spring * 1.65f);
            g.RotateTransform(weight * (direction * 1.8f + swing * .55f));
            float spriteScale = Math.Min(136f/body.Width, 156f/body.Height);
            g.ScaleTransform(spriteScale, spriteScale);
            g.TranslateTransform(-body.Width/2f, -body.Height);
            DrawBoot(g, leftBoot, direction * swing * weight, Math.Max(0, lift) * weight);
            DrawBoot(g, rightBoot, -direction * swing * weight, Math.Max(0, -lift) * weight);
            g.DrawImage(body, new Rectangle(0, 0, body.Width, body.Height), 0, 0, body.Width, body.Height, GraphicsUnit.Pixel);
        }
        return scene;
    }

    private static void DrawBoot(Graphics g, Bitmap boot, float swing, float lift)
    {
        // The knee stays attached. The planted foot travels back as the swing foot clears the floor.
        var corners = new[] {new PointF(BootsX, BootsY), new PointF(BootsX + BootsWidth, BootsY),
            new PointF(BootsX + 19*swing, BootsY + BootsHeight - 15*lift)};
        g.DrawImage(boot, corners, new Rectangle(0, 0, BootsWidth, BootsHeight), GraphicsUnit.Pixel);
    }

    public void Dispose() { body.Dispose(); leftBoot.Dispose(); rightBoot.Dispose(); }
}
