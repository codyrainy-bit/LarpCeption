using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LarpLauncher
{
    static class Program
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        public static string RootDir()
        {
            string exe = Environment.ProcessPath ?? AppContext.BaseDirectory;
            return Path.GetDirectoryName(exe);
        }

        public static int StartPage;
        public static System.Collections.Generic.List<string> Acts = new System.Collections.Generic.List<string>();

        [STAThread]
        static int Main(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--scale") float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out TestKnobs.Scale);
                else if (args[i] == "--localappdata") { TestKnobs.LocalAppData = args[i + 1]; Environment.SetEnvironmentVariable("LOCALAPPDATA", args[i + 1]); }
            }
            if (TestKnobs.Scale < 0.5f || TestKnobs.Scale > 4f) TestKnobs.Scale = 1f;
            var paths = new Paths(RootDir());
            string outFile = null; string e2e = null;
            bool dry = false;
            string selftest = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--dry-run") dry = true;
                else if (args[i] == "--out" && i + 1 < args.Length) outFile = args[++i];
                else if (args[i] == "--page" && i + 1 < args.Length) int.TryParse(args[++i], out StartPage);
                else if (args[i] == "--selftest" && i + 1 < args.Length) selftest = args[++i];
                else if (args[i] == "--e2e" && i + 1 < args.Length) e2e = args[++i];
                else if (args[i] == "--act" && i + 1 < args.Length) Acts.Add(args[++i]);
            }

            if (selftest != null)
            {
                // Scratch-only tests: copy logic and the settings.ini parser/writer (real file is only read).
                var rep = new System.Text.StringBuilder();
                string src = Path.Combine(selftest, "src"), dst = Path.Combine(selftest, "dst");
                Directory.CreateDirectory(Path.Combine(src, "sub"));
                File.WriteAllText(Path.Combine(src, "a.bin"), "A");
                File.WriteAllText(Path.Combine(src, "sub", "SettingsProfileSettings~x"), "S");
                Directory.CreateDirectory(dst);
                File.WriteAllText(Path.Combine(dst, "old.bin"), "OLD");
                Ops.ReplaceDir(src, dst);
                bool ok = File.Exists(Path.Combine(dst, "a.bin")) && File.Exists(Path.Combine(dst, "sub", "SettingsProfileSettings~x"))
                          && !File.Exists(Path.Combine(dst, "old.bin")) && !Directory.Exists(dst + ".incoming");
                rep.AppendLine("ReplaceDir: " + (ok ? "OK" : "FAIL"));
                if (File.Exists(paths.Settings))
                {
                    foreach (var crlf in new[] { false, true })
                    {
                        string t = Path.Combine(selftest, crlf ? "crlf.ini" : "lf.ini");
                        string bk = Path.Combine(selftest, "bk");
                        byte[] orig = File.ReadAllBytes(paths.Settings);
                        if (crlf)
                        {
                            string txt = System.Text.Encoding.Latin1.GetString(orig).Replace("\r\n", "\n").Replace("\n", "\r\n");
                            orig = System.Text.Encoding.Latin1.GetBytes(txt);
                        }
                        File.WriteAllBytes(t, orig);
                        IniFile.BackedUp = false;
                        var ini = IniFile.Load(t);
                        ini.Save(bk);
                        bool same = File.ReadAllBytes(t).SequenceEqual(orig);
                        rep.AppendLine((crlf ? "CRLF" : "LF") + " entries=" + ini.Entries.Count + " noop-roundtrip identical: " + same);
                        var e = ini.Entries.First(x => x.Key == "upscaler_mode");
                        string nv = e.Value == "balanced" ? "quality" : "balanced";
                        ini.Set("upscaler_mode", nv);
                        ini.Save(bk);
                        var a2 = System.Text.Encoding.Latin1.GetString(orig).Split('\n');
                        var b2 = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(t)).Split('\n');
                        int diff = 0; string dl = "";
                        for (int i = 0; i < a2.Length; i++) if (a2[i] != b2[i]) { diff++; dl = a2[i].TrimEnd() + "  ->  " + b2[i].TrimEnd(); }
                        rep.AppendLine("  after one Set: lines=" + (a2.Length == b2.Length) + " changed lines=" + diff + " : " + dl);
                        rep.AppendLine("  backup files: " + Directory.GetFiles(bk).Length);
                        if (!same || diff != 1 || a2.Length != b2.Length) ok = false;
                        if (Directory.Exists(bk)) Directory.Delete(bk, true);
                    }
                    var p0 = IniFile.Load(paths.Settings);
                    int free = p0.Entries.Count(x => x.Options == null);
                    rep.AppendLine("Parsed real file (read-only): " + p0.Entries.Count + " keys, free-text: " + free);
                }
                // item 2: ReplaceDir never leaves dst half-deleted
                {
                    string t2 = Path.Combine(selftest, "rd2"); if (Directory.Exists(t2)) Directory.Delete(t2, true);
                    string s2 = Path.Combine(t2, "src"), d2 = Path.Combine(t2, "dst");
                    Directory.CreateDirectory(s2); Directory.CreateDirectory(Path.Combine(d2, "sub"));
                    File.WriteAllText(Path.Combine(s2, "new.bin"), "NEW");
                    File.WriteAllText(Path.Combine(d2, "keep.bin"), "KEEP");
                    File.WriteAllText(Path.Combine(d2, "sub", "ro.bin"), "RO");
                    File.SetAttributes(Path.Combine(d2, "sub", "ro.bin"), FileAttributes.ReadOnly);
                    bool locked = false;
                    using (new FileStream(Path.Combine(d2, "keep.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        try { Ops.ReplaceDir(s2, d2); } catch { locked = true; }
                        bool intact = File.Exists(Path.Combine(d2, "keep.bin")) && File.Exists(Path.Combine(d2, "sub", "ro.bin")) && !File.Exists(Path.Combine(d2, "new.bin"));
                        rep.AppendLine("ReplaceDir with a locked file: failed cleanly=" + locked + ", destination intact=" + intact);
                        if (!locked || !intact) ok = false;
                    }
                    Ops.ReplaceDir(s2, d2);
                    bool done = File.Exists(Path.Combine(d2, "new.bin")) && !File.Exists(Path.Combine(d2, "keep.bin"))
                        && Directory.GetDirectories(t2).Length == 2 && !Directory.Exists(d2 + ".incoming");
                    rep.AppendLine("ReplaceDir with read-only file after unlock: replaced=" + done + ", leftovers=" + string.Join(",", Directory.GetDirectories(t2).Select(x => Path.GetFileName(x))));
                    if (!done) ok = false;
                }
                // item 5: config load validation
                {
                    string cf = Path.Combine(selftest, "cfg.json");
                    File.WriteAllText(cf, "{ not json");
                    var c1 = Cfg.Load(cf);
                    bool bad = c1.Console == "series-s" && Cfg.LoadNote != null && File.Exists(cf) == false && Directory.GetFiles(selftest, "cfg.json.bad-*").Length == 1;
                    rep.AppendLine("Corrupt config: defaults used, kept as .bad, note shown = " + bad);
                    File.WriteAllText(cf, "{ \"Console\":\"series-x & calc\", \"CardBudget\":99999999, \"Resolution\":null, \"SubrenderWorkers\":-5, \"ExtraEnv\":null, \"OtherRunners\":null }");
                    var c2 = Cfg.Load(cf);
                    bool val = c2.Console == "series-s" && c2.CardBudget == 64000 && c2.Resolution == "1920x1080" && c2.SubrenderWorkers == 1 && c2.ExtraEnv == "" && c2.OtherRunners != null;
                    rep.AppendLine("Invalid values: normalised = " + val + " (console=" + c2.Console + ", budget=" + c2.CardBudget + ")");
                    c2.Save(cf); c2.Save(cf);
                    bool atomic = !File.Exists(cf + ".tmp") && Cfg.Load(cf).CardBudget == 64000;
                    rep.AppendLine("Atomic save: no temp left, reloads = " + atomic);
                    if (!bad || !val || !atomic) ok = false;
                }
                // item 6: cache path safety
                {
                    var pc = new Paths(selftest);
                    bool real = pc.CacheSafe();
                    pc.Cache = selftest + "\\somewhere\\cache"; bool other = pc.CacheSafe();
                    pc.Cache = ""; bool empty = pc.CacheSafe();
                    pc.Cache = "\\larp\\cache"; bool rootless = pc.CacheSafe();
                    pc.Cache = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "\\larp\\cache\\.."; bool dots = pc.CacheSafe();
                    rep.AppendLine("Cache safety: real=" + real + " (expect True), scratch=" + other + ", empty=" + empty + ", no-drive=" + rootless + ", dotdot=" + dots + " (expect False)");
                    if (!real || other || empty || rootless || dots) ok = false;
                }
                rep.AppendLine(ok ? "ALL OK" : "FAIL");
                File.WriteAllText(Path.Combine(selftest, "result.txt"), rep.ToString());
                return ok ? 0 : 1;
            }

            if (dry)
            {
                var cfg = Cfg.Load(paths.ConfigFile);
                string game = paths.ReadGameDir();
                var l = Ops.Build(cfg, paths, game);
                string text = Ops.DescribeLaunch(l);
                if (!File.Exists(game + "\\game_scarlett_master.exe")) text = "WARNING: game_scarlett_master.exe not found in game dir\r\n" + text;
                if (outFile != null) File.WriteAllText(outFile, text);
                else { AttachConsole(-1); Console.Write(text); }
                return 0;
            }

            ApplicationConfiguration.Initialize();
            if (e2e != null) { using (var tf = new MainForm(paths)) return tf.RunE2E(e2e); }
            Application.Run(new MainForm(paths));
            return 0;
        }
    }
}
