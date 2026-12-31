# Saran Perbaikan dan Ekspansi Friday

Ditulis 31 Desember 2026, berdasarkan isi repo dan riwayat pengembangan sejauh ini.

## Ringkasan

Friday sudah punya dua sisi:

1. **Asisten laptop**: overlay, perintah suara, hotkey folder, media, monitor PC, jadwal, dan mode fokus. Fiturnya sudah lengkap, tinggal dirawat.
2. **Teman ngobrol**: SEA-LION 8B, persona, memori, dan standby. Nilaimu sekarang 6/10, dan di sinilah arah utamanya.

Fitur baru sudah tidak terlalu dibutuhkan. Yang paling menentukan sekarang:

- data latih yang bagus,
- pendengaran yang akurat,
- fondasi kode yang aman untuk eksperimen.

> [!IMPORTANT]
> Urutan yang disarankan: **amankan fondasi**, lalu **kumpulkan data dan evaluasi**, lalu **fine-tuning**, lalu **perbaiki suara**. Ekspansi fitur dikerjakan terakhir. Detailnya ada di [Roadmap](#roadmap).

---

## 1. Fondasi (kerjakan dulu, kecil tapi penting)

### 1.1 Git belum mengikuti kondisi terakhir
Commit terakhir `0ee9edc`, sementara banyak file sudah berubah tanpa di-commit (`friday_chat.py`, `friday_ears.py`, `friday_media.py`, `knowledge/friday.md`, dan lainnya). `coba.py`, `pancingan.py`, dan `docs/` belum pernah masuk Git sama sekali.

- Commit sekarang, sebelum eksperimen fine-tuning:
  ```powershell
  git add -A; git status; git commit -m "Fase 1-2, SEA-LION, coba.py dan pancingan"
  ```
- Ke depannya, commit setiap kali selesai mengerjakan satu hal, terutama sebelum mengganti persona atau model. Dengan begitu, kalau Friday tiba-tiba jadi lebih kaku, kamu bisa melacak perubahan mana penyebabnya.
- Tambahkan `FridaySettings.exe` ke `.gitignore`. File hasil build tidak perlu ada di repo; buat ulang dengan `build-settings.ps1`.

### 1.2 `friday.log` tidak punya batas ukuran dan berisi obrolan pribadi
Fungsi `log()` di `friday_ears.py` (sekitar baris 410) terus menambah baris, hanya mencatat jam tanpa tanggal, dan menyimpan isi obrolan dalam teks biasa.

- Rotasi log: kalau sudah lebih dari 1 MB, ubah nama jadi `friday.log.1`, lalu mulai file baru.
- Catat tanggal juga (`%Y-%m-%d %H:%M:%S`), supaya log dari beberapa hari bisa dibedakan.
- Tambahkan opsi `"log_chat": false` agar isi obrolan tidak dicatat saat tidak sedang debugging.

### 1.3 README dan dokumentasi tertinggal
README masih menyebut `llama3:8b` sebagai model chat dan belum menjelaskan SEA-LION, memori, `coba.py`, maupun ekstensi Brave `spotify-autoplay`.

- Perbarui bagian model, instalasi, dan "cara melatih Friday".
- Lengkapi `config.example.json` sampai sama dengan semua key yang benar-benar dibaca kode (`chat_model`, `auto_memory`, `log_chat`, dan lainnya).

### 1.4 Folder `.github/modernize`
Isinya hook telemetri dari tool lain, bukan bagian dari Friday. Kalau tidak dipakai, hapus atau masukkan ke `.gitignore` sebelum repo dipublikasikan.

### 1.5 Pemakaian RAM
Log lama mencatat `MemoryError`. Model SEA-LION 8B (sekitar 4,9 GB), Whisper, Vosk, Supertonic, dan Brave bisa berjalan bersamaan.

- Tambahkan pengecekan RAM di `health check`: kalau sisa RAM di bawah 2 GB, beri peringatan sebelum masuk mode bicara.
- Pastikan `keep_alive` di Ollama tidak terlalu lama, agar model dilepas dari memori saat Friday standby lama.

---

## 2. Kualitas Ngobrol (inti proyek)

### 2.1 Selesaikan pengumpulan data
Targetnya 400 contoh: 50 per kategori di `pancingan.py`. Sekarang baru 51, semuanya tanpa kategori.

Tips agar datanya berkualitas:

| Lakukan | Hindari |
|---|---|
| `/ganti` dengan kalimat yang benar-benar kamu ingin dengar | Menyetujui balasan yang cuma "lumayan" |
| Variasikan panjang jawaban: ada yang pendek, ada yang panjang | Semua balasan dibuat 3–5 kalimat |
| Biarkan sebagian balasan tanpa pertanyaan di akhir | Pola yang sama berulang ("Kedengarannya…", "Wajar kok…") |
| Tulis pancingan dengan gaya ketikanmu sendiri | Cerita asli yang menyebut nama orang sungguhan |

> [!TIP]
> Variasi gaya pembuka itu penting. Kalau 300 dari 400 contoh diawali "Kedengarannya…", model hasil fine-tuning akan mengulang kata itu terus. Itu jenis cringe yang baru.

### 2.2 Alat cek dataset
Buat skrip kecil `cek_dataset.py` yang melaporkan:

- **kalimat pembuka paling sering** di balasan Friday, untuk mendeteksi pola berulang;
- **persentase balasan yang diakhiri "?"**, idealnya di bawah 40%;
- **panjang rata-rata per kategori**;
- **duplikat**. `coba.py` menyimpan seluruh riwayat di tiap baris, jadi satu obrolan 5 giliran menghasilkan 5 baris yang saling tumpang tindih. Untuk SFT hal ini bisa diterima, tapi perlu dihitung agar tidak ada satu obrolan yang terlalu mendominasi;
- **kata sensitif** (nama orang, nomor, alamat) yang perlu disamarkan sebelum diunggah ke cloud.

### 2.3 Evaluasi yang bisa diulang
`uji_model.py` sekarang berisi 9 skenario dan penilaiannya manual.

- Sisihkan **10% data** (sekitar 40 contoh, pilih per skenario, bukan acak per baris) sebagai data uji yang **tidak pernah ikut dilatih**.
- Uji buta: tampilkan balasan model lama dan model baru secara acak sebagai "A" dan "B", lalu kamu pilih yang lebih baik. Skrip mencatat skor menangnya.
- Tambahkan cek otomatis yang murah: memakai "kau"/"Anda", mengaku punya hobi, mengarang memori, membuka dengan sapaan ulang.

### 2.4 Perbaikan prompt yang masih layak dicoba
Sambil menunggu data cukup:

- **Ringkasan obrolan lama** (belum dikerjakan dari Fase 1). Kalau riwayat melebihi batas, giliran lama diringkas jadi 2–3 kalimat, tidak langsung dibuang.
- **Deteksi kebutuhan** sebelum menjawab: mau didengar, minta saran, atau bercanda. Bisa memakai kata kunci sederhana dulu, lalu menambahkan panduan ke `turn_guide`. Dari data `/ganti` kamu nanti akan terlihat kategori mana yang paling sering salah.

---

## 3. Fine-tuning

### 3.1 Pipeline yang disiapkan dari sekarang
Supaya begitu data mencapai 400 bisa langsung jalan:

```mermaid
flowchart LR
    A["dataset.jsonl"] --> B["cek_dataset.py: bersihkan dan samarkan"]
    B --> C["split 80/10/10 per skenario"]
    C --> D["Colab: Unsloth QLoRA SFT"]
    D --> E["uji buta vs model dasar"]
    E -->|menang| F["export GGUF + Modelfile"]
    F --> G["ollama create friday-v1"]
    E -->|kalah| A
```

| Bagian | Saran awal |
|---|---|
| Model dasar | SEA-LION v3 8B. Adapter terikat ke model ini, jadi jangan ganti model di tengah jalan |
| Metode | QLoRA 4-bit + SFT. DPO belakangan, memakai pasangan `rejected` dari `/ganti` |
| Hyperparameter | rank 16, alpha 32, lr 2e-4, 2 epoch, max length 2048 |
| Tempat | Google Colab (T4/L4). VRAM 6 GB di laptop tidak cukup untuk 8B |
| Hasil | GGUF Q4_K_M, sekitar 4,9 GB, dipakai lewat `chat_model: "friday-v1"` |

### 3.2 Hal yang perlu diwaspadai
- **System prompt saat latihan sama dengan saat dipakai.** Dataset menyimpan system prompt dari waktu data dibuat. Kalau persona di `knowledge/friday.md` berubah, model hasil latihan bisa jadi tidak konsisten. Pilihannya: bekukan persona selama pengumpulan data, atau ganti system prompt di seluruh dataset dengan versi final sebelum training.
- **Overfitting.** Kalau model mulai menyalin kalimat dari data latih persis kata per kata, kurangi epoch.
- **Privasi.** Data keluar dari laptop saat diunggah ke Colab. Samarkan atau buang cerita yang menyangkut orang lain.

---

## 4. Suara dan Pendengaran

Salah dengar ("Haribu paket-paketnya", "Utarlaku enak di-spotify") membuat Friday terlihat tidak nyambung, padahal yang salah inputnya. Fine-tuning tidak memperbaiki ini.

| Langkah | Dampak | Biaya |
|---|---|---|
| `chat_whisper_model: "medium"` untuk mode bicara | Akurasi bahasa Indonesia naik jelas | Lebih lambat, RAM +1–2 GB |
| `initial_prompt` Whisper berisi kata yang sering kamu pakai (nama, istilah kuliah, "Friday", "Spotify") | Nama dan istilah lebih jarang meleset | Gratis |
| VAD (Silero di faster-whisper, `vad_filter=True`) | Mengurangi teks hantu dari keheningan | Gratis |
| Tampilkan transkrip sebelum dijawab, dengan opsi "bukan itu" untuk koreksi cepat | Salah dengar tidak terlanjur dijawab | Kecil |
| Catat pasangan (audio salah dengar, teks benar) | Bahan kalau nanti mau fine-tune Whisper | Kecil |

**Suara Friday (TTS):** setelah gaya bicara membaik, coba bandingkan suara Supertonic dengan edge-tts `id-ID-GadisNeural` untuk bahasa Indonesia. Logat yang pas membuat kalimat yang sama terdengar jauh lebih natural.

---

## 5. Ekspansi Fitur (setelah inti beres)

Diurutkan dari yang paling cocok dengan arah companion:

1. **Memori yang bisa dilihat dan diedit**: halaman di FridaySettings yang menampilkan isi `friday.db`, dengan tombol hapus dan edit. Lebih nyaman daripada "apa yang kamu ingat" lewat suara.
2. **Sapaan proaktif berbasis memori (Fase 4)**: misalnya "Kemarin kamu bilang mau sidang, gimana tadi?". Maksimal 1–2 kali sehari, ada jam tenang, dan bisa dimatikan.
3. **Jurnal harian otomatis**: di akhir hari, Friday merangkum obrolan jadi 3 kalimat dan menyimpannya lokal. Ini juga sumber memori episodik yang lebih bersih.
4. **Mood tracker ringan**: dari obrolan, Friday mencatat suasana hati per hari (senang, capek, sedih). Hasilnya grafik mingguan di Settings. Hanya lokal, dan pengguna bisa menghapusnya.
5. **Mode latihan bahasa Inggris**: role play wawancara magang atau presentasi, dengan koreksi singkat di akhir sesi.
6. **Integrasi kuliah**: membaca file RPS atau jadwal dari folder semester, lalu mengingatkan deadline lewat obrolan, tidak hanya lewat toast.

> [!WARNING]
> Jangan tambahkan fitur kontrol laptop baru di mode bicara tanpa daftar aksi yang aman (allowlist). LLM 8B bisa salah tafsir, dan "shutdown" atau "close window" yang terpicu tanpa sengaja akan sangat mengganggu.

---

## 6. Portofolio

Proyek ini menarik untuk lamaran magang (AI lokal, privasi, multimodal). Supaya terlihat matang:

- **README baru** dengan diagram arsitektur (C# overlay, Python ears/chat, Ollama, SQLite), GIF orb dan kartu musik, serta tabel perintah.
- **Tulisan singkat "proses fine-tuning"**: berisi skor Llama 3 (1,6), SEA-LION dengan prompt (2,6 lalu 6), dan hasil setelah fine-tuning. Perbandingan berbasis angka seperti ini jarang ada di portofolio mahasiswa.
- **CI sederhana**: GitHub Actions yang menjalankan `pytest` di setiap push.
- **Bersihkan data pribadi**: nama default di `src/` dan `make-voice.ps1`, koordinat di config contoh, dan isi `knowledge/`.

---

## Roadmap

| Tahap | Isi | Selesai kalau |
|---|---|---|
| **A. Fondasi** (1 hari) | Commit Git, rotasi log, `.gitignore`, README sesuai kondisi | `git status` bersih, log tidak melebihi 1 MB |
| **B. Data** (1–2 minggu) | Isi 400 contoh lewat `coba.py`, buat `cek_dataset.py` | Tiap kategori ≥ 50, pertanyaan di akhir < 40% |
| **C. Evaluasi** (2–3 hari) | Data uji 10%, uji buta A/B | Skor dasar SEA-LION tercatat |
| **D. Fine-tuning** (2–4 hari) | Colab QLoRA, export GGUF, `ollama create` | Menang ≥ 60% di uji buta, nilaimu ≥ 8 |
| **E. Pendengaran** (paralel dengan B) | Whisper medium, initial prompt, VAD | Salah dengar jelas berkurang di log |
| **F. Ekspansi** | Memori di Settings, sapaan proaktif, jurnal | Sesuai prioritas di bagian 5 |
| **G. Portofolio** | README, GIF, tulisan proses, CI | Repo publik siap ditunjukkan |

## Yang sebaiknya tidak dilakukan sekarang

- **Ganti model dasar lagi.** Kecuali muncul model bahasa Indonesia yang jelas lebih bagus dan muat di 6 GB. Setiap ganti model, dataset dan evaluasi harus diulang.
- **Menambah "emotion engine" atau LLM kedua.** Satu model ditambah aturan sederhana di Python lebih stabil di laptopmu.
- **Fine-tuning sebelum 300 contoh.** Hasilnya cenderung menyalin data, bukan meniru gayanya.
- **Menumpuk fitur kontrol laptop.** Bagian itu sudah cukup lengkap. Waktumu lebih bernilai untuk kualitas ngobrol.
