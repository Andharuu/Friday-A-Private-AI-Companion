using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Speech.Synthesis;
using System.Threading;
using Timer = System.Windows.Forms.Timer;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Satu baris informasi di dalam dialog
public class InfoLine
{
    public string Icon, Text;
    public int At;          // kapan mulai muncul (ms sejak dialog tampil)
    public int Spoken;      // posisi kalimatnya di teks yang dibacakan
    public bool HasMeter;   // tampilkan batang 0..1 di bawah teks
    public float Meter;
}

public class MediaInfo
{
    public string Title = "", Artist = "";
    public Bitmap Art;
    public double Position, Duration;   // detik
    public bool Playing;
    public Color Accent = SkyTheme.BubbleMine, Accent2 = SkyTheme.SkyMid;

    // Warna paling hidup di sampul; diatur kontrasnya agar terbaca tajam di atas kartu awan terang
    public void PickColors()
    {
        if (Art == null) return;
        double r = 0, g = 0, b = 0, sum = 0;
        using (Bitmap small = new Bitmap(Art, 24, 24))
            for (int x = 0; x < 24; x++)
                for (int y = 0; y < 24; y++)
                {
                    Color c = small.GetPixel(x, y);
                    double sat = c.GetSaturation(), light = c.GetBrightness();
                    double weight = 0.02 + sat * sat * (1 - Math.Abs(light - 0.5) * 2);
                    r += c.R * weight; g += c.G * weight; b += c.B * weight; sum += weight;
                }
        int mr = (int)(r / sum), mg = (int)(g / sum), mb = (int)(b / sum);
        // Jaga agar warna utama tidak terlalu pucat di atas kartu putih-awan (target puncak ~185-215)
        double top = Math.Max(1, Math.Max(mr, Math.Max(mg, mb)));
        double scale = top > 215 ? 205.0 / top : (top < 110 ? 155.0 / top : 1.0);
        int ar = Math.Min(230, (int)(mr * scale));
        int ag = Math.Min(230, (int)(mg * scale));
        int ab = Math.Min(230, (int)(mb * scale));
        Accent = Color.FromArgb(ar, ag, ab);
        Accent2 = SkyTheme.Mix(Accent, SkyTheme.SkyTop, 0.42);
    }
}

// Menggambar kartu kaca (glassmorphism). Ukuran dalam px pada skala 100%.
public static class DialogPainter
{
    const int W = 392, ROW = 40, RADIUS = 26;
    const int PAD = 24, SLIDE_X = 64;           // ruang bayangan dan ruang geser
    public const int OPEN_MS = 600, CLOSE_MS = 320, WORD_GAP = 70;

    static int Height(int rows) { return 104 + rows * ROW + 14; }

    public static Size CanvasSize(int rows, float s)
    {
        return new Size((int)((W + PAD + SLIDE_X) * s), (int)((Height(rows) + PAD * 2) * s));
    }

    public static Size MediaCanvasSize(float s)
    {
        return new Size((int)((W + PAD + SLIDE_X) * s), (int)((186 + PAD * 2) * s));
    }

    // Posisi tepi kanan kartu di dalam kanvas, untuk penempatan di layar
    public static int CardRight(float s) { return (int)((PAD + W) * s); }
    public static int CardTop(float s) { return (int)(PAD * s); }

    // Blur murah: perkecil lalu perbesar dua kali
    public static Bitmap Blur(Bitmap source)
    {
        Bitmap result = source;
        for (int pass = 0; pass < 2; pass++)
        {
            Bitmap small = Resize(result, Math.Max(1, source.Width / 12), Math.Max(1, source.Height / 12));
            Bitmap big = Resize(small, source.Width, source.Height);
            small.Dispose();
            if (result != source) result.Dispose();
            result = big;
        }
        return result;
    }

