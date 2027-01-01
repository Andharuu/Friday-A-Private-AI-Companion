using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

public partial class ClipboardOverlay
{
    // Jendela Mode Bicara Sky-Cloud: header langit berawan + maskot ekspresif,
    // bubble percakapan membal, gelembung draf suara real-time, dan Voice Stage Bar 16-band.
    class ChatWindow : GlassWindow
    {
        class Line
        {
            public bool Mine;
            public string Text;
            public RectangleF Box;
            public double Born;
        }

        [DllImport("dwmapi.dll", EntryPoint = "DwmFlush")] static extern int Flush();

        static int width = 420, height = 540;          // diingat selama Friday berjalan
        static Point? place;                           // pojok kiri atas kartu di layar
        readonly List<Line> lines = new List<Line>();
        readonly float s;
        readonly Timer stageTimer = new Timer();
        readonly Stopwatch animClock = new Stopwatch();
        readonly float[] rawBands = new float[12];
        readonly float[] smoothBands = new float[16];
        Bitmap desktop;                                // layar belakang yang diburamkan
        string status = "", draftText = "";
        bool micOpen, aiThinking, aiSpeaking, typingMode;
        float smoothRms;
        float scroll, maxScroll;                       // 0 = paling bawah
        int mode;                                      // 1 = geser, 2 = ubah ukuran
        int hoverControl;                              // 0=none, 1=close, 2=mic, 3=kbd, 4=cancelDraft, 5=interrupt
        double lastActionClickMs = -10000;
        Point grabbed, startPlace;
        Size startSize;

        RectangleF closeRect, micBtnRect, kbdBtnRect, cancelDraftRect, interruptRect;

        public event Action Closing2;
        public event Action MicClicked;
        public event Action TypeClicked;
        public event Action CancelDraftClicked;
        public event Action InterruptClicked;

        public ChatWindow(float scale)
        {
            s = scale;
            animClock.Start();
            stageTimer.Interval = 33;      // ~30 FPS saat ada aktivitas suara atau animasi bubble
            stageTimer.Tick += (sender, e) => TickStage();
        }

        double NowMs { get { return animClock.Elapsed.TotalMilliseconds; } }

        void TickStage()
        {
            if (IsDisposed || !Visible) return;
            float rms; byte vState;
            bool hasMeter = SkyMotion.TryReadVoiceMeter(rawBands, out rms, out vState);
            if (!hasMeter) rms = 0f;

            smoothRms += (rms - smoothRms) * 0.35f;

            // Interpolasi 12 pita spektrum ke 16 batang kapsul dengan peluruhan mulus
            double t = NowMs;
            for (int i = 0; i < 16; i++)
            {
                float target = 0.06f;
                if (micOpen)
                {
                    float pos = i * 11f / 15f;
                    int lo = (int)pos, hi = Math.Min(11, lo + 1);
                    float frac = pos - lo;
                    float band = hasMeter ? (rawBands[lo] * (1f - frac) + rawBands[hi] * frac) : 0f;
                    // Bila user belum bersuara, beri napas gelombang kecil agar terlihat mic siap menangkap
                    float idleWave = (float)(0.08 + 0.05 * Math.Sin(t / 190.0 + i * 0.55));
                    target = Math.Max(idleWave, Math.Min(1f, band * 1.15f));
                }
                else if (aiSpeaking)
                {
                    target = (float)(0.18 + 0.58 * Math.Abs(Math.Sin(t / (115.0 + (i % 4) * 28.0) + i * 0.62)
                                                          * Math.Cos(t / 260.0 + i * 0.25)));
                }
                else if (aiThinking)
                {
                    target = (float)(0.12 + 0.24 * Math.Max(0, Math.Sin(t / 180.0 - i * 0.42)));
                }
                smoothBands[i] += (target - smoothBands[i]) * (target > smoothBands[i] ? 0.48f : 0.24f);
            }

            bool recentBubble = lines.Count > 0 && (t - lines[lines.Count - 1].Born) < 340;
            bool recentClick = (t - lastActionClickMs) < 360;
            if (micOpen || aiSpeaking || aiThinking || draftText.Length > 0 || recentBubble || recentClick)
                Render();
        }

        public void Add(bool mine, string text)
        {
            if (mine) draftText = "";
            lines.Add(new Line { Mine = mine, Text = text, Born = NowMs });
            if (lines.Count > 60) lines.RemoveAt(0);
            scroll = 0;
            if (mode == 0 && DesktopNeedsRefresh()) Snapshot();
            Render();
        }

