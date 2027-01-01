using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;

// Fisika gerak kartunis (spring overshoot, squash-stretch, riak klik, partikel bintang ✦)
// serta pembaca meter suara bersama "Friday_VoiceMeter" (dipakai penuh mulai Tahap UI-2).
public static class SkyMotion
{
    public static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

    public static double EaseOutCubic(double v)
    {
        v = Clamp01(v);
        return 1.0 - Math.Pow(1.0 - v, 3.0);
    }

    // Membal lembut dengan overshoot kecil (~1.06) lalu mengunci di 1.0
    public static double SpringPop(double v, double overshoot = 2.15)
    {
        v = Clamp01(v) - 1.0;
        return 1.0 + (overshoot + 1.0) * v * v * v + overshoot * v * v;
    }

    // Skala pop masuk: 0.84 -> 1.05 -> 1.00
    public static float PopScale(double elapsedMs, double durationMs = 250.0)
    {
        if (elapsedMs <= 0) return 0.84f;
        if (elapsedMs >= durationMs) return 1f;
        return (float)(0.84 + 0.16 * SpringPop(elapsedMs / durationMs, 2.4));
    }

    // Squash-and-stretch saat diklik/ditekan: melebar sedikit lalu memantul vertikal
    public static void Squash(double ageMs, out float sx, out float sy)
    {
        if (ageMs < 0 || ageMs > 320) { sx = 1f; sy = 1f; return; }
        double p = ageMs / 320.0;
        double wave = Math.Sin(p * Math.PI * 2.2) * Math.Exp(-p * 3.4);
        sx = (float)(1.0 + 0.14 * wave);
        sy = (float)(1.0 - 0.14 * wave);
    }

    // ---------- PARTIKEL BINTANG ✦ & RIAK CINCIN ----------
    struct Spark
    {
        public float X, Y, VX, VY, Size, Spin;
        public double Born, Life;
        public Color Color;
    }

    struct Ripple
    {
        public float X, Y, StartR, EndR;
        public double Born, Life;
        public Color Color;
    }

    static readonly List<Spark> sparks = new List<Spark>();
    static readonly List<Ripple> ripples = new List<Ripple>();
    static readonly Random rng = new Random();
    static readonly object sync = new object();

    public static bool HasActiveEffects(double nowMs)
    {
        lock (sync)
        {
            Prune(nowMs);
            return sparks.Count > 0 || ripples.Count > 0;
        }
    }

    // Ledakan bintang kecil "✦" di sekitar titik pusat lokal (misalnya tengah Orb atau ikon Toast)
    public static void Burst(float cx, float cy, double nowMs, Color accent, int count = 8, float speed = 1.0f)
    {
        lock (sync)
        {
            Prune(nowMs);
            if (sparks.Count > 36) sparks.RemoveRange(0, sparks.Count - 36);
            Color[] palette = { accent, SkyTheme.SkyTop, SkyTheme.BlushAccent, SkyTheme.SunWarn };
            for (int i = 0; i < count; i++)
            {
                double angle = (Math.PI * 2.0 * i / count) + (rng.NextDouble() - 0.5) * 0.45;
                double spd = (26.0 + rng.NextDouble() * 34.0) * speed;
                Spark sp = new Spark();
                sp.X = cx;
                sp.Y = cy;
                sp.VX = (float)(Math.Cos(angle) * spd);
                sp.VY = (float)(Math.Sin(angle) * spd - 8.0);
                sp.Size = (float)(3.8 + rng.NextDouble() * 3.4);
                sp.Spin = (float)((rng.NextDouble() - 0.5) * 160.0);
                sp.Born = nowMs;
                sp.Life = 460 + rng.NextDouble() * 240;
                sp.Color = palette[i % palette.Length];
                sparks.Add(sp);
            }
            AddRippleInternal(cx, cy, 12f, 38f * speed, nowMs, 440, accent);
        }
    }

    public static void AddRipple(float cx, float cy, double nowMs, Color color, float startR = 14f, float endR = 38f)
    {
        lock (sync)
        {
            Prune(nowMs);
            AddRippleInternal(cx, cy, startR, endR, nowMs, 420, color);
        }
    }

    static void AddRippleInternal(float cx, float cy, float startR, float endR, double nowMs, double life, Color color)
    {
        if (ripples.Count > 10) ripples.RemoveAt(0);
        Ripple rp = new Ripple();
        rp.X = cx; rp.Y = cy; rp.StartR = startR; rp.EndR = endR;
        rp.Born = nowMs; rp.Life = life; rp.Color = color;
        ripples.Add(rp);
    }

    static void Prune(double nowMs)
    {
        for (int i = sparks.Count - 1; i >= 0; i--)
            if (nowMs - sparks[i].Born >= sparks[i].Life || nowMs < sparks[i].Born) sparks.RemoveAt(i);
        for (int i = ripples.Count - 1; i >= 0; i--)
            if (nowMs - ripples[i].Born >= ripples[i].Life || nowMs < ripples[i].Born) ripples.RemoveAt(i);
    }

    public static void DrawEffects(Graphics g, double nowMs)
    {
        lock (sync)
        {
            Prune(nowMs);
            for (int i = 0; i < ripples.Count; i++)
            {
                Ripple rp = ripples[i];
                double p = EaseOutCubic((nowMs - rp.Born) / rp.Life);
                float r = rp.StartR + (float)((rp.EndR - rp.StartR) * p);
                int alpha = (int)(195 * (1.0 - p));
                if (alpha <= 4) continue;
                using (Pen pen = new Pen(SkyTheme.Alpha(alpha, rp.Color), (float)(2.4 * (1.0 - p * 0.55))))
                    g.DrawEllipse(pen, rp.X - r, rp.Y - r, r * 2f, r * 2f);
            }
            for (int i = 0; i < sparks.Count; i++)
            {
                Spark sp = sparks[i];
                double dt = (nowMs - sp.Born) / 1000.0;
                double p = (nowMs - sp.Born) / sp.Life;
                double damp = 1.0 - p * 0.45;
                float px = sp.X + (float)(sp.VX * dt * damp);
                float py = sp.Y + (float)(sp.VY * dt * damp + 22.0 * dt * dt);
                float rad = sp.Size * (float)(p < 0.2 ? p / 0.2 : 1.0 - (p - 0.2) / 0.8);
                int alpha = (int)(245 * (1.0 - p * p));
                SkyTheme.DrawSparkle(g, px, py, rad, SkyTheme.Alpha(alpha, sp.Color), (float)(sp.Spin * dt));
            }
        }
    }

    // ---------- PEMBACA METER SUARA BERSAMA (SIAP UNTUK TAHAP UI-2) ----------
    // Format 64 byte: uint32 tick, byte state, byte pad[3], float rms, float bands[12]
    public static bool TryReadVoiceMeter(float[] bands12, out float rms, out byte state)
    {
        rms = 0f;
        state = 0;
        try
        {
            using (MemoryMappedFile mmf = MemoryMappedFile.OpenExisting("Friday_VoiceMeter", MemoryMappedFileRights.Read))
            using (MemoryMappedViewAccessor acc = mmf.CreateViewAccessor(0, 64, MemoryMappedFileAccess.Read))
            {
                uint tick = acc.ReadUInt32(0);
                if (tick == 0) return false;
                state = acc.ReadByte(4);
                rms = acc.ReadSingle(8);
                if (bands12 != null)
                {
                    int n = Math.Min(12, bands12.Length);
                    for (int i = 0; i < n; i++) bands12[i] = acc.ReadSingle(12 + i * 4);
                }
                return true;
            }
        }
        catch (FileNotFoundException) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
