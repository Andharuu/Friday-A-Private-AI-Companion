"""Pengaturan Friday dengan tampilan: python friday_settings.py (atau klik dua kali friday-settings.vbs).

Mengedit config.json, tugas.txt dan catatan.txt. Kunci yang tidak dikenal dibiarkan apa adanya.
Overlay (C#) membaca config.json hanya saat mulai, jadi perubahan berlaku setelah Friday dimulai ulang.
"""
import json
import os
import queue
import re
import subprocess
import sys
import threading
import tkinter as tk
from tkinter import messagebox, ttk

import friday_doctor as doctor

HERE = os.path.dirname(os.path.abspath(__file__))
CONFIG = os.path.join(HERE, "config.json")
NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)
DAYS = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"]
HOTKEY = re.compile(r"^ctrl\+alt\+[a-z0-9]$")
TIME = re.compile(r"^([01]?\d|2[0-3]):[0-5]\d$")
FALSE = ("false", "0", "no", "off")


# ---------- LOGIKA (tanpa tampilan, bisa dites) ----------
class Field:
    """Satu kunci config. kind: str, bool (nilai JSON asli), flag ("true"/"false" sebagai teks,
    karena C# membandingkan teksnya), int, numstr (angka sebagai teks, seperti dibaca C#), coord."""

    def __init__(self, key, label, kind="str", default="", choices=(), hint="", low=None, high=None):
        self.key, self.label, self.kind, self.default = key, label, kind, default
        self.choices, self.hint, self.low, self.high = tuple(choices), hint, low, high


def to_widget(field, value):
    """Nilai di config -> nilai untuk kolom isian; kunci yang belum ada memakai bawaan."""
    if value is None:
        value = field.default
    if field.kind == "bool":
        return value if isinstance(value, bool) else str(value).strip().lower() == "true"
    if field.kind == "flag":
        return str(value).strip().lower() not in FALSE
    return str(value)


def from_widget(field, raw):
    """Isi kolom -> nilai untuk config. ValueError (pesan siap tampil) kalau isinya tidak sah."""
    if field.kind == "bool":
        return bool(raw)
    if field.kind == "flag":
        return "true" if raw else "false"
    text = str(raw).strip()
    if field.kind in ("int", "numstr"):
        try:
            number = int(text)
        except ValueError:
            raise ValueError("%s harus angka bulat" % field.label)
        if (field.low is not None and number < field.low) or (field.high is not None and number > field.high):
            raise ValueError("%s harus antara %s dan %s" % (field.label, field.low, field.high))
        return number if field.kind == "int" else str(number)
    if field.kind == "coord":
        try:
            float(text)
        except ValueError:
            raise ValueError("%s harus angka, misalnya -7.2575" % field.label)
    return text


def apply_field(config, field, raw):
    """Tulis nilai ke config; kunci yang belum ada dan nilainya sama dengan bawaan tidak ditulis."""
    value = from_widget(field, raw)
    default = from_widget(field, to_widget(field, None))
    if field.key in config or value != default:
        config[field.key] = value


def read_config(path=CONFIG):
    """-> dict. {} kalau belum ada. ValueError kalau isinya rusak."""
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8-sig") as f:
        data = json.load(f)
    if not isinstance(data, dict):
        raise ValueError("isi config.json harus berupa objek JSON")
    return data


def write_config(config, path=CONFIG):
    """Simpan dengan cadangan .bak dan penggantian atomik, supaya overlay tidak membaca file setengah jadi."""
    text = json.dumps(config, indent=2, ensure_ascii=False) + "\n"
    temp = path + ".tmp"
    with open(temp, "w", encoding="utf-8") as f:
        f.write(text)
    if os.path.exists(path):
        with open(path, "rb") as old, open(path + ".bak", "wb") as backup:
            backup.write(old.read())
    os.replace(temp, path)


def section(config, key):
    value = config.get(key)
    return value if isinstance(value, dict) else {}


def apps_rows(config):
    return [(n, str(v.get("path", "")), str(v.get("args", ""))) for n, v in section(config, "apps").items()
            if isinstance(v, dict)]


def apps_apply(config, rows):
    old = section(config, "apps")
    config["apps"] = {}
    for name, path, args in rows:
        entry = dict(old[name]) if isinstance(old.get(name), dict) else {}
        entry.update(path=path, args=args)
        config["apps"][name] = entry


