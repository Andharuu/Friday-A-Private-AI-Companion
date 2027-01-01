using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Kotak ketik (Ctrl+Alt+Enter, bisa diganti lewat "type_key"): satu baris di tengah layar. Enter kirim, Esc tutup, panah atas ulangi
public partial class ClipboardOverlay
{
    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")] static extern bool BringForward(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] static extern IntPtr FrontWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern uint ThreadOf(IntPtr window, IntPtr id);
    [DllImport("user32.dll", EntryPoint = "AttachThreadInput")] static extern bool ShareInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")] static extern uint ThisThread();

    static int TypeKey
    {
        get
        {
            // Bawaan Enter (0x0D); "type_key": "J" untuk memakai huruf lain
            string key = Setting("type_key", "").Trim().ToUpperInvariant();
            return key.Length == 1 ? key[0] : 0x0D;
        }
    }

    // Windows sering menolak aplikasi latar mengambil fokus: pinjam antrean input jendela depan
    void TakeFocus(Form box)
    {
        uint front = ThreadOf(FrontWindow(), IntPtr.Zero), mine = ThisThread();
        bool shared = front != mine && ShareInput(mine, front, true);
        BringForward(box.Handle);
        box.Activate();
        if (shared) ShareInput(mine, front, false);
    }

    Form typeBox;
    string lastTyped = "";

    void ShowTypeBox()
    {
        if (typeBox != null) { typeBox.Close(); return; }

        TypeWindow box = new TypeWindow(scale, (chatting ? "Mode bicara" : ASSISTANT_NAME) +
                                               "   \u00B7   Enter send   \u00B7   Ctrl+Alt+Space suara");
        box.Last = lastTyped;
        // mode ketik: selama penanda ini ada, telinga tidak mendengarkan sama sekali
        bool wasTyping = File.Exists(TypingFlag), sent = false;
        SetTyping(true);
        box.Submitted += (text, files) => { sent = true; SubmitTyped(text, files); };
        box.CanAttach = () => chatting;
        // ditutup tanpa mengirim apa-apa dan sebelumnya mode suara: kembali mendengarkan
        box.FormClosed += (s, e) => { typeBox = null; box.Dispose(); if (!sent && !wasTyping) SetTyping(false); };

        typeBox = box;
        box.Open();
        TakeFocus(box);
        Later(150, () =>
        {
            if (typeBox != box) return;
            TakeFocus(box);
            Log("kotak ketik dibuka, fokus=" + (FrontWindow() == box.Handle));
        });
    }

    string TypingFlag { get { return Path.Combine(Path.GetDirectoryName(voiceDir), "friday_typing.flag"); } }

    void SetTyping(bool on)
    {
        try
        {
            if (on) File.WriteAllText(TypingFlag, "1");
            else File.Delete(TypingFlag);
        }
        catch (IOException e) { Log("mode ketik: " + e.Message); }
        if (chatting) ChatStatus(on ? "Mode ketik, mic mati" : "");
    }

    // Teks diproses Python dengan aturan yang sama seperti suara; kalau masih warming up, antrekan otomatis
    void SubmitTyped(string text, string[] files)
    {
        lastTyped = text;
        string folder = Path.GetDirectoryName(voiceDir);
        try
        {
            if (files.Length > 0) File.WriteAllLines(Path.Combine(folder, "friday_files.txt"), files);
            File.WriteAllText(Path.Combine(folder, "friday_type.txt"), text);
        }
        catch (IOException e) { Log("ketik: " + e.Message); return; }

        if (!earsReady || ears == null || ears.HasExited)
        {
            bool restarted = WakeEarsIfDead();
            DisplayMessage(restartingMessage(restarted), Color.FromArgb(255, 159, 10));
            // Kirim sinyal otomatis begitu telinga selesai menyala (1-2 detik untuk Vosk)
            Later(2200, () => { if (earsReady && pttSignal != null) pttSignal.Set(); });
            Later(4500, () => { if (earsReady && pttSignal != null && File.Exists(Path.Combine(folder, "friday_type.txt"))) pttSignal.Set(); });
            return;
        }
        pttSignal.Set();
    }
}
