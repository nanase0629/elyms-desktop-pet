using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

public sealed class PetBudget
{
    private const int UnitsPerYuan = 1000000;
    internal static readonly TimeSpan AutomaticInterval = TimeSpan.FromMinutes(4);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private const string Unavailable = "自动用量记录无法读取或保存，已暂停自动调用。";
    private const string ClockBack = "本机日期或时间早于上次请求，已暂停自动调用。";
    private readonly string path, guardPath;
    private readonly Func<DateTimeOffset> now;

    public PetBudget() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ElymsFrame", "model-budget-v1.txt"), () => DateTimeOffset.Now) { }

    internal PetBudget(string file, Func<DateTimeOffset> clock)
    {
        path = Path.GetFullPath(file);
        guardPath = path + ".lock";
        now = clock;
    }

    private sealed class Usage
    {
        public DateTime Day;
        public long PricedUnits;
        public int Requests, UnpricedLegacy;
        public readonly HashSet<string> Pending = new HashSet<string>(StringComparer.Ordinal);
        public long LastAutoUtc, LatestUtc;
        public bool ClockReversed(DateTimeOffset time)
        {
            return time.Date < Day || time.UtcDateTime.Ticks < LatestUtc;
        }
    }

    private static string Digest(string text)
    {
        using (SHA256 hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Encoding.ASCII.GetBytes(text))).Replace("-", "");
    }

    private Usage Read()
    {
        try
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(file, Encoding.ASCII))
            {
                if (file.Length > 65536) throw new InvalidDataException();
                string data = reader.ReadLine(), checksum = reader.ReadLine();
                if (String.IsNullOrEmpty(data) || !String.Equals(Digest(data), checksum, StringComparison.Ordinal) ||
                    reader.ReadLine() != null) throw new InvalidDataException();
                string[] field = data.Split('|');
                Usage u = new Usage();
                if (field.Length < 2 ||
                    !DateTime.TryParseExact(field[1], "yyyy-MM-dd", Invariant, DateTimeStyles.None, out u.Day))
                    throw new InvalidDataException();
                if (field[0] == "1") return ReadLegacy(u, field);
                bool old = field[0] == "2";
                if ((old ? field.Length != 5 && field.Length != 6 : field[0] != "3" || field.Length != 7) ||
                    !Int64.TryParse(field[2], NumberStyles.None, Invariant, out u.PricedUnits) ||
                    !Int32.TryParse(field[3], NumberStyles.None, Invariant, out u.Requests) ||
                    !Int64.TryParse(field[4], NumberStyles.None, Invariant, out u.LastAutoUtc) ||
                    u.Requests < 1 ||
                    u.LastAutoUtc == 0 || u.LastAutoUtc > DateTime.MaxValue.Ticks)
                    throw new InvalidDataException();
                u.LatestUtc = u.LastAutoUtc;
                if (!old && !Int32.TryParse(field[6],NumberStyles.None,Invariant,out u.UnpricedLegacy))
                    throw new InvalidDataException();
                if (old && field.Length==5) { u.PricedUnits=0;u.UnpricedLegacy=u.Requests; }
                if (field.Length >= 6 && field[5].Length > 0)
                {
                    foreach (string entry in field[5].Split(','))
                    {
                        string[] pair = entry.Split(':');
                        Guid id;
                        if (pair.Length != (old?2:1) || !Guid.TryParseExact(pair[0], "N", out id) ||
                            !u.Pending.Add(pair[0])) throw new InvalidDataException();
                        if (old) {
                            long hold;
                            if(!Int64.TryParse(pair[1],NumberStyles.None,Invariant,out hold) || hold<1 || hold>u.PricedUnits)
                                throw new InvalidDataException();
                            u.PricedUnits-=hold;
                        }
                    }
                }
                if((long)u.Pending.Count+u.UnpricedLegacy>u.Requests)throw new InvalidDataException();
                return u;
            }
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static Usage ReadLegacy(Usage u, string[] field)
    {
        int total, automatic;
        long lastManual;
        if (field.Length != 6 || !Int32.TryParse(field[2], NumberStyles.None, Invariant, out total) ||
            !Int32.TryParse(field[3], NumberStyles.None, Invariant, out automatic) ||
            !Int64.TryParse(field[4], NumberStyles.None, Invariant, out lastManual) ||
            !Int64.TryParse(field[5], NumberStyles.None, Invariant, out u.LastAutoUtc) ||
            total < 1 || total > 12 || automatic > Math.Min(4, total) ||
            lastManual > DateTime.MaxValue.Ticks || u.LastAutoUtc > DateTime.MaxValue.Ticks ||
            (total > automatic && lastManual == 0) || (automatic > 0 && u.LastAutoUtc == 0))
            throw new InvalidDataException();
        // Version 1 counted requests and allowed arbitrary providers. Its price cannot be reconstructed.
        u.UnpricedLegacy = u.Requests = automatic;
        u.LatestUtc = Math.Max(lastManual, u.LastAutoUtc);
        return u;
    }

    private void Write(Usage u)
    {
        string text = String.Format(Invariant, "3|{0:yyyy-MM-dd}|{1}|{2}|{3}|{4}|{5}",
            u.Day, u.PricedUnits, u.Requests, u.LastAutoUtc, String.Join(",", u.Pending),u.UnpricedLegacy);
        byte[] bytes = Encoding.ASCII.GetBytes(text + "\n" + Digest(text) + "\n");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, null, true);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private FileStream LockBudget()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        Stopwatch wait = Stopwatch.StartNew();
        for (;;)
        {
            try { return new FileStream(guardPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException ex)
            {
                int code = ex.HResult & 65535;
                if ((code != 32 && code != 33) || wait.ElapsedMilliseconds >= 500) throw;
                Thread.Sleep(12);
            }
        }
    }

    // A missing initialized ledger must not silently discard recorded usage.
    // The file handle serializes writers across processes and Windows sessions.
    private static bool Initialized(FileStream guard)
    {
        if (guard.Length == 0) return false;
        if (guard.Length == 1 && guard.ReadByte() == 1) return true;
        throw new InvalidDataException();
    }

    private static void MarkInitialized(FileStream guard)
    {
        guard.Position = 0;
        guard.WriteByte(1);
        guard.Flush(true);
    }

    public bool TryBeginAutomatic(out string ticket, out string reason)
    {
        ticket = null;
        reason = "";
        try
        {
            using (FileStream guard = LockBudget())
            {
                bool initialized = Initialized(guard);
                Usage usage = Read();
                if (usage == null && initialized) throw new InvalidDataException();
                if (usage != null && !initialized) { MarkInitialized(guard); initialized = true; }
                DateTimeOffset time = now();
                if (usage == null) usage = new Usage { Day = time.Date };
                if (usage.ClockReversed(time)) { reason = ClockBack; return false; }
                if (usage.Day < time.Date)
                {
                    usage.Day = time.Date;
                    usage.PricedUnits = 0;
                    usage.Requests = 0;
                    usage.UnpricedLegacy = 0;
                    usage.Pending.Clear();
                }
                long ticks = time.UtcDateTime.Ticks;
                usage.Requests++;
                usage.LastAutoUtc = ticks;
                string id = Guid.NewGuid().ToString("N");
                usage.Pending.Add(id);
                Write(usage);
                if (!initialized) MarkInitialized(guard);
                ticket = id;
                return true;
            }
        }
        catch (Exception) { reason = Unavailable; return false; }
    }

    // Each provider receipt contributes once. Requests without a price stay visible as unpriced.
    public bool SettleAutomatic(string ticket, decimal accountedYuan)
    {
        Guid id;
        if (!Guid.TryParseExact(ticket, "N", out id) || accountedYuan < 0m)
            return false;
        try
        {
            if (!File.Exists(path)) return false;
            using (FileStream guard = LockBudget())
            {
                if (!Initialized(guard)) return false;
                Usage usage = Read();
                DateTimeOffset time = now();
                if (usage == null || usage.Day != time.Date || usage.ClockReversed(time)) return false;
                if (!usage.Pending.Remove(ticket)) return false;
                usage.PricedUnits=checked(usage.PricedUnits+(long)Decimal.Ceiling(accountedYuan*UnitsPerYuan));
                Write(usage);
                return true;
            }
        }
        catch (Exception) { return false; }
    }

    public string Summary()
    {
        try
        {
            Usage usage = Read();
            if (usage == null && File.Exists(guardPath))
            {
                using (var guard = new FileStream(guardPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    if (Initialized(guard)) return Unavailable;
            }
            DateTimeOffset time = now();
            if (usage != null && usage.ClockReversed(time)) return ClockBack;
            bool sameDay = usage != null && usage.Day == time.Date;
            decimal estimated = sameDay ? (decimal)usage.PricedUnits / UnitsPerYuan : 0m;
            int unpriced=sameDay?usage.Pending.Count+usage.UnpricedLegacy:0;
            return String.Format(Invariant, "今日自动约 ¥{0:0.00####}",estimated)+
                (unpriced==0?"":"（"+unpriced.ToString(Invariant)+" 笔未计价）");
        }
        catch (Exception) { return Unavailable; }
    }
}
