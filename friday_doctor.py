"""Diagnosa instalasi Friday: python friday_doctor.py

Mencetak [OK] / [WARN] / [FAIL] per pemeriksaan. Exit code 1 kalau ada FAIL.
Tidak memuat model dan tidak memutar suara, jadi aman dan cepat dijalankan kapan saja.
"""
import importlib.util
import json
import os
import re
import sys
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
OK, WARN, FAIL = "OK", "WARN", "FAIL"

# Modul wajib (nama impor, paket pip) dan opsional (fitur yang hilang kalau tidak ada)
REQUIRED = [("faster_whisper", "faster-whisper"), ("vosk", "vosk"), ("sounddevice", "sounddevice"),
            ("numpy", "numpy")]
OPTIONAL = [("edge_tts", "edge-tts", "suara cadangan"), ("supertonic", "supertonic", "suara mode bicara"),
            ("pypdf", "pypdf", "lampiran PDF"),
            ("winrt.windows.media.control", "winrt-Windows.Media.Control", "kartu now playing dan kontrol musik"),
            ("winrt.windows.storage.streams", "winrt-Windows.Storage.Streams", "sampul album"),
            ("winrt.windows.devices.radios", "winrt-Windows.Devices.Radios", "perintah Wi-Fi")]

# Kunci yang dibaca Python dan C#; nilai = tipe yang diharapkan (None = bebas)
KEYS = {
    "assistant_name": str, "user_name": str, "voice": str, "latitude": None, "longitude": None,
    "wake_word": bool, "follow_up": bool, "verify_wake": bool, "strict_wake": bool,
    "whisper_model": str, "chat_model": str, "vision_model": str, "chat_language": str,
    "chat_whisper_model": str, "local_voice": str, "volume_loud": int, "volume_soft": int, "auto_memory": None,
    "project_folder": str, "start_coding": list, "apps": dict, "folders": dict, "hotkeys": dict,
    "alerts": None, "modes": dict, "schedule": dict, "moods": dict, "orb": None, "clipboard_toasts": None,
    "log_chat": None, "chat_keep_alive": str,
    # dibaca C# di src/ (Setting dan Number); tipe bebas karena C# mengonversinya sendiri
    "chat_voice": None, "proactive": None, "quiet_from": None, "quiet_to": None, "proactive_gap": None,
    "snooze_minutes": None, "break_after": None, "orb_position": None, "talk_close": None,
    "talk_keep": None, "type_key": None, "task_view_offset": None,
}


def has_module(name):
    try:
        return importlib.util.find_spec(name) is not None
    except (ImportError, ValueError):       # induknya tidak ada
        return False


def check_python(version=None):
    version = version or sys.version_info[:3]
    text = ".".join(map(str, version))
    if version < (3, 10):
        return [(FAIL, "python", "%s terlalu lama, butuh 3.10 atau lebih baru" % text)]
    if version >= (3, 13):
        return [(WARN, "python", "%s: pastikan wheel vosk, ctranslate2 dan winrt tersedia" % text)]
    return [(OK, "python", text)]


def check_packages(finder=has_module):
    results = []
    for module, package in REQUIRED:
        results.append((OK, module, "terpasang") if finder(module)
                       else (FAIL, module, "hilang: pip install %s" % package))
    for module, package, feature in OPTIONAL:
        if not finder(module):
            results.append((WARN, module, "hilang, %s tidak jalan: pip install %s" % (feature, package)))
    return results


def load_config(path=None):
    """-> (config, hasil pemeriksaan)."""
    path = path or os.path.join(HERE, "config.json")
    if not os.path.exists(path):
        return {}, [(WARN, "config.json", "belum ada, salin dari config.example.json")]
    try:
        with open(path, encoding="utf-8-sig") as f:
            config = json.load(f)
    except (OSError, ValueError) as error:
        return {}, [(FAIL, "config.json", "tidak terbaca: %s" % error)]
    if not isinstance(config, dict):
        return {}, [(FAIL, "config.json", "isi harus berupa objek JSON")]
    return config, check_config(config)


