using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

public static class PetChecks
{
    private const int PetWidth = 178, PetHeight = 214;
    private static readonly string[] ModeNames = { "roam", "wave", "focus", "sleep" };

    // Use premultiplied channels so invisible RGB and tiny edge rounding never
    // register as visible motion. Also count the weighted position of pattern ink.
    private sealed class Pixels
    {
        public readonly int Width, Height;
        public readonly int[] Data;
        public int Visible, Opaque;
        public long Alpha, WeightedX;

        public Pixels(Bitmap bitmap)
        {
            Width = bitmap.Width;
            Height = bitmap.Height;
            Data = new int[Width * Height];
            BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, Width, Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < Height; y++)
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), Data, y * Width, Width);
            }
            finally { bitmap.UnlockBits(bits); }
            for (int i = 0; i < Data.Length; i++)
            {
                int a = (int)((uint)Data[i] >> 24);
                if (a > 0) Visible++;
                if (a == 255) Opaque++;
                Alpha += a;
                WeightedX += a * (i % Width);
            }
        }

        public int Changes(Pixels other, Rectangle region)
        {
            if (Width != other.Width || Height != other.Height) throw new ArgumentException("Unequal frame size.");
            int changed = 0;
            for (int y = region.Top; y < region.Bottom; y++)
            for (int x = region.Left; x < region.Right; x++)
            {
                int i = y * Width + x;
                uint a = (uint)Data[i], b = (uint)other.Data[i];
                if (a == b || ((a | b) >> 24) == 0) continue;
                for (int shift = 0; shift <= 24; shift += 8)
                {
                    int delta = (int)((a >> shift) & 255) - (int)((b >> shift) & 255);
                    if (Math.Abs(delta) < 4) continue;
                    changed++;
                    break;
                }
            }
            return changed;
        }

        public bool ClearStrip(bool left, int width)
        {
            int start = left ? 0 : Width - width;
            for (int y = 0; y < Height; y++)
                for (int x = start; x < start + width; x++)
                    if ((uint)Data[y * Width + x] >> 24 != 0) return false;
            return true;
        }
    }

    private static Pixels SpritePixels(Image sprite)
    {
        const int w = 96, h = 112;
        using (Bitmap scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
        {
            using (Graphics g = Graphics.FromImage(scaled))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(sprite, new Rectangle(0, 0, w, h));
            }
            return new Pixels(scaled);
        }
    }

    private static Bitmap Render(Image[] sprites, int mode, int frame)
    {
        Image sprite = mode == 1 ? sprites[2] : mode == 2 ? sprites[3] : sprites[0];
        return PetArt.Pet(sprite, sprites[1], PetWidth, PetHeight, frame, mode, false);
    }

    private static void CheckPoses(FrameChecks.Results results, Image[] sprites)
    {
        if (sprites == null || (sprites.Length != 4 && sprites.Length != 5) || Array.Exists(sprites, s => s == null))
            throw new ArgumentException("Four standard pose images and an optional held pose are supported.");
        Pixels[] originals = new Pixels[4], frames = new Pixels[4];
        Rectangle visibleCanvas = new Rectangle(0, 0, PetWidth, PetHeight);
        // The central area excludes the moving pedestal indicator at the bottom.
        Rectangle figure = new Rectangle(PetWidth / 5, PetHeight / 8, PetWidth * 3 / 5, PetHeight * 3 / 5);
        for (int mode = 0; mode < ModeNames.Length; mode++)
        {
            string name = ModeNames[mode];
            originals[mode] = SpritePixels(sprites[mode]);
            Pixels image = originals[mode];
            results.Check("sprite_" + mode + "_cutout", image.Opaque > 50 && image.Visible < image.Data.Length * .98);
            using (Bitmap first = Render(sprites, mode, 5))
            using (Bitmap second = Render(sprites, mode, 22))
            {
                Pixels baseFrame = new Pixels(first);
                frames[mode] = baseFrame;
                results.Check(name + "_size", first.Size == visibleCanvas.Size && second.Size == visibleCanvas.Size);
                results.Check(name + "_contains_character_and_clear_space",
                    baseFrame.Opaque > 100 && baseFrame.Visible < baseFrame.Data.Length * .92);
                int changed = baseFrame.Changes(new Pixels(second), figure);
                results.Record(name + "_animated_figure_pixels", changed.ToString(CultureInfo.InvariantCulture));
                results.Check(name + "_animated", changed >= 20);
            }
        }
        for (int i = 0; i < frames.Length; i++)
        for (int j = i + 1; j < frames.Length; j++)
        {
            results.Check("sprites_" + i + "_" + j + "_distinct",
                originals[i].Changes(originals[j], new Rectangle(0, 0, originals[i].Width, originals[i].Height)) >= 12);
            results.Check(ModeNames[i] + "_" + ModeNames[j] + "_distinct",
                frames[i].Changes(frames[j], visibleCanvas) >= 24);
        }
        if (sprites.Length == 5) CheckLift(results, sprites, visibleCanvas);
    }

    private static bool ClearBorder(Pixels pixels)
    {
        if (!pixels.ClearStrip(true, 1) || !pixels.ClearStrip(false, 1)) return false;
        for (int x = 0; x < pixels.Width; x++)
            if ((uint)pixels.Data[x] >> 24 != 0 ||
                (uint)pixels.Data[(pixels.Height - 1) * pixels.Width + x] >> 24 != 0) return false;
        return true;
    }

    private static void CheckLift(FrameChecks.Results results, Image[] sprites, Rectangle canvas)
    {
        Pixels heldSource = SpritePixels(sprites[4]);
        Pixels idleSource = SpritePixels(sprites[0]);
        results.Check("held_distinct_source", heldSource.Opaque > 50 &&
            heldSource.Changes(idleSource, new Rectangle(0, 0, heldSource.Width, heldSource.Height)) >= 100);
        using (Bitmap left = PetArt.Held(sprites[4], canvas.Width, canvas.Height, 5, -720))
        using (Bitmap right = PetArt.Held(sprites[4], canvas.Width, canvas.Height, 5, 720))
        using (Bitmap fall = PetArt.Landing(sprites[0], canvas.Width, canvas.Height, 0, 500))
        using (Bitmap contact = PetArt.Landing(sprites[0], canvas.Width, canvas.Height, 1, 500))
        using (Bitmap settle = PetArt.Landing(sprites[0], canvas.Width, canvas.Height, 7, 500))
        using (Bitmap idle = Render(sprites, 0, 0))
        {
            Pixels a = new Pixels(left), b = new Pixels(right), c = new Pixels(fall), d = new Pixels(contact);
            results.Check("held_follows_drag_direction", a.Changes(b, canvas) > 100);
            results.Check("landing_compresses", c.Changes(d, canvas) > 100);
            results.Check("lift_frames_fit", ClearBorder(a) && ClearBorder(b) && ClearBorder(c) && ClearBorder(d));
            results.Check("landing_returns_to_idle", new Pixels(settle).Changes(new Pixels(idle), canvas) == 0);
        }
    }

    private static void CheckPatterns(FrameChecks.Results results)
    {
        const int w = 96, h = 371;
        Pixels[] light = new Pixels[2];
        for (int variant = 0; variant < 2; variant++)
        for (int side = 0; side < 2; side++)
        {
            bool left = side == 0, dark = variant == 1;
            string key = (dark ? "dark_" : "light_") + (left ? "left_" : "right_");
            using (Bitmap off = PetArt.Pattern(left, w, h, 1.25f, dark, 0))
            using (Bitmap subtle = PetArt.Pattern(left, w, h, 1.25f, dark, 1))
            using (Bitmap strong = PetArt.Pattern(left, w, h, 1.25f, dark, 2))
            {
                Pixels a = new Pixels(subtle), b = new Pixels(strong);
                results.Check(key + "off_is_clear", new Pixels(off).Visible == 0);
                results.Check(key + "size", subtle.Size == new Size(w, h) && strong.Size == subtle.Size);
                results.Check(key + "visible_on_transparent", a.Visible >= 50 && a.Visible < a.Data.Length / 2);
                results.Check(key + "strength_increases_ink", b.Alpha > a.Alpha * 1.2);
                double center = a.Alpha == 0 ? .5 : a.WeightedX / (double)(a.Alpha * w);
                results.Check(key + "anchored_to_outer_edge", left ? center < .4 : center > .6);
                results.Check(key + "inner_margin_clear", a.ClearStrip(!left, w / 4) && b.ClearStrip(!left, w / 4));
                if (dark)
                    results.Check(key + "distinct_from_light", a.Changes(light[side], new Rectangle(0, 0, w, h)) >= 30);
                else
                    light[side] = a;
            }
        }
    }

    public static int Run(Image[] sprites, string dest)
    {
        FrameChecks.Results results = new FrameChecks.Results();
        try
        {
            CheckPoses(results, sprites);
            CheckPatterns(results);
            using (Bitmap pet = Render(sprites, 0, 5))
                FrameChecks.CheckPetLayer(results, pet);
        }
        catch (Exception ex)
        {
            results.Check("test_execution", false);
            results.Record("error_type", ex.GetType().Name);
        }
        try { results.Save(dest); }
        catch (Exception) { return 1; }
        return results.Failed ? 1 : 0;
    }
}
