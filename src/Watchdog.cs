using System;
using System.Diagnostics;
using System.IO;
using Timer = System.Windows.Forms.Timer;

// Menjaga friday_ears.py tetap hidup: mati, macet, atau habis sleep -> dijalankan ulang
public partial class ClipboardOverlay
{
    readonly Timer watchdog = new Timer();
    DateTime lastTick, earsStarted, retryAt;
    int earsFailures;

    void LaunchEars()
    {
        string folder = Path.GetDirectoryName(voiceDir);
        string script = Path.Combine(folder, "friday_ears.py");
        earsReady = false;
        earsStarted = DateTime.UtcNow;
        if (!File.Exists(script)) { Log("friday_ears.py tidak ditemukan"); return; }
        try
        {
            File.Delete(Path.Combine(folder, "friday_alive"));
            ProcessStartInfo info = new ProcessStartInfo("python",
                "\"" + script + "\" --parent " + Process.GetCurrentProcess().Id);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            ears = Process.Start(info);
        }
        catch (Exception e) { Log("python: " + e.Message); }
    }

    void RestartEars(string reason)
    {
        Log("restart telinga: " + reason);
        try { if (ears != null && !ears.HasExited) { ears.Kill(); ears.WaitForExit(3000); } }
        catch (Exception e) { Log("kill: " + e.Message); }
        listening = false;
        thinking = false;
        EndChat(false);
        listenTimeout.Stop();
        Unduck();
        LaunchEars();
    }

    void StartWatchdog()
    {
        lastTick = DateTime.UtcNow;
        watchdog.Interval = 5000;
        watchdog.Tick += (s, e) => CheckEars();
        watchdog.Start();
    }

    // Windows bisa melepas hook keyboard diam-diam (mis. setelah sleep): pasang lagi
    void ReinstallHook()
    {
        if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        hook = SetWindowsHookEx(13, callback, IntPtr.Zero, 0);
    }

    // Bangunkan proses telinga seketika bila sempat masuk masa tunggu retry 5 menit
    bool WakeEarsIfDead()
    {
        if (!earsStartedOnce) { StartEars(); return true; }
        if (ears == null || ears.HasExited)
        {
            earsFailures = 0;
            retryAt = DateTime.UtcNow;
            RestartEars("dibangunkan pengguna");
            return true;
        }
        return false;
    }

    void CheckEars()
    {
        DateTime now = DateTime.UtcNow;
        bool resumed = (now - lastTick).TotalSeconds > 30;      // timer sempat berhenti = habis sleep
        lastTick = now;
        if (resumed) { ReinstallHook(); earsFailures = 0; retryAt = now; RestartEars("bangun dari sleep"); return; }

        bool dead = ears == null || ears.HasExited;
        if (!dead)
        {
            if (!earsReady)                                     // masih memuat model
            {
                if ((now - earsStarted).TotalMinutes > 4) RestartEars("tidak pernah siap");
                return;
            }
            string beat = Path.Combine(Path.GetDirectoryName(voiceDir), "friday_alive");
            DateTime last = File.Exists(beat) ? File.GetLastWriteTimeUtc(beat) : earsStarted;
            if ((now - last).TotalSeconds > 90) RestartEars("tidak merespons");
            else if ((now - earsStarted).TotalMinutes > 5) earsFailures = 0;
            return;
        }

        earsReady = false;
        if (now < retryAt) return;
        // Gagal berulang (mis. mic dicabut): coba tiap 10 detik, lalu cukup tiap 5 menit
        retryAt = now.AddSeconds(++earsFailures < 5 ? 10 : 300);
        RestartEars("proses mati");
    }
}
