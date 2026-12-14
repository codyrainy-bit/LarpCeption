using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace LarpLauncher
{
    public static class TestHooks
    {
        public static Func<string, bool> Ask; // when set, dialogs are answered here instead of shown
        public static Func<string> Prompt;
        public static List<string> Log = new List<string>();
    }

    public partial class MainForm
    {
        // ---------- dialogs (themed, no white boxes) ----------
        Form MakeDialog(string title)
        {
            var f = new Form { Text = title, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Body, AutoScaleMode = AutoScaleMode.None, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(Theme.S(22)) };
            f.HandleCreated += (s, e) => Theme.DarkFrame(f.Handle);
            return f;
        }
        bool Ask(string text, string title, string yes, string no)
        {
            if (TestHooks.Ask != null) { TestHooks.Log.Add("ASK: " + text); return TestHooks.Ask(text); }
            var f = MakeDialog(title);
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, BackColor = Theme.Back };
            var l = Theme.Label(text, Theme.Body, Theme.Text);
            l.MaximumSize = new Size(Theme.S(480), 0);
            l.Margin = new Padding(0, 0, 0, Theme.S(18));
            var bar = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, BackColor = Theme.Back };
            var b1 = T.Button(yes, null, true); b1.DialogResult = DialogResult.Yes; b1.Margin = new Padding(Theme.S(8), 0, 0, 0);
            var b2 = T.Button(no, null); b2.DialogResult = DialogResult.No;
            bar.Controls.Add(b1); bar.Controls.Add(b2);
            t.Controls.Add(l, 0, 0); t.Controls.Add(bar, 0, 1);
            f.Controls.Add(t);
            f.CancelButton = b2;
            return f.ShowDialog(this) == DialogResult.Yes;
        }
        void Msg(string text, string title = "LarpCeption")
        {
            if (TestHooks.Ask != null) { TestHooks.Log.Add("MSG: " + text); return; }
            var f = MakeDialog(title);
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, BackColor = Theme.Back };
            var l = Theme.Label(text, Theme.Body, Theme.Text);
            l.MaximumSize = new Size(Theme.S(480), 0);
            l.Margin = new Padding(0, 0, 0, Theme.S(18));
            var bar = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, BackColor = Theme.Back };
            var ok = T.Button("OK", null, true); ok.DialogResult = DialogResult.OK;
            bar.Controls.Add(ok);
            t.Controls.Add(l, 0, 0); t.Controls.Add(bar, 0, 1);
            f.Controls.Add(t);
            f.AcceptButton = ok; f.CancelButton = ok;
            f.ShowDialog(this);
        }
        bool Confirm(string text, string title = "Please confirm") { return Ask(text, title, "Yes", "No"); }

        void ShowText(string title, string text)
        {
            var f = new Form { Text = title, ClientSize = new Size(Theme.S(920), Theme.S(640)), StartPosition = FormStartPosition.CenterParent, BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Body, AutoScaleMode = AutoScaleMode.None, Padding = new Padding(Theme.S(16)) };
            f.HandleCreated += (s, e) => Theme.DarkFrame(f.Handle);
            var t = T.Box(true, true);
            t.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            t.HandleCreated += (s, e) => Theme.DarkScroll(t);
            var fr = new Frame(t, 100) { Dock = DockStyle.Fill };
            f.Controls.Add(fr);
            f.ShowDialog(this);
        }
        string Prompt(string title, string label, string def)
        {
            if (TestHooks.Prompt != null) { TestHooks.Log.Add("PROMPT: " + label); return TestHooks.Prompt(); }
            var f = MakeDialog(title);
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, BackColor = Theme.Back };
            var l = Theme.Label(label, Theme.Body, Theme.Text);
            l.Margin = new Padding(0, 0, 0, Theme.S(8));
            var tb = new EditCombo { Width = Theme.S(420), Text = def, Margin = new Padding(0, 0, 0, Theme.S(16)) };
            var bar = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, BackColor = Theme.Back };
            var ok = T.Button("OK", null, true); ok.DialogResult = DialogResult.OK; ok.Margin = new Padding(Theme.S(8), 0, 0, 0);
            var ca = T.Button("Cancel", null); ca.DialogResult = DialogResult.Cancel;
            bar.Controls.Add(ok); bar.Controls.Add(ca);
            t.Controls.Add(l, 0, 0); t.Controls.Add(tb, 0, 1); t.Controls.Add(bar, 0, 2);
            f.Controls.Add(t);
            f.AcceptButton = ok; f.CancelButton = ca;
            return f.ShowDialog(this) == DialogResult.OK ? tb.Text.Trim() : null;
        }
        bool GameRunning(string what)
        {
            if (!Ops.IsRunning(P)) return false;
            Msg("The game is running. Close it before you " + what + ".", "Game is running");
            return true;
        }
        void OpenPath(string p)
        {
            try
            {
                if (!File.Exists(p) && !Directory.Exists(p) && !p.StartsWith("http")) { Msg("Not found yet:\n" + p); return; }
                Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
            }
            catch (Exception ex) { Msg(ex.Message); }
        }
        static ThemedList List(int h, params int[] cols)
        {
            return new ThemedList { Height = Theme.S(h), Cols = cols.Length == 0 ? null : cols };
        }
        FlowLayoutPanel Flow(params Control[] cs)
        {
            var f = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, BackColor = Theme.Back };
            f.Controls.AddRange(cs);
            return f;
        }

        // ---------- Graphics ----------
        static readonly string[] MainKeys = { "reflection_quality", "bvh_quality", "texture_streaming_quality", "directional_shadow_quality", "local_shadow_quality", "global_illumination_quality", "lighting_quality", "mirror_quality", "volumetrics_quality", "volumetrics_raymarch_resolution_unclamped", "water_quality", "particle_quality", "tree_quality", "rt_directional_shadows", "rt_local_shadows", "lod_scale", "grass_lod", "motion_blur" };
        TableLayoutPanel gfxBody;
        string gfxSig = "";
        bool gfxLoading;
        bool gfxOpen;
        string gfxSearch = "";
        readonly List<KeyValuePair<IniEntry, Control[]>> gfxAll = new List<KeyValuePair<IniEntry, Control[]>>();

        void BuildGraphics()
        {
            var page = NewPage("Graphics", "The game's own quality settings, plus memory and distance.");
            gfxBody = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Back };
            gfxBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var mem = new Card("Graphics memory") { Badge = "launch" };
            cbBudget = T.Edit(new[] { "8900", "9600", "10400" });
            chkSharpTex = T.Check("");
            mem.Row("Card memory budget (MB)", cbBudget, "How much video memory the game plans to use. Default 8900, or type your own.", "--card-budget", "8900, 9600, 10400 or your own number");
            mem.Row("Keep textures sharp", chkSharpTex, "Turns off the VRAM governor and forces full texture detail.", "LARP_VRAM_GOVERNOR=0 and LARP_TEXTURE_DETAIL=full", "On, Off");
            int vram = Ops.DetectVramMb();
            mem.Note("Higher distance uses more graphics memory. If the card fills, the game blurs textures." + (vram > 0 ? " This PC's card: " + vram + " MB." : ""));
            AddTo(page, mem);
            Hook(cbBudget); Hook(chkSharpTex);
            AddTo(page, gfxBody);
        }

        string FileSig(bool running)
        {
            try { var fi = new FileInfo(P.Settings); return running + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length; } catch { return "missing"; }
        }

        static string Where(IniEntry e) { return "settings.ini [" + e.Section + "] " + e.Key; }
        static string Vals(IniEntry e) { return e.Options == null ? "free text" : string.Join(", ", e.Options); }

        void RefreshGraphics(bool force)
        {
            bool running = Ops.IsRunning(P);
            string sig = File.Exists(P.Settings) ? FileSig(running) : "missing";
            if (!force && sig == gfxSig) return;
            gfxSig = sig;
            gfxLoading = true;
            gfxBody.SuspendLayout();
            foreach (Control c in gfxBody.Controls.Cast<Control>().ToList()) { gfxBody.Controls.Remove(c); c.Dispose(); }
            gfxBody.RowStyles.Clear();
            gfxAll.Clear();

            var top = new Card("Graphics quality") { Badge = "game" };
            if (!File.Exists(P.Settings))
            {
                top.Note("Start the game once to create settings.");
                AddRow(gfxBody, top);
                gfxBody.ResumeLayout(true);
                gfxLoading = false;
                return;
            }
            IniFile ini;
            try { ini = IniFile.Load(P.Settings); }
            catch (Exception ex) { top.Note("Could not read settings.ini: " + ex.Message); AddRow(gfxBody, top); gfxBody.ResumeLayout(true); gfxLoading = false; return; }

            top.Note("These are the game's own graphics settings (the same file the F10 menu uses). 'Default' leaves the game's value. Upscaler, picture size, frame rate and Reflex set on the Play page override the matching entries here.");
            if (running) { var w = Theme.Label("Close the game to change these.", Theme.Body, Theme.Warning); top.Wide(w); }
            var pr = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, BackColor = Theme.Back };
            foreach (var lv in new[] { "Ultra", "High", "Medium", "Default" })
            {
                string level = lv;
                var b = T.Button("All main settings: " + lv, (s, e) => ApplyLevel(level.ToLowerInvariant()));
                b.Enabled = !running;
                pr.Controls.Add(b);
            }
            top.Wide(pr);
            AddRow(gfxBody, top);

            var cands = ini.Entries.Where(e => (e.Section == "untested" || e.Section == "picture") && e.Key != "frame_generation" && e.Key != "frame_generator").ToList();
            AddRow(gfxBody, DistanceCard(ini, running));
            var main = new Card("Main quality") { Badge = "game" };
            foreach (var k in MainKeys.Where(x => !DistKeys.Contains(x)))
            {
                var e = cands.FirstOrDefault(x => x.Key == k);
                if (e == null) continue;
                main.Row(e.Label, Editor(e, running), e.Desc, Where(e), Vals(e));
            }
            AddRow(gfxBody, main);

            var all = new Card("All settings") { Badge = "game" };
            var tb = new EditCombo { Width = Theme.S(260), Text = gfxSearch };
            var tog = T.Button(gfxOpen ? "Hide list" : "Show list", null);
            tog.Click += (s, e) => { gfxOpen = !gfxOpen; tog.Text = gfxOpen ? "Hide list" : "Show list"; FilterGfx(); };
            tb.TextChanged += (s, e) => { gfxSearch = tb.Text; FilterGfx(); };
            var lbl = T.Lbl("Search:"); lbl.Margin = new Padding(12, 10, 6, 0);
            all.Wide(Flow(tog, lbl, tb));
            foreach (var e in cands.Where(x => !MainKeys.Contains(x.Key) && !DistKeys.Contains(x.Key)))
            {
                var row = all.Row(e.Label, Editor(e, running), e.Desc, Where(e), Vals(e));
                gfxAll.Add(new KeyValuePair<IniEntry, Control[]>(e, new Control[] { row }));
            }
            AddRow(gfxBody, all);
            FilterGfx();
            gfxBody.ResumeLayout(true);
            gfxLoading = false;
        }

        static readonly string[] DistKeys = { "lod_scale", "grass_lod", "tex_lod_scale_global", "tex_lod_scale_buildings", "tex_lod_scale_objects", "tex_lod_scale_hd", "tex_lod_scale_lod", "tex_lod_scale_slod1", "tex_lod_scale_slod2", "tex_lod_scale_slod3", "tex_lod_scale_slod4", "small_cull_threshold", "max_tex_upgrades_per_frame", "texture_streaming_quality" };
        // Title default of each distance key (the value the title uses when the setting is 'default').
        static readonly Dictionary<string, string> TitleDefault = new Dictionary<string, string> {
            { "lod_scale", "1" }, { "grass_lod", "1" }, { "tex_lod_scale_global", "1" }, { "tex_lod_scale_buildings", "1" }, { "tex_lod_scale_objects", "1" }, { "tex_lod_scale_hd", "1" },
            { "tex_lod_scale_lod", "1" }, { "tex_lod_scale_slod1", "2" }, { "tex_lod_scale_slod2", "4" }, { "tex_lod_scale_slod3", "8" }, { "tex_lod_scale_slod4", "16" } };
        static readonly string[] DistLabels = { "Object detail distance", "Grass detail distance", "Texture distance: all", "Texture distance: buildings", "Texture distance: objects", "Texture distance: HD models", "Texture distance: distant", "Texture distance: far 1", "Texture distance: far 2", "Texture distance: far 3", "Texture distance: far 4", "Small object cull size", "Texture upgrades a frame", "Texture streaming quality" };

        // Value for a distance key N list steps above the title default ("default" for N = 0).
        static string StepValue(IniEntry e, int n)
        {
            if (n == 0 || e.Options == null) return "default";
            string d; if (!TitleDefault.TryGetValue(e.Key, out d)) return null;
            int i = e.Options.IndexOf(d);
            if (i < 0) return null;
            return e.Options[Math.Min(e.Options.Count - 1, i + n)];
        }

        Card DistanceCard(IniFile ini, bool running)
        {
            var c = new Card("Distance & detail") { Badge = "game" };
            var master = T.Combo(new[] { "Default", "Far", "Very far", "Max" }, false, 160);
            int match = -1;
            for (int n = 0; n <= 3 && match < 0; n++)
            {
                bool all = true;
                foreach (var k in TitleDefault.Keys)
                {
                    var e = ini.Get(k); if (e == null) continue;
                    var want = StepValue(e, n);
                    if (want != null && want != e.Value) { all = false; break; }
                }
                if (all) match = n;
            }
            if (match < 0) { master.Items.Add("Custom"); master.SelectedIndex = 4; } else master.SelectedIndex = match;
            master.Enabled = !running;
            master.SelectedIndexChanged += (s, a) => { if (!gfxLoading && master.SelectedIndex <= 3) ApplyDistance(master.SelectedIndex); };
            c.Row("View distance", master, "Moves every distance setting below up a few steps. Default leaves them all alone.", "All the distance settings below", "Default, Far, Very far, Max");
            for (int i = 0; i < DistKeys.Length; i++)
            {
                var e = ini.Get(DistKeys[i]);
                if (e == null || (e.Section != "untested" && e.Section != "picture")) continue;
                c.Row(DistLabels[i], Editor(e, running), e.Desc, Where(e), Vals(e));
            }
            return c;
        }

        void ApplyDistance(int n)
        {
            var kv = new Dictionary<string, string>();
            try
            {
                var ini = IniFile.Load(P.Settings);
                foreach (var k in TitleDefault.Keys)
                {
                    var e = ini.Get(k); if (e == null) continue;
                    var v = StepValue(e, n);
                    if (v != null) kv[k] = v;
                }
            }
            catch (Exception ex) { Msg(ex.Message); return; }
            WriteIni(kv);
            RefreshGraphics(true);
        }

        void FilterGfx()
        {
            foreach (var kv in gfxAll)
            {
                bool vis = gfxOpen && (gfxSearch.Length == 0 || kv.Key.Label.IndexOf(gfxSearch, StringComparison.OrdinalIgnoreCase) >= 0 || kv.Key.Key.IndexOf(gfxSearch, StringComparison.OrdinalIgnoreCase) >= 0);
                foreach (var c in kv.Value) c.Visible = vis;
            }
        }

        Control Editor(IniEntry e, bool ro)
        {
            string key = e.Key;
            if (e.Options != null)
            {
                var opts = new List<string>(e.Options);
                if (!opts.Contains(e.Value)) opts.Add(e.Value);
                var cb = T.Combo(opts.ToArray(), false, 220);
                cb.SelectedItem = e.Value;
                cb.Enabled = !ro;
                cb.SelectedIndexChanged += (s, a) => OnGfx(key, (string)cb.SelectedItem);
                return cb;
            }
            var t = new EditCombo { Width = Theme.S(220), Text = e.Value, Enabled = !ro };
            string orig = e.Value;
            t.Committed += (s, a) => { if (t.Text.Trim() != orig && t.Text.Trim().Length > 0) { orig = t.Text.Trim(); OnGfx(key, orig); } };
            return t;
        }

        void OnGfx(string key, string val)
        {
            if (gfxLoading) return;
            if (WriteIni(new Dictionary<string, string> { { key, val } })) gfxSig = FileSig(false);
            else RefreshGraphics(true);
        }

        void ApplyLevel(string level)
        {
            if (!File.Exists(P.Settings)) return;
            var kv = new Dictionary<string, string>();
            try
            {
                var ini = IniFile.Load(P.Settings);
                foreach (var k in MainKeys)
                {
                    var e = ini.Get(k);
                    if (e == null || (e.Section != "untested" && e.Section != "picture")) continue;
                    if (level == "default") { kv[k] = "default"; continue; }
                    var m = e.Options == null ? null : e.Options.FirstOrDefault(o => o.Equals(level, StringComparison.OrdinalIgnoreCase));
                    if (m != null) kv[k] = m;
                }
            }
            catch (Exception ex) { Msg(ex.Message); return; }
            WriteIni(kv);
            RefreshGraphics(true);
        }

        // ---------- Mods ----------
        static string Friendly(string baseName)
        {
            if (baseName.Equals("renodx-dlss5.addon64", StringComparison.OrdinalIgnoreCase)) return "DLSS 5 Neural Rendering add-on (needs ReShade)";
            if (baseName.Equals("ReShade64.dll", StringComparison.OrdinalIgnoreCase)) return "DLSS 5 / ReShade add-ons (press Home in game)";
            return baseName;
        }
        TableLayoutPanel modsBody;
        ThemedCheck chkNoMods;
        bool modsLoading;

        void BuildMods()
        {
            var page = NewPage("Mods", "Switch add-ons on or off. Off renames the file to name.dll.off.");
            modsBody = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Back };
            modsBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var c = new Card("Installed mods");
            c.Wide(modsBody);
            c.Wide(Flow(T.Button("Open mods folder", (s, e) => OpenPath(P.Bin + "\\mods")), T.Button("Refresh", (s, e) => RefreshMods())));
            AddTo(page, c);
            c.Note("Mods are the responsibility of their authors. Close the game before switching mods on or off.");
            var m = new Card("This launch only") { Badge = "launch" };
            chkNoMods = T.Check("");
            m.Row("Disable all mods for this launch", chkNoMods, "Starts the game without loading any mod. Nothing is renamed.", "LARP_NO_MODS=1", "On, Off");
            AddTo(page, m);
            Hook(chkNoMods);
        }

        void RefreshMods()
        {
            modsLoading = true;
            foreach (Control c in modsBody.Controls.Cast<Control>().ToList()) { modsBody.Controls.Remove(c); c.Dispose(); }
            modsBody.RowStyles.Clear();
            string dir = P.Bin + "\\mods";
            int n = 0;
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    string fn = f.ToLowerInvariant();
                    if (!(fn.EndsWith(".dll") || fn.EndsWith(".asi") || fn.EndsWith(".addon64") || fn.EndsWith(".dll.off") || fn.EndsWith(".asi.off") || fn.EndsWith(".addon64.off"))) continue;
                    string path = f;
                    string name = Path.GetFileName(f);
                    bool off = name.EndsWith(".off", StringComparison.OrdinalIgnoreCase);
                    string baseName = off ? name.Substring(0, name.Length - 4) : name;
                    var chk = T.Check("");
                    chk.Checked = !off;
                    chk.CheckedChanged += (s, e) =>
                    {
                        if (modsLoading) return;
                        if (GameRunning("turn mods on or off")) { modsLoading = true; chk.Checked = !chk.Checked; modsLoading = false; return; }
                        try
                        {
                            string np = chk.Checked ? path.Substring(0, path.Length - 4) : path + ".off";
                            if (File.Exists(np)) throw new IOException("A file named " + Path.GetFileName(np) + " already exists.");
                            File.Move(path, np);
                            path = np;
                        }
                        catch (Exception ex) { modsLoading = true; chk.Checked = !chk.Checked; modsLoading = false; Msg(ex.Message, "Could not rename"); }
                    };
                    var row = new OptRow(Friendly(baseName), chk, null, "File: " + baseName + "  (" + Mb(new FileInfo(path).Length) + ")" + (off ? " - currently off: " + name : ""), "bin\\mods\\" + name, "On (name.dll), Off (name.dll.off)") { Dock = DockStyle.Fill };
                    modsBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    modsBody.Controls.Add(row, 0, modsBody.RowStyles.Count - 1);
                    n++;
                }
            if (n == 0)
            {
                var l = Theme.Label("No mods found in bin\\mods.", Theme.Body, Theme.Dim);
                modsBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                modsBody.Controls.Add(l, 0, 0);
            }
            modsLoading = false;
        }

        // ---------- Saves ----------
        ThemedList lstBackups, lstSnaps, lstImport;
        readonly List<string> importPaths = new List<string>();
        TextBox txtNonDefault;

        void BuildSaves()
        {
            var page = NewPage("Saves", "Back up, restore and move your progress and graphics settings.");

            var a = new Card("Save backups");
            lstBackups = List(130);
            a.Wide(lstBackups);
            a.Wide(Flow(T.Button("Back up save now", (s, e) => NamedBackup(), true),
                T.Button("Restore selected", (s, e) => RestoreBackup()),
                T.Button("Restore previous save", (s, e) => RestorePrevious()),
                T.Button("Delete selected", (s, e) => DeleteBackup()),
                T.Button("Open save folder", (s, e) => OpenPath(P.Saves)),
                T.Button("Open backups folder", (s, e) => { Directory.CreateDirectory(P.SaveBackups); OpenPath(P.SaveBackups); })));
            a.Note("Before any restore or import the launcher keeps a safety copy named before-... 'Restore previous save' puts the newest safety copy back (undo). Automatic backups before Play and timed backups are on the Settings page.");
            AddTo(page, a);

            var b = new Card("Import save from another runner");
            lstImport = List(130, 190, 170);
            b.Wide(lstImport);
            b.Wide(Flow(T.Button("Import selected", (s, e) => ImportSave(), true), T.Button("Refresh", (s, e) => RefreshSaves())));
            b.Note("Your current save is backed up first, then replaced by all containers of the chosen runner. Only runners found on this PC are listed.");
            AddTo(page, b);

            var c = new Card("Graphics settings snapshots");
            lstSnaps = List(110);
            c.Wide(lstSnaps);
            c.Wide(Flow(T.Button("Save current settings", (s, e) => SaveSnapshot(), true), T.Button("Restore selected", (s, e) => RestoreSnapshot()), T.Button("Open folder", (s, e) => { Directory.CreateDirectory(P.SettingsBackups); OpenPath(P.SettingsBackups); })));
            c.Wide(T.Lbl("Settings that are not 'default' right now:"));
            txtNonDefault = T.Box(true, true, 130);
            c.Wide(txtNonDefault);
            AddTo(page, c);
        }

        // Copies the save into backups\\saves\\<name> (tolerant copy while the game runs).
        string BackupSaves(string name = null, bool quiet = false)
        {
            if (!Directory.Exists(P.Saves)) { if (!quiet) Msg("There is no save yet (data\\7952987A\\saves not found)."); return null; }
            try { return Ops.BackupDirCopy(P.Saves, P.SaveBackups, name ?? Ops.Stamp(), Ops.IsRunning(P)); }
            catch (Exception ex) { Msg(ex.Message, "Backup failed"); return null; }
        }

        void NamedBackup()
        {
            if (Ops.IsRunning(P) && !Confirm("The game is running. A copy taken now might catch the save mid-write. Back up anyway?")) return;
            string n = Prompt("Back up save", "Give the save a name:", Ops.Stamp());
            if (string.IsNullOrEmpty(n)) return;
            foreach (var ch in Path.GetInvalidFileNameChars()) n = n.Replace(ch, '_');
            if (Directory.Exists(P.SaveBackups + "\\" + n)) { Msg("A save with this name already exists."); return; }
            if (BackupSaves(n) != null) RefreshSaves();
        }

        void DeleteBackup()
        {
            if (lstBackups.SelectedItem == null) return;
            string name = (string)lstBackups.SelectedItem;
            if (!Confirm("Delete this local save? This cannot be undone.\n\n" + name)) return;
            try { string d = P.SaveBackups + "\\" + name; foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(d, true); }
            catch (Exception ex) { Msg(ex.Message); }
            RefreshSaves();
        }

        // Undo: puts back the newest safety copy made before a restore or import.
        void RestorePrevious()
        {
            if (GameRunning("restore a save")) return;
            string d = Directory.Exists(P.SaveBackups) ? Directory.GetDirectories(P.SaveBackups).Where(x => Path.GetFileName(x).StartsWith("before-")).OrderByDescending(x => Path.GetFileName(x)).FirstOrDefault() : null;
            if (d == null) { Msg("There is no safety copy yet. One is made automatically before every restore or import."); return; }
            if (!Confirm("Put back the previous save '" + Path.GetFileName(d) + "'?\n\nYour current save is backed up first.")) return;
            try
            {
                if (Directory.Exists(P.Saves) && BackupSaves("before-undo-" + Ops.Stamp()) == null) return;
                Ops.ReplaceDir(d, P.Saves);
                Msg("Restored.");
            }
            catch (Exception ex) { Msg(ex.Message, "Restore failed"); }
            RefreshSaves();
        }

        void RefreshSaves()
        {
            lstBackups.Items.Clear();
            if (Directory.Exists(P.SaveBackups))
                foreach (var d in Directory.GetDirectories(P.SaveBackups).Where(x => !x.EndsWith(".partial")).OrderByDescending(x => Path.GetFileName(x))) lstBackups.Items.Add(Path.GetFileName(d));
            lstSnaps.Items.Clear();
            if (Directory.Exists(P.SettingsBackups))
                foreach (var f in Directory.GetFiles(P.SettingsBackups, "*.ini").OrderByDescending(x => File.GetLastWriteTime(x))) lstSnaps.Items.Add(Path.GetFileNameWithoutExtension(f));
            lstImport.Items.Clear();
            importPaths.Clear();
            string la = Paths.LocalApp(), ad = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string parent = null;
            try { parent = Directory.GetParent(P.Root).FullName; } catch { }
            var src = new List<string[]>();
            foreach (var r in C.OtherRunners) src.Add(new[] { Path.GetFileName(r.TrimEnd('\\')), r.TrimEnd('\\') + "\\data\\7952987A" });
            if (parent != null) src.Add(new[] { "VCRR", parent + @"\VCRR\data\7952987A" });
            src.Add(new[] { "LarpCity Community", la + @"\CNF-Larp-Community\data\7952987A" });
            src.Add(new[] { "vodka", ad + @"\app.skuza.vodka\data\7952987A" });
            src.Add(new[] { "Darner", la + @"\darner\data\7952987A" });
            src.Add(new[] { "larp", la + @"\larp\data\7952987A" });
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in src)
            {
                string sv = s[1] + "\\saves";
                if (!Directory.Exists(sv) || !seen.Add(sv)) continue;
                var n = Ops.NewestFile(sv);
                lstImport.Items.Add(s[0] + "\t" + (n == null ? "(empty)" : n.Value.ToString("yyyy-MM-dd HH:mm")) + "\t" + s[1]);
                importPaths.Add(sv);
            }
            var nd = Ops.NonDefaultSettings(P.Settings);
            txtNonDefault.Text = File.Exists(P.Settings) ? (nd.Count == 0 ? "(everything is at default)" : string.Join("\r\n", nd)) : "settings.ini does not exist yet. Start the game once.";
        }

        void RestoreBackup()
        {
            if (lstBackups.SelectedItem == null) return;
            if (GameRunning("restore a save")) return;
            string name = (string)lstBackups.SelectedItem;
            if (!Confirm("Restore the save backup '" + name + "'?\n\nYour current save is backed up first, then replaced.")) return;
            try
            {
                if (Directory.Exists(P.Saves) && BackupSaves("before-restore-" + Ops.Stamp()) == null) return;
                Ops.ReplaceDir(P.SaveBackups + "\\" + name, P.Saves);
                Msg("Restored.");
            }
            catch (Exception ex) { Msg(ex.Message, "Restore failed"); }
            RefreshSaves();
        }

        void ImportSave()
        {
            int i = lstImport.SelectedIndex;
            if (i < 0 || i >= importPaths.Count) return;
            if (GameRunning("import a save")) return;
            var parts = ((string)lstImport.Items[i]).Split('\t');
            if (!Confirm("Import the save from " + parts[0] + " (newest file " + parts[1] + ")?\n\nYour current save is backed up first, then replaced with all containers from that runner.")) return;
            try
            {
                if (Directory.Exists(P.Saves) && BackupSaves("before-import-" + Ops.Stamp()) == null) return;
                Directory.CreateDirectory(P.Profile);
                Ops.ReplaceDir(importPaths[i], P.Saves);
                Msg("Imported.");
            }
            catch (Exception ex) { Msg(ex.Message, "Import failed"); }
            RefreshSaves();
        }

        void SaveSnapshot()
        {
            if (!File.Exists(P.Settings)) { Msg("Start the game once to create settings."); return; }
            string n = Prompt("Save settings snapshot", "Name for this snapshot:", Ops.Stamp());
            if (string.IsNullOrEmpty(n)) return;
            foreach (var ch in Path.GetInvalidFileNameChars()) n = n.Replace(ch, '_');
            try
            {
                Directory.CreateDirectory(P.SettingsBackups);
                File.Copy(P.Settings, P.SettingsBackups + "\\" + n + ".ini", true);
            }
            catch (Exception ex) { Msg(ex.Message); }
            RefreshSaves();
        }

        void RestoreSnapshot()
        {
            if (lstSnaps.SelectedItem == null) return;
            if (GameRunning("restore settings")) return;
            string n = (string)lstSnaps.SelectedItem;
            if (!Confirm("Replace the current graphics settings with snapshot '" + n + "'?")) return;
            try
            {
                if (File.Exists(P.Settings) && !IniFile.BackedUp)
                {
                    Directory.CreateDirectory(P.SettingsBackups);
                    File.Copy(P.Settings, P.SettingsBackups + "\\auto-before-launcher-" + Ops.Stamp() + ".ini", false);
                    IniFile.BackedUp = true;
                }
                File.Copy(P.SettingsBackups + "\\" + n + ".ini", P.Settings, true);
            }
            catch (Exception ex) { Msg(ex.Message); }
            RefreshSaves();
        }

        // ---------- Diagnostics ----------
        TextBox txtSummary, txtLog;
        EditCombo logFilter;
        Label lblSizes;

        void BuildDiagnostics()
        {
            var page = NewPage("Diagnostics", "What happened in the last run, the live log, and the compiled cache.");
            var r = new Card("Last run summary");
            txtSummary = T.Box(true, true, 260);
            r.Wide(Flow(T.Button("Refresh summary", (s, e) => RefreshSummary(), true), T.Button("Open play.log", (s, e) => OpenPath(P.Logs + "\\play.log")), T.Button("Logs folder", (s, e) => OpenPath(P.Logs))));
            r.Wide(txtSummary);
            r.Note("Shows the last lines of play.log, how many ERROR, WARN and panic lines it has, and plain-words notes about texture memory and multi frame generation.");
            AddTo(page, r);

            var lg = new Card("Live log");
            logFilter = new EditCombo { Width = Theme.S(240) };
            logFilter.TextChanged += (s, e) => RefreshLog();
            var fl = T.Lbl("Filter:"); fl.Margin = new Padding(12, 10, 6, 0);
            lg.Wide(Flow(T.Button("Refresh", (s, e) => RefreshLog()), fl, logFilter));
            txtLog = T.Box(true, true, 320);
            lg.Wide(txtLog);
            lg.Note("Last lines of logs\\play.log with colour codes removed. Refreshes every second while the game runs. Try a filter such as warn or error.");
            AddTo(page, lg);

            var m = new Card("Compiled cache");
            m.Note("Shaders and pipelines compiled on this PC: " + P.Cache);
            lblSizes = Theme.Label("", Theme.Small, Theme.Dim);
            m.Wide(lblSizes);
            m.Wide(Flow(T.Button("Open cache folder", (s, e) => OpenPath(P.Cache)), T.Button("Check sizes", (s, e) => ShowSizes()), T.Button("Clear shader/pipeline cache...", (s, e) => ClearCache())));
            m.Note("Only needed if the game misbehaves after an update. The next start recompiles and is slow.");
            AddTo(page, m);
        }

        void RefreshLog()
        {
            try
            {
                string f = P.Logs + "\\play.log";
                if (!File.Exists(f)) { txtLog.Text = "No play.log yet."; return; }
                var lines = new List<string>();
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                {
                    string l; string flt = logFilter.Text.Trim();
                    while ((l = sr.ReadLine()) != null)
                    {
                        l = System.Text.RegularExpressions.Regex.Replace(l, "\u001B\\[[0-9;?]*[ -/]*[@-~]", "");
                        if (flt.Length == 0 || l.IndexOf(flt, StringComparison.OrdinalIgnoreCase) >= 0) { lines.Add(l); if (lines.Count > 400) lines.RemoveAt(0); }
                    }
                }
                txtLog.Text = string.Join("\r\n", lines);
                txtLog.SelectionStart = txtLog.TextLength; txtLog.ScrollToCaret();
            }
            catch (Exception ex) { txtLog.Text = ex.Message; }
        }

        // ---------- Game & Paths ----------
        TextBox txtChecklist;

        void BuildInstall()
        {
            var page = NewPage("Game & Paths", "Game folder, setup check, folders and build info.");

            var chk = new Card("Setup check");
            txtChecklist = T.Box(true, true, 150);
            chk.Wide(txtChecklist);
            chk.Wide(Flow(T.Button("Check again", (s, e) => RefreshChecklist(), true), T.Button("Choose game folder", (s, e) => BrowseGame())));
            AddTo(page, chk);

            var o = new Card("Folders");
            o.Wide(Flow(
                T.Button("Data folder", (s, e) => OpenPath(P.Data)),
                T.Button("Game folder", (s, e) => OpenPath(P.ReadGameDir())),
                T.Button("Mods folder", (s, e) => OpenPath(P.Bin + "\\mods")),
                T.Button("Logs folder", (s, e) => OpenPath(P.Logs)),
                T.Button("Cache folder", (s, e) => OpenPath(P.Cache)),
                T.Button("Release page", (s, e) => OpenPath("https://github.com/codyrainy-bit/LarpCeption/releases"))));
            AddTo(page, o);

            var sc = new Card("Shortcut");
            sc.Wide(Flow(T.Button("Create desktop shortcut", (s, e) => CreateShortcut())));
            sc.Note("Puts a shortcut to this launcher on your desktop. It does not start the game.");
            AddTo(page, sc);

            var b = new Card("Build info");
            var tb = T.Box(true, true, 120);
            string bf = P.Root + "\\BUILD.txt";
            tb.Text = File.Exists(bf) ? File.ReadAllText(bf).Replace("\r\n", "\n").Replace("\n", "\r\n") : "BUILD.txt not found.";
            b.Wide(tb);
            AddTo(page, b);
        }

        // ---------- Settings (launcher only) ----------
        void BuildSettings()
        {
            var page = NewPage("Settings", "Options of this launcher. They never change the game files.");
            var c1 = new Card("Launcher") { Badge = "launch" };
            chkMin = T.Check(""); chkMax = T.Check("");
            c1.Row("Minimize while playing", chkMin, "The launcher goes to the taskbar when the game starts. The game keeps running if you close the launcher.", "launcher-config.json", "On, Off");
            c1.Row("Start maximized", chkMax, "Opens the launcher window maximized.", "launcher-config.json", "On, Off");
            AddTo(page, c1);

            var c2 = new Card("Automatic save backups") { Badge = "launch" };
            chkAutoBk = T.Check(""); chkTimed = T.Check("");
            numTimed = T.Num(1, 1440, 30); numKeep = T.Num(1, 200, 20);
            c2.Row("Back up my save before every Play", chkAutoBk, "Copies your save into backups\\saves just before the game starts.", "launcher-config.json", "On, Off");
            c2.Row("Back up while the launcher is open", chkTimed, "Copies the save folder every few minutes while this launcher is open. It only copies, so it is safe while the game runs.", "launcher-config.json", "On, Off");
            c2.Row("Minutes between backups", numTimed, "How often the timed backup runs.", "launcher-config.json", "1 to 1440");
            c2.Row("Automatic backups to keep", numKeep, "Only backups named auto-... are removed, oldest first, beyond this number. Your own named backups are never removed.", "launcher-config.json", "1 to 200");
            AddTo(page, c2);

            var c3 = new Card("Other runner folders");
            txtRunners = T.Box(true, false, 80);
            c3.Wide(txtRunners);
            c3.Note("One folder per line. Each is a runner folder that contains data\\7952987A, offered on the Saves page when it exists.");
            AddTo(page, c3);

            var c4 = new Card("Reset");
            c4.Wide(Flow(T.Button("Reset launcher settings...", (s, e) => ResetSettings())));
            c4.Note("Puts every launcher option back to the defaults and keeps the game folder. Saves, settings.ini and mods are not touched.");
            AddTo(page, c4);
            foreach (var c in new Control[] { chkMin, chkMax, chkAutoBk, chkTimed, numTimed, numKeep, txtRunners }) Hook(c);
        }

        void ResetSettings()
        {
            if (!Confirm("Reset all launcher options to their defaults?\n\nThe game folder is kept. Saves, settings.ini and mods are not touched.")) return;
            C = new Cfg();
            ApplyUi();
            SaveCfg();
            Msg("Launcher settings were reset.");
        }

        string WhatsNew()
        {
            try
            {
                string f = P.Root + "\\README.txt";
                if (!File.Exists(f)) return "README.txt not found.";
                var lines = File.ReadAllLines(f);
                int start = Array.FindIndex(lines, l => l.IndexOf("What's New", StringComparison.OrdinalIgnoreCase) >= 0);
                if (start < 0) return "No 'What's New' section in README.txt.";
                var sb = new StringBuilder();
                for (int i = start; i < lines.Length; i++)
                {
                    if (i > start + 2 && i + 1 < lines.Length && lines[i + 1].Length > 3 && lines[i + 1].All(ch => ch == '-')) break;
                    sb.AppendLine(lines[i]);
                }
                return sb.ToString().TrimEnd();
            }
            catch (Exception ex) { return ex.Message; }
        }

        static long DirSize(string d)
        {
            long n = 0;
            try { foreach (var f in new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories)) n += f.Length; } catch { }
            return n;
        }
        static string Mb(long b) { return (b / 1048576.0).ToString("0.0") + " MB"; }
        void ShowSizes()
        {
            lblSizes.Text = "Cache: " + (Directory.Exists(P.Cache) ? Mb(DirSize(P.Cache)) : "not created yet") + "     Backups: " + (Directory.Exists(P.Root + "\\backups") ? Mb(DirSize(P.Root + "\\backups")) : "none");
        }

        void RefreshChecklist()
        {
            var sb = new StringBuilder();
            Action<string, bool, string> line = (what, ok, fix) => sb.AppendLine((ok ? "OK       " : "MISSING  ") + what + (ok || fix == null ? "" : "   -> " + fix));
            line("Game folder (game_scarlett_master.exe)", GameDirOk(), "use Choose game folder");
            line("bin\\larp.exe", File.Exists(P.LarpExe), "re-extract the LarpCeption zip");
            line("bin\\dlss, bin\\streamline, bin\\shader-replace", Directory.Exists(P.Bin + "\\dlss") && Directory.Exists(P.Bin + "\\streamline") && Directory.Exists(P.Bin + "\\shader-replace"), "re-extract the LarpCeption zip");
            line("settings.ini (made by the first game start)", File.Exists(P.Settings), "start the game once");
            line("mfg\\MFGUnlocker.dll (only for older RTX cards)", File.Exists(P.MfgDefaultDll), null);
            string gpu = DetectGpu();
            sb.AppendLine("INFO     Graphics card: " + (gpu.Length == 0 ? "not detected" : gpu) + "   Memory: " + (Ops.DetectVramMb() > 0 ? Ops.DetectVramMb() + " MB" : "unknown"));
            txtChecklist.Text = sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        void CreateShortcut()
        {
            try
            {
                string desk = TestKnobs.ShortcutDir ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnk = Path.Combine(desk, "LarpCeption Launcher.lnk");
                string exe = Environment.ProcessPath;
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic l = sh.CreateShortcut(lnk);
                l.TargetPath = exe; l.WorkingDirectory = P.Root; l.Description = "LarpCeption Launcher";
                l.Save();
                Msg("Shortcut created on your desktop.");
            }
            catch (Exception ex) { Msg("Could not create the shortcut:\n" + ex.Message); }
        }

        void RefreshSummary()
        {
            try { txtSummary.Text = Ops.RunSummary(P.Logs + "\\play.log").Replace("\r\n", "\n").Replace("\n", "\r\n"); }
            catch (Exception ex) { txtSummary.Text = ex.Message; }
            txtSummary.SelectionStart = txtSummary.TextLength;
            txtSummary.ScrollToCaret();
        }

        void ClearCache()
        {
            if (GameRunning("clear the cache")) return;
            if (!P.CacheSafe()) { Msg("The cache folder could not be identified safely (expected <LocalAppData>\\larp\\cache), so nothing was deleted.", "Cache not cleared"); return; }
            if (!Confirm("This deletes everything in:\n" + P.Cache + "\n\nThe next start has to recompile all shaders and pipelines. The first minutes of play will stutter badly and the start takes much longer.\n\nThis cache is shared with any other larp-based install that uses %LOCALAPPDATA%\\larp\\cache.\n\nContinue?", "Clear shader/pipeline cache")) return;
            try
            {
                if (!Directory.Exists(P.Cache)) { Msg("The cache folder does not exist."); return; }
                foreach (var f in Directory.GetFiles(P.Cache)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
                foreach (var d in Directory.GetDirectories(P.Cache)) Directory.Delete(d, true);
                Msg("Cache cleared.");
            }
            catch (Exception ex) { Msg(ex.Message, "Could not clear everything"); }
        }
    }
}
