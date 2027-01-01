using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Nyala/mati lewat Ctrl+Alt+Q dan mode "let's talk"
public partial class ClipboardOverlay
{
    bool off, earsStartedOnce, chatting;

    // ---------- NYALA / MATI ----------
    void Toggle()
    {
        if (!off)
        {
            DisplayMessage(ASSISTANT_NAME + " off", Color.FromArgb(160, 160, 160));
            off = true;
            if (typeBox != null) typeBox.Close();
            CloseChatWindow();
            greetTimer.Stop();
            watchdog.Stop(); proactiveTimer.Stop(); watchTimer.Stop(); reminderTimer.Stop();
            statusTimer.Stop(); countdown.Stop(); orbTimer.Stop(); listenTimeout.Stop();
            focus = false; listening = false; thinking = false; chatting = false; chatStandby = false;
            pending = null; afterSpeech = null; answerId++;
            mciSendString("close jarvis", null, 0, IntPtr.Zero);
            voice.SpeakAsyncCancelAll();
            Unduck();
            if (orb != null) orb.Visible = false;
            try { if (ears != null && !ears.HasExited) ears.Kill(); }     // mikrofon dilepas
            catch (Exception e) { Log("off: " + e.Message); }
            earsReady = false;
            return;
        }

        off = false;
        statusTimer.Start();
        if (orb != null) orbTimer.Start(); else StartOrb();
        if (!earsStartedOnce) StartEars();
        else
        {
            watchTimer.Start(); proactiveTimer.Start();
            if (!Proactive) reminderTimer.Start();
            lastTick = DateTime.UtcNow;
            earsFailures = 0;
            watchdog.Start();
            LaunchEars();
        }
        DisplayMessage(ASSISTANT_NAME + " on", Color.FromArgb(50, 255, 126));
    }

    // ---------- LET'S TALK ----------
    void StartChat()
    {
        if (Setting("talk_close", "true").ToLowerInvariant() == "true") CloseApps();
        chatting = true;
        chatStandby = false;
        OpenChatWindow();
        ChatStatus("Memuat model...");
        Notify("Mode bicara aktif", Color.FromArgb(50, 255, 126));
        Later(2500, () =>
        {
            if (!chatting) return;
            if (off || !earsReady) { EndChat(false); return; }
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(voiceDir), "friday_chat.flag"), "1");
            pttSignal.Set();
        });
    }

    delegate bool CloseCallback(IntPtr window, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "EnumWindows")] static extern bool EachWindow(CloseCallback callback, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern uint OwnerProcess(IntPtr window, out uint id);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLength")] static extern int TitleLength(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "PostMessage")] static extern bool Send(IntPtr window, uint message, IntPtr w, IntPtr l);

    // Tutup baik-baik (WM_CLOSE): aplikasi yang punya kerjaan belum disimpan akan bertanya dulu
    void CloseApps()
    {
        var keep = new List<string>(("explorer,powershell,python,pythonw,ollama,ollama app,textinputhost," +
            "applicationframehost,systemsettings,shellexperiencehost,startmenuexperiencehost,searchhost," +
            Setting("talk_keep", "")).ToLowerInvariant().Split(','));
        uint own = (uint)Process.GetCurrentProcess().Id;
        var closed = new List<string>();
        EachWindow((window, l) =>
        {
            uint id;
            OwnerProcess(window, out id);
            if (id == own || !IsWindowVisible(window) || TitleLength(window) == 0) return true;
            try
            {
                string name = Process.GetProcessById((int)id).ProcessName.ToLowerInvariant();
                if (keep.Exists(k => k.Trim() == name)) return true;
                Send(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
                if (!closed.Contains(name)) closed.Add(name);
            }
            catch (Exception e) { Log("tutup: " + e.Message); }
            return true;
        }, IntPtr.Zero);
        Log("ditutup untuk mode bicara: " + string.Join(", ", closed.ToArray()));
    }
}
