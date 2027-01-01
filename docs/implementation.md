# Rencana Implementasi: Redesain Kartunis Interaktif, Live Voice Capture & Studio Settings

Dokumen ini adalah panduan implementasi lengkap untuk mengubah tampilan dan interaksi Friday dari gaya *dark glassmorphism* lama menjadi antarmuka **Sky-Cloud Playful / Kartunis**, lengkap dengan **visualisasi suara real-time + transkrip langsung saat berbicara**, **slot karakter maskot ekspresif** (tanpa bergantung pada aset 3D sekarang), serta **Settings interaktif** untuk mengatur suara, *personality*, dan memori.

> [!NOTE]
> Fondasi Tahap 1 (format tanggal log, privasi `log_chat`, rotasi log, deteksi sisa RAM di *health check* & peringatan sebelum memuat model, `chat_keep_alive`, pembaruan `.gitignore`, `config.example.json`, dan `README.md`) sudah selesai dikerjakan dan seluruh `pytest` serta kompilasi C# telah lulus.

---

## 1. Arah Desain & Palet Warna ("Sky-Cloud Cartoonish")

Mengacu pada gambar referensi (langit biru cerah bergradasi lembut ke awan putih keunguan, tipografi navy tebal yang ramah, dan tombol kapsul putih bersih berbayangan halus — **tanpa** menyertakan model 3D-nya):

### 1.1 Token Warna Utama (`src/Theme.cs` & `settings/FridaySettings.cs`)

| Token | Hex | RGB | Kegunaan |
|---|---|---|---|
| `SkyTop` | `#5B9BD5` | `91, 155, 213` | Gradasi latar atas (langit biru cerah), header kartu, aksen aktif utama |
| `SkyMid` | `#8BBCE8` | `139, 188, 232` | Transisi tengah langit / cincin gelombang suara |
| `CloudBottom` | `#EEF3FA` | `238, 243, 250` | Latar dasar kartu & halaman Settings (putih awan sejuk) |
| `CloudCard` | `#FFFFFF` | `255, 255, 255` | Permukaan pill/tombol, kartu opsi, bubble balasan Friday |
| `CloudTint` | `#E3ECF7` | `227, 236, 247` | Hover permukaan sekunder, chip pasif, track slider |
| `CloudBorder` | `#C9D8EC` | `201, 216, 236` | Outline kartu tebal (1.5–2 px) khas ilustrasi/kartunis |
| `BubbleMine` | `#3E82C7` | `62, 130, 199` | Bubble pesan pengguna & tombol CTA utama (teks putih) |
| `Ink` | `#1F2A3C` | `31, 42, 60` | Judul & teks utama (navy gelap hangat, bukan hitam murni) |
| `InkMuted` | `#6E7D94` | `110, 125, 148` | Subjudul, petunjuk, timestamp |
| `BlushAccent` | `#F29BB2` | `242, 155, 178` | Aksen ekspresi hangat / indikator merekam suara |
| `MintGood` | `#39B98A` | `57, 185, 138` | Status siap / berhasil / sehat |
| `SunWarn` | `#F4B740` | `244, 183, 64` | Status berpikir / peringatan ringan |
| `CoralBad` | `#EB6A63` | `235, 106, 99` | Error / baterai kritis / hapus |

### 1.2 Karakteristik Visual Kartunis ("Tactile & Bouncy")

1. **Sudut ekstra bulat (Chubby Corners)**: radius kartu naik dari `22px` ke `26–28px`; tombol & toast memakai bentuk *full pill* (`radius = height / 2`).
2. **Outline tegas + Highlight atas + Drop Offset lembut**:
   - Setiap kartu putih/awan diberi *outline* `1.8px` (`CloudBorder`) + bayangan lembut biru-abu (`rgba(31, 42, 60, 0.12)` dengan offset `Y + 6px`) dan untuk tombol interaktif diberi **3D bottom lip** (`2–3px` warna `#B8CCE6`) yang turun `2px` saat ditekan (*press-down squash*).
3. **Latar Langit & Awan**: header jendela (`ChatWindow`, `FridaySettings`, kartu Briefing) memiliki gradasi vertikal `SkyTop -> SkyMid -> CloudBottom` dengan siluet lengkung awan putih halus (digambar dengan `GraphicsPath` lingkaran bertumpuk ber-alpha rendah, sangat ringan di GDI+).
4. **Tipografi**: gunakan `Segoe UI Semibold` / `Segoe UI Bold` ukuran sedikit lebih besar untuk judul dengan kontras `Ink` di atas `CloudBottom`.