def folders_rows(config):
    return [(n, str(p)) for n, p in section(config, "folders").items()]


def folders_apply(config, rows):
    config["folders"] = {name: path for name, path in rows}


def hotkeys_rows(config):
    return [(k, str(v)) for k, v in section(config, "hotkeys").items()]


def hotkeys_apply(config, rows):
    config["hotkeys"] = {key: action for key, action in rows}


def moods_rows(config):
    return [(k, str(v)) for k, v in section(config, "moods").items()]


def moods_apply(config, rows):
    if rows or "moods" in config:
        config["moods"] = {pattern: query for pattern, query in rows}


def modes_rows(config):
    rows = []
    for name, mode in section(config, "modes").items():
        mode = mode if isinstance(mode, dict) else {}
        steps = mode.get("open") if isinstance(mode.get("open"), list) else []
        rows.append((name, "; ".join(map(str, steps)), str(mode.get("focus", 0))))
    return rows


def modes_apply(config, rows):
    old = section(config, "modes")
    config["modes"] = {}
    for name, steps, focus in rows:
        mode = dict(old[name]) if isinstance(old.get(name), dict) else {}
        mode["open"] = [s.strip() for s in steps.split(";") if s.strip()]
        mode["focus"] = int(focus or 0)
        config["modes"][name] = mode


def schedule_rows(config):
    rows = []
    for day in DAYS:
        for item in section(config, "schedule").get(day) or []:
            if isinstance(item, dict):
                rows.append((day, str(item.get("time", "")), str(item.get("name", "")), str(item.get("room", ""))))
    return rows


def schedule_apply(config, rows):
    old = section(config, "schedule")
    week = {k: v for k, v in old.items() if k not in DAYS}      # kunci lain dibiarkan
    for day in DAYS:
        lessons = sorted((r for r in rows if r[0] == day), key=lambda r: r[1].zfill(5))
        if lessons or day in old:
            week[day] = [{"time": t, "name": n, "room": room} for _, t, n, room in lessons]
    config["schedule"] = week


def validate(config):
    """Daftar masalah yang membuat config tidak boleh disimpan."""
    errors = []
    for key in section(config, "hotkeys"):
        if not HOTKEY.match(str(key)):
            errors.append("Hotkey '%s' tidak sah: pakai ctrl+alt+huruf atau angka" % key)
    for day, items in section(config, "schedule").items():
        for item in items if isinstance(items, list) else []:
            if isinstance(item, dict) and not TIME.match(str(item.get("time", ""))):
                errors.append("Jam '%s' di jadwal %s tidak sah (HH:MM)" % (item.get("time"), day))
    for pattern in section(config, "moods"):
        try:
            re.compile(pattern)
        except re.error as error:
            errors.append("Pola suasana '%s' tidak sah: %s" % (pattern, error))
    return errors


def overlay_pids():
    """ID proses PowerShell yang menjalankan ClipboardOverlay.ps1."""
    script = ("Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and "
              "$_.CommandLine -like '*ClipboardOverlay.ps1*' } | ForEach-Object { $_.ProcessId }")
    out = subprocess.run(["powershell", "-NoProfile", "-Command", script], capture_output=True,
                         text=True, timeout=20, creationflags=NO_WINDOW).stdout
    return [int(x) for x in out.split() if x.isdigit()]


def restart_friday():
    """Matikan overlay beserta telinganya, lalu nyalakan lagi lewat friday.vbs. -> jumlah proses yang dimatikan."""
    pids = overlay_pids()
    for pid in pids:
        subprocess.run(["taskkill", "/PID", str(pid), "/F", "/T"], capture_output=True, creationflags=NO_WINDOW)
    os.startfile(os.path.join(HERE, "friday.vbs"))
    return len(pids)


