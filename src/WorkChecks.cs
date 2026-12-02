using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class WorkChecks
{
#if ELYMS_SYNTHETIC_FOREGROUND
    internal static IntPtr SyntheticForeground { get; private set; }
#endif
    private const int Repaint = 0x8000 + 411, SwitchWindow = Repaint + 1, Finish = Repaint + 2;
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg,
        IntPtr wp, IntPtr lp, uint flags, uint millis, out IntPtr result);

    private sealed class TestForm : Form
    {
        private bool alternate;
        private TestForm sibling;
        internal TestForm()
        {
            Text = "曳尔沐 · 合成图形测试";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(324, 200);
            BackColor = Color.FromArgb(29, 44, 73);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(alternate ? Color.FromArgb(231, 191, 143) : Color.FromArgb(29, 44, 73));
            using (SolidBrush a = new SolidBrush(alternate ? Color.FromArgb(42, 58, 115) : Color.FromArgb(60, 210, 197)))
            using (SolidBrush b = new SolidBrush(alternate ? Color.FromArgb(249, 110, 48) : Color.FromArgb(202, 141, 219)))
            {
                g.FillRectangle(a, 12, 15, 138, 166);
                g.FillEllipse(b, 174, 25, 117, 138);
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Repaint)
            {
                alternate = true; Refresh(); m.Result = new IntPtr(1); return;
            }
            if (m.Msg == SwitchWindow)
            {
                if (sibling == null) sibling = new TestForm();
                sibling.StartPosition = FormStartPosition.Manual;
                sibling.Location = new Point(Left + 14, Top + 17);
                sibling.Show();
#if !ELYMS_SYNTHETIC_FOREGROUND
                sibling.Activate(); SetForegroundWindow(sibling.Handle);
#endif
                m.Result = sibling.Handle; return;
            }
            if (m.Msg == Finish)
            {
                BeginInvoke(new Action(Close)); m.Result = new IntPtr(1); return;
            }
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && sibling != null) { sibling.Dispose(); sibling = null; }
            base.Dispose(disposing);
        }
    }

    // Separate process: production capture intentionally excludes the observer's own PID.
    internal static int RunFixture()
    {
        using (TestForm f = new TestForm())
        using (System.Windows.Forms.Timer guard = new System.Windows.Forms.Timer { Interval = 18000 })
        {
            f.Shown += delegate {
#if !ELYMS_SYNTHETIC_FOREGROUND
                SetForegroundWindow(f.Handle);
#endif
                Console.Out.WriteLine(f.Handle.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));
                Console.Out.Flush();
            };
            guard.Tick += delegate { guard.Stop(); f.Close(); };
            guard.Start(); Application.Run(f);
        }
        return 0;
    }

    private static IntPtr Send(IntPtr h, int msg)
    {
        IntPtr result;
        if (SendMessageTimeout(h, (uint)msg, IntPtr.Zero, IntPtr.Zero, 2, 1500, out result) == IntPtr.Zero)
            throw new InvalidOperationException("fixture-message");
        return result;
    }

    private static bool Owns(IntPtr h, Process fixture)
    {
        uint pid;
        return h != IntPtr.Zero && GetWindowThreadProcessId(h, out pid) != 0 && pid == (uint)fixture.Id;
    }

    private static bool WaitForOwnFront(IntPtr h, Process fixture)
    {
        for (int i = 0; i < 30; i++)
        {
            if (!Owns(h, fixture)) return false;
            if (GetForegroundWindow() == h) return true;
            Thread.Sleep(40);
        }
        return false;
    }

    private static bool GoodJpeg(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 24 || bytes[0] != 255 || bytes[1] != 216) return false;
        using (MemoryStream stream = new MemoryStream(bytes, false))
        using (Bitmap image = new Bitmap(stream))
        {
            if (image.Width < 160 || image.Height < 100) return false;
            Color pixel = image.GetPixel(image.Width / 4, image.Height / 2);
            return pixel.G > pixel.R + 65 && pixel.B > pixel.R + 65;
        }
    }

    private sealed class Results
    {
        private readonly List<string> rows = new List<string>();
        internal bool Pass = true;
        internal void Check(string key, bool outcome)
        {
            rows.Add("  \"" + key + "\": " + (outcome ? "true" : "false"));
            Pass &= outcome;
        }
        internal void Save(string file)
        {
            rows.Add("  \"result\": \"" + (Pass ? "pass" : "fail") + "\"");
            File.WriteAllText(file, "{\n" + String.Join(",\n", rows) + "\n}\n", new UTF8Encoding(false));
        }
    }

    internal static int Run(string reportPath)
    {
        Results result = new Results();
        string folder = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        Directory.CreateDirectory(folder);
        string id = Guid.NewGuid().ToString("N");
        string config = Path.Combine(folder, "fixture-" + id + ".txt");
        Process fixture = null;
        IntPtr first = IntPtr.Zero;
        string phase = "setup";
        try
        {
            WorkWindows empty = new WorkWindows(config);
            WorkApp ignored; Rectangle rect; float dpi;
            byte[] key;
            result.Check("empty-list-foreground", empty.Count == 0 && !empty.TryForeground(out ignored, out rect, out dpi));
            result.Check("empty-list-capture", empty.Capture(new WorkApp(), out key) == null && key == null);

            string executable = Application.ExecutablePath;
            string other = Path.Combine(folder, "synthetic-other-" + id + ".exe");
            File.WriteAllLines(config, new string[] { executable, other });
            WorkWindows allowed = new WorkWindows(config);
            result.Check("isolated-test-list", allowed.Count == 2);
            phase = "launch";
            fixture = Process.Start(new ProcessStartInfo(executable, "--work-window-fixture") {
                UseShellExecute = false, RedirectStandardOutput = true, WorkingDirectory = folder
            });
            AllowSetForegroundWindow((uint)fixture.Id);
            phase = "get-fixture-hwnd";
            Task<string> line = fixture.StandardOutput.ReadLineAsync();
            long hwnd;
            if (line.Wait(4500) && Int64.TryParse(line.Result, out hwnd)) first = new IntPtr(hwnd);
            if (!Owns(first, fixture)) throw new InvalidOperationException("fixture-not-ready");
            // Never request OS foreground information beyond equality with a known fixture HWND.
            phase = "activate-fixture";
#if ELYMS_SYNTHETIC_FOREGROUND
            SyntheticForeground = first;
            result.Check("synthetic-foreground-provider", true);
#else
            SetForegroundWindow(first);
            bool isFront = WaitForOwnFront(first, fixture);
            result.Check("fixture-foreground", isFront);
            if (!isFront) throw new InvalidOperationException("fixture-not-foreground");
#endif
            WorkApp app;
            bool located = allowed.TryForeground(out app, out rect, out dpi) &&
                app.Handle == first && String.Equals(app.Path, executable, StringComparison.OrdinalIgnoreCase) &&
                rect.Width >= 160 && rect.Height >= 120 && dpi > 0;
            result.Check("whitelisted-foreground-window", located);
            if (!located) throw new InvalidOperationException("fixture-not-selected");
            phase = "capture-fixture";
            result.Check("whitelisted-identity", allowed.IsAllowedNow(app));
            WorkApp wrong = new WorkApp { Handle = first, Path = other };
            string title;
            result.Check("memory-authorized-caption",allowed.TryMemoryTitle(app,out title) && title=="曳尔沐 · 合成图形测试");
            result.Check("memory-denied-caption",!empty.TryMemoryTitle(app,out title) && title==null &&
                !allowed.TryMemoryTitle(wrong,out title) && title==null);
            result.Check("wrong-executable", !allowed.IsAllowedNow(wrong) && allowed.Capture(wrong, out key) == null && key == null);
            byte[] start, same, edited;
            byte[] jpeg = allowed.Capture(app, out start);
            result.Check("synthetic-jpeg-colors", GoodJpeg(jpeg) && start != null && start.Length == 768);
            byte[] again = allowed.Capture(app, out same);
            result.Check("unchanged-frame", again != null && same != null && !WorkWindows.Changed(start, same));
            Send(first, Repaint);
            byte[] changed = allowed.Capture(app, out edited);
            result.Check("changed-frame", changed != null && edited != null && WorkWindows.Changed(same, edited));
            phase = "switch-fixture";
            IntPtr second = Send(first, SwitchWindow);
            bool swapped = Owns(second, fixture) && second != first;
#if ELYMS_SYNTHETIC_FOREGROUND
            if (swapped) SyntheticForeground = second;
#else
            swapped = swapped && WaitForOwnFront(second, fixture);
#endif
            result.Check("switched-to-second-fixture", swapped);
            if (!swapped) throw new InvalidOperationException("fixture-front-switch");
            result.Check("old-hwnd-rejected", !allowed.IsAllowedNow(app) && allowed.Capture(app, out key) == null && key == null);
            result.Check("memory-background-caption-rejected",!allowed.TryMemoryTitle(app,out title) && title==null);
        }
        catch (Exception issue)
        {
            // An interactive desktop without a capturable fixture must fail explicitly.
            result.Check("failure-" + phase + "-" + issue.GetType().Name, false);
        }
        finally
        {
#if ELYMS_SYNTHETIC_FOREGROUND
            SyntheticForeground = IntPtr.Zero;
#endif
            if (fixture != null)
            {
                try
                {
                    if (!fixture.HasExited && Owns(first, fixture)) Send(first, Finish);
                    if (!fixture.WaitForExit(1600) && !fixture.HasExited) fixture.Kill();
                }
                catch (InvalidOperationException) {}
                finally { fixture.Dispose(); }
            }
            try { if (File.Exists(config)) File.Delete(config); } catch (IOException) {}
            result.Save(reportPath);
        }
        return result.Pass ? 0 : 1;
    }
}
