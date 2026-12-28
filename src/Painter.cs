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
    public Color Accent = Color.FromArgb(255, 110, 199), Accent2 = Color.FromArgb(90, 200, 250);

    // Warna paling hidup di sampul; piksel pucat/gelap hampir tidak dihitung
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
        Color main = Color.FromArgb((int)(r / sum), (int)(g / sum), (int)(b / sum));
        double top = Math.Max(1, Math.Max((int)main.R, Math.Max((int)main.G, (int)main.B)));
        double lift = 245 / top;        // cerahkan supaya terbaca di kartu gelap
        Accent = Color.FromArgb((int)(main.R * lift), (int)(main.G * lift), (int)(main.B * lift));
        Accent2 = Color.FromArgb((Accent.R + 255) / 2, (Accent.G + 255) / 2, (Accent.B + 255) / 2);
    }
}

// Menggambar kartu kaca (glassmorphism). Ukuran dalam px pada skala 100%.
public static class DialogPainter
{
    const int W = 380, ROW = 34, RADIUS = 22;
    const int PAD = 24, SLIDE_X = 64;           // ruang bayangan dan ruang geser
    public const int OPEN_MS = 600, CLOSE_MS = 320, WORD_GAP = 70;

    static int Height(int rows) { return 96 + rows * ROW + 12; }

