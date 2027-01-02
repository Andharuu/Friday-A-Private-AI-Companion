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
    // ---------- ORB MENGAMBANG ----------
    class OrbWindow : Form
    {
        public OrbWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8;     // tembus klik, selalu di atas
                return cp;
            }
        }

        public void Present(Bitmap image, int x, int y)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero), memDc = CreateCompatibleDC(screenDc);
            IntPtr bitmap = image.GetHbitmap(Color.FromArgb(0)), old = SelectObject(memDc, bitmap);
            POINT dst = new POINT(x, y), src = new POINT(0, 0);
            SIZE size = new SIZE(image.Width, image.Height);
            BLENDFUNCTION blend = new BLENDFUNCTION();
            blend.Alpha = 255;
            blend.Format = 1;
            UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            Bounds = new Rectangle(x, y, image.Width, image.Height);
            SelectObject(memDc, old);
            DeleteObject(bitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    // Orb maskot yang bisa di-hover dan diklik tanpa merebut fokus aplikasi aktif
    class MascotOrbWindow : OrbWindow
    {
        public bool Hovered;
        public event Action LeftClicked;
        public event Action RightClicked;

        public MascotOrbWindow() { Cursor = Cursors.Hand; }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle &= ~0x20;    // hapus WS_EX_TRANSPARENT agar menerima hover & klik
                return cp;
            }
        }

        protected override void OnMouseEnter(EventArgs e) { Hovered = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hovered = false; base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && LeftClicked != null) LeftClicked();
            else if (e.Button == MouseButtons.Right && RightClicked != null) RightClicked();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; }  // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            base.WndProc(ref m);
        }
    }

    // Menu kapsul cepat Sky-Cloud saat klik kanan maskot
    class MascotMenuWindow : GlassWindow
    {
        class Item { public string Label; public Action Run; public Color Dot; }
        readonly System.Collections.Generic.List<Item> items = new System.Collections.Generic.List<Item>();
        readonly float s;
        int hot = -1;
        const int W = 212, ROW_H = 36, PAD_IN = 10;

        public MascotMenuWindow(float scale)
        {
            s = scale;
            Cursor = Cursors.Hand;
            Deactivate += (x, e) => Close();
        }

        protected override bool ShowWithoutActivation { get { return false; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle &= ~0x08000000;
                return cp;
            }
        }

        public void AddItem(string label, Color dot, Action run)
        {
            items.Add(new Item { Label = label, Dot = dot, Run = run });
        }

        public void OpenNear(Rectangle orbRect)
        {
            int h = PAD_IN * 2 + items.Count * ROW_H;
            int cw = (int)((W + Glass.PAD * 2) * s), ch = (int)((h + Glass.PAD * 2) * s);
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int x = Math.Max(area.Left, Math.Min(area.Right - cw, orbRect.Right - cw + (int)(Glass.PAD * s)));
            int y = Math.Max(area.Top, orbRect.Top - ch + (int)(10 * s));
            Bounds = new Rectangle(x, y, cw, ch);
            Grab(Bounds);
            Show();
            Activate();
            RenderMenu();
        }

        void RenderMenu()
        {
            if (IsDisposed) return;
            int h = PAD_IN * 2 + items.Count * ROW_H;
            using (Bitmap bmp = new Bitmap((int)((W + Glass.PAD * 2) * s), (int)((h + Glass.PAD * 2) * s), PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    SkyTheme.DrawSkyCard(g, Glass.PAD, Glass.PAD, W, h, 18f, s, Backdrop, 32f);
                    g.ScaleTransform(s, s);
                    using (Font f = SkyTheme.Text(13.2f, true))
                    using (SolidBrush ink = new SolidBrush(SkyTheme.Ink))
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            float rx = Glass.PAD + 8, ry = Glass.PAD + PAD_IN + i * ROW_H;
                            if (i == hot)
                                using (GraphicsPath hi = SkyTheme.Round(rx, ry, W - 16, ROW_H - 2, 11f))
                                using (SolidBrush hb = new SolidBrush(Color.FromArgb(165, 255, 255, 255)))
                                using (Pen hp = new Pen(SkyTheme.Alpha(125, SkyTheme.CloudBorder), 0.9f))
                                { g.FillPath(hb, hi); g.DrawPath(hp, hi); }

                            using (SolidBrush dot = new SolidBrush(items[i].Dot))
                                g.FillEllipse(dot, rx + 11, ry + 13, 7, 7);
                            g.DrawString(items[i].Label, f, ink, rx + 28, ry + 8, StringFormat.GenericTypographic);
                        }
                    }
                }
                Present(bmp, Left, Top);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float ly = e.Y / s - Glass.PAD - PAD_IN;
            int idx = (int)Math.Floor(ly / ROW_H);
            if (idx < 0 || idx >= items.Count || e.X / s < Glass.PAD || e.X / s > Glass.PAD + W) idx = -1;
            if (idx != hot) { hot = idx; RenderMenu(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int pick = hot;
            Close();
            if (e.Button == MouseButtons.Left && pick >= 0 && pick < items.Count && items[pick].Run != null)
                items[pick].Run();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    MascotOrbWindow orb;
    MascotMenuWindow orbMenu;
    readonly Timer orbTimer = new Timer();
    readonly Stopwatch orbClock = new Stopwatch();
    readonly float[] orbVoiceBands = new float[12];
    bool thinking, chatStandby;
    DateTime speakUntil, happyUntil = DateTime.MinValue;
    double lastOrbClickMs = -10000;
    float orbLookX, orbLookY;
    int orbTick, orbState = -1;
    EventWaitHandle thinkingSignal;

    void PulseOrb(Color color, bool happy = false, int sparks = 8)
    {
        if (happy) happyUntil = DateTime.UtcNow.AddMilliseconds(1500);
        if (!orbClock.IsRunning) return;
        float c = DialogPainter.ORB / 2f;
        SkyMotion.Burst(c, c, orbClock.Elapsed.TotalMilliseconds, color, sparks);
    }

    void OpenSettingsApp()
    {
        try
        {
            string root = Path.GetDirectoryName(voiceDir);
            string exe = Path.Combine(root, "FridaySettings.exe");
            if (File.Exists(exe)) { Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = root }); return; }
            string vbs = Path.Combine(root, "friday-settings.vbs");
            if (File.Exists(vbs)) Process.Start(new ProcessStartInfo("wscript.exe", "\"" + vbs + "\"") { WorkingDirectory = root });
        }
        catch (Exception e) { Log("settings: " + e.Message); }
    }

    void OnOrbLeftClick()
    {
        lastOrbClickMs = orbClock.Elapsed.TotalMilliseconds;
        PulseOrb(SkyTheme.SkyTop, false, 7);
        Listen();
    }

    void OnOrbRightClick()
    {
        lastOrbClickMs = orbClock.Elapsed.TotalMilliseconds;
        SkyMotion.AddRipple(DialogPainter.ORB / 2f, DialogPainter.ORB / 2f, orbClock.Elapsed.TotalMilliseconds, SkyTheme.BubbleMine);
        if (orbMenu != null && !orbMenu.IsDisposed) { orbMenu.Close(); orbMenu = null; }
        orbMenu = new MascotMenuWindow(scale);
        if (chatting)
            orbMenu.AddItem(chatStandby ? "Bangunkan Obrolan" : "Keluar Mode Bicara", SkyTheme.BubbleMine,
                            () => { if (chatStandby) Listen(); else EndChat(true); });
        else
            orbMenu.AddItem("Mulai Mode Bicara", SkyTheme.BubbleMine, () => StartChat());
        orbMenu.AddItem("Kotak Ketik", SkyTheme.SkyTop, () => ShowTypeBox());
        orbMenu.AddItem("Putar Briefing", SkyTheme.MintGood, () => { if (dialog == null) Greet(); });
        orbMenu.AddItem(quiet ? "Nyalakan Suara" : "Mode Senyap", SkyTheme.SunWarn, () =>
        {
            quiet = !quiet;
            DisplayMessage(quiet ? "Silent mode on" : "Voice enabled", quiet ? SkyTheme.SunWarn : SkyTheme.MintGood);
        });
        orbMenu.AddItem("Pengaturan Friday", SkyTheme.BlushAccent, () => OpenSettingsApp());
        orbMenu.OpenNear(orb != null ? orb.Bounds : Screen.PrimaryScreen.WorkingArea);
    }

    void StartOrb()
    {
        if (Setting("orb", "true").ToLowerInvariant() == "false") return;
        MascotAvatar.EnsureAssets(Path.GetDirectoryName(voiceDir));
        orb = new MascotOrbWindow();
        orb.LeftClicked += () => Post(OnOrbLeftClick);
        orb.RightClicked += () => Post(OnOrbRightClick);
        orb.Show();
        orbClock.Start();
        orbTimer.Interval = 33;
        orbTimer.Tick += (s, e) => DrawOrb();
        orbTimer.Start();
    }

    void DrawOrb()
    {
        double nowMs = orbClock.Elapsed.TotalMilliseconds;
        int state = thinking ? 2
                  : listening ? 1
                  : DateTime.UtcNow < speakUntil ? 3
                  : DateTime.UtcNow < happyUntil ? 4
                  : (chatting && chatStandby) ? 5 : 0;

        orbTick++;
        bool activeFx = SkyMotion.HasActiveEffects(nowMs) || (nowMs - lastOrbClickMs < 360) || (orb != null && orb.Hovered);
        if (state == 0 && orbState == 0 && !activeFx && orbTick % 3 != 0) return;     // diam: hemat CPU tapi mata tetap hidup
        orbState = state;

        // Sembunyi saat video atau game layar penuh
        if (orbTick % 8 == 0) covered = Fullscreen();
        string orbMode = Setting("orb", "auto").ToLowerInvariant();
        bool showIdle = orbMode == "always" || (chatting && chatStandby) || activeFx;
        if (state == 0 && (covered || !showIdle)) { orb.Visible = false; return; }
        if (!orb.Visible) orb.Visible = true;

        float left = countdown.Enabled
            ? (float)Math.Max(0, (countdownEnd - DateTime.UtcNow).TotalMilliseconds / countdown.Interval) : -1f;

        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        int size = (int)(DialogPainter.ORB * scale);
        int x = Setting("orb_position", "right") == "left" ? area.Left + 6 : area.Right - size - 6;
        int y = area.Bottom - size - 6;

        // Arah lirikan mata halus mengikuti kursor di layar
        Point cur = Cursor.Position;
        float dx = (cur.X - (x + size / 2f)) / 240f;
        float dy = (cur.Y - (y + size / 2f)) / 200f;
        if (dx < -1f) dx = -1f; else if (dx > 1f) dx = 1f;
        if (dy < -1f) dy = -1f; else if (dy > 1f) dy = 1f;
        orbLookX += (dx - orbLookX) * 0.25f;
        orbLookY += (dy - orbLookY) * 0.25f;

        float rms; byte vState;
        float voiceLevel = SkyMotion.TryReadVoiceMeter(orbVoiceBands, out rms, out vState)
            ? Math.Min(1f, rms * 4.5f) : 0f;

        double clickAge = nowMs - lastOrbClickMs;
        using (Bitmap image = DialogPainter.Orb(state, nowMs, scale, left, hot || lowBattery,
                                                orbLookX, orbLookY, orb.Hovered, clickAge, voiceLevel))
            orb.Present(image, x, y);

        if (orbTick % 90 == 0)      // jaga tetap paling atas
            SetWindowPos(orb.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    // data = "judul\tartis\tposisi\tdurasi\tstatus", dikirim friday_ears.py
    void TellPlaying(string data)
    {
        if (data == "!")
        {
            Answer("Media unavailable", "I need the media package.", "sun", "Install paket winrt dulu");
            return;
        }
        if (data == "?")
        {
            Answer("Media timeout", "Windows media did not respond.", "sun", "Coba lagi, cek friday.log");
            return;
        }
        string[] part = data.Split('\t');
        if (part.Length < 5 || part[0].Length == 0)
        {
            Answer("Nothing playing", "Nothing is playing.", "sun", "No song is playing");
            return;
        }

        MediaInfo info = new MediaInfo();
        info.Title = part[0];
        info.Artist = part[1];
        double.TryParse(part[2], NumberStyles.Float, CultureInfo.InvariantCulture, out info.Position);
        double.TryParse(part[3], NumberStyles.Float, CultureInfo.InvariantCulture, out info.Duration);
        info.Playing = part[4] == "1";
        try
        {
            string art = Path.Combine(Path.GetDirectoryName(voiceDir), "friday_art.bin");
            if (File.Exists(art))
                using (MemoryStream stream = new MemoryStream(File.ReadAllBytes(art)))
                using (Image picture = Image.FromStream(stream))
                    info.Art = new Bitmap(picture);
            info.PickColors();
        }
        catch (Exception e) { Log("sampul: " + e.Message); }

        nextMedia = info;
        ShowCard(info.Title, info.Title + (info.Artist.Length > 0 ? ", by " + info.Artist : "") + ".",
                 new InfoLine[] { new InfoLine(), new InfoLine() });
        dialogTotal = Math.Max(dialogTotal, 10000);
    }

    // ---------- TERMINAL ----------
    void OpenShell(string name)
    {
        ProcessStartInfo info = new ProcessStartInfo(
            name == "terminal" ? "wt.exe" : name == "cmd" ? "cmd.exe" : "powershell.exe");
        info.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try
        {
            Process.Start(info);
            DisplayMessage("Opening " + name, Color.White);
        }
        catch (Exception e)
        {
            Log("open " + name + ": " + e.Message);
            DisplayMessage("Can't open that", Color.FromArgb(255, 59, 48));
        }
    }

    // ---------- KONFIRMASI ----------
    string pending;
    DateTime pendingUntil;
    Action afterSpeech;

    void Later(int ms, Action action)
    {
        if (action == null) return;
        Timer t = new Timer();
        t.Interval = Math.Max(1, ms);
        t.Tick += (s, e) => { t.Stop(); t.Dispose(); action(); };
        t.Start();
    }

    // Tanya dulu, lalu langsung dengarkan jawabannya tanpa perlu memanggil lagi
    void Ask(string action, string question)
    {
        pending = action;
        pendingUntil = DateTime.UtcNow.AddSeconds(30);
        afterSpeech = () => { if (pending != null && earsReady && !listening) pttSignal.Set(); };
        Answer(question, question + " Say yes or no.", "clock", "Say yes or no");
    }

    void Confirm()
    {
        string action = pending;
        pending = null;
        if (action == null || DateTime.UtcNow > pendingUntil) return;

        if (action == "chat") { StartChat(); return; }

        if (action == "offer")
        {
            nextTry[offerKey] = DateTime.Today.AddDays(1);
            offerYes();
            return;
        }

        if (action == "sleep") Application.SetSuspendState(PowerState.Suspend, false, false);
        else
        {
            Open("shutdown", (action == "restart" ? "/r" : "/s") + " /t 15");
            Answer(action == "restart" ? "Restarting" : "Shutting down", "In fifteen seconds. Say cancel to stop.",
                   "clock", "Say: cancel shutdown");
        }
    }

    void Cancel()
    {
        bool declined = pending == "offer" && DateTime.UtcNow < pendingUntil;
        pending = null;
        ProcessStartInfo info = new ProcessStartInfo("shutdown", "/a");     // tidak apa-apa kalau tidak ada jadwal
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        try { Process.Start(info); }
        catch (Exception) { }
        if (declined) DeclineOffer();
        else DisplayMessage("Cancelled", Color.White);
    }

    // ---------- PERINGATAN OTOMATIS ----------
    readonly Timer watchTimer = new Timer();
    bool hot, lowBattery, covered, checking;
    int ramHigh, heatHigh;
    DateTime countdownEnd, ramWarned, heatWarned, diskWarned, classWarned;

    void Watch()
    {
        PowerStatus power = SystemInformation.PowerStatus;
        lowBattery = power.PowerLineStatus != PowerLineStatus.Online && power.BatteryLifePercent * 100 <= LOW_BATTERY;
        bool free = !listening && !covered && dialog == null;

        // Pengingat 15 menit sebelum kelas
        if (free && !Proactive)
            foreach (Lesson l in Lessons(DateTime.Today))
            {
                double minutes = (l.At - DateTime.Now).TotalMinutes;
                if (minutes <= 0 || minutes > 15 || classWarned == l.At) continue;
                classWarned = l.At;
                Answer("Class soon", l.Name + " starts in " + (int)Math.Ceiling(minutes) + " minutes.",
                       "clock", Describe(l));
                return;
            }

        if (checking || Setting("alerts", "true").ToLowerInvariant() == "false") return;
        checking = true;
        ThreadPool.QueueUserWorkItem(state =>
        {
            int zone = ThermalZone();
            MEMORY memory = new MEMORY();
            memory.Length = (uint)Marshal.SizeOf(typeof(MEMORY));
            GlobalMemoryStatusEx(ref memory);
            double freeGb = double.MaxValue;
            try { freeGb = new DriveInfo("C:\\").AvailableFreeSpace / 1073741824.0; }
            catch (IOException) { }

            Post(() =>
            {
                checking = false;
                hot = zone >= 85;
                heatHigh = hot ? heatHigh + 1 : 0;              // tiga kali berturut-turut = 3 menit
                ramHigh = memory.Load >= 92 ? ramHigh + 1 : 0;
                if (listening || covered || dialog != null) return;

                TimeSpan gap = TimeSpan.FromMinutes(30);
                if (heatHigh >= 3 && DateTime.UtcNow - heatWarned > gap)
                {
                    heatWarned = DateTime.UtcNow;
                    Answer("Running hot", "Your laptop is running hot.", "temp", "Temperature " + zone + "\u00B0C");
                }
                else if (ramHigh >= 3 && DateTime.UtcNow - ramWarned > gap)
                {
                    ramWarned = DateTime.UtcNow;
                    Answer("Memory almost full", "Memory is almost full.", "ram", "RAM at " + memory.Load + "%");
                }
                else if (freeGb < 10 && DateTime.UtcNow - diskWarned > TimeSpan.FromHours(6))
                {
                    diskWarned = DateTime.UtcNow;
                    Answer("Disk almost full", "Drive C is almost full.", "disk", "C: " + (int)freeGb + " GB free");
                }
            });
        });
    }

    // ---------- HEALTH CHECK ----------
    // data = "nama mic\tpaket yang kurang\tsisa/total RAM GB" dari friday_ears.py; kosong kalau lewat hotkey
    void TellHealth(string data)
    {
        string[] part = data.Split('\t');
        bool alive = earsReady && ears != null && !ears.HasExited;
        MEMORY memory = new MEMORY();
        memory.Length = (uint)Marshal.SizeOf(typeof(MEMORY));
        double freeGb = GlobalMemoryStatusEx(ref memory) ? memory.Free / 1073741824.0 : -1;
        bool lowRam = freeGb >= 0 && freeGb < 2;
        int missing = 0;
        var folders = Section("folders");
        if (folders != null)
            foreach (var pair in folders)
                if (pair.Key != "semester" && !Directory.Exists(Convert.ToString(pair.Value).Replace('/', '\\'))) missing++;
        int lessons = 0;
        for (int i = 0; i < 7; i++) lessons += Lessons(DateTime.Today.AddDays(i)).Count;

        var rows = new System.Collections.Generic.List<string>();
        rows.Add("cpu"); rows.Add(alive ? "Ears: running" : "Ears: not running");
        if (data.Length > 0)
        {
            rows.Add("sun"); rows.Add("Mic: " + (part[0].Length > 0 ? Short(part[0], 30) : "not found"));
            string lack = part.Length > 1 ? part[1] : "";
            rows.Add("ram"); rows.Add(lack.Length > 0 ? "Missing: " + Short(lack, 28) : "Packages: complete");
        }
        rows.Add("disk"); rows.Add(configBroken ? "config.json: error" : "config.json: OK");
        rows.Add("folder"); rows.Add(missing == 0 ? "Folders: all found" : "Folders: " + missing + " not found");
        rows.Add("clock"); rows.Add(lessons == 0 ? "Schedule: empty" : "Schedule: " + lessons + " per week");
        if (freeGb >= 0) { rows.Add("ram"); rows.Add("RAM free: " + freeGb.ToString("0.0") + " GB" + (lowRam ? " (low)" : "")); }

        bool fine = alive && !configBroken && missing == 0 && !lowRam &&
                    (data.Length == 0 || (part[0].Length > 0 && (part.Length < 2 || part[1].Length == 0)));
        Answer(fine ? "All good" : "Needs attention", fine ? "Everything looks good." : "Something needs attention.",
               rows.ToArray());
        dialogTotal = Math.Max(dialogTotal, 12000);
    }

    // ---------- LAYAR PENUH ----------
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT rect);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);

    static bool Fullscreen()
    {
        IntPtr window = GetForegroundWindow();
        string kind = ForegroundClass();
        if (window == IntPtr.Zero || IsZoomed(window) || kind == "Progman" || kind == "WorkerW") return false;
        RECT r;
        if (!GetWindowRect(window, out r)) return false;
        Rectangle screen = Screen.PrimaryScreen.Bounds;
        return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
    }

    // ---------- MONITOR PC ----------
    [StructLayout(LayoutKind.Sequential)]
    struct MEMORY
    {
        public uint Length, Load;
        public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, Extended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORY status);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    static int CpuLoad()
    {
        long idle1, kernel1, user1, idle2, kernel2, user2;
        GetSystemTimes(out idle1, out kernel1, out user1);
        Thread.Sleep(600);
        GetSystemTimes(out idle2, out kernel2, out user2);
        long total = (kernel2 - kernel1) + (user2 - user1);
        return total <= 0 ? 0 : (int)(100 * (total - (idle2 - idle1)) / total);
    }

    // Sensor zona panas bawaan Windows (tanpa admin); -1 kalau tidak ada
    static int ThermalZone()
    {
        int hottest = -1;
        try
        {
            var category = new PerformanceCounterCategory("Thermal Zone Information");
            foreach (string name in category.GetInstanceNames())
                using (var counter = new PerformanceCounter(category.CategoryName, "Temperature", name, true))
                {
                    int celsius = (int)Math.Round(counter.NextValue() - 273.15);
                    if (celsius > 0 && celsius < 125 && celsius > hottest) hottest = celsius;
                }
        }
        catch (Exception) { }
        return hottest;
    }

    static int GpuTemperature()
    {
        try
        {
            ProcessStartInfo info = new ProcessStartInfo("nvidia-smi", "--query-gpu=temperature.gpu --format=csv,noheader");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            using (Process p = Process.Start(info))
            {
                string first = p.StandardOutput.ReadLine();
                p.WaitForExit(3000);
                int value;
                return int.TryParse(first, out value) ? value : -1;
            }
        }
        catch (Exception) { return -1; }        // tidak punya GPU NVIDIA
    }

    static InfoLine Meter(string icon, string text, float value)
    {
        InfoLine line = new InfoLine();
        line.Icon = icon;
        line.Text = text;
        line.HasMeter = true;
        line.Meter = value;
        return line;
    }

    void TellSystem()
    {
        DisplayMessage("Checking system", Color.White);
        ThreadPool.QueueUserWorkItem(state =>
        {
            int cpu = CpuLoad(), zone = ThermalZone(), gpu = GpuTemperature();
            MEMORY memory = new MEMORY();
            memory.Length = (uint)Marshal.SizeOf(typeof(MEMORY));
            GlobalMemoryStatusEx(ref memory);

            var lines = new System.Collections.Generic.List<InfoLine>();
            string speech = "CPU at " + cpu + " percent, memory at " + memory.Load + " percent.";
            if (zone >= 0)
            {
                lines.Add(Meter("temp", "Laptop " + zone + "\u00B0C", zone / 100f));
                speech += " Temperature " + zone + " degrees.";
            }
            else speech += " I can't read the temperature.";
            if (gpu >= 0) lines.Add(Meter("temp", "GPU " + gpu + "\u00B0C", gpu / 100f));
            lines.Add(Meter("cpu", "CPU " + cpu + "%", cpu / 100f));
            double gb = 1024.0 * 1024 * 1024;
            lines.Add(Meter("ram", "RAM " + ((memory.Total - memory.Free) / gb).ToString("0.0", CultureInfo.InvariantCulture) +
                            " / " + (memory.Total / gb).ToString("0", CultureInfo.InvariantCulture) + " GB", memory.Load / 100f));
            foreach (string root in new string[] { "C:\\", "D:\\" })
            {
                try
                {
                    DriveInfo d = new DriveInfo(root);
                    lines.Add(Meter("disk", root.Substring(0, 2) + " " + (int)(d.AvailableFreeSpace / gb) + " GB free",
                                    1f - (float)d.AvailableFreeSpace / d.TotalSize));
                }
                catch (IOException) { }
            }

            string title = zone >= 85 || cpu >= 90 || memory.Load >= 90 ? "Running hot" : "System is fine";
            Post(() => ShowCard(title, speech, lines.ToArray()));
        });
    }

    // ---------- FOLDER & HOTKEY ----------
    static System.Collections.Generic.Dictionary<int, string> hotkeys =
        new System.Collections.Generic.Dictionary<int, string>();
    DateTime lastHotkey;

    // "ctrl+alt+5" -> kode tombol; hanya huruf dan angka
    static void LoadHotkeys()
    {
        object value;
        var map = config.TryGetValue("hotkeys", out value)
            ? value as System.Collections.Generic.Dictionary<string, object> : null;
        if (map == null) return;
        foreach (var pair in map)
        {
            string key = pair.Key.ToLowerInvariant().Replace(" ", "");
            if (!key.StartsWith("ctrl+alt+") || key.Length != 10 || !char.IsLetterOrDigit(key[9])) continue;
            hotkeys[char.ToUpperInvariant(key[9])] = Convert.ToString(pair.Value);
        }
    }

    // "semester:5" memakai pola "semester"; lainnya nama di "folders"
    void OpenFolder(string name)
    {
        string number = "";
        if (name.StartsWith("semester:")) { number = name.Substring(9); name = "semester"; }

        object value, entry = null;
        var folders = config.TryGetValue("folders", out value)
            ? value as System.Collections.Generic.Dictionary<string, object> : null;
        if (folders != null) folders.TryGetValue(name, out entry);
        string path = Convert.ToString(entry).Replace("{n}", number).Replace('/', '\\');

        if (path.Length == 0 || !Directory.Exists(path))
        {
            DisplayMessage("Folder not found", Color.FromArgb(255, 159, 10));
            Log("folder '" + name + "' tidak ada: " + path);
            return;
        }
        if (Open("explorer.exe", "\"" + path + "\""))
            DisplayMessage("Opening " + Path.GetFileName(path.TrimEnd('\\')), Color.White);
    }

    void ShowHelp()
    {
        Answer("What I can do", "Here is what I can do.",
            "sun", "next, pause, volume, what's playing",
            "clock", "next tab, scroll down, show desktop",
            "flag", "add deadline, any deadlines",
            "clock", "focus mode, remind me in ten",
            "sun", "time, weather, battery, brief me",
            "flag", "study mode, notes, health check");
        dialogTotal = Math.Max(dialogTotal, 14000);
    }

    void SayGoodbye()
    {
        string report = focusDone == 0 ? "No focus sessions this run"
            : focusDone + (focusDone == 1 ? " focus session done" : " focus sessions done");
        Answer("Goodbye, " + USER_NAME, "Goodbye, " + USER_NAME + ". " + report + ".", "clock", report);
        Timer exit = new Timer();
        exit.Interval = 6000;
        exit.Tick += (s, e) => { exit.Stop(); exit.Dispose(); Close(); };
        exit.Start();
    }

    void TellTime()
    {
        DateTime now = DateTime.Now;
        CultureInfo en = CultureInfo.InvariantCulture;
        string time = now.ToString("h:mm tt", en);
        Answer(time, "It's " + time + ".", "clock", now.ToString("dddd, MMMM d", en));
    }

    void TellBattery()
    {
        PowerStatus power = SystemInformation.PowerStatus;
        int percent = (int)Math.Round(power.BatteryLifePercent * 100);
        string state = power.PowerLineStatus == PowerLineStatus.Online ? "Plugged in" : "On battery";
        Answer("Battery " + percent + "%", "Battery at " + percent + " percent.", "battery", state + " - " + percent + "%");
    }

    void TellWeather()
    {
        DisplayMessage("Checking weather", Color.White);
        ThreadPool.QueueUserWorkItem(state =>
        {
            int degrees, chance;
            bool ok = Weather(out degrees, out chance);
            Post(() =>
            {
                if (ok)
                    Answer(degrees + "\u00B0C", "It's " + degrees + " degrees, with a " + chance + " percent chance of rain.",
                           chance >= 50 ? "rain" : "sun", chance + "% chance of rain");
                else
                    Answer("No weather", "I can't reach the weather service.", "sun", "Check your connection");
            });
        });
    }

    void TellDeadlines()
    {
        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "tugas.txt");
        var rows = new System.Collections.Generic.List<string>();
        string speech = "";
        int count = 0;

        if (File.Exists(file))
            foreach (string line in File.ReadAllLines(file))
            {
                string[] item = line.Split('|');
                DateTime date;
                if (item.Length < 2 || !DateTime.TryParseExact(item[0].Trim(), "yyyy-MM-dd",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) continue;
                int days = (date - DateTime.Today).Days;
                if (days < 0 || days > 7) continue;

                string task = item[1].Trim();
                string when = days == 0 ? "today" : days == 1 ? "tomorrow" : "in " + days + " days";
                count++;
                if (count > 4) continue;                // kartu muat empat baris
                rows.Add("flag");
                rows.Add((task.Length > 24 ? task.Substring(0, 21) + "..." : task) + " - " + when);
                speech += " " + task + ", " + when + ".";
            }

        if (count == 0) Answer("All clear", "Nothing is due this week.", "flag", "No deadlines this week");
        else Answer(count + " due this week", "You have " + count + " due this week." + speech, rows.ToArray());
    }

    void StartTimer(int minutes, bool isFocus)
    {
        countdown.Stop();
        focus = false;
        string what = isFocus ? "Focus mode" : "Timer set";
        Answer(what, what + ", " + minutes + " minutes.", "clock", minutes + " minutes");
        focus = isFocus;
        countdown.Interval = minutes * 60000;
        countdownEnd = DateTime.UtcNow.AddMinutes(minutes);
        countdown.Start();
    }

    // Catatan untuk mencari masalah: friday.log di folder script
    static void Log(string text)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(voiceDir), "friday.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
        }
        catch (IOException) { }
    }

    static void MediaKey(byte key)
    {
        keybd_event(key, 0, 1, UIntPtr.Zero);       // tekan
        keybd_event(key, 0, 1 | 2, UIntPtr.Zero);   // lepas
    }
}
