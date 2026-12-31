"""Telinga Friday: Vosk menunggu nama, Whisper memahami perintah. Semua offline.

  python friday_ears.py --setup   unduh model (sekali, butuh internet)
  python friday_ears.py --test    coba di terminal, tidak menjalankan apa pun
Normalnya dijalankan otomatis oleh ClipboardOverlay.ps1.
"""
import asyncio
import json
import os
import queue
import re
import sys
import threading
import time
from collections import deque
from datetime import date, datetime, timedelta, timezone

from friday_chat import MicStopped, StopChat, chat, local_voice, while_beating

WAKE_WORD = True            # False = hanya Ctrl+Alt+Space
VERIFY_WAKE = False         # True = cek ulang pakai Whisper (lebih jarang salah, lebih susah dipanggil)
WHISPER_MODEL = "small.en"  # "base.en" kalau terasa lambat
RATE = 16000
BLOCK = 1600                # 0,1 detik
HERE = os.path.dirname(os.path.abspath(__file__))

FOLLOW_UP = False           # setelah satu perintah, langsung dengar perintah berikutnya

# Nilai di atas bisa ditimpa config.json
CONFIG = {}
try:
    with open(os.path.join(HERE, "config.json"), encoding="utf-8-sig") as f:
        CONFIG = json.load(f)
except (OSError, ValueError):
    pass
NAME = str(CONFIG.get("assistant_name") or "Friday").lower().strip()
WAKE_WORD = CONFIG.get("wake_word", WAKE_WORD)
FOLLOW_UP = CONFIG.get("follow_up", FOLLOW_UP)
# Cek ulang nama pakai Whisper; matikan dengan "strict_wake": false
VERIFY_WAKE = CONFIG.get("verify_wake", CONFIG.get("strict_wake", VERIFY_WAKE))
CHAT_MODEL = CONFIG.get("chat_model") or "llama3:8b"
WHISPER_MODEL = CONFIG.get("whisper_model") or WHISPER_MODEL
FOLDERS = [a.lower() for a in CONFIG.get("folders", {}) if a.lower() != "semester"]
MODES = [a.lower() for a in CONFIG.get("modes", {"study": 0, "coding": 0})]
APPS = [a.lower() for a in CONFIG.get("apps", {"spotify": 0, "code": 0, "youtube": 0, "github": 0})]

DAYS = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"]
MONTHS = ["january", "february", "march", "april", "may", "june", "july",
          "august", "september", "october", "november", "december"]
NUMBERS = {"one": 1, "two": 2, "three": 3, "four": 4, "five": 5, "six": 6, "seven": 7}


def parse_date(text, today=None):
    """'tomorrow', 'friday', 'in 3 days', 'december 30' -> yyyy-mm-dd, atau ''."""
    today = today or date.today()
    if "tomorrow" in text:
        return str(today + timedelta(1))
    if "today" in text or "tonight" in text:
        return str(today)
    if "next week" in text:
        return str(today + timedelta(7))
    found = re.search(r"\bin (\w+) days?\b", text)
    if found:
        word = found.group(1)
        days = int(word) if word.isdigit() else NUMBERS.get(word)
        return str(today + timedelta(days)) if days else ""
    for index, day in enumerate(DAYS):
        if day in text:     # hari yang sama = minggu depan
            return str(today + timedelta((index - today.weekday() - 1) % 7 + 1))
    number = re.search(r"\b(\d{1,2})(st|nd|rd|th)?\b", text)
    for index, month in enumerate(MONTHS):
        if number and re.search(r"\b%s\b" % month, text):
            try:
                due = date(today.year, index + 1, int(number.group(1)))
                return str(due if due >= today else due.replace(year=today.year + 1))
            except ValueError:
                return ""
    return ""


ORDINALS = {"one": 1, "first": 1, "two": 2, "to": 2, "second": 2, "three": 3, "third": 3,
            "four": 4, "for": 4, "fourth": 4, "five": 5, "fifth": 5, "six": 6, "sixth": 6,
            "seven": 7, "seventh": 7, "eight": 8, "eighth": 8, "nine": 9, "ninth": 9}


def window_number(text):
    """'window four', 'number 4', 'the fourth window' -> 4, selain itu 0."""
    found = (re.search(r"\b(?:window|number) (\w+)\b", text)
             or re.search(r"\b(\w+) window\b", text))
    if not found:
        return 0
    word = re.sub(r"^(\d+)(st|nd|rd|th)$", r"\1", found.group(1))
    return int(word) if word.isdigit() and 0 < int(word) < 10 else ORDINALS.get(word, 0)