---

## 2. Sistem Interaksi Ber-Impact & Slot Maskot

Agar setiap interaksi terasa hidup dan berdampak (bukan sekadar ganti teks statis), seluruh permukaan UI berbagi komponen animasi di `src/Motion.cs`.

### 2.1 Fisika Gerak & Micro-Interactions (`src/Motion.cs`)

- **Spring Overshoot & Squash-Stretch**:
  - Saat toast, kartu, atau bubble baru muncul: skala tumbuh `0.86 -> 1.04 -> 1.00` dalam `260ms` (bukan sekadar fade-in linear).
  - Saat tombol diklik atau perintah suara dikenali: efek *squash* singkat (`scaleX 1.06, scaleY 0.92` selama `90ms`, lalu membal kembali) + riak cincin (*expanding ring ripple*) berwarna `SkyTop`.
- **Partikel Ringan GDI+**:
  - Maksimal 8–12 partikel bintang 4-sudut (`✦` seperti ikon di pojok kiri atas gambar referensi) yang memancar keluar saat: Friday selesai disiapkan (`ready`), perintah berhasil dijalankan, atau pengaturan disimpan.
- **Umpan Balik Suara UI Mikro (opsional, bisa dimatikan)**:
  - Bunyi *pop / chime* lembut 60–90ms saat mulai mendengarkan, selesai menangkap kalimat, dan masuk standby (disimpan sebagai WAV kecil atau disintesis di memori sehingga 0 latensi).

### 2.2 Arsitektur Slot Maskot (`MascotRig`) — Siap Dipasangi Aset Nanti

Karena aset maskot 2D/sprite akan dipikirkan belakangan, kita pisahkan logika ekspresi dari gambarnya lewat kelas `MascotAvatar`:

```mermaid
stateDiagram-v2
    [*] --> Idle: Bernapas pelan + kedip tiap 3-5 dtk
    Idle --> Listening: Nama dipanggil / PTT
    Listening --> Thinking: Rekaman selesai
    Thinking --> Speaking: Kalimat balasan masuk
    Speaking --> Happy: Balasan selesai / aksi sukses
    Happy --> Idle: 1.5 dtk
    Idle --> Sleepy: Standby / jam tenang
    Idle --> Worried: Error / baterai & RAM rendah
```

- **Mode Placeholder Sekarang ("Cloud Buddy" Prosedural GDI+)**:
  - Bentuk gumpalan awan biru-muda (`SkyTop` ke `SkyMid`) dengan dua mata ekspresif yang mengikuti kursor mouse secara halus, berkedip otomatis, pipi `BlushAccent` saat mendengarkan, tanda tanya/bintang kecil berputar saat `Thinking`, dan mulut yang membuka-tutup mengikuti amplitudo TTS saat `Speaking`.
- **Kontrak Aset Masa Depan (`assets/mascot/`)**:
  - Begitu kamu punya gambar/sprite maskot nanti, cukup taruh PNG/WebP per state di `assets/mascot/` (`idle.png`, `listening.png`, `thinking.png`, `speaking_open.png`, `speaking_closed.png`, `sleepy.png`, `worried.png`) + `mascot.json` opsional untuk titik mata/mulut. `MascotAvatar` otomatis mendeteksi folder tersebut tanpa mengubah kode UI lain.
- **Interaksi Langsung pada Maskot/Orb**:
  - Hover: maskot melirik kursor dan sedikit membesar (`1.08x`).
  - Klik kiri: langsung *push-to-talk* (atau membangunkan dari standby).
  - Klik kanan: menu kapsul cepat (*Mode Bicara*, *Kotak Ketik*, *Buka Settings*, *Senyap*).

---

## 3. Tampilan Suara & Transkrip Real-Time Saat Pengguna Berbicara

Ini menjawab kebutuhan: **"tampilkan suara yang ditangkap oleh komputer saat user berbicara saat mode bicara"**. Pengguna harus melihat dua hal sekaligus: **(1) gelombang suara mikrofon hidup (live audio reactive)** dan **(2) teks yang ditangkap komputer (live/partial & final transcript)** sebelum/saat Friday merespons.

### 3.1 Aliran Data Audio & Transkrip (`friday_ears.py` -> `ClipboardOverlay`)

