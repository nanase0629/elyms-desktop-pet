using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Foreground caller owns the lifetime. There is no watcher, timer or event log.
internal sealed class WorkSense : IDisposable
{
    private const int RecentSeconds = 20 * 60;
    private const string Working = "本机 Codex 最近回合进行中";
    private const string Idle = "本机 Codex 暂无近期活动回合";
    private const string Off = "未观察 Codex 工作状态";
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private IntPtr db;
    private string seenThread, seenTurn;
    private int pose;
    private long lastCall = -1, nextPoll, reportUntil;
    internal string Summary { get; private set; }
    internal long Change { get; private set; }

    internal WorkSense() { Summary = Off; }

    // Only call while Codex is the foreground app. Returns 0=idle, 1=greet, 2=focus.
    internal int Sample()
    {
        long tick = clock.ElapsedMilliseconds;
        if (lastCall >= 0 && tick - lastCall > 7500) Pause();
        lastCall = tick;
        if (tick < nextPoll) return pose;
        nextPoll = tick + 1900;
        try
        {
            if (db == IntPtr.Zero) Open();
            long now = (DateTime.UtcNow.Ticks - 621355968000000000L) / TimeSpan.TicksPerSecond;
            // Search a bounded rowid tail, then match each row by primary key to desktop roots.
            // The projection can contain inactive turns from an unclean application exit.
            bool active = false;
            using (Statement s = new Statement(db, CandidateSql))
            {
                s.Number(1, now - 24 * 60 * 60);
                s.Number(2, now + 60);
                while (s.Read())
                {
                    if (!Fresh(s.Integer(2), s.Integer(3), now)) continue;
                    string thread = s.Text(0), turn = s.Text(1);
                    bool newTurn = thread != seenThread || turn != seenTurn;
                    seenThread = thread;
                    seenTurn = turn;
                    reportUntil = 0;
                    Update(2, Working, newTurn);
                    active = true;
                    break;
                }
            }
            if (!active && seenTurn != null)
            {
                using (Statement s = new Statement(db, ObservedSql))
                {
                    s.String(1, seenThread);
                    s.String(2, seenTurn);
                    if (s.Read())
                    {
                        string status = s.Text(0);
                        if (status == "inProgress" && Fresh(s.Integer(1), s.Integer(3), now))
                            active = true;
                        else if (s.Integer(2) >= now - 15 && s.Integer(2) <= now + 60)
                        {
                            if (status == "completed") Report(1, "本机 Codex 已完成一个回合", tick);
                            else if (status == "failed") Report(0, "本机 Codex 回合执行失败", tick);
                            else if (status == "interrupted") Report(0, "本机 Codex 回合已中断", tick);
                        }
                    }
                }
                if (!active) { seenThread = null; seenTurn = null; }
            }
            if (!active && tick >= reportUntil) Update(0, Idle, false);
        }
        catch (Exception ex)
        {
            if (!(ex is InvalidOperationException || ex is IOException ||
                  ex is UnauthorizedAccessException || ex is DllNotFoundException ||
                  ex is EntryPointNotFoundException || ex is BadImageFormatException ||
                  ex is ArgumentException || ex is NotSupportedException ||
                  ex is System.Security.SecurityException)) throw;
            ResetObservation();
            lastCall = tick;
            nextPoll = tick + 5800;
            Update(0, "本机 Codex 状态暂不可用", false);
        }
        return pose;
    }

    private static bool Fresh(long start, long lastItemMs, long now)
    {
        return (start >= now - RecentSeconds && start <= now + 60) ||
               (lastItemMs >= (now - RecentSeconds) * 1000 && lastItemMs <= (now + 60) * 1000);
    }

    private void Update(int next, string message, bool newTurn)
    {
        if (pose != next || Summary != message || newTurn) Change++;
        pose = next;
        Summary = message;
    }

    private void Report(int next, string message, long tick)
    {
        reportUntil = tick + 5500;
        Update(next, message, false);
    }

    internal void Pause()
    {
        ResetObservation();
        Update(0, Off, false);
    }

    private void ResetObservation()
    {
        if (db != IntPtr.Zero) { Sql.sqlite3_close_v2(db); db = IntPtr.Zero; }
        seenThread = null; seenTurn = null;
        lastCall = -1; nextPoll = 0; reportUntil = 0;
    }

    public void Dispose() { Pause(); }