def run_winrt(job, timeout=6):
    """Jalankan coroutine WinRT di thread terpisah dengan batas waktu.

    Thread utama memegang mikrofon; kalau COM di sana mode STA, callback WinRT
    bisa tidak pernah datang dan seluruh Friday ikut macet."""
    result = {}

    def work():
        try:
            result["value"] = asyncio.run(job())
        except BaseException as error:
            result["error"] = error

    thread = threading.Thread(target=work, daemon=True)
    thread.start()
    thread.join(timeout)
    if thread.is_alive():
        raise TimeoutError("WinRT tidak menjawab dalam %s detik" % timeout)
    if "error" in result:
        raise result["error"]
    return result["value"]


async def _media():
    from winrt.windows.media.control import (
        GlobalSystemMediaTransportControlsSessionManager as Manager)
    manager = await Manager.request_async()
    sessions = list(manager.get_sessions())
    playing = [x for x in sessions if x.get_playback_info().playback_status.name == "PLAYING"]
    session = playing[0] if playing else manager.get_current_session()
    if session is None:
        return ""
    info = await session.try_get_media_properties_async()

    position = duration = 0.0
    try:
        line = session.get_timeline_properties()
        duration = line.end_time.total_seconds()
        position = line.position.total_seconds()
        if playing:     # posisi dari browser bisa basi, tambahkan selisih waktunya
            position += (datetime.now(timezone.utc) - line.last_updated_time).total_seconds()
        position = max(0.0, min(position, duration))
    except Exception as error:
        log("timeline: %r" % error)

    try:
        await asyncio.wait_for(_save_art(info), 2)     # sampul jangan sampai menahan judul
    except Exception as error:      # termasuk paket yang belum terpasang
        log("sampul: %r" % error)
    clean = lambda value: str(value).replace("\t", " ").replace("\n", " ")
    return "\t".join([clean(info.title), clean(info.artist),
                      "%.1f" % position, "%.1f" % duration, "1" if playing else "0"])


async def _save_art(info):
    path = os.path.join(HERE, "friday_art.bin")
    if os.path.exists(path):
        os.remove(path)
    if info.thumbnail is None:
        return
    try:
        from winrt.windows.storage.streams import Buffer, InputStreamOptions
        stream = await info.thumbnail.open_read_async()
        buffer = Buffer(stream.size)
        await stream.read_async(buffer, stream.size, InputStreamOptions.READ_AHEAD)
        with open(path, "wb") as f:
            f.write(bytes(memoryview(buffer))[:buffer.length])
    except Exception as error:      # tanpa sampul pun kartunya tetap tampil
        log("sampul: %r" % error)


def now_playing():
    try:
        return run_winrt(_media)
    except ImportError as error:
        log("media: %r" % error)
        return "!"
    except Exception as error:      # termasuk timeout
        log("media: %r" % error)
        return "?"


TENS = {"zero": 0, "ten": 10, "twenty": 20, "thirty": 30, "forty": 40, "fifty": 50,
        "sixty": 60, "seventy": 70, "eighty": 80, "ninety": 90, "hundred": 100, "max": 100, "half": 50}


def level_command(clean):
    """'volume fifty' -> volume:50, 'set brightness to 30' -> brightness:30."""
    found = re.search(r"\b(volume|brightness) (?:to |at )?(\w+)", clean)
    if not found:
        return None
    word = found.group(2)
    value = int(word) if word.isdigit() else TENS.get(word)
    if value is None or not 0 <= value <= 100:
        return None
    return "%s:%d" % (found.group(1), value)


async def _wifi(on):
    from winrt.windows.devices.radios import Radio, RadioKind, RadioState
    await Radio.request_access_async()
    done = False
    for radio in await Radio.get_radios_async():
        if radio.kind == RadioKind.WI_FI:
            result = await radio.set_state_async(RadioState.ON if on else RadioState.OFF)
            done = result.name == "ALLOWED"
    return done


async def _pause():
    from winrt.windows.media.control import (
        GlobalSystemMediaTransportControlsSessionManager as Manager)
    manager = await Manager.request_async()
    for session in manager.get_sessions():
        if session.get_playback_info().playback_status.name == "PLAYING":
            await session.try_pause_async()


