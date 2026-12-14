using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    public class Cfg
    {
        public string Console { get; set; } = "series-s";
        public string Resolution { get; set; } = "1920x1080";
        public string DisplayMode { get; set; } = "borderless";
        public string FrameRate { get; set; } = "unlimited";
        public string Upscaler { get; set; } = "dlss";
        public string UpscalerScale { get; set; } = "quality";
        public string DlssPreset { get; set; } = "E";
        public string FgBackend { get; set; } = "streamline"; // "default" = leave unset
        public string Reflex { get; set; } = "on";
        public string Sharpening { get; set; } = "default";
        public bool SkipIntro { get; set; } = true;
        public string VSync { get; set; } = "default"; // default / on / off
        public bool PerfOverlay { get; set; } = false;
        public bool Hdr { get; set; } = false;
        public bool NoTearing { get; set; } = false;
        public bool MinimizeWhilePlaying { get; set; } = false;
        public bool AutoBackupSave { get; set; } = false;

        public bool KeepTexturesSharp { get; set; } = false;
        public bool ShadowResetOverride { get; set; } = false; // false = leave unset (build default: on, 40 s)
        public int ShadowResetSeconds { get; set; } = 40;
        public bool RecordPriority { get; set; } = false;
        public int SubrenderWorkers { get; set; } = 8;
        public int CardBudget { get; set; } = 8900;
        public int StreamlineBuffers { get; set; } = 3;
        public bool DiagLog { get; set; } = true;
        public bool MeasureMode { get; set; } = false;
        public bool DisableAllMods { get; set; } = false;
        public string Mfg { get; set; } = "off";
        public string MfgDll { get; set; } = "";
        public string ExtraEnv { get; set; } = "";
        public string ExtraArgs { get; set; } = "";
        public string LastPlayed { get; set; } = "";
        public long PlaySeconds { get; set; } = 0;
        public bool StartMaximized { get; set; } = false;
        public bool TimedBackup { get; set; } = false;
        public int TimedBackupMinutes { get; set; } = 30;
        public int AutoBackupKeep { get; set; } = 20;
        public List<string> OtherRunners { get; set; } = new List<string>();

        [System.Text.Json.Serialization.JsonIgnore] public static string LoadNote;

        public static Cfg Load(string path)
        {
            LoadNote = null;
            Cfg c = null;
            try
            {
                if (File.Exists(path))
                    c = JsonSerializer.Deserialize<Cfg>(File.ReadAllText(path));
            }
            catch
            {
                try
                {
                    string bad = path + ".bad-" + Ops.Stamp();
                    File.Move(path, bad);
                    LoadNote = "launcher-config.json could not be read. It was kept as " + Path.GetFileName(bad) + " and defaults are used.";
                }
                catch { LoadNote = "launcher-config.json could not be read; defaults are used."; }
            }
            if (c == null) c = new Cfg();
            c.Normalize();
            return c;
        }

        static string Or(string v, string d) { return string.IsNullOrWhiteSpace(v) ? d : v; }
        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
        public void Normalize()
        {
            var d = new Cfg();
            Console = Console == "series-x" ? "series-x" : "series-s";
            Resolution = Or(Resolution, d.Resolution).Trim();
            DisplayMode = DisplayMode == "fullscreen" ? "fullscreen" : "borderless";
            FrameRate = Or(FrameRate, d.FrameRate).Trim();
            Upscaler = Or(Upscaler, d.Upscaler); UpscalerScale = Or(UpscalerScale, d.UpscalerScale);
            DlssPreset = Or(DlssPreset, d.DlssPreset); FgBackend = Or(FgBackend, d.FgBackend);
            Reflex = Or(Reflex, d.Reflex); Sharpening = Or(Sharpening, d.Sharpening); VSync = Or(VSync, d.VSync);
            Mfg = (Mfg == "builtin" || Mfg == "dll") ? Mfg : "off";
            MfgDll = MfgDll ?? ""; ExtraEnv = ExtraEnv ?? ""; ExtraArgs = ExtraArgs ?? ""; LastPlayed = LastPlayed ?? "";
            CardBudget = Clamp(CardBudget, 1000, 64000);
            SubrenderWorkers = Clamp(SubrenderWorkers, 1, 64);
            StreamlineBuffers = Clamp(StreamlineBuffers, 1, 16);
            ShadowResetSeconds = Clamp(ShadowResetSeconds, 0, 3600);
            TimedBackupMinutes = Clamp(TimedBackupMinutes, 1, 1440);
            AutoBackupKeep = Clamp(AutoBackupKeep, 1, 200);
            if (PlaySeconds < 0) PlaySeconds = 0;
            if (OtherRunners == null) OtherRunners = new List<string>();
        }

        // Atomic: write a temp file, then replace.
        public void Save(string path)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
    }

    public class Paths
    {
        public string Root, Bin, Data, Logs, Cache, ConfigFile, GameDirFile;
        public Paths(string root)
        {
            Root = root.TrimEnd('\\');
            Bin = Root + "\\bin";
            Data = Root + "\\data";
            Logs = Root + "\\logs";
            string la = LocalApp();
            Cache = string.IsNullOrEmpty(la) ? "" : la.TrimEnd('\\') + "\\larp\\cache";
            ConfigFile = Root + "\\launcher-config.json";
            GameDirFile = Root + "\\game-dir.txt";
        }
        public static string LocalApp() { return TestKnobs.LocalAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        public string Profile { get { return Data + "\\7952987A"; } }
        public string Saves { get { return Profile + "\\saves"; } }
        public string Settings { get { return Profile + "\\settings.ini"; } }
        public string SaveBackups { get { return Root + "\\backups\\saves"; } }
        public string SettingsBackups { get { return Root + "\\backups\\settings"; } }
        // True only when Cache is exactly <LocalAppData>\larp\cache (safe to clear).
        public bool CacheSafe()
        {
            try
            {
                string la = LocalApp();
                if (string.IsNullOrEmpty(la) || string.IsNullOrEmpty(Cache) || !Path.IsPathRooted(Cache)) return false;
                string want = Path.GetFullPath(la.TrimEnd('\\') + "\\larp\\cache").TrimEnd('\\');
                return string.Equals(Path.GetFullPath(Cache).TrimEnd('\\'), want, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        public string LarpExe { get { return Bin + "\\larp.exe"; } }
        public string MfgDefaultDll { get { return Root + "\\mfg\\MFGUnlocker.dll"; } }

        public string ReadGameDir()
        {
            try
            {
                if (File.Exists(GameDirFile))
                {
                    var lines = File.ReadAllLines(GameDirFile);
                    if (lines.Length > 0) return lines[0].Trim();
                }
            }
            catch { }
            return "";
        }
    }

    public class Launch
    {
        public string Exe, Args, CommandLine, ResolvedCommand, WorkDir, LogPath;
        public List<string> Removed = new List<string>();
        public List<KeyValuePair<string, string>> Env;
    }

    public static class Ops
    {
        
        public static Launch Build(Cfg c, Paths p, string game, string logPath = null)
        {
            var e = new SortedDictionary<string, string>(StringComparer.Ordinal);
            // base set
            e["LARP_GAME_DIR"] = game;
            e["LARP_CACHE_DIR"] = p.Cache;
            e["LARP_DATA_DIR"] = p.Data;
            e["LARP_SHADER_REPLACE"] = p.Bin + "\\shader-replace";
            e["LARP_SDL_PATH"] = p.Bin;
            e["LARP_DLSS_PATH"] = p.Bin + "\\dlss";
            e["LARP_STREAMLINE_DIR"] = p.Bin + "\\streamline";
            e["LARP_FSR_PATH"] = p.Bin + "\\fsr";
            // defaults table (Series S bat)
            e["LARP_RAM_PRIORITY"] = "0";
            e["LARP_GPU_DETILE"] = "0";
            e["LARP_INPLACE"] = "0";
            e["LARP_RECOMP"] = "0";
            e["LARP_ALIAS_SHARE"] = "0";
            e["LARP_LPT_DYNAMIC_POP"] = "0";
            e["LARP_RAIN_FIX"] = "0";
            e["LARP_RAIN_SEASON"] = "calendar";
            e["LARP_RAM_TRIM"] = "1";
            e["LARP_RESIDENCY_PRIORITY"] = "1";
            e["LARP_HEAP_AHEAD"] = "0";
            e["LARP_KEEP_DRAWN_PIPELINES"] = "0";
            e["LARP_PRELOAD_THREADS"] = "max";
            e["LARP_IN_PLAY_WORKERS"] = "0";
            e["LARP_VRAM_GOVERNOR"] = "1";
            // UI choices
            e["LARP_RESOLUTION"] = c.Resolution;
            e["LARP_DISPLAY_MODE"] = c.DisplayMode;
            if (c.DisplayMode == "fullscreen") e["LARP_VSYNC"] = "0";
            e["LARP_FRAME_RATE"] = c.FrameRate;
            if (c.VSync == "on") e["LARP_VSYNC"] = "1"; else if (c.VSync == "off") e["LARP_VSYNC"] = "0";
            if (c.PerfOverlay) e["LARP_PERF_OVERLAY"] = "1";
            if (c.Hdr) e["LARP_HDR"] = "1";
            if (c.NoTearing) e["LARP_NO_TEARING"] = "1";
            e["LARP_UPSCALER"] = c.Upscaler;
            e["LARP_UPSCALER_SCALE"] = c.UpscalerScale;
            if (!string.IsNullOrEmpty(c.DlssPreset) && c.DlssPreset != "default") e["LARP_DLSS_PRESET"] = c.DlssPreset;
            if (c.FgBackend != "default") e["LARP_FG_BACKEND"] = c.FgBackend;
            e["LARP_SKIP_INTRO"] = c.SkipIntro ? "1" : "0";
            e["LARP_REFLEX"] = c.Reflex;
            if (!string.IsNullOrEmpty(c.Sharpening) && c.Sharpening != "default") e["LARP_SHARPENING"] = c.Sharpening;
            e["LARP_SUBRENDER_WORKERS"] = c.SubrenderWorkers.ToString();
            e["LARP_SL_BUFFERS"] = c.StreamlineBuffers.ToString();
            if (c.DiagLog) e["LARP_LOG"] = "info";
            // tweaks
            if (c.KeepTexturesSharp) { e["LARP_VRAM_GOVERNOR"] = "0"; e["LARP_TEXTURE_DETAIL"] = "full"; }
            if (c.ShadowResetOverride) e["LARP_SHADOW_RESET_ONCE"] = c.ShadowResetSeconds.ToString();
            if (c.RecordPriority) e["LARP_OPT_RECORD_PRIORITY"] = "1";
            if (c.MeasureMode) { e["LARP_CARD_TIMES"] = "1"; e["LARP_SHADER_NAMES"] = p.Root + "\\shader-names.txt"; }
            if (c.DisableAllMods) e["LARP_NO_MODS"] = "1";
            if (c.Mfg == "builtin") e["LARP_MFG_UNLOCKER"] = "1";
            else if (c.Mfg == "dll") e["LARP_MFG_UNLOCKER_DLL"] = !string.IsNullOrWhiteSpace(c.MfgDll) ? c.MfgDll.Trim() : p.MfgDefaultDll;
            // extra env, last
            foreach (var raw in (c.ExtraEnv ?? "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                e[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }

            string larp = p.LarpExe;
            string exe = game + "\\game_scarlett_master.exe";
            string log = logPath ?? (p.Logs + "\\play.log");
            string extra = (c.ExtraArgs ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            string tail = " --execute --console " + c.Console + " --card-budget " + c.CardBudget + " -- -skipToIIS" + (extra.Length > 0 ? " " + extra : "");
            var l = new Launch();
            l.WorkDir = p.Bin;
            l.Exe = larp;
            l.LogPath = log;
            l.Args = "run \"" + exe + "\"" + tail;
            // paths travel in LCL_* variables so a % in a folder name is never expanded by cmd
            l.CommandLine = "\"%LCL_EXE%\" run \"%LCL_GAME_EXE%\"" + tail + " 1>\"%LCL_PLAY_LOG%\" 2>&1";
            l.ResolvedCommand = "\"" + larp + "\" " + l.Args.Substring(0) + " 1>\"" + log + "\" 2>&1";
            l.Env = e.ToList();
            l.Env.Add(new KeyValuePair<string, string>("LCL_EXE", larp));
            l.Env.Add(new KeyValuePair<string, string>("LCL_GAME_EXE", exe));
            l.Env.Add(new KeyValuePair<string, string>("LCL_PLAY_LOG", log));
            foreach (System.Collections.DictionaryEntry de in Environment.GetEnvironmentVariables())
            {
                string k = (string)de.Key;
                if (k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) && !e.ContainsKey(k)) l.Removed.Add(k + "=" + de.Value);
            }
            return l;
        }

        // Picks the log file for a launch: rotates the previous log, falls back to a stamped name when it is locked.
        public static string PrepareLog(Paths p)
        {
            Directory.CreateDirectory(p.Logs);
            string log = p.Logs + "\\play.log";
            try
            {
                if (File.Exists(log))
                {
                    string prev = p.Logs + "\\play.prev.log";
                    if (File.Exists(prev)) File.Delete(prev);
                    File.Move(log, prev);
                }
                using (new FileStream(log, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { }
                return log;
            }
            catch
            {
                string alt = p.Logs + "\\play-" + Stamp() + ".log";
                using (new FileStream(alt, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { }
                return alt;
            }
        }

        public static string DescribeLaunch(Launch l)
        {
            var sb = new StringBuilder();
            sb.AppendLine("COMMAND: " + l.ResolvedCommand);
            sb.AppendLine("RUN VIA: cmd.exe /d /s /c \"" + l.CommandLine + "\"");
            sb.AppendLine("WORKDIR: " + l.WorkDir);
            sb.AppendLine("REMOVED (inherited LARP_ variables not used by the launcher):" + (l.Removed.Count == 0 ? " none" : ""));
            foreach (var r in l.Removed) sb.AppendLine("  " + r);
            sb.AppendLine("ENV:");
            foreach (var kv in l.Env) sb.AppendLine(kv.Key + "=" + kv.Value);
            return sb.ToString();
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetLongPathName(string shortPath, StringBuilder longPath, int size);

        public static string LongPath(string p)
        {
            try
            {
                string full = Path.GetFullPath(p);
                var sb = new StringBuilder(1024);
                int n = GetLongPathName(full, sb, sb.Capacity);
                return n > 0 && n < sb.Capacity ? sb.ToString() : full;
            }
            catch { return p; }
        }

        // Image path of a process via PROCESS_QUERY_LIMITED_INFORMATION (works for elevated processes); null if it cannot be read.
        static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        // Moment until which a just-started game counts as running (the process may not exist yet).
        public static DateTime StartingUntil = DateTime.MinValue;
        public static void MarkStarting() { StartingUntil = DateTime.Now.AddSeconds(15); }
        public static bool IsRunning(Paths p)
        {
            var g = FindGame(p);
            if (g != null) { g.Dispose(); StartingUntil = DateTime.MinValue; return true; }
            return DateTime.Now < StartingUntil;
        }

        // The larp process whose image is BIN\larp.exe, or null. A larp process that cannot be inspected counts as the game.
        public static Process FindGame(Paths p)
        {
            Process found = null;
            string want = LongPath(p.LarpExe);
            foreach (var pr in Process.GetProcessesByName("larp"))
            {
                if (found != null) { pr.Dispose(); continue; }
                string fn = null;
                try { fn = ImagePath(pr.Id); } catch { }
                if (fn == null) { try { fn = pr.MainModule.FileName; } catch { } }
                if (fn == null || string.Equals(LongPath(fn), want, StringComparison.OrdinalIgnoreCase)) found = pr; else pr.Dispose();
            }
            return found;
        }

        // Copies a folder. tolerant = open files with FileShare.ReadWrite and skip files that fail (for copies while the game runs).
        public static void CopyDir(string src, string dst, bool tolerant = false)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                string to = Path.Combine(dst, Path.GetFileName(f));
                if (!tolerant) { File.Copy(f, to, true); continue; }
                try
                {
                    using (var a = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var b = new FileStream(to, FileMode.Create, FileAccess.Write)) a.CopyTo(b);
                }
                catch { }
            }
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)), tolerant);
        }

        static void ClearReadOnly(string dir)
        {
            try { foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); } catch { }
        }

        // Replace dst with a copy of src. dst is only renamed away after the copy is complete, and renamed back if the final move fails.
        public static void ReplaceDir(string src, string dst)
        {
            string tmp = dst + ".incoming";
            string old = dst + ".old-" + Stamp();
            if (Directory.Exists(tmp)) { ClearReadOnly(tmp); Directory.Delete(tmp, true); }
            CopyDir(src, tmp);
            bool moved = false;
            if (Directory.Exists(dst)) { Directory.Move(dst, old); moved = true; }
            try { Directory.Move(tmp, dst); }
            catch
            {
                if (moved) Directory.Move(old, dst);
                throw;
            }
            if (moved) { try { ClearReadOnly(old); Directory.Delete(old, true); } catch { } }
        }

        // A free backup folder name under root (suffix added when taken).
        public static string NewBackupPath(string root, string name)
        {
            foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
            string d = root + "\\" + name; int n = 2;
            while (Directory.Exists(d) || Directory.Exists(d + ".partial")) d = root + "\\" + name + "-" + (n++);
            return d;
        }
        // Copy src into a new backup folder (via .partial). Returns the folder.
        public static string BackupDirCopy(string src, string root, string name, bool tolerant = false)
        {
            string d = NewBackupPath(root, name);
            Directory.CreateDirectory(root);
            CopyDir(src, d + ".partial", tolerant);
            Directory.Move(d + ".partial", d);
            return d;
        }
        // Remove the oldest launcher-made automatic backups (names starting with auto-) beyond keep.
        public static void PruneAuto(string root, int keep)
        {
            try
            {
                var dirs = Directory.GetDirectories(root).Where(x => Path.GetFileName(x).StartsWith("auto-")).OrderByDescending(x => Path.GetFileName(x)).Skip(keep).ToList();
                foreach (var d in dirs) { ClearReadOnly(d); Directory.Delete(d, true); }
            }
            catch { }
        }

        public static int DetectVramMb()
        {
            try
            {
                long best = 0;
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (k == null) return 0;
                    foreach (var n in k.GetSubKeyNames())
                    {
                        if (n.Length != 4 || !char.IsDigit(n[0])) continue;
                        using (var sk = k.OpenSubKey(n))
                        {
                            var v = sk == null ? null : sk.GetValue("HardwareInformation.qwMemorySize");
                            long b = 0;
                            if (v is long) b = (long)v;
                            else if (v is byte[] && ((byte[])v).Length >= 8) b = BitConverter.ToInt64((byte[])v, 0);
                            if (b > best) best = b;
                        }
                    }
                }
                return (int)(best / (1024 * 1024));
            }
            catch { return 0; }
        }

        public static string Stamp() { return DateTime.Now.ToString("yyyy-MM-dd_HHmmss"); }

        public static DateTime? NewestFile(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return null;
                DateTime? best = null;
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    var t = File.GetLastWriteTime(f);
                    if (best == null || t > best.Value) best = t;
                }
                return best;
            }
            catch { return null; }
        }

        static readonly Regex Ansi = new Regex("\u001B\\[[0-9;?]*[ -/]*[@-~]", RegexOptions.Compiled);

        static readonly Regex GovRx = new Regex(@"pressure governor set streamed textures (\d+) levels below", RegexOptions.Compiled);

        static string Reflex2Plain(string l)
        {
            string x = l.ToLowerInvariant();
            if (x.Contains("not found") || x.Contains("missing") || x.Contains("unavailable")) return "not available (sl.latewarp.dll or Skodar missing), using normal Reflex.";
            if (x.Contains("fail") || x.Contains("error")) return "could not start, using normal Reflex.";
            if (x.Contains("enabled") || x.Contains("active") || x.Contains("on")) return "Frame Warp is active.";
            return l.Trim();
        }
        static string MfgPlain(string l)
        {
            var m = Regex.Match(l, @"up to (\d)x");
            if (l.Contains("lacks multi-frame gate")) return "held at 2x because the frame-generation DLL (nvngx_dlssg.dll) is too old - update DLSS-G to 310.7 or newer.";
            if (l.Contains("requires external")) return "needs the external mfg\\winmm.dll on RTX 30/20 cards (set it under Engine).";
            if (l.Contains("Built-in MFG Unlocker active") && m.Success) return "active, up to " + m.Groups[1].Value + "x.";
            if (l.Contains("active")) return "active.";
            if (l.Contains("not loaded") || l.Contains("failed")) return "not loaded.";
            return l.Trim();
        }
        public static string RunSummary(string logPath)
        {
            if (!File.Exists(logPath)) return "No play.log yet.";
            var tail = new Queue<string>();
            int err = 0, warn = 0, panic = 0, total = 0, gov = 0;
            var mfg = new List<string>(); var r2 = new List<string>();
            using (var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = Ansi.Replace(line, "");
                    total++;
                    if (line.Contains("ERROR")) err++;
                    if (line.Contains("WARN")) warn++;
                    if (line.IndexOf("panic", StringComparison.OrdinalIgnoreCase) >= 0) panic++;
                    if (line.IndexOf("MFG Unlocker", StringComparison.OrdinalIgnoreCase) >= 0) mfg.Add(MfgPlain(line));
                    if (line.IndexOf("reflex2", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("latewarp", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("Frame Warp", StringComparison.OrdinalIgnoreCase) >= 0) r2.Add(Reflex2Plain(line));
                    var gm = GovRx.Match(line);
                    if (gm.Success) gov = Math.Max(gov, int.Parse(gm.Groups[1].Value));
                    tail.Enqueue(line);
                    if (tail.Count > 40) tail.Dequeue();
                }
            }
            var sb = new StringBuilder();
            sb.AppendLine("Lines: " + total + "    ERROR: " + err + "    WARN: " + warn + "    panic: " + panic);
            if (gov > 0) sb.AppendLine("The game lowered texture detail " + gov + " level" + (gov == 1 ? "" : "s") + " because graphics memory filled up - raise the memory budget or lower distance/quality.");
            foreach (var m in r2.Distinct()) sb.AppendLine("Reflex 2: " + m);
            foreach (var m in mfg.Distinct()) sb.AppendLine("Multi frame generation: " + m);
            sb.AppendLine(new string('-', 60));
            foreach (var l in tail) sb.AppendLine(l);
            return sb.ToString();
        }

        // Keys in settings.ini whose value is not "default".
        public static List<string> NonDefaultSettings(string ini)
        {
            var res = new List<string>();
            if (!File.Exists(ini)) return res;
            string section = "";
            foreach (var raw in File.ReadAllLines(ini))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2); continue; }
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                if (!v.Equals("default", StringComparison.OrdinalIgnoreCase))
                    res.Add((section.Length > 0 ? "[" + section + "] " : "") + k + " = " + v);
            }
            return res;
        }
    }
}