# ---------- DAFTAR KOLOM ----------
VOICES = ("en-GB-SoniaNeural", "en-US-JennyNeural", "id-ID-GadisNeural", "id-ID-ArdiNeural")
GENERAL = [
    Field("assistant_name", "Nama asisten", default="Friday", hint="Kata panggil. Harus ada di kamus Vosk"),
    Field("user_name", "Namamu", hint="Cara Friday memanggilmu"),
    Field("voice", "Suara perintah", default="en-GB-SoniaNeural", choices=VOICES, hint="Suara edge-tts"),
    Field("latitude", "Lintang", "coord", "-7.2575", hint="Untuk cuaca (Open-Meteo)"),
    Field("longitude", "Bujur", "coord", "112.7521"),
    Field("project_folder", "Folder proyek", hint="Dibuka oleh mode coding"),
]
LISTENING = [
    Field("wake_word", "Panggil dengan nama", "bool", True, hint="Mati = hanya Ctrl+Alt+Space"),
    Field("follow_up", "Perintah lanjutan", "bool", False, hint="Setelah next song atau volume, langsung dengar lagi"),
    Field("verify_wake", "Cek ulang nama dengan Whisper", "bool", False,
          hint="Lebih jarang salah picu, tapi lebih susah dipanggil"),
    Field("whisper_model", "Model Whisper perintah", default="small.en",
          choices=("tiny.en", "base.en", "small.en", "medium.en"), hint="base.en kalau terasa lambat"),
]
TALK = [
    Field("chat_model", "Model obrolan", default="llama3:8b", hint="Model Ollama yang terpasang"),
    Field("vision_model", "Model gambar", default="gemma3:4b", hint="Dipakai saat ada lampiran gambar"),
    Field("chat_language", "Bahasa obrolan", default="id", choices=("id", "en")),
    Field("chat_whisper_model", "Model Whisper obrolan", default="small", choices=("tiny", "base", "small", "medium"),
          hint="Multibahasa, diunduh saat pertama dipakai"),
    Field("local_voice", "Suara lokal", default="F1", choices=("F1", "M1", "off"),
          hint="Suara Supertonic. off = pakai suara edge-tts di bawah"),
    Field("chat_voice", "Suara edge-tts obrolan", default="id-ID-GadisNeural", choices=VOICES),
    Field("auto_memory", "Catat hal tentang kamu otomatis", "flag", "true", hint="Disimpan lokal di folder memory"),
    Field("log_chat", "Catat isi obrolan ke friday.log", "flag", "true",
          hint="Matikan kalau tidak sedang mencari masalah"),
    Field("chat_keep_alive", "Tahan model di memori", default="5m",
          hint="Misalnya 2m atau 5m. Pendek = RAM cepat lega saat standby"),
    Field("volume_loud", "Batas volume kencang (%)", "int", 70, low=0, high=100, hint="Friday memperingatkan di atas ini"),
    Field("volume_soft", "Batas volume pelan (%)", "int", 15, low=0, high=100),
    Field("talk_close", "Tutup aplikasi saat mulai ngobrol", "flag", "true", hint="Jendela ditutup baik-baik"),
    Field("talk_keep", "Aplikasi yang tidak ditutup", hint="Nama proses dipisah koma, misalnya spotify,code"),
]
DISPLAY = [
    Field("orb", "Orb melayang", default="auto", choices=("auto", "always", "false")),
    Field("orb_position", "Posisi orb", default="right", choices=("left", "right")),
    Field("clipboard_toasts", "Notifikasi clipboard", "flag", "true"),
    Field("alerts", "Peringatan baterai, Wi-Fi, drive", "flag", "true"),
    Field("proactive", "Friday menawarkan bantuan sendiri", "flag", "true"),
    Field("proactive_gap", "Jeda antar tawaran (menit)", "numstr", "20", low=0, high=1440),
    Field("snooze_minutes", "Tunda setelah 'nanti' (menit)", "numstr", "30", low=0, high=1440),
    Field("break_after", "Tawarkan istirahat setelah (menit)", "numstr", "120", low=0, high=1440),
    Field("quiet_from", "Mulai senyap (jam 0-23)", "numstr", "22", low=0, high=23),
    Field("quiet_to", "Selesai senyap (jam 0-23)", "numstr", "7", low=0, high=23),
    Field("type_key", "Tombol tambahan kotak ketik"),
    Field("task_view_offset", "Geser nomor jendela", "numstr", "0", low=-20, high=20),
]