def prepare(command):
    """Bagian perintah yang dikerjakan di Python sebelum dikirim ke overlay."""
    if command == "health":
        return health()
    if command == "now playing":
        return "playing:" + now_playing()
    if command and command.startswith("wifi:"):
        try:
            ok = run_winrt(lambda: _wifi(command == "wifi:on"))
            return command if ok else "wifi:!"
        except Exception as error:
            log("wifi: %r" % error)
            return "wifi:!"
    if command == "good night":
        try:        # pause sungguhan, bukan toggle
            run_winrt(_pause)
        except Exception as error:
            log("pause: %r" % error)
    return command


def health():
    """Status mikrofon dan paket opsional, dibaca overlay."""
    try:
        import sounddevice as sd
        mic = sd.query_devices(kind="input")["name"]
    except Exception as error:
        log("mic: %r" % error)
        mic = ""
    missing = []
    for name in ["media.control", "storage.streams", "devices.radios"]:
        try:
            __import__("winrt.windows." + name)
        except ImportError:
            missing.append(name)
    return "health:%s\t%s" % (mic.replace("\t", " "), ", ".join(missing))


def folder_command(clean):
    """'open semester five' -> folder:semester:5, 'open khs' -> folder:khs."""
    # "k h s" -> "khs"
    joined = re.sub(r"\b(?:[a-z] ){1,5}[a-z]\b", lambda m: m.group(0).replace(" ", ""), clean)
    found = re.search(r"\bsemester (\w+)", joined)
    if found:
        word = found.group(1)
        number = int(word) if word.isdigit() else ORDINALS.get(word, 0)
        if 0 < number <= 8:
            return "folder:semester:%d" % number
    if re.search(r"\b(open|show)\b", joined):
        for name in FOLDERS:
            if re.search(r"\b%s\b" % re.escape(name), joined):
                return "folder:" + name
    return None


