using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Palet & sistem permukaan "Clean Frosted Sky" — minimalis, modern, sedikit transparan
// (acrylic frosted glass ringan di atas backdrop layar, hairline specular putih, tanpa bibir 3D berat).
public static class SkyTheme
{
    // ---------- PALET WARNA CLEAN MINIMAL ----------
    public static readonly Color SkyTop      = Color.FromArgb(74, 144, 226);   // #4A90E2 aksen langit jernih
    public static readonly Color SkyMid      = Color.FromArgb(130, 182, 238);  // #82B6EE transisi lembut
    public static readonly Color SkySoft     = Color.FromArgb(208, 229, 250);  // #D0E5FA aura langit tipis
    public static readonly Color CloudBottom = Color.FromArgb(245, 248, 253);  // #F5F8FD permukaan kaca es
    public static readonly Color CloudCard   = Color.FromArgb(255, 255, 255);  // #FFFFFF highlight / kartu dalam
    public static readonly Color CloudTint   = Color.FromArgb(232, 239, 249);  // #E8EFF9 hover & track tipis
    public static readonly Color CloudBorder = Color.FromArgb(206, 219, 236);  // #CEDBEC hairline border 1px
    public static readonly Color CloudLip    = Color.FromArgb(186, 204, 228);  // #BACCE4 aksen bayangan halus
    public static readonly Color BubbleMine  = Color.FromArgb(52, 120, 214);   // #3478D6 biru modern utama
    public static readonly Color Ink         = Color.FromArgb(24, 34, 50);     // #182232 slate gelap tajam
    public static readonly Color InkMuted    = Color.FromArgb(108, 122, 143);  // #6C7A8F teks sekunder bersih
    public static readonly Color BlushAccent = Color.FromArgb(238, 142, 172);  // #EE8EAC aksen hangat lembut
    public static readonly Color MintGood    = Color.FromArgb(42, 182, 132);   // #2AB684 status siap / sehat
    public static readonly Color SunWarn     = Color.FromArgb(240, 174, 56);   // #F0AE38 perhatian
    public static readonly Color CoralBad    = Color.FromArgb(232, 98, 92);    // #E8625C error / kritis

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

    public static Color ResolveAccent(Color raw)
    {
        if (raw.R > 200 && raw.G < 110 && raw.B < 120) return CoralBad;
        if (raw.R > 210 && raw.G >= 110 && raw.G < 235 && raw.B < 110) return SunWarn;
        if (raw.G > 200 && raw.R < 130) return MintGood;
        if (raw.R > 210 && raw.B > 150 && raw.G < 140) return BlushAccent;
        if (raw.R == raw.G && raw.G == raw.B) return InkMuted;
        return BubbleMine;
    }

