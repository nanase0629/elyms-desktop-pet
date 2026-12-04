using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32;

internal sealed class PetPrefs
{
    public bool OnLeft = false;
    public int PatternStrength = 2;
    internal const int DefaultChatTransparency=12, MaxChatTransparency=60;
    public int ChatTransparency=DefaultChatTransparency;
    public int PetMode = 0;
    public int PetSize = 1;
    internal const int MinSizePercent=50, MaxSizePercent=250;
    public int CustomSizePercent;
    internal int SizePercent {get{return CustomSizePercent!=0?CustomSizePercent:PetSize==0?72:PetSize==2?130:100;}}
    public bool Roam;
    public bool NearbyWalk = true;
    public bool ShowPet = true;
    public bool DragEnabled = true;
    public int DockX = -1, DockY = -1;
    public bool TaskbarDock;
    public string DisplayName = "";
    public bool Paused;
    public bool DesktopCommands = true;
    internal string QuickOrder=PetShortcutCatalog.DefaultOrder;
    internal bool KeyMouseSync;

    private static readonly string[] Keys = {
        "OnLeft", "PatternStrength", "PetMode", "PetSize", "Roam", "ShowPet", "DragEnabled", "DockX", "DockY", "DisplayName", "Paused", "DesktopCommands", "NearbyWalk", "CustomSizePercent", "TaskbarDock", "ChatTransparency", "QuickOrder", "KeyMouseSync", "ShopShortcutLayout"
    };
    private const int ChatTransparencyIndex=15;
    private const string FileName = "Elyms-options.ini";
    private const string MutexName = @"Local\ElymsFrame.Options.v1";
    private string[] baseline;