# ---------- TAMPILAN ----------
class Form(ttk.Frame):
    def __init__(self, master, fields, intro=""):
        super().__init__(master, padding=12)
        self.fields, self.vars, self.boxes = fields, {}, {}
        row = 0
        if intro:
            ttk.Label(self, text=intro, wraplength=660, foreground="#555").grid(
                row=0, column=0, columnspan=3, sticky="w", pady=(0, 8))
            row = 1
        for f in fields:
            ttk.Label(self, text=f.label).grid(row=row, column=0, sticky="w", pady=3, padx=(0, 12))
            if f.kind in ("bool", "flag"):
                var = tk.BooleanVar()
                box = ttk.Checkbutton(self, variable=var)
            elif f.choices:
                var = tk.StringVar()
                box = ttk.Combobox(self, textvariable=var, values=list(f.choices), width=30)
            else:
                var = tk.StringVar()
                box = ttk.Entry(self, textvariable=var, width=33)
            box.grid(row=row, column=1, sticky="w", pady=3)
            if f.hint:
                ttk.Label(self, text=f.hint, wraplength=300, foreground="#666").grid(
                    row=row, column=2, sticky="w", padx=10)
            self.vars[f.key], self.boxes[f.key] = var, box
            row += 1
        self.columnconfigure(2, weight=1)

    def load(self, config):
        for f in self.fields:
            self.vars[f.key].set(to_widget(f, config.get(f.key)))

    def apply(self, config):
        for f in self.fields:
            apply_field(config, f, self.vars[f.key].get())

    def set_choices(self, key, values):
        self.boxes[key]["values"] = list(values)


class RowDialog(tk.Toplevel):
    """Isian satu baris tabel. result = tuple nilai, atau None kalau dibatalkan."""

    def __init__(self, master, title, columns, values, choices, normalize, check):
        super().__init__(master)
        self.title(title)
        self.transient(master)
        self.resizable(False, False)
        self.result, self.normalize, self.check, self.vars = None, normalize, check, []
        frame = ttk.Frame(self, padding=12)
        frame.pack()
        for i, (cid, label) in enumerate(columns):
            ttk.Label(frame, text=label).grid(row=i, column=0, sticky="w", pady=3, padx=(0, 8))
            var = tk.StringVar(value=values[i] if values else "")
            options = choices.get(cid)
            box = (ttk.Combobox(frame, textvariable=var, values=list(options), width=44) if options
                   else ttk.Entry(frame, textvariable=var, width=47))
            box.grid(row=i, column=1, pady=3)
            self.vars.append(var)
        self.error = ttk.Label(frame, foreground="#b00020", wraplength=380)
        self.error.grid(row=len(columns), column=0, columnspan=2, sticky="w")
        buttons = ttk.Frame(frame)
        buttons.grid(row=len(columns) + 1, column=0, columnspan=2, sticky="e", pady=(8, 0))
        ttk.Button(buttons, text="Batal", command=self.destroy).pack(side="right")
        ttk.Button(buttons, text="OK", command=self.accept).pack(side="right", padx=6)
        self.bind("<Return>", lambda e: self.accept())
        self.bind("<Escape>", lambda e: self.destroy())
        self.wait_visibility()
        self.grab_set()
        master.wait_window(self)

    def accept(self):
        values = self.normalize(tuple(v.get().strip() for v in self.vars))
        problem = self.check(values)
        if problem:
            self.error.configure(text=problem)
            return
        self.result = values
        self.destroy()


