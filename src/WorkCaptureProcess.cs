using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class CapturedWork
{
    public readonly byte[] Jpeg;
    public readonly byte[] Signature;
    internal CapturedWork(byte[] jpeg, byte[] signature) { Jpeg = jpeg; Signature = signature; }
}

internal static class WorkCaptureProcess
{
    // Little endian "EWC1", JPEG length, signature length, then the path digest, signature, and JPEG.
    private const int Magic = 0x31435745;
    private const int MaxJpeg = 4 * 1024 * 1024;
    private const int SignatureSize = 32 * 24;
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    private static byte[] PathDigest(string name)
    {
        using (SHA256 sha = SHA256.Create())
            return sha.ComputeHash(Encoding.UTF8.GetBytes(name.ToUpperInvariant()));
    }

    private static bool IsJpeg(byte[] bytes)
    {
        return bytes != null && bytes.Length >= 5 && bytes.Length <= MaxJpeg &&
            bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF &&
            bytes[bytes.Length - 2] == 0xFF && bytes[bytes.Length - 1] == 0xD9;
    }

    // Called only by this executable's early --capture-work dispatch, before WinForms startup.
    public static int Run(string hwnd)
    {
        return Run(hwnd,new WorkWindows());
    }
    internal static int Run(string hwnd,WorkWindows windows)
    {
        try
        {
            long value;
            if (!Int64.TryParse(hwnd, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) || value == 0)
                return 0;
            IntPtr requested = new IntPtr(value);
            if (GetForegroundWindow() != requested) return 0;
            WorkApp app;
            Rectangle bounds;
            float scale;
            if (!windows.TryForeground(out app, out bounds, out scale) || app.Handle != requested) return 0;
            byte[] signature;
            byte[] jpeg = windows.Capture(app, out signature);
            if (!IsJpeg(jpeg) || signature == null || signature.Length != SignatureSize || !windows.IsAllowedNow(app)) return 0;
            using (Stream stream = Console.OpenStandardOutput())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Magic);
                writer.Write(jpeg.Length);
                writer.Write(signature.Length);
                writer.Write(PathDigest(app.Path));
                writer.Write(signature);
                writer.Write(jpeg);
                writer.Flush();
            }
            return 0;
        }
        catch (Exception) { return 1; }
    }

    public static Task<CapturedWork> ReadAsync(WorkApp target, CancellationToken token)
    {
        if (target == null || target.Handle == IntPtr.Zero || String.IsNullOrEmpty(target.Path))
            return Task.FromResult<CapturedWork>(null);
        // Starting or reaping a helper never runs on the WinForms message thread.
        IntPtr handle = target.Handle;
        string path = target.Path;
        return Task.Run(() => CaptureAsync(handle, path, token), token);
    }

    private static async Task<CapturedWork> CaptureAsync(IntPtr handle, string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string executable = Application.ExecutablePath;
        var info = new ProcessStartInfo {
            FileName = executable, WorkingDirectory = Path.GetDirectoryName(executable),
            Arguments = "--capture-work " + handle.ToInt64().ToString(CultureInfo.InvariantCulture),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        using (var child = new Process { StartInfo = info })
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            Task<CapturedWork> read = null;
            Stream pipe = null;
            bool started = false;
            Task deadline = Task.Delay(5000, stop.Token);
            try
            {
                started = child.Start();
                if (!started) return null;
                pipe = child.StandardOutput.BaseStream;
                // This is a synchronous anonymous pipe in .NET Framework. Its read is isolated
                // from the timeout continuation, which can terminate a wedged PrintWindow helper.
                read = Task.Run(() => Decode(pipe, path));
                if (await Task.WhenAny(read, deadline).ConfigureAwait(false) != read)
                {
                    token.ThrowIfCancellationRequested();
                    return null;
                }
                CapturedWork result = await read.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return result;
            }
            catch (Win32Exception) { return null; }
            catch (IOException) { return null; }
            finally
            {
                stop.Cancel();
                if (started)
                {
                    try
                    {
                        if (!child.HasExited)
                        {
                            child.Kill(); // The retained Process object owns this specific child.
                            child.WaitForExit(350);
                        }
                    }
                    catch (InvalidOperationException) { }
                    catch (Win32Exception) { }
                }
                if (pipe != null) pipe.Dispose();
                if (read != null) ObserveLateFault(read);
            }
        }
    }

    private static void ObserveLateFault(Task<CapturedWork> task)
    {
        task.ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    internal static CapturedWork Decode(Stream stream, string expectedPath)
    {
        try
        {
            using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                if (reader.ReadInt32() != Magic) return null;
                int jpegSize = reader.ReadInt32(), signatureSize = reader.ReadInt32();
                if (jpegSize < 5 || jpegSize > MaxJpeg || signatureSize != SignatureSize) return null;
                byte[] digest = reader.ReadBytes(32), expected = PathDigest(expectedPath);
                if (digest.Length != expected.Length) return null;
                for (int i = 0; i < digest.Length; i++) if (digest[i] != expected[i]) return null;
                byte[] signature = reader.ReadBytes(signatureSize);
                if (signature.Length != signatureSize) return null;
                byte[] jpeg = reader.ReadBytes(jpegSize);
                return jpeg.Length == jpegSize && IsJpeg(jpeg) && stream.ReadByte() == -1 ? new CapturedWork(jpeg, signature) : null;
            }
        }
        catch (IOException) { return null; } // Includes an empty pipe from an ineligible window.
        catch (ObjectDisposedException) { return null; }
    }
}