# Urutan penting: yang lebih spesifik dicek dulu
RULES = [
    (r"\blet me type\b|\b(typing|type|keyboard) mode\b|^(open (the )?)?(keyboard|text box)$|^i (want to|wanna) type$", "type box"),
    (r"^(let s|lets|let us) (talk|chat)$|\b(chat|talk|conversation) mode\b|^(talk|chat) (to|with) me$", "lets talk"),
    (r"\bturn off (the |my )?(laptop|computer|pc)\b|\bpower off\b", "shutdown"),
    (r"\bwho (sings|is singing)\b|\bname of (this|the) song\b", "now playing"),
    (r"\bhow (much )?(power|charge)\b", "battery"),
    (r"\bhow s the weather\b|\bis it (going to )?rain(ing)?\b", "weather"),
    (r"\bwhat do i (have|need) to do\b|\bhomework\b", "deadlines"),
    (r"\bcapture (the |my )?screen\b", "screenshot"),
    (r"\bhealth check\b|\bcheck (your |my )?health\b|\bdiagnos(e|tics)\b", "health"),
    (r"\bremember this\b|\b(save|take) (a |this )?note\b", "remember"),
    (r"\b(read|show|list) (my |the )?notes\b|^(my )?notes$", "notes"),
    (r"\b(laptop|pc|computer|system)( s)? (temperature|status|stats|health)\b"
     r"|\b(temperature|status) of (my |the )?(laptop|pc|computer)\b"
     r"|\bhow hot\b|\b(cpu|gpu|ram|memory usage|storage)\b", "system"),
    (r"\b(close|quit|exit) (the |this )?(window|app|application|program)\b|\balt f ?4\b", "close window"),
    (r"\b(show|list|view) (all |the |my )?windows\b|\btask view\b", "show windows"),
    (r"\b(cancel|abort) (the )?(shutdown|restart)\b", "cancel"),
    (r"^(yes|yeah|yep|sure|confirm|do it|yes please)$", "confirm"),
    (r"^(later|not now|maybe later|remind me later)$", "later"),
    (r"^(no|nope|cancel|no thanks|no thank you)$", "cancel"),
    (r"\bgood ?night\b", "good night"),
    (r"\b(shut ?down)\b", "shutdown"),
    (r"\brestart\b", "restart"),
    (r"\b(go to sleep|sleep (the )?(laptop|computer|pc))\b|^sleep$", "sleep"),
    (r"\bwifi (off)\b|\bturn off (the )?wifi\b|\bturn (the )?wifi off\b", "wifi:off"),
    (r"\bwifi (on)\b|\bturn on (the )?wifi\b|\bturn (the )?wifi on\b", "wifi:on"),
    (r"\bnight ?light\b", "night light"),
    (r"\bnext (class|lecture)\b", "next class"),
    (r"\b(class(es)?|lectures?|schedule) (for )?tomorrow\b|\btomorrow s (class(es)?|schedule)\b", "classes tomorrow"),
    (r"\b(classes|schedule|lectures)\b", "classes"),
    (r"\b(weekly )?(stats|statistics)\b", "stats"),
    (r"\bstart studying\b", "mode:study"),
    (r"\bstart coding\b", "mode:coding"),
    (r"\bwhat( s| is)? (playing|this song)\b|\bwhat song\b", "now playing"),
    (r"\bwhat can you do\b|^help$", "help"),
    (r"\b(stop|cancel) (the )?timer\b", "stop timer"),
    (r"\bfocus\b", "focus mode"),
    (r"\bremind\b.*\b(5|five)\b", "remind 5"),
    (r"\bremind\b.*\b(10|ten)\b", "remind 10"),
    (r"\bremind\b.*\b(30|thirty)\b", "remind 30"),
    (r"\b(be quiet|shut up)\b", "be quiet"),
    (r"\byou can (talk|speak)\b", "talk"),
    (r"\b(goodbye|good bye)\b", "goodbye"),
    (r"\b(that s all|never mind|nevermind|thank you|thanks)\b", "done"),
    (r"\breopen\b|\brestore (the )?tab\b", "reopen tab"),
    (r"\bclose (the |this )?tab\b", "close tab"),
    (r"\bnext tab\b", "next tab"),
    (r"\b(previous|last) tab\b", "previous tab"),
    (r"\b(switch|other) (window|app)\b", "switch window"),
    (r"\bminimi[sz]e\b", "minimize"),
    (r"\bmaximi[sz]e\b", "maximize"),
    (r"\bdesktop\b", "show desktop"),
    (r"\bscroll down\b|\bpage down\b", "scroll down"),
    (r"\bscroll up\b|\bpage up\b", "scroll up"),
    (r"\bscreen ?shot\b", "screenshot"),
    (r"\bopen (the |my )?(assignments?|tasks?)\b", "open assignments"),
    (r"\b(due|deadlines?)\b", "deadlines"),
    (r"\b(what time|the time)\b", "time"),
    (r"\bbattery\b", "battery"),
    (r"\b(weather|rain|temperature)\b", "weather"),
    (r"\b(volume up|louder|turn it up|(increase|raise) (the )?volume|too quiet)\b", "volume up"),
    (r"\b(volume down|quieter|softer|turn it down|(decrease|lower) (the )?volume|too loud)\b", "volume down"),
    (r"\b(mute|unmute)\b", "mute"),
    (r"\b(brief|briefing)\b|\bgive me an update\b", "brief me"),
    (r"\block\b", "lock the computer"),
    # Kontrol musik harus satu kalimat utuh, supaya obrolan sekitar tidak ikut jadi perintah
    (r"^(previous|go back|last)( (the |this )?(one|song|track))?$|^(play )?(the )?(previous|last) (song|track)$",
     "previous song"),
    (r"^(next|skip)( (the |this )?(one|song|track|music))?$|^(play )?(the )?next (song|track|music)$"
     r"|^(another|change( the| this)?) song$", "next song"),
    (r"^(pause|paused|paws|pose|pos|stop|hold)( (the |this )?(music|song|video|it))?$", "pause music"),
    (r"^(play|resume|continue|start)( (the |some |my )?(music|song|video|it))?$|^put (on )?(some )?music( on)?$",
     "play music"),
]
# Hanya perintah yang wajar diulang yang membuka mode lanjutan
REPEATABLE = {"next song", "previous song", "volume up", "volume down",
              "next tab", "previous tab", "close tab", "scroll down", "scroll up"}
MAX_FOLLOW_UPS = 3


