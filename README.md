# Friday

Asisten suara dan overlay notifikasi untuk Windows 11. Pengenalan suara berjalan lokal
(Vosk untuk wake word, Whisper untuk perintah); tampilannya digambar sendiri dengan C# + GDI+.

## Fitur
- Toast kaca untuk copy, cut, paste, undo, hapus file, baterai, Wi-Fi, dan drive
- Briefing: jam, baterai, cuaca, deadline
- Kontrol musik, volume, kecerahan, jendela, tab, Wi-Fi, dan daya (dengan konfirmasi)
- Kartu "now playing" dengan warna mengikuti sampul album
- Orb mengambang, mode fokus, jadwal kuliah, deadline, catatan
- Monitor suhu, CPU, RAM, dan disk

## Kebutuhan
Windows 11, PowerShell 5.1, Python 3 (ada di PATH), mikrofon, dan sekitar 1-1,5 GB RAM (perkiraan).

## Pasang
```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```
Lalu edit `config.json` dan klik dua kali `friday.vbs` (jalan tanpa jendela).

Opsi tampilan: `"orb": "auto" | "always" | "false"`, `"clipboard_toasts": "false"`.

## Pakai
Ucapkan **"Hey Friday"**, tunggu "Listening...", lalu perintahnya.

| Kelompok | Contoh |
|---|---|
| Musik | next song, pause, what's playing, volume fifty |
| Jendela | show windows, window four, close window, show desktop |
| Buka | open spotify, open semester five, open terminal |
| Kuliah | next class, classes tomorrow, add deadline friday, any deadlines |
| Sistem | pc status, brightness thirty, wifi off, sleep, health check |
| Lainnya | study mode, remember this, read my notes, good night, weekly stats |

Shortcut: `Ctrl+Alt+Space` bicara, `Ctrl+Alt+B` briefing, `Ctrl+Alt+Q` keluar.

## Konfigurasi
Semua di `config.json` (contoh: `config.example.json`): nama asisten, suara, lokasi,
aplikasi, folder, hotkey, mode, dan jadwal. Deadline ada di `tugas.txt` (`2026-12-30 | Laporan`).

## Susunan
| File | Isi |
|---|---|
| `ClipboardOverlay.ps1` | Meng-compile `src/` lalu menjalankan |
| `src/Painter.cs` | Gambar kartu, toast, dan orb |
| `src/Overlay.cs` | Inti: state, config, dispatch perintah |
| `src/Toast.cs` | Clipboard, file, keyboard, animasi |
| `src/Voice.cs` | Sinyal dari Python, briefing, jawaban |
| `src/Study.cs` | Jadwal, deadline, catatan, mode, statistik |
| `src/System.cs` | Monitor, folder, orb, health check |
| `friday_ears.py` | Wake word, transkripsi, pencocokan perintah |

Tes pencocokan perintah: `python tests/test_commands.py`

## Privasi
Suara diproses di laptop. Yang keluar ke internet: teks jawaban ke layanan suara
Microsoft (`edge-tts`) dan koordinat ke Open-Meteo untuk cuaca.