class Table(ttk.Frame):
    """Tabel yang bisa ditambah, diubah dan dihapus lewat jendela isian."""

    def __init__(self, master, columns, choices=None, normalize=None, check=None, unique=0, hint="", widths=None):
        super().__init__(master, padding=12)
        self.columns, self.choices, self.unique = columns, choices or {}, unique
        self.normalize, self.extra_check, self.data = normalize or (lambda v: v), check, []
        if hint:
            ttk.Label(self, text=hint, wraplength=660, foreground="#555").pack(anchor="w", pady=(0, 8))
        holder = ttk.Frame(self)
        holder.pack(fill="both", expand=True)
        self.tree = ttk.Treeview(holder, columns=[c for c, _ in columns], show="headings", height=12)
        for i, (cid, title) in enumerate(columns):
            self.tree.heading(cid, text=title)
            self.tree.column(cid, width=(widths or {}).get(cid, 160), anchor="w")
        scroll = ttk.Scrollbar(holder, command=self.tree.yview)
        self.tree.configure(yscrollcommand=scroll.set)
        self.tree.pack(side="left", fill="both", expand=True)
        scroll.pack(side="right", fill="y")
        buttons = ttk.Frame(self)
        buttons.pack(fill="x", pady=(8, 0))
        ttk.Button(buttons, text="Tambah", command=self.add).pack(side="left")
        ttk.Button(buttons, text="Ubah", command=self.edit).pack(side="left", padx=6)
        ttk.Button(buttons, text="Hapus", command=self.remove).pack(side="left")
        self.tree.bind("<Double-1>", lambda e: self.edit())

    def set_rows(self, rows):
        self.data = [tuple(r) for r in rows]
        self.refresh()

    def refresh(self):
        self.tree.delete(*self.tree.get_children())
        for i, row in enumerate(self.data):
            self.tree.insert("", "end", iid=str(i), values=row)

    def selected(self):
        picked = self.tree.selection()
        return int(picked[0]) if picked else None

    def problem(self, values, skip=None):
        if not values[self.unique]:
            return "%s tidak boleh kosong" % self.columns[self.unique][1]
        for i, row in enumerate(self.data):
            if i != skip and row[self.unique].lower() == values[self.unique].lower():
                return "%s '%s' sudah ada" % (self.columns[self.unique][1], values[self.unique])
        return self.extra_check(values) if self.extra_check else None

    def ask(self, title, values=None, skip=None):
        dialog = RowDialog(self.winfo_toplevel(), title, self.columns, values, self.choices, self.normalize,
                           lambda v: self.problem(v, skip))
        return dialog.result

    def add(self):
        row = self.ask("Tambah")
        if row:
            self.data.append(row)
            self.refresh()

    def edit(self):
        index = self.selected()
        if index is None:
            return
        row = self.ask("Ubah", self.data[index], index)
        if row:
            self.data[index] = row
            self.refresh()

    def remove(self):
        index = self.selected()
        if index is not None:
            del self.data[index]
            self.refresh()


class TableTab(Table):
    def __init__(self, master, rows_from, apply_to, **options):
        super().__init__(master, **options)
        self.rows_from, self.apply_to = rows_from, apply_to

    def load(self, config):
        self.set_rows(self.rows_from(config))

    def apply(self, config):
        self.apply_to(config, self.data)


class TextTab(ttk.Frame):
    """Editor teks untuk file di samping config (tugas.txt, catatan.txt)."""

    def __init__(self, master, filename, hint, path=None):
        super().__init__(master, padding=12)
        self.path = path or os.path.join(HERE, filename)
        ttk.Label(self, text=hint, wraplength=660, foreground="#555").pack(anchor="w", pady=(0, 8))
        self.text = tk.Text(self, wrap="word", undo=True, height=18, font=("Consolas", 10))
        self.text.pack(fill="both", expand=True)

    def load(self, config=None):
        try:
            with open(self.path, encoding="utf-8-sig") as f:
                content = f.read()
        except OSError:
            content = ""
        self.text.delete("1.0", "end")
        self.text.insert("1.0", content)
        self.text.edit_reset()

    def apply(self, config=None):
        pass        # tidak ada yang masuk ke config.json

    def content(self):
        return self.text.get("1.0", "end-1c")

    def save(self):
        content = self.content()
        if not content.strip() and not os.path.exists(self.path):
            return
        temp = self.path + ".tmp"
        with open(temp, "w", encoding="utf-8") as f:
            f.write(content.rstrip("\n") + "\n" if content.strip() else "")
        os.replace(temp, self.path)


class DoctorTab(ttk.Frame):
    def __init__(self, master, get_config):
        super().__init__(master, padding=12)
        self.get_config, self.results = get_config, queue.Queue()
        ttk.Label(self, text="Memeriksa paket, config, mikrofon, Ollama, dan model.", foreground="#555").pack(anchor="w")
        ttk.Button(self, text="Jalankan pemeriksaan", command=self.start).pack(anchor="w", pady=8)
        self.output = tk.Text(self, height=18, state="disabled", font=("Consolas", 10))
        self.output.pack(fill="both", expand=True)

    def apply(self, config=None):
        pass        # tab ini hanya membaca

    def start(self):
        self.show("Memeriksa...\n")
        threading.Thread(target=lambda: self.results.put(doctor.run()), daemon=True).start()
        self.after(300, self.poll)

    def poll(self):
        try:
            results = self.results.get_nowait()
        except queue.Empty:
            self.after(300, self.poll)
            return
        lines = ["[%-4s] %-18s %s" % r for r in results]
        failed = sum(r[0] == doctor.FAIL for r in results)
        warned = sum(r[0] == doctor.WARN for r in results)
        self.show("\n".join(lines) + "\n\n%d gagal, %d peringatan.\n" % (failed, warned))

    def show(self, text):
        self.output.configure(state="normal")
        self.output.delete("1.0", "end")
        self.output.insert("1.0", text)
        self.output.configure(state="disabled")