def check_config(config):
    results, problems = [], []
    for key, value in config.items():
        if key not in KEYS:
            problems.append("kunci tidak dikenal: %s" % key)
            continue
        want = KEYS[key]
        if want is None:
            continue
        right = isinstance(value, want) and not (want is int and isinstance(value, bool))
        if not right:
            problems.append("%s harus %s, isinya %r" % (key, want.__name__, value))
    moods = config.get("moods")
    for pattern in moods if isinstance(moods, dict) else ():
        try:
            re.compile(pattern)
        except re.error as error:
            problems.append("moods: pola %r tidak valid (%s)" % (pattern, error))
    for problem in problems:
        results.append((WARN, "config.json", problem))
    if not problems:
        results.append((OK, "config.json", "valid"))
    return results


def check_microphone(query=None):
    try:
        if query is None:
            import sounddevice
            query = sounddevice.query_devices
        name = query(kind="input")["name"]
        return [(OK, "mikrofon", name)]
    except Exception as error:
        return [(FAIL, "mikrofon", "tidak ada perangkat input: %s" % error)]


def fetch_json(url, timeout=3):
    with urllib.request.urlopen(url, timeout=timeout) as response:
        return json.load(response)


def model_present(wanted, names):
    wanted = wanted if ":" in wanted else wanted + ":latest"
    return wanted in names


def check_ollama(config, fetch=fetch_json, url="http://127.0.0.1:11434"):
    try:
        names = {m.get("name", "") for m in fetch(url + "/api/tags").get("models", [])}
    except Exception:
        return [(WARN, "ollama", "tidak menjawab di %s, mode bicara tidak jalan (jalankan: ollama serve)" % url)]
    results = [(OK, "ollama", "%d model terpasang" % len(names))]
    chat = config.get("chat_model") or "llama3:8b"
    results.append((OK, "model chat", chat) if model_present(chat, names)
                   else (FAIL, "model chat", "belum ada: ollama pull %s" % chat))
    vision = config.get("vision_model") or "gemma3:4b"
    if not model_present(vision, names):
        results.append((WARN, "model gambar", "belum ada, lampiran gambar tidak jalan: ollama pull %s" % vision))
    return results


def check_whisper_cache(config, home=None):
    """Model Whisper yang sudah diunduh; pemuatan offline gagal kalau belum ada."""
    home = home or os.path.expanduser("~")
    cache = os.environ.get("HF_HOME") or os.path.join(home, ".cache", "huggingface")
    hub = os.path.join(cache, "hub")
    results = []
    for label, name, fallback in (("whisper perintah", "whisper_model", "small.en"),
                                  ("whisper obrolan", "chat_whisper_model", "small")):
        model = config.get(name) or fallback
        folder = "models--Systran--faster-whisper-" + model
        if os.path.isdir(os.path.join(hub, folder)):
            results.append((OK, label, model))
        else:
            results.append((WARN, label, "%s belum diunduh (python friday_ears.py --setup, atau saat pertama dipakai)" % model))
    return results


def check_writable(folder=HERE):
    probe = os.path.join(folder, ".doctor_probe")
    try:
        with open(probe, "w") as f:
            f.write("1")
        os.remove(probe)
        return [(OK, "folder", "bisa ditulis")]
    except OSError as error:
        return [(FAIL, "folder", "tidak bisa menulis log dan file sementara: %s" % error)]


def check_memory(reader=None):
    """Sisa RAM. Model chat 8B, Whisper, dan suara lokal bersama-sama butuh beberapa GB."""
    if reader is None:
        from friday_files import free_ram as reader
    memory = reader()
    if not memory:
        return []
    free, total = memory
    text = "%.1f GB sisa dari %.0f GB" % (free, total)
    if free < 2:
        return [(WARN, "RAM", text + ", mode bicara bisa lambat atau MemoryError. Tutup aplikasi berat")]
    return [(OK, "RAM", text)]


def check_log(folder=HERE, limit=1_000_000):
    path = os.path.join(folder, "friday.log")
    if os.path.exists(path) and os.path.getsize(path) > limit:
        return [(WARN, "friday.log", "%.1f MB, dipotong otomatis saat Friday dinyalakan ulang" % (os.path.getsize(path) / 1e6))]
    return []


def run():
    results = check_python() + check_packages()
    config, found = load_config()
    results += found + check_microphone() + check_memory() + check_ollama(config) + check_whisper_cache(config)
    results += check_writable() + check_log()
    return results


def main():
    results = run()
    for level, name, detail in results:
        print("[%-4s] %-18s %s" % (level, name, detail))
    failed = sum(level == FAIL for level, _, _ in results)
    warned = sum(level == WARN for level, _, _ in results)
    print("\n%d gagal, %d peringatan." % (failed, warned))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
