using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

public enum MascotMood
{
    Idle = 0,
    Listening = 1,
    Thinking = 2,
    Speaking = 3,
    Happy = 4,
    Sleepy = 5,
    Worried = 6
}

// Slot karakter maskot ekspresif:
// 1) Kalau pengguna sudah menaruh aset PNG di assets/mascot/<state>.png, otomatis memakai sprite tersebut.
// 2) Kalau belum ada aset, menggambar "Cloud Buddy" 2D kartunis prosedural GDI+ (tanpa model 3D)
//    dengan mata yang melirik kursor, kedip alami, pipi merona, lip-sync, dan animasi ekspresi.
public static class MascotAvatar
{
    static readonly Dictionary<string, Bitmap> sprites = new Dictionary<string, Bitmap>();
    static string loadedRoot = "";
    static DateTime lastProbe = DateTime.MinValue;

    public static void EnsureAssets(string projectRoot)
    {
        if (string.IsNullOrEmpty(projectRoot)) return;
        if (projectRoot == loadedRoot && (DateTime.UtcNow - lastProbe).TotalSeconds < 15) return;
        loadedRoot = projectRoot;
        lastProbe = DateTime.UtcNow;

        string dir = Path.Combine(projectRoot, "assets", "mascot");
        if (!Directory.Exists(dir)) return;

        string[] names = { "idle", "listening", "thinking", "speaking_open", "speaking_closed", "happy", "sleepy", "worried" };
        foreach (string n in names)
        {
            string file = Path.Combine(dir, n + ".png");
            if (!File.Exists(file) || sprites.ContainsKey(n)) continue;
            try
            {
                using (Bitmap raw = new Bitmap(file))
                    sprites[n] = new Bitmap(raw);
            }
            catch (Exception) { }
        }
    }

    static Bitmap PickSprite(MascotMood mood, double t)
    {
        if (sprites.Count == 0) return null;
        string key = "idle";
        switch (mood)
        {
            case MascotMood.Listening: key = "listening"; break;
            case MascotMood.Thinking:  key = "thinking"; break;
            case MascotMood.Speaking:  key = ((int)(t / 135) % 2 == 0) ? "speaking_open" : "speaking_closed"; break;
            case MascotMood.Happy:     key = "happy"; break;
            case MascotMood.Sleepy:    key = "sleepy"; break;
            case MascotMood.Worried:   key = "worried"; break;
        }
        Bitmap found;
        if (sprites.TryGetValue(key, out found)) return found;
        if (sprites.TryGetValue("idle", out found)) return found;
        return null;
    }

    // lookX, lookY dalam rentang -1..1 (arah lirikan mata ke kursor); voiceLevel 0..1 untuk mulut & denyut
    public static void Draw(Graphics g, float cx, float cy, float radius, MascotMood mood,
                            double t, float lookX = 0f, float lookY = 0f, float voiceLevel = 0f,
                            float squashX = 1f, float squashY = 1f)
    {
        if (lookX < -1f) lookX = -1f; else if (lookX > 1f) lookX = 1f;
        if (lookY < -1f) lookY = -1f; else if (lookY > 1f) lookY = 1f;

        // Gerak bernapas & ayunan kecil sesuai suasana
        float bob = mood == MascotMood.Listening ? (float)(Math.Sin(t / 180.0) * 1.8)
                  : mood == MascotMood.Speaking  ? (float)(Math.Sin(t / 140.0) * 1.5)
                  : mood == MascotMood.Thinking  ? (float)(Math.Sin(t / 260.0) * 1.3)
                  : (float)(Math.Sin(t / 900.0) * 1.1);
        float tilt = mood == MascotMood.Thinking ? -6f + (float)(Math.Sin(t / 420.0) * 3.5)
                   : mood == MascotMood.Listening ? lookX * 5f
                   : lookX * 2.5f;

        float breath = 1f + (float)(Math.Sin(t / (mood == MascotMood.Listening ? 210.0 : 950.0)) * 0.025)
                          + voiceLevel * 0.06f;

        GraphicsState st = g.Save();
        g.TranslateTransform(cx, cy + bob);
        if (Math.Abs(tilt) > 0.1f) g.RotateTransform(tilt);
        g.ScaleTransform(squashX * breath, squashY * breath);

        Bitmap sprite = PickSprite(mood, t);
        if (sprite != null)
        {
            float d = radius * 2.15f;
            g.DrawImage(sprite, -d / 2f, -d / 2f, d, d);
            g.Restore(st);
            return;
        }

        DrawCloudBuddy(g, radius, mood, t, lookX, lookY, voiceLevel);
        g.Restore(st);
    }

