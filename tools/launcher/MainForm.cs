using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LarpLauncher
{
    public class Opt
    {
        public string Text, Value;
        public Opt(string t, string v) { Text = t; Value = v; }
        public Opt(string v) { Text = v; Value = v; }
        public override string ToString() { return Text; }
    }

    // Title text with the pink-to-sunset gradient used by the Nerr header.
    public class GradTitle : Control
    {
        public GradTitle(string text)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Text = text; Font = Theme.Head;
            Size = TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            Width += Theme.S(8);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Behind(Parent));
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), Theme.Accent, Theme.Sunset, 0f))
                e.Graphics.DrawString(Text, Font, b, 0, 0, StringFormat.GenericTypographic);
        }
    }

    // Bottom status strip: coloured square plus text.
    public class StatusBar : Control
    {
        Color dot = Theme.Ready;
        public StatusBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Font = Theme.Small; Height = Theme.S(32); Dock = DockStyle.Bottom;
        }
        public void Set(string text, Color c) { if (Text == text && dot == c) return; Text = text; dot = c; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Surface);
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, 0, 0, Width, 0);
            int d = Theme.S(10);
            g.FillRectangle(new SolidBrush(dot), Theme.S(18), (Height - d) / 2, d, d);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.S(38), 0, Width - Theme.S(48), Height), Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    public partial class MainForm : Form
    {
        public const string Credit = "Design inspired by the Nerr launcher - not tupacfan's own design.";

        readonly Paths P;
        Cfg C;
        bool loading;
        Panel pages;
        readonly List<Panel> pageList = new List<Panel>();
        SideNav nav;
        Pill pill;
        HelpPane help;
        StatusBar status;
        static readonly string[] PageNames = { "Play", "Display", "Graphics", "Engine", "Mods", "Saves", "Diagnostics", "Game & Paths", "Settings" };
        static readonly string[] PageGroups = { "Launch", "Settings", null, null, "Launcher", null, null, null, null };
        static int PageIdx(string n) { return Array.IndexOf(PageNames, n); }
        int curPage;
        Timer timer;
        int tick;
        string lastSave = "none yet";
        bool wasRunning;
        bool firstRunChecked;

        // Header / Play
        RoundButton btnS, btnX, btnPlay;
        Label lblGame, lblGpu;
        ThemedCombo cbReflex2, cbDisplay, cbVsync, cbUpscaler, cbScale, cbPreset, cbSharp, cbReflex, cbBackend, cbGen, cbMfg;
        Segmented segFg;
        Label lblFgDefault, lblFsr, lblGpuRec; Label btnFgReset;
        Label lblFgNow;
        EditCombo cbRes, cbFps, cbBudget, txtMfgDll;
        ThemedCheck chkSkip, chkMin, chkTimed, chkMax;
        ThemedNum numTimed, numKeep;
        TextBox txtRunners, txtArgs;
        RoundButton btnRec;
        Label lblLast, lblTime, lblExtraErr;
        DateTime runStart; bool wasRun2; DateTime lastTimed = DateTime.Now;
        Label lblFgNote, lblFps, lblMfg;
        RoundButton btnMfgOn;
        Control mfgBox;
        // Engine
        ThemedCheck chkSharpTex, chkShadowOv, chkRecPrio, chkDiag, chkMeasure, chkOverlay, chkHdr, chkTearing, chkAutoBk;
        ThemedNum numShadow, numWorkers, numBuffers;
        TextBox txtExtra;

        static readonly Opt[] Upscalers = { new Opt("DLSS", "dlss"), new Opt("FSR", "fsr"), new Opt("XeSS", "xess"), new Opt("Off", "off") };
        static readonly Opt[] Scales = { new Opt("Native", "native"), new Opt("Ultra quality", "ultra quality"), new Opt("Quality", "quality"), new Opt("Balanced", "balanced"), new Opt("Performance", "performance"), new Opt("Ultra performance", "ultra performance") };
        static readonly Opt[] Reflexes = { new Opt("On", "on"), new Opt("Off", "off"), new Opt("Boost", "boost") };
        static readonly Opt[] Sharps = { new Opt("Default", "default"), new Opt("Off", "off"), new Opt("0.1"), new Opt("0.2"), new Opt("0.3"), new Opt("0.4"), new Opt("0.5"), new Opt("0.6"), new Opt("0.7"), new Opt("0.8"), new Opt("0.9"), new Opt("1") };
        static readonly Opt[] Backends = { new Opt("Streamline (recommended)", "streamline"), new Opt("Game default (not set)", "default") };
        static readonly Opt[] FgModes = { new Opt("Game default", "default"), new Opt("Off", "off"), new Opt("2x", "2x"), new Opt("3x", "3x"), new Opt("4x", "4x"), new Opt("5x", "5x"), new Opt("6x", "6x") };
        static readonly Opt[] Reflex2s = { new Opt("Game default", "default"), new Opt("Off", "off"), new Opt("On", "on") };
        Label lblR2; RoundButton btnR2Bin, btnR2Skodar; Control r2Box;
        static readonly Opt[] Vsyncs = { new Opt("Default", "default"), new Opt("On", "on"), new Opt("Off", "off") };
        static readonly Opt[] Presets = { new Opt("Default (build's choice)", "default"), new Opt("E - classic and steady (Series S start file)", "E"), new Opt("J - sharp, may ghost a little", "J"), new Opt("K - balanced and sharp (Series X start file)", "K"), new Opt("L - newer model", "L"), new Opt("M - newest model, the usual build default", "M") };
        static readonly string[] IniFps = { "30", "40", "60", "120", "240", "unlimited" };
        static readonly Opt[] FgGens = { new Opt("Default", "default"), new Opt("dlss"), new Opt("fsr"), new Opt("mvfg"), new Opt("ditto"), new Opt("skodar") };
        static readonly Opt[] MfgModes = { new Opt("Off", "off"), new Opt("Built-in (RTX 40/50)", "builtin"), new Opt("Unlocker DLL (RTX 20/30/40)", "dll") };

        public MainForm(Paths paths)
        {
            P = paths;
            C = Cfg.Load(P.ConfigFile);
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Body;
            Text = "LarpCeption Launcher";
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            ClientSize = new Size(Theme.S(1280), Theme.S(860));
            MinimumSize = new Size(Theme.S(980), Theme.S(640));
            StartPosition = FormStartPosition.CenterScreen;

            // centre (pages), then right help, left nav, status, game bar, header (later = docked first)
            pages = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back };
            Controls.Add(pages);

            help = new HelpPane { Dock = DockStyle.Fill };
            Card.Help = help;
            var helpHost = new Panel { Dock = DockStyle.Right, Width = Theme.S(340), BackColor = Theme.Back, Padding = new Padding(0, Theme.S(6), Theme.S(16), Theme.S(12)) };
            helpHost.Controls.Add(help);
            Controls.Add(helpHost);

            nav = new SideNav(PageNames, PageGroups) { Dock = DockStyle.Fill };
            nav.Picked += ShowPage;
            var side = new Panel { Dock = DockStyle.Left, Width = Theme.S(230), BackColor = Theme.Back, Padding = new Padding(Theme.S(14), Theme.S(8), Theme.S(8), Theme.S(8)) };
            side.Controls.Add(nav);
            Controls.Add(side);

            status = new StatusBar();
            Controls.Add(status);

            // GAME bar
            var gameHost = new Panel { Dock = DockStyle.Top, Height = Theme.S(60), BackColor = Theme.Back, Padding = new Padding(Theme.S(16), Theme.S(4), Theme.S(16), Theme.S(10)) };
            var gbar = new Surface { Dock = DockStyle.Fill, Padding = new Padding(Theme.S(18), Theme.S(5), Theme.S(8), Theme.S(5)) };
            var browse = T.Button("Browse", (s, e) => BrowseGame());
            browse.AutoSize = false; browse.Dock = DockStyle.Right; browse.Width = Theme.S(110); browse.Margin = new Padding(0);
            var gcap = Theme.Label("GAME", Theme.Caption, Theme.Accent2);
            gcap.AutoSize = false; gcap.Dock = DockStyle.Left; gcap.Width = Theme.S(70); gcap.TextAlign = ContentAlignment.MiddleLeft;
            lblGame = Theme.Label("", Theme.Body, Theme.Text);
            lblGame.AutoSize = false; lblGame.Dock = DockStyle.Fill; lblGame.TextAlign = ContentAlignment.MiddleLeft; lblGame.AutoEllipsis = true;
            gbar.Controls.Add(lblGame); gbar.Controls.Add(gcap); gbar.Controls.Add(browse);
            gameHost.Controls.Add(gbar);
            Controls.Add(gameHost);

            // Header
            var header = new Panel { Dock = DockStyle.Top, Height = Theme.S(88), BackColor = Theme.Back };
            var title = new GradTitle("LarpCeption") { Location = new Point(Theme.S(20), Theme.S(10)) };
            var tag = Theme.Label(BuildTag(), Theme.Subtitle, Theme.Accent2);
            tag.Location = new Point(Theme.S(20) + title.Width + Theme.S(8), Theme.S(36));
            var sub = Theme.Label(Credit, Theme.Small, Theme.Faint);
            sub.Location = new Point(Theme.S(23), Theme.S(60));
            pill = new Pill("Ready", Theme.Ready) { Size = new Size(Theme.S(150), Theme.S(26)) };
            var showCmd = T.Button("Show command", (s, e) => ShowCommand());
            btnPlay = T.Button("PLAY", (s, e) => Play(), true);
            btnPlay.PlayMark = true;
            btnPlay.MinimumSize = new Size(Theme.S(150), Theme.S(44));
            header.Controls.Add(pill); header.Controls.Add(showCmd); header.Controls.Add(btnPlay);
            header.Controls.Add(title); header.Controls.Add(tag); header.Controls.Add(sub);
            Action place = () =>
            {
                int x = header.ClientSize.Width - Theme.S(16);
                x -= btnPlay.Width; btnPlay.Location = new Point(x, Theme.S(20));
                x -= Theme.S(10) + showCmd.Width; showCmd.Location = new Point(x, Theme.S(23));
                x -= Theme.S(14) + pill.Width; pill.Location = new Point(x, Theme.S(30));
            };
            header.Resize += (s, e) => place();
            btnPlay.SizeChanged += (s, e) => place();
            Controls.Add(header);

            BuildPlay();
            BuildDisplay();
            BuildGraphics();
            BuildEngine();
            BuildMods();
            BuildSaves();
            BuildDiagnostics();
            BuildInstall();
            BuildSettings();

            help.Set("Settings help", new[] { null, "Point at any option to see what it does, where it is saved and which values it takes." });
            ApplyUi();
            int sp = Program.StartPage >= 0 && Program.StartPage < pageList.Count ? Program.StartPage : 0;
            nav.Selected = sp;
            timer = new Timer { Interval = 1000 };
            timer.Tick += (s, e) => OnTick();
            timer.Start();
            Activated += (s, e) => { ReadFg(); if (curPage == PageIdx("Graphics")) RefreshGraphics(false); if (curPage == PageIdx("Mods")) RefreshMods(); };
            OnTick();
            Shown += (s, e) =>
            {
                if (C.StartMaximized) WindowState = FormWindowState.Maximized;
                foreach (var a in Program.Acts)
                {
                    if (a == "mode-x") ApplyProfile("x"); else if (a == "mode-s") ApplyProfile("s");
                    else if (a.StartsWith("scale=")) { Sel(cbScale, a.Substring(6)); }
                    else if (a == "recommended") ApplyRecommended();
                    else if (a == "show-fg") { Control cc = cbMfg; while (cc != null && !(cc is ScrollableControl && ((ScrollableControl)cc).AutoScroll)) cc = cc.Parent; if (cc != null) ((ScrollableControl)cc).ScrollControlIntoView(lblGpu); }
                }
                if (Cfg.LoadNote != null) Msg(Cfg.LoadNote, "Settings file problem");
                FirstRun();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkFrame(Handle);
        }

        string BuildTag()
        {
            try
            {
                string f = P.Root + "\\BUILD.txt";
                if (File.Exists(f))
                    foreach (var l in File.ReadAllLines(f))
                        if (l.StartsWith("Tag:")) return l.Substring(4).Trim();
            }
            catch { }
            return "";
        }

        // ---------- page plumbing ----------
        TableLayoutPanel NewPage(string title, string subtitle)
        {
            var pg = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Back, Padding = new Padding(Theme.S(16), Theme.S(4), Theme.S(8), Theme.S(12)), Visible = false };
            pg.HandleCreated += (s, e) => Theme.DarkScroll(pg);
            var stack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, BackColor = Theme.Back };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var h = Theme.Label(title, Theme.Title, Theme.Accent2);
            h.Margin = new Padding(0, Theme.S(8), 0, 0);
            var sl = Theme.Label(subtitle, Theme.Body, Theme.Dim);
            sl.Margin = new Padding(0, 0, 0, Theme.S(4));
            AddTo(stack, h); AddTo(stack, sl);
            pg.Controls.Add(stack);
            pages.Controls.Add(pg);
            pageList.Add(pg);
            return stack;
        }
        static void AddTo(TableLayoutPanel t, Control c)
        {
            c.Dock = DockStyle.Fill;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(c, 0, t.RowStyles.Count - 1);
        }
        static void AddRow(TableLayoutPanel t, Control c) { AddTo(t, c); }
        void ShowPage(int i)
        {
            curPage = i;
            for (int k = 0; k < pageList.Count; k++) pageList[k].Visible = k == i;
            if (i == PageIdx("Graphics")) RefreshGraphics(false);
            if (i == PageIdx("Mods")) RefreshMods();
            if (i == PageIdx("Saves")) RefreshSaves();
            if (i == PageIdx("Diagnostics")) RefreshSummary();
            if (i == PageIdx("Game & Paths")) RefreshChecklist();
        }

        static void Sel(ComboBox c, string v)
        {
            foreach (var o in c.Items)
            {
                var op = o as Opt;
                if ((op != null && op.Value == v) || (op == null && (string)o == v)) { c.SelectedItem = o; return; }
            }
            if (c.Items.Count > 0 && c.Items[0] is Opt) { var n = new Opt(v); c.Items.Add(n); c.SelectedItem = n; }
        }
        static string Val(ComboBox c)
        {
            var o = c.SelectedItem as Opt;
            return o != null ? o.Value : (c.SelectedItem as string ?? c.Text);
        }
        ThemedCombo OptCombo(Opt[] items, int width = 220)
        {
            var c = new ThemedCombo { Width = Theme.S(Math.Max(width, 260)) };
            c.Items.AddRange(items);
            return c;
        }
        void Hook(Control c)
        {
            if (c is ComboBox) ((ComboBox)c).SelectedIndexChanged += (s, e) => UiChanged();
            else if (c is EditCombo) c.TextChanged += (s, e) => UiChanged();
            else if (c is CheckBox) ((CheckBox)c).CheckedChanged += (s, e) => UiChanged();
            else if (c is ThemedNum) ((ThemedNum)c).ValueChanged += (s, e) => UiChanged();
            else c.TextChanged += (s, e) => UiChanged();
        }
        void UiChanged()
        {
            if (loading) return;
            ReadUi();
            SaveCfg();
        }
        void SaveCfg()
        {
            try { C.Save(P.ConfigFile); } catch (Exception ex) { status.Set("Could not save launcher-config.json: " + ex.Message, Theme.Error); }
        }

        // ---------- GPU name (display adapters from the registry, skipping virtual ones) ----------
        public static string DetectGpu()
        {
            var names = new List<string>();
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                            using (var s = k.OpenSubKey(n))
                            {
                                var d = s == null ? null : s.GetValue("DriverDesc") as string;
                                if (string.IsNullOrEmpty(d)) continue;
                                string l = d.ToLowerInvariant();
                                if (l.Contains("virtual") || l.Contains("parsec") || l.Contains("basic") || l.Contains("remote") || l.Contains("indirect")) continue;
                                if (!names.Contains(d)) names.Add(d);
                            }
                }
            }
            catch { }
            return string.Join(", ", names);
        }

        // ---------- Play ----------
        void BuildPlay()
        {
            var page = NewPage("Play", "Pick a console, check the picture settings, press PLAY.");

            var mode = new Card("Mode");
            var row = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, Theme.S(6)), BackColor = Theme.Back };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            btnS = ModeButton("Series S", "s");
            btnX = ModeButton("Series X", "x");
            row.Controls.Add(btnS, 0, 0);
            row.Controls.Add(btnX, 1, 0);
            mode.Wide(row);
            btnRec = T.Button("", (s, e) => ApplyRecommended());
            btnRec.Margin = new Padding(0, Theme.S(4), 0, Theme.S(4));
            mode.Wide(Flow(btnRec));
            mode.Note("Which console the game runs as. Series X uses the higher-detail console profile.");
            AddTo(page, mode);

            var dlss = new Card("Upscaling (DLSS)") { Badge = "launch" };
            cbUpscaler = OptCombo(Upscalers);
            cbScale = OptCombo(Scales);
            cbPreset = OptCombo(Presets, 380);
            cbSharp = OptCombo(Sharps);
            cbReflex = OptCombo(Reflexes);
            dlss.Row("Upscaler", cbUpscaler, "What makes the picture sharp from a smaller render size.", "LARP_UPSCALER", "DLSS, FSR, XeSS, Off");
            dlss.Row("Quality mode", cbScale, "Higher quality looks better, performance runs faster.", "LARP_UPSCALER_SCALE", "Native, Ultra quality, Quality, Balanced, Performance, Ultra performance");
            dlss.Row("DLSS preset", cbPreset, "Which DLSS model look to ask for. Default lets the build decide.", "LARP_DLSS_PRESET", "E, J, K, L, M or Default");
            dlss.Row("Sharpening", cbSharp, "Default leaves it to the game.", "LARP_SHARPENING (not set when Default)", "Default, Off, 0.1 to 1");
            dlss.Row("Reflex", cbReflex, "Lower input delay on NVIDIA cards.", "LARP_REFLEX", "On, Off, Boost");
            dlss.Badge = "game";
            cbReflex2 = OptCombo(Reflex2s);
            dlss.Row("Reflex 2 (Frame Warp)", cbReflex2, "Reflex 2 Frame Warp. Needs Skodar as the frame generator and sl.latewarp.dll in the reflex2 folder beside larp.exe (Streamline 2.12). Off, or without them, Reflex stays as the row above.", "settings.ini [picture] reflex2 (not an environment variable)", "Game default, Off, On");
            dlss.Badge = "launch";
            lblR2 = Theme.Label("", Theme.Small, Theme.Warning);
            lblR2.MaximumSize = new Size(Theme.S(520), 0);
            btnR2Bin = T.Button("Open bin folder", (s, e) => OpenPath(P.Bin));
            btnR2Skodar = T.Button("Switch to Skodar", (s, e) => { Sel(cbGen, "skodar"); });
            var rb = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Theme.Back };
            rb.Controls.Add(lblR2); rb.Controls.Add(btnR2Bin); rb.Controls.Add(btnR2Skodar);
            r2Box = rb;
            dlss.Wide(rb);
            AddTo(page, dlss);

            var fg = new Card("Frame generation and frame rate") { Badge = "game" };
            segFg = new Segmented("Off", "2x", "3x", "4x", "5x", "6x") { Width = Theme.S(330) };
            fg.Row("Frame generation", segFg, "How many frames the game makes per real frame. 2x inserts one extra frame; 3x to 6x insert several and need an RTX 40/50 card (or the unlocker under Older RTX cards). Saved in the game's own settings.ini.", "settings.ini [untested] frame_generation", "off, 2x, 3x, 4x, 5x, 6x (default = game's own value)");
            lblFgDefault = Theme.Label("Game default", Theme.Small, Theme.Dim);
            btnFgReset = Theme.Label("Reset to game default", Theme.Small, Theme.Accent2); btnFgReset.Font = new Font(Theme.Small, FontStyle.Underline); btnFgReset.Cursor = Cursors.Hand; btnFgReset.Click += (s, e) => { if (btnFgReset.Enabled) ResetFgDefault(); };
            var dr = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Theme.Back };
            dr.Controls.Add(lblFgDefault); dr.Controls.Add(btnFgReset);
            fg.Wide(dr);
            cbGen = OptCombo(FgGens);
            fg.Row("Frame generator", cbGen, "Which technology makes the frames. DLSS or Skodar for 3x and above; FSR only does 2x. Default is fine for 2x.", "settings.ini [untested] frame_generator", "Default, dlss, fsr, mvfg, ditto, skodar");
            lblFsr = Theme.Label("", Theme.Small, Theme.Warning);
            lblFsr.MaximumSize = new Size(Theme.S(520), 0);
            fg.Wide(lblFsr);
            lblFgNow = Theme.Label("", Theme.Body, Theme.Accent2);
            lblFgNow.MaximumSize = new Size(Theme.S(560), 0);
            fg.Wide(lblFgNow);
            lblFgNote = Theme.Label("", Theme.Small, Theme.Dim);
            fg.Wide(lblFgNote);
            fg.Badge = "launch";

            cbFps = T.Edit(new[] { "unlimited", "30", "40", "60", "90", "120", "144", "165", "240" });
            fg.Row("Frame-rate cap", cbFps, "Pick one or type your own number.", "LARP_FRAME_RATE", "unlimited, 30, 40, 60, 90, 120, 144, 165, 240 or your own number");
            lblFps = Theme.Label("", Theme.Small, Theme.Dim);
            lblFps.MaximumSize = new Size(Theme.S(520), 0);
            fg.Wide(lblFps);
            AddTo(page, fg);

            var older = new Card("Older RTX cards") { Badge = "launch" };
            older.Wide(Theme.Label("RTX 40/50 cards can use 3x-6x out of the box. On RTX 20/30 cards frame generation needs the unlocker.", Theme.Small, Theme.Dim));
            cbMfg = OptCombo(MfgModes);
            older.Row("Unlocker", cbMfg,
                "Off: nothing. Built-in: LARP_MFG_UNLOCKER=1. Unlocker DLL: loads mfg\\MFGUnlocker.dll (needs DLSS as frame generator; Backspace opens the unlocker's menu in game).",
                "Built-in: LARP_MFG_UNLOCKER=1.  Unlocker DLL: LARP_MFG_UNLOCKER_DLL=<launcher folder>\\mfg\\MFGUnlocker.dll",
                "Off (nothing set), Built-in, Unlocker DLL");
            lblGpu = Theme.Label("", Theme.Small, Theme.Dim);
            string gpu = DetectGpu();
            lblGpu.Text = gpu.Length == 0 ? "Graphics card: not detected" : "Graphics card: " + gpu;
            lblGpu.MaximumSize = new Size(Theme.S(560), 0);
            older.Wide(lblGpu);
            lblGpuRec = Theme.Label("", Theme.Small, Theme.Accent2);
            lblGpuRec.MaximumSize = new Size(Theme.S(560), 0);
            string cls = GpuClass(gpu);
            lblGpuRec.Text = cls == "new" ? "Your card does not need this." : cls == "old" ? "Recommended: Unlocker DLL." : "";
            lblGpuRec.Visible = lblGpuRec.Text.Length > 0;
            older.Wide(lblGpuRec);
            lblMfg = Theme.Label("", Theme.Small, Theme.Warning);
            lblMfg.MaximumSize = new Size(Theme.S(520), 0);
            btnMfgOn = T.Button("Turn on", (s, e) => { Sel(cbMfg, "dll"); });
            var mb = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Theme.Back, Visible = false };
            mb.Controls.Add(lblMfg); mb.Controls.Add(btnMfgOn);
            mfgBox = mb;
            older.Wide(mb);
            AddTo(page, older);

            var stats = new Card("Your play");
            lblLast = Theme.Label("", Theme.Body, Theme.Text); lblTime = Theme.Label("", Theme.Body, Theme.Text);
            stats.Wide(lblLast); stats.Wide(lblTime);
            AddTo(page, stats);
            var wn = new Card("What's new in this build");
            var tn = T.Box(true, true, 200);
            tn.Text = WhatsNew().Replace("\r\n", "\n").Replace("\n", "\r\n");
            wn.Wide(tn);
            wn.Note("Read from README.txt and BUILD.txt next to the launcher. Nothing is downloaded.");
            AddTo(page, wn);

            foreach (var c in new Control[] { cbFps, cbUpscaler, cbScale, cbPreset, cbSharp, cbReflex, cbMfg }) Hook(c);
            cbFps.TextChanged += (s, e) => FpsHint();
            cbFps.SelectedIndexChanged += (s, e) => FpsHint();
            segFg.SelectedChanged += (s, e) => { SegChanged(); };
            cbGen.SelectedIndexChanged += (s, e) => { FgChanged("frame_generator", cbGen); MfgNote(); Reflex2Note(); };
            cbReflex2.SelectedIndexChanged += (s, e) => { FgChanged("reflex2", cbReflex2); Reflex2Note(); };
            cbMfg.SelectedIndexChanged += (s, e) => MfgChanged();
        }

        // 3-way multi frame generation choice
        void MfgChanged()
        {
            if (!loading && Val(cbMfg) == "dll" && !MfgDllOk())
            {
                loading = true; Sel(cbMfg, "off"); loading = false;
                Msg("mfg\\MFGUnlocker.dll not found.\n\nExpected: " + P.MfgDefaultDll + "\n\nPut the unlocker DLL there, or type your own path under Engine > External MFG unlocker DLL.", "Unlocker DLL missing");
            }
            MfgNote();
        }
        bool MfgDllOk()
        {
            string custom = txtMfgDll == null ? "" : txtMfgDll.Text.Trim();
            return File.Exists(custom.Length > 0 ? custom : P.MfgDefaultDll);
        }
        // frame_generation value from the two segmented controls
        string FgValue() { return segFg.Selected < 0 ? "default" : segFg.Labels[segFg.Selected].ToLowerInvariant(); }
        void SetFgUi(string v)
        {
            segFg.SetSilently(Array.FindIndex(segFg.Labels, l => string.Equals(l, v, StringComparison.OrdinalIgnoreCase)));
            bool def = segFg.Selected < 0;
            lblFgDefault.Visible = def; btnFgReset.Visible = !def;
            UpdateFgEnable();
        }
        void UpdateFgEnable()
        {
            segFg.Enabled = File.Exists(P.Settings) && !Ops.IsRunning(P);
            btnFgReset.Enabled = segFg.Enabled;
        }
        void SegChanged()
        {
            if (fgLoading) return;
            lblFgDefault.Visible = false; btnFgReset.Visible = true;
            if (!WriteIni(new Dictionary<string, string> { { "frame_generation", FgValue() } })) ReadFg();
            MfgNote();
        }
        void ResetFgDefault()
        {
            if (!WriteIni(new Dictionary<string, string> { { "frame_generation", "default" } })) return;
            SetFgUi("default"); MfgNote();
        }
        // "new" = RTX 40/50, "old" = RTX 20/30, "" = unknown
        public static string GpuClass(string gpu)
        {
            var m = System.Text.RegularExpressions.Regex.Match(gpu ?? "", @"RTX\s*(?:A|PRO\s*)?(\d)\d{2,3}", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            return m.Groups[1].Value == "4" || m.Groups[1].Value == "5" ? "new" : (m.Groups[1].Value == "2" || m.Groups[1].Value == "3") ? "old" : "";
        }
        public string R2State = "";
        void Reflex2Note()
        {
            bool file = File.Exists(P.Bin + "\\reflex2\\sl.latewarp.dll");
            bool skodar = Val(cbGen) == "skodar";
            string t; Color c = Theme.Warning; bool bin = false, sw = false;
            if (!file) { t = "Reflex 2 file not found (bin\\reflex2\\sl.latewarp.dll). Until it is added, the game uses normal Reflex."; bin = true; R2State = "missing"; }
            else if (!skodar) { t = "Reflex 2 needs the Skodar frame generator."; sw = true; R2State = "generator"; }
            else { t = "Reflex 2 ready."; c = Theme.Ready; R2State = "ready"; }
            lblR2.Text = t; lblR2.ForeColor = c;
            btnR2Bin.Visible = bin; btnR2Skodar.Visible = sw && cbGen.Enabled;
        }
        void MfgNote()
        {
            string fg = FgValue(), m = Val(cbMfg), gen = Val(cbGen);
            bool high = fg == "3x" || fg == "4x" || fg == "5x" || fg == "6x";
            string t = null; bool offer = false;
            if (high && m == "off" && GpuClass(DetectGpu()) == "old") { t = "This card probably needs the unlocker for 3x and above."; offer = true; }
            if (m == "dll" && !MfgDllOk()) t = "mfg\\MFGUnlocker.dll not found.";
            lblMfg.Text = t ?? "";
            btnMfgOn.Visible = offer;
            mfgBox.Visible = t != null;
            lblFsr.Text = high && gen == "fsr" ? "FSR only does 2x frame generation - pick DLSS or Skodar as the generator for " + fg + "." : "";
            lblFsr.Visible = lblFsr.Text.Length > 0;
            string now;
            if (!File.Exists(P.Settings)) now = "Now: start the game once to create its settings.";
            else if (fg == "default") now = "Now: game default";
            else if (fg == "off") now = "Now: off";
            else now = "Now: frame generation " + fg + (gen != "default" ? " with " + gen.ToUpperInvariant() : "");
            lblFgNow.Text = now;
        }

        void BuildDisplay()
        {
            var page = NewPage("Display", "Picture size, window mode and output.");
            var c0 = new Card("Picture") { Badge = "launch" };
            cbRes = T.Edit(new[] { "1280x720", "1664x936", "1920x1080", "2560x1440", "3440x1440", "3840x2160", "5120x1440" });
            cbDisplay = OptCombo(new[] { new Opt("Borderless window", "borderless"), new Opt("Fullscreen", "fullscreen") });
            cbVsync = OptCombo(Vsyncs, 120);
            c0.Row("Picture size", cbRes, "Pick one or type your own, for example 2048x1152.", "LARP_RESOLUTION", "WIDTHxHEIGHT");
            c0.Row("Window", cbDisplay, "Fullscreen also turns off V-Sync.", "LARP_DISPLAY_MODE (fullscreen also sets LARP_VSYNC=0)", "Borderless window, Fullscreen");
            c0.Row("V-Sync", cbVsync, "Default leaves it to the game.", "LARP_VSYNC", "Default, On, Off");
            AddTo(page, c0);

            var c1 = new Card("Output") { Badge = "launch" };
            chkTearing = T.Check("");
            chkHdr = T.Check("");
            chkOverlay = T.Check("");
            chkSkip = T.Check("");
            c1.Row("Never allow screen tearing", chkTearing, "Safer picture, may add a little delay.", "LARP_NO_TEARING", "On, Off");
            c1.Row("HDR output", chkHdr, "Turn on HDR in Windows first. If it is off the game falls back to normal.", "LARP_HDR", "On, Off");
            c1.Row("Performance overlay", chkOverlay, "Fps and timings on screen.", "LARP_PERF_OVERLAY", "On, Off");
            c1.Row("Skip the intro", chkSkip, "Goes straight to the game instead of the logos.", "LARP_SKIP_INTRO", "On, Off");
            c1.Note("Language, exposure, first-person view and texture detail are on the Graphics page (All settings).");
            AddTo(page, c1);
            foreach (var c in new Control[] { cbRes, cbDisplay, cbVsync, chkTearing, chkHdr, chkOverlay, chkSkip }) Hook(c);
        }

        void FpsHint()
        {
            string t = cbFps.Text.Trim();
            int n;
            if (t.Length == 0 || Array.IndexOf(IniFps, t) >= 0) lblFps.Text = "";
            else if (!int.TryParse(t, out n) || n < 1) lblFps.Text = "Use a whole number, or 'unlimited'.";
            else lblFps.Text = t + " fps (may be ignored by the build - the game's own list is 30, 40, 60, 120, 240, unlimited).";
        }

        RoundButton ModeButton(string text, string which)
        {
            var b = T.Button(text, (s, e) => ApplyProfile(which));
            b.AutoSize = false;
            b.Dock = DockStyle.Fill;
            b.Height = Theme.S(76);
            b.Font = Theme.Strong;
            b.Margin = new Padding(0, Theme.S(4), which == "s" ? Theme.S(10) : 0, Theme.S(4));
            return b;
        }

        // The console buttons only show the chosen console; one is always highlighted.
        void UpdateMode()
        {
            bool x = C.Console == "series-x";
            btnS.Selected = !x; btnX.Selected = x;
            btnRec.Text = "Use recommended settings for " + (x ? "Series X" : "Series S");
        }

        static string ValidateEnv(string text)
        {
            int n = 0;
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                n++;
                var l = raw.Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                int i = l.IndexOf('=');
                if (i <= 0 || l.Substring(0, i).Trim().Any(ch => char.IsWhiteSpace(ch))) return "Line " + n + ": expected NAME=value.";
            }
            return null;
        }

        // Selecting a console changes only the console.
        void ApplyProfile(string w)
        {
            C.Console = w == "x" ? "series-x" : "series-s";
            UpdateMode();
            SaveCfg();
        }

        // Only on click: resolution, quality mode and DLSS preset of that console's start file.
        void ApplyRecommended()
        {
            if (C.Console == "series-x") { C.Resolution = "2560x1440"; C.UpscalerScale = "ultra quality"; C.DlssPreset = "K"; }
            else { C.Resolution = "1920x1080"; C.UpscalerScale = "quality"; C.DlssPreset = "E"; }
            ApplyUi();
            SaveCfg();
        }

        void ApplyUi()
        {
            loading = true;
            cbRes.Text = C.Resolution;
            Sel(cbDisplay, C.DisplayMode);
            cbFps.Text = C.FrameRate;
            Sel(cbUpscaler, C.Upscaler);
            Sel(cbScale, C.UpscalerScale);
            Sel(cbPreset, C.DlssPreset);
            Sel(cbVsync, C.VSync);
            cbBudget.Text = C.CardBudget.ToString();
            chkOverlay.Checked = C.PerfOverlay; chkHdr.Checked = C.Hdr; chkTearing.Checked = C.NoTearing;
            FpsHint();
            Sel(cbSharp, C.Sharpening);
            Sel(cbReflex, C.Reflex);
            Sel(cbBackend, C.FgBackend);
            Sel(cbMfg, string.IsNullOrEmpty(C.Mfg) ? "off" : C.Mfg);
            txtMfgDll.Text = C.MfgDll ?? "";
            chkSkip.Checked = C.SkipIntro;
            chkMin.Checked = C.MinimizeWhilePlaying;
            chkAutoBk.Checked = C.AutoBackupSave;
            chkTimed.Checked = C.TimedBackup; numTimed.Value = C.TimedBackupMinutes; numKeep.Value = C.AutoBackupKeep; chkMax.Checked = C.StartMaximized;
            txtRunners.Text = string.Join("\r\n", C.OtherRunners);
            txtArgs.Text = C.ExtraArgs;
            UpdateMode();
            chkSharpTex.Checked = C.KeepTexturesSharp;
            chkShadowOv.Checked = C.ShadowResetOverride;
            numShadow.Value = Math.Max(0, Math.Min(3600, C.ShadowResetSeconds));
            numShadow.Enabled = C.ShadowResetOverride;
            chkRecPrio.Checked = C.RecordPriority;
            numWorkers.Value = Math.Max(1, Math.Min(64, C.SubrenderWorkers));
            numBuffers.Value = Math.Max(1, Math.Min(16, C.StreamlineBuffers));
            chkDiag.Checked = C.DiagLog;
            chkMeasure.Checked = C.MeasureMode;
            txtExtra.Text = (C.ExtraEnv ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            chkNoMods.Checked = C.DisableAllMods;
            loading = false;
            ReadFg();
            MfgNote();
        }

        void ReadUi()
        {
            if (cbRes.Text.Trim().Length > 0) C.Resolution = cbRes.Text.Trim();
            C.DisplayMode = Val(cbDisplay);
            if (cbFps.Text.Trim().Length > 0) C.FrameRate = cbFps.Text.Trim();
            C.Upscaler = Val(cbUpscaler);
            C.UpscalerScale = Val(cbScale);
            C.DlssPreset = Val(cbPreset);
            C.VSync = Val(cbVsync);
            int bn; if (int.TryParse(cbBudget.Text.Trim(), out bn) && bn >= 1000 && bn <= 64000) C.CardBudget = bn;
            C.PerfOverlay = chkOverlay.Checked; C.Hdr = chkHdr.Checked; C.NoTearing = chkTearing.Checked;
            C.Sharpening = Val(cbSharp);
            C.Reflex = Val(cbReflex);
            C.FgBackend = Val(cbBackend);
            C.Mfg = Val(cbMfg);
            C.MfgDll = txtMfgDll.Text.Trim();
            C.SkipIntro = chkSkip.Checked;
            C.MinimizeWhilePlaying = chkMin.Checked;
            C.AutoBackupSave = chkAutoBk.Checked;
            C.TimedBackup = chkTimed.Checked; C.TimedBackupMinutes = (int)numTimed.Value; C.AutoBackupKeep = (int)numKeep.Value; C.StartMaximized = chkMax.Checked;
            C.OtherRunners = txtRunners.Text.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            C.ExtraArgs = txtArgs.Text.Trim();
            string er = ValidateEnv(txtExtra.Text); lblExtraErr.Text = er ?? ""; lblExtraErr.Visible = er != null;
            UpdateMode();
            C.KeepTexturesSharp = chkSharpTex.Checked;
            C.ShadowResetOverride = chkShadowOv.Checked;
            numShadow.Enabled = chkShadowOv.Checked;
            C.ShadowResetSeconds = (int)numShadow.Value;
            C.RecordPriority = chkRecPrio.Checked;
            C.SubrenderWorkers = (int)numWorkers.Value;
            C.StreamlineBuffers = (int)numBuffers.Value;
            C.DiagLog = chkDiag.Checked;
            C.MeasureMode = chkMeasure.Checked;
            C.ExtraEnv = txtExtra.Text.Replace("\r\n", "\n");
            C.DisableAllMods = chkNoMods.Checked;
        }

        // Frame generation lives in settings.ini (not env vars, so the F10 menu keeps working).
        bool fgLoading;
        void ReadFg()
        {
            bool exists = File.Exists(P.Settings);
            bool running = Ops.IsRunning(P);
            fgLoading = true;
            try
            {
                if (exists)
                {
                    var ini = IniFile.Load(P.Settings);
                    var a = ini.Get("frame_generation"); var b = ini.Get("frame_generator");
                    if (a != null) SetFgUi(a.Value);
                    if (b != null) Sel(cbGen, b.Value);
                    var r2 = ini.Get("reflex2"); if (r2 != null) Sel(cbReflex2, r2.Value);
                }
            }
            catch { }
            fgLoading = false;
            cbGen.Enabled = cbReflex2.Enabled = exists && !running;
            UpdateFgEnable();
            lblFgNote.Text = !exists ? "Start the game once to create its settings, then these can be changed here."
                : running ? "Close the game to change frame generation." : "Frame generation and the generator are saved in the game's own settings, like the F10 menu in game.";
            if (mfgBox != null) { MfgNote(); Reflex2Note(); }
        }
        void FgChanged(string key, ComboBox cb)
        {
            if (fgLoading) return;
            if (!WriteIni(new Dictionary<string, string> { { key, Val(cb) } })) ReadFg();
        }

        // Writes values into settings.ini (value text only). Returns false if refused/failed.
        bool WriteIni(Dictionary<string, string> kv)
        {
            if (Ops.IsRunning(P)) { Msg("Close the game to change these settings.", "Game is running"); return false; }
            if (!File.Exists(P.Settings)) { Msg("Start the game once to create settings."); return false; }
            try
            {
                var ini = IniFile.Load(P.Settings);
                bool ch = false;
                foreach (var p in kv) ch |= ini.Set(p.Key, p.Value);
                if (ch) ini.Save(P.SettingsBackups);
                return true;
            }
            catch (Exception ex) { Msg("Could not write settings.ini:\n" + ex.Message, "Error"); return false; }
        }

        bool GameDirOk() { return File.Exists(P.ReadGameDir() + "\\game_scarlett_master.exe"); }

        void BrowseGame()
        {
            using (var d = new FolderBrowserDialog { Description = "Choose the folder that contains game_scarlett_master.exe", SelectedPath = P.ReadGameDir() })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (!File.Exists(Path.Combine(d.SelectedPath, "game_scarlett_master.exe")))
                { Msg("That folder does not contain game_scarlett_master.exe.", "Wrong folder"); return; }
                File.WriteAllText(P.GameDirFile, d.SelectedPath + Environment.NewLine);
                OnTick();
            }
        }

        // First run: ask for the game folder when it is missing or invalid.
        void FirstRun()
        {
            if (firstRunChecked) return;
            firstRunChecked = true;
            if (GameDirOk() || Program.StartPage > 0) return;
            if (Ask("Welcome. Before you can play, tell the launcher where the game is.\n\nChoose the folder that contains game_scarlett_master.exe (the unpacked game files).", "First-time setup", "Choose folder", "Later"))
                BrowseGame();
        }

        void ShowCommand()
        {
            ReadUi();
            string game = P.ReadGameDir();
            ShowText("Command Play would use", Ops.DescribeLaunch(Ops.Build(C, P, game)));
        }

        void Play()
        {
            if (Ops.IsRunning(P)) return;
            string game = P.ReadGameDir();
            if (!File.Exists(game + "\\game_scarlett_master.exe")) { Msg("Game folder not set or wrong. Use Browse in the GAME bar.", "Cannot start"); return; }
            if (!File.Exists(P.LarpExe)) { Msg("bin\\larp.exe not found.", "Cannot start"); return; }
            ReadUi();
            SaveCfg();
            try
            {
                if (C.AutoBackupSave && Directory.Exists(P.Saves)) { Ops.BackupDirCopy(P.Saves, P.SaveBackups, "auto-" + Ops.Stamp()); Ops.PruneAuto(P.SaveBackups, C.AutoBackupKeep); }
                Directory.CreateDirectory(P.Data);
                string log = Ops.PrepareLog(P);
                var l = Ops.Build(C, P, game, log);
                var psi = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = P.Bin };
                psi.Arguments = "/d /s /c \"" + l.CommandLine + "\"";
                foreach (var kv in l.Env) psi.Environment[kv.Key] = kv.Value;
                foreach (var k in psi.Environment.Keys.Cast<string>().ToList())
                    if (k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) && !l.Env.Any(x => string.Equals(x.Key, k, StringComparison.OrdinalIgnoreCase))) psi.Environment.Remove(k);
                Ops.MarkStarting();
                Process.Start(psi);
                if (C.MinimizeWhilePlaying) WindowState = FormWindowState.Minimized;
            }
            catch (Exception ex) { Ops.StartingUntil = DateTime.MinValue; Msg(ex.Message, "Could not start"); }
            OnTick();
        }

        void OnTick()
        {
            var g = Ops.FindGame(P);
            bool running = Ops.IsRunning(P);
            if (running)
            {
                string el = "";
                try { var d = DateTime.Now - (g != null ? g.StartTime : runStart); el = " - " + ((int)d.TotalHours).ToString("00") + ":" + d.Minutes.ToString("00") + ":" + d.Seconds.ToString("00"); } catch { }
                btnPlay.Text = g == null ? "Starting..." : "Game is running" + el;
            }
            else btnPlay.Text = "PLAY";
            btnPlay.Enabled = !running;
            if (running && !wasRun2) { wasRun2 = true; runStart = DateTime.Now; try { if (g != null) runStart = g.StartTime; } catch { } }
            if (!running && wasRun2)
            {
                wasRun2 = false;
                C.PlaySeconds += (long)Math.Max(0, (DateTime.Now - runStart).TotalSeconds);
                C.LastPlayed = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                SaveCfg();
            }
            if (g != null) g.Dispose();
            if (running != wasRunning) { wasRunning = running; ReadFg(); if (curPage == PageIdx("Graphics")) RefreshGraphics(true); }
            if (tick++ % 5 == 0)
            {
                var n = Ops.NewestFile(P.Saves);
                lastSave = n == null ? "none yet" : n.Value.ToString("yyyy-MM-dd HH:mm");
            }
            if (C.TimedBackup && Directory.Exists(P.Saves) && (DateTime.Now - lastTimed).TotalMinutes >= C.TimedBackupMinutes)
            {
                lastTimed = DateTime.Now;
                try { Ops.BackupDirCopy(P.Saves, P.SaveBackups, "auto-" + Ops.Stamp(), true); Ops.PruneAuto(P.SaveBackups, C.AutoBackupKeep); } catch { }
            }
            var cur = running && wasRun2 ? C.PlaySeconds + (long)Math.Max(0, (DateTime.Now - runStart).TotalSeconds) : C.PlaySeconds;
            lblLast.Text = "Last played: " + (string.IsNullOrEmpty(C.LastPlayed) ? (running ? "now" : "never from this launcher") : C.LastPlayed);
            lblTime.Text = "Play time: " + (cur / 3600) + " h " + ((cur % 3600) / 60) + " min";
            string game = P.ReadGameDir();
            bool ok = GameDirOk();
            lblGame.Text = game.Length == 0 ? "(not set - press Browse)" : game + (ok ? "" : "   (game_scarlett_master.exe not found)");
            lblGame.ForeColor = ok ? Theme.Text : Theme.Error;
            string ps;
            Color pc;
            if (running) { ps = "Game running"; pc = Theme.Accent; } else if (!ok) { ps = "Game folder missing"; pc = Theme.Error; } else { ps = "Ready"; pc = Theme.Ready; }
            pill.Show(ps, pc);
            status.Set((running ? "Game is running." : (ok ? "Ready." : "Choose the game folder to start.")) + "     Last save: " + lastSave, running ? Theme.Accent : (ok ? Theme.Ready : Theme.Error));
            if (curPage == PageIdx("Diagnostics") && running) RefreshLog();
        }

        // ---------- Engine ----------
        void BuildEngine()
        {
            var page = NewPage("Engine", "Advanced launch options.");
            var cf = new Card("Frame generation backend") { Badge = "launch" };
            cbBackend = OptCombo(Backends, 260);
            numBuffers = T.Num(1, 16, 3);
            cf.Row("Backend", cbBackend, "Streamline is what the normal start files use.", "LARP_FG_BACKEND (not set for Game default)", "Streamline, Game default");
            cf.Row("Streamline buffers", numBuffers, "Frame-generation buffers. Default 3.", "LARP_SL_BUFFERS", "1 to 16");
            cf.Note("Frame generation, multi frame generation, Reflex and the frame-rate cap are on the Play page.");
            AddTo(page, cf);
            Hook(cbBackend); Hook(numBuffers);

            var c1 = new Card("Picture timing") { Badge = "launch" };
            chkShadowOv = T.Check("");
            numShadow = T.Num(0, 3600, 40);
            c1.Row("Set sun-shadow reset myself", chkShadowOv, "Off = the build's own default (on, every 40 seconds).", "LARP_SHADOW_RESET_ONCE (only when on)", "On, Off");
            c1.Row("Sun-shadow reset (seconds)", numShadow, "Redraws the sun shadows now and then to fix flicker. 0 = off.", "LARP_SHADOW_RESET_ONCE", "0 to 3600");
            AddTo(page, c1);

            var c2 = new Card("Threads") { Badge = "launch" };
            chkRecPrio = T.Check("");
            c2.Row("Higher priority for the recording thread", chkRecPrio, "May smooth frame times on some PCs.", "LARP_OPT_RECORD_PRIORITY=1", "On, Off");
            numWorkers = T.Num(1, 64, 8);
            c2.Row("Subrender workers", numWorkers, "CPU threads that prepare frames. Default 8.", "LARP_SUBRENDER_WORKERS", "1 to 64");
            c2.Note("Card memory budget and 'Keep textures sharp' are on the Graphics page.");
            AddTo(page, c2);

            var c5 = new Card("External MFG unlocker DLL") { Badge = "launch" };
            txtMfgDll = new EditCombo { Width = Theme.S(360) };
            c5.Row("Custom DLL path", txtMfgDll, "Only for RTX 20/30 cards. Leave empty to use mfg\\MFGUnlocker.dll next to the launcher. When filled, this path is used when Multi frame generation is set to Unlocker DLL on the Play page.", "LARP_MFG_UNLOCKER_DLL", "Full path to a .dll, or empty");
            AddTo(page, c5);

            var c3 = new Card("Diagnostics") { Badge = "launch" };
            chkDiag = T.Check("");
            chkMeasure = T.Check("");
            c3.Row("Write a diagnostic log", chkDiag, "Fills logs\\play.log. Helpful when reporting a problem.", "LARP_LOG=info", "On, Off");
            c3.Row("Measure mode (card times)", chkMeasure, "Records how long each part takes. Slightly slower.", "LARP_CARD_TIMES=1 and LARP_SHADER_NAMES", "On, Off");
            AddTo(page, c3);

            var c4 = new Card("Launch options: environment variables");
            txtExtra = T.Box(true, false, 120);
            c4.Wide(txtExtra);
            lblExtraErr = Theme.Label("", Theme.Small, Theme.Error); lblExtraErr.Visible = false;
            c4.Wide(lblExtraErr);
            c4.Wide(Flow(
                T.Button("Paste list", (s, e) => { try { if (Clipboard.ContainsText()) { txtExtra.Text = (txtExtra.Text.TrimEnd() + "\r\n" + Clipboard.GetText()).Trim(); } } catch { } }),
                T.Button("Copy list", (s, e) => { var n = txtExtra.Text.Replace("\r", "").Split('\n').Count(x => x.Contains("=")); try { Clipboard.SetText(txtExtra.Text); Msg("Copied " + n + " variable(s) to the clipboard."); } catch (Exception ex) { Msg(ex.Message); } }),
                T.Button("Remove all", (s, e) => { if (txtExtra.Text.Trim().Length > 0 && Confirm("Remove all extra environment variables?")) txtExtra.Text = ""; })));
            c4.Note("None yet? Add one per line as NAME=value, or paste a list of NAME=value lines. Applied last; they win over everything above. Lines starting with # are ignored.");
            AddTo(page, c4);
            var c6 = new Card("Launch options: extra arguments");
            txtArgs = T.Box(false, false);
            c6.Wide(txtArgs);
            c6.Note("Added to the game's arguments after -skipToIIS. Leave empty unless you know you need it.");
            AddTo(page, c6);

            foreach (var c in new Control[] { chkShadowOv, numShadow, chkRecPrio, numWorkers, chkDiag, chkMeasure, txtExtra, txtMfgDll, txtArgs }) Hook(c);
            txtMfgDll.TextChanged += (s, e) => MfgNote();
        }
    }
}