    private static string PortablePath
    {
        get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName); }
    }

    private static string UserPath
    {
        get
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return String.IsNullOrEmpty(local) ? null : Path.Combine(local, "ElymsFrame", FileName);
        }
    }

    private static bool IsStorageError(Exception e)
    {
        return e is IOException || e is UnauthorizedAccessException || e is SecurityException;
    }

    private static string Flag(bool value) { return value ? "true" : "false"; }

    private string[] Values()
    {
        return new string[] { Flag(OnLeft),
            (PatternStrength >= 0 && PatternStrength <= 2 ? PatternStrength : 2).ToString(CultureInfo.InvariantCulture),
            (PetMode == 2 || PetMode == 3 ? PetMode : 0).ToString(CultureInfo.InvariantCulture),
            (PetSize >= 0 && PetSize <= 2 ? PetSize : 1).ToString(CultureInfo.InvariantCulture),
            Flag(Roam), Flag(ShowPet), Flag(DragEnabled), DockX.ToString(CultureInfo.InvariantCulture), DockY.ToString(CultureInfo.InvariantCulture), DisplayName, Flag(Paused), Flag(DesktopCommands), Flag(NearbyWalk), CustomSizePercent.ToString(CultureInfo.InvariantCulture), Flag(TaskbarDock), ChatTransparency.ToString(CultureInfo.InvariantCulture), QuickOrder, Flag(KeyMouseSync), "1" };
    }

    private bool Assign(int index, string value)
    {
        bool flag;
        int number;
        switch (index)
        {
            case 0: if (!Boolean.TryParse(value, out flag)) return false; OnLeft = flag; break;
            case 4: if (!Boolean.TryParse(value, out flag)) return false; Roam = flag; break;
            case 5: if (!Boolean.TryParse(value, out flag)) return false; ShowPet = flag; break;
            case 6: if (!Boolean.TryParse(value, out flag)) return false; DragEnabled = flag; break;
            case 9: if(value.Length>128 || Array.Exists(value.ToCharArray(),Char.IsControl)) return false; DisplayName=value; break;
            case 10: if(!Boolean.TryParse(value,out flag)) return false; Paused=flag; break;
            case 11: if(!Boolean.TryParse(value,out flag)) return false; DesktopCommands=flag; break;
            case 12: if(!Boolean.TryParse(value,out flag)) return false; NearbyWalk=flag; break;
            case 14: if(!Boolean.TryParse(value,out flag)) return false; TaskbarDock=flag; break;
            case ChatTransparencyIndex:
                ChatTransparency=Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out number) &&
                    number>=0 && number<=MaxChatTransparency?number:DefaultChatTransparency;
                break;
            case 16:
                QuickOrder=value.Length<=4096 && System.Text.RegularExpressions.Regex.IsMatch(value,@"^[a-zA-Z0-9,]*$")?value:PetShortcutCatalog.DefaultOrder;
                break;
            case 17:
                if(!Boolean.TryParse(value,out KeyMouseSync))return false;
                break;
            case 18: return value=="1";
            case 13:
                if(!Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out number) ||
                    (number!=0 && (number<MinSizePercent || number>MaxSizePercent))) return false;
                CustomSizePercent=number;
                break;
            case 7: case 8:
                if (!Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) || number < -1 || number > 10000) return false;
                if(index==7) DockX=number; else DockY=number;
                break;
            default:
                if (!Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number)) return false;
                if (index == 2)
                {
                    if (number != 0 && number != 2 && number != 3) return false;
                    PetMode = number;
                }
                else
                {
                    if (number < 0 || number > 2) return false;
                    if (index == 1) PatternStrength = number;
                    else if (index == 3) PetSize = number;
                    else return false;
                }
                break;
        }
        return true;
    }

    private static bool ReadFile(string path, out PetPrefs options, out DateTime modified)
    {
        options = new PetPrefs();
        modified = DateTime.MinValue;
        try
        {
            FileInfo file = new FileInfo(path);
            if (!file.Exists || file.Length == 0 || file.Length > 8192) return false;
            modified = file.LastWriteTimeUtc;
            int validKeys = 0;
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(input, new UTF8Encoding(false, true), true))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int sep = line.IndexOf('=');
                    if (sep < 1) continue;
                    string key = line.Substring(0, sep).Trim();
                    int index = Array.FindIndex(Keys, k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
                    if (index < 0) continue;
                    if (!options.Assign(index, line.Substring(sep + 1).Trim())) return false;
                    validKeys |= 1 << index;
                }
            }
            // Transparency is optional in every earlier file format.
            if((validKeys & (1<<18))==0 && options.QuickOrder.Length>0 && options.QuickOrder.Length<=4091 &&
                Array.IndexOf(options.QuickOrder.Split(','),"Shop")<0)options.QuickOrder+=",Shop";
            validKeys &= ~((1 << ChatTransparencyIndex) | (1 << 16) | (1 << 17) | (1<<18));
            // Version 2 wrote the original six fields without drag options.
            if ((validKeys & (1<<12)) == 0) options.NearbyWalk = !options.Roam;
            if (validKeys == 63) return true;
            // Version 3.0-3.2 stored a normalized two-axis position without a monitor.
            if (validKeys != 511 && validKeys != 2047 && validKeys != 4095 && validKeys != 8191 && validKeys != 16383 && validKeys != 32767) return false;
            return (options.DockX == -1) == (options.DockY == -1);
        }
        catch (Exception e)
        {
            if (!IsStorageError(e) && !(e is DecoderFallbackException)) throw;
            return false;
        }
    }

    private static PetPrefs Latest()
    {
        PetPrefs selected = null;
        DateTime latest = DateTime.MinValue;
        // A fallback may be newer if the portable directory has become read-only.
        foreach (string path in new string[] { PortablePath, UserPath })
        {
            if (String.IsNullOrEmpty(path)) continue;
            PetPrefs candidate;
            DateTime modified;
            if (!ReadFile(path, out candidate, out modified) && !ReadFile(path + ".bak", out candidate, out modified))
                continue;
            if (selected == null || modified > latest) { selected = candidate; latest = modified; }
        }
        return selected ?? new PetPrefs();
    }

    public static PetPrefs Load()
    {
        PetPrefs result = Latest();
        result.baseline = result.Values();
        return result;
    }

    private static bool WriteFile(string path, string[] values)
    {
        if (String.IsNullOrEmpty(path)) return false;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                for (int i = 0; i < Keys.Length; i++) writer.WriteLine(Keys[i] + "=" + values[i]);
                writer.Flush();
                stream.Flush(true);
            }
            if (File.Exists(path))
            {
                PetPrefs prior;
                DateTime modified;
                // A damaged current file must not overwrite its last good backup.
                string backup = ReadFile(path, out prior, out modified) ? path + ".bak" : null;
                File.Replace(temporary, path, backup, true);
            }
            else File.Move(temporary, path);
            return true;
        }
        catch (Exception e) { if (!IsStorageError(e)) throw; return false; }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception e) { if (!IsStorageError(e)) throw; }
        }
    }

    // Call after a user changes a menu option. A fresh Load or an unchanged Save writes nothing.
    public bool Save()
    {
        if(ChatTransparency<0 || ChatTransparency>MaxChatTransparency)return false;
        if(CustomSizePercent!=0 && (CustomSizePercent<MinSizePercent || CustomSizePercent>MaxSizePercent)) return false;
        if (DockX < -1 || DockY < -1 || DockX > 10000 || DockY > 10000 || (DockX == -1) != (DockY == -1))
            return false;
        string[] now = Values();
        string[] original = baseline ?? new PetPrefs().Values();
        List<int> changed = new List<int>();
        for (int i = 0; i < Keys.Length; i++) if (now[i] != original[i]) changed.Add(i);
        if (changed.Count == 0) return true;
        bool dockChanged = now[7] != original[7] || now[8] != original[8] || now[9] != original[9] || now[14] != original[14];
        try
        {
            using (Mutex mutex = new Mutex(false, MutexName))
            {
                bool held;
                try { held = mutex.WaitOne(1500); }
                catch (AbandonedMutexException) { held = true; }
                if (!held) return false;
                try
                {
                    // Merge individual changed options against the latest save by another instance.
                    string[] merged = Latest().Values();
                    foreach (int i in changed) merged[i] = now[i];
                    if(changed.Contains(3) || changed.Contains(13)) {merged[3]=now[3]; merged[13]=now[13];}
                    if (changed.Contains(4) || changed.Contains(12)) { merged[4] = now[4]; merged[12] = now[12]; }
                    // A drag writes its two axes as one position, including a clear to (-1,-1).
                    if (dockChanged) { merged[7] = now[7]; merged[8] = now[8]; merged[9] = now[9]; merged[14] = now[14]; }
                    if (!WriteFile(PortablePath, merged) && !WriteFile(UserPath, merged)) return false;
                    for (int i = 0; i < Keys.Length; i++) Assign(i, merged[i]);
                    baseline = merged;
                    return true;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
        catch (Exception e) { if (!IsStorageError(e) && !(e is WaitHandleCannotBeOpenedException)) throw; return false; }
    }

    private static readonly object AppearanceLock = new object();
    private static bool appearanceCached, cachedDark;
    private static int lastAppearance;

    private static string ConfigAppearance()
    {
        string configRoot = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (String.IsNullOrWhiteSpace(configRoot))
            configRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        try
        {
            using (FileStream file = new FileStream(Path.Combine(configRoot, "config.toml"), FileMode.Open,
                FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(file, Encoding.UTF8, true))
            {
                bool desktop = false;
                string raw;
                while ((raw = reader.ReadLine()) != null)
                {
                    string line = raw.Trim();
                    if (line.StartsWith("[", StringComparison.Ordinal))
                    {
                        int comment = line.IndexOf('#');
                        string header = (comment < 0 ? line : line.Substring(0, comment)).Trim();
                        if (desktop && header != "[desktop]") return null;
                        desktop = header == "[desktop]";
                    }
                    else if (desktop && line.StartsWith("appearanceTheme", StringComparison.Ordinal))
                    {
                        int sep = line.IndexOf('=');
                        if (sep < 0 || line.Substring(0, sep).Trim() != "appearanceTheme") continue;
                        string literal = line.Substring(sep + 1).Trim();
                        if (literal.Length < 3 || (literal[0] != '"' && literal[0] != '\'')) continue;
                        int end = literal.IndexOf(literal[0], 1);
                        if (end > 1) return literal.Substring(1, end - 1);
                    }
                }
            }
        }
        catch (Exception e) { if (!IsStorageError(e)) throw; }
        return null;
    }

    private static bool SystemDark()
    {
        try
        {
            object light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return light is int && (int)light == 0;
        }
        catch (Exception e) { if (!IsStorageError(e)) throw; return false; }
    }

    public static bool IsDark()
    {
        lock (AppearanceLock)
        {
            int now = Environment.TickCount;
            if (appearanceCached && unchecked((uint)(now - lastAppearance)) < 5000) return cachedDark;
            string mode = ConfigAppearance();
            cachedDark = mode == "dark" || (mode != "light" && SystemDark());
            lastAppearance = now;
            appearanceCached = true;
            return cachedDark;
        }
    }
}
