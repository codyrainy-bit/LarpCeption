using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LarpLauncher
{
    // ---- Visual layer ported from the Nerr launcher (Theme.cs, TitleFont.cs, FlatButton.cs, Pill.cs, ThemedCombo.cs, SideNav.cs, Card.cs, HelpPane.cs) ----

    // Test-only switches (set from command-line flags before the theme is first used).
    public static class TestKnobs
    {
        public static float Scale = 1f;
        public static string LocalAppData; // overrides the local app data folder for cache/import paths
        public static string ShortcutDir;   // overrides the desktop folder for the shortcut button
    }

    public static class TitleFont
    {
        static readonly PrivateFontCollection bundled = new PrivateFontCollection();
        public static readonly FontFamily Family = Find();
        [DllImport("gdi32.dll")] static extern IntPtr AddFontMemResourceEx(IntPtr data, uint length, IntPtr reserved, ref uint fonts);

        static FontFamily Find()
        {
            foreach (var n in new[] { "Pricedown Bl", "Pricedown" })
            {
                try { using (var f = new Font(n, 10f)) if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return new FontFamily(n); } catch { }
            }
            try
            {
                using (var s = typeof(TitleFont).Assembly.GetManifestResourceStream("LarpLauncher.TitanOne.ttf"))
                {
                    if (s != null)
                    {
                        var b = new byte[s.Length]; s.Read(b, 0, b.Length);
                        IntPtr p = Marshal.AllocCoTaskMem(b.Length);
                        Marshal.Copy(b, 0, p, b.Length);
                        bundled.AddMemoryFont(p, b.Length);
                        uint n = 0; AddFontMemResourceEx(p, (uint)b.Length, IntPtr.Zero, ref n);
                        return bundled.Families[0];
                    }
                }
            }
            catch { }
            return new FontFamily("Segoe UI");
        }
        public static Font Of(float pt) { return new Font(Family, pt * TestKnobs.Scale); }
    }

    public static class Theme
    {
        public static readonly Color Back = Color.FromArgb(19, 11, 34);
        public static readonly Color Surface = Color.FromArgb(31, 19, 54);
        public static readonly Color Panel = Color.FromArgb(46, 28, 78);
        public static readonly Color Raised = Color.FromArgb(66, 40, 108);
        public static readonly Color Border = Color.FromArgb(82, 52, 128);
        public static readonly Color BorderHot = Color.FromArgb(150, 104, 214);
        public static readonly Color Text = Color.FromArgb(250, 242, 255);
        public static readonly Color Dim = Color.FromArgb(202, 182, 230);
        public static readonly Color Faint = Color.FromArgb(172, 150, 208);
        public static readonly Color Accent = Color.FromArgb(255, 46, 151);
        public static readonly Color Accent2 = Color.FromArgb(0, 226, 208);
        public static readonly Color Sunset = Color.FromArgb(255, 140, 60);
        public static readonly Color OnAccent = Color.White;
        public static readonly Color Ready = Color.FromArgb(92, 255, 184);
        public static readonly Color Warning = Color.FromArgb(255, 184, 92);
        public static readonly Color Error = Color.FromArgb(255, 110, 140);

        static string Face(params string[] names)
        {
            foreach (var n in names)
                try { using (var f = new Font(n, 9f)) if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return n; } catch { }
            return "Segoe UI";
        }
        static readonly string Semibold = Face("Bahnschrift SemiBold", "Segoe UI Semibold", "Segoe UI");
        public static readonly Font Body = new Font(Face("Bahnschrift", "Segoe UI"), 10f * TestKnobs.Scale);
        public static readonly Font Small = new Font(Face("Bahnschrift", "Segoe UI"), 8.5f * TestKnobs.Scale);
        public static readonly Font Help = new Font("Segoe UI", 10f * TestKnobs.Scale);
        public static readonly Font Strong = new Font(Semibold, 11f * TestKnobs.Scale);
        public static readonly Font Mono = new Font(Face("Cascadia Mono", "Consolas"), 9f * TestKnobs.Scale);
        public static readonly Font Caption = TitleFont.Of(9f);
        public static readonly Font Head = TitleFont.Of(26f);
        public static readonly Font Title = TitleFont.Of(11.5f);
        public static readonly Font Subtitle = TitleFont.Of(11f);
        static readonly float dpi = ScreenDpi();

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int a, ref int v, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr w, string app, string ids);

        static float ScreenDpi()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX > 0f ? g.DpiX : 96f; } catch { return 96f; }
        }
        public static int S(int px) { return (int)Math.Round(px * dpi / 96f * TestKnobs.Scale); }
        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }
        public static Color Behind(Control c)
        {
            while (c != null) { if (c.BackColor.A == 255) return c.BackColor; c = c.Parent; }
            return Back;
        }
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Max(2, Math.Min(2 * radius, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }
        public static void FillRound(Graphics g, Rectangle r, int radius, Color fill, Color edge)
        {
            if (r.Width < 2 || r.Height < 2) return;
            var sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(r, radius))
            {
                if (!fill.IsEmpty) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (!edge.IsEmpty) using (var pen = new Pen(edge)) g.DrawPath(pen, path);
            }
            g.SmoothingMode = sm;
        }
        public static void FillRoundGradient(Graphics g, Rectangle r, int radius, Color from, Color to, float angle)
        {
            if (r.Width < 2 || r.Height < 2) return;
            var sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(r, radius))
            using (var b = new LinearGradientBrush(Rectangle.Inflate(r, 1, 1), from, to, angle)) g.FillPath(b, path);
            g.SmoothingMode = sm;
        }
        public static void DarkFrame(IntPtr window)
        {
            try
            {
                int v = 1;
                if (DwmSetWindowAttribute(window, 20, ref v, 4) != 0) DwmSetWindowAttribute(window, 19, ref v, 4);
                int c = Back.R | (Back.G << 8) | (Back.B << 16);
                DwmSetWindowAttribute(window, 35, ref c, 4);
            }
            catch { }
        }
        public static void DarkScroll(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }
        public static Label Label(string text, Font font, Color color)
        {
            return new Label { Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent, AutoSize = true, UseMnemonic = false };
        }
    }

    public enum ButtonKind { Primary, Secondary, Ghost }

    public class Surface : Panel
    {
        public Surface()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Surface;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Behind(Parent));
            Theme.FillRound(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(18), Theme.Surface, Theme.Border);
        }
    }

    // Nerr's FlatButton: pill shaped, gradient when primary.
    public class RoundButton : Button
    {
        bool hover, down, selected;
        public ButtonKind Kind = ButtonKind.Secondary;
        public bool PlayMark;
        public bool Accent { get { return Kind == ButtonKind.Primary; } set { Kind = value ? ButtonKind.Primary : ButtonKind.Secondary; Font = value ? Theme.Strong : Theme.Body; Invalidate(); } }
        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        public RoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = Theme.Body;
            AutoSize = true;
            Margin = new Padding(0, Theme.S(3), Theme.S(8), Theme.S(3));
            UseMnemonic = false;
        }
        public override Size GetPreferredSize(Size proposed)
        {
            var sz = TextRenderer.MeasureText(Text, Font);
            return new Size(sz.Width + Theme.S(40) + (PlayMark ? Theme.S(24) : 0), Kind == ButtonKind.Primary ? Theme.S(40) : Theme.S(34));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color behind = Theme.Behind(Parent);
            g.Clear(behind);
            var kind = (selected && Enabled) ? ButtonKind.Primary : Kind;
            Color fill, edge, ink;
            if (kind == ButtonKind.Secondary)
            {
                fill = down ? Theme.Panel : (hover ? Theme.Mix(Theme.Raised, Color.White, 0.08) : Theme.Raised);
                edge = hover ? Theme.BorderHot : Theme.Mix(Theme.Raised, Color.White, 0.1);
                ink = Theme.Text;
            }
            else if (kind == ButtonKind.Ghost)
            {
                fill = down ? Theme.Panel : (hover ? Theme.Raised : behind); edge = fill; ink = hover ? Theme.Text : Theme.Dim;
            }
            else { fill = edge = Theme.Accent; ink = Theme.OnAccent; }
            if (!Enabled)
            {
                fill = kind == ButtonKind.Ghost ? behind : Theme.Mix(behind, Theme.Raised, 0.5);
                edge = fill; ink = Theme.Faint;
            }
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            bool multi = Text.IndexOf('\n') >= 0;
            int rad = multi ? Theme.S(18) : Height / 2;
            if (kind == ButtonKind.Primary && Enabled)
            {
                double t = down ? -0.15 : (hover ? 0.15 : 0.0);
                Color a = t < 0 ? Theme.Mix(Theme.Accent, Color.Black, -t) : Theme.Mix(Theme.Accent, Color.White, t);
                Color b = t < 0 ? Theme.Mix(Theme.Sunset, Color.Black, -t) : Theme.Mix(Theme.Sunset, Color.White, t);
                Theme.FillRoundGradient(g, rect, rad, a, b, 0f);
            }
            else Theme.FillRound(g, rect, rad, fill, edge);
            if (Focused && ShowFocusCues)
                Theme.FillRound(g, Rectangle.Inflate(rect, -Theme.S(3), -Theme.S(3)), rad - Theme.S(3), Color.Empty, kind == ButtonKind.Primary ? Theme.OnAccent : Theme.Accent);
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            if (multi)
            {
                TextRenderer.DrawText(g, Text, Font, Rectangle.Inflate(ClientRectangle, -Theme.S(6), -Theme.S(2)), ink, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
                return;
            }
            flags |= TextFormatFlags.SingleLine;
            var size = TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), flags);
            int mark = PlayMark ? Theme.S(14) : 0, gap = PlayMark ? Theme.S(10) : 0;
            int x = Math.Max(Theme.S(6), (Width - mark - gap - size.Width) / 2);
            if (PlayMark)
            {
                int h = Theme.S(6), cy = Height / 2;
                var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(ink)) g.FillPolygon(br, new[] { new PointF(x, cy - h), new PointF(x + mark, cy), new PointF(x, cy + h) });
                g.SmoothingMode = sm;
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x + mark + gap, 0, Width - x - mark - gap - Theme.S(4), Height), ink, flags | TextFormatFlags.EndEllipsis);
        }
    }

    public class Pill : Control
    {
        Color ink;
        public Pill() : this("", Theme.Dim) { }
        public Pill(string text, Color ink)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            this.ink = ink; Text = text; Font = Theme.Small; TabStop = false;
        }
        public void Show(string text, Color c) { if (Text == text && ink == c) return; Text = text; ink = c; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color behind = Theme.Behind(Parent);
            e.Graphics.Clear(behind);
            Theme.FillRound(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Height / 2, Theme.Mix(behind, ink, 0.18), Color.Empty);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        }
    }

    // Nerr's ThemedCombo (drop-down list).
    public class ThemedCombo : ComboBox
    {
        bool hover;
        static int RowHeight { get { return Theme.S(26); } }
        public ThemedCombo()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawVariable;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.Body;
            ItemHeight = Theme.S(28) - 6;
            IntegralHeight = false;
        }
        protected override void OnMeasureItem(MeasureItemEventArgs e) { e.ItemHeight = RowHeight; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }
        protected override void OnDropDown(EventArgs e)
        {
            int w = Width;
            foreach (var it in Items) w = Math.Max(w, TextRenderer.MeasureText(Convert.ToString(it), Font).Width + Theme.S(18));
            DropDownWidth = w;
            DropDownHeight = Math.Max(1, Math.Min(Items.Count, 16)) * RowHeight + 2;
            Invalidate();
            base.OnDropDown(e);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 522 && !DroppedDown)
            {
                for (Control c = Parent; c != null; c = c.Parent)
                {
                    var sc = c as ScrollableControl;
                    if (sc != null && sc.AutoScroll)
                    {
                        int d = (short)(m.WParam.ToInt64() >> 16);
                        sc.AutoScrollPosition = new Point(0, Math.Max(0, -sc.AutoScrollPosition.Y - d / 2));
                        break;
                    }
                }
            }
            else base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color behind = Theme.Behind(Parent);
            g.Clear(behind);
            Color fill = Enabled ? Theme.Panel : Theme.Mix(behind, Theme.Panel, 0.45);
            Color edge = !Enabled ? Theme.Mix(behind, Theme.Border, 0.6) : ((Focused || DroppedDown) ? Theme.Accent : (hover ? Theme.BorderHot : Theme.Border));
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Height / 2, fill, edge);
            int aw = Theme.S(26);
            if (SelectedIndex >= 0)
                TextRenderer.DrawText(g, Convert.ToString(Items[SelectedIndex]), Font, new Rectangle(Theme.S(14), 0, Width - Theme.S(14) - aw, Height), Enabled ? Theme.Text : Theme.Faint, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            Arrow(g, Width, Height, Enabled);
        }
        public static void Arrow(Graphics g, int w, int h, bool enabled)
        {
            float cx = w - Theme.S(26) / 2f - Theme.S(6), cy = h / 2f, a = Theme.S(4);
            var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(enabled ? Theme.Dim : Theme.Faint, Math.Max(1.4f, Theme.S(3) / 2f)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] { new PointF(cx - a, cy - a / 2f), new PointF(cx, cy + a / 2f), new PointF(cx + a, cy - a / 2f) });
            }
            g.SmoothingMode = sm;
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            using (var b = new SolidBrush((e.State & DrawItemState.Selected) != DrawItemState.None ? Theme.Mix(Theme.Panel, Theme.Accent, 0.3) : Theme.Panel)) e.Graphics.FillRectangle(b, e.Bounds);
            var r = new Rectangle(e.Bounds.X + Theme.S(9), e.Bounds.Y, e.Bounds.Width - Theme.S(12), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, Convert.ToString(Items[e.Index]), Font, r, Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Mix(Theme.Panel, Theme.Accent, 0.3); } }
        public override Color MenuItemSelected { get { return Theme.Mix(Theme.Panel, Theme.Accent, 0.3); } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Mix(Theme.Panel, Theme.Accent, 0.3); } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Mix(Theme.Panel, Theme.Accent, 0.3); } }
    }

    // Editable combo (type a value or pick one), drawn like ThemedCombo.
    public class EditCombo : Control
    {
        readonly TextBox tb = new TextBox();
        bool hover;
        public readonly List<string> Items = new List<string>();
        public event EventHandler SelectedIndexChanged;
        public event EventHandler Committed;
        public EditCombo()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Font = Theme.Body; Height = Theme.S(34);
            tb.BorderStyle = BorderStyle.None; tb.BackColor = Theme.Panel; tb.ForeColor = Theme.Text; tb.Font = Theme.Body;
            tb.TextChanged += (s, e) => OnTextChanged(e);
            tb.GotFocus += (s, e) => Invalidate(); tb.LostFocus += (s, e) => Invalidate();
            tb.Leave += (s, e) => { if (Committed != null) Committed(this, EventArgs.Empty); };
            tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (Committed != null) Committed(this, EventArgs.Empty); } };
            tb.MouseEnter += (s, e) => { hover = true; Invalidate(); }; tb.MouseLeave += (s, e) => { hover = false; Invalidate(); };
            Controls.Add(tb);
        }
        public override string Text { get { return tb.Text; } set { tb.Text = value; } }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int aw = Items.Count > 0 ? Theme.S(30) : Theme.S(10);
            tb.SetBounds(Theme.S(14), (Height - tb.PreferredHeight) / 2, Math.Max(10, Width - Theme.S(14) - aw), tb.PreferredHeight);
        }
        protected override void OnEnabledChanged(EventArgs e) { tb.Enabled = Enabled; tb.BackColor = Enabled ? Theme.Panel : Theme.Mix(Theme.Back, Theme.Panel, 0.45); base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Items.Count == 0 || !Enabled) { tb.Focus(); return; }
            if (e.X < Width - Theme.S(34)) { tb.Focus(); return; }
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkColors()), ShowImageMargin = false, BackColor = Theme.Panel, ForeColor = Theme.Text, Font = Theme.Body };
            foreach (var it in Items)
            {
                string v = it;
                var mi = new ToolStripMenuItem(v) { ForeColor = Theme.Text, BackColor = Theme.Panel };
                mi.Click += (s, a) => { tb.Text = v; if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty); };
                m.Items.Add(mi);
            }
            m.MinimumSize = new Size(Width, 0);
            m.Show(this, new Point(0, Height));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color behind = Theme.Behind(Parent);
            g.Clear(behind);
            Color fill = Enabled ? Theme.Panel : Theme.Mix(behind, Theme.Panel, 0.45);
            Color edge = !Enabled ? Theme.Mix(behind, Theme.Border, 0.6) : (tb.Focused ? Theme.Accent : (hover ? Theme.BorderHot : Theme.Border));
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Height / 2, fill, edge);
            if (Items.Count > 0) ThemedCombo.Arrow(g, Width, Height, Enabled);
        }
    }

    // Number field with - / + (themed replacement for NumericUpDown).
    public class ThemedNum : Control
    {
        readonly TextBox tb = new TextBox();
        decimal val;
        public decimal Minimum = 0, Maximum = 100;
        public event EventHandler ValueChanged;
        bool hover;
        public ThemedNum()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Height = Theme.S(34); Width = Theme.S(150);
            tb.BorderStyle = BorderStyle.None; tb.BackColor = Theme.Panel; tb.ForeColor = Theme.Text; tb.Font = Theme.Body;
            tb.Leave += (s, e) => Commit(); tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(); } };
            tb.GotFocus += (s, e) => Invalidate(); tb.LostFocus += (s, e) => Invalidate();
            Controls.Add(tb);
        }
        public decimal Value
        {
            get { return val; }
            set
            {
                decimal v = Math.Max(Minimum, Math.Min(Maximum, value));
                bool ch = v != val; val = v;
                tb.Text = val.ToString("0");
                if (ch && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }
        void Commit() { decimal d; if (decimal.TryParse(tb.Text, out d)) Value = Math.Round(d); else Value = val; }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); tb.SetBounds(Theme.S(16), (Height - tb.PreferredHeight) / 2, Math.Max(10, Width - Theme.S(16) - Theme.S(64)), tb.PreferredHeight); }
        protected override void OnEnabledChanged(EventArgs e) { tb.Enabled = Enabled; tb.BackColor = Enabled ? Theme.Panel : Theme.Mix(Theme.Back, Theme.Panel, 0.45); base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled) return;
            int bw = Theme.S(30);
            if (e.X > Width - bw) Value = val + 1;
            else if (e.X > Width - 2 * bw) Value = val - 1;
            else tb.Focus();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color behind = Theme.Behind(Parent);
            g.Clear(behind);
            Color fill = Enabled ? Theme.Panel : Theme.Mix(behind, Theme.Panel, 0.45);
            Color edge = !Enabled ? Theme.Mix(behind, Theme.Border, 0.6) : (tb.Focused ? Theme.Accent : (hover ? Theme.BorderHot : Theme.Border));
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Height / 2, fill, edge);
            var ink = Enabled ? Theme.Dim : Theme.Faint;
            int bw = Theme.S(30);
            TextRenderer.DrawText(g, "-", Theme.Strong, new Rectangle(Width - 2 * bw, 0, bw, Height), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "+", Theme.Strong, new Rectangle(Width - bw, 0, bw - Theme.S(4), Height), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // Toggle switch. With empty Text it shows On / Off beside the switch.
    public class ThemedCheck : CheckBox
    {
        bool hover;
        public ThemedCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            AutoSize = true; Cursor = Cursors.Hand; Font = Theme.Body; UseMnemonic = false;
        }
        public override Size GetPreferredSize(Size proposed)
        {
            string t = Text.Length > 0 ? Text : "Off";
            return new Size(Theme.S(56) + TextRenderer.MeasureText(t, Font).Width + Theme.S(8), Theme.S(32));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color behind = Theme.Behind(Parent);
            g.Clear(behind);
            int tw = Theme.S(42), th = Theme.S(22), y = (Height - th) / 2;
            var track = new Rectangle(0, y, tw, th);
            if (Checked && Enabled) Theme.FillRoundGradient(g, track, th / 2, Theme.Accent, Theme.Sunset, 0f);
            else Theme.FillRound(g, track, th / 2, Enabled ? Theme.Panel : Theme.Mix(behind, Theme.Panel, 0.45), Focused ? Theme.Accent : (hover ? Theme.BorderHot : Theme.Border));
            int k = th - Theme.S(8);
            int kx = Checked ? tw - k - Theme.S(4) : Theme.S(4);
            Theme.FillRound(g, new Rectangle(kx, y + Theme.S(4), k, k), k / 2, Checked ? Color.White : Theme.Dim, Color.Empty);
            string t = Text.Length > 0 ? Text : (Checked ? "On" : "Off");
            TextRenderer.DrawText(g, t, Font, new Rectangle(tw + Theme.S(12), 0, Width - tw - Theme.S(12), Height), Enabled ? (Text.Length > 0 ? Theme.Text : (Checked ? Theme.Text : Theme.Dim)) : Theme.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    // Owner-drawn list; items may hold tab-separated columns.
    public class ThemedList : ListBox
    {
        public int[] Cols;
        public ThemedList()
        {
            BorderStyle = BorderStyle.None; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.Body;
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = Theme.S(28); IntegralHeight = false;
            HandleCreated += (s, e) => Theme.DarkScroll(this);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            using (var b = new SolidBrush(e.Index >= 0 && (e.State & DrawItemState.Selected) != DrawItemState.None ? Theme.Mix(Theme.Panel, Theme.Accent, 0.35) : Theme.Panel)) e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index < 0) return;
            var parts = Convert.ToString(Items[e.Index]).Split('\t');
            int x = e.Bounds.X + Theme.S(10);
            for (int i = 0; i < parts.Length; i++)
            {
                int w = (Cols != null && i < Cols.Length) ? Theme.S(Cols[i]) : e.Bounds.Right - x;
                TextRenderer.DrawText(e.Graphics, parts[i], Font, new Rectangle(x, e.Bounds.Y, Math.Max(10, w - Theme.S(6)), e.Bounds.Height), i == 0 ? Theme.Text : Theme.Dim, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                x += w;
            }
        }
    }

    // Rounded frame that hosts one inner control (text box, list).
    public class Frame : Panel
    {
        public Frame(Control inner, int height)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Panel;
            Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(8), Theme.S(8));
            Height = height;
            inner.Dock = DockStyle.Fill;
            Controls.Add(inner);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Behind(Parent));
            Theme.FillRound(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(14), Theme.Panel, Theme.Border);
        }
    }


    // Segmented choice (pill group), used for frame generation.
    public class Segmented : Control
    {
        public readonly string[] Labels;
        int sel = -1, hover = -1;
        public event EventHandler SelectedChanged;
        public Segmented(params string[] labels)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Labels = labels; Font = Theme.Body; Cursor = Cursors.Hand; Height = Theme.S(34);
            int w = 0; foreach (var l in labels) w += TextRenderer.MeasureText(l, Font).Width + Theme.S(28);
            Width = w + Theme.S(8);
        }
        public int Selected { get { return sel; } set { if (sel == value) return; sel = value; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); } }
        public void SetSilently(int v) { sel = v; Invalidate(); }
        Rectangle Seg(int i) { int w = Width / Labels.Length; return new Rectangle(i * w, 0, i == Labels.Length - 1 ? Width - i * w : w, Height); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = -1; for (int i = 0; i < Labels.Length; i++) if (Seg(i).Contains(e.Location)) h = i; if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled) return;
            for (int i = 0; i < Labels.Length; i++) if (Seg(i).Contains(e.Location)) { Selected = i; break; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color behind = Theme.Behind(Parent);
            g.Clear(behind);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Height / 2, Enabled ? Theme.Panel : Theme.Mix(behind, Theme.Panel, 0.45), Enabled ? Theme.Border : Theme.Mix(behind, Theme.Border, 0.6));
            for (int i = 0; i < Labels.Length; i++)
            {
                var r = Seg(i);
                if (i == sel)
                {
                    var rr = Rectangle.Inflate(r, -Theme.S(3), -Theme.S(3)); rr.Width -= 1; rr.Height -= 1;
                    if (Enabled) Theme.FillRoundGradient(g, rr, rr.Height / 2, Theme.Accent, Theme.Sunset, 0f);
                    else Theme.FillRound(g, rr, rr.Height / 2, Theme.Raised, Color.Empty);
                }
                else if (i == hover && Enabled) Theme.FillRound(g, Rectangle.Inflate(r, -Theme.S(3), -Theme.S(3)), Height / 2, Theme.Raised, Color.Empty);
                TextRenderer.DrawText(g, Labels[i], Font, r, !Enabled ? Theme.Faint : (i == sel ? Color.White : Theme.Dim), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }
    }

    // Nerr's SideNav: group captions, gradient pill for the current item.
    public class SideNav : Control
    {
        readonly string[] items, groups;
        int sel, hover = -1;
        public event Action<int> Picked;
        public int Selected { get { return sel; } set { sel = value; Invalidate(); if (Picked != null) Picked(value); } }
        public SideNav(string[] items, string[] groups)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            this.items = items; this.groups = groups;
            Font = Theme.Title; Cursor = Cursors.Hand; TabStop = false;
        }
        int Row { get { return Theme.S(34); } }
        int Head { get { return Theme.S(26); } }
        Rectangle RowBounds(int i)
        {
            int y = 0;
            for (int j = 0; j < i; j++) y += Row + (groups[j] != null ? Head : 0);
            if (groups[i] != null) y += Head;
            return new Rectangle(0, y, Width - 1, Row);
        }
        int At(Point p) { for (int i = 0; i < items.Length; i++) if (RowBounds(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { int i = At(e.Location); if (i >= 0 && e.Button == MouseButtons.Left) Selected = i; base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Behind(Parent));
            int pad = Theme.S(3);
            for (int i = 0; i < items.Length; i++)
            {
                var rb = RowBounds(i);
                if (groups[i] != null)
                    TextRenderer.DrawText(g, groups[i].ToUpperInvariant(), Theme.Caption, new Rectangle(Theme.S(12), rb.Y - Head, rb.Width, Head), Theme.Accent2, TextFormatFlags.Bottom | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                var r = new Rectangle(rb.X, rb.Y + pad, rb.Width, rb.Height - 2 * pad);
                if (i == sel) Theme.FillRoundGradient(g, r, r.Height / 2, Theme.Accent, Theme.Mix(Theme.Accent, Theme.Raised, 0.75), 0f);
                else if (i == hover) Theme.FillRound(g, r, r.Height / 2, Theme.Raised, Color.Empty);
                int d = Theme.S(7);
                var dot = new Rectangle(r.X + Theme.S(14), r.Y + (r.Height - d) / 2, d, d);
                Theme.FillRound(g, dot, d / 2, i == sel ? Theme.Accent2 : Theme.Faint, Color.Empty);
                TextRenderer.DrawText(g, items[i], Font, new Rectangle(dot.Right + Theme.S(10), r.Y, r.Width - dot.Right - Theme.S(10), r.Height), (i == sel || i == hover) ? Theme.Text : Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    // Nerr's HelpPane: shows the description of the option under the mouse / focus.
    public class HelpPane : Surface
    {
        readonly Label heading;
        readonly RichTextBox body = new RichTextBox();
        public HelpPane()
        {
            Padding = new Padding(Theme.S(16), Theme.S(12), Theme.S(10), Theme.S(12));
            var caption = Theme.Label("INFO", Theme.Caption, Theme.Accent2);
            caption.Dock = DockStyle.Top;
            heading = Theme.Label("", Theme.Subtitle, Theme.Text);
            heading.AutoSize = false; heading.AutoEllipsis = true; heading.Dock = DockStyle.Top; heading.Height = Theme.S(30); heading.Padding = new Padding(0, 6, 0, 0);
            body.ReadOnly = true; body.BorderStyle = BorderStyle.None; body.BackColor = Theme.Surface; body.ForeColor = Theme.Dim; body.Font = Theme.Help;
            body.Dock = DockStyle.Fill; body.ScrollBars = RichTextBoxScrollBars.Vertical; body.TabStop = false; body.DetectUrls = false;
            body.HandleCreated += (s, e) => Theme.DarkScroll(body);
            Controls.Add(body); Controls.Add(heading); Controls.Add(caption);
        }
        public void Set(string title, params string[][] lines)
        {
            heading.Text = title;
            body.Clear();
            foreach (var a in lines)
            {
                if (a[0] != null) { body.SelectionFont = new Font(Theme.Help, FontStyle.Bold); body.SelectionColor = Theme.Accent2; body.AppendText(a[0] + "\n"); }
                body.SelectionFont = Theme.Help; body.SelectionColor = a.Length > 2 ? Theme.Text : Theme.Dim;
                body.AppendText(a[1] + "\n\n");
            }
            body.SelectionStart = 0; body.ScrollToCaret();
        }
    }

    // One option: label, source badge, control. Hovering or focusing it fills the help pane.
    public class OptRow : Panel
    {
        readonly Label lbl; readonly Pill badge; public readonly Control Ctrl; readonly int want;
        public OptRow(string label, Control ctrl, string badgeText, string hint, string saved, string values)
        {
            Ctrl = ctrl; want = ctrl.Width; BackColor = Theme.Back;
            lbl = Theme.Label(label, Theme.Body, Theme.Text); lbl.AutoSize = false; lbl.AutoEllipsis = true; lbl.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(lbl);
            if (badgeText != null)
            {
                badge = new Pill(badgeText, badgeText == "launch" ? Theme.Sunset : Theme.Accent2);
                Controls.Add(badge);
            }
            Controls.Add(ctrl);
            Height = Math.Max(ctrl.Height, Theme.S(32)) + Theme.S(8);
            Action show = () =>
            {
                if (Card.Help == null) return;
                var lines = new List<string[]>();
                if (!string.IsNullOrEmpty(hint)) lines.Add(new[] { "What it does", hint });
                if (!string.IsNullOrEmpty(saved)) lines.Add(new[] { "Saved as", saved });
                if (!string.IsNullOrEmpty(values)) lines.Add(new[] { "Values", values });
                Card.Help.Set(label.Length > 0 ? label : "Option", lines.ToArray());
            };
            Hook(this, show);
        }
        static void Hook(Control c, Action a)
        {
            c.MouseEnter += (s, e) => a(); c.Enter += (s, e) => a();
            foreach (Control k in c.Controls) Hook(k, a);
            c.ControlAdded += (s, e) => Hook(e.Control, a);
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int lw = Theme.S(240);
            lbl.SetBounds(0, 0, lw, Height);
            int x = lw + Theme.S(8);
            if (badge != null) badge.SetBounds(x, (Height - Theme.S(22)) / 2, Theme.S(56), Theme.S(22));
            x += Theme.S(66);
            int w = Math.Min(want, Math.Max(Theme.S(120), Width - x - Theme.S(6)));
            Ctrl.SetBounds(x, (Height - Ctrl.Height) / 2, w, Ctrl.Height);
        }
    }

    // A settings section: pink caption, then option rows (like Nerr's SettingsPanel sections).
    public class Card : TableLayoutPanel
    {
        public static HelpPane Help;
        public string Badge = "launch";
        readonly List<Label> notes = new List<Label>();
        public Card(string title)
        {
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ColumnCount = 1; ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            BackColor = Theme.Back; Margin = new Padding(0);
            var h = Theme.Label(title.ToUpperInvariant(), Theme.Caption, Theme.Accent);
            h.Margin = new Padding(0, Theme.S(10), 0, Theme.S(8));
            Add(h);
            Resize += (s, e) => { foreach (var n in notes) n.MaximumSize = new Size(Math.Max(100, Width - Theme.S(8)), 0); };
        }
        void Add(Control c)
        {
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(c, 0, RowStyles.Count - 1);
        }
        public void Wide(Control c)
        {
            var tb = c as TextBox;
            if (tb != null)
            {
                int h = tb.Multiline ? tb.Height + Theme.S(18) : Theme.S(40);
                tb.BorderStyle = BorderStyle.None; tb.BackColor = Theme.Panel; tb.ForeColor = Theme.Text;
                if (tb.Multiline) tb.HandleCreated += (s, e) => Theme.DarkScroll(tb);
                var f = new Frame(tb, h) { Margin = new Padding(0, 0, 0, Theme.S(6)) };
                f.Dock = DockStyle.Fill;
                Add(f);
                return;
            }
            if (c is ThemedList) { var f = new Frame(c, c.Height + Theme.S(16)) { Margin = new Padding(0, 0, 0, Theme.S(6)) }; f.Dock = DockStyle.Fill; Add(f); return; }
            c.Dock = DockStyle.Fill;
            Add(c);
        }
        public Control Row(string label, Control c, string hint = null, string saved = null, string values = null)
        {
            var chk = c as ThemedCheck;
            if (chk != null && label.Length == 0) { label = chk.Text; chk.Text = ""; }
            if (saved == null) saved = Badge == "game" ? "The game's settings.ini (the same one the F10 menu in game writes)" : "A launch option, passed to the game when you press Play";
            var r = new OptRow(label, c, Badge, hint, saved, values) { Dock = DockStyle.Fill };
            Add(r);
            return r;
        }
        public void Note(string text)
        {
            var n = Theme.Label(text, Theme.Small, Theme.Dim);
            n.Margin = new Padding(0, Theme.S(2), 0, Theme.S(6));
            notes.Add(n);
            Add(n);
        }
    }

    // ---- helper factory used by the forms ----
    public static class T
    {
        public static readonly Color Bg = Theme.Back, CardBg = Theme.Surface, Input = Theme.Panel, Btn = Theme.Raised, Text = Theme.Text, Muted = Theme.Dim,
            Accent = Theme.Accent, Good = Theme.Ready, Warn = Theme.Warning, Bad = Theme.Error;
        public static readonly Font Base = Theme.Body, Small = Theme.Small, Head = Theme.Strong, Mono = Theme.Mono;

        public static Label Lbl(string text, bool muted = false)
        {
            var l = Theme.Label(text, muted ? Theme.Small : Theme.Body, muted ? Theme.Dim : Theme.Text);
            l.Margin = new Padding(0, 3, 10, 3);
            return l;
        }
        public static ComboBox Combo(string[] items, bool editable = false, int width = 260)
        {
            var c = new ThemedCombo { Width = Theme.S(Math.Max(width, 260)), Height = Theme.S(34) };
            c.Items.AddRange(items);
            return c;
        }
        public static EditCombo Edit(string[] items, int width = 260)
        {
            var c = new EditCombo { Width = Theme.S(width) };
            c.Items.AddRange(items);
            return c;
        }
        public static ThemedCheck Check(string text) { return new ThemedCheck { Text = text }; }
        public static ThemedNum Num(int min, int max, int val, int width = 150)
        {
            return new ThemedNum { Minimum = min, Maximum = max, Value = val, Width = Theme.S(width) };
        }
        public static RoundButton Button(string text, EventHandler click, bool accent = false)
        {
            var b = new RoundButton { Text = text };
            b.Accent = accent;
            if (click != null) b.Click += click;
            return b;
        }
        public static TextBox Box(bool multi, bool ro, int height = 0)
        {
            var t = new TextBox { Multiline = multi, ReadOnly = ro, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = multi ? Theme.Mono : Theme.Body };
            if (multi) { t.ScrollBars = ScrollBars.Both; t.WordWrap = false; t.Height = Theme.S(height); }
            return t;
        }
    }
}
