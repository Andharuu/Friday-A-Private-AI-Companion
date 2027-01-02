using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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

    // ---------- ENGINE ANIMASI MULTIMEDIA ~75 FPS (12ms, RESOLUSI 1ms BEBAS STUTTER) ----------
    static class FluidClock
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        static readonly Timer timer = new Timer { Interval = 12 };
        static readonly List<Func<float, bool>> tasks = new List<Func<float, bool>>();
        static readonly Stopwatch sw = new Stopwatch();
        static double lastMs;

        static FluidClock()
        {
            try { timeBeginPeriod(1); } catch { }   // aktifkan timer 1ms agar animasi 100% mulus tidak patah di 15.6ms
            timer.Tick += (s, e) =>
            {
                double now = sw.Elapsed.TotalMilliseconds;
                float dt = (float)Math.Min(0.035, Math.Max(0.001, (now - lastMs) / 1000.0));
                lastMs = now;
                for (int i = tasks.Count - 1; i >= 0; i--)
                {
                    bool keep = false;
                    try { keep = tasks[i](dt); } catch { keep = false; }
                    if (!keep) tasks.RemoveAt(i);
                }
                if (tasks.Count == 0) timer.Stop();
            };
        }

        public static bool IsBusy { get { return tasks.Count > 0; } }

        public static void Run(Func<float, bool> step)
        {
            if (step == null) return;
            if (!tasks.Contains(step)) tasks.Add(step);
            if (!sw.IsRunning) sw.Start();
            if (!timer.Enabled) { lastMs = sw.Elapsed.TotalMilliseconds; timer.Start(); }
        }

        public static float Lerp(float cur, float target, float speed, float dt, out bool moving)
        {
            float k = 1f - (float)Math.Exp(-speed * dt);
            float next = cur + (target - cur) * k;
            if (Math.Abs(target - next) < 0.0025f) { moving = false; return target; }
            moving = true;
            return next;
        }
    }

    // ---------- DESIGN TOKENS: CLEAN FROSTED MINIMAL ----------
    static class Theme
    {
        public static readonly Color Back       = Color.FromArgb(245, 248, 253); // #F5F8FD kanvas utama airy
        public static readonly Color Sidebar    = Color.FromArgb(236, 242, 251); // #ECF2FB rail kiri frosted
        public static readonly Color Surface    = Color.FromArgb(255, 255, 255); // #FFFFFF permukaan kartu bersih
        public static readonly Color SurfaceHover = Color.FromArgb(250, 252, 255);
        public static readonly Color Surface2   = Color.FromArgb(236, 242, 250); // #ECF2FA chip / track tipis
        public static readonly Color SelectedBg = Color.FromArgb(239, 246, 255); // #EFF6FF tint aktif lembut
        public static readonly Color Border     = Color.FromArgb(219, 228, 240); // #DBE4F0 hairline 1px halus
        public static readonly Color BorderFocus = Color.FromArgb(148, 190, 242);
        public static readonly Color Text       = Color.FromArgb(20, 30, 46);    // #141E2E slate tajam modern
        public static readonly Color Muted      = Color.FromArgb(110, 123, 143); // #6E7B8F abu sekunder bersih
        public static readonly Color Sky        = Color.FromArgb(74, 144, 226);  // #4A90E2 biru langit jernih
        public static readonly Color Blue       = Color.FromArgb(46, 115, 212);  // #2E73D4 aksen utama modern
        public static readonly Color Blush      = Color.FromArgb(236, 136, 168); // #EC88A8 aksen hangat
        public static readonly Color Good       = Color.FromArgb(38, 176, 128);  // #26B080 hijau bersih
        public static readonly Color Warn       = Color.FromArgb(238, 168, 48);  // #EEA830 amber lembut
        public static readonly Color Bad        = Color.FromArgb(228, 92, 86);   // #E45C56 coral bersih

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
        { return new Font("Segoe UI Semibold", pt, FontStyle.Bold, GraphicsUnit.Point); }

        public static GraphicsPath Round(RectangleF r, float radius)
        { return SkyTheme.Round(r.X, r.Y, r.Width, r.Height, radius); }

        public static GraphicsPath Round(Rectangle r, int radius)
        { return SkyTheme.Round(r.X, r.Y, r.Width, r.Height, radius); }
    }

    // ---------- KARTU MINIMALIS CLEAN (TANPA BIBIR 3D TEBAL, ANIMASI HOVER HALUS) ----------
    class CloudCard : Panel
    {
        public int Radius = 14;
        public bool Selected = false;
        public bool Interactive;
        public Color AccentColor = Theme.Blue;
        public Color OuterColor = Theme.Back;
        float hoverT;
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
                if (Selected) return Theme.SelectedBg;
                if (Interactive && hoverT > 0.01f)
                    return SkyTheme.Mix(Theme.Surface, Theme.SelectedBg, hoverT * 0.45);
                return Theme.Surface;
            }
        }

        void AnimateHover()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool moving;
                hoverT = FluidClock.Lerp(hoverT, hover ? 1f : 0f, 16f, dt, out moving);
                SyncChildColors();
                Invalidate();
                return moving;
            });
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            if (Interactive) { hover = true; AnimateHover(); }
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (Interactive) { hover = false; AnimateHover(); }
            base.OnMouseLeave(e);
        }

        public void SyncChildColors()
        {
            Color inner = InnerColor;
            foreach (Control c in Controls)
                if (c is Label || c is FlowLayoutPanel || c is SkySlider || c is ToggleSwitch)
                    c.BackColor = inner;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(OuterColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int rad = Theme.S(Radius);
            // Bayangan tipis 1px di bagian bawah agar kartu melayang ringan tanpa kesan kartun tebal
            RectangleF shadowR = new RectangleF(1.5f, 2.2f, Width - 4f, Height - 3.8f);
            RectangleF cardR = new RectangleF(1f, 1f, Width - 3f, Height - 3.5f);

            using (GraphicsPath sp = Theme.Round(shadowR, rad))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(12, 20, 40, 75)))
                e.Graphics.FillPath(sb, sp);

            Color fill = InnerColor;
            Color edgeCol = Selected ? SkyTheme.Alpha(190, AccentColor)
                          : (Interactive && hoverT > 0.01f) ? SkyTheme.Mix(Theme.Border, Theme.Sky, hoverT * 0.65)
                          : Theme.Border;

            using (GraphicsPath cp = Theme.Round(cardR, rad))
            using (SolidBrush cb = new SolidBrush(fill))
            using (Pen ep = new Pen(edgeCol, Selected ? 1.5f : 1.0f))
            {
                e.Graphics.FillPath(cb, cp);
                e.Graphics.DrawPath(ep, cp);
            }
        }
    }

    // ---------- RENDERER IKON VEKTOR LUCIDE 24x24 (TAJAM DI SEMUA DPI) ----------
    static class LucideIcons
    {
        public static void Draw(Graphics g, string kind, float x, float y, float size, Color color)
        {
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(x, y);
            float sc = size / 24f;
            g.ScaleTransform(sc, sc);

            using (Pen p = new Pen(color, 2.05f))
            using (SolidBrush b = new SolidBrush(color))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;

                switch (kind)
                {
                    case "sparkles":        // Personality & Gaya
                        using (GraphicsPath star = new GraphicsPath())
                        {
                            PointF[] pts = {
                                new PointF(12f, 2.5f), new PointF(14.3f, 8.7f),
                                new PointF(20.5f, 11f), new PointF(14.3f, 13.3f),
                                new PointF(12f, 19.5f), new PointF(9.7f, 13.3f),
                                new PointF(3.5f, 11f), new PointF(9.7f, 8.7f)
                            };
                            star.AddClosedCurve(pts, 0.16f);
                            g.DrawPath(p, star);
                        }
                        g.DrawLine(p, 19.5f, 3f, 19.5f, 6.6f);
                        g.DrawLine(p, 17.7f, 4.8f, 21.3f, 4.8f);
                        break;

                    case "mic":             // Suara & Mikrofon
                        using (GraphicsPath cap = SkyTheme.Round(9f, 2.5f, 6f, 11.5f, 3f))
                            g.DrawPath(p, cap);
                        g.DrawArc(p, 5.5f, 6f, 13f, 12f, 0f, 180f);
                        g.DrawLine(p, 12f, 18.2f, 12f, 21.5f);
                        g.DrawLine(p, 9f, 21.5f, 15f, 21.5f);
                        break;

                    case "brain":           // Memori & Fakta (Lucide database / memory cylinder)
                        g.DrawEllipse(p, 4f, 3f, 16f, 5.5f);
                        g.DrawArc(p, 4f, 9.2f, 16f, 5.5f, 0f, 180f);
                        g.DrawArc(p, 4f, 15.2f, 16f, 5.5f, 0f, 180f);
                        g.DrawLine(p, 4f, 5.8f, 4f, 18f);
                        g.DrawLine(p, 20f, 5.8f, 20f, 18f);
                        break;

                    case "user":            // Identitas & Lokasi
                        g.DrawEllipse(p, 8f, 3.5f, 8f, 8f);
                        g.DrawArc(p, 4.5f, 14.5f, 15f, 10f, 180f, 180f);
                        break;

                    case "waves":           // Kata Panggil (Lucide audio-lines)
                        g.DrawLine(p, 3f, 10f, 3f, 14f);
                        g.DrawLine(p, 7.5f, 6.5f, 7.5f, 17.5f);
                        g.DrawLine(p, 12f, 3.5f, 12f, 20.5f);
                        g.DrawLine(p, 16.5f, 7.5f, 16.5f, 16.5f);
                        g.DrawLine(p, 21f, 10f, 21f, 14f);
                        break;

                    case "message":         // Model & Obrolan (Lucide message-circle)
                        using (GraphicsPath msg = SkyTheme.Round(3.2f, 3.8f, 17.6f, 13.4f, 5.5f))
                            g.DrawPath(p, msg);
                        g.DrawLines(p, new[] { new PointF(7.5f, 17.2f), new PointF(5.2f, 20.8f), new PointF(10.5f, 17.2f) });
                        g.FillEllipse(b, 8.2f, 9.5f, 1.8f, 1.8f);
                        g.FillEllipse(b, 11.4f, 9.5f, 1.8f, 1.8f);
                        g.FillEllipse(b, 14.6f, 9.5f, 1.8f, 1.8f);
                        break;

                    case "palette":         // Tampilan & Maskot (Lucide palette)
                        g.DrawArc(p, 3f, 3f, 18f, 18f, 125f, 295f);
                        g.DrawBezier(p, new PointF(19.6f, 15.8f), new PointF(17.5f, 16.5f), new PointF(14.5f, 15.2f), new PointF(14.2f, 17.5f));
                        g.DrawBezier(p, new PointF(14.2f, 17.5f), new PointF(14.0f, 19.8f), new PointF(13.2f, 21f), new PointF(10.5f, 20.6f));
                        g.FillEllipse(b, 7.2f, 9.5f, 2.2f, 2.2f);
                        g.FillEllipse(b, 10.5f, 6.5f, 2.2f, 2.2f);
                        g.FillEllipse(b, 14.8f, 8.5f, 2.2f, 2.2f);
                        break;

                    case "sliders":         // Perilaku & Fokus (Lucide sliders-horizontal)
                        g.DrawLine(p, 3f, 6f, 10f, 6f);   g.DrawLine(p, 14f, 6f, 21f, 6f);   g.DrawEllipse(p, 10f, 4f, 4f, 4f);
                        g.DrawLine(p, 3f, 12f, 6f, 12f);  g.DrawLine(p, 10f, 12f, 21f, 12f); g.DrawEllipse(p, 6f, 10f, 4f, 4f);
                        g.DrawLine(p, 3f, 18f, 13f, 18f); g.DrawLine(p, 17f, 18f, 21f, 18f); g.DrawEllipse(p, 13f, 16f, 4f, 4f);
                        break;

                    case "folder":          // Aplikasi & Pintasan (Lucide folder)
                        using (GraphicsPath fp = new GraphicsPath())
                        {
                            fp.AddLines(new[] {
                                new PointF(3f, 6.5f), new PointF(3f, 19f), new PointF(21f, 19f),
                                new PointF(21f, 8.5f), new PointF(12f, 8.5f), new PointF(9.8f, 5.5f), new PointF(4f, 5.5f)
                            });
                            fp.CloseFigure();
                            g.DrawPath(p, fp);
                        }
                        break;

                    case "calendar":        // Jadwal Kuliah (Lucide calendar)
                        using (GraphicsPath cal = SkyTheme.Round(3.5f, 5f, 17f, 16f, 2.5f))
                            g.DrawPath(p, cal);
                        g.DrawLine(p, 8f, 2.8f, 8f, 6.5f);
                        g.DrawLine(p, 16f, 2.8f, 16f, 6.5f);
                        g.DrawLine(p, 3.5f, 10f, 20.5f, 10f);
                        break;

                    case "file-text":       // Tugas & Catatan (Lucide file-text)
                        using (GraphicsPath doc = new GraphicsPath())
                        {
                            doc.AddLines(new[] {
                                new PointF(5.5f, 3f), new PointF(14.5f, 3f), new PointF(19f, 7.5f),
                                new PointF(19f, 21f), new PointF(5.5f, 21f)
                            });
                            doc.CloseFigure();
                            g.DrawPath(p, doc);
                        }
                        g.DrawLines(p, new[] { new PointF(14f, 3f), new PointF(14f, 8f), new PointF(19f, 8f) });
                        g.DrawLine(p, 8.5f, 12.5f, 15.5f, 12.5f);
                        g.DrawLine(p, 8.5f, 16.5f, 15.5f, 16.5f);
                        break;

                    case "activity":        // Cek Kesehatan (Lucide activity)
                        g.DrawLines(p, new[] {
                            new PointF(2.5f, 12f), new PointF(6.5f, 12f), new PointF(9.5f, 4.5f),
                            new PointF(14.5f, 19.5f), new PointF(17.5f, 12f), new PointF(21.5f, 12f)
                        });
                        break;

                    default:                // JSON Lanjutan (Lucide code-2)
                        g.DrawLines(p, new[] { new PointF(7.5f, 8f), new PointF(3.2f, 12f), new PointF(7.5f, 16f) });
                        g.DrawLines(p, new[] { new PointF(16.5f, 8f), new PointF(20.8f, 12f), new PointF(16.5f, 16f) });
                        g.DrawLine(p, 13.8f, 5.5f, 10.2f, 18.5f);
                        break;
                }
            }
            g.Restore(st);
        }
    }

    // ---------- SIDEBAR NAVIGASI FLUID DENGAN IKON LUCIDE & SLIDING INDICATOR PILL ----------
    class FluidNavList : Control
    {
        public class Entry
        {
            public string Key, Label, Icon, Group;
            public Color Dot;
            public Rectangle Bounds;
        }

        readonly List<Entry> entries = new List<Entry>();
        int selectedIndex = 0, hoverIndex = -1;
        float pillY = -1f, pillH = 34f;
        readonly float[] hoverAlpha = new float[24];
        public event Action<string> PageSelected;

        public FluidNavList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Sidebar;
            Cursor = Cursors.Hand;
        }

        public void AddEntry(string key, string label, string icon, Color dot, string group = "")
        {
            entries.Add(new Entry { Key = key, Label = label, Icon = icon, Dot = dot, Group = group });
            ComputeLayout();
        }

        public void SelectKey(string key, bool instant = false)
        {
            int idx = entries.FindIndex(x => x.Key == key);
            if (idx < 0) return;
            selectedIndex = idx;
            ComputeLayout();
            float targetY = entries[idx].Bounds.Y;
            float targetH = entries[idx].Bounds.Height;
            if (instant || pillY < 0f)
            {
                pillY = targetY;
                pillH = targetH;
                Invalidate();
                return;
            }
                FluidClock.Run(dt =>
                {
                    if (IsDisposed) return false;
                    bool m1, m2;
                    pillY = FluidClock.Lerp(pillY, entries[selectedIndex].Bounds.Y, 26f, dt, out m1);
                    pillH = FluidClock.Lerp(pillH, entries[selectedIndex].Bounds.Height, 26f, dt, out m2);
                    Invalidate();
                    return m1 || m2;
                });
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ComputeLayout();
            if (selectedIndex >= 0 && selectedIndex < entries.Count)
            {
                pillY = entries[selectedIndex].Bounds.Y;
                pillH = entries[selectedIndex].Bounds.Height;
            }
            Invalidate();
        }

        void ComputeLayout()
        {
            int y = Theme.S(4);
            int itemH = Theme.S(33);
            int w = Math.Max(80, Width - Theme.S(8));
            for (int i = 0; i < entries.Count; i++)
            {
                if (!string.IsNullOrEmpty(entries[i].Group))
                    y += (i == 0 ? Theme.S(2) : Theme.S(10)) + Theme.S(18);
                entries[i].Bounds = new Rectangle(Theme.S(4), y, w, itemH);
                y += itemH + Theme.S(2);
            }
        }

        void AnimateHovers()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool any = false;
                for (int i = 0; i < entries.Count && i < hoverAlpha.Length; i++)
                {
                    bool m;
                    float target = (i == hoverIndex && i != selectedIndex) ? 1f : 0f;
                    hoverAlpha[i] = FluidClock.Lerp(hoverAlpha[i], target, 18f, dt, out m);
                    if (m) any = true;
                }
                Invalidate();
                return any;
            });
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = -1;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Bounds.Contains(e.Location)) { hit = i; break; }
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            if (hit != hoverIndex) { hoverIndex = hit; AnimateHovers(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1) { hoverIndex = -1; AnimateHovers(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Bounds.Contains(e.Location))
                {
                    if (PageSelected != null) PageSelected(entries[i].Key);
                    return;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Sidebar);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // Hover pill halus untuk item yang sedang dilewati kursor
            for (int i = 0; i < entries.Count && i < hoverAlpha.Length; i++)
            {
                if (hoverAlpha[i] <= 0.01f) continue;
                Rectangle hr = entries[i].Bounds;
                using (GraphicsPath hp = Theme.Round(hr, Theme.S(9)))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(145 * hoverAlpha[i]), 255, 255, 255)))
                    e.Graphics.FillPath(hb, hp);
            }

            // Sliding Active Pill (meluncur mulus antar menu!)
            if (selectedIndex >= 0 && selectedIndex < entries.Count)
            {
                if (pillY < 0f) { pillY = entries[selectedIndex].Bounds.Y; pillH = entries[selectedIndex].Bounds.Height; }
                RectangleF activeR = new RectangleF(Theme.S(4), pillY, Math.Max(80, Width - Theme.S(8)), pillH);
                RectangleF shadowR = new RectangleF(activeR.X, activeR.Y + 1.2f, activeR.Width, activeR.Height);

                using (GraphicsPath sp = Theme.Round(shadowR, Theme.S(9)))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(14, 20, 42, 80)))
                    e.Graphics.FillPath(sb, sp);

                using (GraphicsPath ap = Theme.Round(activeR, Theme.S(9)))
                using (SolidBrush ab = new SolidBrush(Theme.Surface))
                using (Pen ar = new Pen(Theme.Border, 1.0f))
                {
                    e.Graphics.FillPath(ab, ap);
                    e.Graphics.DrawPath(ar, ap);
                }

                // Aksen bar vertikal tipis modern di sisi kiri pil aktif
                Color barCol = entries[selectedIndex].Dot;
                float barH = Theme.S(14);
                using (GraphicsPath bp = Theme.Round(new RectangleF(activeR.X + Theme.S(6), activeR.Y + (activeR.Height - barH) / 2f, Theme.S(3), barH), 2f))
                using (SolidBrush bb = new SolidBrush(barCol))
                    e.Graphics.FillPath(bb, bp);
            }

            // Label grup kecil & teks tiap item
            using (Font groupFont = Theme.Semi(7.4f))
            using (Font normalFont = Theme.Font(9.1f))
            using (Font activeFont = Theme.Semi(9.1f))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    Entry en = entries[i];
                    if (!string.IsNullOrEmpty(en.Group))
                    {
                        Rectangle gr = new Rectangle(Theme.S(16), en.Bounds.Y - Theme.S(18), Width - Theme.S(24), Theme.S(16));
                        TextRenderer.DrawText(e.Graphics, en.Group.ToUpperInvariant(), groupFont, gr,
                            Color.FromArgb(132, 146, 168),
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    }

                    bool sel = (i == selectedIndex);
                    float iconSz = Theme.S(15);
                    float ix = en.Bounds.X + Theme.S(13);
                    float iy = en.Bounds.Y + (en.Bounds.Height - iconSz) / 2f;
                    Color iconCol = sel ? en.Dot : SkyTheme.Mix(Theme.Muted, en.Dot, hoverAlpha[i] * 0.55);
                    LucideIcons.Draw(e.Graphics, en.Icon, ix, iy, iconSz, iconCol);

                    Rectangle tr = new Rectangle(en.Bounds.X + Theme.S(36), en.Bounds.Y, en.Bounds.Width - Theme.S(42), en.Bounds.Height);
                    TextRenderer.DrawText(e.Graphics, en.Label, sel ? activeFont : normalFont, tr,
                        sel ? Theme.Text : Theme.Muted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    // ---------- STAGE VIEWPORT DENGAN ANIMASI REVEAL 0-STUTTER (PREWARMED BITBLT + VEIL FADE) ----------
    class AnimatedPageHost : Panel
    {
        readonly Dictionary<Control, Bitmap> snapCache = new Dictionary<Control, Bitmap>();
        readonly Queue<Control> warmQueue = new Queue<Control>();
        readonly Timer warmTimer = new Timer { Interval = 36 };
        Bitmap currentSnap;
        float progress = 1f;
        int slideDir = 1;
        Control activePage;

        public AnimatedPageHost()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Back;
            warmTimer.Tick += delegate { WarmNext(); };
        }

        public void SchedulePrewarm()
        {
            warmQueue.Clear();
            foreach (Control c in Controls)
                if (c != activePage && !snapCache.ContainsKey(c))
                    warmQueue.Enqueue(c);
            if (warmQueue.Count > 0 && !warmTimer.Enabled)
                warmTimer.Start();
        }

        void EnqueueRefresh(Control c)
        {
            if (c == null) return;
            Bitmap old;
            if (snapCache.TryGetValue(c, out old))
            {
                snapCache.Remove(c);
                if (old != null && old != currentSnap) old.Dispose();
            }
            if (!warmQueue.Contains(c)) warmQueue.Enqueue(c);
            if (!warmTimer.Enabled) warmTimer.Start();
        }

        void WarmNext()
        {
            if (IsDisposed || Width < 80 || Height < 80 || !Visible) { warmTimer.Stop(); return; }
            if (FluidClock.IsBusy) return;  // jangan ganggu frame animasi yang sedang berjalan
            while (warmQueue.Count > 0)
            {
                Control p = warmQueue.Dequeue();
                if (p == null || p.IsDisposed || p == activePage || snapCache.ContainsKey(p)) continue;
                try
                {
                    bool vis = p.Visible;
                    p.Bounds = TargetPageBounds();
                    if (p is Page) ((Page)p).FitChildren();
                    if (!vis) p.Visible = true;
                    CaptureOrCached(p, false);
                    if (!vis) p.Visible = false;
                }
                catch { }
                break; // cukup 1 halaman per tick agar UI tetap 100% responsif
            }
            if (warmQueue.Count == 0) warmTimer.Stop();
        }

        Rectangle TargetPageBounds()
        {
            return new Rectangle(Padding.Left, Padding.Top,
                                 Math.Max(100, Width - Padding.Horizontal),
                                 Math.Max(100, Height - Padding.Vertical));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ClearCache();   // ukuran berubah (mis. Maximize): buat ulang cache secara bertahap di idle
            if (activePage is Page) ((Page)activePage).FitChildren();
            if (Visible && Width >= 80 && Height >= 80) SchedulePrewarm();
        }

        void ClearCache()
        {
            warmQueue.Clear();
            foreach (Bitmap b in snapCache.Values) if (b != null && b != currentSnap) b.Dispose();
            snapCache.Clear();
        }

        Bitmap CaptureOrCached(Control page, bool allowCached)
        {
            Bitmap cached;
            if (allowCached && snapCache.TryGetValue(page, out cached) && cached != null &&
                cached.Width == Width && cached.Height == Height)
                return cached;

            page.Bounds = TargetPageBounds();
            if (page is Page) ((Page)page).FitChildren();
            Bitmap snap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(snap)) g.Clear(Theme.Back);
            page.DrawToBitmap(snap, new Rectangle(page.Left, page.Top, page.Width, page.Height));
            snapCache[page] = snap;
            return snap;
        }

        public void TransitionTo(Control next, int direction, bool animate)
        {
            if (next == null || next == activePage)
            {
                if (next != null && !next.Visible) next.Visible = true;
                return;
            }

            if (!animate || activePage == null || Width < 80 || Height < 80 || !Visible)
            {
                foreach (Control c in Controls) c.Visible = (c == next);
                activePage = next;
                next.Dock = DockStyle.Fill;
                next.BringToFront();
                Invalidate();
                return;
            }

            try
            {
                Control leaving = activePage;
                bool wasVisible = next.Visible;
                if (!snapCache.ContainsKey(next))
                {
                    next.Bounds = TargetPageBounds();
                    if (next is Page) ((Page)next).FitChildren();
                    next.Visible = true;
                }
                currentSnap = CaptureOrCached(next, true);
                if (!wasVisible) next.Visible = false;

                leaving.Visible = false;
                next.Visible = false;
                activePage = next;
                slideDir = direction >= 0 ? 1 : -1;
                progress = 0f;
                Invalidate();   // gambar frame ke-1 seketika (0ms lookup bila sudah prewarmed!)

                FluidClock.Run(dt =>
                {
                    if (IsDisposed) return false;
                    progress += dt / 0.135f;    // 135ms super ringan & tajam
                    if (progress >= 1f)
                    {
                        progress = 1f;
                        currentSnap = null;
                        if (activePage != null && !activePage.IsDisposed)
                        {
                            activePage.Dock = DockStyle.Fill;
                            activePage.Visible = true;
                            activePage.BringToFront();
                        }
                        EnqueueRefresh(leaving);
                        Invalidate();
                        return false;
                    }
                    Invalidate();
                    return true;
                });
            }
            catch
            {
                currentSnap = null;
                foreach (Control c in Controls) c.Visible = (c == next);
                activePage = next;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                warmTimer.Dispose();
                currentSnap = null;
                ClearCache();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Back);
            if (progress >= 1f || currentSnap == null) return;

            // Kurva quintic ease-out (1 - (1-t)^4) dengan BitBlt murni + veil tipis (<0.8ms/frame, bebas ColorMatrix)
            float u = 1f - Math.Min(1f, progress);
            float t = 1f - u * u * u * u;
            int dy = (int)Math.Round(Theme.S(10) * (1f - t) * slideDir);

            e.Graphics.DrawImageUnscaled(currentSnap, 0, dy);

            int veilAlpha = (int)Math.Round(175f * (1f - t));
            if (veilAlpha > 2)
            {
                using (SolidBrush veil = new SolidBrush(Color.FromArgb(veilAlpha, Theme.Back)))
                    e.Graphics.FillRectangle(veil, ClientRectangle);
            }
        }
    }

    // ---------- TILE PRESET MINIMALIS DENGAN ANIMASI HOVER & PILIHAN FLUID ----------
    class PresetTile : Control
    {
        public string TitleText = "", SubText = "";
        public Color Accent = Theme.Blue;
        bool selected, hover;
        float selT, hovT;

        public bool Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; Animate(); }
        }

        public PresetTile(string title, string sub, Color accent)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TitleText = title; SubText = sub; Accent = accent;
            Cursor = Cursors.Hand;
            BackColor = Theme.Back;
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m1, m2;
                selT = FluidClock.Lerp(selT, selected ? 1f : 0f, 18f, dt, out m1);
                hovT = FluidClock.Lerp(hovT, hover ? 1f : 0f, 18f, dt, out m2);
                Invalidate();
                return m1 || m2;
            });
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Animate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Back);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float lift = hovT * 1.2f;
            int rad = Theme.S(13);
            RectangleF shadowR = new RectangleF(1.5f, 2.5f, Width - 4f, Height - 4f);
            RectangleF box = new RectangleF(1f, 1.5f - lift, Width - 3f, Height - 4f);

            using (GraphicsPath sp = Theme.Round(shadowR, rad))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(10 + 12 * Math.Max(selT, hovT)), 20, 40, 78)))
                e.Graphics.FillPath(sb, sp);

            Color fill = SkyTheme.Mix(SkyTheme.Mix(Theme.Surface, Theme.SurfaceHover, hovT), Theme.SelectedBg, selT);
            Color rim = SkyTheme.Mix(SkyTheme.Mix(Theme.Border, Theme.BorderFocus, hovT * 0.7f), Accent, selT);

            using (GraphicsPath cp = Theme.Round(box, rad))
            using (SolidBrush cb = new SolidBrush(fill))
            using (Pen ep = new Pen(rim, 1.0f + selT * 0.6f))
            {
                e.Graphics.FillPath(cb, cp);
                e.Graphics.DrawPath(ep, cp);
            }

            // Indikator cincin / titik halus di pojok kanan atas
            float dotR = Theme.S(4);
            float cx = Width - Theme.S(18), cy = Theme.S(18) - lift;
            using (SolidBrush db = new SolidBrush(SkyTheme.Alpha((int)(95 + 160 * selT), Accent)))
                e.Graphics.FillEllipse(db, cx - dotR, cy - dotR, dotR * 2, dotR * 2);
            if (selT > 0.1f)
                using (Pen ring = new Pen(SkyTheme.Alpha((int)(110 * selT), Accent), 1.0f))
                    e.Graphics.DrawEllipse(ring, cx - dotR - 3f, cy - dotR - 3f, (dotR + 3f) * 2, (dotR + 3f) * 2);

            int padX = Theme.S(14);
            int dy = (int)Math.Round(lift);
            Rectangle titleR = new Rectangle(padX, Theme.S(11) - dy, Width - padX * 2 - Theme.S(12), Theme.S(22));
            Rectangle subR = new Rectangle(padX, Theme.S(35) - dy, Width - padX * 2, Height - Theme.S(44));

            TextRenderer.DrawText(e.Graphics, TitleText, Theme.Semi(9.6f), titleR, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, SubText, Theme.Font(8.4f), subR, Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // ---------- TOMBOL KAPSUL MODERN MINIMALIS (FLUID HOVER & PRESS) ----------
    class PillButton : Control
    {
        public bool Primary;
        public Color OuterColor = Theme.Surface;
        public Color CustomAccent = Color.Empty;
        bool hover, down;
        float hovT, pressT;

        public PillButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(34);
            Width = Theme.S(116);
            Cursor = Cursors.Hand;
            Font = Theme.Semi(9f);
            ForeColor = Theme.Text;
            BackColor = Theme.Surface;
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m1, m2;
                hovT = FluidClock.Lerp(hovT, hover ? 1f : 0f, 20f, dt, out m1);
                pressT = FluidClock.Lerp(pressT, down ? 1f : 0f, 28f, dt, out m2);
                Invalidate();
                return m1 || m2;
            });
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { down = true; Animate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (down) { down = false; Animate(); } base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent is CloudCard ? ((CloudCard)Parent).InnerColor : OuterColor;
            e.Graphics.Clear(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            float inset = pressT * 1.0f;
            RectangleF faceR = new RectangleF(1f + inset, 1f + inset, Width - 3f - inset * 2f, Height - 3f - inset * 2f);
            float rad = faceR.Height / 2f;
            Color accent = CustomAccent.IsEmpty ? Theme.Blue : CustomAccent;

            using (GraphicsPath fp = Theme.Round(faceR, rad))
            {
                if (!Enabled)
                {
                    using (SolidBrush sb = new SolidBrush(Theme.Surface2)) e.Graphics.FillPath(sb, fp);
                    using (Pen pen = new Pen(Theme.Border, 1f)) e.Graphics.DrawPath(pen, fp);
                }
                else if (Primary)
                {
                    Color top = SkyTheme.Mix(Theme.Sky, Color.White, hovT * 0.14);
                    Color bot = SkyTheme.Mix(accent, Color.White, hovT * 0.10);
                    using (LinearGradientBrush gb = new LinearGradientBrush(faceR, top, bot, 90f))
                        e.Graphics.FillPath(gb, fp);
                }
                else
                {
                    Color fill = SkyTheme.Mix(Theme.Surface, Theme.Surface2, hovT * 0.75 + pressT * 0.25);
                    Color rim = SkyTheme.Mix(Theme.Border, Theme.BorderFocus, hovT);
                    using (SolidBrush sb = new SolidBrush(fill)) e.Graphics.FillPath(sb, fp);
                    using (Pen pen = new Pen(rim, 1.0f)) e.Graphics.DrawPath(pen, fp);
                }
            }

            Color textCol = !Enabled ? Theme.Muted : (Primary ? Color.White : ForeColor);
            Rectangle tr = Rectangle.Round(faceR);
            TextRenderer.DrawText(e.Graphics, Text, Font, tr, textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // ---------- CHIP ATURAN INTERAKTIF DENGAN TRANSISI WARNA HALUS ----------
    class RuleChip : Control
    {
        bool active, hover;
        float actT, hovT;
        public string RuleText = "";

        public bool Active
        {
            get { return active; }
            set { if (active == value) return; active = value; Animate(); }
        }

        public RuleChip(string label, string ruleText, bool isActive = false)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = label;
            RuleText = ruleText;
            active = isActive;
            actT = isActive ? 1f : 0f;
            Cursor = Cursors.Hand;
            Font = Theme.Font(8.7f);
            BackColor = Theme.Surface;
            Height = Theme.S(29);
            Size sz = TextRenderer.MeasureText("✓ " + Text, Theme.Semi(8.7f));
            Width = sz.Width + Theme.S(20);
            Margin = new Padding(0, 0, Theme.S(6), Theme.S(6));
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m1, m2;
                actT = FluidClock.Lerp(actT, active ? 1f : 0f, 18f, dt, out m1);
                hovT = FluidClock.Lerp(hovT, hover ? 1f : 0f, 18f, dt, out m2);
                Invalidate();
                return m1 || m2;
            });
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Active = !Active; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent != null ? Parent.BackColor : Theme.Surface;
            e.Graphics.Clear(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF r = new RectangleF(1f, 1f, Width - 3f, Height - 3f);
            Color idleFill = SkyTheme.Mix(Color.FromArgb(247, 250, 255), Theme.Surface2, hovT);
            Color fill = SkyTheme.Mix(idleFill, Theme.SelectedBg, actT);
            Color rim = SkyTheme.Mix(SkyTheme.Mix(Theme.Border, Theme.BorderFocus, hovT * 0.6f), Theme.Blue, actT);

            using (GraphicsPath p = Theme.Round(r, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen pen = new Pen(rim, 1.0f + actT * 0.35f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }
            string display = (active ? "✓ " : "+ ") + Text;
            TextRenderer.DrawText(e.Graphics, display, active ? Theme.Semi(8.7f) : Font, Rectangle.Round(r),
                active ? Theme.Blue : Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // ---------- SAKELAR ON/OFF FLUID (KNOB MELUNCUR MULUS) ----------
    class ToggleSwitch : Control
    {
        bool isChecked, hover;
        float animT, hovT;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Animate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(Theme.S(44), Theme.S(24));
            Cursor = Cursors.Hand;
            BackColor = Theme.Surface;
        }

        public void SetInstant(bool value)
        {
            isChecked = value;
            animT = value ? 1f : 0f;
            Invalidate();
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m1, m2;
                animT = FluidClock.Lerp(animT, isChecked ? 1f : 0f, 20f, dt, out m1);
                hovT = FluidClock.Lerp(hovT, hover ? 1f : 0f, 18f, dt, out m2);
                Invalidate();
                return m1 || m2;
            });
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent is CloudCard ? ((CloudCard)Parent).InnerColor : Theme.Surface;
            e.Graphics.Clear(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF track = new RectangleF(1f, 2f, Width - 3f, Height - 5f);
            Color offCol = SkyTheme.Mix(Theme.Surface2, Color.FromArgb(216, 226, 240), hovT);
            Color trackCol = SkyTheme.Mix(offCol, Theme.Blue, animT);
            Color rimCol = SkyTheme.Mix(Theme.Border, Theme.Blue, animT);

            using (GraphicsPath p = Theme.Round(track, track.Height / 2f))
            using (SolidBrush b = new SolidBrush(trackCol))
            using (Pen pen = new Pen(rimCol, 1.0f))
            { e.Graphics.FillPath(b, p); e.Graphics.DrawPath(pen, p); }

            float knobD = track.Height - Theme.S(5);
            float minX = track.X + Theme.S(2.5f == 0 ? 3 : 3);
            float maxX = track.Right - knobD - Theme.S(3);
            float kx = minX + (maxX - minX) * animT;
            float ky = track.Y + (track.Height - knobD) / 2f;

            using (SolidBrush sh = new SolidBrush(Color.FromArgb(24, 15, 30, 55)))
                e.Graphics.FillEllipse(sh, kx, ky + 0.8f, knobD, knobD);
            using (SolidBrush knob = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(knob, kx, ky, knobD, knobD);
        }
    }

    // ---------- SLIDER MINIMALIS FLUID (THUMB MEMBESAR HALUS SAAT DIPEGANG) ----------
    class SkySlider : Control
    {
        int val = 50;
        float visualVal = 50f, activeT;
        bool dragging, hover;
        public event EventHandler ValueChanged;

        public int Value
        {
            get { return val; }
            set
            {
                int clamped = value < 0 ? 0 : value > 100 ? 100 : value;
                if (val == clamped) return;
                val = clamped;
                Animate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public SkySlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Height = Theme.S(26);
            Width = Theme.S(236);
            Cursor = Cursors.Hand;
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m1, m2;
                visualVal = FluidClock.Lerp(visualVal, val, dragging ? 34f : 20f, dt, out m1);
                activeT = FluidClock.Lerp(activeT, (dragging || hover) ? 1f : 0f, 18f, dt, out m2);
                Invalidate();
                return m1 || m2;
            });
        }

        void SetFromMouse(int mx)
        {
            float pad = Theme.S(10);
            float ratio = (mx - pad) / Math.Max(1f, Width - pad * 2f);
            Value = (int)Math.Round(ratio * 100f);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Animate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { dragging = true; SetFromMouse(e.X); Animate(); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFromMouse(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Animate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent is CloudCard ? ((CloudCard)Parent).InnerColor : Theme.Surface;
            e.Graphics.Clear(bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            float pad = Theme.S(10), cy = Height / 2f, w = Width - pad * 2f;
            float th = Theme.S(5);
            using (GraphicsPath track = SkyTheme.Round(pad, cy - th / 2f, w, th, th / 2f))
            using (SolidBrush tb = new SolidBrush(Theme.Surface2))
                e.Graphics.FillPath(tb, track);

            float fillW = Math.Max(th, w * visualVal / 100f);
            using (GraphicsPath fill = SkyTheme.Round(pad, cy - th / 2f, fillW, th, th / 2f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new RectangleF(pad - 1, cy - th, w + 2, th * 2), Theme.Sky, Theme.Blue, 0f))
                e.Graphics.FillPath(fb, fill);

            float kx = pad + w * visualVal / 100f;
            float kr = Theme.S(6) + activeT * Theme.S(2);

            if (activeT > 0.02f)
                using (SolidBrush halo = new SolidBrush(SkyTheme.Alpha((int)(38 * activeT), Theme.Blue)))
                    e.Graphics.FillEllipse(halo, kx - kr - 4f, cy - kr - 4f, (kr + 4f) * 2f, (kr + 4f) * 2f);

            using (SolidBrush knob = new SolidBrush(Color.White))
            using (Pen kp = new Pen(Theme.Blue, 1.8f))
            {
                e.Graphics.FillEllipse(knob, kx - kr, cy - kr, kr * 2f, kr * 2f);
                e.Graphics.DrawEllipse(kp, kx - kr, cy - kr, kr * 2f, kr * 2f);
            }
        }
    }

    // ---------- KARTU PROFIL MASKOT RINGKAS & CLEAN DI SIDEBAR ----------
    class MascotStageBanner : Control
    {
        public MascotMood Mood = MascotMood.Idle;
        public string AssistantTitle = "Friday";
        public string SubtitleText = "Siap menemanimu";
        readonly Timer anim = new Timer();
        readonly Stopwatch clock = new Stopwatch();
        float lookX, lookY, hoverT;
        bool hover;

        int idleTick;

        public MascotStageBanner()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(82);
            BackColor = Theme.Sidebar;
            Cursor = Cursors.Hand;
            clock.Start();
            anim.Interval = 50;
            anim.Tick += (s, e) =>
            {
                if (!Visible || IsDisposed || FluidClock.IsBusy) return;
                Point p = PointToClient(Cursor.Position);
                float dx = Math.Max(-1f, Math.Min(1f, (p.X - Theme.S(34)) / 140f));
                float dy = Math.Max(-1f, Math.Min(1f, (p.Y - Height / 2f) / 110f));
                float targetHov = hover ? 1f : 0f;
                bool moved = Math.Abs(dx - lookX) > 0.01f || Math.Abs(dy - lookY) > 0.01f || Math.Abs(targetHov - hoverT) > 0.01f;
                lookX += (dx - lookX) * 0.26f;
                lookY += (dy - lookY) * 0.26f;
                hoverT += (targetHov - hoverT) * 0.26f;
                idleTick++;
                if (moved || idleTick >= 4) { idleTick = 0; Invalidate(); }
            };
            anim.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) anim.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Mood = Mood == MascotMood.Happy ? MascotMood.Listening : MascotMood.Happy;
            SubtitleText = Mood == MascotMood.Happy ? "Senang menyapamu!" : "Telinga siap mendengar";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Sidebar);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF cardR = new RectangleF(Theme.S(2), Theme.S(2), Width - Theme.S(5), Height - Theme.S(5));
            int rad = Theme.S(14);
            using (GraphicsPath cp = Theme.Round(cardR, rad))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(cardR,
                           Color.White,
                           SkyTheme.Mix(Color.FromArgb(236, 245, 255), SkyTheme.SkySoft, 0.25 + hoverT * 0.2), 35f))
                    e.Graphics.FillPath(bg, cp);
                using (Pen rim = new Pen(SkyTheme.Mix(Theme.Border, Theme.BorderFocus, hoverT * 0.7), 1.0f))
                    e.Graphics.DrawPath(rim, cp);
            }

            float sc = Theme.DpiScale;
            GraphicsState st = e.Graphics.Save();
            e.Graphics.ScaleTransform(sc, sc);
            float cy = (Height / sc) * 0.50f;
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(35, Theme.Sky)))
                e.Graphics.FillEllipse(halo, 13f, cy - 20f, 40f, 40f);
            MascotAvatar.Draw(e.Graphics, 33f, cy + 1f, 16.5f, Mood, clock.Elapsed.TotalMilliseconds, lookX, lookY);
            e.Graphics.Restore(st);

            int textLeft = Theme.S(62);
            Rectangle titleR = new Rectangle(textLeft, Theme.S(15), Width - textLeft - Theme.S(12), Theme.S(24));
            Rectangle subR = new Rectangle(textLeft, Theme.S(39), Width - textLeft - Theme.S(10), Height - Theme.S(46));

            TextRenderer.DrawText(e.Graphics, AssistantTitle, Theme.Bold(11.5f), titleR, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, SubtitleText, Theme.Font(8.3f), subR, Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // ---------- KARTU KARAKTER SUARA CLEAN & FLUID ----------
    class VoiceTile : Control
    {
        public string VoiceId, BadgeText, TitleText, DescText, Lang;
        bool selected, hover;
        float selT, hovT;
        public readonly PillButton PlayBtn;
        public readonly PillButton UseBtn;

        public bool Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; Animate(); }
        }

        public VoiceTile(string id, string badge, string title, string desc, string lang)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            VoiceId = id; BadgeText = badge; TitleText = title; DescText = desc; Lang = lang;
            BackColor = Theme.Back;
            Width = Theme.S(248);
            Height = Theme.S(130);

            PlayBtn = new PillButton { Text = "▶ Dengar", Height = Theme.S(30) };
            UseBtn = new PillButton { Text = "Pakai", Primary = true, Height = Theme.S(30) };
            Controls.Add(PlayBtn);
            Controls.Add(UseBtn);
            LayoutButtons();
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m1, m2;
                selT = FluidClock.Lerp(selT, selected ? 1f : 0f, 18f, dt, out m1);
                hovT = FluidClock.Lerp(hovT, hover ? 1f : 0f, 18f, dt, out m2);
                UpdateChildBg();
                Invalidate();
                return m1 || m2;
            });
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutButtons(); }

        void LayoutButtons()
        {
            if (PlayBtn == null || UseBtn == null) return;
            int pad = Theme.S(14), gap = Theme.S(8);
            int bw = Math.Max(Theme.S(78), (Width - pad * 2 - gap) / 2);
            int by = Height - Theme.S(41);
            PlayBtn.SetBounds(pad, by, bw, Theme.S(30));
            UseBtn.SetBounds(pad + bw + gap, by, bw, Theme.S(30));
            UpdateChildBg();
        }

        Color CurrentFill()
        {
            return SkyTheme.Mix(SkyTheme.Mix(Theme.Surface, Theme.SurfaceHover, hovT), Theme.SelectedBg, selT);
        }

        void UpdateChildBg()
        {
            Color inner = CurrentFill();
            PlayBtn.OuterColor = inner;
            UseBtn.OuterColor = inner;
            PlayBtn.Invalidate();
            UseBtn.Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Animate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Back);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int rad = Theme.S(13);
            RectangleF box = new RectangleF(1f, 1f, Width - 3f, Height - 3.5f);
            Color fill = CurrentFill();
            Color rim = SkyTheme.Mix(SkyTheme.Mix(Theme.Border, Theme.BorderFocus, hovT * 0.7f), Theme.Blue, selT);

            using (GraphicsPath cp = Theme.Round(box, rad))
            using (SolidBrush cb = new SolidBrush(fill))
            using (Pen ep = new Pen(rim, 1.0f + selT * 0.55f))
            {
                e.Graphics.FillPath(cb, cp);
                e.Graphics.DrawPath(ep, cp);
            }

            int pad = Theme.S(14);
            Color badgeCol = VoiceId.StartsWith("local:") ? Theme.Good : Theme.Blue;
            TextRenderer.DrawText(e.Graphics, BadgeText + (selected ? "  •  AKTIF" : ""), Theme.Semi(7.3f),
                new Rectangle(pad, Theme.S(10), Width - pad * 2, Theme.S(15)), badgeCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, TitleText, Theme.Semi(9.8f),
                new Rectangle(pad, Theme.S(27), Width - pad * 2, Theme.S(21)), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, DescText, Theme.Font(8.3f),
                new Rectangle(pad, Theme.S(49), Width - pad * 2, Theme.S(34)), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // ---------- METER GELOMBANG MIKROFON CLEAN ----------
    class MicWavePreview : Control
    {
        public float[] Bands = new float[12];
        public string Caption = "Klik 'Tes Mikrofon 3 Detik' lalu ucapkan satu kalimat.";
        public bool Recording;

        public MicWavePreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(66);
            BackColor = Theme.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Surface);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(1f, 1f, Width - 3f, Height - 3f);
            using (GraphicsPath p = Theme.Round(r, Theme.S(11)))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(247, 250, 255)))
            using (Pen pen = new Pen(Recording ? Theme.Blue : Theme.Border, 1.0f))
            { e.Graphics.FillPath(b, p); e.Graphics.DrawPath(pen, p); }

            int n = Bands != null && Bands.Length > 0 ? Bands.Length : 12;
            float areaW = Math.Min(Theme.S(220), Width * 0.34f);
            float step = areaW / n;
            float midY = Height / 2f;
            for (int i = 0; i < n; i++)
            {
                float v = Bands != null && i < Bands.Length ? Bands[i] : 0.12f;
                if (Recording && v < 0.15f) v = 0.24f + (i % 3) * 0.16f;
                float bh = Math.Max(Theme.S(5), v * (Height * 0.56f));
                float bx = Theme.S(16) + i * step;
                Color col = SkyTheme.Mix(Theme.Blue, Theme.Blush, i / (double)Math.Max(1, n - 1));
                float bw = Math.Max(3.5f, step * 0.48f);
                using (GraphicsPath bp = SkyTheme.Round(bx, midY - bh / 2f, bw, bh, bw / 2f))
                using (SolidBrush bb = new SolidBrush(col))
                    e.Graphics.FillPath(bb, bp);
            }

            int tx = (int)areaW + Theme.S(26);
            TextRenderer.DrawText(e.Graphics, Caption, Theme.Font(8.9f),
                new Rectangle(tx, Theme.S(6), Width - tx - Theme.S(16), Height - Theme.S(12)),
                Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    // ---------- INPUT & DROPDOWN MINIMALIS DENGAN ANIMASI FOKUS RING ----------
    class RoundedInput : Panel
    {
        public readonly TextBox Inner;
        float focusT;

        public RoundedInput(bool multiline = false)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Height = multiline ? Theme.S(118) : Theme.S(33);
            Padding = new Padding(Theme.S(11), Theme.S(6), Theme.S(11), Theme.S(6));

            Inner = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ForeColor = Theme.Text,
                Font = multiline ? new Font("Consolas", 9.3f) : Theme.Font(9.4f),
                Multiline = multiline,
                Dock = DockStyle.Fill
            };
            if (multiline) { Inner.ScrollBars = ScrollBars.Vertical; Inner.AcceptsReturn = true; }
            Inner.GotFocus += (s, e) => AnimateFocus(true);
            Inner.LostFocus += (s, e) => AnimateFocus(false);
            Controls.Add(Inner);
        }

        void AnimateFocus(bool focused)
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m;
                focusT = FluidClock.Lerp(focusT, focused ? 1f : 0f, 18f, dt, out m);
                Invalidate();
                return m;
            });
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

            RectangleF r = new RectangleF(1.5f, 1.5f, Width - 4f, Height - 4f);
            float rad = Inner.Multiline ? Theme.S(10) : Theme.S(9);

            if (focusT > 0.02f)
            {
                RectangleF glowR = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
                using (GraphicsPath gp = Theme.Round(glowR, rad + 1.5f))
                using (Pen gPen = new Pen(SkyTheme.Alpha((int)(55 * focusT), Theme.Sky), 2.2f))
                    e.Graphics.DrawPath(gPen, gp);
            }

            using (GraphicsPath p = Theme.Round(r, rad))
            using (SolidBrush b = new SolidBrush(Color.White))
            using (Pen pen = new Pen(SkyTheme.Mix(Theme.Border, Theme.Blue, focusT), 1.0f + focusT * 0.35f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }
        }
    }

    class RoundedCombo : Control
    {
        readonly List<string> items = new List<string>();
        bool hover;
        float hovT;

        public RoundedCombo(IEnumerable<string> choices = null)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(33);
            Cursor = Cursors.Hand;
            Font = Theme.Font(9.3f);
            BackColor = Color.White;
            if (choices != null) items.AddRange(choices);
        }

        public void AddChoice(string item)
        {
            if (!string.IsNullOrEmpty(item) && !items.Contains(item)) items.Add(item);
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m;
                hovT = FluidClock.Lerp(hovT, hover ? 1f : 0f, 18f, dt, out m);
                Invalidate();
                return m;
            });
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Animate(); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (items.Count == 0) return;
            ContextMenuStrip menu = new ContextMenuStrip { Font = Theme.Font(9.3f), ShowImageMargin = false };
            foreach (string choice in items)
            {
                string val = choice;
                ToolStripMenuItem mi = new ToolStripMenuItem(val);
                if (string.Equals(val, Text, StringComparison.OrdinalIgnoreCase))
                    mi.Font = Theme.Semi(9.3f);
                mi.Click += delegate { Text = val; Invalidate(); };
                menu.Items.Add(mi);
            }
            menu.Show(this, new Point(Theme.S(2), Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color outer = Parent is CloudCard ? ((CloudCard)Parent).InnerColor
                        : (Parent != null ? Parent.BackColor : Theme.Surface);
            e.Graphics.Clear(outer);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF r = new RectangleF(1.5f, 1.5f, Width - 4f, Height - 4f);
            using (GraphicsPath p = Theme.Round(r, Theme.S(9)))
            using (SolidBrush b = new SolidBrush(SkyTheme.Mix(Color.White, Theme.SurfaceHover, hovT)))
            using (Pen pen = new Pen(SkyTheme.Mix(Theme.Border, Theme.BorderFocus, hovT), 1.0f))
            {
                e.Graphics.FillPath(b, p);
                e.Graphics.DrawPath(pen, p);
            }

            Rectangle tr = new Rectangle(Theme.S(12), 0, Width - Theme.S(34), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, tr, Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            float cx = Width - Theme.S(16), cy = Height / 2f;
            using (Pen ch = new Pen(Theme.Muted, 1.6f))
            {
                ch.StartCap = ch.EndCap = LineCap.Round;
                e.Graphics.DrawLine(ch, cx - 3.8f, cy - 1.8f, cx, cy + 2.2f);
                e.Graphics.DrawLine(ch, cx, cy + 2.2f, cx + 3.8f, cy - 1.8f);
            }
        }
    }

    // ---------- PENYIMPAN KONFIGURASI ATOMIK ----------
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

    // ---------- HALAMAN KONTEN MINIMALIS ----------
    class Page : Panel
    {
        public FlowLayoutPanel Body;

        public Page(string title, string subtitle)
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Back;
            AutoScroll = false;

            Panel header = new Panel { Dock = DockStyle.Top, Height = Theme.S(68), BackColor = Theme.Back };
            Label h = new Label
            {
                Text = title,
                UseMnemonic = false,
                ForeColor = Theme.Text,
                BackColor = Theme.Back,
                Font = Theme.Semi(16.5f),
                AutoSize = true,
                Location = new Point(Theme.S(2), Theme.S(2))
            };
            Label sub = new Label
            {
                Text = subtitle,
                UseMnemonic = false,
                ForeColor = Theme.Muted,
                BackColor = Theme.Back,
                Font = Theme.Font(9f),
                AutoSize = true,
                Location = new Point(Theme.S(3), Theme.S(37))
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
                Padding = new Padding(Theme.S(2), Theme.S(2), Theme.S(12), Theme.S(20))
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

    // ---------- TOMBOL CHROME JENDELA CLEAN MINIMAL (MINIMIZE / MAXIMIZE / RESTORE / CLOSE) ----------
    class WindowCtrlBtn : Control
    {
        public string Kind;     // "min", "max", "restore", "close"
        public bool Danger;
        bool hover;
        float hovT;

        public WindowCtrlBtn(string kind, bool danger)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Kind = kind;
            Danger = danger;
            Size = new Size(Theme.S(32), Theme.S(30));
            Cursor = Cursors.Hand;
            BackColor = Theme.Back;
        }

        void Animate()
        {
            FluidClock.Run(dt =>
            {
                if (IsDisposed) return false;
                bool m;
                hovT = FluidClock.Lerp(hovT, hover ? 1f : 0f, 22f, dt, out m);
                Invalidate();
                return m;
            });
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Animate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Animate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Back);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(1f, 1f, Width - 3f, Height - 3f);
            if (hovT > 0.01f)
            {
                Color fill = Danger ? SkyTheme.Alpha((int)(240 * hovT), Theme.Bad)
                                    : SkyTheme.Alpha((int)(220 * hovT), Theme.Surface2);
                using (GraphicsPath bp = Theme.Round(r, Theme.S(8)))
                using (SolidBrush b = new SolidBrush(fill))
                    e.Graphics.FillPath(b, bp);
            }
            Color fg = (Danger && hovT > 0.45f) ? Color.White : Theme.Muted;
            float cx = Width / 2f, cy = Height / 2f, u = Theme.S(5);
            using (Pen pen = new Pen(fg, 1.45f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (Kind == "min")
                {
                    e.Graphics.DrawLine(pen, cx - u, cy, cx + u, cy);
                }
                else if (Kind == "max")
                {
                    e.Graphics.DrawRectangle(pen, cx - u + 0.5f, cy - u + 0.5f, u * 2f - 1f, u * 2f - 1f);
                }
                else if (Kind == "restore")
                {
                    float w = u * 1.55f;
                    e.Graphics.DrawRectangle(pen, cx - u + 2.5f, cy - u, w, w);
                    using (SolidBrush mask = new SolidBrush(hovT > 0.01f ? SkyTheme.Mix(Theme.Back, Theme.Surface2, hovT * 0.85) : Theme.Back))
                        e.Graphics.FillRectangle(mask, cx - u, cy - u + 2.5f, w, w);
                    e.Graphics.DrawRectangle(pen, cx - u, cy - u + 2.5f, w, w);
                }
                else
                {
                    e.Graphics.DrawLine(pen, cx - u + 0.5f, cy - u + 0.5f, cx + u - 0.5f, cy + u - 0.5f);
                    e.Graphics.DrawLine(pen, cx + u - 0.5f, cy - u + 0.5f, cx - u + 0.5f, cy + u - 0.5f);
                }
            }
        }
    }

    // ---------- JENDELA UTAMA FRIDAY STUDIO (SOLID OPAQUE + MAXIMIZABLE + FLUID) ----------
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
        AnimatedPageHost pageHost;
        Panel sidebar, topbar;
        WindowCtrlBtn maxBtn;
        Rectangle restoreBounds;
        bool isMaximized;
        FluidNavList navList;
        MascotStageBanner mascotBanner;
        Label status;
        readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
        readonly Dictionary<string, Control> fields = new Dictionary<string, Control>();
        readonly List<string> pageOrder = new List<string>();
        string currentPageKey = "";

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
            AutoScaleMode = AutoScaleMode.None;

            Text = "Friday Studio — Settings";
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int targetW = Math.Min(Theme.S(1120), wa.Width - Theme.S(40));
            int targetH = Math.Min(Theme.S(760), wa.Height - Theme.S(36));
            Size = new Size(targetW, targetH);
            MinimumSize = new Size(Math.Min(Theme.S(940), targetW), Math.Min(Theme.S(630), targetH));

            FormBorderStyle = FormBorderStyle.None;
            BackColor = Theme.Border;
            Padding = new Padding(1);   // garis tepi 1px solid tegas + pegangan resize tepi jendela
            Font = Theme.Font(9.4f);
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
            ShowPage("Personality", true);
            pageHost.SchedulePrewarm();
            Task t1 = RefreshOllamaModelsAsync();
            Task t2 = RefreshMemoriesAsync();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            mciSendString("close preview", null, 0, IntPtr.Zero);
            base.OnFormClosed(e);
        }

        public void ToggleMaximize()
        {
            if (!isMaximized)
            {
                restoreBounds = Bounds;
                isMaximized = true;
                Padding = new Padding(0);
                Bounds = Screen.FromControl(this).WorkingArea;
                if (maxBtn != null) { maxBtn.Kind = "restore"; maxBtn.Invalidate(); }
            }
            else
            {
                isMaximized = false;
                Padding = new Padding(1);
                if (restoreBounds.Width > 200 && restoreBounds.Height > 200)
                    Bounds = restoreBounds;
                if (maxBtn != null) { maxBtn.Kind = "max"; maxBtn.Invalidate(); }
            }
            ApplyDwm();
            if (pages.ContainsKey(currentPageKey)) pages[currentPageKey].FitChildren();
            Invalidate(true);
        }

        void ApplyDwm()
        {
            try
            {
                // 1 = DWMWCP_DONOTROUND saat maximize penuh, 2 = DWMWCP_ROUND saat normal (100% solid tanpa transparansi)
                int corner = isMaximized ? 1 : 2;
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
            }
            catch { }
        }

        // Memungkinkan resize dari tepi & sudut jendela saat tidak di-maximize
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (!isMaximized && m.Msg == 0x0084 && (int)m.Result == 1)  // WM_NCHITTEST == HTCLIENT
            {
                Point p = PointToClient(Cursor.Position);
                int grip = Theme.S(10);
                bool left = p.X <= grip, right = p.X >= Width - grip;
                bool top = p.Y <= grip, bottom = p.Y >= Height - grip;
                if (top && left) m.Result = (IntPtr)13;
                else if (top && right) m.Result = (IntPtr)14;
                else if (bottom && left) m.Result = (IntPtr)16;
                else if (bottom && right) m.Result = (IntPtr)17;
                else if (left) m.Result = (IntPtr)10;
                else if (right) m.Result = (IntPtr)11;
                else if (top) m.Result = (IntPtr)12;
                else if (bottom) m.Result = (IntPtr)15;
            }
        }

        void BuildChrome()
        {
            // Sidebar kiri utuh dari atas ke bawah (100% solid opaque dengan ikon vektor Lucide)
            int sideW = Theme.S(244);
            sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = sideW,
                BackColor = Theme.Sidebar,
                Padding = new Padding(Theme.S(12), Theme.S(14), Theme.S(12), Theme.S(12))
            };
            sidebar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(Theme.Border, 1.0f))
                    e.Graphics.DrawLine(p, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
            };
            sidebar.MouseDown += Drag;

            mascotBanner = new MascotStageBanner { Dock = DockStyle.Top };
            Panel spacer = new Panel { Dock = DockStyle.Top, Height = Theme.S(8), BackColor = Theme.Sidebar };

            navList = new FluidNavList { Dock = DockStyle.Fill };
            var items = new[]
            {
                new { Key = "Personality",    Label = "Personality & Gaya",   Icon = "sparkles",  Dot = Theme.Blush, Group = "Studio AI" },
                new { Key = "Voice",          Label = "Suara & Mikrofon",     Icon = "mic",       Dot = Theme.Blue,  Group = "" },
                new { Key = "Memory",         Label = "Memori & Fakta",       Icon = "brain",     Dot = Theme.Good,  Group = "" },
                new { Key = "General",        Label = "Identitas & Lokasi",   Icon = "user",      Dot = Theme.Sky,   Group = "Asisten" },
                new { Key = "Listening",      Label = "Kata Panggil",         Icon = "waves",     Dot = Theme.Sky,   Group = "" },
                new { Key = "Conversation",   Label = "Model & Obrolan",      Icon = "message",   Dot = Theme.Blue,  Group = "" },
                new { Key = "Appearance",     Label = "Tampilan & Maskot",    Icon = "palette",   Dot = Theme.Warn,  Group = "" },
                new { Key = "Behavior",       Label = "Perilaku & Fokus",     Icon = "sliders",   Dot = Theme.Warn,  Group = "" },
                new { Key = "Apps & folders", Label = "Aplikasi & Pintasan",  Icon = "folder",    Dot = Theme.Sky,   Group = "Ruang Kerja" },
                new { Key = "Schedule",       Label = "Jadwal Kuliah",        Icon = "calendar",  Dot = Theme.Good,  Group = "" },
                new { Key = "Data",           Label = "Tugas & Catatan",      Icon = "file-text", Dot = Theme.Blush, Group = "" },
                new { Key = "Diagnostics",    Label = "Cek Kesehatan",        Icon = "activity",  Dot = Theme.Good,  Group = "Sistem" },
                new { Key = "Advanced",       Label = "JSON Lanjutan",        Icon = "code",      Dot = Theme.Muted, Group = "" },
            };

            foreach (var it in items)
            {
                pageOrder.Add(it.Key);
                navList.AddEntry(it.Key, it.Label, it.Icon, it.Dot, it.Group);
            }
            navList.PageSelected += key => ShowPage(key, false);

            sidebar.Controls.Add(navList);
            sidebar.Controls.Add(spacer);
            sidebar.Controls.Add(mascotBanner);

            // Area kanan: Topbar drag tipis + tombol Minimize / Maximize / Close + AnimatedPageHost + Footer
            Panel rightPane = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back };

            int topH = Theme.S(46);
            topbar = new Panel { Dock = DockStyle.Top, Height = topH, BackColor = Theme.Back };
            topbar.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                float cy = topbar.Height / 2f;
                SkyTheme.DrawSparkle(e.Graphics, Theme.S(28), cy, Theme.S(5), Theme.Sky);
                TextRenderer.DrawText(e.Graphics, "Friday Studio", Theme.Semi(9.2f),
                    new Rectangle(Theme.S(40), 0, Theme.S(115), topbar.Height),
                    Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, "Pengaturan lokal & kepribadian asisten", Theme.Font(8.6f),
                    new Rectangle(Theme.S(152), 0, Theme.S(320), topbar.Height),
                    Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            topbar.MouseDown += Drag;
            topbar.DoubleClick += delegate { ToggleMaximize(); };

            WindowCtrlBtn close = new WindowCtrlBtn("close", true);
            maxBtn = new WindowCtrlBtn("max", false);
            WindowCtrlBtn min = new WindowCtrlBtn("min", false);
            close.Click += delegate { Close(); };
            maxBtn.Click += delegate { ToggleMaximize(); };
            min.Click += delegate { WindowState = FormWindowState.Minimized; };
            int btnY = (topH - close.Height) / 2;
            close.Location = new Point(rightPane.Width - Theme.S(44), btnY);
            maxBtn.Location = new Point(rightPane.Width - Theme.S(80), btnY);
            min.Location = new Point(rightPane.Width - Theme.S(116), btnY);
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            maxBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            min.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            topbar.Controls.Add(close);
            topbar.Controls.Add(maxBtn);
            topbar.Controls.Add(min);

            int botH = Theme.S(58);
            Panel bottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = botH,
                BackColor = Theme.Surface,
                Padding = new Padding(Theme.S(28), Theme.S(11), Theme.S(24), Theme.S(11))
            };
            bottom.Paint += (s, e) =>
            {
                using (Pen p = new Pen(Theme.Border, 1.0f))
                    e.Graphics.DrawLine(p, 0, 0, bottom.Width, 0);
            };

            status = new Label
            {
                Text = "Siap diatur",
                UseMnemonic = false,
                ForeColor = Theme.Muted,
                BackColor = Theme.Surface,
                Font = Theme.Font(8.8f),
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };

            PillButton restart = new PillButton
            {
                Text = "Simpan & Terapkan",
                Width = Theme.S(172),
                Dock = DockStyle.Right,
                Primary = true,
                OuterColor = Theme.Surface
            };
            restart.Click += delegate { if (SaveAll()) RestartFriday(); };
            Panel gap = new Panel { Width = Theme.S(10), Dock = DockStyle.Right, BackColor = Theme.Surface };
            PillButton save = new PillButton
            {
                Text = "Simpan",
                Width = Theme.S(102),
                Dock = DockStyle.Right,
                OuterColor = Theme.Surface
            };
            save.Click += delegate { SaveAll(); };

            bottom.Controls.Add(status);
            bottom.Controls.Add(save);
            bottom.Controls.Add(gap);
            bottom.Controls.Add(restart);

            pageHost = new AnimatedPageHost
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(Theme.S(28), Theme.S(6), Theme.S(18), Theme.S(8)),
                BackColor = Theme.Back
            };

            rightPane.Controls.Add(pageHost);
            rightPane.Controls.Add(bottom);
            rightPane.Controls.Add(topbar);

            Controls.Add(rightPane);
            Controls.Add(sidebar);
        }

        void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks >= 2 && sender == topbar) { ToggleMaximize(); return; }
            if (isMaximized) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 2, 0);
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
            pageHost.Controls.Add(p);
        }

        void ShowPage(string key, bool instant = false)
        {
            if (!pages.ContainsKey(key)) return;
            int oldIdx = pageOrder.IndexOf(currentPageKey);
            int newIdx = pageOrder.IndexOf(key);
            int dir = (oldIdx < 0 || newIdx >= oldIdx) ? 1 : -1;
            currentPageKey = key;
            navList.SelectKey(key, instant);
            pages[key].FitChildren();
            pageHost.TransitionTo(pages[key], dir, !instant);
        }

        CloudCard Card(Page p, string title, string hint, int logicalHeight = 72)
        {
            CloudCard card = new CloudCard
            {
                Height = Theme.S(logicalHeight),
                Width = Theme.S(780),
                Interactive = true,
                Margin = new Padding(0, 0, 0, Theme.S(8))
            };
            Label t = new Label
            {
                Text = title,
                UseMnemonic = false,
                ForeColor = Theme.Text,
                BackColor = Theme.Surface,
                Font = Theme.Semi(9.8f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(13))
            };
            Label h = new Label
            {
                Text = hint,
                UseMnemonic = false,
                ForeColor = Theme.Muted,
                BackColor = Theme.Surface,
                Font = Theme.Font(8.4f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(37))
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
            int boxW = Theme.S(264);
            if (choices != null)
            {
                RoundedCombo c = new RoundedCombo(choices) { Tag = fallback };
                c.SetBounds(card.Width - boxW - Theme.S(18), Theme.S(19), boxW, Theme.S(33));
                c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                card.Controls.Add(c);
                fields[key] = c;
                input = c;
            }
            else
            {
                RoundedInput ri = new RoundedInput(false);
                ri.SetBounds(card.Width - boxW - Theme.S(18), Theme.S(19), boxW, Theme.S(33));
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
                Location = new Point(card.Width - Theme.S(64), Theme.S(24)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            card.Controls.Add(t);
            fields[key] = t;
        }

        // ---------- 1. PERSONALITY STUDIO ----------
        void BuildPersonalityStudio()
        {
            Page p = pages["Personality"];

            p.Body.Controls.Add(SectionLabel("Gaya Dasar Kepribadian"));

            TableLayoutPanel presetGrid = new TableLayoutPanel
            {
                ColumnCount = 4,
                RowCount = 1,
                Height = Theme.S(104),
                Width = Theme.S(780),
                BackColor = Theme.Back,
                Margin = new Padding(0, 0, 0, Theme.S(10))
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
                    Margin = new Padding(i == 0 ? 0 : Theme.S(4), 0, i == 3 ? 0 : Theme.S(4), 0)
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

            // Kartu Slider Sifat
            CloudCard sliderCard = new CloudCard
            {
                Height = Theme.S(174),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            Label slTitle = new Label
            {
                Text = "Takaran Sifat",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Semi(9.8f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(12))
            };
            sliderCard.Controls.Add(slTitle);

            warmthSlider = AddTraitRow(sliderCard, Theme.S(40),  "Kehangatan",      "Lugas  ↔  Lembut",       55);
            lengthSlider = AddTraitRow(sliderCard, Theme.S(72),  "Panjang Balasan", "Singkat  ↔  Mengalir",   50);
            askSlider    = AddTraitRow(sliderCard, Theme.S(104), "Tanya Balik",     "Jarang  ↔  Aktif",       35);
            humorSlider  = AddTraitRow(sliderCard, Theme.S(136), "Gaya Humor",      "Serius  ↔  Bercanda",    50);
            p.Body.Controls.Add(sliderCard);

            // Kartu Chip Aturan
            CloudCard chipCard = new CloudCard
            {
                Height = Theme.S(164),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            Label chTitle = new Label
            {
                Text = "Aturan & Kebiasaan Khusus",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Semi(9.8f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(12))
            };
            FlowLayoutPanel chipFlow = new FlowLayoutPanel
            {
                Location = new Point(Theme.S(18), Theme.S(38)),
                Size = new Size(chipCard.Width - Theme.S(36), Theme.S(74)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Theme.Surface
            };

            var defaultChips = new[]
            {
                new { Label = "Jangan puitis / lebay",       Rule = "Hindari perumpamaan puitis, kalimat mutiara, atau gaya bahasa dramatis." },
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

            int btnAddW = Theme.S(154);
            customRuleInput = new RoundedInput(false)
            {
                Location = new Point(Theme.S(18), Theme.S(117)),
                Size = new Size(chipCard.Width - Theme.S(44) - btnAddW, Theme.S(33)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            PillButton addRuleBtn = new PillButton
            {
                Text = "+ Tambah Aturan",
                OuterColor = Theme.Surface,
                Location = new Point(chipCard.Width - Theme.S(18) - btnAddW, Theme.S(117)),
                Size = new Size(btnAddW, Theme.S(33)),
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

            // Kartu Editor Persona + Uji Balasan
            CloudCard editorCard = new CloudCard
            {
                Height = Theme.S(288),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            Label edTitle = new Label
            {
                Text = "Prompt Persona (knowledge/friday.md) & Uji Respons",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Semi(9.8f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(12))
            };
            Label edHint = new Label
            {
                Text = "Bekukan teks ini selama pengumpulan dataset fine-tuning agar gaya latihnya tetap konsisten.",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Muted,
                Font = Theme.Font(8.4f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(34))
            };
            personaEditor = new RoundedInput(true)
            {
                Location = new Point(Theme.S(18), Theme.S(58)),
                Size = new Size(editorCard.Width - Theme.S(36), Theme.S(128)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            int testBtnW = Theme.S(154);
            personaTestPrompt = new RoundedInput(false)
            {
                Location = new Point(Theme.S(18), Theme.S(196)),
                Size = new Size(editorCard.Width - Theme.S(44) - testBtnW, Theme.S(33)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            personaTestPrompt.Text = "Hari ini rasanya capek banget, padahal tugas masih numpuk.";

            PillButton testPersonaBtn = new PillButton
            {
                Text = "✦ Tes Balasan",
                Primary = true,
                OuterColor = Theme.Surface,
                Location = new Point(editorCard.Width - Theme.S(18) - testBtnW, Theme.S(196)),
                Size = new Size(testBtnW, Theme.S(33)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            personaTestReply = new Label
            {
                Text = "Klik '✦ Tes Balasan' untuk melihat contoh jawaban model Ollama dengan persona di atas.",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Blue,
                Font = Theme.Font(8.8f),
                Location = new Point(Theme.S(20), Theme.S(237)),
                Size = new Size(editorCard.Width - Theme.S(40), Theme.S(42)),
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
                Font = Theme.Font(9.1f),
                AutoSize = true,
                Location = new Point(Theme.S(18), y + Theme.S(3))
            };
            Label h = new Label
            {
                Text = rangeHint,
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Muted,
                Font = Theme.Font(8.3f),
                AutoSize = true,
                Location = new Point(Theme.S(152), y + Theme.S(4))
            };
            Label valLbl = new Label
            {
                Text = initial + "%",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Blue,
                Font = Theme.Semi(8.9f),
                Size = new Size(Theme.S(42), Theme.S(20)),
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(parent.Width - Theme.S(58), y + Theme.S(3)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            int sw = Theme.S(240);
            SkySlider s = new SkySlider
            {
                Value = initial,
                Location = new Point(parent.Width - sw - Theme.S(64), y),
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
                kv.Value.Selected = kv.Key == id;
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
                Height = Theme.S(90),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            Label sl = new Label
            {
                Text = "Kalimat Uji Suara",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Semi(9.6f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(12))
            };
            voiceSampleBox = new RoundedInput(false)
            {
                Location = new Point(Theme.S(18), Theme.S(41)),
                Size = new Size(sampleCard.Width - Theme.S(36), Theme.S(33)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            voiceSampleBox.Text = "Halo! Aku Friday, siap menemani kamu ngobrol atau ngerjain tugas hari ini.";
            sampleCard.Controls.Add(sl);
            sampleCard.Controls.Add(voiceSampleBox);
            p.Body.Controls.Add(sampleCard);

            p.Body.Controls.Add(SectionLabel("Karakter Suara Mode Bicara (Indonesia) & Perintah (Inggris)"));

            TableLayoutPanel grid = new TableLayoutPanel
            {
                ColumnCount = 3,
                RowCount = 2,
                Height = Theme.S(268),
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
                    Margin = new Padding(col == 0 ? 0 : Theme.S(4), row == 0 ? 0 : Theme.S(4),
                                         col == 2 ? 0 : Theme.S(4), row == 1 ? 0 : Theme.S(4))
                };
                vt.PlayBtn.Click += async delegate { await PreviewVoiceAsync(vid, vlang, vt.PlayBtn); };
                vt.UseBtn.Click += delegate { ApplyVoiceSelection(vid, vtitle); };
                voiceCards[vid] = vt;
                grid.Controls.Add(vt, col, row);
            }
            p.Body.Controls.Add(grid);

            CloudCard micCard = new CloudCard
            {
                Height = Theme.S(136),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            Label ml = new Label
            {
                Text = "Uji Mikrofon & Transkripsi Whisper (3 Detik)",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Semi(9.8f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(15))
            };
            int micBtnW = Theme.S(190);
            PillButton micBtn = new PillButton
            {
                Text = "● Tes Mikrofon 3 Detik",
                Primary = true,
                OuterColor = Theme.Surface,
                Location = new Point(micCard.Width - Theme.S(18) - micBtnW, Theme.S(11)),
                Size = new Size(micBtnW, Theme.S(32)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            micWave = new MicWavePreview
            {
                Location = new Point(Theme.S(18), Theme.S(52)),
                Size = new Size(micCard.Width - Theme.S(36), Theme.S(68)),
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
                kv.Value.Selected = kv.Key.Equals(activeTalk, StringComparison.OrdinalIgnoreCase)
                                 || kv.Key.Equals(cmdV, StringComparison.OrdinalIgnoreCase);
        }

        // ---------- 3. MEMORY STUDIO (friday.db) ----------
        void BuildMemoryStudio()
        {
            Page p = pages["Memory"];

            CloudCard addCard = new CloudCard
            {
                Height = Theme.S(92),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(10))
            };
            Label al = new Label
            {
                Text = "Tambah Fakta Manual ke Ingatan Friday (memory/friday.db)",
                UseMnemonic = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Semi(9.6f),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(12))
            };
            int kindW = Theme.S(138), saveBtnW = Theme.S(146);
            memoryKindBox = new RoundedCombo(new[] { "diminta", "semantik", "episodik", "hubungan", "prosedur" })
            {
                Text = "diminta",
                Location = new Point(Theme.S(18), Theme.S(42)),
                Width = kindW
            };
            memoryNewBox = new RoundedInput(false)
            {
                Location = new Point(Theme.S(26) + kindW, Theme.S(42)),
                Size = new Size(addCard.Width - kindW - saveBtnW - Theme.S(52), Theme.S(33)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            PillButton addBtn = new PillButton
            {
                Text = "+ Simpan Fakta",
                Primary = true,
                OuterColor = Theme.Surface,
                Location = new Point(addCard.Width - Theme.S(18) - saveBtnW, Theme.S(42)),
                Size = new Size(saveBtnW, Theme.S(33)),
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

            Panel bar = new Panel { Height = Theme.S(36), Width = Theme.S(780), BackColor = Theme.Back, Margin = new Padding(0, 0, 0, Theme.S(6)) };
            memorySummaryLabel = new Label
            {
                Text = "Memuat ingatan...",
                UseMnemonic = false,
                BackColor = Theme.Back,
                ForeColor = Theme.Muted,
                Font = Theme.Font(8.9f),
                AutoSize = true,
                Location = new Point(Theme.S(4), Theme.S(8))
            };
            int relW = Theme.S(118);
            PillButton reloadBtn = new PillButton
            {
                Text = "↻ Segarkan",
                OuterColor = Theme.Back,
                Location = new Point(bar.Width - relW, Theme.S(2)),
                Size = new Size(relW, Theme.S(31)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            reloadBtn.Click += async delegate { await RefreshMemoriesAsync(); };
            bar.Controls.Add(memorySummaryLabel);
            bar.Controls.Add(reloadBtn);
            p.Body.Controls.Add(bar);

            memoryListPanel = new FlowLayoutPanel
            {
                Width = Theme.S(780),
                Height = Theme.S(390),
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
                ForeColor = Theme.Muted,
                Font = Theme.Semi(8.8f),
                AutoSize = true,
                Margin = new Padding(Theme.S(2), Theme.S(2), 0, Theme.S(6))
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
                Height = Theme.S(230),
                Width = Theme.S(780),
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(236, 241, 248),
                ForeColor = Theme.Text,
                Font = Theme.Font(9.1f),
                RowHeadersVisible = false,
                AllowUserToAddRows = true,
                AllowUserToDeleteRows = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                Dock = DockStyle.Fill
            };
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(247, 250, 255);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.Semi(8.7f);
            g.ColumnHeadersHeight = Theme.S(34);
            g.DefaultCellStyle.BackColor = Color.White;
            g.DefaultCellStyle.SelectionBackColor = Theme.SelectedBg;
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(251, 253, 255);
            g.RowTemplate.Height = Theme.S(31);
            foreach (string col in columns) g.Columns.Add(col.ToLowerInvariant().Replace(" ", "_"), col);
            return g;
        }

        void GridCard(Page p, string title, string hint, DataGridView grid, int height = 240)
        {
            Label h = new Label { Text = title, UseMnemonic = false, BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Semi(10.2f), AutoSize = true, Margin = new Padding(2, 6, 0, 2) };
            Label sub = new Label { Text = hint, UseMnemonic = false, BackColor = Theme.Back, ForeColor = Theme.Muted, Font = Theme.Font(8.6f), AutoSize = true, Margin = new Padding(2, 0, 0, 6) };
            CloudCard wrap = new CloudCard
            {
                Height = Theme.S(height),
                Width = Theme.S(780),
                Padding = new Padding(Theme.S(8), Theme.S(6), Theme.S(8), Theme.S(8)),
                Margin = new Padding(0, 0, 0, Theme.S(14))
            };
            wrap.Controls.Add(grid);
            p.Body.Controls.Add(h);
            p.Body.Controls.Add(sub);
            p.Body.Controls.Add(wrap);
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
            GridCard(pages["Schedule"], "Jadwal Kuliah Mingguan", "Gunakan nama hari Bahasa Inggris (monday..saturday) dan jam 24-jam HH:MM.", schedule, 390);
        }

        TextBox Editor(Page p, string hint, int logicalHeight = 205)
        {
            Label h = new Label { Text = hint, UseMnemonic = false, BackColor = Theme.Back, ForeColor = Theme.Muted, Font = Theme.Font(8.8f), AutoSize = true, Margin = new Padding(2, 4, 0, 6) };
            RoundedInput box = new RoundedInput(true)
            {
                Height = Theme.S(logicalHeight),
                Width = Theme.S(780),
                Margin = new Padding(0, 0, 0, Theme.S(14))
            };
            p.Body.Controls.Add(h);
            p.Body.Controls.Add(box);
            return box.Inner;
        }

        void BuildData()
        {
            Page p = pages["Data"];
            deadlines = Editor(p, "Daftar Deadline (tugas.txt) — satu baris per tugas: 2027-01-15 | Laporan Akhir");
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
                Width = Theme.S(224),
                Height = Theme.S(36),
                Margin = new Padding(0, 2, 0, Theme.S(10))
            };
            run.Click += async delegate { await RunDoctor(); };
            p.Body.Controls.Add(run);
            diagnostics = Editor(p, "Hasil diagnosa instalasi, mikrofon, RAM, dan model:", 395);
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
                status.Text = "Dimuat  •  " + store.Path;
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
                if (t != null) t.SetInstant(store.Bool(pair.Key, t.Checked));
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
            deadlines.Text = ToCrLf(Read("tugas.txt"));
            notes.Text = ToCrLf(Read("catatan.txt"));
            if (File.Exists(PersonaPath))
            {
                personaEditor.Text = ToCrLf(File.ReadAllText(PersonaPath, Encoding.UTF8).Trim());
                foreach (RuleChip chip in ruleChips)
                    chip.Active = personaEditor.Text.IndexOf(chip.RuleText, StringComparison.OrdinalIgnoreCase) >= 0;
            }
            else RebuildPersonaDraft();
        }

        static string ToCrLf(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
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
                mascotBanner.SubtitleText = "Tersimpan dengan aman!";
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
                        Height = Theme.S(62),
                        Interactive = true,
                        Margin = new Padding(0, 0, 0, Theme.S(7))
                    };
                    Label tag = new Label
                    {
                        Text = kind.ToUpperInvariant() + "  •  " + dt,
                        UseMnemonic = false,
                        BackColor = Theme.Surface,
                        ForeColor = Theme.Blue,
                        Font = Theme.Semi(7.6f),
                        AutoSize = true,
                        Location = new Point(Theme.S(16), Theme.S(10))
                    };
                    Label body = new Label
                    {
                        Text = txt,
                        UseMnemonic = false,
                        BackColor = Theme.Surface,
                        ForeColor = Theme.Text,
                        Font = Theme.Font(9.3f),
                        Location = new Point(Theme.S(16), Theme.S(29)),
                        Size = new Size(cardW - Theme.S(126), Theme.S(24)),
                        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                        AutoEllipsis = true
                    };
                    int delW = Theme.S(80);
                    PillButton del = new PillButton
                    {
                        Text = "Hapus",
                        OuterColor = Theme.Surface,
                        ForeColor = Theme.Bad,
                        Location = new Point(cardW - delW - Theme.S(16), Theme.S(15)),
                        Size = new Size(delW, Theme.S(30)),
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
            mascotBanner.SubtitleText = output.Contains("[FAIL]") ? "Ada komponen perlu dicek" : "Semua komponen sehat";
            status.Text = "Pemeriksaan selesai";
        }

        void RestartFriday()
        {
            if (MessageBox.Show("Friday akan dimatikan sebentar lalu dinyalakan ulang dengan pengaturan baru. Lanjutkan?",
                                "Terapkan Pengaturan", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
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
