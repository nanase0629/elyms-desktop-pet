using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// A clip contains timed, cropped PNG cels on one registration canvas. The
// glove, carried object and its occlusion are painted into the same drawing.
internal sealed class PetDateArt : IDisposable
{
    private BinaryReader clip;
    private DateGesture current;
    private Size canvas;
    private int[] times, lengths;
    private Point[] origins;
    private long[] offsets;
    private int shown = -1;
    private Bitmap drawing;

    // The final cel is the return to live idle. Its timestamp ends this clip.
    internal int DurationOf(DateGesture gesture)
    {
        if (clip == null || current != gesture) Open(gesture);
        return times[times.Length-1];
    }

    internal Bitmap Draw(DateGesture gesture, int ms, Size target, Image[] sprites, bool faceLeft, double frame)
    {
        if (ms <= 0 || ms >= DurationOf(gesture)) return PetActions.Rest(sprites,target,faceLeft,frame,0);
        int index = Array.BinarySearch(times,ms);
        if (index < 0) index = ~index - 1;
        if (index == 0) return PetActions.Rest(sprites,target,faceLeft,frame,0);
        if (shown != index) ReadDrawing(index);

        float scale = Math.Min(target.Width/170f,target.Height/190f);
        var image = new Bitmap(target.Width,target.Height,PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(image)) {
            g.TranslateTransform((target.Width-170*scale)/2,(target.Height-190*scale)/2);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PetArt.Platform(g,0,0,169);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float xScale = 170f/canvas.Width, yScale = 190f/canvas.Height;
            g.DrawImage(drawing,new RectangleF(origins[index].X*xScale,origins[index].Y*yScale,
                drawing.Width*xScale,drawing.Height*yScale));
        }
        return image;
    }

    private void Open(DateGesture gesture)
    {
        Dispose();
        var stream = typeof(PetDateArt).Assembly.GetManifestResourceStream("calendar-"+gesture+".cel");
        if (stream == null) throw new InvalidDataException("Missing calendar clip: "+gesture);
        var reader = new BinaryReader(stream);
        try {
            if (reader.ReadUInt32() != 0x31434c45) throw new InvalidDataException("Invalid calendar clip");
            canvas = new Size(reader.ReadUInt16(),reader.ReadUInt16());
            int count = reader.ReadUInt16();
            if (count < 2 || canvas.Width == 0 || canvas.Height == 0) throw new InvalidDataException("Empty calendar clip");
            times = new int[count]; origins = new Point[count]; offsets = new long[count]; lengths = new int[count];
            for (int i=0; i<count; i++) {
                times[i] = reader.ReadUInt16();
                origins[i] = new Point(reader.ReadUInt16(),reader.ReadUInt16());
                lengths[i] = reader.ReadInt32();
                offsets[i] = stream.Position;
                if ((i == 0 ? times[i] != 0 : times[i] <= times[i-1]) || lengths[i] <= 0 ||
                    lengths[i] > stream.Length-stream.Position) throw new InvalidDataException("Invalid calendar frame");
                stream.Position += lengths[i];
            }
            current = gesture;
            clip = reader;
        } catch {
            reader.Dispose();
            throw;
        }
    }

    private void ReadDrawing(int index)
    {
        clip.BaseStream.Position = offsets[index];
        using (var bytes = new MemoryStream(clip.ReadBytes(lengths[index]),false))
        using (var png = new Bitmap(bytes)) {
            var next = new Bitmap(png.Width,png.Height,PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(next)) g.DrawImageUnscaled(png,0,0);
            if (drawing != null) drawing.Dispose();
            drawing = next;
            shown = index;
        }
    }

    public void Dispose()
    {
        if (drawing != null) { drawing.Dispose(); drawing = null; }
        if (clip != null) { clip.Dispose(); clip = null; }
        shown = -1;
    }
}