        bool DesktopNeedsRefresh() { return desktop == null; }

        public void SetHearing(string text)
        {
            string clean = (text ?? "").Trim();
            if (clean == draftText) return;
            draftText = clean;
            scroll = 0;
            Render();
        }

        public void SetVoiceState(bool listeningNow, bool thinkingNow, bool speakingNow, bool typingNow)
        {
            micOpen = listeningNow && !typingNow;
            aiThinking = thinkingNow;
            aiSpeaking = speakingNow;
            typingMode = typingNow;
            if (!micOpen && !aiThinking) draftText = "";
            Render();
        }

        public void SetStatus(string text)
        {
            status = text ?? "";
            string low = status.ToLowerInvariant();
            if (low.Contains("mendengarkan")) { micOpen = true; aiThinking = false; aiSpeaking = false; typingMode = false; }
            else if (low.Contains("berpikir") || low.Contains("memuat") || low.Contains("menyiapkan"))
            { micOpen = false; aiThinking = true; aiSpeaking = false; }
            else if (low.Contains("berbicara")) { micOpen = false; aiThinking = false; aiSpeaking = true; draftText = ""; }
            else if (low.Contains("ketik")) { micOpen = false; typingMode = true; draftText = ""; }
            Render();
        }

        public void Open()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            width = Math.Max(340, Math.Min(780, width));
            height = Math.Max(300, Math.Min(height, Math.Max(300, (int)(area.Height / s) - 100)));
            if (place == null)
                place = new Point(area.Right - (int)((width + 18) * s), area.Bottom - (int)((height + 98) * s));
            Show();
            Snapshot();
            stageTimer.Start();
            Render();
        }

        void Snapshot()
        {
            try
            {
                using (Bitmap empty = new Bitmap(1, 1, PixelFormat.Format32bppArgb))
                    Present(empty, Left, Top);
                Flush();
                Thread.Sleep(18);
                Rectangle all = Screen.PrimaryScreen.Bounds;
                using (Bitmap shot = new Bitmap(all.Width, all.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(shot))
                        g.CopyFromScreen(all.X, all.Y, 0, 0, all.Size);
                    if (desktop != null) desktop.Dispose();
                    desktop = DialogPainter.Blur(shot);
                }
            }
            catch (Exception) { }
        }

        MascotMood CurrentMood()
        {
            if (micOpen) return MascotMood.Listening;
            if (aiThinking) return MascotMood.Thinking;
            if (aiSpeaking) return MascotMood.Speaking;
            if (typingMode) return MascotMood.Idle;
            return MascotMood.Idle;
        }