    public static Size CanvasSize(int rows, float s)
    {
        return new Size((int)((W + PAD + SLIDE_X) * s), (int)((Height(rows) + PAD * 2) * s));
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

    // Ikon Friday: orb dengan cincin gradasi, intinya berdenyut saat bicara
    public static void Avatar(Graphics g, float x, float y, double t, bool talking)
    {
        float pulse = talking ? (float)Math.Abs(Math.Sin(t / 170)) : 0;

        using (SolidBrush dark = new SolidBrush(Color.FromArgb(120, 10, 10, 18)))
            g.FillEllipse(dark, x, y, 30, 30);

        using (LinearGradientBrush ring = new LinearGradientBrush(new RectangleF(x - 1, y - 1, 32, 32),
                   Color.FromArgb(255, 110, 199), Color.FromArgb(90, 200, 250), 45f))
        using (Pen pen = new Pen(ring, 2.2f))
            g.DrawEllipse(pen, x + 2, y + 2, 26, 26);

        float r = 4.5f + pulse * 2.5f;
        using (SolidBrush halo = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
            g.FillEllipse(halo, x + 15 - r - 3, y + 15 - r - 3, (r + 3) * 2, (r + 3) * 2);
        using (SolidBrush core = new SolidBrush(Color.White))
            g.FillEllipse(core, x + 15 - r, y + 15 - r, r * 2, r * 2);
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

    static void Icon(Graphics g, InfoLine line, float x, float y, int alpha)
    {
        // Monokrom; warna hanya untuk peringatan
        Color color = line.Icon == "coat" ? Color.FromArgb(alpha, 255, 196, 92)
                                          : Color.FromArgb(alpha * 225 / 255, 255, 255, 255);

        using (Pen pen = new Pen(color, 1.7f))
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
            cursor += wordW + font.Size * 0.28f;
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

            using (GraphicsPath card = Round(x * s, y * s, W * s, h * s, RADIUS * s))
            {
                // Bayangan, tidak ikut menggelapkan bagian dalam kaca
                g.SetClip(card, CombineMode.Exclude);
                for (int i = 14; i >= 1; i--)
                    using (GraphicsPath p = Round((x - i) * s, (y - i + 6) * s, (W + 2 * i) * s, (h + 2 * i) * s, (RADIUS + i) * s))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(5, 0, 0, 0)))
                        g.FillPath(b, p);
                g.ResetClip();

                // Latar buram (posisinya tetap terhadap layar)
                if (backdrop != null)
                    using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                        g.FillPath(glass, card);

                using (SolidBrush tint = new SolidBrush(Color.FromArgb(backdrop != null ? 150 : 235, 38, 40, 52)))
                    g.FillPath(tint, card);
                using (LinearGradientBrush shine = new LinearGradientBrush(
                           new RectangleF(x * s, y * s - 1, W * s, h * s + 2),
                           Color.FromArgb(48, 255, 255, 255), Color.FromArgb(6, 255, 255, 255), 75f))
                    g.FillPath(shine, card);
                using (LinearGradientBrush edge = new LinearGradientBrush(
                           new RectangleF(x * s - 1, y * s - 1, W * s + 2, h * s + 2),
                           Color.FromArgb(140, 255, 255, 255), Color.FromArgb(35, 255, 255, 255), 60f))
                using (Pen border = new Pen(edge, 1.2f * s))
                    g.DrawPath(border, card);
            }

            g.ScaleTransform(s, s);

            using (Font small = new Font("Segoe UI Semibold", 12, GraphicsUnit.Pixel))
            using (Font big = new Font("Segoe UI Semibold", 20, GraphicsUnit.Pixel))
            using (Font body = new Font("Segoe UI", 14, GraphicsUnit.Pixel))
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(185, 255, 255, 255)))
            using (StringFormat right = new StringFormat())
            {
                Avatar(g, x + 18, y + 16, t, t < audioMs);
                g.DrawString(name, small, soft, x + 58, y + 23, StringFormat.GenericTypographic);
                right.Alignment = StringAlignment.Far;
                g.DrawString("now", small, soft, new RectangleF(x + W - 100, y + 23, 80, 20), right);

                Words(g, title, big, Color.White, x + 18, y + 58, W - 36, t - 250);

                for (int i = 0; i < lines.Length; i++)
                {
                    double age = t - lines[i].At;
                    if (age <= 0) continue;

                    double e = EaseOut(age / 320);
                    float rowX = x + 18 + (float)(1 - e) * 14, rowY = y + 96 + i * ROW;
                    Icon(g, lines[i], rowX + 3, rowY + 4, (int)(255 * e));
                    Words(g, lines[i].Text, body, Color.FromArgb(240, 255, 255, 255),
                          rowX + 36, rowY + (lines[i].HasMeter ? 0 : 4), W - 72, age - 80);
                    if (lines[i].HasMeter)
                    {
                        float fill = (float)(lines[i].Meter * EaseOut((age - 150) / 900));
                        Bar(g, rowX + 36, rowY + 23, W - 90, 3.5f, fill, lines[i].Meter > 0.85f);
                    }
                }
            }
        }
        return bmp;
    }

    static void Bar(Graphics g, float x, float y, float w, float h, float value, bool warn)
    {
        Bar(g, x, y, w, h, value,
            warn ? Color.FromArgb(255, 196, 92) : Color.FromArgb(255, 110, 199),
            warn ? Color.FromArgb(255, 122, 112) : Color.FromArgb(90, 200, 250));
    }

    static Color Mix(Color a, Color b, double k)
    {
        k = Clamp(k);
        return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
    }

    static void Bar(Graphics g, float x, float y, float w, float h, float value, Color from, Color to)
    {
        using (GraphicsPath track = Round(x, y, w, h, h / 2))
        using (SolidBrush back = new SolidBrush(Color.FromArgb(45, 255, 255, 255)))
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
        Size size = CanvasSize(2, s);
        Bitmap bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        float h = Height(2);

        double left = total - t;
        float slide = (float)(SLIDE_X * (1 - Spring(t / OPEN_MS)));
        if (left < CLOSE_MS) slide = (float)(SLIDE_X * (1 - EaseOut(left / CLOSE_MS)));
        float x = PAD + slide, y = PAD;

        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using (GraphicsPath card = Round(x * s, y * s, W * s, h * s, RADIUS * s))
            {
                g.SetClip(card, CombineMode.Exclude);
                for (int i = 14; i >= 1; i--)
                    using (GraphicsPath p = Round((x - i) * s, (y - i + 6) * s, (W + 2 * i) * s, (h + 2 * i) * s, (RADIUS + i) * s))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(5, 0, 0, 0)))
                        g.FillPath(b, p);
                g.ResetClip();

                if (backdrop != null)
                    using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                        g.FillPath(glass, card);
                Color deep = Mix(Color.FromArgb(22, 22, 30), m.Accent, 0.22);
                using (SolidBrush tint = new SolidBrush(Color.FromArgb(backdrop != null ? 185 : 245, deep)))
                    g.FillPath(tint, card);
                using (LinearGradientBrush glow = new LinearGradientBrush(
                           new RectangleF(x * s - 1, y * s - 1, W * s + 2, h * s + 2),
                           Color.FromArgb(75, m.Accent), Color.FromArgb(0, m.Accent), 25f))
                    g.FillPath(glow, card);
                using (Pen border = new Pen(Color.FromArgb(110, m.Accent), 1.2f * s))
                    g.DrawPath(border, card);
            }

            g.ScaleTransform(s, s);
            double pop = EaseOut(t / 500);

            // Sampul album; tanpa sampul pakai gradasi Friday
            float art = 96, ax = x + 18, ay = y + 18 + (float)(1 - pop) * 8;
            using (GraphicsPath frame = Round(ax, ay, art, art, 14))
            {
                if (m.Art != null)
                {
                    GraphicsState state = g.Save();
                    g.SetClip(frame, CombineMode.Intersect);
                    g.DrawImage(m.Art, ax, ay, art, art);
                    g.Restore(state);
                }
                else
                    using (LinearGradientBrush fill = new LinearGradientBrush(new RectangleF(ax, ay, art, art),
                               Color.FromArgb(255, 110, 199), Color.FromArgb(90, 200, 250), 45f))
                        g.FillPath(fill, frame);
            }

            float tx = ax + art + 16, room = x + W - 18 - tx;
            using (Font small = new Font("Segoe UI Semibold", 11, GraphicsUnit.Pixel))
            using (Font big = new Font("Segoe UI Semibold", 18, GraphicsUnit.Pixel))
            using (Font body = new Font("Segoe UI", 13, GraphicsUnit.Pixel))
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(170, 255, 255, 255)))
            {
                g.DrawString(name + (m.Playing ? "  \u00B7  NOW PLAYING" : "  \u00B7  PAUSED"), small, soft,
                             tx, y + 22, StringFormat.GenericTypographic);
                Words(g, m.Title, big, Color.White, tx, y + 41, room, t - 150);
                Words(g, m.Artist, body, Color.FromArgb(190, 255, 255, 255), tx, y + 68, room, t - 300);

                // Equalizer: tiap batang punya irama sendiri
                for (int i = 0; i < 22; i++)
                {
                    double wave = Math.Abs(Math.Sin(t / (150.0 + i % 5 * 37) + i * 0.9)) * 0.65 +
                                  Math.Abs(Math.Sin(t / 310.0 + i * 0.37)) * 0.35;
                    float bar = m.Playing ? (float)(3 + 19 * wave * pop) : 3;
                    using (GraphicsPath p = Round(tx + i * 9.5f, y + 113 - bar, 4.5f, bar, 2.2f))
                    using (SolidBrush ink = new SolidBrush(Color.FromArgb(235, Mix(m.Accent, m.Accent2, i / 21.0))))
                        g.FillPath(ink, p);
                }

                if (m.Duration > 0)
                {
                    double now = Math.Min(m.Duration, m.Position + (m.Playing ? t / 1000.0 : 0));
                    Bar(g, x + 18, y + 134, W - 36, 4, (float)(now / m.Duration), m.Accent, m.Accent2);
                    g.DrawString(Clock(now), small, soft, x + 18, y + 146, StringFormat.GenericTypographic);
                    string end = Clock(m.Duration);
                    float wide = g.MeasureString(end, small, 200, StringFormat.GenericTypographic).Width;
                    g.DrawString(end, small, soft, x + W - 18 - wide, y + 146, StringFormat.GenericTypographic);
                }
            }
        }
        return bmp;
    }

    // ---------- ORB: 0 diam, 1 mendengar, 2 berpikir, 3 bicara ----------
    public const int ORB = 76;

    public static Bitmap Orb(int state, double t, float s, float left, bool alert)
    {
        Bitmap bmp = new Bitmap((int)(ORB * s), (int)(ORB * s), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(s, s);
            float c = ORB / 2f;
            Color a = state == 2 ? Color.FromArgb(255, 196, 92) : Color.FromArgb(255, 110, 199);
            Color b = state == 3 ? Color.FromArgb(120, 255, 200) : Color.FromArgb(90, 200, 250);
            if (alert && state == 0) { a = Color.FromArgb(255, 122, 112); b = Color.FromArgb(255, 80, 80); }

            double beat = state == 1 ? Math.Abs(Math.Sin(t / 230))
                        : state == 3 ? Math.Abs(Math.Sin(t / 130) * Math.Sin(t / 310))
                        : 0.5 + 0.5 * Math.Sin(t / 1100);
            float r = 17 + (float)(state == 0 ? beat : beat * 6);

            for (int i = 9; i >= 1; i--)      // cahaya
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(state == 0 ? 3 : 8, i % 2 == 0 ? a : b)))
                    g.FillEllipse(glow, c - r - i * 1.5f, c - r - i * 1.5f, (r + i * 1.5f) * 2, (r + i * 1.5f) * 2);

            using (SolidBrush dark = new SolidBrush(Color.FromArgb(state == 0 ? 150 : 215, 20, 20, 30)))
                g.FillEllipse(dark, c - r, c - r, r * 2, r * 2);

            RectangleF ring = new RectangleF(c - r + 2, c - r + 2, r * 2 - 4, r * 2 - 4);
            using (LinearGradientBrush ink = new LinearGradientBrush(new RectangleF(c - r, c - r, r * 2, r * 2),
                       Color.FromArgb(state == 0 ? 160 : 255, a), Color.FromArgb(state == 0 ? 160 : 255, b), 45f))
            using (Pen pen = new Pen(ink, 2.4f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (state == 2) g.DrawArc(pen, ring, (float)(t / 3 % 360), 250);
                else g.DrawEllipse(pen, ring);
            }

            if (left >= 0)      // sisa waktu timer, menyusut searah jarum jam
            {
                RectangleF outer = new RectangleF(c - 30, c - 30, 60, 60);
                using (Pen track = new Pen(Color.FromArgb(55, 255, 255, 255), 3f))
                    g.DrawEllipse(track, outer);
                using (Pen remain = new Pen(Color.FromArgb(235, 90, 200, 250), 3f))
                {
                    remain.StartCap = remain.EndCap = LineCap.Round;
                    g.DrawArc(remain, outer, -90, Math.Max(1f, 360 * left));
                }
            }

            float core = state == 0 ? 4.5f : 4.5f + (float)beat * 4;
            using (SolidBrush white = new SolidBrush(Color.FromArgb(state == 0 ? 190 : 255, 255, 255, 255)))
                g.FillEllipse(white, c - core, c - core, core * 2, core * 2);
        }
        return bmp;
    }

    // ---------- TOAST: kapsul kaca dengan ikon garis ----------
    const int TOAST_H = 48, TOAST_PAD = 18;

    static Font ToastFont() { return new Font("Segoe UI Semibold", 14, GraphicsUnit.Pixel); }

    static float TextWidth(string text)
    {
        using (Bitmap tmp = new Bitmap(1, 1))
        using (Graphics g = Graphics.FromImage(tmp))
        using (Font font = ToastFont())
            return g.MeasureString(text, font, 1000, StringFormat.GenericTypographic).Width;
    }

    public static Size ToastSize(string title, float s)
    {
        float w = 52 + TextWidth(title) + 24;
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
        float x = TOAST_PAD, y = TOAST_PAD, h = TOAST_H, w = 52 + TextWidth(title) + 24;

        // Monokrom; warna hanya untuk peringatan
        bool red = accent.R > 200 && accent.G < 100 && accent.B < 100;
        bool amber = accent.R > 200 && accent.G > 100 && accent.G < 200 && accent.B < 100;
        Color ink = red ? Color.FromArgb(255, 122, 112) : amber ? Color.FromArgb(255, 196, 92)
                        : Color.FromArgb(235, 255, 255, 255);

        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using (GraphicsPath card = Round(x * s, y * s, w * s, h * s, h / 2 * s))
            {
                g.SetClip(card, CombineMode.Exclude);
                for (int i = 12; i >= 1; i--)
                    using (GraphicsPath p = Round((x - i) * s, (y - i + 5) * s, (w + 2 * i) * s, (h + 2 * i) * s, (h / 2 + i) * s))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(5, 0, 0, 0)))
                        g.FillPath(b, p);
                g.ResetClip();

                if (backdrop != null)
                    using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                        g.FillPath(glass, card);
                using (SolidBrush tint = new SolidBrush(Color.FromArgb(backdrop != null ? 165 : 235, 38, 40, 52)))
                    g.FillPath(tint, card);
                using (LinearGradientBrush shine = new LinearGradientBrush(
                           new RectangleF(x * s, y * s - 1, w * s, h * s + 2),
                           Color.FromArgb(40, 255, 255, 255), Color.FromArgb(5, 255, 255, 255), 75f))
                    g.FillPath(shine, card);
                using (Pen border = new Pen(Color.FromArgb(70, 255, 255, 255), s))
                    g.DrawPath(border, card);
            }

            g.ScaleTransform(s, s);

            if (title.StartsWith("Listening"))
                Avatar(g, x + 10, y + 9, t, true);
            else
                using (Pen pen = new Pen(ink, 1.7f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    GraphicsState state = g.Save();
                    g.TranslateTransform(x + 19, y + 14);
                    g.ScaleTransform(20f / 24f, 20f / 24f);
                    Stroke(g, pen, ToastIcon(title));
                    g.Restore(state);
                }

            using (Font font = ToastFont())
            using (SolidBrush white = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                g.DrawString(title, font, white, x + 52, y + 15, StringFormat.GenericTypographic);
        }
        return bmp;
    }
}
