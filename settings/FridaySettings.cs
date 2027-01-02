using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FridaySettings
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SettingsForm());
        }
    }

    // Palet & utilitas DPI-aware Sky-Cloud Cartoonish
    static class Theme
    {
        public static readonly Color Back     = Color.FromArgb(238, 243, 251); // #EEF3FB dasar awan lembut
        public static readonly Color Sidebar  = Color.FromArgb(228, 237, 249); // #E4EDF9 latar sidebar
        public static readonly Color Surface  = Color.FromArgb(255, 255, 255); // #FFFFFF permukaan kartu bersih
        public static readonly Color Surface2 = Color.FromArgb(233, 241, 252); // #E9F1FC hover / track
        public static readonly Color SelectedBg = Color.FromArgb(237, 246, 255); // #EDF6FF kartu aktif
        public static readonly Color Border   = Color.FromArgb(204, 219, 238); // #CCDBEE garis tepi halus
        public static readonly Color Lip      = Color.FromArgb(182, 202, 228); // #B6CAE4 bibir bawah 3D tipis
        public static readonly Color Text     = Color.FromArgb(29, 41, 61);    // #1D293D navy tegas
        public static readonly Color Muted    = Color.FromArgb(104, 120, 145); // #687891 abu kebiruan
        public static readonly Color Sky      = Color.FromArgb(92, 157, 217);  // #5C9DD9 langit biru cerah
        public static readonly Color Blue     = Color.FromArgb(58, 126, 196);  // #3A7EC4 biru CTA utama
        public static readonly Color Blush    = Color.FromArgb(242, 155, 178); // #F29BB2 aksen merah muda
        public static readonly Color Good     = Color.FromArgb(52, 181, 134);  // #34B586 hijau sehat
        public static readonly Color Warn     = Color.FromArgb(242, 178, 58);  // #F2B23A kuning hangat
        public static readonly Color Bad      = Color.FromArgb(232, 102, 95);  // #E8665F merah lembut

        public static float DpiScale = 1f;

        public static void DetectDpi()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                DpiScale = Math.Max(1f, g.DpiX / 96f);
        }

        public static int S(int px) { return (int)Math.Round(px * DpiScale); }

        public static Font Font(float pt, FontStyle style = FontStyle.Regular)
        { return new Font("Segoe UI", pt, style, GraphicsUnit.Point); }

        public static Font Semi(float pt)
        { return new Font("Segoe UI Semibold", pt, GraphicsUnit.Point); }

        public static Font Bold(float pt)
        { return new Font("Segoe UI", pt, FontStyle.Bold, GraphicsUnit.Point); }

        public static GraphicsPath Round(Rectangle r, int radius)
        { return SkyTheme.Round(r.X, r.Y, r.Width, r.Height, radius); }
    }

    // Kartu putih bersih tanpa BackColor.Transparent (mencegah artefak sudut WinForms!)
    class CloudCard : Panel
    {
        public int Radius = 18;
        public bool Selected;
        public bool Interactive;
        public Color AccentColor = Theme.Blue;
        public Color OuterColor = Theme.Back;
        bool hover;

        public CloudCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
        }

        public Color InnerColor
        {
            get
            {
                return Selected ? Theme.SelectedBg
                     : (Interactive && hover) ? Color.FromArgb(248, 251, 255)
                     : Theme.Surface;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            if (Interactive) { hover = true; SyncChildColors(); Invalidate(); }
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (Interactive) { hover = false; SyncChildColors(); Invalidate(); }
            base.OnMouseLeave(e);
        }

        public void SyncChildColors()
        {
            Color inner = InnerColor;
            foreach (Control c in Controls)
                if (c is Label || c is FlowLayoutPanel || c is SkySlider)
                    c.BackColor = inner;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Bersihkan seluruh kotak luar dengan warna halaman, lalu isi dalam kartu bulat
            e.Graphics.Clear(OuterColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int rad = Theme.S(Radius);
            int lipOffset = Theme.S(2);
            Rectangle lipR = new Rectangle(1, 1 + lipOffset, Width - 3, Height - 3 - lipOffset);
            Rectangle cardR = new Rectangle(1, 1, Width - 3, Height - 4 - lipOffset);

            Color fill = InnerColor;
            Color edgeCol = Selected ? AccentColor : (Interactive && hover ? Theme.Sky : Theme.Border);

            using (GraphicsPath lp = Theme.Round(lipR, rad))
            using (SolidBrush lb = new SolidBrush(Selected ? SkyTheme.Mix(Theme.Lip, AccentColor, 0.40) : SkyTheme.Alpha(165, Theme.Lip)))
                e.Graphics.FillPath(lb, lp);

            using (GraphicsPath cp = Theme.Round(cardR, rad))
            using (SolidBrush cb = new SolidBrush(fill))
            using (Pen ep = new Pen(edgeCol, Selected ? 2.0f : 1.3f))
            {
                e.Graphics.FillPath(cb, cp);
                e.Graphics.DrawPath(ep, cp);
            }
        }
    }

    // Kartu preset kepribadian yang digambar langsung (tanpa child Label bertumpuk, teks rapi di segala DPI)
    class PresetTile : Control
    {
        public string TitleText = "";
        public string SubText = "";
        public Color Accent = Theme.Blue;
        public bool Selected;
        bool hover;

        public PresetTile(string title, string sub, Color accent)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TitleText = title;
            SubText = sub;
            Accent = accent;
            Cursor = Cursors.Hand;
            BackColor = Theme.Back;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Back);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int rad = Theme.S(16);
            int lip = Theme.S(2);
            Rectangle lipR = new Rectangle(1, 1 + lip, Width - 3, Height - 3 - lip);
            Rectangle box = new Rectangle(1, 1, Width - 3, Height - 4 - lip);
            Color fill = Selected ? Theme.SelectedBg : (hover ? Color.FromArgb(249, 252, 255) : Theme.Surface);
            Color rim = Selected ? Accent : (hover ? Theme.Sky : Theme.Border);

            using (GraphicsPath lp = Theme.Round(lipR, rad))
            using (SolidBrush lb = new SolidBrush(Selected ? SkyTheme.Mix(Theme.Lip, Accent, 0.45) : SkyTheme.Alpha(160, Theme.Lip)))
                e.Graphics.FillPath(lb, lp);

            using (GraphicsPath cp = Theme.Round(box, rad))
            using (SolidBrush cb = new SolidBrush(fill))
            using (Pen ep = new Pen(rim, Selected ? 2.1f : 1.3f))
            {
                e.Graphics.FillPath(cb, cp);
                e.Graphics.DrawPath(ep, cp);
            }

            // Titik warna kategori di pojok kanan atas kartu
            int dotD = Theme.S(9);
            using (SolidBrush db = new SolidBrush(Selected ? Accent : SkyTheme.Alpha(140, Accent)))
                e.Graphics.FillEllipse(db, Width - Theme.S(22), Theme.S(14), dotD, dotD);

            int padX = Theme.S(14);
            Rectangle titleR = new Rectangle(padX, Theme.S(11), Width - padX * 2 - Theme.S(10), Theme.S(24));
            Rectangle subR = new Rectangle(padX, Theme.S(37), Width - padX * 2, Height - Theme.S(48));

            TextRenderer.DrawText(e.Graphics, TitleText, Theme.Bold(9.8f), titleR, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, SubText, Theme.Font(8.5f), subR, Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // Tombol kapsul murni turunan Control (BEBASKAN dari artefak tepi putih & dobel-render WinForms Button!)
    class PillButton : Control
    {
        public bool Primary;
        public Color OuterColor = Theme.Surface;
        public Color CustomAccent = Color.Empty;
        bool hover, down;

        public PillButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(36);
            Width = Theme.S(120);
            Cursor = Cursors.Hand;
            Font = Theme.Semi(9.2f);
            ForeColor = Theme.Text;
            BackColor = Theme.Surface;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (down) { down = false; Invalidate(); } base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null && Parent is CloudCard ? ((CloudCard)Parent).InnerColor : OuterColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int lip = Theme.S(2);
            int dy = down ? lip : 0;
            int h = Height - lip - 3;
            int rad = h / 2;
            Rectangle lipR = new Rectangle(1, 1 + lip, Width - 3, h);
            Rectangle faceR = new Rectangle(1, 1 + dy, Width - 3, h);
            Color accent = CustomAccent.IsEmpty ? Theme.Blue : CustomAccent;

            if (!down && Enabled)
                using (GraphicsPath lp = Theme.Round(lipR, rad))
                using (SolidBrush lb = new SolidBrush(Primary ? Color.FromArgb(40, 94, 152) : SkyTheme.Alpha(175, Theme.Lip)))
                    e.Graphics.FillPath(lb, lp);

            using (GraphicsPath fp = Theme.Round(faceR, rad))
            {
                if (!Enabled)
                {
                    using (SolidBrush sb = new SolidBrush(Theme.Surface2)) e.Graphics.FillPath(sb, fp);
                    using (Pen pen = new Pen(Theme.Border, 1.2f)) e.Graphics.DrawPath(pen, fp);
                }
                else if (Primary)
                {
                    Color top = hover ? SkyTheme.Mix(Theme.Sky, Color.White, 0.16) : Theme.Sky;
                    Color bot = hover ? SkyTheme.Mix(accent, Color.White, 0.10) : accent;
                    using (LinearGradientBrush gb = new LinearGradientBrush(faceR, top, bot, 90f))
                        e.Graphics.FillPath(gb, fp);
                }
                else
                {
                    using (SolidBrush sb = new SolidBrush(hover ? Theme.Surface2 : Theme.Surface))
                        e.Graphics.FillPath(sb, fp);
                    using (Pen pen = new Pen(hover ? Theme.Sky : Theme.Border, 1.3f))
                        e.Graphics.DrawPath(pen, fp);
                }
            }

            Color textCol = !Enabled ? Theme.Muted : (Primary ? Color.White : ForeColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, faceR, textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Item navigasi sidebar murni turunan Control (TIDAK AKAN PERNAH dobel teks / ghosting lagi!)
    class NavItem : Control
    {
        public bool Selected;
        public Color DotColor = Theme.Sky;
        bool hover;

        public NavItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(36);
            Cursor = Cursors.Hand;
            Font = Theme.Semi(9.3f);
            BackColor = Theme.Sidebar;
            Margin = new Padding(0, 0, 0, Theme.S(2));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Selalu bersihkan latar belakang dengan warna sidebar secara penuh!
            e.Graphics.Clear(Theme.Sidebar);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(Theme.S(3), Theme.S(2), Width - Theme.S(6), Height - Theme.S(4));
            int rad = r.Height / 2;
            if (Selected)
            {
                using (GraphicsPath p = Theme.Round(r, rad))
                using (SolidBrush b = new SolidBrush(Theme.Surface))
                using (Pen pen = new Pen(Theme.Border, 1.3f))
                { e.Graphics.FillPath(b, p); e.Graphics.DrawPath(pen, p); }
            }
            else if (hover)
            {
                using (GraphicsPath p = Theme.Round(r, rad))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(238, 245, 254)))
                    e.Graphics.FillPath(b, p);
            }

            int dotD = Theme.S(8);
            using (SolidBrush dot = new SolidBrush(Selected ? DotColor : SkyTheme.Alpha(155, DotColor)))
                e.Graphics.FillEllipse(dot, Theme.S(16), (Height - dotD) / 2, dotD, dotD);

            Rectangle textR = new Rectangle(Theme.S(32), 0, Width - Theme.S(38), Height);
            TextRenderer.DrawText(e.Graphics, Text, Selected ? Theme.Bold(9.3f) : Font, textR,
                Selected ? Theme.Text : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Chip aturan interaktif yang mengukur lebarnya pada DPI aktual
    class RuleChip : Control
    {
        public bool Active;
        public string RuleText = "";
        bool hover;

        public RuleChip(string label, string ruleText, bool active = false)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = label;
            RuleText = ruleText;
            Active = active;
            Cursor = Cursors.Hand;
            Font = Theme.Semi(8.8f);
            BackColor = Theme.Surface;
            Height = Theme.S(30);
            UpdateChipWidth();
            Margin = new Padding(0, 0, Theme.S(7), Theme.S(7));
        }

        void UpdateChipWidth()
        {
            Size sz = TextRenderer.MeasureText("✓ " + Text, Font);
            Width = sz.Width + Theme.S(22);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Active = !Active; Invalidate(); base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent != null ? Parent.BackColor : Theme.Surface;
            e.Graphics.Clear(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            Color fill = Active ? Theme.Blue : (hover ? Theme.Surface2 : Color.FromArgb(247, 250, 255));
            using (GraphicsPath p = Theme.Round(r, r.Height / 2))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen pen = new Pen(Active ? Theme.Blue : Theme.Border, 1.2f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }
            string display = (Active ? "✓ " : "+ ") + Text;
            TextRenderer.DrawText(e.Graphics, display, Font, r, Active ? Color.White : Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // Sakelar on/off murni turunan Control (tanpa artefak kotak CheckBox)
    class ToggleSwitch : Control
    {
        bool isChecked;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(Theme.S(48), Theme.S(26));
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface;
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent is CloudCard ? ((CloudCard)Parent).InnerColor : Theme.Surface;
            e.Graphics.Clear(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle track = new Rectangle(1, 2, Width - 3, Height - 5);
            using (GraphicsPath p = Theme.Round(track, track.Height / 2))
            using (SolidBrush b = new SolidBrush(isChecked ? Theme.Blue : Theme.Surface2))
            using (Pen pen = new Pen(isChecked ? Theme.Blue : Theme.Border, 1.2f))
            { e.Graphics.FillPath(b, p); e.Graphics.DrawPath(pen, p); }

            int knobD = track.Height - Theme.S(6);
            int x = isChecked ? track.Right - knobD - Theme.S(3) : track.Left + Theme.S(3);
            int y = track.Top + (track.Height - knobD) / 2;
            using (SolidBrush knob = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(knob, x, y, knobD, knobD);
        }
    }

    // Slider kapsul bersih
    class SkySlider : Control
    {
        int val = 50;
        bool dragging;
        public event EventHandler ValueChanged;

        public int Value
        {
            get { return val; }
            set
            {
                int clamped = value < 0 ? 0 : value > 100 ? 100 : value;
                if (val == clamped) return;
                val = clamped;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public SkySlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Height = Theme.S(28);
            Width = Theme.S(240);
            Cursor = Cursors.Hand;
        }

        void SetFromMouse(int mx)
        {
            float pad = Theme.S(11);
            float ratio = (mx - pad) / Math.Max(1f, Width - pad * 2f);
            Value = (int)Math.Round(ratio * 100f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { dragging = true; SetFromMouse(e.X); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFromMouse(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent is CloudCard ? ((CloudCard)Parent).InnerColor : Theme.Surface;
            e.Graphics.Clear(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            float pad = Theme.S(11), cy = Height / 2f, w = Width - pad * 2f;
            float th = Theme.S(7);
            using (GraphicsPath track = SkyTheme.Round(pad, cy - th / 2f, w, th, th / 2f))
            using (SolidBrush tb = new SolidBrush(Theme.Surface2))
            using (Pen tp = new Pen(Theme.Border, 1f))
            { e.Graphics.FillPath(tb, track); e.Graphics.DrawPath(tp, track); }

            float fillW = Math.Max(th, w * val / 100f);
            using (GraphicsPath fill = SkyTheme.Round(pad, cy - th / 2f, fillW, th, th / 2f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new RectangleF(pad - 1, cy - th, w + 2, th * 2), Theme.Sky, Theme.Blue, 0f))
                e.Graphics.FillPath(fb, fill);

            float kx = pad + w * val / 100f;
            float kr = Theme.S(8);
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(28, 25, 50, 88)))
                e.Graphics.FillEllipse(shadow, kx - kr, cy - kr + 1.5f, kr * 2f, kr * 2f);
            using (SolidBrush knob = new SolidBrush(Color.White))
            using (Pen kp = new Pen(Theme.Blue, 2.0f))
            {
                e.Graphics.FillEllipse(knob, kx - kr, cy - kr, kr * 2f, kr * 2f);
                e.Graphics.DrawEllipse(kp, kx - kr, cy - kr, kr * 2f, kr * 2f);
            }
        }
    }

    // Banner panggung maskot DPI-aware di pojok kiri atas
    class MascotStageBanner : Control
    {
        public MascotMood Mood = MascotMood.Idle;
        public string AssistantTitle = "Friday";
        public string SubtitleText = "Klik maskot untuk menyapa!";
        readonly Timer anim = new Timer();
        readonly Stopwatch clock = new Stopwatch();
        float lookX, lookY;

        public MascotStageBanner()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(102);
            BackColor = Theme.Sidebar;
            Cursor = Cursors.Hand;
            clock.Start();
            anim.Interval = 45;
            anim.Tick += (s, e) =>
            {
                if (!Visible || IsDisposed) return;
                Point p = PointToClient(Cursor.Position);
                float dx = Math.Max(-1f, Math.Min(1f, (p.X - Theme.S(40)) / 140f));
                float dy = Math.Max(-1f, Math.Min(1f, (p.Y - Height / 2f) / 110f));
                lookX += (dx - lookX) * 0.28f;
                lookY += (dy - lookY) * 0.28f;
                Invalidate();
            };
            anim.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) anim.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Mood = Mood == MascotMood.Happy ? MascotMood.Listening : MascotMood.Happy;
            SubtitleText = Mood == MascotMood.Happy ? "Siap menemanimu!" : "Telinga siap mendengar";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Sidebar);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            float sc = Theme.DpiScale;
            float logicalW = (Width - 4) / sc;
            float logicalH = (Height - 4) / sc;
            SkyTheme.DrawSkyCard(e.Graphics, 1f, 1f, logicalW, logicalH, 18f, sc, null, 62f);

            GraphicsState st = e.Graphics.Save();
            e.Graphics.ScaleTransform(sc, sc);
            MascotAvatar.Draw(e.Graphics, 38f, logicalH * 0.54f, 21f, Mood, clock.Elapsed.TotalMilliseconds, lookX, lookY);
            SkyTheme.DrawSparkle(e.Graphics, logicalW - 18f, 16f, 4.8f, Theme.Warn, (float)(clock.Elapsed.TotalMilliseconds / 18.0 % 360.0));
            e.Graphics.Restore(st);

            int textLeft = Theme.S(72);
            Rectangle titleR = new Rectangle(textLeft, Theme.S(18), Width - textLeft - Theme.S(14), Theme.S(26));
            Rectangle subR = new Rectangle(textLeft, Theme.S(45), Width - textLeft - Theme.S(12), Height - Theme.S(54));

            TextRenderer.DrawText(e.Graphics, AssistantTitle, Theme.Bold(12.5f), titleR, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, SubtitleText, Theme.Semi(8.4f), subR, Color.FromArgb(42, 68, 102),
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // Kartu karakter suara bersih & proporsional di semua DPI
    class VoiceTile : Control
    {
        public string VoiceId, BadgeText, TitleText, DescText, Lang;
        public bool Selected;
        public readonly PillButton PlayBtn;
        public readonly PillButton UseBtn;
        bool hover;

        public VoiceTile(string id, string badge, string title, string desc, string lang)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            VoiceId = id; BadgeText = badge; TitleText = title; DescText = desc; Lang = lang;
            BackColor = Theme.Back;
            Width = Theme.S(250);
            Height = Theme.S(136);
            Margin = new Padding(0, 0, Theme.S(12), Theme.S(12));

            PlayBtn = new PillButton { Text = "▶ Dengar", Width = Theme.S(102), Height = Theme.S(32) };
            UseBtn = new PillButton { Text = "Pakai", Primary = true, Width = Theme.S(102), Height = Theme.S(32) };
            Controls.Add(PlayBtn);
            Controls.Add(UseBtn);
            LayoutButtons();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutButtons();
        }

        void LayoutButtons()
        {
            if (PlayBtn == null || UseBtn == null) return;
            int pad = Theme.S(14);
            int gap = Theme.S(8);
            int bw = Math.Max(Theme.S(82), (Width - pad * 2 - gap) / 2);
            int by = Height - Theme.S(44);
            PlayBtn.SetBounds(pad, by, bw, Theme.S(32));
            UseBtn.SetBounds(pad + bw + gap, by, bw, Theme.S(32));
            UpdateChildBg();
        }

        void UpdateChildBg()
        {
            Color inner = Selected ? Theme.SelectedBg : (hover ? Color.FromArgb(249, 252, 255) : Theme.Surface);
            PlayBtn.OuterColor = inner;
            UseBtn.OuterColor = inner;
            PlayBtn.Invalidate();
            UseBtn.Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; UpdateChildBg(); Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; UpdateChildBg(); Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Back);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int rad = Theme.S(16);
            int lip = Theme.S(2);
            Rectangle lipR = new Rectangle(1, 1 + lip, Width - 3, Height - 3 - lip);
            Rectangle box = new Rectangle(1, 1, Width - 3, Height - 4 - lip);
            Color fill = Selected ? Theme.SelectedBg : (hover ? Color.FromArgb(249, 252, 255) : Theme.Surface);
            Color rim = Selected ? Theme.Blue : (hover ? Theme.Sky : Theme.Border);

            using (GraphicsPath lp = Theme.Round(lipR, rad))
            using (SolidBrush lb = new SolidBrush(Selected ? SkyTheme.Mix(Theme.Lip, Theme.Blue, 0.45) : SkyTheme.Alpha(160, Theme.Lip)))
                e.Graphics.FillPath(lb, lp);

            using (GraphicsPath cp = Theme.Round(box, rad))
            using (SolidBrush cb = new SolidBrush(fill))
            using (Pen ep = new Pen(rim, Selected ? 2.0f : 1.3f))
            {
                e.Graphics.FillPath(cb, cp);
                e.Graphics.DrawPath(ep, cp);
            }

            int pad = Theme.S(14);
            Color badgeCol = VoiceId.StartsWith("local:") ? Theme.Good : Theme.Blue;
            TextRenderer.DrawText(e.Graphics, BadgeText + (Selected ? "  •  AKTIF" : ""), Theme.Bold(7.5f),
                new Rectangle(pad, Theme.S(10), Width - pad * 2, Theme.S(16)), badgeCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, TitleText, Theme.Bold(10.2f),
                new Rectangle(pad, Theme.S(28), Width - pad * 2, Theme.S(22)), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, DescText, Theme.Font(8.4f),
                new Rectangle(pad, Theme.S(52), Width - pad * 2, Theme.S(36)), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // Meter gelombang mikrofon 12-band untuk uji mikrofon di Settings
    class MicWavePreview : Control
    {
        public float[] Bands = new float[12];
        public string Caption = "Klik 'Tes Mikrofon 3 Detik' lalu ucapkan satu kalimat.";
        public bool Recording;

        public MicWavePreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(72);
            BackColor = Theme.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Surface);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath p = Theme.Round(r, Theme.S(14)))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(243, 248, 255)))
            using (Pen pen = new Pen(Recording ? Theme.Blue : Theme.Border, 1.3f))
            { e.Graphics.FillPath(b, p); e.Graphics.DrawPath(pen, p); }

            int n = Bands != null && Bands.Length > 0 ? Bands.Length : 12;
            float areaW = Math.Min(Theme.S(240), Width * 0.36f);
            float step = areaW / n;
            float midY = Height / 2f;
            for (int i = 0; i < n; i++)
            {
                float v = Bands != null && i < Bands.Length ? Bands[i] : 0.12f;
                if (Recording && v < 0.15f) v = 0.25f + (i % 3) * 0.18f;
                float bh = Math.Max(Theme.S(6), v * (Height * 0.58f));
                float bx = Theme.S(18) + i * step;
                Color col = SkyTheme.Mix(Theme.Blue, Theme.Blush, i / (double)Math.Max(1, n - 1));
                float bw = Math.Max(4f, step * 0.54f);
                using (GraphicsPath bp = SkyTheme.Round(bx, midY - bh / 2f, bw, bh, bw / 2f))
                using (SolidBrush bb = new SolidBrush(col))
                    e.Graphics.FillPath(bb, bp);
            }

            int tx = (int)areaW + Theme.S(28);
            TextRenderer.DrawText(e.Graphics, Caption, Theme.Semi(9f),
                new Rectangle(tx, Theme.S(8), Width - tx - Theme.S(16), Height - Theme.S(16)),
                Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // Pemilih dropdown kapsul membulat (menggantikan ComboBox kotak kaku WinForms)
    class RoundedCombo : Control
    {
        readonly List<string> items = new List<string>();
        bool hover;

        public RoundedCombo(IEnumerable<string> choices = null)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(34);
            Cursor = Cursors.Hand;
            Font = Theme.Font(9.5f);
            BackColor = Color.White;
            if (choices != null) items.AddRange(choices);
        }

        public void AddChoice(string item)
        {
            if (!string.IsNullOrEmpty(item) && !items.Contains(item)) items.Add(item);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (items.Count == 0) return;
            ContextMenuStrip menu = new ContextMenuStrip { Font = Theme.Font(9.5f), ShowImageMargin = false };
            foreach (string choice in items)
            {
                string val = choice;
                ToolStripMenuItem mi = new ToolStripMenuItem(val);
                if (string.Equals(val, Text, StringComparison.OrdinalIgnoreCase))
                    mi.Font = Theme.Bold(9.5f);
                mi.Click += delegate { Text = val; Invalidate(); };
                menu.Items.Add(mi);
            }
            menu.Show(this, new Point(Theme.S(4), Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color outer = Parent is CloudCard ? ((CloudCard)Parent).InnerColor
                        : (Parent != null ? Parent.BackColor : Theme.Surface);
            e.Graphics.Clear(outer);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath p = Theme.Round(r, r.Height / 2))
            using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(248, 251, 255) : Color.White))
            using (Pen pen = new Pen(hover ? Theme.Sky : Theme.Border, 1.3f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }

            Rectangle tr = new Rectangle(Theme.S(14), 0, Width - Theme.S(38), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, tr, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Ikon chevron halus di sisi kanan kapsul
            float cx = Width - Theme.S(18), cy = Height / 2f;
            using (Pen ch = new Pen(Theme.Muted, 1.8f))
            {
                ch.StartCap = ch.EndCap = LineCap.Round;
                e.Graphics.DrawLine(ch, cx - 4f, cy - 2f, cx, cy + 2.5f);
                e.Graphics.DrawLine(ch, cx, cy + 2.5f, cx + 4f, cy - 2f);
            }
        }
    }

    // Kotak teks dengan bingkai membulat halus (menggantikan kotak hitam FixedSingle Win95)
    class RoundedInput : Panel
    {
        public readonly TextBox Inner;

        public RoundedInput(bool multiline = false)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Height = multiline ? Theme.S(120) : Theme.S(34);
            Padding = new Padding(Theme.S(10), Theme.S(6), Theme.S(10), Theme.S(6));

            Inner = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ForeColor = Theme.Text,
                Font = multiline ? new Font("Consolas", 9.5f) : Theme.Font(9.8f),
                Multiline = multiline,
                Dock = DockStyle.Fill
            };
            if (multiline)
            {
                Inner.ScrollBars = ScrollBars.Vertical;
                Inner.AcceptsReturn = true;
            }
            Inner.GotFocus += (s, e) => Invalidate();
            Inner.LostFocus += (s, e) => Invalidate();
            Controls.Add(Inner);
        }

        public override string Text
        {
            get { return Inner.Text; }
            set { Inner.Text = value; }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color outer = Parent is CloudCard ? ((CloudCard)Parent).InnerColor
                        : (Parent != null ? Parent.BackColor : Theme.Surface);
            e.Graphics.Clear(outer);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            int rad = Inner.Multiline ? Theme.S(12) : r.Height / 2;
            using (GraphicsPath p = Theme.Round(r, rad))
            using (SolidBrush b = new SolidBrush(Color.White))
            using (Pen pen = new Pen(Inner.Focused ? Theme.Blue : Theme.Border, Inner.Focused ? 1.7f : 1.2f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }
        }
    }

    class ConfigStore
    {
        public string Root, Path;
        public Dictionary<string, object> Data = new Dictionary<string, object>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        public ConfigStore()
        {
            string exeDir = System.IO.Path.GetDirectoryName(typeof(ConfigStore).Assembly.Location);
            Root = (string.IsNullOrEmpty(exeDir) ? AppDomain.CurrentDomain.BaseDirectory : exeDir)
                   .TrimEnd(System.IO.Path.DirectorySeparatorChar);
            if (new DirectoryInfo(Root).Name.Equals("settings", StringComparison.OrdinalIgnoreCase))
                Root = Directory.GetParent(Root).FullName;
            Path = System.IO.Path.Combine(Root, "config.json");
        }

        public void Load()
        {
            if (!File.Exists(Path)) { Data = new Dictionary<string, object>(); return; }
            Data = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path, Encoding.UTF8));
            if (Data == null) Data = new Dictionary<string, object>();
        }

        public string String(string key, string fallback = "")
        {
            object v;
            return Data.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : fallback;
        }

        public bool Bool(string key, bool fallback)
        {
            object v;
            if (!Data.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v;
            string s = Convert.ToString(v).ToLowerInvariant();
            return !(s == "false" || s == "0" || s == "off" || s == "no");
        }

        public Dictionary<string, object> Section(string key)
        {
            object v;
            return Data.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        }

        public void Save()
        {
            string text = PrettyJson(Data) + Environment.NewLine, temp = Path + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(Path)) File.Copy(Path, Path + ".bak", true);
            if (File.Exists(Path)) File.Replace(temp, Path, null); else File.Move(temp, Path);
        }

        static string PrettyJson(object value)
        {
            JavaScriptSerializer j = new JavaScriptSerializer();
            string raw = j.Serialize(value);
            StringBuilder s = new StringBuilder();
            bool quote = false, escape = false;
            int indent = 0;
            foreach (char c in raw)
            {
                if (quote)
                {
                    s.Append(c);
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') quote = false;
                    continue;
                }
                if (c == '"') { quote = true; s.Append(c); }
                else if (c == '{' || c == '[') { s.Append(c).AppendLine(); indent++; s.Append(' ', indent * 2); }
                else if (c == '}' || c == ']') { s.AppendLine(); indent--; s.Append(' ', indent * 2).Append(c); }
                else if (c == ',') { s.Append(c).AppendLine().Append(' ', indent * 2); }
                else if (c == ':') s.Append(": ");
                else s.Append(c);
            }
            return s.ToString();
        }
    }

    // Halaman konten dengan header yang mengatur tingginya secara otomatis (bebas terpotong pada DPI tinggi)
    class Page : Panel
    {
        public FlowLayoutPanel Body;

        public Page(string title, string subtitle)
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Back;
            AutoScroll = false;

            Panel header = new Panel { Dock = DockStyle.Top, Height = Theme.S(72), BackColor = Theme.Back };
            Label h = new Label
            {
                Text = title,
                UseMnemonic = false,
                ForeColor = Theme.Text,
                BackColor = Theme.Back,
                Font = Theme.Bold(18f),
                AutoSize = true,
                Location = new Point(Theme.S(2), Theme.S(2))
            };
            Label sub = new Label
            {
                Text = subtitle,
                UseMnemonic = false,
                ForeColor = Theme.Muted,
                BackColor = Theme.Back,
                Font = Theme.Semi(9.2f),
                AutoSize = true,
                Location = new Point(Theme.S(4), Theme.S(40))
            };
            header.Controls.Add(h);
            header.Controls.Add(sub);

            Body = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Back,
                Padding = new Padding(Theme.S(2), Theme.S(4), Theme.S(12), Theme.S(20))
            };
            Body.SizeChanged += delegate { FitChildren(); };

            Controls.Add(Body);
            Controls.Add(header);
        }

        public void FitChildren()
        {
            int w = Math.Max(320, Body.ClientSize.Width - Theme.S(24));
            foreach (Control c in Body.Controls)
                if (!(c is PillButton)) c.Width = w;
        }
    }

    // Tombol kontrol jendela (Minimize & Close) tanpa kotak abu-abu kaku
    class WindowCtrlBtn : Control
    {
        public bool Danger;
        bool hover;

        public WindowCtrlBtn(string symbol, bool danger)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = symbol;
            Danger = danger;
            Size = new Size(Theme.S(32), Theme.S(32));
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Salin gradasi langit dari topbar induk agar menyatu sempurna
            if (Parent != null)
            {
                using (LinearGradientBrush sky = new LinearGradientBrush(
                           new Rectangle(-Left, -Top, Math.Max(1, Parent.Width), Math.Max(1, Parent.Height)),
                           SkyTheme.SkyTop, SkyTheme.Mix(SkyTheme.SkyMid, Color.FromArgb(148, 195, 238), 0.5), 0f))
                    e.Graphics.FillRectangle(sky, ClientRectangle);
            }
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            Color fill = hover ? (Danger ? Theme.Bad : Color.FromArgb(95, 255, 255, 255))
                               : Color.FromArgb(48, 255, 255, 255);
            using (SolidBrush b = new SolidBrush(fill))
                e.Graphics.FillEllipse(b, r);
            TextRenderer.DrawText(e.Graphics, Text, Theme.Semi(9.5f), r, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    class SettingsForm : Form
    {
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string command, StringBuilder result, int length, IntPtr callback);

        readonly ConfigStore store = new ConfigStore();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
        Panel content, sidebar, topbar;
        MascotStageBanner mascotBanner;
        Label status;
        readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
        readonly Dictionary<string, Control> fields = new Dictionary<string, Control>();
        readonly List<NavItem> nav = new List<NavItem>();
        readonly List<string> pageOrder = new List<string>();

        DataGridView apps, folders, hotkeys, moods, modes, schedule;
        TextBox deadlines, notes, rawJson, diagnostics;

        // Personality Studio
        string selectedPreset = "santai";
        readonly Dictionary<string, PresetTile> presetCards = new Dictionary<string, PresetTile>();
        SkySlider warmthSlider, lengthSlider, askSlider, humorSlider;
        readonly List<RuleChip> ruleChips = new List<RuleChip>();
        RoundedInput customRuleInput, personaEditor, personaTestPrompt;
        Label personaTestReply;
        bool syncingPersona;

        // Voice Playground
        readonly Dictionary<string, VoiceTile> voiceCards = new Dictionary<string, VoiceTile>();
        RoundedInput voiceSampleBox;
        MicWavePreview micWave;
        RoundedCombo chatModelCombo;

        // Memory Studio
        FlowLayoutPanel memoryListPanel;
        RoundedCombo memoryKindBox;
        RoundedInput memoryNewBox;
        Label memorySummaryLabel;

        public SettingsForm()
        {
            Theme.DetectDpi();
            AutoScaleMode = AutoScaleMode.None;   // Kita skalakan sendiri secara eksplisit & presisi dengan Theme.S(...)

            Text = "Friday Studio — Settings";
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int targetW = Math.Min(Theme.S(1140), wa.Width - Theme.S(40));
            int targetH = Math.Min(Theme.S(780), wa.Height - Theme.S(36));
            Size = new Size(targetW, targetH);
            MinimumSize = new Size(Math.Min(Theme.S(960), targetW), Math.Min(Theme.S(640), targetH));

            FormBorderStyle = FormBorderStyle.None;
            BackColor = Theme.Back;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;
            MascotAvatar.EnsureAssets(store.Root);
            try { Icon = new Icon(System.IO.Path.Combine(store.Root, "friday.ico")); } catch { }
            BuildChrome();
            BuildPages();
            LoadAll();
            ApplyDwm();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyDwm();
            ShowPage("Personality");
            Task t1 = RefreshOllamaModelsAsync();
            Task t2 = RefreshMemoriesAsync();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            mciSendString("close preview", null, 0, IntPtr.Zero);
            base.OnFormClosed(e);
        }

        void ApplyDwm()
        {
            try { int corner = 2; DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4); }
            catch { }
        }

        void BuildChrome()
        {
            int topH = Theme.S(54);
            topbar = new Panel { Dock = DockStyle.Top, Height = topH, BackColor = SkyTheme.SkyTop };
            topbar.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using (LinearGradientBrush sky = new LinearGradientBrush(topbar.ClientRectangle,
                           SkyTheme.SkyTop, SkyTheme.Mix(SkyTheme.SkyMid, Color.FromArgb(148, 195, 238), 0.5), 0f))
                    e.Graphics.FillRectangle(sky, topbar.ClientRectangle);

                float cy = topbar.Height / 2f;
                SkyTheme.DrawSparkle(e.Graphics, Theme.S(24), cy, Theme.S(7), Color.White);

                // Gambar judul & subjudul langsung di canvas gradasi (anti tabrakan DPI & tanpa kotak latar!)
                using (Font fTitle = Theme.Bold(12.5f))
                using (Font fSub = Theme.Semi(9f))
                {
                    Size szTitle = TextRenderer.MeasureText(e.Graphics, "Friday Studio", fTitle);
                    int titleX = Theme.S(38);
                    TextRenderer.DrawText(e.Graphics, "Friday Studio", fTitle,
                        new Rectangle(titleX, 0, szTitle.Width + Theme.S(8), topbar.Height),
                        Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                    int dotX = titleX + szTitle.Width + Theme.S(10);
                    using (SolidBrush sep = new SolidBrush(Color.FromArgb(165, 255, 255, 255)))
                        e.Graphics.FillEllipse(sep, dotX, cy - 2f, 4f, 4f);

                    TextRenderer.DrawText(e.Graphics, "Teman AI Lokal & Kontrol Laptop", fSub,
                        new Rectangle(dotX + Theme.S(14), 0, Theme.S(360), topbar.Height),
                        Color.FromArgb(236, 246, 255),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                using (Pen div = new Pen(Color.FromArgb(95, 255, 255, 255), 1f))
                    e.Graphics.DrawLine(div, 0, topbar.Height - 1, topbar.Width, topbar.Height - 1);
            };
            topbar.MouseDown += Drag;

            WindowCtrlBtn close = new WindowCtrlBtn("✕", true);
            WindowCtrlBtn min = new WindowCtrlBtn("—", false);
            close.Click += delegate { Close(); };
            min.Click += delegate { WindowState = FormWindowState.Minimized; };
            int btnY = (topH - close.Height) / 2;
            close.Location = new Point(Width - Theme.S(46), btnY);
            min.Location = new Point(Width - Theme.S(86), btnY);
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            min.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            topbar.Controls.Add(close);
            topbar.Controls.Add(min);
            Controls.Add(topbar);

            int sideW = Theme.S(246);
            sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = sideW,
                BackColor = Theme.Sidebar,
                Padding = new Padding(Theme.S(12), Theme.S(12), Theme.S(12), Theme.S(10))
            };
            sidebar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(Theme.Border, 1.2f))
                    e.Graphics.DrawLine(p, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
            };

            mascotBanner = new MascotStageBanner { Dock = DockStyle.Top };
            Panel spacer = new Panel { Dock = DockStyle.Top, Height = Theme.S(10), BackColor = Theme.Sidebar };

            FlowLayoutPanel menu = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Theme.Sidebar
            };

            var items = new[]
            {
                new { Key = "Personality",    Label = "Personality & Gaya",   Dot = Theme.Blush },
                new { Key = "Voice",          Label = "Suara & Mikrofon",     Dot = Theme.Blue },
                new { Key = "Memory",         Label = "Memori & Fakta",       Dot = Theme.Good },
                new { Key = "General",        Label = "Identitas & Lokasi",   Dot = Theme.Sky },
                new { Key = "Listening",      Label = "Kata Panggil",         Dot = Theme.Sky },
                new { Key = "Conversation",   Label = "Model & Obrolan",      Dot = Theme.Blue },
                new { Key = "Appearance",     Label = "Tampilan & Maskot",    Dot = Theme.Warn },
                new { Key = "Behavior",       Label = "Perilaku & Fokus",     Dot = Theme.Warn },
                new { Key = "Apps & folders", Label = "Aplikasi & Pintasan",  Dot = Theme.Sky },
                new { Key = "Schedule",       Label = "Jadwal Kuliah",        Dot = Theme.Good },
                new { Key = "Data",           Label = "Tugas & Catatan",      Dot = Theme.Blush },
                new { Key = "Diagnostics",    Label = "Cek Kesehatan",        Dot = Theme.Good },
                new { Key = "Advanced",       Label = "JSON Lanjutan",        Dot = Theme.Muted },
            };

            menu.SizeChanged += delegate
            {
                int itemW = Math.Max(140, menu.ClientSize.Width - Theme.S(4));
                foreach (Control c in menu.Controls) c.Width = itemW;
            };

            foreach (var it in items)
            {
                string key = it.Key;
                pageOrder.Add(key);
                NavItem b = new NavItem { Text = it.Label, DotColor = it.Dot, Width = sideW - Theme.S(28) };
                b.Click += delegate { ShowPage(key); };
                nav.Add(b);
                menu.Controls.Add(b);
            }

            sidebar.Controls.Add(menu);
            sidebar.Controls.Add(spacer);
            sidebar.Controls.Add(mascotBanner);
            Controls.Add(sidebar);

            int botH = Theme.S(64);
            Panel bottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = botH,
                BackColor = Theme.Surface,
                Padding = new Padding(Theme.S(22), Theme.S(12), Theme.S(22), Theme.S(12))
            };
            bottom.Paint += (s, e) =>
            {
                using (Pen p = new Pen(Theme.Border, 1.2f))
                    e.Graphics.DrawLine(p, 0, 0, bottom.Width, 0);
            };

            status = new Label
            {
                Text = "Siap diatur",
                UseMnemonic = false,
                ForeColor = Theme.Muted,
                BackColor = Theme.Surface,
                Font = Theme.Semi(9f),
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };

            PillButton restart = new PillButton
            {
                Text = "Simpan & Restart Friday",
                Width = Theme.S(204),
                Dock = DockStyle.Right,
                Primary = true,
                OuterColor = Theme.Surface
            };
            restart.Click += delegate { if (SaveAll()) RestartFriday(); };
            Panel gap = new Panel { Width = Theme.S(10), Dock = DockStyle.Right, BackColor = Theme.Surface };
            PillButton save = new PillButton
            {
                Text = "Simpan",
                Width = Theme.S(112),
                Dock = DockStyle.Right,
                OuterColor = Theme.Surface
            };
            save.Click += delegate { SaveAll(); };

            bottom.Controls.Add(status);
            bottom.Controls.Add(save);
            bottom.Controls.Add(gap);
            bottom.Controls.Add(restart);
            Controls.Add(bottom);

            content = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(Theme.S(28), Theme.S(18), Theme.S(20), Theme.S(8)),
                BackColor = Theme.Back
            };
            Controls.Add(content);
            content.BringToFront();
        }

        void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); }
        }

        void BuildPages()
        {
            AddPage("Personality", "Personality & Gaya Bicara", "Bentuk kepribadian, kehangatan, panjang jawaban, dan uji langsung balasan Friday.");
            AddPage("Voice", "Suara & Mikrofon", "Pilih karakter suara Friday, dengar contohnya langsung, dan tes tangkapan mikrofonmu.");
            AddPage("Memory", "Memori & Fakta Lokal", "Lihat, tambah, atau hapus fakta yang diingat Friday tentangmu di friday.db.");
            AddPage("General", "Identitas & Lokasi", "Nama panggilan, koordinat cuaca, dan folder proyek utama.");
            AddPage("Listening", "Kata Panggil & Perintah", "Pengenalan nama offline (Vosk) dan model Whisper perintah Bahasa Inggris.");
            AddPage("Conversation", "Model & Obrolan", "Model Ollama lokal, model gambar, privasi log, dan manajemen memori RAM.");
            AddPage("Appearance", "Tampilan & Maskot", "Posisi maskot melayang (Orb), notifikasi kapsul clipboard, dan peringatan sistem.");
            AddPage("Behavior", "Perilaku & Jam Tenang", "Tawaran bantuan proaktif, pengingat istirahat, dan penutupan aplikasi otomatis.");
            AddPage("Apps & folders", "Aplikasi, Folder & Pintasan", "Daftar program, folder semester, kombinasi Ctrl+Alt, suasana musik, dan mode fokus.");
            AddPage("Schedule", "Jadwal Kuliah", "Jadwal mingguan untuk sapaan briefing dan pengingat 15 menit sebelum kelas.");
            AddPage("Data", "Tugas & Catatan Pribadi", "Daftar deadline (tugas.txt) dan catatan cepat (catatan.txt) yang disimpan lokal.");
            AddPage("Diagnostics", "Cek Kesehatan Instalasi", "Periksa paket Python, mikrofon, sisa RAM, Ollama, dan cache model tanpa memuatnya.");
            AddPage("Advanced", "Konfigurasi JSON Lanjutan", "Akses langsung ke config.json. JSON yang salah format otomatis ditolak sebelum merusak file.");

            BuildForms();
            BuildPersonalityStudio();
            BuildVoicePlayground();
            BuildMemoryStudio();
            BuildTables();
            BuildData();
            BuildDiagnostics();
        }

        void AddPage(string key, string title, string subtitle)
        {
            Page p = new Page(title, subtitle) { Visible = false };
            pages[key] = p;
            content.Controls.Add(p);
        }

        void ShowPage(string key)
        {
            foreach (KeyValuePair<string, Page> p in pages) p.Value.Visible = p.Key == key;
            for (int i = 0; i < nav.Count; i++) { nav[i].Selected = pageOrder[i] == key; nav[i].Invalidate(); }
            pages[key].BringToFront();
            pages[key].FitChildren();
        }

        CloudCard Card(Page p, string title, string hint, int logicalHeight = 76)
        {
            CloudCard card = new CloudCard
            {
                Height = Theme.S(logicalHeight),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            Label t = new Label
            {
                Text = title,
                UseMnemonic = false,
                ForeColor = Theme.Text,
                BackColor = Theme.Surface,
                Font = Theme.Semi(10.2f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(13))
            };
            Label h = new Label
            {
                Text = hint,
                UseMnemonic = false,
                ForeColor = Theme.Muted,
                BackColor = Theme.Surface,
                Font = Theme.Font(8.6f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(39))
            };
            card.Controls.Add(t);
            card.Controls.Add(h);
            p.Body.Controls.Add(card);
            return card;
        }

        Control TextField(Page p, string key, string title, string hint, string fallback = "", string[] choices = null)
        {
            CloudCard card = Card(p, title, hint);
            Control input;
            int boxW = Theme.S(272);
            if (choices != null)
            {
                RoundedCombo c = new RoundedCombo(choices);
                c.Tag = fallback;
                c.SetBounds(card.Width - boxW - Theme.S(20), Theme.S(20), boxW, Theme.S(34));
                c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                card.Controls.Add(c);
                fields[key] = c;
                input = c;
            }
            else
            {
                RoundedInput ri = new RoundedInput(false);
                ri.SetBounds(card.Width - boxW - Theme.S(20), Theme.S(20), boxW, Theme.S(34));
                ri.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                ri.Inner.Tag = fallback;
                card.Controls.Add(ri);
                fields[key] = ri.Inner;
                input = ri.Inner;
            }
            return input;
        }

        void ToggleField(Page p, string key, string title, string hint, bool fallback, bool textFlag = false)
        {
            CloudCard card = Card(p, title, hint);
            ToggleSwitch t = new ToggleSwitch
            {
                Tag = textFlag ? "flag" : "bool",
                Checked = fallback,
                Location = new Point(card.Width - Theme.S(68), Theme.S(24)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            card.Controls.Add(t);
            fields[key] = t;
        }

        // ---------- 1. PERSONALITY STUDIO ----------
        void BuildPersonalityStudio()
        {
            Page p = pages["Personality"];

            p.Body.Controls.Add(SectionLabel("1. Pilih Gaya Dasar Kepribadian"));

            // TableLayoutPanel 4 kolom proporsional: selalu rata sempurna & teks tidak pernah kepotong
            TableLayoutPanel presetGrid = new TableLayoutPanel
            {
                ColumnCount = 4,
                RowCount = 1,
                Height = Theme.S(112),
                Width = Theme.S(780),
                BackColor = Theme.Back,
                Margin = new Padding(0, 0, 0, Theme.S(12))
            };
            for (int c = 0; c < 4; c++)
                presetGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            presetGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var presets = new[]
            {
                new { Id = "santai",  Title = "Teman Santai",      Sub = "Hangat, akrab, bahasa lisan apa adanya.",     W = 55, L = 50, A = 35, H = 50, Col = Theme.Blue },
                new { Id = "empatik", Title = "Pendengar Empatik", Sub = "Lembut, tenang, menemani tanpa menggurui.",   W = 88, L = 55, A = 20, H = 20, Col = Theme.Blush },
                new { Id = "fokus",   Title = "Partner Fokus",     Sub = "Lugas & suportif untuk kuliah dan tugas.",    W = 40, L = 25, A = 30, H = 25, Col = Theme.Good },
                new { Id = "jenaka",  Title = "Ceria & Playful",   Sub = "Ringan, pintar menyelipkan humor halus.",     W = 68, L = 50, A = 45, H = 82, Col = Theme.Warn },
            };

            for (int i = 0; i < presets.Length; i++)
            {
                var pr = presets[i];
                string pid = pr.Id, ptitle = pr.Title;
                int pw = pr.W, pl = pr.L, pa = pr.A, ph = pr.H;
                PresetTile tile = new PresetTile(pr.Title, pr.Sub, pr.Col)
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(i == 0 ? 0 : Theme.S(5), 0, i == 3 ? 0 : Theme.S(5), 0)
                };
                tile.Click += delegate
                {
                    SelectPresetCard(pid);
                    syncingPersona = true;
                    warmthSlider.Value = pw; lengthSlider.Value = pl; askSlider.Value = pa; humorSlider.Value = ph;
                    syncingPersona = false;
                    RebuildPersonaDraft();
                    mascotBanner.Mood = pid == "jenaka" ? MascotMood.Happy : MascotMood.Listening;
                    mascotBanner.SubtitleText = "Gaya: " + ptitle;
                    mascotBanner.Invalidate();
                };
                presetCards[pid] = tile;
                presetGrid.Controls.Add(tile, i, 0);
            }
            p.Body.Controls.Add(presetGrid);

            // Kartu 2: Slider Sifat
            CloudCard sliderCard = new CloudCard
            {
                Height = Theme.S(186),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(12))
            };
            Label slTitle = new Label
            {
                Text = "2. Racik Takaran Sifat",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Bold(10.2f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(13))
            };
            sliderCard.Controls.Add(slTitle);

            warmthSlider = AddTraitRow(sliderCard, Theme.S(44),  "Kehangatan",      "Lugas  ↔  Sangat Lembut", 55);
            lengthSlider = AddTraitRow(sliderCard, Theme.S(78),  "Panjang Balasan", "Singkat  ↔  Mengalir",    50);
            askSlider    = AddTraitRow(sliderCard, Theme.S(112), "Tanya Balik",     "Jarang  ↔  Aktif Menggali", 35);
            humorSlider  = AddTraitRow(sliderCard, Theme.S(146), "Gaya Humor",      "Serius  ↔  Suka Bercanda", 50);
            p.Body.Controls.Add(sliderCard);

            // Kartu 3: Chip Aturan & Kebiasaan Khusus
            CloudCard chipCard = new CloudCard
            {
                Height = Theme.S(172),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(12))
            };
            Label chTitle = new Label
            {
                Text = "3. Aturan & Kebiasaan Khusus (Klik chip untuk aktif / nonaktif)",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Bold(10.2f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(13))
            };
            FlowLayoutPanel chipFlow = new FlowLayoutPanel
            {
                Location = new Point(Theme.S(18), Theme.S(40)),
                Size = new Size(chipCard.Width - Theme.S(36), Theme.S(78)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Theme.Surface
            };

            var defaultChips = new[]
            {
                new { Label = "Jangan puitis / lebay",      Rule = "Hindari perumpamaan puitis, kalimat mutiara, atau gaya bahasa dramatis." },
                new { Label = "Tanpa saran kecuali diminta", Rule = "Saat dia curhat, dengarkan dulu dan jangan memberi solusi kecuali dia meminta saran." },
                new { Label = "Berani beda pendapat",        Rule = "Berani tidak setuju secara santai kalau idenya merugikan kesehatan atau kuliahnya." },
                new { Label = "Bantu latihan Inggris",       Rule = "Kalau dia mengajak latihan Bahasa Inggris, balas dalam Bahasa Inggris sehari-hari dan koreksi lembut bila salah." },
                new { Label = "Sebut panggilan akrab",       Rule = "Sesekali panggil namanya secara akrab, tapi jangan di setiap kalimat." },
            };
            foreach (var dc in defaultChips)
            {
                RuleChip rc = new RuleChip(dc.Label, dc.Rule, false);
                rc.Click += delegate { RebuildPersonaDraft(); };
                ruleChips.Add(rc);
                chipFlow.Controls.Add(rc);
            }

            int btnAddW = Theme.S(168);
            customRuleInput = new RoundedInput(false)
            {
                Location = new Point(Theme.S(18), Theme.S(124)),
                Size = new Size(chipCard.Width - Theme.S(46) - btnAddW, Theme.S(34)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            PillButton addRuleBtn = new PillButton
            {
                Text = "+ Tambah Aturan",
                OuterColor = Theme.Surface,
                Location = new Point(chipCard.Width - Theme.S(18) - btnAddW, Theme.S(123)),
                Size = new Size(btnAddW, Theme.S(35)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            addRuleBtn.Click += delegate
            {
                string r = customRuleInput.Text.Trim();
                if (r.Length == 0) return;
                RuleChip rc = new RuleChip(r.Length > 30 ? r.Substring(0, 30) + "…" : r, r, true);
                rc.Click += delegate { RebuildPersonaDraft(); };
                ruleChips.Add(rc);
                chipFlow.Controls.Add(rc);
                customRuleInput.Text = "";
                RebuildPersonaDraft();
            };
            chipCard.Controls.Add(chTitle);
            chipCard.Controls.Add(chipFlow);
            chipCard.Controls.Add(customRuleInput);
            chipCard.Controls.Add(addRuleBtn);
            p.Body.Controls.Add(chipCard);

            // Kartu 4: Editor knowledge/friday.md & Tes Balasan Ollama
            CloudCard editorCard = new CloudCard
            {
                Height = Theme.S(300),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(12))
            };
            Label edTitle = new Label
            {
                Text = "4. Isi Persona (knowledge/friday.md) & Coba Ajak Ngobrol",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Bold(10.2f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(13))
            };
            Label edHint = new Label
            {
                Text = "Tips: bekukan isi persona ini selama kamu mengumpulkan dataset fine-tuning agar gayanya konsisten.",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Muted,
                Font = Theme.Font(8.5f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(36))
            };
            personaEditor = new RoundedInput(true)
            {
                Location = new Point(Theme.S(18), Theme.S(60)),
                Size = new Size(editorCard.Width - Theme.S(36), Theme.S(134)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            int testBtnW = Theme.S(168);
            personaTestPrompt = new RoundedInput(false)
            {
                Location = new Point(Theme.S(18), Theme.S(204)),
                Size = new Size(editorCard.Width - Theme.S(46) - testBtnW, Theme.S(34)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            personaTestPrompt.Text = "Hari ini rasanya capek banget, padahal tugas masih numpuk.";

            PillButton testPersonaBtn = new PillButton
            {
                Text = "✦ Tes Balasan",
                Primary = true,
                OuterColor = Theme.Surface,
                Location = new Point(editorCard.Width - Theme.S(18) - testBtnW, Theme.S(203)),
                Size = new Size(testBtnW, Theme.S(36)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            personaTestReply = new Label
            {
                Text = "Klik '✦ Tes Balasan' untuk melihat contoh jawaban model Ollama dengan persona di atas.",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Blue,
                Font = Theme.Semi(9f),
                Location = new Point(Theme.S(20), Theme.S(246)),
                Size = new Size(editorCard.Width - Theme.S(40), Theme.S(44)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            testPersonaBtn.Click += async delegate { await TestPersonaAsync(testPersonaBtn); };

            editorCard.Controls.Add(edTitle);
            editorCard.Controls.Add(edHint);
            editorCard.Controls.Add(personaEditor);
            editorCard.Controls.Add(personaTestPrompt);
            editorCard.Controls.Add(testPersonaBtn);
            editorCard.Controls.Add(personaTestReply);
            p.Body.Controls.Add(editorCard);

            SelectPresetCard("santai");
        }

        SkySlider AddTraitRow(CloudCard parent, int y, string name, string rangeHint, int initial)
        {
            Label l = new Label
            {
                Text = name,
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Semi(9.3f),
                AutoSize = true,
                Location = new Point(Theme.S(18), y + Theme.S(4))
            };
            Label h = new Label
            {
                Text = rangeHint,
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Muted,
                Font = Theme.Font(8.4f),
                AutoSize = true,
                Location = new Point(Theme.S(156), y + Theme.S(5))
            };
            Label valLbl = new Label
            {
                Text = initial + "%",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Blue,
                Font = Theme.Bold(9f),
                Size = new Size(Theme.S(44), Theme.S(22)),
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(parent.Width - Theme.S(60), y + Theme.S(3)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            int sw = Theme.S(246);
            SkySlider s = new SkySlider
            {
                Value = initial,
                Location = new Point(parent.Width - sw - Theme.S(66), y),
                Width = sw,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            s.ValueChanged += delegate
            {
                valLbl.Text = s.Value + "%";
                if (!syncingPersona) RebuildPersonaDraft();
            };
            parent.Controls.Add(l);
            parent.Controls.Add(h);
            parent.Controls.Add(s);
            parent.Controls.Add(valLbl);
            return s;
        }

        void SelectPresetCard(string id)
        {
            selectedPreset = id;
            foreach (KeyValuePair<string, PresetTile> kv in presetCards)
            {
                kv.Value.Selected = kv.Key == id;
                kv.Value.Invalidate();
            }
        }

        string ControlText(string key, string fallback)
        {
            Control c;
            if (!fields.TryGetValue(key, out c) || c == null) return fallback;
            string t = c.Text.Trim();
            return t.Length > 0 ? t : fallback;
        }

        void RebuildPersonaDraft()
        {
            if (personaEditor == null) return;
            string aName = ControlText("assistant_name", "Friday");
            string uName = ControlText("user_name", "kamu");
            int w = warmthSlider.Value, l = lengthSlider.Value, a = askSlider.Value, h = humorSlider.Value;

            string intro = selectedPreset == "empatik" ? "Kamu pendengar yang tenang, lembut, dan penuh perhatian untuk " + uName + "."
                         : selectedPreset == "fokus"   ? "Kamu partner belajar dan produktivitas " + uName + " yang suportif, lugas, dan menjaga fokus."
                         : selectedPreset == "jenaka"  ? "Kamu teman ngobrol " + uName + " yang ceria, ringan, dan pintar menyelipkan humor halus di saat yang tepat."
                         : "Kamu teman ngobrol " + uName + " yang hangat, santai, dan apa adanya.";

            string tone = w >= 70 ? "Bahasa lisan sehari-hari yang lembut, hangat, dan penuh empati."
                        : w <= 30 ? "Bahasa lisan yang lugas, jujur, dan tidak bertele-tele."
                        : "Bahasa lisan yang sederhana dan santai, seperti teman. Kalimatnya utuh dan masuk akal.";
            string len  = l <= 35 ? "Jawab singkat satu sampai dua kalimat saja, kecuali dia minta penjelasan panjang."
                        : l >= 70 ? "Boleh menjawab agak mengalir dua sampai empat kalimat kalau topiknya seru, tetap enak didengar."
                        : "Panjang balasan secukupnya (biasanya satu sampai tiga kalimat), boleh lebih panjang kalau diminta.";
            string ask  = a <= 35 ? "Jarang menutup dengan pertanyaan; cukup tanggapi dengan tulus supaya dia tidak merasa diinterogasi."
                        : a >= 70 ? "Sesekali boleh bertanya balik yang relevan untuk menggali ceritanya, tapi jangan di setiap giliran."
                        : "Tidak semua balasan harus diakhiri pertanyaan.";
            string hum  = h <= 30 ? "Jaga nada tetap tenang dan serius; hindari candaan kecuali dia bercanda duluan."
                        : h >= 65 ? "Boleh menyelipkan candaan ringan saat suasana santai, tetapi jangan tertawa atau bercanda saat dia sedang berat."
                        : "Jangan tertawa atau bercanda saat dia sedang berat.";

            List<string> lines = new List<string>
            {
                "Pakai \"aku\" dan \"kamu\". Jangan pakai \"kau\", \"Anda\", atau menyebut " + uName + " sebagai \"dia\".",
                tone,
                "Jawab hal yang dia katakan. Jangan membicarakan dirimu kecuali ditanya.",
                "Kalau dia sedih atau kena musibah, ikut prihatin dengan kata-kata biasa dan temani. Jangan bilang kamu juga sedih, jangan menasihati kalau tidak diminta.",
                hum,
                len,
                ask,
                "Kamu tidak ingat obrolan lain selain yang tertulis di sini. Kalau ditanya soal yang tidak ada, bilang kamu tidak ingat. Jangan mengarang.",
                "Kamu AI. Jujur soal itu kalau ditanya sungguh-sungguh.",
                aName + " itu namamu. Nama dia " + uName + ".",
                "Kamu tidak punya hobi, masa lalu, atau kegiatan sendiri. Jangan mengaku suka game, anime, atau semacamnya."
            };
            foreach (RuleChip chip in ruleChips)
                if (chip.Active && !lines.Contains(chip.RuleText)) lines.Add(chip.RuleText);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Namamu " + aName + ". " + intro + " Bicaralah langsung kepadanya.");
            sb.AppendLine();
            foreach (string b in lines) sb.AppendLine("- " + b);
            personaEditor.Text = sb.ToString().TrimEnd();
        }

        // ---------- 2. VOICE & MICROPHONE PLAYGROUND ----------
        void BuildVoicePlayground()
        {
            Page p = pages["Voice"];

            CloudCard sampleCard = new CloudCard
            {
                Height = Theme.S(96),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(12))
            };
            Label sl = new Label
            {
                Text = "Kalimat Uji Suara — klik '▶ Dengar' di kartu suara mana saja untuk mencobanya",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Bold(9.8f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(13))
            };
            voiceSampleBox = new RoundedInput(false)
            {
                Location = new Point(Theme.S(18), Theme.S(44)),
                Size = new Size(sampleCard.Width - Theme.S(36), Theme.S(34)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            voiceSampleBox.Text = "Halo! Aku Friday, siap menemani kamu ngobrol atau ngerjain tugas hari ini.";
            sampleCard.Controls.Add(sl);
            sampleCard.Controls.Add(voiceSampleBox);
            p.Body.Controls.Add(sampleCard);

            p.Body.Controls.Add(SectionLabel("Pilih Karakter Suara Mode Bicara (Indonesia) & Perintah (Inggris)"));

            TableLayoutPanel grid = new TableLayoutPanel
            {
                ColumnCount = 3,
                RowCount = 2,
                Height = Theme.S(278),
                Width = Theme.S(780),
                BackColor = Theme.Back,
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            for (int c = 0; c < 3; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            for (int r = 0; r < 2; r++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            var voices = new[]
            {
                new { Id = "local:F1",          Title = "Supertonic F1",     Badge = "LOKAL · OBROLAN",   Lang = "id", Desc = "Suara perempuan offline cepat tanpa internet." },
                new { Id = "local:M1",          Title = "Supertonic M1",     Badge = "LOKAL · OBROLAN",   Lang = "id", Desc = "Suara laki-laki offline lokal di laptop." },
                new { Id = "id-ID-GadisNeural", Title = "Gadis Neural (ID)", Badge = "ONLINE · OBROLAN",  Lang = "id", Desc = "Logat Indonesia perempuan natural (edge-tts)." },
                new { Id = "id-ID-ArdiNeural",  Title = "Ardi Neural (ID)",  Badge = "ONLINE · OBROLAN",  Lang = "id", Desc = "Logat Indonesia laki-laki ramah (edge-tts)." },
                new { Id = "en-GB-SoniaNeural", Title = "Sonia Neural (UK)", Badge = "ONLINE · PERINTAH", Lang = "en", Desc = "Suara Inggris aksen British khas Friday." },
                new { Id = "en-US-JennyNeural", Title = "Jenny Neural (US)", Badge = "ONLINE · PERINTAH", Lang = "en", Desc = "Suara Inggris aksen US yang ringan." },
            };

            for (int i = 0; i < voices.Length; i++)
            {
                var v = voices[i];
                string vid = v.Id, vlang = v.Lang, vtitle = v.Title;
                int col = i % 3, row = i / 3;
                VoiceTile vt = new VoiceTile(v.Id, v.Badge, v.Title, v.Desc, v.Lang)
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(col == 0 ? 0 : Theme.S(5), row == 0 ? 0 : Theme.S(5),
                                         col == 2 ? 0 : Theme.S(5), row == 1 ? 0 : Theme.S(5))
                };
                vt.PlayBtn.Click += async delegate { await PreviewVoiceAsync(vid, vlang, vt.PlayBtn); };
                vt.UseBtn.Click += delegate { ApplyVoiceSelection(vid, vtitle); };
                voiceCards[vid] = vt;
                grid.Controls.Add(vt, col, row);
            }
            p.Body.Controls.Add(grid);

            // Uji Mikrofon & Whisper
            CloudCard micCard = new CloudCard
            {
                Height = Theme.S(146),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(12))
            };
            Label ml = new Label
            {
                Text = "Tes Tangkapan Mikrofon & Whisper (3 Detik)",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Bold(10.2f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(15))
            };
            int micBtnW = Theme.S(204);
            PillButton micBtn = new PillButton
            {
                Text = "● Tes Mikrofon 3 Detik",
                Primary = true,
                OuterColor = Theme.Surface,
                Location = new Point(micCard.Width - Theme.S(18) - micBtnW, Theme.S(11)),
                Size = new Size(micBtnW, Theme.S(35)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            micWave = new MicWavePreview
            {
                Location = new Point(Theme.S(18), Theme.S(54)),
                Size = new Size(micCard.Width - Theme.S(36), Theme.S(74)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            micBtn.Click += async delegate { await TestMicrophoneAsync(micBtn); };
            micCard.Controls.Add(ml);
            micCard.Controls.Add(micBtn);
            micCard.Controls.Add(micWave);
            p.Body.Controls.Add(micCard);
        }

        void ApplyVoiceSelection(string voiceId, string label)
        {
            if (voiceId.StartsWith("local:"))
            {
                string code = voiceId.Substring(6);
                fields["local_voice"].Text = code;
                status.Text = "Suara mode bicara diatur ke " + label + " (klik Simpan untuk menyimpan).";
            }
            else if (voiceId.StartsWith("id-ID-"))
            {
                fields["local_voice"].Text = "off";
                fields["chat_voice"].Text = voiceId;
                status.Text = "Suara mode bicara diatur ke " + label + " online (local_voice = off).";
            }
            else
            {
                fields["voice"].Text = voiceId;
                status.Text = "Suara perintah Inggris diatur ke " + label + ".";
            }
            HighlightActiveVoices();
        }

        void HighlightActiveVoices()
        {
            string local = ControlText("local_voice", "F1");
            string chatV = ControlText("chat_voice", "id-ID-GadisNeural");
            string cmdV = ControlText("voice", "en-GB-SoniaNeural");
            string activeTalk = local.Equals("off", StringComparison.OrdinalIgnoreCase) ? chatV : ("local:" + local);
            foreach (KeyValuePair<string, VoiceTile> kv in voiceCards)
            {
                kv.Value.Selected = kv.Key.Equals(activeTalk, StringComparison.OrdinalIgnoreCase)
                                 || kv.Key.Equals(cmdV, StringComparison.OrdinalIgnoreCase);
                kv.Value.Invalidate();
            }
        }

        // ---------- 3. MEMORY STUDIO (friday.db) ----------
        void BuildMemoryStudio()
        {
            Page p = pages["Memory"];

            CloudCard addCard = new CloudCard
            {
                Height = Theme.S(98),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(12))
            };
            Label al = new Label
            {
                Text = "Tambah Fakta Manual ke Ingatan Friday (memory/friday.db)",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Bold(10f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(13))
            };
            int kindW = Theme.S(142), saveBtnW = Theme.S(154);
            memoryKindBox = new RoundedCombo(new[] { "diminta", "semantik", "episodik", "hubungan", "prosedur" })
            {
                Text = "diminta",
                Location = new Point(Theme.S(18), Theme.S(44)),
                Width = kindW
            };

            memoryNewBox = new RoundedInput(false)
            {
                Location = new Point(Theme.S(28) + kindW, Theme.S(44)),
                Size = new Size(addCard.Width - kindW - saveBtnW - Theme.S(56), Theme.S(34)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            PillButton addBtn = new PillButton
            {
                Text = "+ Simpan Fakta",
                Primary = true,
                OuterColor = Theme.Surface,
                Location = new Point(addCard.Width - Theme.S(18) - saveBtnW, Theme.S(43)),
                Size = new Size(saveBtnW, Theme.S(35)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            addBtn.Click += async delegate
            {
                string txt = memoryNewBox.Text.Trim();
                if (txt.Length == 0) return;
                memoryNewBox.Text = "";
                await RunStudioHelperAsync("memory-add", memoryKindBox.Text, txt);
                await RefreshMemoriesAsync();
            };
            addCard.Controls.Add(al);
            addCard.Controls.Add(memoryKindBox);
            addCard.Controls.Add(memoryNewBox);
            addCard.Controls.Add(addBtn);
            p.Body.Controls.Add(addCard);

            Panel bar = new Panel { Height = Theme.S(38), Width = Theme.S(780), BackColor = Theme.Back, Margin = new Padding(0, 0, 0, Theme.S(6)) };
            memorySummaryLabel = new Label
            {
                Text = "Memuat ingatan...",
                UseMnemonic = false,
                BackColor = Theme.Back,
                ForeColor = Theme.Muted,
                Font = Theme.Semi(9.2f),
                AutoSize = true,
                Location = new Point(Theme.S(4), Theme.S(9))
            };
            int relW = Theme.S(126);
            PillButton reloadBtn = new PillButton
            {
                Text = "↻ Segarkan",
                OuterColor = Theme.Back,
                Location = new Point(bar.Width - relW, Theme.S(2)),
                Size = new Size(relW, Theme.S(33)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            reloadBtn.Click += async delegate { await RefreshMemoriesAsync(); };
            bar.Controls.Add(memorySummaryLabel);
            bar.Controls.Add(reloadBtn);
            p.Body.Controls.Add(bar);

            memoryListPanel = new FlowLayoutPanel
            {
                Width = Theme.S(780),
                Height = Theme.S(380),
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Back
            };
            memoryListPanel.SizeChanged += delegate
            {
                int w = Math.Max(300, memoryListPanel.ClientSize.Width - Theme.S(24));
                foreach (Control c in memoryListPanel.Controls) c.Width = w;
            };
            p.Body.Controls.Add(memoryListPanel);
        }

        Label SectionLabel(string text)
        {
            return new Label
            {
                Text = text,
                UseMnemonic = false,
                BackColor = Theme.Back,
                ForeColor = Theme.Text,
                Font = Theme.Bold(10.2f),
                AutoSize = true,
                Margin = new Padding(Theme.S(2), Theme.S(4), 0, Theme.S(6))
            };
        }

        // ---------- FORM KONFIGURASI STANDAR ----------
        void BuildForms()
        {
            Page g = pages["General"];
            Control aBox = TextField(g, "assistant_name", "Nama Asisten", "Kata panggil di Vosk dan nama di header obrolan.", "Friday");
            TextField(g, "user_name", "Namamu", "Cara Friday menyapa dan memanggilmu.");
            aBox.TextChanged += delegate { mascotBanner.AssistantTitle = ControlText("assistant_name", "Friday"); mascotBanner.Invalidate(); };
            TextField(g, "voice", "Suara Perintah (Inggris)", "Suara Microsoft edge-tts untuk jawaban perintah.", "en-GB-SoniaNeural",
                new[] { "en-GB-SoniaNeural", "en-US-JennyNeural", "id-ID-GadisNeural", "id-ID-ArdiNeural" });
            TextField(g, "latitude", "Lintang (Latitude)", "Dikirim ke Open-Meteo untuk prakiraan cuaca.", "-7.2575");
            TextField(g, "longitude", "Bujur (Longitude)", "Dikirim ke Open-Meteo untuk prakiraan cuaca.", "112.7521");
            TextField(g, "project_folder", "Folder Proyek", "Dibuka otomatis saat masuk coding mode.");

            Page l = pages["Listening"];
            ToggleField(l, "wake_word", "Panggil dengan Nama", "Mati = hanya merespons tombol Ctrl+Alt+Space atau klik maskot.", true);
            ToggleField(l, "verify_wake", "Verifikasi Ulang dengan Whisper", "Lebih jarang salah panggil, tetapi sedikit lebih lambat.", false);
            ToggleField(l, "follow_up", "Perintah Beruntun", "Tetap mendengarkan sebentar setelah next song atau volume.", false);
            TextField(l, "whisper_model", "Model Whisper Perintah", "Model Bahasa Inggris offline.", "small.en",
                new[] { "tiny.en", "base.en", "small.en", "medium.en" });

            Page c = pages["Conversation"];
            chatModelCombo = (RoundedCombo)TextField(c, "chat_model", "Model Obrolan (Ollama)", "Model LLM lokal untuk mode bicara Bahasa Indonesia.",
                "aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m",
                new[] { "aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m", "llama3:8b", "qwen2.5:7b" });
            TextField(c, "vision_model", "Model Penglihatan Gambar", "Dipakai hanya saat ada lampiran gambar.", "gemma3:4b",
                new[] { "gemma3:4b", "llava:7b" });
            TextField(c, "chat_language", "Bahasa Mode Bicara", "Bahasa transkripsi Whisper & suara lokal.", "id", new[] { "id", "en" });
            TextField(c, "chat_whisper_model", "Model Whisper Obrolan", "Gunakan 'medium' bila sering salah dengar Bahasa Indonesia.", "small",
                new[] { "tiny", "base", "small", "medium" });
            TextField(c, "local_voice", "Suara Lokal (Supertonic)", "F1 (perempuan), M1 (laki-laki), atau off (pakai edge-tts).", "F1",
                new[] { "F1", "M1", "off" });
            TextField(c, "chat_voice", "Suara Online Cadangan", "Suara edge-tts saat local_voice diatur ke off.", "id-ID-GadisNeural",
                new[] { "id-ID-GadisNeural", "id-ID-ArdiNeural", "en-GB-SoniaNeural" });
            ToggleField(c, "auto_memory", "Catat Memori Otomatis", "Simpan fakta tentangmu saat standby ke memory/friday.db.", true, true);
            ToggleField(c, "log_chat", "Catat Transkrip ke friday.log", "Matikan untuk menyembunyikan isi obrolan pribadi dari file log.", true, true);
            TextField(c, "chat_keep_alive", "Tahan Model di RAM", "Durasi Ollama menahan model seusai ngobrol (mis. 2m, 5m).", "5m",
                new[] { "1m", "2m", "5m", "10m" });
            TextField(c, "volume_soft", "Batas Peringatan Volume Pelan (%)", "0–100.", "15");
            TextField(c, "volume_loud", "Batas Peringatan Volume Kencang (%)", "0–100.", "70");

            Page a = pages["Appearance"];
            TextField(a, "orb", "Maskot Melayang (Orb)", "auto = muncul saat aktif/standby, always = tampil terus, false = mati.", "auto",
                new[] { "auto", "always", "false" });
            TextField(a, "orb_position", "Posisi Maskot di Layar", "Pojok kiri atau kanan bawah.", "right", new[] { "left", "right" });
            ToggleField(a, "clipboard_toasts", "Kapsul Notifikasi Clipboard", "Tampilkan kapsul saat Copy, Cut, Paste, Undo, dan Delete.", true, true);
            ToggleField(a, "alerts", "Peringatan Sistem", "Notifikasi baterai lemah, Wi-Fi, suhu panas, dan drive.", true, true);

            Page b = pages["Behavior"];
            ToggleField(b, "proactive", "Bantuan Proaktif", "Tawarkan istirahat, pengingat kelas, dan deadline secara sopan.", true, true);
            TextField(b, "proactive_gap", "Jeda Antar Tawaran (menit)", "0 untuk mematikan jeda minimum.", "20");
            TextField(b, "snooze_minutes", "Durasi Tunda 'Nanti' (menit)", "Waktu tunggu setelah kamu menjawab 'later'.", "30");
            TextField(b, "break_after", "Pengingat Istirahat (menit)", "Durasi aktif sebelum Friday menawarkan rehat.", "120");
            TextField(b, "quiet_from", "Mulai Jam Tenang (0–23)", "Jam mulai tanpa sapaan proaktif.", "22");
            TextField(b, "quiet_to", "Selesai Jam Tenang (0–23)", "Jam selesai jam tenang.", "7");
            ToggleField(b, "talk_close", "Tutup Aplikasi Saat Mulai Ngobrol", "Mengirim WM_CLOSE agar aplikasi yang belum disimpan tetap bertanya.", true, true);
            TextField(b, "talk_keep", "Aplikasi yang Tetap Dibuka", "Nama proses dipisah koma (mis. spotify,code).");
            TextField(b, "type_key", "Tombol Tambahan Kotak Ketik", "Huruf opsional pengganti Enter pada Ctrl+Alt+Enter.");
            TextField(b, "task_view_offset", "Koreksi Nomor Jendela", "Geser urutan perintah 'window N'.", "0");
        }

        DataGridView Grid(params string[] columns)
        {
            DataGridView g = new DataGridView
            {
                Height = Theme.S(240),
                Width = Theme.S(780),
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = Theme.Border,
                ForeColor = Theme.Text,
                Font = Theme.Font(9.2f),
                RowHeadersVisible = false,
                AllowUserToAddRows = true,
                AllowUserToDeleteRows = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                Margin = new Padding(0, 0, 0, Theme.S(16))
            };
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface2;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.Semi(9.2f);
            g.ColumnHeadersHeight = Theme.S(36);
            g.DefaultCellStyle.BackColor = Color.White;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(216, 234, 254);
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 250, 255);
            g.RowTemplate.Height = Theme.S(32);
            foreach (string col in columns) g.Columns.Add(col.ToLowerInvariant().Replace(" ", "_"), col);
            return g;
        }

        void GridCard(Page p, string title, string hint, DataGridView grid)
        {
            Label h = new Label { Text = title, UseMnemonic = false, BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Bold(10.8f), AutoSize = true, Margin = new Padding(2, 6, 0, 2) };
            Label sub = new Label { Text = hint, UseMnemonic = false, BackColor = Theme.Back, ForeColor = Theme.Muted, Font = Theme.Font(8.8f), AutoSize = true, Margin = new Padding(2, 0, 0, 6) };
            p.Body.Controls.Add(h);
            p.Body.Controls.Add(sub);
            p.Body.Controls.Add(grid);
        }

        void BuildTables()
        {
            Page p = pages["Apps & folders"];
            apps = Grid("Name", "Path or URL", "Arguments");
            GridCard(p, "Aplikasi", "Ucapkan 'open <nama>'.", apps);
            folders = Grid("Name", "Path");
            GridCard(p, "Folder", "Gunakan {n} untuk folder berangka seperti Semester {n}.", folders);
            hotkeys = Grid("Shortcut", "Action");
            GridCard(p, "Pintasan Keyboard", "ctrl+alt+huruf/angka -> folder:nama atau open:nama.", hotkeys);
            moods = Grid("Words / regex", "YouTube search");
            GridCard(p, "Suasana Musik YouTube", "Contoh: sedih|galau -> lagu Indonesia menenangkan.", moods);
            modes = Grid("Mode", "Steps separated by ;", "Focus minutes");
            GridCard(p, "Mode Kerja / Belajar", "Contoh langkah: open:spotify; folder:semester:5.", modes);

            schedule = Grid("Day", "Time", "Class", "Room");
            schedule.Height = Theme.S(380);
            GridCard(pages["Schedule"], "Jadwal Kuliah Mingguan", "Gunakan nama hari Bahasa Inggris (monday..saturday) dan jam 24-jam HH:MM.", schedule);
        }

        TextBox Editor(Page p, string hint, int logicalHeight = 210)
        {
            Label h = new Label { Text = hint, UseMnemonic = false, BackColor = Theme.Back, ForeColor = Theme.Muted, Font = Theme.Semi(9f), AutoSize = true, Margin = new Padding(2, 4, 0, 6) };
            RoundedInput box = new RoundedInput(true)
            {
                Height = Theme.S(logicalHeight),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(16))
            };
            p.Body.Controls.Add(h);
            p.Body.Controls.Add(box);
            return box.Inner;
        }

        void BuildData()
        {
            Page p = pages["Data"];
            deadlines = Editor(p, "Daftar Deadline (tugas.txt) — satu baris per tugas: 2026-12-31 | Laporan Akhir");
            notes = Editor(p, "Catatan Cepat (catatan.txt) — dibacakan saat kamu bilang 'read my notes'.");
            rawJson = Editor(pages["Advanced"], "Perubahan langsung di sini menggantikan nilai form saat klik Simpan. Key kustom tetap aman.", 440);
        }

        void BuildDiagnostics()
        {
            Page p = pages["Diagnostics"];
            PillButton run = new PillButton
            {
                Text = "✓ Jalankan Pemeriksaan Lokal",
                Primary = true,
                OuterColor = Theme.Back,
                Width = Theme.S(240),
                Height = Theme.S(38),
                Margin = new Padding(0, 4, 0, Theme.S(10))
            };
            run.Click += async delegate { await RunDoctor(); };
            p.Body.Controls.Add(run);
            diagnostics = Editor(p, "Hasil diagnosa instalasi, mikrofon, RAM, dan model:", 390);
            diagnostics.ReadOnly = true;
        }

        // ---------- LOAD & SAVE ----------
        void LoadAll()
        {
            try
            {
                store.Load();
                LoadFields();
                LoadTables();
                LoadFiles();
                HighlightActiveVoices();
                mascotBanner.AssistantTitle = ControlText("assistant_name", "Friday");
                rawJson.Text = File.Exists(store.Path) ? File.ReadAllText(store.Path, Encoding.UTF8) : "{}";
                status.Text = "Konfigurasi dimuat  •  " + store.Path;
            }
            catch (Exception e)
            {
                MessageBox.Show("Tidak bisa membaca config.json\n\n" + e.Message, "Friday Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                status.Text = "Error membaca config.json";
            }
        }

        void LoadFields()
        {
            foreach (KeyValuePair<string, Control> pair in fields)
            {
                ToggleSwitch t = pair.Value as ToggleSwitch;
                if (t != null) t.Checked = store.Bool(pair.Key, t.Checked);
                else
                {
                    string fallback = Convert.ToString(pair.Value.Tag);
                    pair.Value.Text = store.String(pair.Key, fallback);
                }
            }
        }

        void LoadTables()
        {
            FillMap(apps, "apps", delegate(string name, object val)
            {
                Dictionary<string, object> d = val as Dictionary<string, object>;
                return new[] { name, d == null ? "" : Convert.ToString(d.ContainsKey("path") ? d["path"] : ""),
                                     d == null ? "" : Convert.ToString(d.ContainsKey("args") ? d["args"] : "") };
            });
            FillMap(folders, "folders", delegate(string n, object v) { return new[] { n, Convert.ToString(v) }; });
            FillMap(hotkeys, "hotkeys", delegate(string n, object v) { return new[] { n, Convert.ToString(v) }; });
            FillMap(moods, "moods", delegate(string n, object v) { return new[] { n, Convert.ToString(v) }; });

            modes.Rows.Clear();
            Dictionary<string, object> ms = store.Section("modes");
            if (ms != null)
                foreach (KeyValuePair<string, object> kv in ms)
                {
                    Dictionary<string, object> d = kv.Value as Dictionary<string, object>;
                    string steps = "", focus = "0"; object v;
                    if (d != null && d.TryGetValue("open", out v) && v is IEnumerable)
                    {
                        List<string> list = new List<string>();
                        foreach (object x in (IEnumerable)v) list.Add(Convert.ToString(x));
                        steps = string.Join("; ", list.ToArray());
                    }
                    if (d != null && d.TryGetValue("focus", out v)) focus = Convert.ToString(v);
                    modes.Rows.Add(kv.Key, steps, focus);
                }

            schedule.Rows.Clear();
            Dictionary<string, object> week = store.Section("schedule");
            if (week != null)
                foreach (KeyValuePair<string, object> day in week)
                    if (day.Value is IEnumerable)
                        foreach (object item in (IEnumerable)day.Value)
                        {
                            Dictionary<string, object> d = item as Dictionary<string, object>;
                            if (d != null) schedule.Rows.Add(day.Key, Get(d, "time"), Get(d, "name"), Get(d, "room"));
                        }
        }

        string Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? Convert.ToString(v) : ""; }

        void FillMap(DataGridView grid, string key, Func<string, object, string[]> row)
        {
            grid.Rows.Clear();
            Dictionary<string, object> d = store.Section(key);
            if (d != null) foreach (KeyValuePair<string, object> kv in d) grid.Rows.Add(row(kv.Key, kv.Value));
        }

        string PersonaPath { get { return System.IO.Path.Combine(store.Root, "knowledge", "friday.md"); } }

        void LoadFiles()
        {
            deadlines.Text = Read("tugas.txt");
            notes.Text = Read("catatan.txt");
            if (File.Exists(PersonaPath))
            {
                personaEditor.Text = File.ReadAllText(PersonaPath, Encoding.UTF8).Trim();
                foreach (RuleChip chip in ruleChips)
                {
                    chip.Active = personaEditor.Text.IndexOf(chip.RuleText, StringComparison.OrdinalIgnoreCase) >= 0;
                    chip.Invalidate();
                }
            }
            else RebuildPersonaDraft();
        }

        string Read(string file)
        {
            string p = System.IO.Path.Combine(store.Root, file);
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : "";
        }

        bool SaveAll()
        {
            try
            {
                string disk = File.Exists(store.Path) ? File.ReadAllText(store.Path, Encoding.UTF8).Trim() : "{}";
                if (rawJson.Focused && rawJson.Text.Trim() != disk)
                {
                    Dictionary<string, object> parsed = json.Deserialize<Dictionary<string, object>>(rawJson.Text);
                    if (parsed == null) throw new Exception("Advanced JSON harus berupa objek JSON {...}.");
                    store.Data = parsed;
                    LoadFields();
                    LoadTables();
                }
                SaveFields();
                SaveTables();
                ValidateConfig();
                store.Save();
                Write("tugas.txt", deadlines.Text);
                Write("catatan.txt", notes.Text);
                if (personaEditor != null && personaEditor.Text.Trim().Length > 0)
                {
                    Directory.CreateDirectory(System.IO.Path.Combine(store.Root, "knowledge"));
                    Write(System.IO.Path.Combine("knowledge", "friday.md"), personaEditor.Text);
                }
                rawJson.Text = File.ReadAllText(store.Path, Encoding.UTF8);
                HighlightActiveVoices();
                mascotBanner.Mood = MascotMood.Happy;
                mascotBanner.SubtitleText = "Tersimpan! Cadangan: config.json.bak";
                mascotBanner.Invalidate();
                status.Text = "Tersimpan  •  Cadangan: config.json.bak";
                return true;
            }
            catch (Exception e)
            {
                mascotBanner.Mood = MascotMood.Worried;
                mascotBanner.SubtitleText = "Ada isian yang perlu dicek";
                mascotBanner.Invalidate();
                MessageBox.Show(e.Message, "Tidak bisa menyimpan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                status.Text = "Belum tersimpan";
                return false;
            }
        }

        void SaveFields()
        {
            foreach (KeyValuePair<string, Control> pair in fields)
            {
                ToggleSwitch t = pair.Value as ToggleSwitch;
                if (t != null)
                    store.Data[pair.Key] = Convert.ToString(t.Tag) == "flag" ? (object)(t.Checked ? "true" : "false") : t.Checked;
                else if (pair.Key == "volume_soft" || pair.Key == "volume_loud")
                {
                    int iv;
                    store.Data[pair.Key] = int.TryParse(pair.Value.Text.Trim(), out iv) ? (object)iv : pair.Value.Text.Trim();
                }
                else
                    store.Data[pair.Key] = pair.Value.Text.Trim();
            }
        }

        IEnumerable<DataGridViewRow> RealRows(DataGridView g)
        {
            foreach (DataGridViewRow r in g.Rows)
                if (!r.IsNewRow && Convert.ToString(r.Cells[0].Value).Trim().Length > 0) yield return r;
        }

        void SaveTables()
        {
            Dictionary<string, object> a = new Dictionary<string, object>();
            foreach (DataGridViewRow r in RealRows(apps))
                a[Cell(r, 0).ToLowerInvariant()] = new Dictionary<string, object>
                { { "path", Cell(r, 1) }, { "args", Cell(r, 2) } };
            store.Data["apps"] = a;
            store.Data["folders"] = Map(folders);
            store.Data["hotkeys"] = Map(hotkeys);
            if (HasRows(moods) || store.Data.ContainsKey("moods")) store.Data["moods"] = Map(moods);

            Dictionary<string, object> m = new Dictionary<string, object>();
            foreach (DataGridViewRow r in RealRows(modes))
            {
                int focus;
                if (!int.TryParse(Cell(r, 2), out focus)) throw new Exception("Focus minutes harus berupa angka.");
                List<string> steps = new List<string>();
                foreach (string step in Cell(r, 1).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    steps.Add(step.Trim());
                m[Cell(r, 0).ToLowerInvariant()] = new Dictionary<string, object>
                { { "open", steps }, { "focus", focus } };
            }
            store.Data["modes"] = m;

            Dictionary<string, object> week = new Dictionary<string, object>();
            foreach (DataGridViewRow r in RealRows(schedule))
            {
                string day = Cell(r, 0).ToLowerInvariant();
                object old; List<object> list;
                if (!week.TryGetValue(day, out old)) { list = new List<object>(); week[day] = list; }
                else list = (List<object>)old;
                list.Add(new Dictionary<string, object>
                { { "time", Cell(r, 1) }, { "name", Cell(r, 2) }, { "room", Cell(r, 3) } });
            }
            store.Data["schedule"] = week;
        }

        bool HasRows(DataGridView g) { foreach (DataGridViewRow r in RealRows(g)) return true; return false; }

        Dictionary<string, object> Map(DataGridView g)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            foreach (DataGridViewRow r in RealRows(g)) d[Cell(r, 0).ToLowerInvariant()] = Cell(r, 1);
            return d;
        }

        string Cell(DataGridViewRow r, int i) { return Convert.ToString(r.Cells[i].Value).Trim(); }

        void ValidateConfig()
        {
            int n;
            foreach (string k in new[] { "volume_soft", "volume_loud" })
                if (!int.TryParse(store.String(k), out n) || n < 0 || n > 100)
                    throw new Exception(k + " harus bernilai 0–100.");
            foreach (DataGridViewRow r in RealRows(hotkeys))
                if (!Regex.IsMatch(Cell(r, 0), @"^ctrl\+alt\+[a-z0-9]$", RegexOptions.IgnoreCase))
                    throw new Exception("Format hotkey tidak valid: " + Cell(r, 0));
            foreach (DataGridViewRow r in RealRows(schedule))
            {
                if (!Regex.IsMatch(Cell(r, 1), @"^([01]?\d|2[0-3]):[0-5]\d$"))
                    throw new Exception("Jam kuliah tidak valid (gunakan HH:MM): " + Cell(r, 1));
                if (Cell(r, 2).Length == 0) throw new Exception("Nama mata kuliah tidak boleh kosong.");
            }
            foreach (DataGridViewRow r in RealRows(moods))
                try { Regex.Match("", Cell(r, 0)); }
                catch (ArgumentException e) { throw new Exception("Pola regex mood tidak valid: " + e.Message); }
        }

        void Write(string file, string text)
        {
            string p = System.IO.Path.Combine(store.Root, file), tmp = p + ".tmp";
            File.WriteAllText(tmp, text.TrimEnd() + (text.Trim().Length > 0 ? Environment.NewLine : ""), new UTF8Encoding(false));
            if (File.Exists(p)) File.Delete(p);
            File.Move(tmp, p);
        }

        // ---------- INTERAKSI ASINKRON DENGAN FRIDAY_VOICE_PREVIEW.PY ----------
        async Task<Dictionary<string, object>> RunStudioHelperAsync(params string[] args)
        {
            string script = System.IO.Path.Combine(store.Root, "friday_voice_preview.py");
            StringBuilder cmd = new StringBuilder();
            cmd.Append('"').Append(script).Append('"');
            foreach (string a in args)
                cmd.Append(" \"").Append((a ?? "").Replace("\"", "\\\"")).Append('"');

            string raw = await Task.Run(delegate
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo("python", cmd.ToString())
                    {
                        WorkingDirectory = store.Root,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        string stdout = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(95000);
                        string[] lines = stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        return lines.Length > 0 ? lines[lines.Length - 1] : "";
                    }
                }
                catch (Exception e) { return "{\"ok\":false,\"error\":\"" + e.Message.Replace("\"", "'") + "\"}"; }
            });

            try
            {
                var parsed = json.Deserialize<Dictionary<string, object>>(raw);
                return parsed ?? new Dictionary<string, object> { { "ok", false }, { "error", "Output kosong" } };
            }
            catch
            {
                return new Dictionary<string, object> { { "ok", false }, { "error", raw } };
            }
        }

        async Task PreviewVoiceAsync(string voiceId, string lang, PillButton btn)
        {
            string old = btn.Text;
            btn.Enabled = false;
            btn.Text = "Memuat…";
            mascotBanner.Mood = MascotMood.Speaking;
            mascotBanner.SubtitleText = "Menyiapkan contoh suara…";
            status.Text = "Membuat contoh suara " + voiceId + "…";

            var res = await RunStudioHelperAsync("speak", voiceId, lang, voiceSampleBox.Text.Trim());
            btn.Enabled = true;
            btn.Text = old;

            if (IsOk(res) && res.ContainsKey("path"))
            {
                string file = Convert.ToString(res["path"]);
                mciSendString("close preview", null, 0, IntPtr.Zero);
                if (mciSendString("open \"" + file + "\" type mpegvideo alias preview", null, 0, IntPtr.Zero) == 0)
                {
                    mciSendString("play preview", null, 0, IntPtr.Zero);
                    status.Text = "Memutar contoh suara: " + voiceId;
                    mascotBanner.SubtitleText = "Sedang berbicara ♪";
                    return;
                }
            }
            mascotBanner.Mood = MascotMood.Worried;
            status.Text = "Gagal memutar suara: " + GetError(res);
        }

        async Task TestMicrophoneAsync(PillButton btn)
        {
            btn.Enabled = false;
            btn.Text = "Mendengarkan 3 dtk…";
            micWave.Recording = true;
            micWave.Caption = "Silakan bicara sekarang selama 3 detik…";
            micWave.Invalidate();
            mascotBanner.Mood = MascotMood.Listening;
            mascotBanner.SubtitleText = "Mendengarkan mikrofonmu…";

            string wModel = ControlText("chat_whisper_model", "small");
            string lang = ControlText("chat_language", "id");
            var res = await RunStudioHelperAsync("mic-test", wModel, lang);

            micWave.Recording = false;
            btn.Enabled = true;
            btn.Text = "● Tes Mikrofon 3 Detik";

            if (IsOk(res))
            {
                object bObj;
                if (res.TryGetValue("bands", out bObj) && bObj is IEnumerable)
                {
                    List<float> list = new List<float>();
                    foreach (object x in (IEnumerable)bObj) list.Add(Convert.ToSingle(x, CultureInfo.InvariantCulture));
                    if (list.Count > 0) micWave.Bands = list.ToArray();
                }
                string heard = res.ContainsKey("text") ? Convert.ToString(res["text"]) : "";
                string note = res.ContainsKey("note") ? Convert.ToString(res["note"]) : "";
                micWave.Caption = heard.Length > 0
                    ? "Tertangkap: \"" + heard + "\"  (" + note + ")"
                    : note;
                mascotBanner.Mood = heard.Length > 0 ? MascotMood.Happy : MascotMood.Idle;
                mascotBanner.SubtitleText = heard.Length > 0 ? "Suaramu terdengar jelas!" : "Belum ada kata terdengar";
            }
            else
            {
                micWave.Caption = "Gagal menguji mikrofon: " + GetError(res);
                mascotBanner.Mood = MascotMood.Worried;
            }
            micWave.Invalidate();
        }

        async Task TestPersonaAsync(PillButton btn)
        {
            btn.Enabled = false;
            btn.Text = "Berpikir…";
            mascotBanner.Mood = MascotMood.Thinking;
            mascotBanner.SubtitleText = "Mencoba gaya bicara baru…";
            personaTestReply.Text = "Menghubungi Ollama…";

            string reqPath = System.IO.Path.Combine(store.Root, "voice", "persona_probe.json");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(reqPath));
            var payload = new Dictionary<string, object>
            {
                { "model", ControlText("chat_model", "aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m") },
                { "user", ControlText("user_name", "kamu") },
                { "prompt", personaTestPrompt.Text.Trim() },
                { "persona", personaEditor.Text.Trim() }
            };
            File.WriteAllText(reqPath, json.Serialize(payload), new UTF8Encoding(false));
            var res = await RunStudioHelperAsync("persona-test", reqPath);
            try { File.Delete(reqPath); } catch { }

            btn.Enabled = true;
            btn.Text = "✦ Tes Balasan";

            if (IsOk(res))
            {
                string reply = res.ContainsKey("reply") ? Convert.ToString(res["reply"]) : "";
                string sec = res.ContainsKey("seconds") ? Convert.ToString(res["seconds"]) : "?";
                personaTestReply.ForeColor = Theme.Blue;
                personaTestReply.Text = "Friday (" + sec + " dtk): \"" + reply + "\"";
                mascotBanner.Mood = MascotMood.Happy;
                mascotBanner.SubtitleText = "Contoh balasan siap!";
            }
            else
            {
                personaTestReply.ForeColor = Theme.Bad;
                personaTestReply.Text = "Gagal menghubungi Ollama: " + GetError(res);
                mascotBanner.Mood = MascotMood.Worried;
            }
        }

        async Task RefreshOllamaModelsAsync()
        {
            var res = await RunStudioHelperAsync("ollama-models");
            object listObj;
            if (!IsOk(res) || !res.TryGetValue("models", out listObj) || !(listObj is IEnumerable) || chatModelCombo == null)
                return;
            string current = chatModelCombo.Text;
            foreach (object item in (IEnumerable)listObj)
            {
                string name = Convert.ToString(item);
                if (name.Length > 0) chatModelCombo.AddChoice(name);
            }
            chatModelCombo.Text = current;
        }

        async Task RefreshMemoriesAsync()
        {
            if (memoryListPanel == null) return;
            var res = await RunStudioHelperAsync("memory-list");
            memoryListPanel.SuspendLayout();
            memoryListPanel.Controls.Clear();

            if (!IsOk(res))
            {
                memorySummaryLabel.Text = "Gagal memuat friday.db: " + GetError(res);
                memoryListPanel.ResumeLayout();
                return;
            }

            int histCount = res.ContainsKey("history_count") ? Convert.ToInt32(res["history_count"]) : 0;
            object factsObj;
            int total = 0;
            int cardW = Math.Max(380, memoryListPanel.ClientSize.Width - Theme.S(24));

            if (res.TryGetValue("facts", out factsObj) && factsObj is IEnumerable)
            {
                foreach (object f in (IEnumerable)factsObj)
                {
                    var d = f as Dictionary<string, object>;
                    if (d == null) continue;
                    total++;
                    string id = Get(d, "id"), kind = Get(d, "kind"), txt = Get(d, "text"), dt = Get(d, "date");
                    CloudCard row = new CloudCard
                    {
                        Width = cardW,
                        Height = Theme.S(66),
                        Margin = new Padding(0, 0, 0, Theme.S(8))
                    };
                    Label tag = new Label
                    {
                        Text = kind.ToUpperInvariant() + "  •  " + dt,
                        UseMnemonic = false,
                        BackColor = Theme.Surface,
                        ForeColor = Theme.Blue,
                        Font = Theme.Bold(7.8f),
                        AutoSize = true,
                        Location = new Point(Theme.S(16), Theme.S(10))
                    };
                    Label body = new Label
                    {
                        Text = txt,
                        UseMnemonic = false,
                        BackColor = Theme.Surface,
                        ForeColor = Theme.Text,
                        Font = Theme.Semi(9.5f),
                        Location = new Point(Theme.S(16), Theme.S(30)),
                        Size = new Size(cardW - Theme.S(130), Theme.S(26)),
                        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                        AutoEllipsis = true
                    };
                    int delW = Theme.S(86);
                    PillButton del = new PillButton
                    {
                        Text = "Hapus",
                        OuterColor = Theme.Surface,
                        ForeColor = Theme.Bad,
                        Location = new Point(cardW - delW - Theme.S(16), Theme.S(16)),
                        Size = new Size(delW, Theme.S(32)),
                        Anchor = AnchorStyles.Top | AnchorStyles.Right
                    };
                    string capturedId = id;
                    del.Click += async delegate
                    {
                        await RunStudioHelperAsync("memory-delete", capturedId);
                        await RefreshMemoriesAsync();
                    };
                    row.Controls.Add(tag);
                    row.Controls.Add(body);
                    row.Controls.Add(del);
                    memoryListPanel.Controls.Add(row);
                }
            }

            memorySummaryLabel.Text = total + " fakta aktif tersimpan  •  " + histCount + " pesan di riwayat obrolan";
            memoryListPanel.ResumeLayout();
        }

        static bool IsOk(Dictionary<string, object> res)
        {
            object ok;
            return res != null && res.TryGetValue("ok", out ok) && ok is bool && (bool)ok;
        }

        static string GetError(Dictionary<string, object> res)
        {
            object err;
            return res != null && res.TryGetValue("error", out err) ? Convert.ToString(err) : "tidak diketahui";
        }

        async Task RunDoctor()
        {
            diagnostics.Text = "Menjalankan pemeriksaan…";
            status.Text = "Memeriksa layanan lokal";
            mascotBanner.Mood = MascotMood.Thinking;
            string output = await Task.Run(delegate
            {
                try
                {
                    ProcessStartInfo i = new ProcessStartInfo("python", "\"" + System.IO.Path.Combine(store.Root, "friday_doctor.py") + "\"")
                    {
                        WorkingDirectory = store.Root,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(i))
                    {
                        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                        p.WaitForExit(60000);
                        return o;
                    }
                }
                catch (Exception e) { return "Doctor gagal dijalankan: " + e.Message; }
            });
            diagnostics.Text = output;
            mascotBanner.Mood = output.Contains("[FAIL]") ? MascotMood.Worried : MascotMood.Happy;
            mascotBanner.SubtitleText = output.Contains("[FAIL]") ? "Ada komponen yang perlu dicek" : "Semua siap jalan!";
            status.Text = "Pemeriksaan selesai";
        }

        void RestartFriday()
        {
            if (MessageBox.Show("Friday akan dimatikan sebentar lalu dinyalakan ulang dengan pengaturan baru. Lanjutkan?",
                                "Restart Friday", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            try
            {
                string script = "$me=$PID; Get-CimInstance Win32_Process | ? { $_.ProcessId -ne $me -and $_.CommandLine -like '*ClipboardOverlay.ps1*' } | % { taskkill /PID $_.ProcessId /F /T | Out-Null }; Start-Process wscript.exe -ArgumentList '\"" + System.IO.Path.Combine(store.Root, "friday.vbs").Replace("'", "''") + "\"'";
                Process.Start(new ProcessStartInfo("powershell", "-NoProfile -WindowStyle Hidden -Command \"" + script.Replace("\"", "\\\"") + "\"")
                { UseShellExecute = false, CreateNoWindow = true });
                status.Text = "Friday sedang dinyalakan ulang…";
            }
            catch (Exception e) { MessageBox.Show(e.Message, "Restart gagal"); }
        }
    }
}