    static GraphicsPath BuildCloudBody(float r)
    {
        // Siluet gumpalan awan chubby dengan jambul bulat lucu di atas
        GraphicsPath path = new GraphicsPath();
        path.FillMode = FillMode.Winding;
        path.AddEllipse(-r * 0.88f, -r * 0.56f, r * 1.76f, r * 1.42f);   // badan utama chubby
        path.AddEllipse(-r * 1.00f, -r * 0.24f, r * 0.82f, r * 0.82f);   // pipi gumpal kiri
        path.AddEllipse( r * 0.18f, -r * 0.24f, r * 0.82f, r * 0.82f);   // pipi gumpal kanan
        path.AddEllipse(-r * 0.58f, -r * 0.90f, r * 0.78f, r * 0.74f);   // jambul awan kiri
        path.AddEllipse(-r * 0.10f, -r * 0.98f, r * 0.84f, r * 0.80f);   // jambul awan utama
        return path;
    }

    static void DrawCloudBuddy(Graphics g, float r, MascotMood mood, double t, float lookX, float lookY, float voiceLevel)
    {
        Color topColor = SkyTheme.CloudCard;
        Color midColor = SkyTheme.SkySoft;
        Color bottomColor = SkyTheme.SkyMid;
        Color outlineColor = SkyTheme.BubbleMine;

        if (mood == MascotMood.Worried)
        {
            midColor = Color.FromArgb(255, 224, 218);
            bottomColor = Color.FromArgb(245, 172, 165);
            outlineColor = SkyTheme.CoralBad;
        }
        else if (mood == MascotMood.Thinking)
        {
            midColor = Color.FromArgb(252, 240, 202);
            bottomColor = SkyTheme.SkyMid;
        }
        else if (mood == MascotMood.Happy)
        {
            midColor = Color.FromArgb(208, 242, 232);
            bottomColor = SkyTheme.SkyMid;
        }

        // Bayangan bawah karakter
        using (SolidBrush drop = new SolidBrush(Color.FromArgb(32, 25, 52, 92)))
            g.FillEllipse(drop, -r * 0.74f, r * 0.70f, r * 1.48f, r * 0.30f);

        // Badan gumpalan awan berlapis
        using (GraphicsPath body = BuildCloudBody(r))
        {
            RectangleF bounds = new RectangleF(-r * 1.1f, -r * 1.1f, r * 2.2f, r * 2.2f);
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds, topColor, bottomColor, 80f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new[] { topColor, midColor, bottomColor };
                cb.Positions = new[] { 0f, 0.62f, 1f };
                fill.InterpolationColors = cb;
                g.FillPath(fill, body);
            }

            // Kilau lembut di pucuk jambul awan
            using (SolidBrush gloss = new SolidBrush(Color.FromArgb(145, 255, 255, 255)))
            {
                g.FillEllipse(gloss, -r * 0.44f, -r * 0.84f, r * 0.44f, r * 0.24f);
                g.FillEllipse(gloss, -r * 0.02f, -r * 0.90f, r * 0.50f, r * 0.26f);
            }

            // Outline kartunis lembut di sekeliling siluet luar
            DrawOuterRim(g, r, outlineColor);
        }

        // Pipi merona (lebih jelas saat mendengar, senang, atau bicara)
        int cheekAlpha = (mood == MascotMood.Listening || mood == MascotMood.Happy) ? 165
                       : mood == MascotMood.Speaking ? 135 : 85;
        using (SolidBrush cheek = new SolidBrush(SkyTheme.Alpha(cheekAlpha, SkyTheme.BlushAccent)))
        {
            g.FillEllipse(cheek, -r * 0.68f, r * 0.06f, r * 0.28f, r * 0.17f);
            g.FillEllipse(cheek,  r * 0.40f, r * 0.06f, r * 0.28f, r * 0.17f);
        }

