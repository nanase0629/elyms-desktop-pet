using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class PetArt
{
    private static readonly Color Ice = Color.FromArgb(111, 231, 239);
    private static readonly Color Cobalt = Color.FromArgb(125, 151, 251);
    private static readonly Color Iris = Color.FromArgb(225, 182, 241);
    private static readonly Color Pearl = Color.FromArgb(244, 250, 255);
    private static readonly Color Navy = Color.FromArgb(27, 39, 63);
    private const double Tau = 2 * Math.PI;

    // Art is authored in 105 ms beats. Keep fractions so faster presentation
    // samples the same curves between beats without speeding up the motion.
    internal const int BeatMilliseconds = 105;
    private static float Wave(double frame, int period)
    {
        return (float)Math.Sin(Tau * (frame % period) / period);
    }

    private static void Diamond(Graphics g, Brush brush, float x, float y, float r)
    {
        g.FillPolygon(brush, new PointF[] { new PointF(x, y - r), new PointF(x + r, y),
            new PointF(x, y + r), new PointF(x - r, y) });
    }

    public static Bitmap Pet(Image sprite, Image blink, int width, int height,
                             int frame, int mode, bool faceLeft)
    {
        return Companion(sprite,blink,width,height,frame,mode,faceLeft,-1);
    }
    private static float Pulse(double frame,int start,int rise,int hold,int fall)
    {
        float time=(float)(frame-start);
        if(time<0 || time>=rise+hold+fall)return 0;
        float u=time<rise?time/(float)rise:time<=rise+hold?1:(rise+hold+fall-time)/(float)fall;
        return u*u*(3-2*u);
    }
    internal static float SpeechNod(double beat) {return Pulse(beat,0,2,4,5);}
    internal static Bitmap Companion(Image sprite,Image blink,int width,int height,
                                     double frame,int mode,bool faceLeft,double speechBeat)
    {
        if (sprite == null) throw new ArgumentNullException("sprite");
        if (mode == 4) return HeldAt(sprite, width, height, frame, 0);
        if (mode == 5) return LandingAt(sprite, width, height, (float)frame, 0);
        Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float scale = Math.Min(width / 170f, height / 190f);
            g.TranslateTransform((width - scale * 170) / 2, (height - scale * 190) / 2);
            g.ScaleTransform(scale, scale);

            float side = faceLeft ? -1f : 1f;
            float breath = Wave(frame, mode == 3 ? 42 : 32);
            float foot = 169;
            float center = 85;
            float tilt = side * 0.6f * breath;
            float squash = 1 + 0.007f * breath;
            if (mode == 1)
            {
                float sway = Wave(frame, 19);
                center += side * 3.6f * sway;
                foot -= (0.5f - 0.5f * Wave(frame, 19)) * 5.5f;
                tilt = side * (2.0f + 3f * sway);
            }
            else if (mode == 2)
            {
                center -= side * 3;
                tilt = side * (1.6f + 0.6f * Wave(frame, 35));
            }
            else if (mode == 3)
            {
                foot += 1;
                squash = 0.95f + 0.010f * breath;
                tilt = side * (2.3f + 0.8f * breath);
            }

            Platform(g, frame, mode, foot);
            double beat=frame%109;
            float smile=mode==0?Math.Max(Pulse(beat,65,3,5,4),SpeechNod(speechBeat)):0;
            float blinkAmount=mode==0?Math.Max(smile,Math.Max(Pulse(beat,14,1,1,2),Pulse(beat,49,1,1,1))):0;
            foot+=smile*1.4f; tilt+=side*smile*2.6f;
            Image expression=mode==3 && blink!=null?blink:sprite;
            float spriteScale = Math.Min(136f / sprite.Width, 156f / sprite.Height);
            float sw = sprite.Width * spriteScale;
            float sh = sprite.Height * spriteScale * squash;
            GraphicsState figure = g.Save();
            g.TranslateTransform(center, foot);
            g.RotateTransform(tilt);
            // The costume and hair clip are asymmetric. Only effects and motion change sides.
            g.DrawImage(expression, new RectangleF(-sw / 2, -sh, sw, sh));
            if(blinkAmount>0 && blink!=null) {
                // Use the registered closed-eye drawing only inside the face. The hair,
                // hands and clothes stay in the same pose throughout a blink.
                var crop=new RectangleF(blink.Width*.36f,blink.Height*.29f,blink.Width*.38f,blink.Height*.15f);
                var face=new RectangleF(sw*(.36f-.5f),sh*(.29f-1),sw*.38f,sh*.15f);
                using(var tint=new ImageAttributes()) {
                    tint.SetColorMatrix(new ColorMatrix{Matrix33=blinkAmount});
                    g.DrawImage(blink,new[]{face.Location,new PointF(face.Right,face.Top),new PointF(face.Left,face.Bottom)},
                        crop,GraphicsUnit.Pixel,tint);
                }
                if(smile>0) {
                    using(var blush=new SolidBrush(Color.FromArgb((int)(78*smile),242,145,167))) {
                        g.FillEllipse(blush,-.065f*sw,-.615f*sh,.061f*sw,.017f*sh);
                        g.FillEllipse(blush,.12f*sw,-.622f*sh,.058f*sw,.017f*sh);
                    }
                    using(var mouth=new Pen(Color.FromArgb((int)(205*smile),135,77,92),.8f))
                        g.DrawBezier(mouth,.029f*sw,-.586f*sh,.043f*sw,-.568f*sh,.065f*sw,-.574f*sh,.08f*sw,-.59f*sh);
                }
            }
            g.Restore(figure);
            if (mode == 1) Signal(g, frame);
            if (mode == 2) Scan(g, frame, side);
            if (mode == 3) Dream(g, frame, side);
        }
        return bitmap;
    }

    // Velocity is horizontal motion in logical pixels per second. Facing and costume stay intact.
    public static Bitmap Held(Image sprite, int width, int height, int frame, float velocity)
    {
        return HeldAt(sprite,width,height,frame,velocity);
    }
    internal static Bitmap HeldAt(Image sprite, int width, int height, double frame, float velocity)
    {
        if (sprite == null) throw new ArgumentNullException("sprite");
        Bitmap image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(image))
        {
            LiftCanvas(g, width, height);
            float v = MotionSpeed(velocity);
            float ease = (float)(1 - Math.Exp(-Math.Max(frame, 0) * 0.73));
            float drift = Wave(frame, 26);
            float angle = v * 8.0f + drift * 2.45f + Wave(frame, 47) * 0.7f;
            float anchorX = 85 + v * 1.8f;
            float anchorY = 24 - 4 * ease + 1.3f * Wave(frame, 33);
            float scale = Math.Min(136f / sprite.Width, 156f / sprite.Height);
            float sw = sprite.Width * scale, sh = sprite.Height * scale;
            Platform(g, frame, 0, 153 - 2 * ease);
            if (Math.Abs(v) > .10f) DragTrail(g, frame, v);
            // The upper face stays pinned, while the hair ends, coat and legs lag behind the grip.
            float textureScale = Math.Max(.8f, Math.Min(2.5f, Math.Min(width / 170f, height / 190f)));
            float bend = -v * 5.0f + Wave(frame + 3, 23) * 1.75f;
            float flutter = Wave(frame, 15) * (1f + Math.Abs(v) * 1.5f);
            using (Bitmap flexible = FlexLowerHalf(sprite, sw, sh, textureScale, bend, flutter))
                AnchoredSprite(g, flexible, anchorX, anchorY, flexible.Width / textureScale,
                    flexible.Height / textureScale, .055f, angle);
            // A small orbital marker around the suspension point, above the fringe.
            float phase = (float)(frame % 54) * (360f / 54);
            float ringY = anchorY - 13;
            using (Pen shade = new Pen(Color.FromArgb(113, Navy), 2.15f))
            using (Pen aqua = new Pen(Color.FromArgb(214, Ice), 1.12f))
            using (Pen violet = new Pen(Color.FromArgb(210, Iris), 1.12f))
            using (SolidBrush glint = new SolidBrush(Pearl))
            {
                RectangleF ring = new RectangleF(anchorX - 13, ringY - 3.3f, 26, 6.6f);
                g.DrawArc(shade, ring, phase, 110);
                g.DrawArc(aqua, ring, phase, 110);
                g.DrawArc(violet, ring, phase + 157, 78);
                double a = phase * Math.PI / 180;
                Diamond(g, glint, anchorX + 13 * (float)Math.Cos(a), ringY + 3.3f * (float)Math.Sin(a), 1.15f);
            }
        }
        return image;
    }

    // Distinct contact, recoil and settling poses, sampled once per animation tick (~105 ms).
    private static readonly float[] LandingFoot = { 155, 170, 163, 166.5f, 169.6f, 168.4f, 169 };
    private static readonly float[] LandingHeight = { .97f, .885f, 1.026f, 1.008f, .983f, 1.005f, 1f };
    private static readonly float[] LandingTilt = { 5f, 2f, -2.7f, -1.2f, 1.15f, -.45f, 0 };
    public static Bitmap Landing(Image sprite, int width, int height, int frame, float initialVelocity)
    {
        return LandingAt(sprite,width,height,frame,initialVelocity);
    }
    internal static Bitmap LandingAt(Image sprite,int width,int height,float position,float initialVelocity)
    {
        if (sprite == null) throw new ArgumentNullException("sprite");
        if (position >= LandingFoot.Length)
            return Companion(sprite, null, width, height, position - LandingFoot.Length, 0, false, -1);
        position=Math.Max(0,position);
        int stage=(int)position, next=Math.Min(stage+1,LandingFoot.Length-1);
        float u=position-stage;
        u=u*u*(3-2*u);
        float v = MotionSpeed(initialVelocity);
        float stretch = LandingHeight[stage]+(LandingHeight[next]-LandingHeight[stage])*u;
        float foot = LandingFoot[stage]+(LandingFoot[next]-LandingFoot[stage])*u;
        float tilt=LandingTilt[stage]+(LandingTilt[next]-LandingTilt[stage])*u;
        float scale = Math.Min(136f / sprite.Width, 156f / sprite.Height);
        Bitmap image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(image))
        {
            LiftCanvas(g, width, height);
            Platform(g, stage, 0, foot);
            if (position >= 1 && position < 6)
            {
                float fade = (6 - position) / 5f;
                float radius = 29 + position * 7.4f, ry = 4.2f + position * 1.25f;
                RectangleF ring = new RectangleF(85 - radius, 172 - ry, 2 * radius, 2 * ry);
                using (Pen wave = new Pen(Color.FromArgb((int)(205 * fade), Ice), 1.2f))
                using (Pen echo = new Pen(Color.FromArgb((int)(170 * fade), Iris), 1f))
                using (SolidBrush grain = new SolidBrush(Color.FromArgb((int)(190 * fade), Ice)))
                {
                    g.DrawArc(wave, ring, 12, 112);
                    g.DrawArc(echo, ring, 153, 80);
                    Diamond(g, grain, 85 - radius + 2, 168 - 1.4f * stage, 1.45f);
                    Diamond(g, grain, 85 + radius - 1, 169 - .8f * stage, 1.0f);
                }
            }
            float sw = sprite.Width * scale * (1 + (1 - stretch) * .53f);
            float sh = sprite.Height * scale * stretch;
            AnchoredSprite(g, sprite, 85 + v * tilt * .46f, foot, sw, sh, 1, v * tilt);
        }
        return image;
    }

    private static float MotionSpeed(float pixelsPerSecond)
    {
        if (Single.IsNaN(pixelsPerSecond)) return 0;
        return Math.Max(-1, Math.Min(1, pixelsPerSecond / 720f));
    }

    private static void LiftCanvas(Graphics g, int width, int height)
    {
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float scale = Math.Min(width / 170f, height / 190f);
        g.TranslateTransform((width - scale * 170) / 2, (height - scale * 190) / 2);
        g.ScaleTransform(scale, scale);
    }

    private static void AnchoredSprite(Graphics g, Image sprite, float cx, float cy,
                                       float sw, float sh, float anchor, float degrees)
    {
        // Keep the camera at the same scale as the grip swings. The padded corners
        // are transparent; shift the pivot inward if the rotated rectangle overhangs.
        double rad = degrees * Math.PI / 180;
        float c = (float)Math.Cos(rad), s = (float)Math.Sin(rad);
        float minX=float.MaxValue,maxX=float.MinValue,minY=float.MaxValue,maxY=float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 - .5f) * sw, y = (i / 2 - anchor) * sh;
            float dx = x * c - y * s, dy = x * s + y * c;
            minX=Math.Min(minX,dx);maxX=Math.Max(maxX,dx);
            minY=Math.Min(minY,dy);maxY=Math.Max(maxY,dy);
        }
        cx=maxX-minX>164 ? 85-(minX+maxX)/2 : Math.Max(3-minX,Math.Min(167-maxX,cx));
        cy=maxY-minY>184 ? 95-(minY+maxY)/2 : Math.Max(3-minY,Math.Min(187-maxY,cy));
        GraphicsState saved = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(degrees);
        g.DrawImage(sprite, new RectangleF(-sw / 2, -sh * anchor, sw, sh));
        g.Restore(saved);
    }

    private static void DragTrail(Graphics g, double frame, float v)
    {
        float speed = Math.Abs(v);
        GraphicsState saved = g.Save();
        g.TranslateTransform(85, 0);
        // The stream trails opposite the drag, like the character's dangling cuffs and ribbons.
        g.ScaleTransform(v > 0 ? -1 : 1, 1);
        float flutter = Wave(frame, 15) * 2.4f;
        float end = 53 + 20 * speed;
        using (Pen lower = new Pen(Color.FromArgb((int)(146 * speed), Ice), .95f))
        using (Pen upper = new Pen(Color.FromArgb((int)(157 * speed), Iris), 1.05f))
        using (SolidBrush beacon = new SolidBrush(Color.FromArgb((int)(174 * speed), Pearl)))
        {
            g.DrawBezier(upper, 35, 107, 50, 108, end - 8, 98 + flutter, end, 98 + flutter);
            g.DrawBezier(lower, 37, 117, 49, 117, end - 11, 109 + flutter, end - 5, 108 + flutter);
            Diamond(g, beacon, end + 3, 97 + flutter, 1.3f);
        }
        g.Restore(saved);
    }

    private static Bitmap FlexLowerHalf(Image sprite, float sw, float sh, float scale, float bend, float flutter)
    {
        int h = Math.Max(1, (int)Math.Round(sh * scale));
        int w = Math.Max(1, (int)Math.Round(sw * scale));
        int pad = (int)Math.Ceiling((Math.Abs(bend) + Math.Abs(flutter)) * scale) + 2;
        Bitmap image = new Bitmap(w + 2 * pad, h, PixelFormat.Format32bppPArgb);
        using (Graphics stage = Graphics.FromImage(image))
        {
            stage.InterpolationMode = InterpolationMode.HighQualityBicubic;
            stage.PixelOffsetMode = PixelOffsetMode.HighQuality;
            stage.DrawImage(sprite, new Rectangle(pad, 0, w, h));
        }
        Rectangle surface = new Rectangle(0, 0, image.Width, image.Height);
        BitmapData bits = image.LockBits(surface, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int bytes = image.Width * 4;
            byte[] row = new byte[bytes];
            for (int y = (int)(h * .33f); y < h; y++)
            {
                float t = Math.Max(0, (y / (float)h - .33f) / .67f);
                float smooth = t * t * (3 - 2 * t);
                int shift = 4 * (int)Math.Round(scale * (bend * smooth + flutter * Math.Sin(Math.PI * t)));
                if (shift == 0) continue;
                IntPtr line = IntPtr.Add(bits.Scan0, y * bits.Stride);
                Marshal.Copy(line, row, 0, bytes);
                int amount = Math.Abs(shift);
                Buffer.BlockCopy(row, shift < 0 ? amount : 0, row, shift > 0 ? amount : 0, bytes - amount);
                Array.Clear(row, shift > 0 ? 0 : bytes - amount, amount);
                Marshal.Copy(row, 0, line, bytes);
            }
        }
        finally { image.UnlockBits(bits); }
        return image;
    }

    internal static void Platform(Graphics g, double frame, int mode, float foot)
    {
        float lift=Math.Min(20,Math.Max(0,169-foot));
        using(var haze=new SolidBrush(Color.FromArgb(24-(int)(lift*.65),Navy)))
        using(var contact=new SolidBrush(Color.FromArgb(42-(int)(lift*1.6),Navy))) {
            g.FillEllipse(haze,54+lift*.35f,166,62-lift*.7f,8);
            g.FillEllipse(contact,66+lift*.2f,167.5f,38-lift*.4f,4.5f);
        }
    }

    private static void Signal(Graphics g, double frame)
    {
        GraphicsState local = g.Save();
        // The waving hand is on the viewer's left in the actual pose.
        g.TranslateTransform(41, 63 + Wave(frame, 19) * 2);
        g.ScaleTransform(-1, 1);
        for (int i = 0; i < 3; i++)
        {
            float travel = (float)((frame + 8 * i) % 24) / 24f;
            float radius = 5 + 19 * travel;
            using (Pen pen = new Pen(Color.FromArgb((int)(218 * (1 - travel)), i == 1 ? Iris : Ice), 1.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, -radius, -radius, 2 * radius, 2 * radius, -74, 66);
            }
        }
        using (SolidBrush point = new SolidBrush(Pearl)) Diamond(g, point, 0, 0, 2.2f);
        g.Restore(local);
    }

    private static void Scan(Graphics g, double frame, float side)
    {
        GraphicsState local = g.Save();
        g.TranslateTransform(side > 0 ? 131 : 39, 111 + 1.3f * Wave(frame, 36));
        g.ScaleTransform(side, 1);
        float scan = (float)(frame % 32) / 32f;
        float head = scan * 28;
        using (Pen echo = new Pen(Color.FromArgb(140, Cobalt), 0.8f))
        using (Pen trace = new Pen(Color.FromArgb(195, Ice), 1f))
        using (SolidBrush dot = new SolidBrush(Color.FromArgb(218, Pearl)))
        using (SolidBrush lilac = new SolidBrush(Color.FromArgb(160, Iris)))
        {
            // The source already holds a terminal. Trace a small stream outside its silhouette.
            g.DrawLine(echo, 0, 0, 11, 0);
            g.DrawLine(echo, 15, 0, 29, 0);
            g.DrawLine(trace, Math.Max(0, head - 5), 0, head, 0);
            Diamond(g, dot, head, 0, 1.35f);
            g.DrawLines(echo, new PointF[] { new PointF(11, 5), new PointF(17, 5),
                new PointF(20, 8), new PointF(24, 8) });
            Diamond(g, lilac, 26, 8, 1.2f);
        }
        g.Restore(local);
    }

    private static void Dream(Graphics g, double frame, float side)
    {
        for (int i = 0; i < 3; i++)
        {
            float rise = (float)((frame + 16 * i) % 48) / 48f;
            float opacity = (float)Math.Sin(Math.PI * rise);
            float x = (side > 0 ? 134 : 36) + side * (rise * 14 + 3 * (float)Math.Sin(Tau * rise));
            float y = 76 - rise * 39;
            float r = 2.6f + 2.8f * rise;
            using (Pen outline = new Pen(Color.FromArgb((int)(180 * opacity), i == 1 ? Ice : Iris), 1f))
            using (SolidBrush glow = new SolidBrush(Color.FromArgb((int)(40 * opacity), Cobalt)))
            using (SolidBrush glint = new SolidBrush(Color.FromArgb((int)(200 * opacity), Pearl)))
            {
                g.FillEllipse(glow, x - r, y - r, 2 * r, 2 * r);
                g.DrawEllipse(outline, x - r, y - r, 2 * r, 2 * r);
                Diamond(g, glint, x - r / 3, y - r / 3, 1.1f);
            }
        }
    }

    public static Bitmap Pattern(bool left, int width, int height, float dpiScale, bool dark, int strength)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0)
            throw new ArgumentOutOfRangeException("dpiScale");
        Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            if (strength <= 0) return bitmap;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float mapWidth = Math.Min(105f, width / dpiScale * 0.77f);
            float mapHeight = height / dpiScale;
            if (!left) { g.TranslateTransform(width, 0); g.ScaleTransform(-1, 1); }
            g.ScaleTransform(dpiScale, dpiScale);
            g.ScaleTransform(mapWidth / 100f, 1);
            int alpha = strength >= 2 ? (dark ? 137 : 115) : (dark ? 68 : 55);
            Color blue = dark ? Cobalt : Color.FromArgb(66, 82, 151);
            Color cyan = dark ? Ice : Color.FromArgb(17, 119, 129);
            Color lilac = dark ? Iris : Color.FromArgb(123, 75, 150);
            using (LinearGradientBrush crest = Fade(cyan, alpha))
            using (LinearGradientBrush trough = Fade(blue, alpha))
            using (LinearGradientBrush signal = Fade(lilac, alpha))
            using (Pen c = new Pen(crest, 1.0f))
            using (Pen b = new Pen(trough, 0.9f))
            using (Pen p = new Pen(signal, 0.9f))
            {
                // Each cluster is separated by a generous band of untouched transparency.
                for (float y = left ? 41 : 74; y < mapHeight + 40; y += 233)
                {
                    int mistAlpha = dark ? 18 : 13;
                    if (strength >= 2) mistAlpha += dark ? 7 : 5;
                    Mist(g, y - 9, 1f, cyan, mistAlpha);
                    Mist(g, y + 117, 0.81f, lilac, mistAlpha - 2);
                    g.DrawBezier(b, -8, y, 13, y - 4, 17, y - 23, 35, y - 19);
                    g.DrawBezier(c, -3, y + 2, 26, y - 2, 26, y - 28, 59, y - 17);
                    g.DrawBezier(p, 37, y - 19, 50, y - 22, 57, y - 9, 76, y - 12);
                    g.DrawBezier(b, 2, y + 8, 21, y + 6, 30, y - 10, 41, y - 11);
                    Diamond(g, crest, 29, y - 22, 1.9f);
                    Diamond(g, signal, 67, y - 10, 1.5f);
                    Diamond(g, trough, 86, y - 8, 1.0f);
                    float k = y + 105;
                    g.DrawLines(p, new PointF[] { new PointF(-1, k), new PointF(10, k),
                        new PointF(14, k - 3), new PointF(19, k + 4), new PointF(25, k - 9),
                        new PointF(29, k + 1), new PointF(34, k), new PointF(43, k) });
                    g.DrawLine(b, 48, k, 58, k);
                    g.DrawLine(c, 60, k, 63, k);
                    Diamond(g, crest, 8, k + 13, 2.1f);
                    Diamond(g, trough, 15, k + 17, 1.15f);
                    g.DrawBezier(b, -5, k + 36, 7, k + 34, 12, k + 25, 24, k + 26);
                }
            }
        }
        return bitmap;
    }

    private static void Mist(Graphics g, float y, float size, Color color, int alpha)
    {
        GraphicsState local = g.Save();
        g.TranslateTransform(0, y);
        g.ScaleTransform(size, size);
        using (GraphicsPath wave = new GraphicsPath())
        {
            wave.AddBezier(-44, 12, -23, -14, 9, -27, 37, -32);
            wave.AddBezier(37, -32, 61, -38, 87, -28, 99, -13);
            wave.AddBezier(99, -13, 71, -23, 54, -13, 34, 1);
            wave.AddBezier(34, 1, 10, 20, -15, 29, -44, 25);
            wave.CloseFigure();
            using (PathGradientBrush haze = new PathGradientBrush(wave))
            {
                haze.CenterPoint = new PointF(11, -3);
                haze.CenterColor = Color.FromArgb(alpha, color);
                haze.SurroundColors = new Color[] { Color.FromArgb(0, color) };
                haze.FocusScales = new PointF(0.21f, 0.17f);
                g.FillPath(haze, wave);
            }
            // A faint dot matrix follows the wave and disappears with its tapered tip.
            g.SetClip(wave, CombineMode.Intersect);
            using (LinearGradientBrush ink = Fade(color, alpha * 2 / 3))
            {
                for (int row = -3; row <= 3; row++)
                    for (int col = 0; col <= 10; col++)
                        g.FillRectangle(ink, col * 6 + ((row & 1) == 0 ? 0 : 3), row * 6, 0.9f, 0.9f);
            }
        }
        g.Restore(local);
    }

    private static LinearGradientBrush Fade(Color color, int alpha)
    {
        LinearGradientBrush fade = new LinearGradientBrush(new PointF(-10, 0), new PointF(101, 0),
            Color.FromArgb(alpha, color), Color.FromArgb(0, color));
        ColorBlend ramp = new ColorBlend(3);
        ramp.Positions = new float[] { 0, 0.55f, 1f };
        ramp.Colors = new Color[] { Color.FromArgb(alpha, color), Color.FromArgb(alpha * 2 / 3, color),
                                   Color.FromArgb(0, color) };
        fade.InterpolationColors = ramp;
        return fade;
    }
}
