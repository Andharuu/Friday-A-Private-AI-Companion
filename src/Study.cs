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
    // ---------- FITUR TAMBAHAN ----------
    int focusDone;
    DateTime remindedOn = DateTime.MinValue;
    readonly Timer reminderTimer = new Timer();

    delegate bool WindowProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowProc callback, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int max);

    static string Short(string text, int max)
    {
        return text.Length > max ? text.Substring(0, max - 3) + "..." : text;
    }

    // date = yyyy-MM-dd dari friday_ears.py; nama tugas diambil dari clipboard
    void AddDeadline(string date)
    {
        if (date.Length == 0)
        {
            Answer("When is it due?", "When is it due?", "flag", "Say: add deadline tomorrow");
            return;
        }
        string task = "";
        try { task = Clipboard.GetText().Trim(); }
        catch (ExternalException) { }
        task = task.Split('\n')[0].Replace("|", "-").Trim();
        if (task.Length == 0)
        {
            Answer("Nothing copied", "Copy the task name first.", "flag", "Copy the task name first");
            return;
        }
        task = Short(task, 80);

        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "tugas.txt");
        bool needsBreak = File.Exists(file) && File.ReadAllText(file).Length > 0 &&
                          !File.ReadAllText(file).EndsWith("\n");
        File.AppendAllText(file, (needsBreak ? Environment.NewLine : "") + date + " | " + task + Environment.NewLine);

        DateTime due = DateTime.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        string when = due.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);
        Answer("Deadline added", "Added. Due " + when + ".", "flag", Short(task, 34), "clock", when);
    }

    // Pengingat H-1: sekali sehari
    void RemindTomorrow()
    {
        if (remindedOn == DateTime.Today || listening || focus || dialog != null) return;
        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "tugas.txt");
        if (!File.Exists(file)) return;

        var rows = new System.Collections.Generic.List<string>();
        string speech = "Reminder. Due tomorrow:";
        foreach (string line in File.ReadAllLines(file))
        {
            string[] item = line.Split('|');
            DateTime date;
            if (item.Length < 2 || rows.Count >= 8 || !DateTime.TryParseExact(item[0].Trim(), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) continue;
            if (date != DateTime.Today.AddDays(1)) continue;
            rows.Add("flag");
            rows.Add(Short(item[1].Trim(), 34));
            speech += " " + item[1].Trim() + ".";
        }
        if (rows.Count == 0) return;
        remindedOn = DateTime.Today;
        Answer("Due tomorrow", speech, rows.ToArray());
    }

    MediaInfo media, nextMedia;

    // ---------- MODE ----------
    // "modes": { "study": { "open": ["folder:semester:3", "open:spotify"], "focus": 25 } }
    void StartMode(string name)
    {
        var modes = Section("modes");
        object entry = null, value;
        if (modes != null) modes.TryGetValue(name, out entry);
        var mode = entry as System.Collections.Generic.Dictionary<string, object>;
        if (mode == null) { DisplayMessage("No mode: " + name, Color.FromArgb(255, 159, 10)); return; }

        if (mode.TryGetValue("open", out value) && value is System.Collections.IEnumerable)
            foreach (object step in (System.Collections.IEnumerable)value)
            {
                string command = Convert.ToString(step);
                if (command == "open:code" && Setting("project_folder", "").Length > 0)
                    OpenApp("code", "\"" + Setting("project_folder", "") + "\"");
                else if (command.StartsWith("open:") || command.StartsWith("folder:") || command == "next song")
                    Execute(command);
            }

        int minutes = mode.TryGetValue("focus", out value) ? Convert.ToInt32(value) : 0;
        if (minutes > 0) StartTimer(minutes, true);
    }

    static System.Collections.Generic.Dictionary<string, object> Section(string key)
    {
        object value;
        return config.TryGetValue(key, out value)
            ? value as System.Collections.Generic.Dictionary<string, object> : null;
    }

    // ---------- JADWAL KULIAH ----------
    class Lesson { public DateTime At; public string Name, Room; }

    static System.Collections.Generic.List<Lesson> Lessons(DateTime day)
    {
        var result = new System.Collections.Generic.List<Lesson>();
        var week = Section("schedule");
        object entry;
        if (week == null || !week.TryGetValue(day.DayOfWeek.ToString().ToLowerInvariant(), out entry)) return result;
        var list = entry as System.Collections.IEnumerable;
        if (list == null) return result;

        foreach (object item in list)
        {
            var row = item as System.Collections.Generic.Dictionary<string, object>;
            object time, name, room;
            TimeSpan at;
            if (row == null || !row.TryGetValue("time", out time) || !row.TryGetValue("name", out name) ||
                !TimeSpan.TryParse(Convert.ToString(time), CultureInfo.InvariantCulture, out at)) continue;
            row.TryGetValue("room", out room);
            result.Add(new Lesson { At = day.Date + at, Name = Convert.ToString(name), Room = Convert.ToString(room) });
        }
        result.Sort((a, b) => a.At.CompareTo(b.At));
        return result;
    }

    static string Describe(Lesson l)
    {
        return l.At.ToString("HH:mm") + "  " + Short(l.Name, 22) + (l.Room.Length > 0 ? "  " + l.Room : "");
    }

    void TellClasses(DateTime day)
    {
        var lessons = Lessons(day);
        string label = day == DateTime.Today ? "today" : "tomorrow";
        if (lessons.Count == 0) { Answer("No classes " + label, "You have no classes " + label + ".", "flag", "Schedule is empty"); return; }

        var rows = new System.Collections.Generic.List<string>();
        string speech = "You have " + lessons.Count + " classes " + label + ".";
        for (int i = 0; i < lessons.Count && i < 5; i++)
        {
            rows.Add("clock");
            rows.Add(Describe(lessons[i]));
            speech += " " + lessons[i].Name + " at " + lessons[i].At.ToString("h:mm tt", CultureInfo.InvariantCulture) + ".";
        }
        Answer("Classes " + label, speech, rows.ToArray());
    }

    void TellNextClass()
    {
        for (int i = 0; i < 7; i++)
            foreach (Lesson l in Lessons(DateTime.Today.AddDays(i)))
            {
                if (l.At < DateTime.Now) continue;
                string day = i == 0 ? "today" : i == 1 ? "tomorrow" : l.At.ToString("dddd", CultureInfo.InvariantCulture);
                Answer(l.Name, "Next class is " + l.Name + ", " + day + " at " +
                       l.At.ToString("h:mm tt", CultureInfo.InvariantCulture) + ".",
                       "clock", day + " - " + l.At.ToString("HH:mm"), "flag", l.Room.Length > 0 ? l.Room : "Room not set");
                return;
            }
        Answer("No classes", "I don't see any classes in your schedule.", "flag", "Fill in schedule in config.json");
    }

    // ---------- RUTINITAS MALAM ----------
    void GoodNight()
    {
        var rows = new System.Collections.Generic.List<string>();
        string speech = "Good night, " + USER_NAME + ".";
        DateTime tomorrow = DateTime.Today.AddDays(1);

        var lessons = Lessons(tomorrow);
        if (lessons.Count > 0)
        {
            rows.Add("clock");
            rows.Add("First class " + lessons[0].At.ToString("HH:mm") + " - " + Short(lessons[0].Name, 18));
            speech += " Your first class tomorrow is at " + lessons[0].At.ToString("h:mm tt", CultureInfo.InvariantCulture) + ".";
        }

        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "tugas.txt");
        int due = 0;
        if (File.Exists(file))
            foreach (string line in File.ReadAllLines(file))
            {
                string[] item = line.Split('|');
                if (item.Length < 2 || item[0].Trim() != tomorrow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) continue;
                if (++due > 3) continue;
                rows.Add("flag");
                rows.Add(Short(item[1].Trim(), 34));
            }
        speech += due == 0 ? " Nothing is due tomorrow." : " You have " + due + " due tomorrow.";
        if (rows.Count == 0) { rows.Add("flag"); rows.Add("Nothing due tomorrow"); }

        pending = "sleep";
        pendingUntil = DateTime.UtcNow.AddSeconds(45);
        afterSpeech = () => { if (pending != null && earsReady && !listening) pttSignal.Set(); };
        Answer("Good night", speech + " Should I put the laptop to sleep?", rows.ToArray());
    }

    // ---------- STATISTIK ----------
    static void Record(string what)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(voiceDir), "friday_stats.csv"),
                DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "," + what + Environment.NewLine);
        }
        catch (IOException) { }
    }

    void TellStats()
    {
        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "friday_stats.csv");
        var count = new System.Collections.Generic.Dictionary<string, int>();
        int sessions = 0, total = 0;
        if (File.Exists(file))
            foreach (string line in File.ReadAllLines(file))
            {
                string[] item = line.Split(',');
                DateTime date;
                if (item.Length < 2 || !DateTime.TryParseExact(item[0], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out date) || date < DateTime.Today.AddDays(-6)) continue;
                if (item[1] == "focus") { sessions++; continue; }
                if (item[1] == "stats") continue;
                total++;
                int old;
                count.TryGetValue(item[1], out old);
                count[item[1]] = old + 1;
            }

        var top = new System.Collections.Generic.List<string>(count.Keys);
        top.Sort((a, b) => count[b] - count[a]);
        var lines = new System.Collections.Generic.List<InfoLine>();
        lines.Add(Meter("clock", sessions + " focus sessions", Math.Min(1f, sessions / 20f)));
        for (int i = 0; i < top.Count && i < 3; i++)
            lines.Add(Meter("flag", top[i] + " - " + count[top[i]] + "x", (float)count[top[i]] / count[top[0]]));
        ShowCard("Last 7 days", sessions + " focus sessions and " + total + " commands this week.", lines.ToArray());
    }

    // ---------- CATATAN ----------
    // Disimpan lokal di catatan.txt; isinya sengaja tidak dibacakan (suara dibuat online)
    void Remember()
    {
        string text = "";
        try { text = Clipboard.GetText().Trim(); }
        catch (ExternalException) { }
        if (text.Length == 0) { Answer("Nothing copied", "Copy something first.", "flag", "Copy some text first"); return; }

        text = Short(Regex.Replace(text, @"\s+", " "), 300);
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(voiceDir), "catatan.txt"),
            DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " | " + text + Environment.NewLine);
        Answer("Noted", "Noted.", "flag", Short(text, 36));
    }

    void ReadNotes()
    {
        string file = Path.Combine(Path.GetDirectoryName(voiceDir), "catatan.txt");
        string[] all = File.Exists(file) ? File.ReadAllLines(file) : new string[0];
        var rows = new System.Collections.Generic.List<string>();
        for (int i = all.Length - 1; i >= 0 && rows.Count < 10; i--)
        {
            int bar = all[i].IndexOf('|');
            if (bar < 0) continue;
            rows.Add("flag");
            rows.Add(Short(all[i].Substring(bar + 1).Trim(), 36));
        }
        if (rows.Count == 0) { Answer("No notes", "You have no notes yet.", "flag", "Say: remember this"); return; }
        Answer("Your notes", "Here are your latest notes.", rows.ToArray());
        dialogTotal = Math.Max(dialogTotal, 12000);
    }
}