def match(text):
    words = re.sub(r"[^a-z0-9 ]", " ", text.lower()).split()
    if not words or len(words) > 12:     # kalimat panjang = obrolan, bukan perintah
        return None
    clean = " ".join(words).replace("wi fi", "wifi")
    # Buang basa-basi di depan dan belakang
    clean = re.sub(r"^((hey |ok |okay )?%s |(can|could|would|will) you |please |i (want|need) you to )+"
                   % re.escape(NAME), "", clean)
    clean = re.sub(r"( please| for me| right now|(?<!not) now)+$", "", clean)
    # Terminal selalu tersedia, tidak perlu didaftarkan di config
    spoken = re.sub(r"\bcommand prompt\b|\bc m d\b", "cmd", clean)
    spoken = re.sub(r"\bpower ?shell\b", "powershell", spoken)
    shell = re.search(r"\b(open|run) (the |a |new |windows )*(cmd|powershell|terminal)\b", spoken)
    if shell:
        return "shell:" + shell.group(3)
    for mode in MODES:
        if re.search(r"\b%s mode\b" % re.escape(mode), clean):
            return "mode:" + mode
    level = level_command(clean)
    if level:
        return level
    if re.search(r"\b(add|new) (a )?deadline\b", clean):
        return "add:" + parse_date(clean)
    folder = folder_command(clean)
    if folder:
        return folder
    number = window_number(clean)
    if number:
        return "window:%d" % number
    for app in APPS:
        if re.search(r"\bopen (the |my |vs |visual studio )*%s\b" % re.escape(app), clean):
            return "open:" + app
    for pattern, command in RULES:
        if re.search(pattern, clean):
            return command
    return None


def said_name(text):
    """Nama harus diucapkan sebagai panggilan, bukan sekadar muncul di obrolan ("see you on Friday")."""
    words = re.sub(r"[^a-z0-9]", " ", text.lower()).split()
    line = " ".join(words)
    name = re.escape(NAME)
    if re.search(r"\b(hey|hi|ok|okay) %s\b" % name, line):
        return True
    return bool((re.search(r"^%s\b" % name, line) and len(words) <= 3)
                or (re.search(r"\b%s$" % name, line) and len(words) <= 2))


PHANTOMS = ("terima kasih", "terima kasih banyak", "terima kasih telah menonton",
            "terima kasih sudah menonton", "sampai jumpa di video selanjutnya", "sampai jumpa di")


def invented(segment):
    """Kalimat khas karangan Whisper, dibuang hanya kalau Whisper sendiri kurang yakin."""
    said = " ".join(re.sub(r"[^a-z ]", " ", segment.text.lower()).split())
    return said in PHANTOMS and (segment.no_speech_prob > 0.2 or segment.avg_logprob < -0.5)


def log(text):
    line = time.strftime("%H:%M:%S") + "  " + text
    try:
        print(line, flush=True)
    except (OSError, AttributeError, UnicodeError):
        pass
    try:
        with open(os.path.join(HERE, "friday.log"), "a", encoding="utf-8") as f:
            f.write(line + "\n")
    except OSError:     # log terkunci (editor, antivirus): jangan sampai proses ikut mati
        pass


class Overlay:
    """Sinyal ke dan dari ClipboardOverlay lewat named event Windows."""

    def __init__(self, parent_pid):
        import ctypes
        from ctypes import wintypes
        k = ctypes.WinDLL("kernel32", use_last_error=True)
        k.CreateEventW.restype = k.OpenProcess.restype = wintypes.HANDLE
        k.CreateEventW.argtypes = [ctypes.c_void_p, wintypes.BOOL, wintypes.BOOL, wintypes.LPCWSTR]
        k.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
        k.SetEvent.argtypes = [wintypes.HANDLE]
        k.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
        self.k = k
        self.listen_event = k.CreateEventW(None, False, False, "Friday_Listen")
        self.command_event = k.CreateEventW(None, False, False, "Friday_Command")
        self.ptt_event = k.CreateEventW(None, False, False, "Friday_PTT")
        self.busy_event = k.CreateEventW(None, True, False, "Friday_Busy")
        self.thinking_event = k.CreateEventW(None, False, False, "Friday_Thinking")
        self.parent = k.OpenProcess(0x00100000, False, parent_pid)   # SYNCHRONIZE

    def alive(self):
        return self.k.WaitForSingleObject(self.parent, 0) != 0

    def busy(self):
        return self.k.WaitForSingleObject(self.busy_event, 0) == 0

    def thinking(self):
        self.k.SetEvent(self.thinking_event)

    def ptt(self):
        return self.k.WaitForSingleObject(self.ptt_event, 0) == 0

    def listening(self):
        self.k.SetEvent(self.listen_event)

    def send(self, message):
        path = os.path.join(HERE, "friday_cmd.txt")
        temp = path + ".tmp"
        with open(temp, "w", encoding="utf-8") as f:
            f.write(message)
        try:        # ganti sekaligus supaya overlay tidak pernah membaca file setengah jadi
            os.replace(temp, path)
        except OSError:
            with open(path, "w", encoding="utf-8") as f:
                f.write(message)
        self.k.SetEvent(self.command_event)