Saat ini `record()` di `friday_ears.py` merekam diam-diam lalu baru mengirim `you:<teks>` setelah Whisper selesai. Kita ubah menjadi *streaming feedback* yang ringan tanpa membebani CPU:

```mermaid
sequenceDiagram
    participant Mic as Mikrofon (16 kHz)
    participant Ears as friday_ears.py
    participant MMF as Shared State (friday_voice.bin / pipe)
    participant UI as ChatWindow & Orb (C# 60 FPS)

    Mic->>Ears: Potongan audio tiap ~60 ms
    Ears->>MMF: Tulis 16 pita frekuensi/amplitudo + status VAD (voiced/quiet)
    Ears->>MMF: Partial text cepat (Vosk / potongan Whisper tiap ~0.9 dtk)
    UI->>MMF: Baca non-blocking tiap frame animasi (30-60 FPS)
    UI->>UI: Gambar gelombang suara membal + gelembung "Sedang didengar..."
    Note over Ears: Hening terdeteksi -> Whisper final transcribe
    Ears->>UI: Kirim you:<transkrip bersih>
    UI->>UI: Gelembung draft mengunci (pop!) menjadi bubble pesan pengguna
```

### 3.2 Detail Teknis Kanal Real-Time

1. **Meter Suara Cepat (0 overhead disk)**:
   - Gunakan `MemoryMappedFile` bernama `"Friday_VoiceMeter"` (ukuran 64 byte: `uint32 tick`, `byte state`, `float rms`, `float[12] bands`).
   - Di Python (`mmap.mmap(-1, 64, tagname="Friday_VoiceMeter")`), setiap chunk audio di `record()` menghitung RMS + 12 pita energi sederhana lewat `numpy` (`np.abs(np.fft.rfft(chunk))`), lalu menulis ke memori bersama. Tidak menyentuh SSD sama sekali.
   - Di C# (`MemoryMappedFile.OpenExisting("Friday_VoiceMeter")`), timer animasi `ChatWindow` dan `OrbWindow` membaca 12 pita tersebut untuk menggambar gelombang suara hidup 60 FPS.
2. **Transkrip Sementara (Live Captions) Saat Berbicara**:
   - Selagi pengguna masih bicara lebih dari `0.9 detik`, thread ringan menjalankan transkripsi draf pada buffer sejauh ini (atau menampilkan potongan kalimat per jeda napas) dan mengirim perintah `hearing:<teks sementara>`.
   - Di `ChatWindow`, muncul **gelembung draf bergaris putus-putus biru langit** di sisi kanan dengan gelombang suara bergerak di dalamnya dan teks yang terus bertambah.
   - Tambahkan tombol kecil **`✕ Batal / Ulang`** pada gelembung draf (dan jeda 400ms opsional atau klik untuk koreksi cepat) sehingga kalau komputer salah menangkap suara bising, pengguna bisa langsung membatalkan sebelum LLM berpikir.
   - Saat rekaman selesai dan Whisper menghasilkan kalimat final, gelembung draf melakukan animasi *pop-lock* menjadi gelembung biru solid `BubbleMine`.

### 3.3 Desain Panggung Suara di `ChatWindow`

Bagian bawah `ChatWindow` diperbarui menjadi **Voice Stage Bar** setinggi `76px`:
- **Kiri**: Avatar maskot mini yang berekspresi sesuai state.
- **Tengah**:
  - Saat *Mendengarkan*: 16 batang kapsul gelombang suara (`SkyTop` ke `BlushAccent`) yang melompat mengikuti suara mikrofon + teks *live capture* di atasnya.
  - Saat *Berpikir*: animasi tiga titik awan membal + waktu berjalan.
  - Saat *Friday Bicara*: gelombang halus ritme suara Friday + tombol kapsul **"Potong / Bicara"** untuk menyela TTS.
- **Kanan**: Tombol bulat **Mic (PTT)** dan tombol **Keyboard (Mode Ketik)**.

---

## 4. Antarmuka Settings Interaktif (`FridaySettings.exe`)

Saat ini `settings/FridaySettings.cs` masih berupa daftar form gelap dan tabel mentah. Kita rombak menjadi **Friday Studio** bergaya *Sky-Cloud Cartoonish* dengan kartu interaktif dan pratinjau langsung.

### 4.1 Tata Letak Utama `FridaySettings`