    private const string ItemTime = "(SELECT COALESCE(i.completed_at_ms, i.started_at_ms, i.created_at_ms) " +
        "FROM thread_items AS i WHERE i.thread_id=t.thread_id AND i.turn_id=t.turn_id " +
        "ORDER BY i.updated_at_ordinal DESC LIMIT 1)";
    private const string CandidateSql =
        "SELECT t.thread_id, t.turn_id, t.started_at, " + ItemTime +
        " FROM (SELECT rowid AS seq, thread_id, turn_id, started_at, status " +
        "FROM thread_turns ORDER BY rowid DESC LIMIT 192) AS t " +
        "CROSS JOIN desktop.threads AS d ON d.id=t.thread_id " +
        "WHERE t.status='inProgress' AND t.started_at BETWEEN ?1 AND ?2 " +
        "AND d.source='vscode' AND d.originator='Codex Desktop' AND d.agent_path IS NULL " +
        "ORDER BY t.started_at DESC, t.seq DESC LIMIT 16";
    private const string ObservedSql =
        "SELECT t.status, t.started_at, t.completed_at, " + ItemTime +
        " FROM thread_turns AS t WHERE t.thread_id=?1 AND t.turn_id=?2";

    private void Open()
    {
        string root = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (String.IsNullOrWhiteSpace(root))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        string history = Path.Combine(root, "thread_history_1.sqlite");
        string state = Path.Combine(root, "state_5.sqlite");
        if (!File.Exists(history) || !File.Exists(state)) throw new IOException();
        // READONLY | URI | PRIVATECACHE. Both databases use mode=ro. Bind the attach URI.
        Check(Sql.sqlite3_open_v2(Utf8(ReadUri(history)), out db, 1 | 0x40 | 0x40000, IntPtr.Zero));
        Check(Sql.sqlite3_busy_timeout(db, 35));
        using (Statement attach = new Statement(db, "ATTACH DATABASE ?1 AS desktop"))
        {
            attach.String(1, ReadUri(state));
            attach.Read();
        }
        using (Statement temp = new Statement(db, "PRAGMA temp_store=MEMORY")) temp.Read();
        using (Statement ro = new Statement(db, "PRAGMA query_only=ON")) ro.Read();
    }

    private static string ReadUri(string path)
    {
        return new Uri(Path.GetFullPath(path)).AbsoluteUri + "?mode=ro";
    }

    private static byte[] Utf8(string value) { return Encoding.UTF8.GetBytes(value + "\0"); }
    private static void Check(int rc) { if (rc != 0) throw new InvalidOperationException("SQLite metadata unavailable"); }

    private sealed class Statement : IDisposable
    {
        private IntPtr handle;
        internal Statement(IntPtr database, string sql)
        {
            int rc = Sql.sqlite3_prepare_v2(database, Utf8(sql), -1, out handle, IntPtr.Zero);
            if (rc != 0) { Dispose(); Check(rc); }
        }
        internal void String(int index, string value)
        {
            byte[] bytes = Utf8(value);
            Check(Sql.sqlite3_bind_text(handle, index, bytes, bytes.Length - 1, new IntPtr(-1)));
        }
        internal void Number(int index, long value) { Check(Sql.sqlite3_bind_int64(handle, index, value)); }
        internal long Integer(int index) { return Sql.sqlite3_column_int64(handle, index); }
        internal string Text(int index)
        {
            IntPtr text = Sql.sqlite3_column_text(handle, index);
            if (text == IntPtr.Zero) return null;
            int len = Sql.sqlite3_column_bytes(handle, index);
            if (len > 128) throw new InvalidOperationException("Unexpected metadata");
            byte[] bytes = new byte[len];
            Marshal.Copy(text, bytes, 0, len);
            return Encoding.UTF8.GetString(bytes);
        }
        internal bool Read()
        {
            int rc = Sql.sqlite3_step(handle);
            if (rc == 100) return true;
            if (rc == 101) return false;
            Check(rc);
            return false;
        }
        public void Dispose()
        {
            if (handle != IntPtr.Zero) { Sql.sqlite3_finalize(handle); handle = IntPtr.Zero; }
        }
    }

    private static class Sql
    {
        private const string Lib = "winsqlite3.dll";
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_open_v2(byte[] name, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int len, out IntPtr stmt, IntPtr tail);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] text, int len, IntPtr destructor);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr sqlite3_column_text(IntPtr stmt, int index);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int sqlite3_column_bytes(IntPtr stmt, int index);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern long sqlite3_column_int64(IntPtr stmt, int index);
    }
}