        public Bitmap Compose(Bitmap backdrop)
        {
            double t = NowMs;
            int canvasW = Math.Max(64, (int)((width + Glass.PAD * 2) * s));
            int canvasH = Math.Max(64, (int)((height + Glass.PAD * 2) * s));
            Bitmap bmp = new Bitmap(canvasW, canvasH, PixelFormat.Format32bppArgb);

            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                float x = Glass.PAD, y = Glass.PAD;
                const float HEADER_H = 68f, STAGE_H = 82f;

                // Kartu utama Sky-Cloud dengan langit biru cerah & siluet awan di header
                SkyTheme.DrawSkyCard(g, x, y, width, height, 26f, s, backdrop, HEADER_H + 10f);
                g.ScaleTransform(s, s);

                // ---------- HEADER ----------
                MascotMood mood = CurrentMood();
                float voiceLvl = micOpen ? Math.Min(1f, smoothRms * 4.2f) : (aiSpeaking ? 0.55f : 0f);
                using (SolidBrush avatarPlate = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                    g.FillEllipse(avatarPlate, x + 16, y + 13, 42, 42);
                using (Pen avatarRim = new Pen(SkyTheme.CloudBorder, 1.4f))
                    g.DrawEllipse(avatarRim, x + 16, y + 13, 42, 42);
                MascotAvatar.Draw(g, x + 37f, y + 35.5f, 14.5f, mood, t, 0f, 0f, voiceLvl);

                using (Font titleFont = SkyTheme.Title(15f))
                using (Font subFont = SkyTheme.Text(12f, true))
                using (SolidBrush inkBrush = new SolidBrush(SkyTheme.Ink))
                using (SolidBrush subBrush = new SolidBrush(Color.FromArgb(220, 38, 62, 94)))
                {
                    g.DrawString(ASSISTANT_NAME, titleFont, inkBrush, x + 66, y + 14);
                    string badgeText = micOpen    ? "Mendengarkan suaramu..."
                                     : aiThinking ? "Sedang mencerna..."
                                     : aiSpeaking ? "Sedang berbicara"
                                     : typingMode ? "Mode ketik (mikrofon mati)"
                                     : (status.Length > 0 ? status : "Teman ngobrol lokal");
                    Color dotColor = micOpen ? SkyTheme.MintGood : aiThinking ? SkyTheme.SunWarn
                                   : aiSpeaking ? SkyTheme.BubbleMine : SkyTheme.InkMuted;
                    using (SolidBrush dot = new SolidBrush(dotColor))
                        g.FillEllipse(dot, x + 68, y + 39, 7.5f, 7.5f);
                    g.DrawString(badgeText, subFont, subBrush, x + 80, y + 35);
                }

                // Tombol tutup kapsul putih bulat di pojok kanan atas
                closeRect = new RectangleF(x + width - 44, y + 18, 28, 28);
                using (GraphicsPath cp = SkyTheme.Round(closeRect.X, closeRect.Y, closeRect.Width, closeRect.Height, 14f))
                using (SolidBrush cb = new SolidBrush(hoverControl == 1 ? SkyTheme.Alpha(235, SkyTheme.CoralBad) : Color.FromArgb(215, 255, 255, 255)))
                using (Pen cr = new Pen(hoverControl == 1 ? SkyTheme.CoralBad : SkyTheme.CloudBorder, 1.3f))
                {
                    g.FillPath(cb, cp);
                    g.DrawPath(cr, cp);
                }
                using (Font xf = SkyTheme.Text(13f, true))
                using (SolidBrush xb = new SolidBrush(hoverControl == 1 ? Color.White : SkyTheme.Ink))
                    g.DrawString("\u2715", xf, xb, closeRect.X + 7.5f, closeRect.Y + 5f);

                using (Pen headerDiv = new Pen(SkyTheme.Alpha(140, SkyTheme.CloudBorder), 1.1f))
                    g.DrawLine(headerDiv, x + 16, y + HEADER_H, x + width - 16, y + HEADER_H);

                // ---------- AREA PESAN + GELEMBUNG LIVE CAPTURE ----------
                float viewTop = y + HEADER_H + 6f;
                float viewH = height - HEADER_H - STAGE_H - 12f;
                int maxTextW = width - 108;

                using (Font body = SkyTheme.Text(14f, false))
                using (Font smallBold = SkyTheme.Text(11.5f, true))
                {
                    var sizes = new SizeF[lines.Count];
                    float total = 8f;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        SizeF sz = g.MeasureString(lines[i].Text, body, maxTextW);
                        sizes[i] = new SizeF((float)Math.Ceiling(sz.Width) + 8, (float)Math.Ceiling(sz.Height) + 2);
                        total += sizes[i].Height + 28f;
                    }

                    // Hitung ruang untuk gelembung draf suara langsung (muncul saat user bicara atau ada draf)
                    bool showDraftBubble = draftText.Length > 0 || (micOpen && smoothRms > 0.08f);
                    string draftDisplay = draftText.Length > 0 ? draftText : "Mendengarkan suaramu...";
                    SizeF draftSz = SizeF.Empty;
                    float draftH = 0f, draftW = 0f;
                    if (showDraftBubble)
                    {
                        draftSz = g.MeasureString(draftDisplay, body, maxTextW - 18);
                        draftW = Math.Max(168f, (float)Math.Ceiling(draftSz.Width) + 34f);
                        draftH = (float)Math.Ceiling(draftSz.Height) + 36f;
                        total += draftH + 12f;
                    }

                    maxScroll = Math.Max(0, total - viewH);
                    scroll = Math.Max(0, Math.Min(scroll, maxScroll));

                    float top = viewTop + 4f - (maxScroll - scroll);
                    g.SetClip(new RectangleF(x + 2, viewTop, width - 4, viewH));

                    // Petunjuk ramah bila belum ada pesan
                    if (lines.Count == 0 && !showDraftBubble)
                    {
                        using (SolidBrush hintB = new SolidBrush(SkyTheme.InkMuted))
                        using (StringFormat center = new StringFormat { Alignment = StringAlignment.Center })
                        {
                            g.DrawString("Mulai bicara dalam Bahasa Indonesia,\natau klik ikon keyboard di bawah untuk mengetik.",
                                         smallBold, hintB, new RectangleF(x + 28, viewTop + viewH * 0.34f, width - 56, 52), center);
                        }
                    }

                    for (int i = 0; i < lines.Count; i++)
                    {
                        float bw = sizes[i].Width + 26f, bh = sizes[i].Height + 18f;
                        float bx = lines[i].Mine ? x + width - bw - 18f : x + 18f;
                        lines[i].Box = new RectangleF(bx, top, bw, bh);

                        if (top + bh > viewTop && top < viewTop + viewH)
                        {
                            float pop = SkyMotion.PopScale(t - lines[i].Born, 230.0);
                            GraphicsState bs = g.Save();
                            if (Math.Abs(pop - 1f) > 0.004f)
                            {
                                float ox = lines[i].Mine ? bx + bw - 12f : bx + 12f;
                                float oy = top + bh * 0.5f;
                                g.TranslateTransform(ox, oy);
                                g.ScaleTransform(pop, pop);
                                g.TranslateTransform(-ox, -oy);
                            }

                            DrawChatBubble(g, bx, top, bw, bh, lines[i].Mine);
                            using (SolidBrush tb = new SolidBrush(lines[i].Mine ? Color.White : SkyTheme.Ink))
                                g.DrawString(lines[i].Text, body, tb,
                                             new RectangleF(bx + 13f, top + 9f, sizes[i].Width + 2f, sizes[i].Height + 2f));
                            g.Restore(bs);
                        }
                        top += bh + 10f;
                    }

                    // Gelembung transkrip langsung ("Suara yang tertangkap komputer")
                    cancelDraftRect = RectangleF.Empty;
                    if (showDraftBubble)
                    {
                        float bx = x + width - draftW - 18f;
                        if (top + draftH > viewTop && top < viewTop + viewH)
                        {
                            using (GraphicsPath dp = SkyTheme.Round(bx, top, draftW, draftH, 16f))
                            using (SolidBrush df = new SolidBrush(Color.FromArgb(230, 226, 240, 255)))
                            using (Pen dr = new Pen(SkyTheme.BubbleMine, 1.5f))
                            {
                                dr.DashStyle = DashStyle.Dash;
                                g.FillPath(df, dp);
                                g.DrawPath(dr, dp);
                            }

                            // Titik rekaman berdenyut + label "Suaramu ditangkap" + tombol Batal
                            float pulse = (float)(0.55 + 0.45 * Math.Sin(t / 150.0));
                            using (SolidBrush rec = new SolidBrush(SkyTheme.Alpha((int)(150 + 100 * pulse), SkyTheme.CoralBad)))
                                g.FillEllipse(rec, bx + 12f, top + 9.5f, 7.5f, 7.5f);
                            using (SolidBrush capB = new SolidBrush(SkyTheme.BubbleMine))
                                g.DrawString("Suara tertangkap", smallBold, capB, bx + 23f, top + 6.5f);

                            cancelDraftRect = new RectangleF(bx + draftW - 56f, top + 5f, 48f, 18f);
                            using (GraphicsPath cp = SkyTheme.Round(cancelDraftRect.X, cancelDraftRect.Y, cancelDraftRect.Width, cancelDraftRect.Height, 9f))
                            using (SolidBrush cb = new SolidBrush(hoverControl == 4 ? SkyTheme.CoralBad : Color.White))
                            using (Pen cr = new Pen(SkyTheme.Alpha(150, SkyTheme.CoralBad), 1f))
                            { g.FillPath(cb, cp); g.DrawPath(cr, cp); }
                            using (Font tiny = SkyTheme.Text(10.5f, true))
                            using (SolidBrush ctb = new SolidBrush(hoverControl == 4 ? Color.White : SkyTheme.CoralBad))
                                g.DrawString("\u2715 Batal", tiny, ctb, cancelDraftRect.X + 5.5f, cancelDraftRect.Y + 2f);

                            using (SolidBrush dtb = new SolidBrush(draftText.Length > 0 ? SkyTheme.Ink : SkyTheme.InkMuted))
                                g.DrawString(draftDisplay, body, dtb,
                                             new RectangleF(bx + 12f, top + 25f, draftW - 22f, draftSz.Height + 4f));
                        }
                    }

                    g.ResetClip();

                    if (maxScroll > 0)          // batang scroll lembut
                    {
                        float bar = Math.Max(24f, viewH * viewH / total);
                        float at = viewTop + (viewH - bar) * (1f - scroll / maxScroll);
                        using (SolidBrush thumb = new SolidBrush(SkyTheme.Alpha(150, SkyTheme.SkyMid)))
                        using (GraphicsPath p = SkyTheme.Round(x + width - 9f, at, 4.5f, bar, 2.2f))
                            g.FillPath(thumb, p);
                    }

                    // ---------- VOICE STAGE BAR (BAWAH) ----------
                    DrawVoiceStage(g, x, y + height - STAGE_H, width, STAGE_H, t, smallBold);
                }

                // Pegangan ubah ukuran di pojok kanan bawah
                using (Pen grip = new Pen(SkyTheme.CloudBorder, 1.3f))
                    for (int i = 0; i < 3; i++)
                        g.DrawLine(grip, x + width - 9 - i * 4.5f, y + height - 9, x + width - 9, y + height - 9 - i * 4.5f);
            }
            return bmp;
        }

        static void DrawChatBubble(Graphics g, float bx, float by, float bw, float bh, bool mine)
        {
            using (GraphicsPath lip = SkyTheme.Round(bx, by + 2f, bw, bh, 17f))
            using (GraphicsPath bubble = SkyTheme.Round(bx, by, bw, bh, 17f))
            {
                if (mine)
                {
                    using (SolidBrush lb = new SolidBrush(Color.FromArgb(190, 42, 98, 158)))
                        g.FillPath(lb, lip);
                    using (LinearGradientBrush fill = new LinearGradientBrush(
                               new RectangleF(bx - 1, by - 1, bw + 2, bh + 2),
                               SkyTheme.SkyTop, SkyTheme.BubbleMine, 65f))
                        g.FillPath(fill, bubble);
                    using (Pen rim = new Pen(Color.FromArgb(95, 255, 255, 255), 1.1f))
                        g.DrawPath(rim, bubble);
                }
                else
                {
                    using (SolidBrush lb = new SolidBrush(SkyTheme.Alpha(175, SkyTheme.CloudLip)))
                        g.FillPath(lb, lip);
                    using (SolidBrush fill = new SolidBrush(SkyTheme.CloudCard))
                        g.FillPath(fill, bubble);
                    using (Pen rim = new Pen(SkyTheme.CloudBorder, 1.3f))
                        g.DrawPath(rim, bubble);
                }
            }
        }

        void DrawVoiceStage(Graphics g, float sx, float sy, float sw, float sh, double t, Font smallBold)
        {
            // Kapsul panggung suara di bagian bawah kartu
            float px = sx + 12f, py = sy + 6f, pw = sw - 24f, ph = sh - 16f;
            using (GraphicsPath stageLip = SkyTheme.Round(px, py + 2f, pw, ph, 20f))
            using (GraphicsPath stage = SkyTheme.Round(px, py, pw, ph, 20f))
            {
                using (SolidBrush lb = new SolidBrush(SkyTheme.Alpha(165, SkyTheme.CloudLip)))
                    g.FillPath(lb, stageLip);
                using (SolidBrush bg = new SolidBrush(SkyTheme.CloudCard))
                    g.FillPath(bg, stage);
                using (Pen border = new Pen(micOpen ? SkyTheme.SkyTop : SkyTheme.CloudBorder, micOpen ? 1.7f : 1.3f))
                    g.DrawPath(border, stage);
            }

            // Tombol kanan: Mic (PTT) dan Keyboard (Mode Ketik)
            kbdBtnRect = new RectangleF(px + pw - 42f, py + (ph - 34f) / 2f, 34f, 34f);
            micBtnRect = new RectangleF(px + pw - 82f, py + (ph - 34f) / 2f, 34f, 34f);

            DrawRoundStageButton(g, micBtnRect, micOpen, hoverControl == 2, SkyTheme.BubbleMine, true);
            DrawRoundStageButton(g, kbdBtnRect, typingMode, hoverControl == 3, SkyTheme.SkyTop, false);

            // Area tengah gelombang suara 16-band + kontrol interaktif
            float waveLeft = px + 16f;
            float waveRight = micBtnRect.X - 12f;
            float waveW = Math.Max(80f, waveRight - waveLeft);

            interruptRect = RectangleF.Empty;
            if (aiSpeaking)
            {
                // Gelombang bicara Friday + tombol kapsul "Potong"
                float btnW = 68f;
                interruptRect = new RectangleF(waveRight - btnW, py + (ph - 26f) / 2f, btnW, 26f);
                using (GraphicsPath ip = SkyTheme.Round(interruptRect.X, interruptRect.Y, interruptRect.Width, interruptRect.Height, 13f))
                using (SolidBrush ib = new SolidBrush(hoverControl == 5 ? SkyTheme.BubbleMine : SkyTheme.CloudTint))
                using (Pen ir = new Pen(SkyTheme.CloudBorder, 1.1f))
                { g.FillPath(ib, ip); g.DrawPath(ir, ip); }
                using (SolidBrush itb = new SolidBrush(hoverControl == 5 ? Color.White : SkyTheme.Ink))
                    g.DrawString("Potong", smallBold, itb, interruptRect.X + 12f, interruptRect.Y + 5f);

                DrawWaveBars(g, waveLeft, py + 12f, waveW - btnW - 10f, ph - 24f, SkyTheme.MintGood, SkyTheme.SkyTop);
            }
            else if (typingMode)
            {
                using (SolidBrush mb = new SolidBrush(SkyTheme.InkMuted))
                    g.DrawString("Mikrofon mati  \u00B7  Klik ikon mic untuk bicara lagi", smallBold, mb, waveLeft + 2f, py + ph / 2f - 8f);
            }
            else
            {
                Color cA = micOpen ? SkyTheme.BubbleMine : aiThinking ? SkyTheme.SunWarn : SkyTheme.SkyMid;
                Color cB = micOpen ? SkyTheme.BlushAccent : aiThinking ? SkyTheme.SkyTop : SkyTheme.CloudBorder;
                DrawWaveBars(g, waveLeft, py + 10f, waveW, ph - 28f, cA, cB);

                string caption = micOpen    ? (smoothRms > 0.09f ? "Gelombang suaramu aktif" : "Silakan bicara... (Ctrl+Alt+X keluar)")
                               : aiThinking ? "Friday sedang memikirkan jawaban..."
                               : "Klik mic untuk bicara  \u00B7  Ctrl+Alt+X keluar";
                using (Font tiny = SkyTheme.Text(10.5f, true))
                using (SolidBrush cb = new SolidBrush(SkyTheme.InkMuted))
                    g.DrawString(caption, tiny, cb, waveLeft + 2f, py + ph - 17f);
            }
        }

        void DrawWaveBars(Graphics g, float wx, float wy, float ww, float wh, Color from, Color to)
        {
            int n = smoothBands.Length;
            float step = ww / n;
            float barW = Math.Max(3.5f, Math.Min(7f, step * 0.56f));
            float midY = wy + wh * 0.52f;
            for (int i = 0; i < n; i++)
            {
                float bh = Math.Max(4f, smoothBands[i] * wh);
                float bx = wx + i * step + (step - barW) * 0.5f;
                Color col = SkyTheme.Mix(from, to, i / (double)(n - 1));
                using (GraphicsPath bp = SkyTheme.Round(bx, midY - bh * 0.5f, barW, bh, barW * 0.5f))
                using (SolidBrush bb = new SolidBrush(col))
                    g.FillPath(bb, bp);
            }
        }

        static void DrawRoundStageButton(Graphics g, RectangleF r, bool active, bool hover, Color accent, bool isMic)
        {
            Color fillCol = active ? accent : hover ? SkyTheme.CloudTint : SkyTheme.CloudBottom;
            Color iconCol = active ? Color.White : SkyTheme.Ink;
            using (GraphicsPath p = SkyTheme.Round(r.X, r.Y, r.Width, r.Height, r.Height / 2f))
            using (SolidBrush b = new SolidBrush(fillCol))
            using (Pen pen = new Pen(active ? accent : SkyTheme.CloudBorder, 1.3f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen ip = new Pen(iconCol, 1.8f))
            {
                ip.StartCap = ip.EndCap = LineCap.Round;
                if (isMic)
                {
                    g.DrawRectangle(ip, cx - 3f, cy - 7f, 6f, 9f);
                    g.DrawArc(ip, cx - 6.5f, cy - 5f, 13f, 11f, 0, 180);
                    g.DrawLine(ip, cx, cy + 6f, cx, cy + 9f);
                }
                else
                {
                    g.DrawRectangle(ip, cx - 8f, cy - 5f, 16f, 10f);
                    g.DrawLine(ip, cx - 4f, cy + 2f, cx + 4f, cy + 2f);
                    using (SolidBrush dot = new SolidBrush(iconCol))
                    {
                        g.FillRectangle(dot, cx - 5.5f, cy - 2.5f, 2f, 2f);
                        g.FillRectangle(dot, cx - 1f, cy - 2.5f, 2f, 2f);
                        g.FillRectangle(dot, cx + 3.5f, cy - 2.5f, 2f, 2f);
                    }
                }
            }
        }

        void Render()
        {
            if (place == null || IsDisposed || width <= 0 || height <= 0) return;
            int cw = Math.Max(64, (int)((width + Glass.PAD * 2) * s));
            int ch = Math.Max(64, (int)((height + Glass.PAD * 2) * s));
            int x = place.Value.X - (int)(Glass.PAD * s), y = place.Value.Y - (int)(Glass.PAD * s);
            Bitmap crop = null;
            try
            {
                if (desktop != null)
                {
                    crop = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(crop))
                        g.DrawImageUnscaled(desktop, -x, -y);
                }
                using (Bitmap image = Compose(crop)) Present(image, x, y);
            }
            catch (ArgumentException) { }       // GDI+ kehabisan memori sesaat: lewati 1 frame, jangan matikan UI
            catch (ExternalException) { }
            finally
            {
                if (crop != null) crop.Dispose();
            }
        }

        PointF Logical(MouseEventArgs e) { return new PointF(e.X / s - Glass.PAD, e.Y / s - Glass.PAD); }
        PointF CanvasPt(MouseEventArgs e) { return new PointF(e.X / s, e.Y / s); }

        int HitControl(PointF c)
        {
            if (closeRect.Contains(c)) return 1;
            if (micBtnRect.Contains(c)) return 2;
            if (kbdBtnRect.Contains(c)) return 3;
            if (!cancelDraftRect.IsEmpty && cancelDraftRect.Contains(c)) return 4;
            if (!interruptRect.IsEmpty && interruptRect.Contains(c)) return 5;
            return 0;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointF c = CanvasPt(e);
            PointF p = Logical(e);
            if (e.Button == MouseButtons.Right)         // klik kanan bubble = salin teks
            {
                foreach (Line line in lines)
                    if (line.Box.Contains(c))
                    {
                        Clipboard.SetText(line.Text);
                        SetStatus("Teks disalin");
                        return;
                    }
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            int hit = HitControl(c);
            if (hit != 0)
            {
                lastActionClickMs = NowMs;
                if (hit == 1 && Closing2 != null) Closing2();
                else if (hit == 2 && MicClicked != null) MicClicked();
                else if (hit == 3 && TypeClicked != null) TypeClicked();
                else if (hit == 4) { SetHearing(""); if (CancelDraftClicked != null) CancelDraftClicked(); }
                else if (hit == 5 && InterruptClicked != null) InterruptClicked();
                Render();
                return;
            }

            mode = p.X > width - 28 && p.Y > height - 28 ? 2 : p.Y < 68 ? 1 : 0;
            if (mode == 0) return;
            grabbed = Cursor.Position;
            startPlace = place.Value;
            startSize = new Size(width, height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF c = CanvasPt(e);
            PointF p = Logical(e);
            int hit = HitControl(c);
            if (hit != hoverControl) { hoverControl = hit; Render(); }

            Cursor = mode == 2 || (p.X > width - 28 && p.Y > height - 28) ? Cursors.SizeNWSE
                   : hit != 0 ? Cursors.Hand
                   : p.Y < 68 ? Cursors.SizeAll : Cursors.Default;
            if (mode == 0) return;
            Point now = Cursor.Position;
            int dx = now.X - grabbed.X, dy = now.Y - grabbed.Y;
            if (mode == 1) place = new Point(startPlace.X + dx, startPlace.Y + dy);
            else
            {
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                width = Math.Max(340, Math.Min(780, startSize.Width + (int)(dx / s)));
                height = Math.Max(300, Math.Min((int)(area.Height / s), startSize.Height + (int)(dy / s)));
            }
            Render();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverControl != 0) { hoverControl = 0; Render(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            mode = 0;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll += e.Delta / 120f * 48;
            Render();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            stageTimer.Stop();
            stageTimer.Dispose();
            if (desktop != null) { desktop.Dispose(); desktop = null; }
            base.OnFormClosed(e);
        }
    }
}