- **Header Panggung Maskot**: di pojok kiri atas sidebar, ada kartu maskot mini + status Friday (*Hidup / Mati / Mode Bicara*) dengan sakelar besar dan tombol **"Simpan & Terapkan"**.
- **Sidebar Kapsul**: ikon bulat warna-warni lembut dengan indikator pil biru langit yang bergeser halus saat pindah halaman:
  1. **Karakter & Personality** *(baru — fokus utama)*
  2. **Suara & Pendengaran** *(baru — interaktif dengan tes dengar & tes mic)*
  3. **Memori & Pengetahuan** *(baru — kelola `friday.db` & `knowledge/`)*
  4. **Tampilan & Maskot** *(tema, posisi orb, ukuran, efek suara)*
  5. **Pintasan, Aplikasi & Kuliah** *(aplikasi, folder, hotkey, jadwal)*
  6. **Kesehatan & Data** *(kartu diagnostik visual, tugas, catatan, JSON)*

### 4.2 Halaman "Karakter & Personality" (Interaktif)

Mengedit `knowledge/friday.md` dan parameter gaya bicara tanpa perlu membuka file teks manual:

1. **Kartu Preset Kepribadian** (klik kartu -> animasi membal + pratinjau contoh balasan):
   - *Teman Santai* (hangat, sehari-hari, apa adanya — default sekarang),
   - *Pendengar Empatik* (lembut, tenang, minim nasihat),
   - *Partner Belajar / Fokus* (to-the-point, suportif, suka mengingatkan target),
   - *Jenaka & Playful* (ringan, suka menyelipkan candaan halus),
   - *Kustom* (racikan sendiri).
2. **Slider Sifat (Trait Sliders)** yang menyusun blok aturan persona secara terstruktur:
   - *Kehangatan* (`Santai <-> Sangat Perhatian`),
   - *Panjang Jawaban* (`Singkat 1-2 kalimat <-> Cerita Mengalir`),
   - *Frekuensi Bertanya Balik* (`Jarang bertanya <-> Aktif memancing obrolan`),
   - *Gaya Humor* (`Serius <-> Suka bercanda`).
3. **Tag Sifat & Aturan Khusus (Interactive Chips)**:
   - Tambah/hapus chip aturan dengan sekali klik, misalnya: `+ Panggil aku Haru`, `+ Jangan puitis`, `+ Boleh koreksi bahasa Inggrisku`, `+ Jangan kasih saran kalau aku cuma curhat`, atau ketik chip baru sendiri.
4. **Editor Persona Lanjutan + Kotak "Coba Ajak Ngobrol"**:
   - Di bawah kartu sifat, terdapat panel `knowledge/friday.md` yang bisa diedit bebas (dengan pengingat *bekukan persona saat mengumpulkan dataset fine-tuning*) serta kolom input mini **"Tes balasan dengan persona ini"** yang memanggil Ollama sekali dan menampilkan contoh jawabannya langsung di Settings.

### 4.3 Halaman "Suara & Pendengaran" (Voice Playground)

1. **Galeri Kartu Suara (Voice Cards)**:
   - Menampilkan pilihan suara lokal (`Supertonic F1`, `Supertonic M1`) dan suara online (`id-ID-GadisNeural`, `id-ID-ArdiNeural`, `en-GB-SoniaNeural`, `en-US-JennyNeural`) sebagai kartu bergambar gelombang, tag *Lokal / Online*, dan bahasa.
   - Setiap kartu punya tombol **▶ Dengar Contoh** (memutar kalimat uji yang bisa kamu ketik sendiri, misalnya *"Halo Haru, hari ini mau ngobrol santai atau ngerjain tugas?"*).
   - Pengatur `Kecepatan Bicara` dan batas peringatan volume (`volume_soft` / `volume_loud`) dengan slider bergaya kapsul.
2. **Tes Mikrofon Langsung di Settings**:
   - Tombol **"Tes Mikrofon (3 detik)"** dengan meter batang suara hidup + hasil transkripsi Whisper, supaya kamu langsung tahu apakah `small` atau `medium` menangkap suaramu dengan benar.

### 4.4 Halaman "Memori & Pengetahuan"

- Membaca `memory/friday.db` secara langsung untuk menampilkan kartu fakta yang diingat Friday tentangmu (dikelompokkan per jenis: *Fakta*, *Kejadian*, *Hubungan*, *Preferensi*), lengkap dengan pencarian, tombol **Hapus**, **Tambah Fakta Manual**, dan tombol **Kelola File `knowledge/`**.