def loudness(chunk, np):
    return float(np.sqrt(np.mean(chunk.astype(np.float32) ** 2)))


def record(audio, np, floor=0.0, longest=50, pause=8, stop=None):
    """Rekam sampai hening setelah ada suara. floor = bising sekitar, supaya keramaian diabaikan."""
    gate = min(max(300.0, floor * 2), 1500.0)
    chunks, peak, quiet, voiced = [], 0.0, 0, 0
    for i in range(longest):
        if stop and stop():     # ada ketikan masuk
            return None
        chunk = np.frombuffer(audio.get(timeout=2), dtype=np.int16)
        chunks.append(chunk)
        level = loudness(chunk, np)
        peak = max(peak, level)
        voiced += level > gate
        quiet = quiet + 1 if level < max(gate * 0.7, peak * 0.25) else 0
        if peak > gate and quiet >= pause:
            break
        if peak <= gate and i >= 35:     # tidak ada yang bicara
            break
    if voiced < 3:      # tidak ada suara: jangan suruh Whisper menebak
        return None
    return np.concatenate(chunks).astype(np.float32) / 32768.0


TYPED = os.path.join(HERE, "friday_type.txt")


FILES = os.path.join(HERE, "friday_files.txt")
attached = []       # lampiran dari kotak ketik, dipakai sekali


def take_attached():
    files = attached[:]
    attached.clear()
    return files


def take_typed():
    """Ambil teks dari kotak ketik (sekali pakai), atau ''."""
    if not os.path.exists(TYPED):
        return ""
    try:
        with open(TYPED, encoding="utf-8-sig") as f:
            text = f.read().strip()
        os.remove(TYPED)
        if os.path.exists(FILES):
            with open(FILES, encoding="utf-8-sig") as f:
                attached.extend(line.strip() for line in f if line.strip())
            os.remove(FILES)
    except OSError:     # overlay masih menulis atau memegang file: ambil di putaran berikutnya
        return ""
    return text


STOP = os.path.join(HERE, "friday_stop.flag")
TYPING = os.path.join(HERE, "friday_typing.flag")    # ada = mode ketik, mikrofon diabaikan


def rotate_log(path, limit=1_000_000):
    """Log yang melewati batas dipindah ke .1 (satu generasi), bukan dihapus, supaya jejak error tidak hilang."""
    try:
        if os.path.exists(path) and os.path.getsize(path) > limit:
            os.replace(path, path + ".1")
    except OSError:     # log sedang dipakai proses lain
        pass


def drain(audio):
    while not audio.empty():
        audio.get_nowait()


