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
    // ---------- PERINTAH SUARA (didengar oleh friday_ears.py) ----------
    EventWaitHandle listenSignal, commandSignal, pttSignal;
    Process ears;
    bool listening, earsReady;
    readonly Timer listenTimeout = new Timer();
    readonly Timer countdown = new Timer();
    bool focus, quiet;

    // ---------- VOLUME (dikecilkan selama mendengar) ----------
    const float DUCK_LEVEL = 0.10f;     // 10% dari volume penuh
    float savedVolume = -1f;

    void Duck()
    {
        try
        {
            IAudioEndpointVolume speaker = Speaker();
            float now;
            speaker.GetMasterVolumeLevelScalar(out now);
            if (savedVolume >= 0 || now <= DUCK_LEVEL) return;
            savedVolume = now;
            Guid context = Guid.Empty;
            speaker.SetMasterVolumeLevelScalar(DUCK_LEVEL, ref context);
        }
        catch (Exception e) { Log("volume: " + e.Message); }
    }

    void Unduck()
    {
        if (savedVolume < 0) return;
        try
        {
            Guid context = Guid.Empty;
            Speaker().SetMasterVolumeLevelScalar(savedVolume, ref context);
        }
        catch (Exception e) { Log("volume: " + e.Message); }
        savedVolume = -1f;
    }

    static IAudioEndpointVolume Speaker()
    {
        IMMDeviceEnumerator devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice device;
        devices.GetDefaultAudioEndpoint(0, 1, out device);      // output, multimedia
        Guid id = typeof(IAudioEndpointVolume).GUID;
        object volume;
        device.Activate(ref id, 23, IntPtr.Zero, out volume);
        return (IAudioEndpointVolume)volume;
    }

    // ---------- DENGAR ----------
    void StartEars()
    {
        earsStartedOnce = true;
        listenSignal = Signal("Friday_Listen", OnListening);
        commandSignal = Signal("Friday_Command", OnCommand);
        thinkingSignal = Signal("Friday_Thinking", () =>
        {
            if (listening) thinking = true;
            if (chatting) ChatStatus("Berpikir...");
        });
        pttSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Friday_PTT");

        busySignal = new EventWaitHandle(false, EventResetMode.ManualReset, "Friday_Busy");
        busyTimer.Tick += (s, e) => { busyTimer.Stop(); busySignal.Reset(); };

        // Kalau Python tidak menjawab, kembalikan volume
        listenTimeout.Interval = 20000;
        listenTimeout.Tick += (s, e) => { listenTimeout.Stop(); listening = false; thinking = false; Unduck(); };

        countdown.Tick += (s, e) =>
        {
            countdown.Stop();
            if (focus) { focusDone++; Record("focus"); }
            focus = false;
            Answer("Time is up", "Time is up.", "clock", "Your timer has finished");
        };

        reminderTimer.Interval = 40000;          // cek pertama setelah sapaan selesai
        reminderTimer.Tick += (s, e) => { reminderTimer.Interval = 1800000; RemindTomorrow(); };
        if (!Proactive) reminderTimer.Start();  // kalau proaktif, diurus Proactive.cs
        StartProactive();
        watchTimer.Interval = 60000;
        watchTimer.Tick += (s, e) => Watch();
        watchTimer.Start();
        if (configBroken) DisplayMessage("config.json error", Color.FromArgb(255, 59, 48));

        LaunchEars();
        StartWatchdog();
    }

    EventWaitHandle Signal(string name, Action action)
    {
        EventWaitHandle handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        ThreadPool.RegisterWaitForSingleObject(handle, (state, timedOut) => Post(action), null, -1, false);
        return handle;
    }

    // Ctrl+Alt+Space
    void Listen()
    {
        if (File.Exists(TypingFlag)) SetTyping(false);     // kembali ke mode suara
        if (listening) return;
        if (!earsReady || ears == null || ears.HasExited)
        {
            bool restarted = WakeEarsIfDead();
            DisplayMessage(restartingMessage(restarted), Color.FromArgb(255, 159, 10));
            return;
        }
        pttSignal.Set();
    }

    string restartingMessage(bool restarted)
    {
        return restarted ? "Starting ears, tunggu sebentar..." : "Loading ears, tunggu sebentar...";
    }

    void OnListening()
    {
        listening = true;
        thinking = false;
        speakUntil = DateTime.MinValue;
        answerId++;                             // batalkan suara jawaban yang masih disiapkan
        busyTimer.Stop();
        busySignal.Reset();
        mciSendString("stop jarvis", null, 0, IntPtr.Zero);
        voice.SpeakAsyncCancelAll();
        if (dialog != null) { animTimer.Stop(); dialog = null; Hide(); }
        Duck();
        listenTimeout.Stop();
        listenTimeout.Start();
        PulseOrb(SkyTheme.BubbleMine, false, 6);
        if (chatting) ChatStatus("Mendengarkan...");
        else DisplayMessage("Listening...", Color.FromArgb(0, 200, 255));
    }

    void OnCommand()
    {
        string message;
        try { message = File.ReadAllText(Path.Combine(Path.GetDirectoryName(voiceDir), "friday_cmd.txt")).Trim(); }
        catch (IOException) { return; }

        // Transkrip draf langsung dikirim selagi pengguna masih berbicara: jangan matikan state listening
        if (message.StartsWith("hearing:"))
        {
            if (chatting && chatWindow != null) chatWindow.SetHearing(message.Substring(8));
            return;
        }

        listenTimeout.Stop();
        listening = false;
        thinking = false;
        Unduck();

        if (off) return;
        if (message == "chatoff") { EndChat(false); return; }
        // standby: jendela obrolan disembunyikan, isinya tetap; tinggal orb maskot di pojok
        if (message == "standby") { chatStandby = true; if (chatWindow != null) chatWindow.Hide(); return; }
        if (message == "resume") { chatStandby = false; PulseOrb(SkyTheme.SkyTop, false, 6); if (chatting && chatWindow != null) chatWindow.Open(); return; }
        if (message.StartsWith("you:")) { if (chatting && chatWindow != null) { chatWindow.Add(true, message.Substring(4)); ChatStatus("Berpikir..."); } return; }
        if (chatting && message == "idle")
        {
            if (chatWindow != null) chatWindow.SetVoiceState(false, false, false, File.Exists(TypingFlag));
            return;
        }
        if (message.StartsWith("say:")) { SpeakReply(message.Substring(4)); return; }
        if (message == "ready") { earsReady = true; earsFailures = 0; PulseOrb(SkyTheme.MintGood, true, 10); DisplayMessage(ASSISTANT_NAME + " is ready", Color.FromArgb(50, 255, 126)); }
        else if (message == "lowram") DisplayMessage("RAM hampir penuh, tutup aplikasi berat", Color.FromArgb(255, 159, 10));
        else if (message == "error") DisplayMessage("Ears error, cek friday.log", Color.FromArgb(255, 59, 48));
        else if (message == "idle") DisplayMessage("Standby", Color.FromArgb(160, 160, 160));
        else if (message == "done") DisplayMessage("Standby", Color.FromArgb(160, 160, 160));
        else if (message == "nothing") DisplayMessage("Didn't catch that", Color.FromArgb(255, 159, 10));
        else if (message.StartsWith("unknown:")) DisplayMessage("Unknown: " + message.Substring(8), Color.FromArgb(255, 159, 10));
        else
        {
            bool question = message == "time" || message == "battery" || message == "weather" ||
                            message == "deadlines" || message == "brief me" || message.StartsWith("remind") ||
                            message == "focus mode" || message == "stop timer" || message == "talk" ||
                            message.StartsWith("playing:") || message.StartsWith("folder:") || message == "system" || message == "help" || message == "start coding" ||
                            message == "goodbye" || message == "later" || message.StartsWith("add:") || message == "lets talk" || message == "type box";
            if (!question) DisplayMessage("Heard: " + message, Color.FromArgb(50, 255, 126));
            PulseOrb(SkyTheme.MintGood, true, 8);
            if (message != "confirm" && message != "cancel" && message != "later") pending = null;
            Record(message.Split(':')[0]);
            Execute(message);
        }
    }

    void Execute(string command)
    {
        const byte CTRL = 0x11, SHIFT = 0x10, ALT = 0x12, WIN = 0x5B, TAB = 0x09;
        if (command.StartsWith("open:")) { OpenApp(command.Substring(5), ""); return; }
        if (command == "system") { TellSystem(); return; }
        if (command.StartsWith("volume:")) { SetVolume(int.Parse(command.Substring(7))); return; }
        if (command.StartsWith("brightness:")) { SetBrightness(int.Parse(command.Substring(11))); return; }
        if (command.StartsWith("wifi:")) { TellWifi(command.Substring(5)); return; }
        if (command == "health") { TellHealth(""); return; }
        if (command.StartsWith("health:")) { TellHealth(command.Substring(7)); return; }
        if (command == "remember") { Remember(); return; }
        if (command == "notes") { ReadNotes(); return; }
        if (command.StartsWith("shell:")) { OpenShell(command.Substring(6)); return; }
        if (command.StartsWith("mode:")) { StartMode(command.Substring(5)); return; }
        switch (command)
        {
            case "night light": Open("ms-settings:nightlight", ""); return;
            case "next class": TellNextClass(); return;
            case "classes": TellClasses(DateTime.Today); return;
            case "classes tomorrow": TellClasses(DateTime.Today.AddDays(1)); return;
            case "stats": TellStats(); return;
            case "sleep": Ask("sleep", "Sleep the laptop?"); return;
            case "shutdown": Ask("shutdown", "Shut down?"); return;
            case "restart": Ask("restart", "Restart?"); return;
            case "confirm": Confirm(); return;
            case "cancel": Cancel(); return;
            case "good night": GoodNight(); return;
            case "type box": if (typeBox == null) ShowTypeBox(); return;
            case "lets talk":
                Ask("chat", Setting("talk_close", "true") == "true" ? "I will close your apps. Ready to talk?" : "Ready to talk?");
                return;
            case "later": pending = null; DisplayMessage("Okay, later", Color.White); return;
        }
        if (command.StartsWith("folder:")) { OpenFolder(command.Substring(7)); return; }
        if (command.StartsWith("playing:")) { TellPlaying(command.Substring(8)); return; }
        if (command.StartsWith("window:")) { PickWindow(int.Parse(command.Substring(7))); return; }
        if (command.StartsWith("add:")) { AddDeadline(command.Substring(4)); return; }

        switch (command)
        {
            case "brief me": Greet(); break;
            case "next song": MediaKey(0xB0); break;
            case "previous song": MediaKey(0xB1); break;
            case "play music":                  // satu tombol yang sama (toggle)
            case "pause music": MediaKey(0xB3); break;
            case "volume up": for (int i = 0; i < 5; i++) MediaKey(0xAF); break;     // 10%
            case "volume down": for (int i = 0; i < 5; i++) MediaKey(0xAE); break;
            case "mute": MediaKey(0xAD); break;

            case "next tab": Press(CTRL, TAB); break;
            case "previous tab": Press(CTRL, SHIFT, TAB); break;
            case "close tab": Press(CTRL, 0x57); break;
            case "reopen tab": Press(CTRL, SHIFT, 0x54); break;
            case "switch window": Press(ALT, TAB); break;
            case "show desktop": Press(WIN, 0x44); break;
            case "show windows": Press(WIN, TAB); break;
            case "close window":
                // Di desktop, Alt+F4 memunculkan dialog shutdown
                if (ForegroundClass() == "Progman" || ForegroundClass() == "WorkerW")
                    DisplayMessage("Nothing to close", Color.FromArgb(255, 159, 10));
                else Press(ALT, 0x73);
                break;
            case "minimize": Press(WIN, 0x28); break;
            case "maximize": Press(WIN, 0x26); break;
            case "scroll down": Press(0x22); break;     // Page Down
            case "scroll up": Press(0x21); break;
            case "screenshot": Press(WIN, 0x2C); break; // tersimpan di Pictures\Screenshots

            case "start coding": StartMode("coding"); break;
            case "help": ShowHelp(); break;

            case "open assignments":
                Open("notepad", "\"" + Path.Combine(Path.GetDirectoryName(voiceDir), "tugas.txt") + "\""); break;

            case "time": TellTime(); break;
            case "battery": TellBattery(); break;
            case "weather": TellWeather(); break;
            case "deadlines": TellDeadlines(); break;

            case "focus mode": StartTimer(25, true); break;
            case "remind 5": StartTimer(5, false); break;
            case "remind 10": StartTimer(10, false); break;
            case "remind 30": StartTimer(30, false); break;
            case "stop timer":
                countdown.Stop(); focus = false; Answer("Timer stopped", "Timer stopped.", "clock", "No timer running"); break;

            case "be quiet": quiet = true; voice.SpeakAsyncCancelAll(); break;
            case "talk": quiet = false; Answer("I'm back", "I'm back.", "clock", "Voice is on"); break;
            case "goodbye": SayGoodbye(); break;
            case "lock the computer": Log("LockWorkStation: " + LockWorkStation()); break;
        }
    }

    static string ForegroundClass()
    {
        StringBuilder name = new StringBuilder(64);
        GetClassName(GetForegroundWindow(), name, name.Capacity);
        return name.ToString();
    }

    // Buka Win+Tab (kalau belum), geser ke jendela ke-n, lalu Enter
    void PickWindow(int number)
    {
        bool open = ForegroundClass().Contains("XamlExplorerHost") || ForegroundClass().Contains("MultitaskingView");
        if (!open) Press(0x5B, 0x09);

        int offset;
        int.TryParse(Setting("task_view_offset", "0"), out offset);
        int moves = Math.Max(0, number - 1 + offset);

        Timer step = new Timer();
        step.Interval = open ? 50 : 700;        // tunggu animasi Task View
        step.Tick += (s, e) =>
        {
            step.Interval = 90;
            if (moves-- > 0) { Press(0x27); return; }   // panah kanan
            step.Stop();
            step.Dispose();
            Press(0x0D);
        };
        step.Start();
    }

    // Tekan beberapa tombol bersamaan, lepas dengan urutan terbalik
    static void Press(params byte[] keys)
    {
        foreach (byte key in keys) keybd_event(key, 0, Extended(key), UIntPtr.Zero);
        for (int i = keys.Length - 1; i >= 0; i--)
            keybd_event(keys[i], 0, Extended(keys[i]) | 2, UIntPtr.Zero);
    }

    static uint Extended(byte key)
    {
        return (key >= 0x21 && key <= 0x28) || key == 0x2C || key == 0x5B ? 1u : 0u;
    }

    bool Open(string target, string arguments)
    {
        try { Process.Start(target, arguments); return true; }
        catch (Exception e)
        {
            Log("open " + target + ": " + e.Message);
            DisplayMessage("Can't open that", Color.FromArgb(255, 59, 48));
            return false;
        }
    }

    // ---------- JAWABAN ----------
    int answerId;
    EventWaitHandle busySignal;                 // selama aktif, wake word diabaikan
    readonly Timer busyTimer = new Timer();

    void Busy(int ms)
    {
        if (busySignal == null) return;
        speakUntil = DateTime.UtcNow.AddMilliseconds(ms);
        busySignal.Set();
        busyTimer.Stop();
        busyTimer.Interval = ms + 800;
        busyTimer.Start();
    }

    // Kartu di pojok kanan atas; rows = pasangan ikon dan teks
    void Answer(string title, string speech, params string[] rows)
    {
        InfoLine[] lines = new InfoLine[rows.Length / 2];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = new InfoLine();
            lines[i].Icon = rows[i * 2];
            lines[i].Text = rows[i * 2 + 1];
        }
        ShowCard(title, speech, lines);
    }

    void ShowCard(string title, string speech, InfoLine[] lines)
    {
        if (off) return;
        for (int i = 0; i < lines.Length; i++) lines[i].At = 300 + i * 120;

        int id = ++answerId;
        mciSendString("close jarvis", null, 0, IntPtr.Zero);
        voice.SpeakAsyncCancelAll();
        int guess = speech.Length * 80;
        dialog = null;
        DisplayDialog(title, lines, quiet ? 0 : guess);
        Action then = afterSpeech;
        afterSpeech = null;
        if (quiet) { Later(1500, then); return; }
        Busy(guess + 2000);

        // Suara Friday dibuat di belakang, kartunya sudah tampil duluan
        ThreadPool.QueueUserWorkItem(state =>
        {
            string name = "answer" + (id % 4);
            MakeVoice(name, speech);
            Post(() =>
            {
                if (id != answerId || listening) return;    // sudah ada perintah baru
                int ms = Say(name, speech);
                if (ms <= 0) ms = guess;
                Busy(ms);
                Later(ms + 200, then);
                if (dialog == null) return;
                double now = clock.Elapsed.TotalMilliseconds;
                dialogAudio = (int)now + ms;
                dialogTotal = Math.Max(dialogTotal, dialogAudio + 2500);
            });
        });
    }

    // ---------- VOLUME, KECERAHAN, WI-FI ----------
    void SetVolume(int percent)
    {
        try
        {
            Guid context = Guid.Empty;
            Speaker().SetMasterVolumeLevelScalar(percent / 100f, ref context);
            DisplayMessage("Volume " + percent + "%", Color.White);
        }
        catch (Exception e) { Log("volume: " + e.Message); }
    }

    void SetBrightness(int percent)
    {
        ThreadPool.QueueUserWorkItem(state =>
        {
            bool ok = false;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("powershell",
                    "-NoProfile -Command \"$ErrorActionPreference='Stop'; (Get-WmiObject -Namespace root/wmi " +
                    "-Class WmiMonitorBrightnessMethods).WmiSetBrightness(1," + percent + ")\"");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                using (Process p = Process.Start(info)) ok = p.WaitForExit(8000) && p.ExitCode == 0;
            }
            catch (Exception e) { Log("brightness: " + e.Message); }
            Post(() => DisplayMessage(ok ? "Brightness " + percent + "%" : "Brightness not supported",
                                      ok ? Color.White : Color.FromArgb(255, 159, 10)));
        });
    }

    void TellWifi(string result)
    {
        if (result == "!") DisplayMessage("Wi-Fi control failed", Color.FromArgb(255, 159, 10));
        else DisplayMessage("Wi-Fi " + result, Color.White);
    }

    // ---------- BRIEFING ----------
    void Greet()
    {
        if (briefingBusy) return;
        briefingBusy = true;

        mciSendString("close jarvis", null, 0, IntPtr.Zero);   // lepas rekaman lama

        // Cuaca dan suara butuh internet, jadi disiapkan di thread lain
        ThreadPool.QueueUserWorkItem(state =>
        {
            string title, speech;
            InfoLine[] lines = BuildBriefing(out title, out speech);
            MakeVoice("briefing", speech);

            Post(() =>
            {
                briefingBusy = false;
                int ms = Say("briefing", speech);
                if (ms <= 0) ms = speech.Length * 85;     // perkiraan suara bawaan
                Busy(ms);

                // Tiap baris muncul saat kalimatnya dibacakan
                for (int i = 0; i < lines.Length; i++)
                    lines[i].At = Math.Max(700 + i * 250, (int)((long)ms * lines[i].Spoken / speech.Length));

                DisplayDialog(title, lines, ms);
            });
        });
    }

    static InfoLine[] BuildBriefing(out string title, out string speech)
    {
        DateTime now = DateTime.Now;
        CultureInfo en = CultureInfo.InvariantCulture;
        string part = now.Hour < 12 ? "Good morning" : now.Hour < 18 ? "Good afternoon" : "Good evening";
        var lines = new System.Collections.Generic.List<InfoLine>();

        title = part + ", " + USER_NAME;
        speech = part + ", " + USER_NAME + ".";

        float battery = SystemInformation.PowerStatus.BatteryLifePercent;
        int percent = battery <= 1f ? (int)Math.Round(battery * 100) : -1;
        int degrees, chance;
        bool weather = Weather(out degrees, out chance);
        bool rain = weather && chance >= 50;
        bool low = percent >= 0 && percent < 30;

        Add(lines, ref speech, "clock",
            now.ToString("ddd, MMM d", en) + "  " + now.ToString("h:mm tt", en),
            "It's " + now.ToString("dddd, MMMM d", en) + ", " + now.ToString("h:mm tt", en) + ".");
        if (percent >= 0)
            Add(lines, ref speech, "battery", (low ? "Battery low: " : "Battery at ") + percent + "%",
                (low ? "Battery is low, " : "Battery at ") + percent + " percent.");
        if (!weather)
            Add(lines, ref speech, "sun", "Weather unavailable", "I can't get the weather right now.");
        else
            Add(lines, ref speech, rain ? "rain" : "sun",
                degrees + "\u00B0C outside, " + chance + "% chance of rain",
                "It's " + degrees + " degrees outside, with a " + chance + " percent chance of rain.");
        if (rain) Add(lines, ref speech, "coat", "Don't forget to bring a raincoat", "Bring a raincoat.");

        string task, when;
        int found = Deadline(out task, out when);
        if (found == 1)
        {
            string shown = task.Length > 28 ? task.Substring(0, 25) + "..." : task;
            Add(lines, ref speech, "flag", shown + " - " + when, "Your nearest deadline is " + task + ", " + when + ".");
        }
        else if (found == 0)
            Add(lines, ref speech, "flag", "No upcoming deadlines", "You have no upcoming deadlines.");

        return lines.ToArray();
    }

    static void Add(System.Collections.Generic.List<InfoLine> lines, ref string speech,
                    string icon, string shown, string spoken)
    {
        InfoLine line = new InfoLine();
        line.Icon = icon;
        line.Text = shown;
        line.Spoken = speech.Length;
        lines.Add(line);
        speech += " " + spoken;
    }

    static bool Weather(out int degrees, out int chance)
    {
        degrees = 0;
        chance = 0;
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(
                "https://api.open-meteo.com/v1/forecast?latitude=" + LATITUDE + "&longitude=" + LONGITUDE +
                "&current=temperature_2m&daily=precipitation_probability_max&timezone=auto&forecast_days=1");
            request.Timeout = 6000;

            string json;
            using (WebResponse response = request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                json = reader.ReadToEnd();

            Match temp = Regex.Match(json, "\"temperature_2m\":(-?[0-9.]+)");
            Match rain = Regex.Match(json, "\"precipitation_probability_max\":\\[([0-9]+)");
            if (!temp.Success || !rain.Success) return false;

            degrees = (int)Math.Round(double.Parse(temp.Groups[1].Value, CultureInfo.InvariantCulture));
            chance = int.Parse(rain.Groups[1].Value);
            return true;
        }
        catch (Exception e) { Log("cuaca: " + e.Message); return false; }
    }

    // tugas.txt, satu baris per tugas:  2026-12-30 | Laporan praktikum
    // Hasil: -1 file tidak ada, 0 tidak ada deadline, 1 ada
    static int Deadline(out string task, out string when)
    {
        task = when = "";
        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "tugas.txt");
        if (!File.Exists(file)) return 0;      // belum ada file = belum ada deadline

        DateTime nearest = DateTime.MaxValue;
        foreach (string line in File.ReadAllLines(file))
        {
            string[] item = line.Split('|');
            DateTime due;
            if (item.Length < 2 || !DateTime.TryParseExact(item[0].Trim(), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out due)) continue;
            if (due >= DateTime.Today && due < nearest) { nearest = due; task = item[1].Trim(); }
        }
        if (nearest == DateTime.MaxValue) return 0;

        int days = (nearest - DateTime.Today).Days;
        when = days == 0 ? "today" : days == 1 ? "tomorrow" : "in " + days + " days";
        return 1;
    }

    static void MakeVoice(string name, string text)
    {
        MakeVoice(name, text, VOICE);
    }

    static void MakeVoice(string name, string text, string speaker)
    {
        try
        {
            string file = Path.Combine(voiceDir, name + ".mp3");
            Directory.CreateDirectory(voiceDir);
            if (File.Exists(file)) File.Delete(file);   // jangan putar briefing lama

            ProcessStartInfo info = new ProcessStartInfo("python",
                "-m edge_tts --voice " + speaker + " --text \"" + text.Replace("\"", "") +
                "\" --write-media \"" + file + "\"");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;

            using (Process process = Process.Start(info))
            {
                if (!process.WaitForExit(20000))
                {
                    process.Kill();
                    process.WaitForExit();
                    File.Delete(file);
                }
                else if (process.ExitCode != 0)
                {
                    Log("suara online gagal (edge-tts kode " + process.ExitCode + "), pakai suara Windows");
                    File.Delete(file);
                }
            }
        }
        catch (Exception e) { Log("suara online: " + e.Message); }   // Say() memakai suara bawaan
    }

    static bool WifiUp()
    {
        foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                n.OperationalStatus == OperationalStatus.Up) return true;
        return false;
    }

    void CheckStatus()
    {
        PowerStatus power = SystemInformation.PowerStatus;
        int percent = (int)Math.Round(power.BatteryLifePercent * 100);
        bool plugged = power.PowerLineStatus == PowerLineStatus.Online;

        if (power.PowerLineStatus != lastPower)
        {
            lastPower = power.PowerLineStatus;
            if (plugged) DisplayMessage("Charging " + percent + "%", Color.FromArgb(50, 255, 126));
            else DisplayMessage("Charger dicabut " + percent + "%", Color.FromArgb(255, 159, 10));
        }

        if (!plugged && percent <= LOW_BATTERY && !lowWarned)
        {
            lowWarned = true;
            DisplayMessage("Baterai lemah " + percent + "%", Color.FromArgb(255, 59, 48));
        }
        if (plugged) lowWarned = false;

        if (plugged && percent >= 100 && !fullWarned)
        {
            fullWarned = true;
            DisplayMessage("Baterai penuh", Color.FromArgb(50, 255, 126));
        }
        if (percent < 95) fullWarned = false;

        bool wifi = WifiUp();
        if (wifi != lastWifi)
        {
            lastWifi = wifi;
            if (wifi) DisplayMessage("Wi-Fi tersambung", Color.FromArgb(0, 200, 255));
            else DisplayMessage("Wi-Fi terputus", Color.FromArgb(255, 59, 48));
        }
    }
}