def hotkey_check(values):
    return None if HOTKEY.match(values[0]) else "Hotkey harus berbentuk ctrl+alt+huruf atau angka, misalnya ctrl+alt+k"


def mood_check(values):
    try:
        re.compile(values[0])
    except re.error as error:
        return "Pola tidak sah: %s" % error
    return None if values[1] else "Pencarian YouTube tidak boleh kosong"


def mode_check(values):
    return None if re.match(r"^\d*$", values[2]) else "Fokus harus angka menit"


def lesson_check(values):
    if not TIME.match(values[1]):
        return "Jam harus berbentuk HH:MM, misalnya 08:00"
    return None if values[2] else "Nama kuliah tidak boleh kosong"


class App(tk.Tk):
    def __init__(self, path=CONFIG):
        super().__init__()
        self.path, self.original = path, {}
        self.title("Pengaturan Friday")
        self.geometry("820x640")
        self.minsize(720, 560)
        try:
            self.iconbitmap(os.path.join(HERE, "friday.ico"))
        except tk.TclError:
            pass
        self.notebook = ttk.Notebook(self)
        self.notebook.pack(fill="both", expand=True, padx=8, pady=(8, 0))
        self.tabs = []
        self.build()
        bar = ttk.Frame(self, padding=8)
        bar.pack(fill="x")
        self.status = ttk.Label(bar, text="", foreground="#555", wraplength=520)
        self.status.pack(side="left", fill="x", expand=True)
        ttk.Button(bar, text="Muat ulang", command=self.load).pack(side="right")
        ttk.Button(bar, text="Simpan dan mulai ulang Friday", command=self.save_and_restart).pack(side="right", padx=6)
        ttk.Button(bar, text="Simpan", command=self.save).pack(side="right")
        self.load()

    def add(self, title, tab):
        self.notebook.add(tab, text=title)
        self.tabs.append(tab)
        return tab

    def build(self):
        self.add("Umum", Form(self.notebook, GENERAL))
        self.add("Mendengar", Form(self.notebook, LISTENING))
        self.talk = self.add("Obrolan", Form(self.notebook, TALK,
                                             intro="Mode ngobrol memakai model lokal di Ollama."))
        ttk.Button(self.talk, text="Segarkan daftar model", command=self.refresh_models).grid(
            row=len(TALK) + 1, column=1, sticky="w", pady=8)
        self.add("Suasana musik", TableTab(
            self.notebook, moods_rows, moods_apply, columns=[("p", "Kata (pola regex)"), ("q", "Cari di YouTube")],
            check=mood_check, widths={"p": 260, "q": 340},
            hint="Kata yang menandakan suasana hati dan lagu yang dicari. Contoh: sedih|galau. "
                 "Isian di sini menambah atau menimpa bawaan."))
        self.add("Aplikasi", TableTab(
            self.notebook, apps_rows, apps_apply, columns=[("n", "Nama"), ("p", "Path atau URL"), ("a", "Argumen")],
            normalize=lambda v: (v[0].lower(),) + v[1:], widths={"n": 110, "p": 330, "a": 200},
            hint="Nama yang kamu ucapkan: 'open <nama>'. Nama ditulis huruf kecil."))
        self.add("Folder", TableTab(
            self.notebook, folders_rows, folders_apply, columns=[("n", "Nama"), ("p", "Path")],
            normalize=lambda v: (v[0].lower(),) + v[1:], widths={"n": 160, "p": 440},
            hint="'open <nama>' membuka folder ini. {n} di path diganti nomor, misalnya 'Semester {n}' "
                 "untuk 'open semester five'."))
        self.add("Hotkey", TableTab(
            self.notebook, hotkeys_rows, hotkeys_apply, columns=[("k", "Tombol"), ("a", "Aksi")],
            normalize=lambda v: (v[0].lower().replace(" ", ""),) + v[1:], check=hotkey_check,
            widths={"k": 160, "a": 440},
            hint="Hanya Ctrl+Alt+huruf atau angka. Aksi, misalnya: folder:college, folder:semester:1, open:spotify."))
        self.add("Mode", TableTab(
            self.notebook, modes_rows, modes_apply, columns=[("n", "Nama mode"), ("o", "Langkah (pisah ;)"),
                                                            ("f", "Fokus (menit)")],
            normalize=lambda v: (v[0].lower(),) + v[1:], check=mode_check, widths={"n": 110, "o": 380, "f": 100},
            hint="Dipanggil dengan '<nama> mode'. Langkah: open:<aplikasi> atau folder:<nama>. Fokus 0 = tanpa timer."))
        self.add("Jadwal", TableTab(
            self.notebook, schedule_rows, schedule_apply,
            columns=[("d", "Hari"), ("t", "Jam"), ("n", "Kuliah"), ("r", "Ruang")], unique=2,
            choices={"d": DAYS}, check=lesson_check, normalize=lambda v: (v[0].lower(),) + v[1:],
            widths={"d": 110, "t": 70, "n": 300, "r": 110},
            hint="Hari dalam bahasa Inggris (monday...). Jam 24 jam, HH:MM."))
        self.add("Tampilan", Form(self.notebook, DISPLAY))
        self.add("Deadline", TextTab(self.notebook, "tugas.txt",
                                     "Satu deadline per baris: 2026-12-30 | Laporan praktikum"))
        self.add("Catatan", TextTab(self.notebook, "catatan.txt", "Catatan bebas. Friday membacakannya lewat 'read my notes'."))
        self.add("Diagnosa", DoctorTab(self.notebook, lambda: self.original))

    def refresh_models(self):
        try:
            names = sorted(m.get("name", "") for m in doctor.fetch_json("http://127.0.0.1:11434/api/tags", 2).get("models", []))
        except Exception:
            self.status.configure(text="Ollama tidak menjawab. Jalankan 'ollama serve' lalu coba lagi.")
            return
        for key in ("chat_model", "vision_model"):
            self.talk.set_choices(key, names)
        self.status.configure(text="%d model ditemukan di Ollama." % len(names))

    def load(self):
        try:
            self.original = read_config(self.path)
        except (OSError, ValueError) as error:
            if not messagebox.askyesno("config.json rusak", "%s\n\nMulai dari kosong? File lama disalin ke "
                                       "config.json.broken dan baru diganti saat kamu menyimpan." % error):
                self.destroy()
                return
            try:
                with open(self.path, "rb") as old, open(self.path + ".broken", "wb") as copy:
                    copy.write(old.read())
            except OSError:
                pass
            self.original = {}
        for tab in self.tabs:
            if hasattr(tab, "load"):
                tab.load(self.original)
        self.status.configure(text="Dimuat dari %s" % self.path)

    def collect(self):
        """Gabungkan semua tab ke satu dict config. ValueError berisi pesan siap tampil."""
        config = json.loads(json.dumps(self.original))      # salinan dalam
        for index, tab in enumerate(self.tabs):
            try:
                tab.apply(config)
            except ValueError as error:
                self.notebook.select(index)
                raise ValueError("Tab %s: %s" % (self.notebook.tab(index, "text"), error))
        problems = validate(config)
        if problems:
            raise ValueError("\n".join(problems))
        return config

    def save(self):
        try:
            config = self.collect()
            write_config(config, self.path)
            for tab in self.tabs:
                if isinstance(tab, TextTab):
                    tab.save()
        except ValueError as error:
            messagebox.showerror("Tidak bisa menyimpan", str(error))
            return False
        except OSError as error:
            messagebox.showerror("Gagal menulis file", str(error))
            return False
        self.original = config
        warnings = [d for level, _, d in doctor.check_config(config) if level == doctor.WARN]
        self.status.configure(text="Tersimpan. Perubahan berlaku setelah Friday dimulai ulang."
                                   + ("  Peringatan: " + "; ".join(warnings) if warnings else ""))
        return True

    def save_and_restart(self):
        if not self.save():
            return
        if not messagebox.askyesno("Mulai ulang Friday", "Friday dimatikan lalu dinyalakan lagi (sekitar 10 detik). Lanjut?"):
            return
        try:
            count = restart_friday()
        except Exception as error:
            messagebox.showerror("Gagal memulai ulang", str(error))
            return
        self.status.configure(text="Friday dimulai ulang (%d proses dimatikan)." % count)


def main():
    App().mainloop()


if __name__ == "__main__":
    main()
