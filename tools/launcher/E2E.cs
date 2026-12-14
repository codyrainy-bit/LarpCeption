using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace LarpLauncher
{
    // End-to-end checks that drive the real MainForm methods against a scratch ROOT (--e2e <root>).
    public partial class MainForm
    {
        readonly List<string> e2eOut = new List<string>();
        int e2eFail;
        string e2eAnswerPrompt = "";
        bool e2eAnswerAsk = true;

        void Chk(string name, bool ok, string ev)
        {
            if (!ok) e2eFail++;
            e2eOut.Add((ok ? "PASS  " : "FAIL  ") + name + "  |  " + ev);
        }
        void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
        }
        bool WaitFor(Func<bool> f, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { Application.DoEvents(); if (f()) return true; System.Threading.Thread.Sleep(50); }
            return f();
        }
        static string HashDir(string d)
        {
            if (!Directory.Exists(d)) return "(none)";
            var sb = new StringBuilder();
            foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
                sb.Append(f.Substring(d.Length)).Append('|').Append(Convert.ToBase64String(SHA1.Create().ComputeHash(File.ReadAllBytes(f)))).Append('\n');
            return Convert.ToBase64String(SHA1.Create().ComputeHash(Encoding.UTF8.GetBytes(sb.ToString())));
        }
        static string HashFile(string f) { return File.Exists(f) ? Convert.ToBase64String(SHA1.Create().ComputeHash(File.ReadAllBytes(f))) : "(none)"; }
        static int CountFiles(string d) { return Directory.Exists(d) ? Directory.GetFiles(d, "*", SearchOption.AllDirectories).Length : -1; }
        bool MsgSeen(string part) { return TestHooks.Log.Any(x => x.StartsWith("MSG:") && x.Contains(part)); }
        static string[] ReadLines(string f) { return File.ReadAllText(f, Encoding.GetEncoding(28591)).Replace("\r\n", "\n").Split('\n'); }
        static List<string> DiffKeys(string[] a, string[] b)
        {
            var res = new List<string>();
            if (a.Length != b.Length) { res.Add("LINECOUNT " + a.Length + "->" + b.Length); return res; }
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) res.Add(a[i].Split('=')[0].Trim() + ": [" + a[i].Trim() + "] -> [" + b[i].Trim() + "]");
            return res;
        }
        static IEnumerable<Control> AllControls(Control c)
        {
            foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; }
        }
        string PlayLog() { try { using (var fs = new FileStream(P.Logs + "\\play.log", FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var sr = new StreamReader(fs)) return sr.ReadToEnd(); } catch { return ""; } }
        static int FakeCount(string exe)
        {
            int n = 0;
            foreach (var p in Process.GetProcessesByName("larp"))
            {
                try { if (string.Equals(p.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase)) n++; } catch { }
                p.Dispose();
            }
            return n;
        }

        public int RunE2E(string resultFile)
        {
            string realCacheDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "\\larp\\cache";
            int realBefore = CountFiles(realCacheDir);
            e2eOut.Add("E2E root: " + P.Root);
            e2eOut.Add("Scratch cache: " + P.Cache + "  | real cache files before: " + realBefore);
            Opacity = 0; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Location = new System.Drawing.Point(-3000, -3000);
            Show(); Pump(500);
            TestHooks.Ask = t => e2eAnswerAsk;
            TestHooks.Prompt = () => e2eAnswerPrompt;
            try { Run1(); } catch (Exception ex) { Chk("harness", false, ex.ToString()); }
            int realAfter = CountFiles(realCacheDir);
            Chk("real cache untouched", realBefore == realAfter, "before " + realBefore + " after " + realAfter);
            e2eOut.Add("");
            e2eOut.Add("RESULT: " + (e2eFail == 0 ? "ALL PASS" : e2eFail + " FAILED"));
            File.WriteAllLines(resultFile, e2eOut);
            Close();
            return e2eFail == 0 ? 0 : 1;
        }

        void Run1()
        {
            string fake = P.LarpExe;
            string game = P.ReadGameDir();
            // ---------- 7 config round trip (before anything changes the config) ----------
            {
                var c = new Cfg();
                foreach (var pr in typeof(Cfg).GetProperties())
                {
                    if (!pr.CanWrite || pr.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), false).Length > 0) continue;
                    if (pr.PropertyType == typeof(bool)) pr.SetValue(c, !(bool)pr.GetValue(c));
                    else if (pr.PropertyType == typeof(int)) pr.SetValue(c, (int)pr.GetValue(c) + 1);
                    else if (pr.PropertyType == typeof(long)) pr.SetValue(c, 12345L);
                }
                c.Console = "series-x"; c.Resolution = "2560x1440"; c.DisplayMode = "fullscreen"; c.FrameRate = "60"; c.Upscaler = "fsr"; c.UpscalerScale = "balanced"; c.DlssPreset = "L";
                c.Reflex = "boost"; c.Mfg = "builtin"; c.ExtraEnv = "A=1\nB=2"; c.ExtraArgs = "-x -y"; c.LastPlayed = "2026-01-02 03:04"; c.OtherRunners = new List<string> { "D:\\one", "D:\\two" };
                string tmp = P.Root + "\\cfg-roundtrip.json";
                c.Save(tmp);
                var l = Cfg.Load(tmp);
                var diffs = new List<string>();
                foreach (var pr in typeof(Cfg).GetProperties())
                {
                    if (!pr.CanWrite || pr.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), false).Length > 0) continue;
                    object a = pr.GetValue(c), b = pr.GetValue(l);
                    string sa = a is List<string> ? string.Join(";", (List<string>)a) : Convert.ToString(a), sb2 = b is List<string> ? string.Join(";", (List<string>)b) : Convert.ToString(b);
                    if (sa != sb2) diffs.Add(pr.Name + ": " + sa + " vs " + sb2);
                }
                File.Delete(tmp);
                Chk("7a config round trip of every field", diffs.Count == 0, diffs.Count == 0 ? "all " + typeof(Cfg).GetProperties().Length + " properties equal" : string.Join("; ", diffs));
                File.WriteAllText(tmp, "{ this is not json");
                var bad = Cfg.Load(tmp);
                bool ok = bad.Console == "series-s" && Cfg.LoadNote != null && Directory.GetFiles(P.Root, "cfg-roundtrip.json.bad-*").Length == 1;
                Chk("7b corrupt config falls back and keeps .bad", ok, "note=" + Cfg.LoadNote);
                foreach (var f in Directory.GetFiles(P.Root, "cfg-roundtrip*")) File.Delete(f);
                Cfg.LoadNote = null;
            }
            // ---------- 1/2 Play ----------
            C.ExtraEnv = "LARP_EXTRA_TEST=hello\nMY_X=1"; C.ExtraArgs = "-extraarg"; C.OtherRunners = new List<string> { P.Root + "\\..\\runner2" };
            C.Mfg = "dll";
            ApplyUi();
            Environment.SetEnvironmentVariable("LARP_FOO", "stray");
            Environment.SetEnvironmentVariable("MY_SECS", "14");
            string settingsHashBefore = HashFile(P.Settings);
            var sw = Stopwatch.StartNew();
            Play();
            long playMs = sw.ElapsedMilliseconds;
            Chk("1a Play returns quickly (detached)", playMs < 3000, playMs + " ms");
            Chk("1b disabled during starting window", Ops.IsRunning(P) && !btnPlay.Enabled && btnPlay.Text != "PLAY", "IsRunning=" + Ops.IsRunning(P) + " enabled=" + btnPlay.Enabled + " text='" + btnPlay.Text + "'");
            bool ready = WaitFor(() => PlayLog().Contains("READY"), 15000);
            string log = PlayLog();
            Chk("1c fake larp started, log written", ready, "log length " + log.Length);
            var envLines = log.Replace("\r", "").Split('\n').Where(x => x.StartsWith("ENV ")).ToDictionary(x => x.Substring(4, x.IndexOf('=') - 4), x => x.Substring(x.IndexOf('=') + 1));
            var built = Ops.Build(C, P, game, P.Logs + "\\play.log");
            var miss = new List<string>();
            foreach (var kv in built.Env) if (kv.Key.StartsWith("LARP_") || kv.Key.StartsWith("LCL_")) { string got; if (!envLines.TryGetValue(kv.Key, out got) || got != kv.Value) miss.Add(kv.Key + " want=" + kv.Value + " got=" + (got ?? "(absent)")); }
            Chk("1d every expected LARP_/LCL_ var present with right value", miss.Count == 0 && envLines.Count(x => x.Key.StartsWith("LARP_")) >= 30, miss.Count == 0 ? envLines.Count + " vars checked, 0 mismatches" : string.Join("; ", miss));
            string args = log.Replace("\r", "").Split('\n').FirstOrDefault(x => x.StartsWith("ARGS:")) ?? "";
            string cwd = log.Replace("\r", "").Split('\n').FirstOrDefault(x => x.StartsWith("CWD:")) ?? "";
            bool argsOk = args.Contains("run") && args.Contains("game_scarlett_master.exe") && args.Contains("--execute --console series-s --card-budget 8900 -- -skipToIIS -extraarg");
            Chk("1e command line", argsOk, args);
            Chk("1f working directory is bin", cwd.TrimEnd().EndsWith("\\bin", StringComparison.OrdinalIgnoreCase), cwd);
            Chk("2a extra env var applied", envLines.ContainsKey("LARP_EXTRA_TEST") && envLines["LARP_EXTRA_TEST"] == "hello" && envLines.ContainsKey("MY_X"), "LARP_EXTRA_TEST=" + (envLines.ContainsKey("LARP_EXTRA_TEST") ? envLines["LARP_EXTRA_TEST"] : "(absent)"));
            Chk("2b extra args after -skipToIIS", args.Contains("-skipToIIS -extraarg"), args);
            Chk("2c inherited stray LARP_FOO removed", !envLines.ContainsKey("LARP_FOO"), "LARP_FOO " + (envLines.ContainsKey("LARP_FOO") ? "PRESENT" : "absent"));
            Chk("2d MFG unlocker DLL var", envLines.ContainsKey("LARP_MFG_UNLOCKER_DLL") && envLines["LARP_MFG_UNLOCKER_DLL"] == P.MfgDefaultDll, envLines.ContainsKey("LARP_MFG_UNLOCKER_DLL") ? envLines["LARP_MFG_UNLOCKER_DLL"] : "(absent)");
            OnTick();
            var g = Ops.FindGame(P);
            Chk("1g game-running detection true while running", g != null, "FindGame " + (g != null ? "pid " + g.Id : "null"));
            if (g != null) g.Dispose();
            Play();
            Pump(1500);
            Chk("1h second Play while running starts nothing", FakeCount(fake) == 1, "fake processes: " + FakeCount(fake));

            // ---------- refusals while running ----------
            TestHooks.Log.Clear();
            // mods
            RefreshMods();
            var chks = AllControls(modsBody).OfType<ThemedCheck>().ToList();
            string modsBefore = string.Join(",", Directory.GetFiles(P.Bin + "\\mods").Select(Path.GetFileName).OrderBy(x => x));
            chks[0].Checked = false;
            Chk("3e mods refused while game runs", string.Join(",", Directory.GetFiles(P.Bin + "\\mods").Select(Path.GetFileName).OrderBy(x => x)) == modsBefore && MsgSeen("The game is running"), "files " + modsBefore);
            // saves
            RefreshSaves();
            string saveHash0 = HashDir(P.Saves);
            if (!Directory.Exists(P.SaveBackups) || Directory.GetDirectories(P.SaveBackups).Length == 0) { Directory.CreateDirectory(P.SaveBackups); Ops.BackupDirCopy(P.Saves, P.SaveBackups, "seed", true); RefreshSaves(); }
            lstBackups.SelectedIndex = 0;
            TestHooks.Log.Clear();
            RestoreBackup(); RestorePrevious();
            int imp = Enumerable.Range(0, lstImport.Items.Count).FirstOrDefault(i => ((string)lstImport.Items[i]).StartsWith("runner2"));
            lstImport.SelectedIndex = imp; ImportSave();
            Chk("4h restore/import refused while game runs", HashDir(P.Saves) == saveHash0 && TestHooks.Log.Count(x => x.StartsWith("MSG:") && x.Contains("The game is running")) >= 3, "msgs " + TestHooks.Log.Count(x => x.Contains("The game is running")));
            // settings
            string iniBefore = HashFile(P.Settings);
            TestHooks.Log.Clear();
            OnGfx("texture_quality", "low");
            Chk("5h settings write refused while game runs", HashFile(P.Settings) == iniBefore && MsgSeen("Close the game"), "settings.ini hash unchanged");
            // cache
            Directory.CreateDirectory(P.Cache);
            int cacheBefore = CountFiles(P.Cache);
            TestHooks.Log.Clear();
            ClearCache();
            Chk("6b cache clear refused while game runs", CountFiles(P.Cache) == cacheBefore && MsgSeen("The game is running"), "files " + cacheBefore);

            // ---------- wait for exit ----------
            bool exited = WaitFor(() => FakeCount(fake) == 0, 30000);
            OnTick();
            var g2 = Ops.FindGame(P);
            Chk("1i game-running detection false after exit", exited && g2 == null, "FindGame " + (g2 == null ? "null" : "still there"));
            if (g2 != null) g2.Dispose();
            bool freed = WaitFor(() => { OnTick(); return !Ops.IsRunning(P) && btnPlay.Enabled; }, 20000);
            Chk("1j Play enabled again after starting window", freed, "text='" + btnPlay.Text + "'");
            Chk("1k play time recorded", C.PlaySeconds > 0 && !string.IsNullOrEmpty(C.LastPlayed), "PlaySeconds=" + C.PlaySeconds + " LastPlayed=" + C.LastPlayed);
            // second launch: log rotation
            string firstArgs = args;
            Environment.SetEnvironmentVariable("MY_SECS", "3");
            C.ExtraArgs = "-second"; ApplyUi();
            Play();
            WaitFor(() => PlayLog().Contains("-second") && PlayLog().Contains("READY"), 15000);
            string prev = P.Logs + "\\play.prev.log";
            Chk("1l previous log rotated to play.prev.log", File.Exists(prev) && File.ReadAllText(prev).Contains("-extraarg") && PlayLog().Contains("-second") && !PlayLog().Contains("-extraarg"), File.Exists(prev) ? "prev has first run args" : "missing");
            WaitFor(() => FakeCount(fake) == 0, 15000);
            WaitFor(() => { OnTick(); return !Ops.IsRunning(P); }, 20000);
            Environment.SetEnvironmentVariable("LARP_FOO", null);
            C.ExtraArgs = ""; C.ExtraEnv = ""; C.Mfg = "off"; ApplyUi(); SaveCfg();

            // ---------- 3 mods (game closed) ----------
            TestHooks.Log.Clear();
            RefreshMods();
            string md = P.Bin + "\\mods\\";
            foreach (var n in new[] { "a.dll", "b.asi", "c.addon64" })
            {
                RefreshMods();
                var rows = AllControls(modsBody).OfType<OptRow>().ToList();
                int idx = new[] { "a.dll", "b.asi", "c.addon64" }.ToList().IndexOf(n);
                var ck = AllControls(rows[idx]).OfType<ThemedCheck>().First();
                ck.Checked = false;
                bool off = File.Exists(md + n + ".off") && !File.Exists(md + n);
                RefreshMods();
                rows = AllControls(modsBody).OfType<OptRow>().ToList();
                ck = AllControls(rows[idx]).OfType<ThemedCheck>().First();
                ck.Checked = true;
                bool on = File.Exists(md + n) && !File.Exists(md + n + ".off");
                Chk("3 mods disable+enable " + n, off && on, "off=" + off + " on=" + on);
            }
            // collision
            RefreshMods();
            var r0 = AllControls(modsBody).OfType<OptRow>().ToList();
            AllControls(r0[1]).OfType<ThemedCheck>().First().Checked = false; // b.asi -> b.asi.off
            File.WriteAllText(md + "b.asi", "new");
            RefreshMods();
            var r1 = AllControls(modsBody).OfType<OptRow>().ToList();
            TestHooks.Log.Clear();
            int offIdx = Enumerable.Range(0, r1.Count).First(i => !AllControls(r1[i]).OfType<ThemedCheck>().First().Checked);
            AllControls(r1[offIdx]).OfType<ThemedCheck>().First().Checked = true;
            Chk("3d rename collision refused, no file lost", File.ReadAllText(md + "b.asi").StartsWith("new") && File.Exists(md + "b.asi.off") && MsgSeen("already exists"), "b.asi and b.asi.off both kept");
            File.Delete(md + "b.asi"); RefreshMods();
            AllControls(AllControls(modsBody).OfType<OptRow>().ToList().First(r => AllControls(r).OfType<ThemedCheck>().Any(c => !c.Checked))).OfType<ThemedCheck>().First().Checked = true;

            // ---------- 4 saves ----------
            e2eAnswerAsk = true;
            foreach (var d in Directory.GetDirectories(P.SaveBackups)) { foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(d, true); }
            string orig = HashDir(P.Saves);
            string b1 = BackupSaves("manual1");
            Chk("4a back up now (incl. read-only file)", b1 != null && HashDir(P.SaveBackups + "\\manual1") == orig, "copy hash equals original");
            e2eAnswerPrompt = "named1"; TestHooks.Log.Clear(); RefreshSaves();
            NamedBackup();
            Chk("4b named export", Directory.Exists(P.SaveBackups + "\\named1") && HashDir(P.SaveBackups + "\\named1") == orig, "named1 exists");
            int cnt = Directory.GetDirectories(P.SaveBackups).Length;
            NamedBackup();
            Chk("4c duplicate name refused", Directory.GetDirectories(P.SaveBackups).Length == cnt && MsgSeen("already exists"), "dirs " + cnt);
            File.SetAttributes(P.Saves + "\\ContainerA\\f1.bin", FileAttributes.Normal);
            File.WriteAllText(P.Saves + "\\ContainerA\\f1.bin", "CHANGED");
            RefreshSaves();
            lstBackups.SelectedIndex = Enumerable.Range(0, lstBackups.Items.Count).First(i => (string)lstBackups.Items[i] == "manual1");
            RestoreBackup();
            string br = Directory.GetDirectories(P.SaveBackups).Select(Path.GetFileName).FirstOrDefault(x => x.StartsWith("before-restore-"));
            Chk("4d restore (safety copy first)", HashDir(P.Saves) == orig && br != null && File.ReadAllText(P.SaveBackups + "\\" + br + "\\ContainerA\\f1.bin").StartsWith("CHANGED"), "before-restore=" + br);
            File.SetAttributes(P.Saves + "\\ContainerA\\f1.bin", FileAttributes.Normal);
            File.WriteAllText(P.Saves + "\\ContainerA\\f1.bin", "CHANGED2");
            string hChanged2 = HashDir(P.Saves);
            RestorePrevious();
            string expectPrev = HashDir(P.SaveBackups + "\\" + br);
            bool undo = Directory.GetDirectories(P.SaveBackups).Any(x => Path.GetFileName(x).StartsWith("before-undo-"));
            Chk("4e restore previous save", HashDir(P.Saves) == expectPrev && undo, "restored " + br + ", before-undo made=" + undo);
            string s0 = HashFile(P.Settings);
            RefreshSaves();
            int ri = Enumerable.Range(0, lstImport.Items.Count).First(i => ((string)lstImport.Items[i]).StartsWith("runner2"));
            lstImport.SelectedIndex = ri;
            string r2saves = Path.GetFullPath(P.Root + "\\..\\runner2\\data\\7952987A\\saves");
            ImportSave();
            Chk("4f import from other runner", HashDir(P.Saves) == HashDir(r2saves) && Directory.Exists(P.Saves + "\\SettingsProfileSettings~1") && Directory.GetDirectories(P.SaveBackups).Any(x => Path.GetFileName(x).StartsWith("before-import-")), "saves == runner2 saves, SettingsProfileSettings~1 present, before-import made");
            Chk("4g settings.ini and temp not imported", HashFile(P.Settings) == s0 && !Directory.Exists(P.Profile + "\\temp") && !File.Exists(P.Saves + "\\settings.ini"), "settings.ini hash unchanged, no temp folder");
            RefreshSaves();
            lstBackups.SelectedIndex = Enumerable.Range(0, lstBackups.Items.Count).First(i => (string)lstBackups.Items[i] == "named1");
            DeleteBackup();
            Chk("4i delete backup", !Directory.Exists(P.SaveBackups + "\\named1"), "named1 gone");
            Ops.BackupDirCopy(P.Saves, P.SaveBackups, "keepme-manual", true);
            for (int i = 1; i <= 5; i++) Directory.CreateDirectory(P.SaveBackups + "\\auto-2026-01-0" + i + "_000000");
            Ops.PruneAuto(P.SaveBackups, 2);
            var autos = Directory.GetDirectories(P.SaveBackups).Select(Path.GetFileName).Where(x => x.StartsWith("auto-")).OrderBy(x => x).ToList();
            Chk("4j auto-backup cap prunes only auto-*", autos.Count == 2 && autos[0].EndsWith("04_000000") && Directory.Exists(P.SaveBackups + "\\keepme-manual") && Directory.Exists(P.SaveBackups + "\\manual1"), "autos left: " + string.Join(",", autos));

            // ---------- 5 settings.ini ----------
            string iniPath = P.Settings;
            string[] cur = ReadLines(iniPath);
            var ini0 = IniFile.Load(iniPath);
            var picks = ini0.Entries.Where(e => e.Options != null && e.Options.Count > 1 && (e.Section == "picture" || e.Section == "untested") && !new[] { "frame_generation", "frame_generator", "reflex2" }.Contains(e.Key) && !MainKeys.Contains(e.Key) && !TitleDefault.ContainsKey(e.Key)).Take(3).ToList();
            var changed = new List<string>();
            IniFile.BackedUp = false;
            foreach (var e in picks) { string nv = e.Options.First(o => o != e.Value); OnGfx(e.Key, nv); changed.Add(e.Key); }
            var d5 = DiffKeys(cur, ReadLines(iniPath));
            Chk("5a three keys via OnGfx change only those lines", d5.Count == 3 && changed.All(k => d5.Any(x => x.StartsWith(k + ":"))), string.Join(" || ", d5));
            int autoIni = Directory.GetFiles(P.SettingsBackups, "auto-before-launcher-*.ini").Length;
            Chk("5b auto-backup created once per session", autoIni == 1 && IniFile.BackedUp, "auto files: " + autoIni);
            cur = ReadLines(iniPath);
            ApplyLevel("ultra");
            var d5b = DiffKeys(cur, ReadLines(iniPath));
            bool okU = d5b.Count > 0 && d5b.All(x => MainKeys.Contains(x.Split(':')[0]) && x.EndsWith("[" + x.Split(':')[0] + " = ultra]") || (MainKeys.Contains(x.Split(':')[0]) && x.ToLower().Contains("-> [" + x.Split(':')[0] + " = ultra]")));
            Chk("5c All main settings: Ultra", d5b.Count > 0 && d5b.All(x => MainKeys.Contains(x.Split(':')[0]) && x.ToLower().Contains("= ultra]")), d5b.Count + " lines: " + string.Join(" || ", d5b.Take(4)));
            cur = ReadLines(iniPath);
            ApplyDistance(1);
            var d5c = DiffKeys(cur, ReadLines(iniPath));
            var iniAfter = IniFile.Load(iniPath);
            bool okD = d5c.All(x => TitleDefault.ContainsKey(x.Split(':')[0])) && TitleDefault.Keys.All(k => { var e = iniAfter.Get(k); var pe = ini0.Get(k); return e == null || pe == null || e.Value == StepValue(pe, 1); });
            Chk("5d View distance Far", okD && d5c.Count > 0, d5c.Count + " lines: " + string.Join(" || ", d5c.Take(3)));
            ApplyDistance(0);
            // frame generation mapping
            var fgMap = new[] { "off", "2x", "3x", "4x", "5x", "6x" };
            var fgBad = new List<string>();
            ReadFg();
            for (int i = 0; i < fgMap.Length; i++)
            {
                cur = ReadLines(iniPath);
                segFg.Selected = i;
                var dd = DiffKeys(cur, ReadLines(iniPath));
                string val = IniFile.Load(iniPath).Get("frame_generation").Value;
                bool exp = val == fgMap[i] && dd.All(x => x.StartsWith("frame_generation:"));
                // re-read through the UI path to prove round trip
                ReadFg();
                if (!exp || FgValue() != fgMap[i]) fgBad.Add(fgMap[i] + " got " + val + "/" + FgValue());
            }
            Chk("5e frame generation Off/2x/3x/4x/5x/6x round trip", fgBad.Count == 0, fgBad.Count == 0 ? "6 values written and read back, one line each" : string.Join("; ", fgBad));
            cur = ReadLines(iniPath);
            ResetFgDefault();
            Chk("5f Reset to game default writes default", IniFile.Load(iniPath).Get("frame_generation").Value == "default" && segFg.Selected < 0 && lblFgDefault.Visible && FgValue() == "default" && DiffKeys(cur, ReadLines(iniPath)).Count <= 1, "file=default, none highlighted, label '" + lblFgDefault.Text + "'");
            string hDef = HashFile(iniPath);
            ReadFg(); MfgNote(); Pump(300);
            Chk("5g launcher never rewrites default on its own", HashFile(iniPath) == hDef && lblFgNow.Text == "Now: game default", lblFgNow.Text);
            segFg.Selected = 3; ReadFg();
            Sel(cbGen, "dlss");
            Chk("5h generator write + summary", IniFile.Load(iniPath).Get("frame_generator").Value == "dlss" && lblFgNow.Text == "Now: frame generation 4x with DLSS", lblFgNow.Text);
            Sel(cbGen, "fsr");
            Chk("5i FSR + 4x warning", lblFsr.Visible && lblFsr.Text.Contains("FSR only does 2x"), lblFsr.Text);
            // reflex2 states and write
            string r2dir = P.Bin + "\\reflex2";
            if (Directory.Exists(r2dir)) Directory.Delete(r2dir, true);
            Sel(cbGen, "skodar"); Reflex2Note();
            string sMissing = R2State; string tMissing = lblR2.Text; bool binVis = btnR2Bin.Visible;
            Chk("5j Reflex 2 state: file missing", sMissing == "missing" && tMissing.StartsWith("Reflex 2 file not found (bin\\reflex2\\sl.latewarp.dll). Until it is added, the game uses normal Reflex.") && binVis, tMissing);
            Directory.CreateDirectory(r2dir); File.WriteAllText(r2dir + "\\sl.latewarp.dll", "dummy");
            Sel(cbGen, "dlss"); Reflex2Note();
            Chk("5k Reflex 2 state: wrong generator", R2State == "generator" && lblR2.Text == "Reflex 2 needs the Skodar frame generator." && btnR2Skodar.Visible && !btnR2Bin.Visible, lblR2.Text);
            btnR2Skodar.PerformClick();
            Reflex2Note();
            Chk("5l Reflex 2 state: ready (via Switch to Skodar)", R2State == "ready" && lblR2.Text == "Reflex 2 ready." && IniFile.Load(iniPath).Get("frame_generator").Value == "skodar", lblR2.Text);
            var r2bad = new List<string>();
            foreach (var v in new[] { "off", "on", "default" })
            {
                cur = ReadLines(iniPath);
                Sel(cbReflex2, v);
                var dd = DiffKeys(cur, ReadLines(iniPath));
                if (IniFile.Load(iniPath).Get("reflex2").Value != v || dd.Any(x => !x.StartsWith("reflex2:"))) r2bad.Add(v);
            }
            Chk("5m reflex2 key write (off/on/default), one line each, no env var", r2bad.Count == 0 && !Ops.Build(C, P, game).Env.Any(k => k.Key.ToUpper().Contains("REFLEX2")), r2bad.Count == 0 ? "ok" : string.Join(",", r2bad));
            Directory.Delete(r2dir, true);
            // snapshot
            e2eAnswerPrompt = "snap1";
            SaveSnapshot();
            string snapHash = HashFile(P.SettingsBackups + "\\snap1.ini");
            Chk("5n snapshot saved", snapHash == HashFile(iniPath), "snap1.ini equals settings.ini");
            OnGfx(picks[0].Key, picks[0].Options.Last());
            RefreshSaves();
            lstSnaps.SelectedIndex = Enumerable.Range(0, lstSnaps.Items.Count).First(i => (string)lstSnaps.Items[i] == "snap1");
            RestoreSnapshot();
            Chk("5o snapshot restore round trip", HashFile(iniPath) == snapHash, "settings.ini equals snapshot again");

            // ---------- 6 cache ----------
            string other = Path.GetFullPath(P.Root + "\\..\\localapp\\other\\keep.txt");
            bool safe = P.CacheSafe();
            e2eAnswerAsk = true; TestHooks.Log.Clear();
            ClearCache();
            Chk("6a cache clear only scratch cache", safe && CountFiles(P.Cache) == 0 && File.Exists(other), "CacheSafe=" + safe + " scratch files now " + CountFiles(P.Cache) + ", neighbour kept=" + File.Exists(other));

            // ---------- 8 first run ----------
            string gd = File.ReadAllText(P.GameDirFile);
            File.WriteAllText(P.GameDirFile, P.Root + "\\does-not-exist\r\n");
            TestHooks.Log.Clear(); e2eAnswerAsk = false; firstRunChecked = false;
            FirstRun();
            Chk("8 first run asks for game folder when invalid", !GameDirOk() && TestHooks.Log.Any(x => x.StartsWith("ASK: Welcome")), "game dir ok=" + GameDirOk() + "; prompt shown=" + TestHooks.Log.Any(x => x.StartsWith("ASK: Welcome")));
            File.WriteAllText(P.GameDirFile, gd);
            e2eAnswerAsk = true;

            // ---------- 9 shortcut ----------
            TestKnobs.ShortcutDir = Path.GetFullPath(P.Root + "\\..\\lnk");
            CreateShortcut();
            string lnk = TestKnobs.ShortcutDir + "\\LarpCeption Launcher.lnk";
            string tgt = "";
            if (File.Exists(lnk)) { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(lnk); tgt = l.TargetPath; }
            Chk("9 desktop shortcut points at the exe", string.Equals(tgt, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase), tgt);

            // ---------- 7c reset ----------
            C.Console = "series-x"; SaveCfg();
            string gd2 = File.ReadAllText(P.GameDirFile);
            ResetSettings();
            Chk("7c reset keeps game folder, restores defaults", C.Console == "series-s" && File.ReadAllText(P.GameDirFile) == gd2 && GameDirOk() && File.ReadAllText(P.ConfigFile).Contains("series-s"), "console=" + C.Console + ", game-dir.txt unchanged");
        }
    }
}
