using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Palet dan komponen visual "Sky-Cloud Cartoonish" (langit biru cerah -> awan putih sejuk,
// sudut bulat chubby, outline ilustrasi, dan bibir 3D lembut pada kartu/kapsul).
public static class SkyTheme
{
    // ---------- PALET WARNA ----------
    public static readonly Color SkyTop      = Color.FromArgb(91, 155, 213);   // #5B9BD5 langit atas
    public static readonly Color SkyMid      = Color.FromArgb(139, 188, 232);  // #8BBCE8 transisi langit
    public static readonly Color SkySoft     = Color.FromArgb(189, 218, 245);  // #BDDAF5 aksen awan biru muda
    public static readonly Color CloudBottom = Color.FromArgb(238, 243, 250);  // #EEF3FA latar dasar kartu
    public static readonly Color CloudCard   = Color.FromArgb(255, 255, 255);  // #FFFFFF kapsul & permukaan utama
    public static readonly Color CloudTint   = Color.FromArgb(227, 236, 247);  // #E3ECF7 hover & track meter
    public static readonly Color CloudBorder = Color.FromArgb(196, 214, 236);  // #C4D6EC outline tegas kartunis
    public static readonly Color CloudLip    = Color.FromArgb(175, 198, 227);  // #AFC6E3 bibir bawah 3D
    public static readonly Color BubbleMine  = Color.FromArgb(62, 130, 199);   // #3E82C7 biru CTA / pesan user
    public static readonly Color Ink         = Color.FromArgb(31, 42, 60);     // #1F2A3C teks utama navy hangat
    public static readonly Color InkMuted    = Color.FromArgb(106, 122, 146);  // #6A7A92 teks sekunder
    public static readonly Color BlushAccent = Color.FromArgb(242, 155, 178);  // #F29BB2 pipi / aksen hangat
    public static readonly Color MintGood    = Color.FromArgb(57, 185, 138);   // #39B98A status siap / sehat
    public static readonly Color SunWarn     = Color.FromArgb(244, 183, 64);   // #F4B740 berpikir / perhatian
    public static readonly Color CoralBad    = Color.FromArgb(235, 106, 99);   // #EB6A63 error / baterai kritis

    public static Color Alpha(int a, Color c)
    {
        return Color.FromArgb(a < 0 ? 0 : a > 255 ? 255 : a, c.R, c.G, c.B);
    }

    public static Color Mix(Color a, Color b, double k)
    {
        if (k < 0) k = 0; else if (k > 1) k = 1;
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * k),
            (int)(a.R + (b.R - a.R) * k),
            (int)(a.G + (b.G - a.G) * k),
            (int)(a.B + (b.B - a.B) * k));
    }

    // Klasifikasi warna aksen lama (RGB neon) ke warna semantik Sky-Cloud yang serasi di kartu terang
    public static Color ResolveAccent(Color raw)
    {
        if (raw.R > 200 && raw.G < 110 && raw.B < 120) return CoralBad;                 // merah error/delete
        if (raw.R > 210 && raw.G >= 110 && raw.G < 235 && raw.B < 110) return SunWarn;  // kuning/oranye
        if (raw.G > 200 && raw.R < 130) return MintGood;                                // hijau siap/berhasil
        if (raw.R > 210 && raw.B > 150 && raw.G < 140) return BlushAccent;              // pink/redo
        if (raw.R == raw.G && raw.G == raw.B) return InkMuted;                          // abu standby/off
        return BubbleMine;                                                              // biru default Friday
    }

    public static Font Text(float px, bool bold = false)
    {
        return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px, GraphicsUnit.Pixel);
    }

    public static Font Title(float px)
    {
        return new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    // Sudut bulat aman untuk ukuran berapa pun (otomatis menjadi kapsul bila r >= min(w,h)/2)
    public static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        GraphicsPath path = new GraphicsPath();
        if (w <= 0 || h <= 0) { path.AddRectangle(new RectangleF(x, y, 1, 1)); return path; }
        float maxR = Math.Min(w, h) / 2f;
        if (r > maxR) r = maxR;
        if (r <= 0.5f) { path.AddRectangle(new RectangleF(x, y, w, h)); return path; }
        float d = r * 2f;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // Bayangan lembut kebiruan di luar kartu (tidak mengotori isi kartu)
    public static void DrawShadow(Graphics g, GraphicsPath exclude, float x, float y, float w, float h,
                                  float r, float s, int layers = 11, float offsetY = 5f)
    {
        GraphicsState saved = g.Save();
        if (exclude != null) g.SetClip(exclude, CombineMode.Exclude);
        for (int i = layers; i >= 1; i--)
        {
            float grow = i * 1.15f;
            using (GraphicsPath p = Round((x - grow) * s, (y - grow * 0.55f + offsetY) * s,
                                          (w + grow * 2f) * s, (h + grow * 1.7f) * s, (r + grow) * s))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(6, 28, 52, 88)))
                g.FillPath(b, p);
        }
        g.Restore(saved);
    }

    // Siluet gumpalan awan lembut di dalam area yang sudah di-clip
    public static void PaintClouds(Graphics g, float x, float y, float w, float bandY, float s, int alpha = 155)
    {
        float[] cx = { 0.08f, 0.28f, 0.52f, 0.76f, 0.94f };
        float[] rad = { 0.22f, 0.28f, 0.24f, 0.30f, 0.21f };
        using (SolidBrush back = new SolidBrush(Color.FromArgb(alpha * 55 / 100, 255, 255, 255)))
        using (SolidBrush front = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
        {
            for (int i = 0; i < cx.Length; i++)
            {
                float r = w * rad[i] * s;
                float px = (x + w * cx[i]) * s - r;
                float py = (y + bandY) * s - r * 0.58f;
                g.FillEllipse(back, px - r * 0.18f, py - r * 0.14f, r * 2.1f, r * 1.35f);
                g.FillEllipse(front, px, py, r * 2f, r * 1.35f);
            }
            g.FillRectangle(front, x * s, (y + bandY) * s, w * s, 40 * s);
        }
    }

    // Kartu Sky-Cloud kartunis: bayangan lembut + bibir 3D bawah + latar langit berawan + outline putih & biru
    public static void DrawSkyCard(Graphics g, float x, float y, float w, float h, float r, float s,
                                   Bitmap backdrop, float skyHeaderHeight = 82f)
    {
        using (GraphicsPath lip = Round(x * s, (y + 2.4f) * s, w * s, h * s, r * s))
        using (GraphicsPath card = Round(x * s, y * s, w * s, h * s, r * s))
        {
            DrawShadow(g, card, x, y, w, h, r, s, 12, 6f);

            // Bibir bawah 3D tipis khas UI kartunis/tactile
            using (SolidBrush lipBrush = new SolidBrush(Alpha(225, CloudLip)))
                g.FillPath(lipBrush, lip);

            GraphicsState clip = g.Save();
            g.SetClip(card, CombineMode.Intersect);

            if (backdrop != null)
                using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                    g.FillPath(glass, card);

            // Dasar putih awan hampir solid supaya teks navy sangat tajam di wallpaper apa pun
            using (SolidBrush fill = new SolidBrush(Alpha(backdrop != null ? 236 : 252, CloudBottom)))
                g.FillPath(fill, card);

            // Pita langit biru cerah di bagian atas kartu yang melebur ke awan putih
            if (skyHeaderHeight > 0)
            {
                float bandH = Math.Min(h, skyHeaderHeight + 28f);
                RectangleF skyRect = new RectangleF(x * s - 1, y * s - 1, w * s + 2, bandH * s + 2);
                using (LinearGradientBrush sky = new LinearGradientBrush(skyRect,
                           Alpha(235, SkyTop), Alpha(0, CloudBottom), LinearGradientMode.Vertical))
                {
                    ColorBlend blend = new ColorBlend(3);
                    blend.Colors = new[] { Alpha(230, SkyTop), Alpha(145, SkyMid), Alpha(0, CloudBottom) };
                    blend.Positions = new[] { 0f, 0.58f, 1f };
                    sky.InterpolationColors = blend;
                    g.FillRectangle(sky, skyRect);
                }
                PaintClouds(g, x, y, w, skyHeaderHeight * 0.78f, s, 165);
            }

            g.Restore(clip);

            // Highlight dalam putih di tepi atas + outline luar CloudBorder
            using (GraphicsPath inner = Round((x + 1.1f) * s, (y + 1.1f) * s, (w - 2.2f) * s, (h - 2.2f) * s, (r - 1f) * s))
            using (Pen gloss = new Pen(Color.FromArgb(190, 255, 255, 255), 1.3f * s))
                g.DrawPath(gloss, inner);

            using (Pen border = new Pen(CloudBorder, 1.6f * s))
                g.DrawPath(border, card);
        }
    }

    // Kapsul putih bersih ala tombol "Back to home" / "Log In" di gambar referensi
    public static void DrawPill(Graphics g, float x, float y, float w, float h, float s,
                                Bitmap backdrop, Color accentTint, float press = 0f)
    {
        float r = h / 2f;
        float dy = press * 2f;
        using (GraphicsPath lip = Round(x * s, (y + 2.5f) * s, w * s, h * s, r * s))
        using (GraphicsPath pill = Round(x * s, (y + dy) * s, w * s, h * s, r * s))
        {
            DrawShadow(g, pill, x, y + dy, w, h, r, s, 10, 4.5f - dy);

            if (press < 0.85f)
                using (SolidBrush lipBrush = new SolidBrush(Mix(CloudLip, accentTint, 0.22)))
                    g.FillPath(lipBrush, lip);

            if (backdrop != null)
                using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                    g.FillPath(glass, pill);

            RectangleF rect = new RectangleF(x * s - 1, (y + dy) * s - 1, w * s + 2, h * s + 2);
            using (LinearGradientBrush fill = new LinearGradientBrush(rect,
                       Alpha(backdrop != null ? 246 : 255, CloudCard),
                       Alpha(backdrop != null ? 240 : 252, Mix(CloudBottom, accentTint, 0.08)),
                       LinearGradientMode.Vertical))
                g.FillPath(fill, pill);

            using (GraphicsPath inner = Round((x + 1f) * s, (y + dy + 1f) * s, (w - 2f) * s, (h - 2f) * s, (r - 1f) * s))
            using (Pen hi = new Pen(Color.FromArgb(215, 255, 255, 255), 1.2f * s))
                g.DrawPath(hi, inner);

            using (Pen border = new Pen(Mix(CloudBorder, accentTint, 0.30), 1.5f * s))
                g.DrawPath(border, pill);
        }
    }

    // Bintang 4-sudut "✦" seperti logo pojok kiri atas pada gambar referensi
    public static void DrawSparkle(Graphics g, float cx, float cy, float radius, Color color, float rotationDeg = 0f)
    {
        if (radius <= 0.4f || color.A == 0) return;
        GraphicsState st = g.Save();
        g.TranslateTransform(cx, cy);
        if (Math.Abs(rotationDeg) > 0.1f) g.RotateTransform(rotationDeg);
        float inner = radius * 0.28f;
        using (GraphicsPath star = new GraphicsPath())
        {
            PointF[] pts = {
                new PointF(0, -radius),
                new PointF(inner, -inner),
                new PointF(radius, 0),
                new PointF(inner, inner),
                new PointF(0, radius),
                new PointF(-inner, inner),
                new PointF(-radius, 0),
                new PointF(-inner, -inner)
            };
            star.AddClosedCurve(pts, 0.18f);
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, star);
        }
        g.Restore(st);
    }
}