        // Mata ekspresif (kedip otomatis tiap ~3.8 detik)
        double cycle = t % 3800.0;
        bool blinking = (cycle > 3620.0 && cycle < 3770.0) || mood == MascotMood.Sleepy;
        float eyeDX = lookX * r * 0.11f;
        float eyeDY = lookY * r * 0.08f - (mood == MascotMood.Thinking ? r * 0.07f : 0f);
        float exL = -r * 0.31f, exR = r * 0.31f, ey = -r * 0.08f;

        if (mood == MascotMood.Happy)
        {
            // Mata melengkung senang ^ ^
            using (Pen happyPen = new Pen(SkyTheme.Ink, Math.Max(1.8f, r * 0.10f)))
            {
                happyPen.StartCap = happyPen.EndCap = LineCap.Round;
                g.DrawArc(happyPen, exL - r * 0.16f, ey - r * 0.10f, r * 0.32f, r * 0.26f, 195, 150);
                g.DrawArc(happyPen, exR - r * 0.16f, ey - r * 0.10f, r * 0.32f, r * 0.26f, 195, 150);
            }
        }
        else if (blinking)
        {
            using (Pen shut = new Pen(SkyTheme.Ink, Math.Max(1.6f, r * 0.09f)))
            {
                shut.StartCap = shut.EndCap = LineCap.Round;
                g.DrawArc(shut, exL - r * 0.15f, ey - r * 0.06f, r * 0.30f, r * 0.16f, 15, 150);
                g.DrawArc(shut, exR - r * 0.15f, ey - r * 0.06f, r * 0.30f, r * 0.16f, 15, 150);
            }
        }
        else
        {
            float ew = r * (mood == MascotMood.Listening ? 0.31f : 0.28f);
            float eh = r * (mood == MascotMood.Listening ? 0.36f : 0.32f);
            DrawEye(g, exL, ey, ew, eh, eyeDX, eyeDY);
            DrawEye(g, exR, ey, ew, eh, eyeDX, eyeDY);

            if (mood == MascotMood.Worried)
            {
                // Alis miring khawatir seperti karakter bingung
                using (Pen brow = new Pen(SkyTheme.Ink, Math.Max(1.5f, r * 0.08f)))
                {
                    brow.StartCap = brow.EndCap = LineCap.Round;
                    g.DrawLine(brow, exL - r * 0.16f, ey - r * 0.22f, exL + r * 0.10f, ey - r * 0.30f);
                    g.DrawLine(brow, exR - r * 0.10f, ey - r * 0.30f, exR + r * 0.16f, ey - r * 0.22f);
                }
            }
        }

        // Mulut sesuai aksi & lip-sync
        DrawMouth(g, r, mood, t, voiceLevel);