---

## 5. Pemetaan Perubahan File

| File | Perubahan yang Akan Dilakukan |
|---|---|
| `src/Theme.cs` *(baru)* | Palet warna Sky-Cloud, helper gambar kartu kartunis (outline, highlight, 3D bottom lip, siluet awan), font helper |
| `src/Motion.cs` *(baru)* | Easing spring/squash-stretch, sistem partikel bintang `✦`, ripple klik, pembaca `MemoryMappedFile` `"Friday_VoiceMeter"` |
| `src/Mascot.cs` *(baru)* | `MascotAvatar`: state machine ekspresi, "Cloud Buddy" prosedural GDI+ yang melirik kursor & lip-sync, plus pemuat sprite `assets/mascot/` |
| `src/Painter.cs` | Ganti gaya kartu gelap di `DialogPainter`, `Toast`, dan `Orb` ke palet Sky-Cloud + integrasi `MascotAvatar` dan partikel |
| `src/ChatWindow.cs` & `src/ChatView.cs` | Header langit berawan, bubble membal, **Voice Stage Bar** dengan 16-band live waveform, gelembung *live transcript* (`hearing:`), tombol batal/potong bicara |
| `src/TypeWindow.cs` | Sesuaikan kotak ketik ke tema Sky-Cloud kapsul putih + animasi kirim |
| `src/Voice.cs` | Tangani pesan baru `hearing:<teks>` dari Python dan hubungkan meter suara ke `ChatWindow` & `Orb` |
| `friday_ears.py` | Tulis spektrum/amplitudo audio real-time ke `"Friday_VoiceMeter"` di `record()`, dan kirim transkrip sementara `hearing:` untuk ucapan panjang di mode bicara |
| `friday_voice_preview.py` *(baru)* | Helper CLI kecil yang dipanggil `FridaySettings.exe` untuk memutar pratinjau suara (Supertonic / edge-tts) dan tes tangkap mikrofon 3 detik |
| `settings/FridaySettings.cs` | Redesain penuh ke tema Sky-Cloud + halaman interaktif *Karakter & Personality*, *Suara & Pendengaran* (dengan tombol tes), dan *Memori & Pengetahuan* (`friday.db`) |
| `build-settings.ps1` | Sertakan referensi assembly tambahan bila diperlukan (mis. SQLite pembaca via helper Python atau interop ringan) dan kompilasi ulang `FridaySettings.exe` |

---

## 6. Urutan Eksekusi (Bertahap & Aman Diuji)

1. **Tahap UI-1 — Design System, Motion & Maskot Placeholder (`src/Theme.cs`, `src/Motion.cs`, `src/Mascot.cs`)**
   Bangun palet Sky-Cloud, komponen kartu kartunis ber-outline, animasi membal + partikel `✦`, dan maskot awan ekspresif di Orb serta Toast. Pastikan `ClipboardOverlay.ps1` kompilasi bersih dan ringan di CPU.
2. **Tahap UI-2 — Live Voice Waveform & Live Transcript di Mode Bicara (`friday_ears.py`, `src/ChatView.cs`, `src/Voice.cs`)**
   Pasang `MemoryMappedFile` meter suara, Voice Stage Bar 60 FPS, gelembung *live capture* saat kamu berbicara, serta tombol batal/sela bicara.
3. **Tahap UI-3 — Redesain Kartu Info, Now Playing, & Kotak Ketik (`src/Painter.cs`, `src/TypeWindow.cs`)**
   Selaraskan kartu Briefing, PC Status, Now Playing (tetap bisa memadukan warna sampul album secara lembut di atas kartu terang), dan `TypeWindow`.
4. **Tahap UI-4 — Friday Studio Settings Interaktif (`settings/FridaySettings.cs`, `friday_voice_preview.py`)**
   Rombak `FridaySettings.exe` ke tema Sky-Cloud dengan kartu suara + tombol **▶ Dengar Contoh**, tes mikrofon hidup, preset & chip *Personality* (`knowledge/friday.md`) + tes chat singkat, serta pengelola memori `friday.db`.
5. **Tahap UI-5 — Pengujian Menyeluruh**
   Tambah unit test Python untuk `Friday_VoiceMeter`, penyusun persona, dan helper pratinjau suara; kompilasi ulang overlay & `FridaySettings.exe`; uji latensi dan pemakaian RAM/CPU.