    public static Font Text(float px, bool bold = false)
    {
        return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px, GraphicsUnit.Pixel);
    }

    public static Font Title(float px)
    {
        return new Font("Segoe UI Semibold", px, GraphicsUnit.Pixel);
    }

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

    // Bayangan ambient sangat halus (floating glass elevation)
    public static void DrawShadow(Graphics g, GraphicsPath exclude, float x, float y, float w, float h,
                                  float r, float s, int layers = 10, float offsetY = 4f)
    {
        GraphicsState saved = g.Save();
        if (exclude != null) g.SetClip(exclude, CombineMode.Exclude);
        for (int i = layers; i >= 1; i--)
        {
            float grow = i * 1.25f;
            using (GraphicsPath p = Round((x - grow) * s, (y - grow * 0.5f + offsetY) * s,
                                          (w + grow * 2f) * s, (h + grow * 1.6f) * s, (r + grow) * s))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(4, 18, 34, 62)))
                g.FillPath(b, p);
        }
        g.Restore(saved);
    }

    // Kompatibilitas pemanggil lama: kabut cahaya putih lembut, bukan gumpalan awan kartun ramai
    public static void PaintClouds(Graphics g, float x, float y, float w, float bandY, float s, int alpha = 90)
    {
        RectangleF mist = new RectangleF(x * s, (y + bandY * 0.35f) * s, w * s, Math.Max(20f, bandY * 0.9f) * s);
        using (LinearGradientBrush b = new LinearGradientBrush(mist,
                   Color.FromArgb(0, 255, 255, 255),
                   Color.FromArgb(Math.Min(140, alpha), 255, 255, 255),
                   LinearGradientMode.Vertical))
            g.FillRectangle(b, mist);
    }

    // Permukaan kartu Frosted Glass minimalis & sedikit transparan:
    // memperlihatkan blur wallpaper lembut di belakang, sapuan aura langit tipis di atas, dan hairline specular 1px.
    public static void DrawSkyCard(Graphics g, float x, float y, float w, float h, float r, float s,
                                   Bitmap backdrop, float skyHeaderHeight = 72f)
    {
        using (GraphicsPath card = Round(x * s, y * s, w * s, h * s, r * s))
        {
            DrawShadow(g, card, x, y, w, h, r, s, 11, 4.5f);

            GraphicsState clip = g.Save();
            g.SetClip(card, CombineMode.Intersect);

            if (backdrop != null)
                using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                    g.FillPath(glass, card);

            // Translucent frosted veil (~76% saat ada backdrop layar, ~92% tanpa backdrop)
            int baseAlpha = backdrop != null ? 194 : 236;
            RectangleF fullRect = new RectangleF(x * s - 1, y * s - 1, w * s + 2, h * s + 2);
            using (LinearGradientBrush veil = new LinearGradientBrush(fullRect,
                       Alpha(baseAlpha + 10, CloudCard),
                       Alpha(baseAlpha, CloudBottom),
                       LinearGradientMode.Vertical))
                g.FillPath(veil, card);

            // Sapuan aura langit sangat halus di bagian header (modern ambient tint, tanpa siluet awan ramai)
            if (skyHeaderHeight > 0)
            {
                float bandH = Math.Min(h, skyHeaderHeight + 24f);
                RectangleF skyRect = new RectangleF(x * s - 1, y * s - 1, w * s + 2, bandH * s + 2);
                using (LinearGradientBrush sky = new LinearGradientBrush(skyRect,
                           Alpha(backdrop != null ? 64 : 78, SkyTop),
                           Alpha(0, SkySoft),
                           LinearGradientMode.Vertical))
                    g.FillRectangle(sky, skyRect);
            }

            g.Restore(clip);

            // Hairline specular putih di dalam + border luar 1px tipis elegan
            using (GraphicsPath inner = Round((x + 0.8f) * s, (y + 0.8f) * s, (w - 1.6f) * s, (h - 1.6f) * s, (r - 0.8f) * s))
            using (Pen gloss = new Pen(Color.FromArgb(165, 255, 255, 255), 1.0f * s))
                g.DrawPath(gloss, inner);

            using (Pen border = new Pen(Alpha(backdrop != null ? 140 : 185, CloudBorder), 1.05f * s))
                g.DrawPath(border, card);
        }
    }

    // Kapsul Frosted Pill modern & sedikit transparan (untuk Toast & kontrol melayang)
    public static void DrawPill(Graphics g, float x, float y, float w, float h, float s,
                                Bitmap backdrop, Color accentTint, float press = 0f)
    {
        float r = h / 2f;
        float dy = press * 1.2f;
        using (GraphicsPath pill = Round(x * s, (y + dy) * s, w * s, h * s, r * s))
        {
            DrawShadow(g, pill, x, y + dy, w, h, r, s, 9, 3.5f - dy);

            if (backdrop != null)
                using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                    g.FillPath(glass, pill);

            int topA = backdrop != null ? 202 : 242;
            int botA = backdrop != null ? 188 : 234;
            RectangleF rect = new RectangleF(x * s - 1, (y + dy) * s - 1, w * s + 2, h * s + 2);
            using (LinearGradientBrush fill = new LinearGradientBrush(rect,
                       Alpha(topA, CloudCard),
                       Alpha(botA, Mix(CloudBottom, accentTint, 0.05)),
                       LinearGradientMode.Vertical))
                g.FillPath(fill, pill);

            using (GraphicsPath inner = Round((x + 0.8f) * s, (y + dy + 0.8f) * s, (w - 1.6f) * s, (h - 1.6f) * s, (r - 0.8f) * s))
            using (Pen hi = new Pen(Color.FromArgb(175, 255, 255, 255), 1.0f * s))
                g.DrawPath(hi, inner);

            using (Pen border = new Pen(Alpha(155, Mix(CloudBorder, accentTint, 0.22)), 1.05f * s))
                g.DrawPath(border, pill);
        }
    }

    // Kilau bintang 4-sudut minimalis "✦"
    public static void DrawSparkle(Graphics g, float cx, float cy, float radius, Color color, float rotationDeg = 0f)
    {
        if (radius <= 0.4f || color.A == 0) return;
        GraphicsState st = g.Save();
        g.TranslateTransform(cx, cy);
        if (Math.Abs(rotationDeg) > 0.1f) g.RotateTransform(rotationDeg);
        float inner = radius * 0.24f;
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
            star.AddClosedCurve(pts, 0.14f);
            using (SolidBrush b = new SolidBrush(color))
                g.FillPath(b, star);
        }
        g.Restore(st);
    }
}