        // Aksesoris state kecil di atas kepala
        if (mood == MascotMood.Thinking)
        {
            float angle = (float)(t / 9.0 % 360.0);
            SkyTheme.DrawSparkle(g, r * 0.66f, -r * 0.78f, r * 0.22f, SkyTheme.SunWarn, angle);
            SkyTheme.DrawSparkle(g, -r * 0.68f, -r * 0.62f, r * 0.14f, SkyTheme.SkyTop, -angle * 0.7f);
        }
        else if (mood == MascotMood.Listening)
        {
            // Dua busur gelombang pendengar di sisi telinga
            float pulse = (float)(0.5 + 0.5 * Math.Sin(t / 150.0));
            using (Pen wave = new Pen(SkyTheme.Alpha((int)(120 + 110 * pulse), SkyTheme.BubbleMine), Math.Max(1.4f, r * 0.07f)))
            {
                wave.StartCap = wave.EndCap = LineCap.Round;
                float d = r * (1.10f + pulse * 0.10f);
                g.DrawArc(wave, -d, -d * 0.6f, d * 2f, d * 1.2f, 152, 56);
                g.DrawArc(wave, -d, -d * 0.6f, d * 2f, d * 1.2f, -28, 56);
            }
        }
    }

    static void DrawOuterRim(Graphics g, float r, Color rimColor)
    {
        using (Pen pen = new Pen(SkyTheme.Alpha(165, rimColor), Math.Max(1.4f, r * 0.075f)))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            g.DrawArc(pen, -r * 0.58f, -r * 0.90f, r * 0.78f, r * 0.74f, 175, 130);
            g.DrawArc(pen, -r * 0.10f, -r * 0.98f, r * 0.84f, r * 0.80f, 205, 145);
            g.DrawArc(pen, -r * 1.00f, -r * 0.24f, r * 0.82f, r * 0.82f, 95, 155);
            g.DrawArc(pen,  r * 0.18f, -r * 0.24f, r * 0.82f, r * 0.82f, -70, 155);
            g.DrawArc(pen, -r * 0.88f, -r * 0.56f, r * 1.76f, r * 1.42f, 22, 136);
        }
    }

    static void DrawEye(Graphics g, float cx, float cy, float w, float h, float dx, float dy)
    {
        using (SolidBrush white = new SolidBrush(Color.White))
            g.FillEllipse(white, cx - w * 0.56f, cy - h * 0.56f, w * 1.12f, h * 1.12f);

        float pw = w * 0.72f, ph = h * 0.76f;
        using (SolidBrush pupil = new SolidBrush(SkyTheme.Ink))
            g.FillEllipse(pupil, cx - pw / 2f + dx, cy - ph / 2f + dy, pw, ph);

        // Kilau mata kartun ganda
        float kw = pw * 0.36f;
        using (SolidBrush shine = new SolidBrush(Color.White))
        {
            g.FillEllipse(shine, cx - pw * 0.26f + dx * 0.7f, cy - ph * 0.32f + dy * 0.7f, kw, kw);
            g.FillEllipse(shine, cx + pw * 0.08f + dx * 0.7f, cy + ph * 0.06f + dy * 0.7f, kw * 0.52f, kw * 0.52f);
        }
    }

    static void DrawMouth(Graphics g, float r, MascotMood mood, double t, float voiceLevel)
    {
        float my = r * 0.20f;
        if (mood == MascotMood.Speaking)
        {
            float open = voiceLevel > 0.04f ? voiceLevel
                       : (float)(0.25 + 0.75 * Math.Abs(Math.Sin(t / 120.0) * Math.Cos(t / 290.0)));
            float mw = r * 0.32f, mh = r * (0.12f + 0.26f * open);
            using (SolidBrush mouth = new SolidBrush(SkyTheme.Ink))
                g.FillEllipse(mouth, -mw / 2f, my - mh * 0.3f, mw, mh);
            if (mh > r * 0.20f)
                using (SolidBrush tongue = new SolidBrush(SkyTheme.BlushAccent))
                    g.FillEllipse(tongue, -mw * 0.32f, my + mh * 0.16f, mw * 0.64f, mh * 0.42f);
            return;
        }

        if (mood == MascotMood.Listening)
        {
            // Mulut "o" kecil penuh perhatian
            float s = r * (0.15f + voiceLevel * 0.10f);
            using (SolidBrush mouth = new SolidBrush(SkyTheme.Ink))
                g.FillEllipse(mouth, -s / 2f, my - s * 0.25f, s, s * 1.05f);
            return;
        }

        using (Pen pen = new Pen(SkyTheme.Ink, Math.Max(1.6f, r * 0.085f)))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            if (mood == MascotMood.Worried)
                g.DrawArc(pen, -r * 0.18f, my + r * 0.02f, r * 0.36f, r * 0.20f, 200, 140);
            else if (mood == MascotMood.Thinking)
                g.DrawLine(pen, -r * 0.12f, my + r * 0.06f, r * 0.14f, my + r * 0.02f);
            else
                g.DrawArc(pen, -r * 0.19f, my - r * 0.08f, r * 0.38f, r * 0.24f, 18, 144);
        }
    }
}