    static Bitmap Resize(Bitmap src, int w, int h)
    {
        Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        using (ImageAttributes edge = new ImageAttributes())
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            edge.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, edge);
        }
        return dst;
    }

    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double EaseOut(double v) { v = Clamp(v); return 1 - Math.Pow(1 - v, 3); }
    static double Spring(double v)
    {
        v = Clamp(v) - 1;
        return 1 + 2.2 * v * v * v + 1.2 * v * v;
    }

    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        GraphicsPath path = new GraphicsPath();
        float d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // Ikon Friday: maskot Cloud Buddy mini di atas lencana langit bulat
    public static void Avatar(Graphics g, float x, float y, double t, bool talking)
    {
        using (LinearGradientBrush badge = new LinearGradientBrush(new RectangleF(x - 1, y - 1, 32, 32),
                   SkyTheme.SkyTop, SkyTheme.SkySoft, 65f))
            g.FillEllipse(badge, x, y, 30, 30);
        using (Pen rim = new Pen(Color.FromArgb(210, 255, 255, 255), 1.4f))
            g.DrawEllipse(rim, x + 0.5f, y + 0.5f, 29, 29);

        MascotAvatar.Draw(g, x + 15f, y + 16f, 10.5f,
                          talking ? MascotMood.Speaking : MascotMood.Idle, t);
    }

    // Path mini ala SVG pada grid 24x24: M = pindah, L = garis, C = kurva, Z = tutup
    static void Stroke(Graphics g, Pen pen, string data)
    {
        string[] token = data.Split(' ');
        using (GraphicsPath path = new GraphicsPath())
        {
            PointF last = PointF.Empty;
            string command = "";
            int i = 0;
            while (i < token.Length)
            {
                if (char.IsLetter(token[i][0])) command = token[i++];
                if (command == "Z") { path.CloseFigure(); continue; }

                if (command == "M") { path.StartFigure(); last = Point(token, ref i); command = "L"; }
                else if (command == "L") { PointF to = Point(token, ref i); path.AddLine(last, to); last = to; }
                else
                {
                    PointF a = Point(token, ref i), b = Point(token, ref i), c = Point(token, ref i);
                    path.AddBezier(last, a, b, c);
                    last = c;
                }
            }
            g.DrawPath(pen, path);
        }
    }

    static PointF Point(string[] token, ref int i)
    {
        float px = float.Parse(token[i++], System.Globalization.CultureInfo.InvariantCulture);
        float py = float.Parse(token[i++], System.Globalization.CultureInfo.InvariantCulture);
        return new PointF(px, py);
    }

    static string Circle(float cx, float cy, float r)
    {
        float k = r * 0.5523f;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "M {0} {1} C {2} {1} {3} {4} {3} {5} C {3} {6} {2} {7} {0} {7} C {8} {7} {9} {6} {9} {5} C {9} {4} {8} {1} {0} {1} Z",
            cx, cy - r, cx + k, cx + r, cy - k, cy, cy + k, cy + r, cx - k, cx - r);
    }

    static Color IconTone(string kind)
    {
        switch (kind)
        {
            case "sun":
            case "coat":    return SkyTheme.SunWarn;
            case "battery": return SkyTheme.MintGood;
            case "temp":    return SkyTheme.CoralBad;
            case "ram":     return SkyTheme.BlushAccent;
            case "rain":
            case "cpu":
            case "disk":
            case "folder":
            case "clock":   return SkyTheme.BubbleMine;
            default:        return SkyTheme.SkyTop;
        }
    }

    static void Icon(Graphics g, InfoLine line, float x, float y, int alpha)
    {
        Color baseTone = IconTone(line.Icon);
        Color color = SkyTheme.Alpha(alpha, baseTone);

        // Lencana bulat lembut di belakang ikon
        using (SolidBrush badge = new SolidBrush(SkyTheme.Alpha(alpha * 34 / 255, baseTone)))
            g.FillEllipse(badge, x - 3.5f, y - 3.5f, 27f, 27f);

        using (Pen pen = new Pen(color, 1.8f))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(20f / 24f, 20f / 24f);

            switch (line.Icon)
            {
                case "clock":
                    Stroke(g, pen, Circle(12, 12, 9));
                    Stroke(g, pen, "M 12 7 L 12 12 L 15.5 14");
                    break;

                case "battery":         // isinya mengikuti persentase baterai
                    Stroke(g, pen, "M 5 7 L 16 7 C 18 7 19 8 19 10 L 19 14 C 19 16 18 17 16 17 L 5 17 C 3 17 2 16 2 14 L 2 10 C 2 8 3 7 5 7 Z");
                    Stroke(g, pen, "M 22 11 L 22 13");
                    int percent;
                    int.TryParse(System.Text.RegularExpressions.Regex.Match(line.Text, "[0-9]+").Value, out percent);
                    using (SolidBrush level = new SolidBrush(color))
                        g.FillRectangle(level, 5f, 10f, 11f * Math.Min(100, percent) / 100f, 4f);
                    break;

                case "sun":
                    Stroke(g, pen, Circle(12, 12, 4));
                    Stroke(g, pen, "M 12 2.5 L 12 4.5 M 12 19.5 L 12 21.5 M 2.5 12 L 4.5 12 M 19.5 12 L 21.5 12 " +
                                   "M 5.3 5.3 L 6.7 6.7 M 17.3 17.3 L 18.7 18.7 M 5.3 18.7 L 6.7 17.3 M 17.3 6.7 L 18.7 5.3");
                    break;

                case "rain":
                    Stroke(g, pen, "M 7 15 C 4.7 15 3 13.3 3 11.2 C 3 9.2 4.6 7.6 6.6 7.6 C 7.2 5.2 9.4 3.5 12 3.5 " +
                                   "C 15.1 3.5 17.5 5.8 17.7 8.8 C 19.6 9 21 10.2 21 11.9 C 21 13.7 19.6 15 17.8 15 Z");
                    Stroke(g, pen, "M 8.5 18 L 7.5 21 M 12.5 18 L 11.5 21 M 16.5 18 L 15.5 21");
                    break;

                case "coat":            // payung
                    Stroke(g, pen, "M 3 12 C 3 7 7 3.5 12 3.5 C 17 3.5 21 7 21 12 Z");
                    Stroke(g, pen, "M 12 12 L 12 18.5 C 12 20 13 21 14 21 C 15 21 16 20 16 19");
                    break;

                case "cpu":
                    Stroke(g, pen, "M 7 7 L 17 7 L 17 17 L 7 17 Z M 10 3 L 10 7 M 14 3 L 14 7 M 10 17 L 10 21 M 14 17 L 14 21 " +
                                   "M 3 10 L 7 10 M 3 14 L 7 14 M 17 10 L 21 10 M 17 14 L 21 14");
                    break;

                case "ram":
                    Stroke(g, pen, "M 3 7 L 21 7 L 21 16 L 3 16 Z M 7 10 L 7 13 M 12 10 L 12 13 M 17 10 L 17 13 M 6 16 L 6 19 M 18 16 L 18 19");
                    break;

                case "disk":
                    Stroke(g, pen, "M 4 6 L 20 6 L 20 18 L 4 18 Z M 4 13 L 20 13 M 16 15.5 L 17 15.5");
                    break;

                case "temp":
                    Stroke(g, pen, "M 10 14 L 10 5 C 10 2.5 14 2.5 14 5 L 14 14 C 17 16 16 21 12 21 C 8 21 7 16 10 14 Z M 12 9 L 12 17");
                    break;

                case "folder":
                    Stroke(g, pen, "M 3 7 L 3 18 L 21 18 L 21 9 L 12 9 L 10 6 L 4 6 Z");
                    break;

                default:                // kalender deadline
                    Stroke(g, pen, "M 6.5 5 L 17.5 5 C 19.5 5 20.5 6 20.5 8 L 20.5 18 C 20.5 20 19.5 21 17.5 21 " +
                                   "L 6.5 21 C 4.5 21 3.5 20 3.5 18 L 3.5 8 C 3.5 6 4.5 5 6.5 5 Z");
                    Stroke(g, pen, "M 3.5 10 L 20.5 10 M 8 3 L 8 7 M 16 3 L 16 7");
                    break;
            }
            g.Restore(state);
        }
    }

    // Teks muncul per kata sambil naik sedikit
    static void Words(Graphics g, string text, Font font, Color color, float x, float y, float maxW, double age)
    {
        float cursor = 0;
        string[] words = text.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            float wordW = g.MeasureString(words[i], font, 1000, StringFormat.GenericTypographic).Width;
            bool cut = cursor + wordW > maxW;
            double e = EaseOut((age - i * WORD_GAP) / 260);
            if (e <= 0) return;

            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(color.A * e), color)))
                g.DrawString(cut ? "..." : words[i], font, b, x + cursor,
                             y + (float)(1 - e) * 5, StringFormat.GenericTypographic);
            if (cut) return;
            cursor += wordW + font.Size * 0.24f;
        }
    }

    public static Bitmap Draw(string name, string title, InfoLine[] lines, double t, int total, int audioMs,
                              float s, Bitmap backdrop)
    {
        Size size = CanvasSize(lines.Length, s);
        Bitmap bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        float h = Height(lines.Length);

        double left = total - t;
        float slide = (float)(SLIDE_X * (1 - Spring(t / OPEN_MS)));
        if (left < CLOSE_MS) slide = (float)(SLIDE_X * (1 - EaseOut(left / CLOSE_MS)));
        float x = PAD + slide, y = PAD;

        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Kartu Sky-Cloud kartunis: pita langit biru cerah + awan putih + bibir 3D
            SkyTheme.DrawSkyCard(g, x, y, W, h, RADIUS, s, backdrop, 84f);

            g.ScaleTransform(s, s);

            using (Font small = SkyTheme.Text(11.5f, true))
            using (Font big = SkyTheme.Title(19.5f))
            using (Font body = SkyTheme.Text(13.8f, true))
            using (SolidBrush headInk = new SolidBrush(Color.FromArgb(225, 28, 52, 84)))
            using (StringFormat right = new StringFormat())
            {
                Avatar(g, x + 18, y + 14, t, t < audioMs);
                g.DrawString(name, small, headInk, x + 56, y + 21, StringFormat.GenericTypographic);

                // Kapsul waktu "now" ala pil putih kecil di pojok kanan atas
                using (GraphicsPath nowPill = SkyTheme.Round(x + W - 66, y + 17, 48, 22, 11))
                using (SolidBrush nowBg = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                using (Pen nowRim = new Pen(SkyTheme.CloudBorder, 1.1f))
                { g.FillPath(nowBg, nowPill); g.DrawPath(nowRim, nowPill); }
                right.Alignment = StringAlignment.Center;
                g.DrawString("now", small, headInk, new RectangleF(x + W - 66, y + 20, 48, 18), right);

                Words(g, title, big, SkyTheme.Ink, x + 20, y + 56, W - 40, t - 220);

                for (int i = 0; i < lines.Length; i++)
                {
                    double age = t - lines[i].At;
                    if (age <= 0) continue;

                    double e = EaseOut(age / 320);
                    int rowAlpha = (int)(255 * e);
                    float rowX = x + 16 + (float)(1 - e) * 14, rowY = y + 98 + i * ROW;

                    // Kartu mini putih bersih per baris informasi
                    using (GraphicsPath tile = SkyTheme.Round(rowX, rowY, W - 32, ROW - 6, 13f))
                    using (SolidBrush tileBg = new SolidBrush(Color.FromArgb(rowAlpha * 235 / 255, 255, 255, 255)))
                    using (Pen tileRim = new Pen(SkyTheme.Alpha(rowAlpha * 195 / 255, SkyTheme.CloudBorder), 1.1f))
                    {
                        g.FillPath(tileBg, tile);
                        g.DrawPath(tileRim, tile);
                    }

                    Icon(g, lines[i], rowX + 11, rowY + 7, rowAlpha);
                    Words(g, lines[i].Text, body, Color.FromArgb(rowAlpha, SkyTheme.Ink),
                          rowX + 44, rowY + (lines[i].HasMeter ? 3 : 8), W - 92, age - 70);
                    if (lines[i].HasMeter)
                    {
                        float fill = (float)(lines[i].Meter * EaseOut((age - 140) / 860));
                        Bar(g, rowX + 44, rowY + 24, W - 94, 5f, fill, lines[i].Meter > 0.85f);
                    }
                }
            }
        }
        return bmp;
    }

    static void Bar(Graphics g, float x, float y, float w, float h, float value, bool warn)
    {
        Bar(g, x, y, w, h, value,
            warn ? SkyTheme.SunWarn : SkyTheme.SkyTop,
            warn ? SkyTheme.CoralBad : SkyTheme.BubbleMine);
    }

    static Color Mix(Color a, Color b, double k)
    {
        k = Clamp(k);
        return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
    }

    static void Bar(Graphics g, float x, float y, float w, float h, float value, Color from, Color to)
    {
        using (GraphicsPath track = Round(x, y, w, h, h / 2))
        using (SolidBrush back = new SolidBrush(SkyTheme.CloudTint))
            g.FillPath(back, track);

        float filled = w * Math.Max(0, Math.Min(1, value));
        if (filled < h) return;
        using (GraphicsPath p = Round(x, y, filled, h, h / 2))
        using (LinearGradientBrush ink = new LinearGradientBrush(new RectangleF(x - 1, y, w + 2, h), from, to, 0f))
            g.FillPath(ink, p);
    }

    static string Clock(double seconds)
    {
        int value = (int)Math.Max(0, seconds);
        return (value / 60) + ":" + (value % 60).ToString("00");
    }

    // Kartu pemutar: sampul, equalizer, dan progres yang berjalan
    public static Bitmap DrawMedia(string name, MediaInfo m, double t, int total, float s, Bitmap backdrop)
    {
        Size size = MediaCanvasSize(s);
        Bitmap bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        float h = 186;

        double left = total - t;
        float slide = (float)(SLIDE_X * (1 - Spring(t / OPEN_MS)));
        if (left < CLOSE_MS) slide = (float)(SLIDE_X * (1 - EaseOut(left / CLOSE_MS)));
        float x = PAD + slide, y = PAD;

        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Dasar Sky-Cloud kartunis + semburat lembut warna dominan sampul album
            SkyTheme.DrawSkyCard(g, x, y, W, h, RADIUS, s, backdrop, 76f);
            using (GraphicsPath card = Round(x * s, y * s, W * s, h * s, RADIUS * s))
            using (LinearGradientBrush wash = new LinearGradientBrush(
                       new RectangleF(x * s - 1, y * s - 1, W * s + 2, h * s + 2),
                       SkyTheme.Alpha(56, m.Accent), SkyTheme.Alpha(10, m.Accent2), 30f))
            using (Pen tintBorder = new Pen(SkyTheme.Mix(SkyTheme.CloudBorder, m.Accent, 0.35), 1.6f * s))
            {
                g.FillPath(wash, card);
                g.DrawPath(tintBorder, card);
            }

            g.ScaleTransform(s, s);
            double pop = EaseOut(t / 460);

            // Sampul album berbingkai putih chubby + bibir 3D
            float art = 102, ax = x + 18, ay = y + 20 + (float)(1 - pop) * 8;
            using (GraphicsPath artShadow = Round(ax, ay + 2.5f, art, art, 18))
            using (SolidBrush sb = new SolidBrush(SkyTheme.Alpha(120, SkyTheme.CloudLip)))
                g.FillPath(sb, artShadow);

            using (GraphicsPath frame = Round(ax, ay, art, art, 18))
            {
                if (m.Art != null)
                {
                    GraphicsState state = g.Save();
                    g.SetClip(frame, CombineMode.Intersect);
                    g.DrawImage(m.Art, ax, ay, art, art);
                    g.Restore(state);
                }
                else
                {
                    using (LinearGradientBrush fill = new LinearGradientBrush(new RectangleF(ax, ay, art, art),
                               SkyTheme.SkyTop, SkyTheme.BlushAccent, 45f))
                        g.FillPath(fill, frame);
                    MascotAvatar.Draw(g, ax + art / 2f, ay + art / 2f + 3f, 26f,
                                      m.Playing ? MascotMood.Happy : MascotMood.Sleepy, t);
                }
                using (Pen rim = new Pen(Color.White, 2.2f))
                    g.DrawPath(rim, frame);
            }

            float tx = ax + art + 16, room = x + W - 18 - tx;
            using (Font small = SkyTheme.Text(11f, true))
            using (Font big = SkyTheme.Title(18f))
            using (Font body = SkyTheme.Text(13.5f, true))
            using (SolidBrush muted = new SolidBrush(SkyTheme.InkMuted))
            {
                // Pil status NOW PLAYING / PAUSED
                string tag = m.Playing ? "NOW PLAYING" : "PAUSED";
                float tagW = g.MeasureString(tag, small).Width + 22f;
                using (GraphicsPath pill = SkyTheme.Round(tx, y + 19, tagW, 21f, 10.5f))
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(225, 255, 255, 255)))
                using (Pen pr = new Pen(SkyTheme.Mix(SkyTheme.CloudBorder, m.Accent, 0.4), 1.1f))
                { g.FillPath(pb, pill); g.DrawPath(pr, pill); }

                using (SolidBrush dot = new SolidBrush(m.Playing ? SkyTheme.MintGood : SkyTheme.SunWarn))
                    g.FillEllipse(dot, tx + 8f, y + 26f, 6.5f, 6.5f);
                using (SolidBrush tb = new SolidBrush(SkyTheme.Ink))
                    g.DrawString(tag, small, tb, tx + 18f, y + 22f, StringFormat.GenericTypographic);

                Words(g, m.Title, big, SkyTheme.Ink, tx, y + 46, room, t - 140);
                Words(g, m.Artist, body, SkyTheme.InkMuted, tx, y + 73, room, t - 260);

                // Equalizer kapsul membal mengikuti warna sampul
                for (int i = 0; i < 20; i++)
                {
                    double wave = Math.Abs(Math.Sin(t / (150.0 + i % 5 * 37) + i * 0.9)) * 0.65 +
                                  Math.Abs(Math.Sin(t / 310.0 + i * 0.37)) * 0.35;
                    float bar = m.Playing ? (float)(4 + 20 * wave * pop) : 4f;
                    using (GraphicsPath p = Round(tx + i * 10.5f, y + 122 - bar, 5.2f, bar, 2.6f))
                    using (SolidBrush ink = new SolidBrush(Mix(m.Accent, m.Accent2, i / 19.0)))
                        g.FillPath(ink, p);
                }

                if (m.Duration > 0)
                {
                    double now = Math.Min(m.Duration, m.Position + (m.Playing ? t / 1000.0 : 0));
                    Bar(g, x + 18, y + 148, W - 36, 6f, (float)(now / m.Duration), m.Accent, m.Accent2);
                    g.DrawString(Clock(now), small, muted, x + 18, y + 161, StringFormat.GenericTypographic);
                    string end = Clock(m.Duration);
                    float wide = g.MeasureString(end, small, 200, StringFormat.GenericTypographic).Width;
                    g.DrawString(end, small, muted, x + W - 18 - wide, y + 161, StringFormat.GenericTypographic);
                }
            }
        }
        return bmp;
    }

    // ---------- ORB MASKOT INTERAKTIF: 0 diam, 1 mendengar, 2 berpikir, 3 bicara, 4 senang, 5 mengantuk ----------
    public const int ORB = 92;

    public static Bitmap Orb(int state, double t, float s, float left, bool alert,
                             float lookX = 0f, float lookY = 0f, bool hover = false,
                             double clickAgeMs = -1, float voiceLevel = 0f)
    {
        Bitmap bmp = new Bitmap((int)(ORB * s), (int)(ORB * s), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float c = ORB / 2f;

            MascotMood mood = state == 1 ? MascotMood.Listening
                            : state == 2 ? MascotMood.Thinking
                            : state == 3 ? MascotMood.Speaking
                            : state == 4 ? MascotMood.Happy
                            : state == 5 ? MascotMood.Sleepy
                            : alert      ? MascotMood.Worried
                            : MascotMood.Idle;

            Color ringColor = mood == MascotMood.Worried   ? SkyTheme.CoralBad
                            : mood == MascotMood.Thinking  ? SkyTheme.SunWarn
                            : mood == MascotMood.Listening ? SkyTheme.BubbleMine
                            : mood == MascotMood.Speaking  ? SkyTheme.MintGood
                            : mood == MascotMood.Happy     ? SkyTheme.MintGood
                            : SkyTheme.SkyTop;

            float hoverScale = hover ? 1.07f : 1.0f;
            float sx, sy;
            SkyMotion.Squash(clickAgeMs, out sx, out sy);

            double beat = state == 1 ? (0.45 + 0.55 * Math.Max(voiceLevel, Math.Abs(Math.Sin(t / 200.0))))
                        : state == 3 ? (0.40 + 0.60 * Math.Max(voiceLevel, Math.Abs(Math.Sin(t / 130.0) * Math.Sin(t / 290.0))))
                        : 0.5 + 0.5 * Math.Sin(t / 1050.0);
            float plateR = (26.5f + (float)(state == 0 ? beat * 0.9 : beat * 3.2)) * hoverScale;

            // Bayangan lembut di bawah medali langit
            using (GraphicsPath platePath = SkyTheme.Round((c - plateR) * s, (c - plateR) * s, plateR * 2 * s, plateR * 2 * s, plateR * s))
                SkyTheme.DrawShadow(g, platePath, c - plateR, c - plateR, plateR * 2, plateR * 2, plateR, s, 8, 4f);

            g.ScaleTransform(s, s);

            // Aura lembut saat aktif atau di-hover
            if (state != 0 || hover || alert)
            {
                for (int i = 5; i >= 1; i--)
                {
                    float gr = plateR + i * 2.1f;
                    using (SolidBrush glow = new SolidBrush(SkyTheme.Alpha(state == 0 ? 10 : 18, ringColor)))
                        g.FillEllipse(glow, c - gr, c - gr, gr * 2, gr * 2);
                }
            }

            // Medali langit bulat ber-bibir 3D tempat maskot duduk
            using (SolidBrush lip = new SolidBrush(SkyTheme.Mix(SkyTheme.CloudLip, ringColor, 0.25)))
                g.FillEllipse(lip, c - plateR, c - plateR + 2.2f, plateR * 2, plateR * 2);

            RectangleF plate = new RectangleF(c - plateR, c - plateR, plateR * 2, plateR * 2);
            using (LinearGradientBrush sky = new LinearGradientBrush(plate,
                       SkyTheme.Mix(SkyTheme.SkyTop, ringColor, state == 0 ? 0.0 : 0.28),
                       SkyTheme.CloudBottom, 75f))
                g.FillEllipse(sky, plate);

            using (Pen rimWhite = new Pen(Color.FromArgb(225, 255, 255, 255), 2.0f))
                g.DrawEllipse(rimWhite, c - plateR + 1.2f, c - plateR + 1.2f, plateR * 2 - 2.4f, plateR * 2 - 2.4f);

            // Cincin status luar (berputar saat berpikir)
            RectangleF statusRing = new RectangleF(c - plateR, c - plateR, plateR * 2, plateR * 2);
            using (Pen ringPen = new Pen(SkyTheme.Alpha(state == 0 && !hover ? 170 : 245, ringColor), state == 0 ? 1.8f : 2.5f))
            {
                ringPen.StartCap = ringPen.EndCap = LineCap.Round;
                if (state == 2) g.DrawArc(ringPen, statusRing, (float)(t / 3.0 % 360.0), 235f);
                else g.DrawEllipse(ringPen, statusRing);
            }

            if (left >= 0)      // cincin hitung mundur fokus
            {
                float cr = plateR + 5.5f;
                RectangleF outer = new RectangleF(c - cr, c - cr, cr * 2, cr * 2);
                using (Pen track = new Pen(SkyTheme.Alpha(110, SkyTheme.CloudBorder), 3.2f))
                    g.DrawEllipse(track, outer);
                using (Pen remain = new Pen(SkyTheme.BubbleMine, 3.2f))
                {
                    remain.StartCap = remain.EndCap = LineCap.Round;
                    g.DrawArc(remain, outer, -90, Math.Max(2f, 360f * left));
                }
            }

            // Karakter maskot ekspresif di tengah medali
            MascotAvatar.Draw(g, c, c + 1.5f, 18.5f * hoverScale, mood, t, lookX, lookY, voiceLevel, sx, sy);

            // Bintang kecil pojok saat hover (isyarat bisa diklik)
            if (hover && state == 0)
                SkyTheme.DrawSparkle(g, c + plateR * 0.72f, c - plateR * 0.70f, 4.6f, SkyTheme.SunWarn, (float)(t / 14.0 % 360.0));

            // Riak klik & partikel bintang ✦
            SkyMotion.DrawEffects(g, t);
        }
        return bmp;
    }

    // ---------- TOAST: kapsul putih awan ala Sky-Cloud dengan lencana ikon & spring pop ----------
    const int TOAST_H = 50, TOAST_PAD = 22;

    static Font ToastFont() { return SkyTheme.Text(14.5f, true); }

    static float TextWidth(string text)
    {
        using (Bitmap tmp = new Bitmap(1, 1))
        using (Graphics g = Graphics.FromImage(tmp))
        using (Font font = ToastFont())
            return g.MeasureString(text, font, 1000, StringFormat.GenericTypographic).Width;
    }

    public static Size ToastSize(string title, float s)
    {
        float w = 56 + TextWidth(title) + 26;
        return new Size((int)Math.Ceiling((w + TOAST_PAD * 2) * s), (int)((TOAST_H + TOAST_PAD * 2) * s));
    }

    static string ToastIcon(string title)
    {
        if (title == "Copied") return "M 9 9 L 19 9 L 19 19 L 9 19 Z M 5 15 L 5 5 L 15 5";
        if (title == "Cut") return Circle(6, 7, 2.6f) + " " + Circle(6, 17, 2.6f) + " M 8.2 8.5 L 19 17 M 8.2 15.5 L 19 7";
        if (title == "Pasted") return "M 9 5 L 6 5 L 6 20 L 18 20 L 18 5 L 15 5 M 9 3.5 L 15 3.5 L 15 7 L 9 7 Z M 9 13.5 L 11 15.5 L 15 11.5";
        if (title == "Undo") return "M 9 5 L 5 9 L 9 13 M 5 9 L 14 9 C 17 9 19 11 19 14 C 19 17 17 19 14 19 L 11 19";
        if (title == "Redo") return "M 15 5 L 19 9 L 15 13 M 19 9 L 10 9 C 7 9 5 11 5 14 C 5 17 7 19 10 19 L 13 19";
        if (title.StartsWith("Deleted")) return "M 4 7 L 20 7 M 9 7 L 9 4 L 15 4 L 15 7 M 6 7 L 7 20 L 17 20 L 18 7 M 10 11 L 10 16 M 14 11 L 14 16";
        if (title.StartsWith("Charg") || title.StartsWith("Baterai") || title.StartsWith("Battery"))
            return "M 3 8 L 18 8 L 18 16 L 3 16 Z M 21 11 L 21 13 M 11.5 9.5 L 9 12.5 L 12 11.5 L 9.5 14.5";
        if (title.StartsWith("Wi-Fi")) return "M 3 10 C 8 5 16 5 21 10 M 6.5 13.5 C 9.5 10.5 14.5 10.5 17.5 13.5 M 11.5 18 L 12.5 18";
        if (title.StartsWith("Drive")) return "M 7 10 L 17 10 L 17 21 L 7 21 Z M 9 10 L 9 3 L 15 3 L 15 10";
        if (title.StartsWith("Heard") || title.StartsWith("Agent")) return "M 5 12.5 L 10 17 L 19 7";
        if (title.StartsWith("Didn") || title.StartsWith("Unknown"))
            return Circle(12, 12, 9) + " M 9.5 9.5 C 9.5 6 14.5 6 14.5 9.5 C 14.5 11.5 12 11.5 12 14 M 12 17 L 12 17.3";
        if (title == "Standby") return "M 19 14 C 12 17 7 12 10 5 C 5 6 3 10 5 15 C 8 21 17 21 19 14 Z";
        if (title.StartsWith("Checking")) return Circle(11, 11, 7) + " M 16 16 L 20 20";
        if (title.StartsWith("Opening") || title.StartsWith("Folder")) return "M 3 7 L 3 18 L 21 18 L 21 9 L 12 9 L 10 6 L 4 6 Z";
        if (title.Contains("ready")) return "M 12 3 C 13 9 15 11 21 12 C 15 13 13 15 12 21 C 11 15 9 13 3 12 C 9 11 11 9 12 3 Z";
        return Circle(12, 12, 9) + " M 12 8 L 12 13 M 12 16 L 12 16.3";
    }

    public static Bitmap Toast(string title, Color accent, double t, float s, Bitmap backdrop)
    {
        Size size = ToastSize(title, s);
        Bitmap bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        float x = TOAST_PAD, y = TOAST_PAD, h = TOAST_H, w = 56 + TextWidth(title) + 26;
        Color tone = SkyTheme.ResolveAccent(accent);

        // Skala membal saat kapsul muncul (0.86 -> 1.05 -> 1.00)
        float pop = SkyMotion.PopScale(t, 240.0);
        float cx = (x + w / 2f) * s, cy = (y + h / 2f) * s;

        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            g.TranslateTransform(cx, cy);
            g.ScaleTransform(pop, pop);
            g.TranslateTransform(-cx, -cy);

            SkyTheme.DrawPill(g, x, y, w, h, s, backdrop, tone);

            g.ScaleTransform(s, s);

            if (title.StartsWith("Listening"))
            {
                MascotAvatar.Draw(g, x + 26f, y + 25f, 15.5f, MascotMood.Listening, t);
            }
            else
            {
                // Lencana bulat lembut berwarna aksen di sisi kiri kapsul
                using (SolidBrush badge = new SolidBrush(SkyTheme.Alpha(38, tone)))
                    g.FillEllipse(badge, x + 10, y + 9, 32, 32);
                using (Pen badgeRim = new Pen(SkyTheme.Alpha(95, tone), 1.2f))
                    g.DrawEllipse(badgeRim, x + 10, y + 9, 32, 32);

                using (Pen pen = new Pen(tone, 1.9f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    GraphicsState state = g.Save();
                    g.TranslateTransform(x + 17f, y + 16f);
                    g.ScaleTransform(18f / 24f, 18f / 24f);
                    Stroke(g, pen, ToastIcon(title));
                    g.Restore(state);
                }
            }

            // Teks navy tegas khas referensi Sky-Cloud
            using (Font font = ToastFont())
            using (SolidBrush ink = new SolidBrush(SkyTheme.Ink))
                g.DrawString(title, font, ink, x + 54, y + 15.5f, StringFormat.GenericTypographic);

            // Bintang kecil untuk notifikasi sukses/ready
            if ((title.Contains("ready") || title.StartsWith("Heard") || title.EndsWith(" on") || title.Contains("aktif")) && t < 560)
            {
                float sp = (float)SkyMotion.EaseOutCubic(t / 520.0);
                int a = (int)(230 * (1f - sp));
                SkyTheme.DrawSparkle(g, x + 26f + sp * 18f, y + 8f - sp * 8f, 4.5f * (1.1f - sp * 0.5f), SkyTheme.Alpha(a, tone), sp * 55f);
                SkyTheme.DrawSparkle(g, x + 12f - sp * 10f, y + 14f - sp * 9f, 3.6f * (1.1f - sp * 0.5f), SkyTheme.Alpha(a, SkyTheme.SunWarn), -sp * 45f);
            }
        }
        return bmp;
    }
}
