using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

// Friday memulai percakapan: pemicu -> penjaga -> tanya (yes / no / later)
public partial class ClipboardOverlay
{
    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint Size; public uint Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);

    readonly Timer proactiveTimer = new Timer();
    readonly Dictionary<string, DateTime> nextTry = new Dictionary<string, DateTime>();
    DateTime lastOffer = DateTime.MinValue, activeSince = DateTime.Now;
    string offerKey;
    Action offerYes;

    static bool Proactive { get { return Setting("proactive", "true").ToLowerInvariant() == "true"; } }

    static int Number(string key, int fallback)
    {
        int value;
        return int.TryParse(Setting(key, ""), out value) ? value : fallback;
    }

    static double IdleMinutes()
    {
        LastInput info = new LastInput();
        info.Size = (uint)Marshal.SizeOf(typeof(LastInput));
        if (!GetLastInputInfo(ref info)) return 0;
        return unchecked((uint)Environment.TickCount - info.Time) / 60000.0;
    }

    void StartProactive()
    {
        proactiveTimer.Interval = 60000;
        proactiveTimer.Tick += (s, e) => CheckTriggers();
        proactiveTimer.Start();
    }

    // urgent = tidak bisa ditunda: menembus jeda, jam tenang, mode fokus, dan "be quiet"
    bool MayOffer(string key, bool urgent)
    {
        DateTime now = DateTime.Now, after;
        if (nextTry.TryGetValue(key, out after) && now < after) return false;
        if (!earsReady || ears == null || ears.HasExited) return false;
        if (off || chatting || listening || briefingBusy || covered || dialog != null || DateTime.UtcNow < speakUntil) return false;
        if (pending != null && DateTime.UtcNow < pendingUntil) return false;
        if (urgent) return true;
        if (quiet || focus) return false;
        int from = Number("quiet_from", 22), to = Number("quiet_to", 7);
        bool night = from > to ? now.Hour >= from || now.Hour < to : now.Hour >= from && now.Hour < to;
        return !night && (now - lastOffer).TotalMinutes >= Number("proactive_gap", 20);
    }

    void Offer(string key, string title, string question, string detail, Action yes)
    {
        lastOffer = DateTime.Now;
        // Tanpa jawaban dianggap "later"
        nextTry[key] = DateTime.Now.AddMinutes(Number("snooze_minutes", 30));
        offerKey = key;
        offerYes = yes;
        pending = "offer";
        pendingUntil = DateTime.UtcNow.AddSeconds(60);
        afterSpeech = () => { if (pending == "offer" && earsReady && !listening) pttSignal.Set(); };
        Answer(title, question, "clock", detail, "flag", "Say: yes, no, or later");
    }

    void DeclineOffer()
    {
        nextTry[offerKey] = DateTime.Today.AddDays(1);      // jangan tanya lagi hari ini
        DisplayMessage("Okay", Color.White);
    }

    // Satu tawaran per putaran, urut dari yang paling mendesak
    void CheckTriggers()
    {
        if (IdleMinutes() >= 5) { activeSince = DateTime.Now; return; }     // tidak ada orang di depan laptop
        if (!Proactive) return;

        PowerStatus power = SystemInformation.PowerStatus;
        int percent = (int)Math.Round(power.BatteryLifePercent * 100);
        if (power.PowerLineStatus == PowerLineStatus.Offline && percent <= LOW_BATTERY && MayOffer("battery", true))
        {
            Offer("battery", "Battery low", "Battery is at " + percent + " percent. Should I dim the screen?",
                  percent + "% left", () => SetBrightness(30));
            return;
        }

        foreach (Lesson l in Lessons(DateTime.Today))
        {
            double minutes = (l.At - DateTime.Now).TotalMinutes;
            string key = "class " + l.At.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            if (minutes <= 0 || minutes > 15 || !MayOffer(key, true)) continue;
            Offer(key, "Class soon", l.Name + " starts in " + (int)Math.Ceiling(minutes) +
                  " minutes. Should I open your college folder?", Describe(l), () => OpenFolder("college"));
            return;
        }

        List<string> due = DueTomorrow();
        string deadline = "deadline " + DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        if (due.Count > 0 && MayOffer(deadline, false))
        {
            Offer(deadline, "Due tomorrow", USER_NAME + ", " + due[0] + " is due tomorrow" +
                  (due.Count > 1 ? ", plus " + (due.Count - 1) + " more" : "") +
                  ". Start a twenty five minute focus session?", Short(due[0], 34), () => StartTimer(25, true));
            return;
        }

        if ((DateTime.Now - activeSince).TotalMinutes >= Number("break_after", 120) && MayOffer("break", false))
            Offer("break", "Take a break?", USER_NAME + ", you've been working for a while. Want a ten minute break?",
                  "10 minute timer", () => { activeSince = DateTime.Now; StartTimer(10, false); });
    }

    static List<string> DueTomorrow()
    {
        var result = new List<string>();
        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "tugas.txt");
        if (!File.Exists(file)) return result;
        string tomorrow = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        try
        {
            foreach (string line in File.ReadAllLines(file))
            {
                string[] item = line.Split('|');
                if (item.Length >= 2 && item[0].Trim() == tomorrow) result.Add(item[1].Trim());
            }
        }
        catch (IOException) { }
        return result;
    }
}