def main():
    # Buang sisa sesi lama; log dipotong kalau sudah besar
    for name, limit in (("friday_chat.flag", 0), ("friday_type.txt", 0), ("friday_files.txt", 0), ("friday_stop.flag", 0), ("friday_typing.flag", 0)):
        path = os.path.join(HERE, name)
        if os.path.exists(path) and os.path.getsize(path) > limit:
            os.remove(path)
    rotate_log(os.path.join(HERE, "friday.log"))
    import numpy as np
    from faster_whisper import WhisperModel
    from vosk import KaldiRecognizer, Model, SetLogLevel

    SetLogLevel(-1)
    setup = "--setup" in sys.argv
    test = "--test" in sys.argv

    whisper = WhisperModel(WHISPER_MODEL, device="cpu", compute_type="int8",
                           local_files_only=not setup)
    vosk_model = Model(lang="en-us")        # diunduh otomatis kalau belum ada
    if setup:
        log("Model siap.")
        return

    import sounddevice as sd
    overlay = None if test else Overlay(int(sys.argv[sys.argv.index("--parent") + 1]))
    wake = KaldiRecognizer(vosk_model, RATE, json.dumps([NAME, "hey " + NAME, "[unk]"]))
    for word in NAME.split():
        if vosk_model.vosk_model_find_word(word) < 0:
            log("PERINGATAN: '%s' tidak ada di kamus Vosk, pilih nama lain" % word)
    audio = queue.Queue()

    def capture(data, frames, when, status):
        audio.put(bytes(data))

    with sd.RawInputStream(samplerate=RATE, blocksize=BLOCK, dtype="int16",
                           channels=1, callback=capture):
        log("Telinga siap (lanjutan: %s). Panggil 'Hey %s'." % (FOLLOW_UP, NAME.title()))
        if overlay:
            overlay.send("ready")
        hits = 0
        recent = deque(maxlen=25)       # 2,5 detik terakhir
        levels = deque(maxlen=100)      # 10 detik, untuk mengukur bising sekitar

        def noise_floor():
            return sorted(levels)[len(levels) // 3] if levels else 0.0

        def heartbeat():
            if overlay:
                with open(os.path.join(HERE, "friday_alive"), "w") as f:
                    f.write("1")

        chat_ears = {}                  # model Whisper multibahasa, hanya selama mode bicara
        language = CONFIG.get("chat_language") or "id"

        def chat_beat():
            if os.path.exists(STOP):
                raise StopChat()
            heartbeat()

        def show(text):
            overlay.send("you:" + text)
            time.sleep(0.3)             # beri overlay waktu membaca sebelum pesan berikutnya

        def wait_ptt(seconds):
            end = time.monotonic() + seconds
            while time.monotonic() < end and overlay.alive():
                if os.path.exists(STOP):
                    raise StopChat()
                heartbeat()
                if overlay.ptt():
                    return True
                time.sleep(0.1)
            return False

        def say(text):
            path = os.path.join(HERE, "voice", "chat_local.wav")
            if os.path.exists(path):
                os.remove(path)
            voice = str(CONFIG.get("local_voice") or "F1")
            if voice.lower() != "off":      # "off" = pakai Gadis (edge-tts)
                try:
                    while_beating(lambda: local_voice(chat_ears, text, path, voice, language), chat_beat)
                except StopChat:
                    raise
                except Exception as error:
                    log("suara lokal gagal: %r" % error)
            overlay.ptt()               # buang sinyal lama
            overlay.send("say:" + text)
            wait_ptt(60)                # overlay memberi sinyal setelah selesai bicara

        def hear():
            typed = take_typed()
            if typed:
                return typed
            if os.path.exists(TYPING):
                chat_beat()
                time.sleep(0.3)
                return ""
            overlay.listening()
            time.sleep(0.25)
            drain(audio)
            sound = record(audio, np, noise_floor(), longest=150, pause=12,
                           stop=lambda: any(map(os.path.exists, (TYPED, STOP, TYPING))))
            chat_beat()
            typed = take_typed()
            if typed:
                return typed
            text = ""
            if sound is not None:
                overlay.thinking()
                def transcribe():
                    if "model" not in chat_ears:        # pertama kali: diunduh (~500 MB)
                        chat_ears["model"] = WhisperModel(
                            CONFIG.get("chat_whisper_model") or "small", device="cpu", compute_type="int8")
                    segments, _ = chat_ears["model"].transcribe(
                        sound, language=language, beam_size=3, vad_filter=True,
                        condition_on_previous_text=False)
                    return " ".join(s.text for s in segments
                                    if s.no_speech_prob < 0.6 and s.avg_logprob > -1.0
                                    and not invented(s)).strip()

                text = while_beating(transcribe, chat_beat)
            if not text:
                overlay.send("idle")
            return text

        def heard_name(data):
            """True kalau potongan suara ini melengkapi panggilan nama."""
            nonlocal hits
            if wake.AcceptWaveform(data):
                heard = json.loads(wake.Result()).get("text", "")
                called = NAME in heard
                hits = 0
            else:
                heard = json.loads(wake.PartialResult()).get("partial", "")
                hits = hits + 1 if NAME in heard else 0
                called = hits >= 3
            if called and VERIFY_WAKE:
                # Vosk gampang salah tebak, jadi minta Whisper memastikan
                for _ in range(3):          # tunggu ujung katanya
                    recent.append(audio.get(timeout=2))
                clip = np.frombuffer(b"".join(recent), dtype=np.int16)
                segments, _ = whisper.transcribe(
                    clip.astype(np.float32) / 32768.0, language="en", beam_size=1,
                    vad_filter=True, condition_on_previous_text=False)
                check = " ".join(s.text for s in segments).strip()
                called = said_name(check)
                log("wake '%s' cek '%s' -> %s" % (heard, check, called))
                if not called:
                    hits = 0
                    recent.clear()
                    wake.Reset()
            elif called:
                log("wake '%s'" % heard)
            return called

        def standby():
            """Jendela obrolan disembunyikan sampai nama dipanggil, Ctrl+Alt+Space, atau ada ketikan."""
            nonlocal hits
            overlay.send("standby")
            time.sleep(0.3)
            overlay.ptt()               # buang sinyal lama
            drain(audio)
            recent.clear()
            wake.Reset()
            hits = 0
            voiced = False
            while True:
                chat_beat()             # Ctrl+Alt+X tetap keluar
                if not overlay.alive():
                    raise StopChat()
                if os.path.exists(TYPED):
                    break
                if overlay.ptt():
                    voiced = True
                    break
                try:
                    data = audio.get(timeout=5)
                except queue.Empty:
                    raise MicStopped("mikrofon berhenti mengirim suara")
                recent.append(data)
                if overlay.busy() or os.path.exists(TYPING):     # suara sendiri / mode ketik
                    wake.Reset()
                    hits = 0
                elif WAKE_WORD and heard_name(data):
                    voiced = True
                    break
            wake.Reset()
            hits = 0
            overlay.send("resume")
            time.sleep(0.3)
            return voiced

        beat = 0.0
        while overlay is None or overlay.alive():
            if overlay and time.monotonic() - beat > 5:      # tanda hidup untuk watchdog
                beat = time.monotonic()
                with open(os.path.join(HERE, "friday_alive"), "w") as f:
                    f.write("1")
            try:
                data = audio.get(timeout=5)
            except queue.Empty:
                raise RuntimeError("mikrofon berhenti mengirim suara")
            recent.append(data)
            called = overlay is not None and overlay.ptt()

            typed = take_typed() if called else ""
            if typed:
                command = prepare(match(typed))
                log("ketik '%s' -> %s" % (typed, command))
                overlay.send(command or "unknown:" + typed[:30])
                wake.Reset()
                continue

            flag = os.path.join(HERE, "friday_chat.flag")
            if called and os.path.exists(flag):
                os.remove(flag)
                if os.path.exists(STOP):
                    os.remove(STOP)
                try:
                    chat(CHAT_MODEL, str(CONFIG.get("user_name") or "kamu"), say, hear, chat_beat, log, show,
                         take_attached, CONFIG.get("vision_model") or "gemma3:4b", standby)
                except StopChat:        # ditekan saat kalimat penutup
                    pass
                chat_ears.clear()
                if os.path.exists(STOP):
                    os.remove(STOP)
                overlay.send("chatoff")
                drain(audio)
                recent.clear()
                wake.Reset()
                continue

            if os.path.exists(TYPING):
                wake.Reset()
                hits = 0
                recent.clear()
                continue

            # Saat Friday sedang menjawab, jangan dengarkan namanya sendiri
            if not called and overlay and overlay.busy():
                wake.Reset()
                hits = 0
                continue

            levels.append(loudness(np.frombuffer(data, dtype=np.int16), np))

            if not called and WAKE_WORD:
                called = heard_name(data)
            if not called:
                continue

            hits = 0
            follows = 0
            while True:
                if overlay:
                    overlay.listening()
                time.sleep(0.25)        # beri waktu volume turun
                drain(audio)
                follow = follows > 0
                log("mendengarkan..." + (" (lanjutan)" if follow else ""))

                sound = record(audio, np, noise_floor(), stop=lambda: os.path.exists(TYPING))
                if os.path.exists(TYPING):      # kotak ketik dibuka di tengah rekaman
                    overlay.send("idle")
                    break
                text = ""
                if sound is not None:
                    if overlay:
                        overlay.thinking()
                    # Tanpa initial_prompt: daftar perintah di prompt bikin Whisper mengarang dari bising
                    segments, _ = whisper.transcribe(
                        sound, language="en", beam_size=5, vad_filter=True,
                        condition_on_previous_text=False)
                    text = " ".join(s.text for s in segments
                                    if s.no_speech_prob < 0.6 and s.avg_logprob > -1.0).strip()
                log("teks '%s'" % text)
                command = match(text)
                command = prepare(command)
                # Mode lanjutan lebih ketat, supaya lirik lagu tidak jadi perintah
                if follow and len(text.split()) > 4:
                    command = None
                log("dengar '%s' -> %s" % (text, command))
                if overlay:
                    if command:
                        overlay.send(command)
                    elif follow:
                        overlay.send("idle")
                    else:
                        overlay.send("unknown:" + text[:30] if text else "nothing")

                if not (FOLLOW_UP and command in REPEATABLE and follows < MAX_FOLLOW_UPS):
                    break
                follows += 1
                time.sleep(1.0)         # beri waktu aksinya jalan

            drain(audio)
            recent.clear()
            wake.Reset()


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
    except Exception as error:
        log("ERROR: %r" % error)
        if "--parent" in sys.argv:
            Overlay(int(sys.argv[sys.argv.index("--parent") + 1])).send("error")
        sys.exit(1)
