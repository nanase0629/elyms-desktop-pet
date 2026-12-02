using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

public static class FrameChecks
{
    internal sealed class Results
    {
        private readonly List<string> fields = new List<string>();
        public bool Failed { get; private set; }

        public void Record(string name, string value)
        {
            // Callers use only fixed keys, status labels, numbers, and exception type names.
            fields.Add("  \"" + name + "\": \"" + value + "\"");
        }

        public void Check(string name, bool passed)
        {
            Record(name, passed ? "pass" : "fail");
            if (!passed) Failed = true;
        }

        public void Save(string path)
        {
            Record("result", Failed ? "fail" : "pass");
            File.WriteAllText(path, "{\n" + string.Join(",\n", fields) + "\n}\n", new UTF8Encoding(false));
        }
    }

    private sealed class ProbeForm : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= WsExNoActivate | 0x80; // WS_EX_TOOLWINDOW
                return p;
            }
        }
    }

    private struct AlphaSamples
    {
        public int Min, Max;
        public Point Clear, Solid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    private const int WsExNoActivate = 0x08000000;
    private const int WsExTopmost = 0x00000008;
    private const int GwlExStyle = -20;

    [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    private static AlphaSamples Sample(Bitmap bitmap)
    {
        AlphaSamples found = new AlphaSamples { Min = 256, Max = -1 };
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                int a = bitmap.GetPixel(x, y).A;
                if (a < found.Min) { found.Min = a; found.Clear = new Point(x, y); }
                if (a > found.Max) { found.Max = a; found.Solid = new Point(x, y); }
            }
        }
        return found;
    }

    private static void CheckEdges(Results results)
    {
        string[] names = { "top", "right", "bottom", "left" };
        for (int edge = 0; edge < names.Length; edge++)
        {
            bool horizontal = edge % 2 == 0;
            int width = horizontal ? 252 : 9;
            int height = horizontal ? 9 : 252;
            using (Bitmap bitmap = FrameArt.Edge(edge, width, height, 1.0f))
            {
                string key = "edge_" + names[edge];
                results.Check(key + "_size", bitmap.Width == width && bitmap.Height == height);
                AlphaSamples samples = Sample(bitmap);
                results.Check(key + "_contains_art", samples.Max > 0);
                results.Check(key + "_has_transparency", samples.Min < 255);
            }
        }
    }

    private static bool DesktopAvailable()
    {
        if (!Environment.UserInteractive) return false;
        IntPtr desktop = OpenInputDesktop(0, false, 1); // DESKTOP_READOBJECTS
        if (desktop == IntPtr.Zero) return false;
        CloseDesktop(desktop);
        return Screen.PrimaryScreen != null;
    }

    private static bool HasBounds(IntPtr window, Point origin, Size size)
    {
        NativeRect bounds;
        return GetWindowRect(window, out bounds) && bounds.Left == origin.X && bounds.Top == origin.Y
            && bounds.Right - bounds.Left == size.Width && bounds.Bottom - bounds.Top == size.Height;
    }

    private static bool IsAboveFixture(IntPtr layer, IntPtr fixture, IntPtr foreground, out bool foregroundBetween)
    {
        const uint NextWindow = 2; // GW_HWNDNEXT: next lower window in the same top-level z-order.
        foregroundBetween = false;
        HashSet<IntPtr> visited = new HashSet<IntPtr>();
        for (IntPtr w = GetWindow(layer, NextWindow); w != IntPtr.Zero && visited.Add(w); w = GetWindow(w, NextWindow))
        {
            if (w == fixture) return true;
            if (w == foreground) foregroundBetween = true;
        }
        return false;
    }

    private static void CheckHit(Results results, string key, IntPtr form, IntPtr overlay,
                                 IntPtr before, IntPtr displayed, IntPtr restored,
                                 bool layerAboveFixture, bool foregroundBetween)
    {
        if (!layerAboveFixture)
        {
            results.Record(key, "skipped_layer_below_fixture");
            return;
        }
        if (before != form)
        {
            results.Record(key, "skipped_fixture_obscured");
            return;
        }
        if (foregroundBetween)
        {
            results.Record(key, "skipped_foreground_between_fixture_and_layer");
            return;
        }
        if (displayed != form && displayed != overlay && restored != form)
        {
            results.Record(key, "skipped_fixture_became_obscured");
            return;
        }
        results.Check(key, displayed == form);
    }

    private static void CheckLayer(Results results, Bitmap bitmap, AlphaSamples pixels)
    {
        if (!DesktopAvailable())
        {
            results.Record("window_checks", "skipped_no_interactive_desktop");
            return;
        }
        Size fixtureSize = new Size(bitmap.Width + 44, bitmap.Height + 44);
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        if (area.Width < fixtureSize.Width || area.Height < fixtureSize.Height)
        {
            results.Record("window_checks", "skipped_insufficient_screen_area");
            return;
        }
        using (ProbeForm fixture = new ProbeForm())
        using (LayerWindow layer = new LayerWindow())
        {
            fixture.AutoScaleMode = AutoScaleMode.None;
            fixture.ShowInTaskbar = false;
            fixture.TopMost = false;
            fixture.StartPosition = FormStartPosition.Manual;
            fixture.FormBorderStyle = FormBorderStyle.None;
            fixture.BackColor = Color.FromArgb(30, 42, 64);
            fixture.ClientSize = fixtureSize;
            fixture.Location = new Point(area.Right - fixtureSize.Width, area.Bottom - fixtureSize.Height);
            fixture.Show();
            Application.DoEvents();

            Point origin = fixture.PointToScreen(new Point(8, 8));
            Point solid = new Point(origin.X + pixels.Solid.X, origin.Y + pixels.Solid.Y);
            Point clear = new Point(origin.X + pixels.Clear.X, origin.Y + pixels.Clear.Y);
            IntPtr fixtureWindow = fixture.Handle;
            IntPtr beforeSolid = WindowFromPoint(solid);
            IntPtr beforeClear = WindowFromPoint(clear);
            IntPtr beforeFocus = GetForegroundWindow();
            layer.Put(bitmap, origin.X, origin.Y);
            layer.Raise();
            Application.DoEvents();
            IntPtr overlay = layer.NativeHandle;
            IntPtr afterFocus = GetForegroundWindow();
            IntPtr coveredSolid = WindowFromPoint(solid);
            IntPtr coveredClear = WindowFromPoint(clear);
            int style = GetWindowLong(overlay, GwlExStyle);
            results.Check("layer_put_visible", overlay != IntPtr.Zero && layer.Visible && IsWindowVisible(overlay));
            results.Check("layer_put_bounds", HasBounds(overlay, origin, bitmap.Size));
            results.Check("layer_non_topmost", (style & WsExTopmost) == 0);
            bool foregroundBetween;
            bool layerAboveFixture = IsAboveFixture(overlay, fixtureWindow, afterFocus, out foregroundBetween);
            results.Check("layer_above_fixture", layerAboveFixture);
            results.Record("foreground_between_layer_and_fixture", foregroundBetween ? "yes" : "no");
            results.Check("layer_noactivate_style", (style & WsExNoActivate) != 0);
            if (afterFocus == overlay || (afterFocus == fixtureWindow && beforeFocus != fixtureWindow))
                results.Check("foreground_stability", false);
            else if (beforeFocus == IntPtr.Zero || afterFocus == IntPtr.Zero)
                results.Record("foreground_stability", "skipped_no_foreground");
            else if (beforeFocus != afterFocus)
                results.Record("foreground_stability", "skipped_external_focus_change");
            else
                results.Check("foreground_stability", true);

            Point moved = new Point(origin.X + 12, origin.Y + 12);
            layer.Move(moved.X, moved.Y);
            results.Check("layer_move", HasBounds(overlay, moved, bitmap.Size) && layer.Visible);
            layer.Hide();
            results.Check("layer_hide", !layer.Visible && !IsWindowVisible(overlay));
            if (pixels.Max == 255)
                CheckHit(results, "hit_solid_pixel", fixtureWindow, overlay, beforeSolid, coveredSolid,
                    WindowFromPoint(solid), layerAboveFixture, foregroundBetween);
            if (pixels.Min == 0)
                CheckHit(results, "hit_clear_pixel", fixtureWindow, overlay, beforeClear, coveredClear,
                    WindowFromPoint(clear), layerAboveFixture, foregroundBetween);
        }
    }

    internal static void CheckPetLayer(Results results, Bitmap pet)
    {
        AlphaSamples pixels = Sample(pet);
        results.Check("pet_layer_has_clear_pixel", pixels.Min == 0);
        results.Check("pet_layer_has_solid_pixel", pixels.Max == 255);
        CheckLayer(results, pet, pixels);
    }

    public static int Run(Image art, string reportPath)
    {
        Results results = new Results();
        try
        {
            CheckEdges(results);
            using (Bitmap portrait = FrameArt.Portrait(art, 128, 157))
            {
                results.Check("portrait_size", portrait.Width == 128 && portrait.Height == 157);
                AlphaSamples pixels = Sample(portrait);
                results.Record("portrait_alpha_min", pixels.Min.ToString(CultureInfo.InvariantCulture));
                results.Record("portrait_alpha_max", pixels.Max.ToString(CultureInfo.InvariantCulture));
                results.Check("portrait_has_clear_pixel", pixels.Min == 0);
                results.Check("portrait_has_solid_pixel", pixels.Max == 255);
                CheckLayer(results, portrait, pixels);
            }
        }
        catch (Exception ex)
        {
            results.Check("test_execution", false);
            results.Record("error_type", ex.GetType().Name);
        }
        try { results.Save(reportPath); }
        catch (Exception) { return 1; }
        return results.Failed ? 1 : 0;
    }
}
