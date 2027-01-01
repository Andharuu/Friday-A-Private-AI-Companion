using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public partial class ClipboardOverlay
{
    // Kaca yang sama dengan kartu notifikasi: latar buram, tint, kilau, tepi gradasi
    static class Glass
    {
        public const int PAD = 24;

        public static GraphicsPath Round(float x, float y, float w, float h, float r)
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

        // w, h = ukuran kartu pada skala 100%; hasilnya sudah diskalakan untuk digambari
        public static Graphics Begin(Bitmap canvas, int w, int h, float s, Bitmap backdrop)
        {
            Graphics g = Graphics.FromImage(canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float x = PAD;
            using (GraphicsPath card = Round(x * s, x * s, w * s, h * s, 22 * s))
            {
                g.SetClip(card, CombineMode.Exclude);
                for (int i = 14; i >= 1; i--)
                    using (GraphicsPath p = Round((x - i) * s, (x - i + 6) * s, (w + 2 * i) * s, (h + 2 * i) * s, (22 + i) * s))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(5, 0, 0, 0)))
                        g.FillPath(b, p);
                g.ResetClip();

                if (backdrop != null)
                    using (TextureBrush glass = new TextureBrush(backdrop, WrapMode.Clamp))
                        g.FillPath(glass, card);
                using (SolidBrush tint = new SolidBrush(Color.FromArgb(backdrop != null ? 160 : 235, 38, 40, 52)))
                    g.FillPath(tint, card);
                RectangleF area = new RectangleF(x * s - 1, x * s - 1, w * s + 2, h * s + 2);
                using (LinearGradientBrush shine = new LinearGradientBrush(area,
                           Color.FromArgb(48, 255, 255, 255), Color.FromArgb(6, 255, 255, 255), 75f))
                    g.FillPath(shine, card);
                using (LinearGradientBrush edge = new LinearGradientBrush(area,
                           Color.FromArgb(140, 255, 255, 255), Color.FromArgb(35, 255, 255, 255), 60f))
                using (Pen border = new Pen(edge, 1.2f * s))
                    g.DrawPath(border, card);
            }
            g.ScaleTransform(s, s);
            return g;
        }

        public static Font Text(float size, bool semibold)
        {
            return new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", size, GraphicsUnit.Pixel);
        }
    }

    // Jendela kaca tanpa bingkai; bisa diklik (tidak tembus seperti orb)
    class GlassWindow : OrbWindow
    {
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        public Bitmap Backdrop;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle &= ~0x20;
                return cp;
            }
        }

        // Potret layar di belakang jendela; jendelanya dikosongkan dulu supaya tidak ikut terpotret
        public void Grab(Rectangle area)
        {
            try
            {
                if (Visible)
                {
                    using (Bitmap empty = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
                        Present(empty, area.X, area.Y);
                    DwmFlush();
                    Thread.Sleep(20);
                }
                using (Bitmap shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(shot))
                        g.CopyFromScreen(area.X, area.Y, 0, 0, area.Size);
                    if (Backdrop != null) Backdrop.Dispose();
                    Backdrop = DialogPainter.Blur(shot);
                }
            }
            catch (Exception) { }   // gagal: pakai latar solid
        }
    }

    ChatWindow chatWindow;

    void OpenChatWindow()
    {
        CloseChatWindow();
        chatWindow = new ChatWindow(scale);
        chatWindow.Closing2 += () => Post(() => EndChat(true));
        chatWindow.MicClicked += () => Post(OnChatMicClicked);
        chatWindow.TypeClicked += () => Post(() => ShowTypeBox());
        chatWindow.CancelDraftClicked += () => Post(CancelCurrentCapture);
        chatWindow.InterruptClicked += () => Post(InterruptReplySpeech);
        chatWindow.Open();
    }

    void OnChatMicClicked()
    {
        if (System.IO.File.Exists(TypingFlag)) SetTyping(false);
        if (DateTime.UtcNow < speakUntil) { InterruptReplySpeech(); return; }
        if (!listening) Listen();
    }

    void CancelCurrentCapture()
    {
        try
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(System.IO.Path.GetDirectoryName(voiceDir), "friday_cancel.flag"), "1");
        }
        catch (System.IO.IOException e) { Log("cancel: " + e.Message); }
        ChatStatus("Dibatalkan, silakan ulang...");
    }

    void InterruptReplySpeech()
    {
        if (!chatting) return;
        answerId++;
        mciSendString("stop jarvis", null, 0, IntPtr.Zero);
        voice.SpeakAsyncCancelAll();
        busyTimer.Stop();
        busySignal.Reset();
        speakUntil = DateTime.MinValue;
        if (System.IO.File.Exists(TypingFlag)) SetTyping(false);
        if (earsReady && ears != null && !ears.HasExited) pttSignal.Set();
    }

    void CloseChatWindow()
    {
        if (chatWindow == null) return;
        chatWindow.Close();
        chatWindow.Dispose();
        chatWindow = null;
    }

    void ChatStatus(string text)
    {
        if (chatWindow != null) chatWindow.SetStatus(text);
    }

    void Notify(string text, Color accent)
    {
        if (dialog != null) { animTimer.Stop(); dialog = null; Hide(); }
        DisplayMessage(text, accent);
    }

    // forced = diputus lewat tombol; Python diberi tanda supaya langsung melepas model
    void EndChat(bool forced)
    {
        if (!chatting) return;
        chatting = false;
        chatStandby = false;
        answerId++;
        mciSendString("stop jarvis", null, 0, IntPtr.Zero);
        voice.SpeakAsyncCancelAll();
        busyTimer.Stop();
        busySignal.Reset();
        speakUntil = DateTime.MinValue;
        listening = false;
        thinking = false;
        listenTimeout.Stop();
        Unduck();
        if (forced)
        {
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(
                      System.IO.Path.GetDirectoryName(voiceDir), "friday_stop.flag"), "1"); }
            catch (System.IO.IOException e) { Log("stop: " + e.Message); }
        }
        CloseChatWindow();
        Notify("Mode bicara selesai", Color.FromArgb(160, 160, 160));
    }

    // Jawaban obrolan: dibacakan dengan suara Indonesia, teksnya tampil utuh
    void SpeakReply(string text)
    {
        if (!chatting) return;
        if (chatWindow != null) chatWindow.Add(false, text);
        int id = ++answerId;
        Action listen = () =>
        {
            if (!chatting || id != answerId || !earsReady || listening) return;
            if (System.IO.File.Exists(TypingFlag)) ChatStatus("Mode ketik, mic mati");
            pttSignal.Set();
        };
        if (quiet) { Later(1500, listen); return; }
        ChatStatus("Menyiapkan suara...");
        Busy(30000);
        string speaker = Setting("chat_voice", "id-ID-GadisNeural");
        string name = "chat" + (id % 4);
        mciSendString("close jarvis", null, 0, IntPtr.Zero);     // lepas file lama
        string local = System.IO.Path.Combine(voiceDir, "chat_local.wav");     // dibuat Python (Supertonic)
        string wav = System.IO.Path.Combine(voiceDir, name + ".wav");
        bool ready = false;
        try
        {
            System.IO.File.Delete(wav);
            if (System.IO.File.Exists(local)) { System.IO.File.Move(local, wav); ready = true; }
        }
        catch (Exception e) { Log("suara lokal: " + e.Message); }
        ThreadPool.QueueUserWorkItem(state =>
        {
            if (!ready) MakeVoice(name, text, speaker);      // cadangan: edge-tts
            Post(() =>
            {
                if (id != answerId || !chatting || listening) return;
                ChatStatus("Berbicara...");
                int ms = Say(name, text);
                if (ms <= 0) ms = text.Length * 85;
                Busy(ms);
                Later(ms + 200, listen);
            });
        });
    }
}
