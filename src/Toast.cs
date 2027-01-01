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

public partial class ClipboardOverlay
{
    // ---------- CLIPBOARD (bukti copy / cut) ----------
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AddClipboardFormatListener(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x031D)    // WM_CLIPBOARDUPDATE
        {
            clipTimer.Stop();
            clipTimer.Start();
        }
        if (m.Msg == 0x0219 && m.LParam != IntPtr.Zero &&      // WM_DEVICECHANGE
            Marshal.ReadInt32(m.LParam, 4) == 2)                // tipe: volume / drive
        {
            int change = m.WParam.ToInt32();
            if (change == 0x8000) Queue("Drive tersambung", Color.FromArgb(0, 200, 255));
            if (change == 0x8004) Queue("Drive dilepas", Color.FromArgb(255, 159, 10));
        }
        base.WndProc(ref m);
    }

    void OnClipboardChanged()
    {
        if (CountClipboardFormats() == 0) return;     // clipboard cuma dikosongkan

        bool cut = (DateTime.UtcNow - lastCutKey).TotalMilliseconds < 1000;
        try
        {
            // File yang di-cut (termasuk lewat klik kanan) ditandai Explorer
            IDataObject data = Clipboard.GetDataObject();
            if (data != null && data.GetDataPresent("Preferred DropEffect"))
            {
                MemoryStream effect = data.GetData("Preferred DropEffect") as MemoryStream;
                if (effect != null) cut = (effect.ReadByte() & 2) != 0;
            }
        }
        catch (ExternalException) { }   // clipboard sedang dipakai aplikasi lain

        if (cut) DisplayMessage("Cut", Color.FromArgb(255, 159, 10));
        else DisplayMessage("Copied", Color.FromArgb(0, 200, 255));
        lastCutKey = DateTime.MinValue;
    }

    // ---------- FILE (bukti delete) ----------
    void StartWatchers()
    {
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady) continue;
            if (drive.DriveType != DriveType.Fixed) continue;   // flashdisk jangan dikunci, nanti susah di-eject

            FileSystemWatcher w = new FileSystemWatcher(drive.RootDirectory.FullName);
            w.IncludeSubdirectories = true;
            w.InternalBufferSize = 65536;
            w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
            w.Created += (s, e) => CheckRecycled(e.FullPath);
            w.Renamed += (s, e) => CheckRecycled(e.FullPath);
            w.Deleted += (s, e) => CheckPermanent(e.FullPath);
            w.EnableRaisingEvents = true;
            watchers.Add(w);
        }
    }

    static bool Has(string path, string part)
    {
        return path.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // Setiap file yang masuk Recycle Bin membuat file info berawalan $I
    void CheckRecycled(string path)
    {
        if (Has(path, "\\$Recycle.Bin\\") && Has(path, "\\$I"))
            Post(() => ShowDeleted("Deleted"));
    }

    // Shift+Delete tidak lewat Recycle Bin, jadi tunggu file yang hilang
    void CheckPermanent(string path)
    {
        if (DateTime.UtcNow > permanentUntil) return;
        if (Has(path, "$Recycle.Bin") || Has(path, "\\AppData\\") ||
            Has(path, "\\Windows\\") || Has(path, "\\ProgramData\\")) return;

        Post(() =>
        {
            if (DateTime.UtcNow > permanentUntil) return;
            permanentUntil = DateTime.MinValue;
            ShowDeleted("Deleted permanently");
        });
    }

    void ShowDeleted(string title)
    {
        if ((DateTime.UtcNow - lastDeleteToast).TotalMilliseconds < 800) return;
        lastDeleteToast = DateTime.UtcNow;
        DisplayMessage(title, Color.FromArgb(255, 59, 48));
    }

    static bool ExplorerIsActive()
    {
        StringBuilder name = new StringBuilder(64);
        GetClassName(GetForegroundWindow(), name, name.Capacity);
        string c = name.ToString();
        return c == "CabinetWClass" || c == "Progman" || c == "WorkerW";
    }

    // ---------- BATERAI, WI-FI, SAPAAN, AGENT ----------
    void StartStatus()
    {
        PowerStatus power = SystemInformation.PowerStatus;
        lastPower = power.PowerLineStatus;
        fullWarned = power.BatteryLifePercent >= 1f;
        lastWifi = WifiUp();

        statusTimer.Interval = 3000;
        statusTimer.Tick += (s, e) => CheckStatus();
        statusTimer.Start();

        StartOrb();
        StartEars();                // langsung siapkan telinga sejak detik ke-0 tanpa menunggu sapaan cuaca
        greetTimer.Interval = 8000; // beri waktu Wi-Fi tersambung untuk cuaca briefing
        greetTimer.Tick += (s, e) => { greetTimer.Stop(); Greet(); };
        greetTimer.Start();

        agentSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "ClipboardOverlay_AgentDone");
        ThreadPool.RegisterWaitForSingleObject(agentSignal, (state, timedOut) => Post(() =>
        {
            DisplayMessage("Agent selesai", Color.FromArgb(50, 255, 126));
            Say("agent", "Agent finished");
        }), null, -1, false);
    }

    // Pakai rekaman suara neural kalau ada, kalau tidak pakai suara bawaan.
    // Mengembalikan durasi rekaman (ms), 0 kalau tidak diketahui.
    int Say(string name, string fallback)
    {
        if (quiet) return 0;
        string file = Path.Combine(voiceDir, name + ".wav");       // suara Gemini kalau ada
        if (!File.Exists(file)) file = Path.Combine(voiceDir, name + ".mp3");
        if (File.Exists(file))
        {
            mciSendString("close jarvis", null, 0, IntPtr.Zero);
            if (mciSendString("open \"" + file + "\" type mpegvideo alias jarvis", null, 0, IntPtr.Zero) == 0)
            {
                StringBuilder length = new StringBuilder(32);
                mciSendString("status jarvis length", length, length.Capacity, IntPtr.Zero);
                mciSendString("play jarvis", null, 0, IntPtr.Zero);
                int ms;
                int.TryParse(length.ToString(), out ms);
                return ms;
            }
        }
        voice.SpeakAsync(fallback);
        return 0;
    }

    // ---------- TOAST ----------
    string toastTitle = "";
    Color toastAccent;

    void BuildBitmap(string title, Color accent)
    {
        toastTitle = title;
        toastAccent = accent;

        // Tengah bawah, di monitor tempat jendela aktif berada
        Size size = DialogPainter.ToastSize(title, scale);
        Rectangle area = Screen.FromHandle(GetForegroundWindow()).WorkingArea;
        baseX = area.Left + (area.Width - size.Width) / 2;
        baseY = area.Bottom - size.Height - (int)((BOTTOM_MARGIN - 18) * scale);

        CaptureBackdrop(size);
        BuildToast(0);
    }

    void BuildToast(double t)
    {
        using (Bitmap bmp = DialogPainter.Toast(toastTitle, toastAccent, t, scale, backdrop))
        {
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            bmpSize = bmp.Size;
        }
    }

    void Render(double opacity, double offset)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr old = SelectObject(memDc, hBitmap);

        POINT dst = new POINT(baseX, baseY + (int)Math.Round(offset * scale));
        POINT src = new POINT(0, 0);
        SIZE size = new SIZE(bmpSize.Width, bmpSize.Height);
        BLENDFUNCTION blend = new BLENDFUNCTION();
        blend.Alpha = (byte)(255 * Math.Max(0, Math.Min(1, opacity)));
        blend.Format = 1;                   // AC_SRC_ALPHA

        UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);

        SelectObject(memDc, old);
        DeleteDC(memDc);
        ReleaseDC(IntPtr.Zero, screenDc);
    }

    // ---------- ANIMATION ----------

    // ---------- DIALOG SAPAAN ----------
    void BuildDialog(double t)
    {
        using (Bitmap bmp = media != null
                   ? DialogPainter.DrawMedia(ASSISTANT_NAME.ToUpper(), media, t, dialogTotal, scale, backdrop)
                   : DialogPainter.Draw(ASSISTANT_NAME.ToUpper(), dialogTitle, dialog, t,
                                        dialogTotal, dialogAudio, scale, backdrop))
        {
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            bmpSize = bmp.Size;
        }
    }

    // Potret layar di belakang dialog lalu buramkan
    void CaptureBackdrop(Size size)
    {
        if (backdrop != null) { backdrop.Dispose(); backdrop = null; }
        try
        {
            using (Bitmap shot = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(shot))
                    g.CopyFromScreen(baseX, baseY, 0, 0, size);
                backdrop = DialogPainter.Blur(shot);
            }
        }
        catch (Exception) { }   // gagal: pakai latar solid
    }

    void DisplayDialog(string title, InfoLine[] lines, int audioMs)
    {
        if (IsDisposed || exitRequested) return;

        if (media != null && media.Art != null) media.Art.Dispose();
        media = nextMedia;
        nextMedia = null;
        dialog = lines;
        dialogTitle = title;
        dialogAudio = audioMs;
        int last = lines.Length > 0 ? lines[lines.Length - 1].At : 0;
        // Tutup setelah suara DAN animasi teks selesai, plus waktu untuk membaca
        dialogTotal = Math.Max(audioMs, last + 1200) + 5000;

        // Pojok kanan atas; posisi dikunci selama dialog tampil
        Rectangle area = Screen.FromHandle(GetForegroundWindow()).WorkingArea;
        baseX = area.Right - DialogPainter.CardRight(scale) - (int)(16 * scale);
        baseY = area.Top + (int)(16 * scale) - DialogPainter.CardTop(scale);
        CaptureBackdrop(media != null ? DialogPainter.MediaCanvasSize(scale)
                                      : DialogPainter.CanvasSize(lines.Length, scale));

        BuildDialog(0);
        Present();
    }

    void Animate()
    {
        double t = clock.Elapsed.TotalMilliseconds;

        if (dialog != null)
        {
            if (t >= dialogTotal) { animTimer.Stop(); dialog = null; Hide(); return; }
            BuildDialog(t);
            Render(Math.Min(1, Math.Min(t / 160, (dialogTotal - t) / 160)), 0);
            return;
        }

        bool livelyToast = t < 580 || toastTitle.StartsWith("Listening");
        if (livelyToast) BuildToast(t);     // spring pop kapsul, kilau bintang, dan maskot mendengar

        if (t < FADE_IN_MS)
        {
            double ease = 1 - Math.Pow(1 - t / FADE_IN_MS, 3);
            Render(ease, SLIDE * (1 - ease));
        }
        else if (t < FADE_IN_MS + holdMs)
        {
            Render(1, 0);
        }
        else if (t < FADE_IN_MS + holdMs + FADE_OUT_MS)
        {
            double p = (t - FADE_IN_MS - holdMs) / FADE_OUT_MS;
            Render(1 - p, SLIDE * 0.6 * p * p);
        }
        else
        {
            animTimer.Stop();
            Hide();
        }
    }

    void DisplayMessage(string title, Color accent)
    {
        if (off || IsDisposed || exitRequested || dialog != null) return;
        if (Setting("clipboard_toasts", "true").ToLowerInvariant() == "false" &&
            (title == "Copied" || title == "Cut" || title == "Pasted" || title == "Undo" || title == "Redo")) return;
        if (focus && (title == "Copied" || title == "Cut" || title == "Pasted" || title == "Undo" ||
            title == "Redo" || title.StartsWith("Wi-Fi") || title.StartsWith("Drive"))) return;

        bool important = title.StartsWith("Good") || title.StartsWith("Agent") || title.StartsWith("Baterai");
        holdMs = important ? 2800 : HOLD_MS;
        if (title.StartsWith("Listening")) holdMs = 5000;           // selama mic terbuka
        else if (title.StartsWith("Heard") || title.StartsWith("Not sure")) holdMs = 1800;
        BuildBitmap(title, accent);
        Present();
    }

    void Present()
    {
        Render(0, dialog != null ? 0 : SLIDE);
        Show();
        // HWND_TOPMOST, NOSIZE | NOMOVE | NOACTIVATE | SHOWWINDOW
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);

        clock.Reset();
        clock.Start();
        animTimer.Start();
    }

    // Hook harus cepat selesai, jadi pekerjaan dijalankan setelahnya.
    // Dipakai juga oleh pemantau file yang berjalan di thread lain.
    void Post(Action action)
    {
        if (IsHandleCreated && !IsDisposed && !exitRequested) BeginInvoke(action);
    }

    void Queue(string title, Color accent)
    {
        Post(() => DisplayMessage(title, accent));
    }

    // ---------- KEYBOARD ----------
    IntPtr KeyboardCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            int msg = wParam.ToInt32();
            int vk = Marshal.ReadInt32(lParam);
            bool down = msg == 0x0100 || msg == 0x0104;
            bool up = msg == 0x0101 || msg == 0x0105;

            if (up)
            {
                if (vk == 0x43) ctrlC = false;
                if (vk == 0x58) ctrlX = false;
                if (vk == 0x56) ctrlV = false;
                if (vk == 0x5A) ctrlZ = false;
                if (vk == 0x59) ctrlY = false;
            }

            bool ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            bool alt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
            bool shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;

            // Saat mati hanya Ctrl+Alt+Q yang didengar; Ctrl+Alt+Shift+Q keluar total
            if (off && !(ctrl && alt && vk == 0x51)) return CallNextHookEx(hook, code, wParam, lParam);

            if (down && ctrl && alt && vk == 0x42)      // Ctrl+Alt+B: putar briefing
            {
                Post(() => { if (dialog == null) Greet(); });
                return new IntPtr(1);
            }

            if (down && ctrl && alt && vk == TypeKey)   // Ctrl+Alt+Enter: ketik
            {
                Post(() => ShowTypeBox());
                return new IntPtr(1);
            }

            if (down && ctrl && alt && vk == 0x58 && chatting)      // Ctrl+Alt+X: keluar mode bicara
            {
                Post(() => EndChat(true));
                return new IntPtr(1);
            }

            if (down && ctrl && alt && vk == 0x20)      // Ctrl+Alt+Space: bicara
            {
                Post(() => Listen());
                return new IntPtr(1);
            }

            if (down && ctrl && alt && vk == 0x51)
            {
                if (shift && !exitRequested)
                {
                    exitRequested = true;
                    BeginInvoke(new Action(() => Close()));
                }
                else if (!shift && (DateTime.UtcNow - lastHotkey).TotalMilliseconds > 800)
                {
                    lastHotkey = DateTime.UtcNow;
                    Post(() => Toggle());
                }
                return new IntPtr(1);
            }

            string bound;
            if (down && ctrl && alt && hotkeys.TryGetValue(vk, out bound))
            {
                if ((DateTime.UtcNow - lastHotkey).TotalMilliseconds > 800)     // tahan tombol = sekali saja
                {
                    lastHotkey = DateTime.UtcNow;
                    string run = bound;
                    Post(() => Execute(run));
                }
                return new IntPtr(1);
            }

            if (down && shift && vk == 0x2E && ExplorerIsActive())
                permanentUntil = DateTime.UtcNow.AddSeconds(10);

            if (down && ctrl && !alt)
            {
                // Copy dan Cut ditampilkan saat clipboard benar-benar berubah
                if (vk == 0x58 && !ctrlX)
                {
                    ctrlX = true;
                    lastCutKey = DateTime.UtcNow;
                }
                else if (vk == 0x43 && !ctrlC)
                {
                    ctrlC = true;
                    lastCutKey = DateTime.MinValue;
                }
                else if (vk == 0x56 && !ctrlV)
                {
                    ctrlV = true;
                    if (CountClipboardFormats() > 0)
                        Queue("Pasted", Color.FromArgb(50, 255, 126));
                }
                else if (vk == 0x5A && !ctrlZ)
                {
                    ctrlZ = true;
                    if (shift) Queue("Redo", Color.FromArgb(255, 70, 180));
                    else Queue("Undo", Color.FromArgb(255, 222, 0));
                }
                else if (vk == 0x59 && !ctrlY)
                {
                    ctrlY = true;
                    Queue("Redo", Color.FromArgb(255, 70, 180));
                }
            }
        }

        return CallNextHookEx(hook, code, wParam, lParam);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        animTimer.Stop();
        clipTimer.Stop();
        statusTimer.Stop();
        greetTimer.Stop();
        voice.Dispose();
        Unduck();
        listenTimeout.Stop();
        countdown.Stop();
        reminderTimer.Stop();
        watchTimer.Stop();
        orbTimer.Stop();
        if (orbMenu != null && !orbMenu.IsDisposed) orbMenu.Dispose();
        if (orb != null) orb.Dispose();
        if (ears != null && !ears.HasExited) ears.Kill();
        RemoveClipboardFormatListener(Handle);
        foreach (FileSystemWatcher w in watchers) w.Dispose();
        if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        if (hBitmap != IntPtr.Zero) { DeleteObject(hBitmap); hBitmap = IntPtr.Zero; }
        if (backdrop != null) backdrop.Dispose();
        base.OnFormClosed(e);
    }

    public static void Run(string folder)
    {
        voiceDir = Path.Combine(folder, "voice");
        LoadConfig(folder);
        // Catat crash ke friday.log, jangan sampai Friday hilang tanpa jejak
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) => Log("CRASH UI: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("CRASH: " + e.ExceptionObject);
        SetProcessDPIAware();           // supaya tidak buram di skala 125% / 150%
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        bool firstInstance;
        using (new Mutex(true, "ClipboardOverlay", out firstInstance))
        {
            if (firstInstance) Application.Run(new ClipboardOverlay());
        }
    }
}
