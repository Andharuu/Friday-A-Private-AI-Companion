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

public partial class ClipboardOverlay : Form
{


    // ---------- SETTINGS (ukuran dalam px pada skala 100%) ----------
    const int BOTTOM_MARGIN = 72;   // jarak dari atas taskbar, besarkan = makin naik
    const int SLIDE         = 10;   // jarak geser saat muncul
    const int FADE_IN_MS    = 160;
    const int HOLD_MS       = 900;
    const int FADE_OUT_MS   = 220;

    // ---------- WIN32 ----------
    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc cb, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dstDc, ref POINT dst, ref SIZE size,
        IntPtr srcDc, ref POINT src, int key, ref BLENDFUNCTION blend, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern int CountClipboardFormats();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder name, int max);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder result, int length, IntPtr callback);

    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool LockWorkStation();

    // ---------- STATE ----------
    static string ASSISTANT_NAME = "Friday";
    static string VOICE = "en-GB-SoniaNeural";
    static string LATITUDE = "-7.2575", LONGITUDE = "112.7521";   // diganti lewat config.json
    InfoLine[] dialog;              // terisi hanya saat dialog sapaan tampil
    string dialogTitle = "";
    int dialogTotal, dialogAudio;
    Bitmap backdrop;
    bool briefingBusy;
    static string voiceDir = "";
    static string USER_NAME = "Andharu";
    const int LOW_BATTERY = 20;
    readonly Timer statusTimer = new Timer();
    readonly Timer greetTimer = new Timer();
    readonly SpeechSynthesizer voice = new SpeechSynthesizer();
    EventWaitHandle agentSignal;
    PowerLineStatus lastPower;
    bool lowWarned, fullWarned, lastWifi;
    int holdMs = HOLD_MS;
    IntPtr hook = IntPtr.Zero;
    HookProc callback;
    readonly Timer animTimer = new Timer();
    readonly Stopwatch clock = new Stopwatch();
    bool ctrlC, ctrlX, ctrlV, ctrlZ, ctrlY, exitRequested;
    readonly Timer clipTimer = new Timer();
    readonly System.Collections.Generic.List<FileSystemWatcher> watchers =
        new System.Collections.Generic.List<FileSystemWatcher>();
    DateTime lastCutKey = DateTime.MinValue;
    DateTime lastDeleteToast = DateTime.MinValue;
    DateTime permanentUntil = DateTime.MinValue;

    IntPtr hBitmap = IntPtr.Zero;
    Size bmpSize;
    int baseX, baseY;
    float scale = 1f;

    public ClipboardOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;

        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            scale = g.DpiX / 96f;

        animTimer.Interval = 15;
        animTimer.Tick += (s, e) => Animate();

        // Beberapa aplikasi menulis clipboard berkali-kali, jadi tunggu sebentar
        clipTimer.Interval = 80;
        clipTimer.Tick += (s, e) => { clipTimer.Stop(); OnClipboardChanged(); };

        try { voice.SelectVoiceByHints(VoiceGender.Female); }     // cadangan saat offline
        catch (Exception) { }
        StartWatchers();
        StartStatus();

        callback = KeyboardCallback;
        hook = SetWindowsHookEx(13, callback, IntPtr.Zero, 0);   // WH_KEYBOARD_LL

        if (hook == IntPtr.Zero)
            throw new Exception("Keyboard hook installation failed.");
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            // LAYERED | TRANSPARENT (click-through) | TOOLWINDOW | NOACTIVATE | TOPMOST
            cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8;
            return cp;
        }
    }

    // ---------- CONFIG ----------
    static System.Collections.Generic.Dictionary<string, object> config =
        new System.Collections.Generic.Dictionary<string, object>();
    static bool configBroken;

    static void LoadConfig(string folder)
    {
        string file = Path.Combine(folder, "config.json");
        if (!File.Exists(file)) return;
        try
        {
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            config = json.Deserialize<System.Collections.Generic.Dictionary<string, object>>(File.ReadAllText(file));
        }
        catch (Exception) { configBroken = true; return; }     // pakai bawaan

        ASSISTANT_NAME = Setting("assistant_name", ASSISTANT_NAME);
        USER_NAME = Setting("user_name", USER_NAME);
        VOICE = Setting("voice", VOICE);
        LATITUDE = Setting("latitude", LATITUDE);
        LONGITUDE = Setting("longitude", LONGITUDE);
        LoadHotkeys();
    }

    static string Setting(string key, string fallback)
    {
        object value;
        if (!config.TryGetValue(key, out value) || value == null) return fallback;
        string text = Convert.ToString(value, CultureInfo.InvariantCulture);
        return text.Length > 0 ? text : fallback;
    }

    // Jalankan aplikasi yang terdaftar di "apps"
    bool OpenApp(string name, string extra)
    {
        object apps, entry;
        var list = config.TryGetValue("apps", out apps)
            ? apps as System.Collections.Generic.Dictionary<string, object> : null;
        if (list == null || !list.TryGetValue(name, out entry))
        {
            DisplayMessage("No app: " + name, Color.FromArgb(255, 159, 10));
            return false;
        }
        var app = entry as System.Collections.Generic.Dictionary<string, object>;
        object path, args;
        if (app == null || !app.TryGetValue("path", out path)) return false;
        app.TryGetValue("args", out args);
        return Open(Convert.ToString(path), (Convert.ToString(args) + " " + extra).Trim());
    }
}
