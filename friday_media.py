"""Aksi nyata untuk mode bicara: buka Spotify, putar lagu, putar YouTube sesuai mood.

Tes tanpa suara:  python friday_media.py "putar lagu takkan terganti"
"""
import asyncio
import json
import os
import re
import subprocess
import sys
import threading
import time
import urllib.parse
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)

# kata yang menandakan mood -> yang dicari di YouTube (bisa ditimpa "moods" di config.json)
MOODS = {
    "sedih|galau|patah hati|kecewa|nangis": "lagu indonesia menenangkan saat sedih",
    "senang|bahagia|happy|seneng": "lagu indonesia ceria playlist",
    "capek|lelah|penat|pusing|stres|stress": "musik santai penghilang penat",
    "semangat|olahraga|gym": "lagu penyemangat energik",
    "santai|chill|rileks|relax": "chill vibes playlist",
    "fokus|belajar|ngoding|nugas|tugas": "lofi hip hop untuk belajar",
    "ngantuk|tidur": "musik pengantar tidur tenang",
    "marah|kesal|kesel|emosi": "musik instrumental menenangkan",
    "kangen|rindu": "lagu rindu indonesia akustik",
}

PLAY = r"(?:putar|putarin|putarkan|puter|puterin|play|setel|setelin|setelkan|mainkan|mainin)"
LEAD = r"^(?:(?:tolong|coba|dong|friday|bang|eh|oke|ok|sekarang|bisa|can you|please) )*"


def config():
    try:
        with open(os.path.join(HERE, "config.json"), encoding="utf-8-sig") as f:
            return json.load(f)
    except (OSError, ValueError):
        return {}


def clean(text):
    return " ".join(re.sub(r"[^\w ]", " ", text.lower()).split())


def mood_of(text):
    table = dict(MOODS)
    custom = config().get("moods", {})
    if isinstance(custom, dict):
        table.update(custom)
    for words, query in table.items():
        try:
            if re.search(r"\b(?:%s)\b" % words, text):
                return query
        except re.error:        # regex salah di config.json: lewati, jangan matikan obrolan
            log("moods: pola tidak valid %r" % (words,))
    return None


def intent(text, earlier=()):
    """-> ("open", None) / ("spotify", judul) / ("youtube", kata cari) / ("ask", None) / None.

    earlier = ucapan sebelumnya, dipakai untuk menebak mood."""
    said = clean(text)
    youtube = re.search(r"\b(youtube|yutub|you tube)\b", said)
    command = re.match(LEAD + r"(?:%s|buka|bukain|open|cari|carikan)\b" % PLAY, said)
    if not command:
        return None

    rest = said[command.end():]
    rest = re.sub(r"\b(?:di|on|in|pakai|lewat)? ?(?:spotify|youtube|yutub|you tube)\b", " ", rest)
    rest = re.sub(r"\b(dong|ya|yah|deh|aja|nya|please|buat aku|untukku|yang)\b", " ", rest)
    rest = " ".join(re.sub(r"^ *(?:(?:lagu|musik|video|song) )+", " ", rest + " ").split())
    by_mood = re.search(r"\b(mood|suasana hati|perasaan)", said)
    opening = re.match(LEAD + r"(?:buka|bukain|open)\b", said)
    playing = re.match(LEAD + PLAY + r"\b", said)

    if opening and not rest:
        if re.search(r"\bspotify\b", said):
            return ("open", None)
        if youtube:
            return ("open_youtube", None)
    # "setel" juga berarti mengatur: "setel volume 50" bukan permintaan lagu
    if playing and re.match(r"(?:volume|alarm|timer|pengingat|kecerahan|brightness)\b", rest):
        return None

    generic = rest in ("", "lagu", "musik", "video", "sesuatu", "something", "music")
    mood = mood_of(rest) if len(rest.split()) <= 3 else None
    if by_mood or (youtube and (generic or mood)) or (playing and (generic or mood)):
        query = mood or mood_of(clean(text))
        for old in reversed(list(earlier)):
            query = query or mood_of(clean(old))
        return ("youtube", query) if query else ("ask", None)
    if youtube:
        return ("youtube", rest)
    if playing:
        return ("spotify", rest)
    return None


# ---------- SPOTIFY ----------
def open_spotify(url=None):
    app = config().get("apps", {}).get("spotify", {})
    path, args = app.get("path", ""), app.get("args", "")
    if path.lower().endswith(".exe") and "--app-id=" in args:     # PWA di Brave/Chrome
        command = '"%s" %s' % (path, args)
        if url:
            command += ' "--app-launch-url-for-shortcuts-menu-item=%s"' % url
        subprocess.Popen(command)
    else:
        os.startfile(url or path or "https://open.spotify.com")


async def _media():
    from winrt.windows.media.control import (
        GlobalSystemMediaTransportControlsSessionManager as Manager)
    manager = await Manager.request_async()
    for session in manager.get_sessions():
        if session.get_playback_info().playback_status.name == "PLAYING":
            info = await session.try_get_media_properties_async()
            return str(info.title), str(info.artist)
    return None


def playing_now():
    box = {}

    def work():
        try:
            box["value"] = asyncio.run(_media())
        except Exception:
            pass

    thread = threading.Thread(target=work, daemon=True)
    thread.start()
    thread.join(4)
    return box.get("value")


# kata umum yang tidak boleh membuat lagu salah dianggap cocok
GENERIC = {"lagu", "musik", "song", "music", "video", "the", "and", "dan", "yang", "di", "dari",
           "feat", "ft", "official", "lirik", "lyrics", "audio", "by", "a", "of"}


def matches(query, *texts):
    words = set(clean(query).split())
    wanted = (words - GENERIC) or words
    have = set(clean(" ".join(texts)).split())
    return bool(wanted) and len(wanted & have) * 2 >= len(wanted)


def log(text):
    try:
        with open(os.path.join(HERE, "friday.log"), "a", encoding="utf-8") as f:
            f.write(time.strftime("%Y-%m-%d %H:%M:%S") + "  spotify: " + text + "\n")
    except OSError:
        pass


def first_row(left, top, width, dpi):
    """Titik di area kosong baris lagu pertama pada halaman pencarian tab Songs."""
    return left + int(width * 0.45), top + int(184 * dpi / 96)


def double_click_first_row():
    """Klik dua kali baris pertama di jendela Spotify. False kalau jendelanya tidak bisa dipakai."""
    import ctypes
    from ctypes import wintypes
    user = ctypes.WinDLL("user32")
    try:        # supaya koordinat tidak digeser skala layar
        user.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
    except (AttributeError, OSError):
        pass
    user.GetAncestor.restype = user.WindowFromPoint.restype = wintypes.HWND
    user.GetAncestor.argtypes = [wintypes.HWND, wintypes.UINT]
    user.WindowFromPoint.argtypes = [wintypes.POINT]

    found = []
    callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)

    def visit(window, _):
        title, kind = ctypes.create_unicode_buffer(300), ctypes.create_unicode_buffer(64)
        user.GetWindowTextW(window, title, 300)
        user.GetClassNameW(window, kind, 64)
        if (user.IsWindowVisible(window) and kind.value == "Chrome_WidgetWin_1"
                and ("spotify" in title.value.lower() or "\u2022" in title.value)):
            found.append(window)
        return True

    user.EnumWindows(callback(visit), 0)
    if not found:
        log("jendela Spotify tidak ditemukan")
        return False
    window = found[0]       # urutan teratas dulu

    if user.IsIconic(window):
        user.ShowWindow(window, 9)
    user.keybd_event(0x12, 0, 0, 0)     # Alt sebentar, supaya Windows mengizinkan pindah fokus
    user.keybd_event(0x12, 0, 2, 0)
    user.SetForegroundWindow(window)
    time.sleep(0.5)

    rect = wintypes.RECT()
    user.GetWindowRect(window, ctypes.byref(rect))
    dpi = user.GetDpiForWindow(window) or 96
    x, y = first_row(rect.left, rect.top, rect.right - rect.left, dpi)
    # jangan mengklik kalau titiknya tertutup jendela lain
    if user.GetAncestor(user.WindowFromPoint(wintypes.POINT(x, y)), 2) != window:
        log("baris pertama tertutup jendela lain")
        return False

    before = wintypes.POINT()
    user.GetCursorPos(ctypes.byref(before))
    user.SetCursorPos(x, y)
    time.sleep(0.15)
    for _ in range(2):
        user.mouse_event(0x0002, 0, 0, 0, 0)    # tekan
        user.mouse_event(0x0004, 0, 0, 0, 0)    # lepas
        time.sleep(0.07)
    time.sleep(0.2)
    user.SetCursorPos(before.x, before.y)
    log("klik dua kali di %d,%d (dpi %d)" % (x, y, dpi))
    return True


def wait_for(query, seconds):
    """Tunggu sampai lagu yang diminta benar-benar terdengar."""
    for _ in range(seconds):
        time.sleep(1)
        now = playing_now()
        if now and matches(query, *now):
            return now
    return None


def play_spotify(query):
    now = playing_now()
    if now and matches(query, *now):
        return True, "%s dari %s memang lagi diputar." % now
    # ?friday=1 dibaca ekstensi spotify-autoplay, yang menekan play di lagu pertama
    open_spotify("https://open.spotify.com/search/%s/tracks?friday=1" % urllib.parse.quote(query))
    now = wait_for(query, 14)
    if not now:     # ekstensi belum dipasang atau gagal: coba klik dari luar
        log("ekstensi tidak memutar, yang terdengar: %r" % (playing_now(),))
        try:
            if double_click_first_row():
                now = wait_for(query, 5)
        except Exception as error:
            log("%r" % error)
    if now:
        return True, "Oke, sekarang muter %s dari %s." % now
    return False, "Pencarian %s sudah aku buka, tapi lagunya belum jalan. Cek ekstensi autoplay-nya ya." % query


# ---------- YOUTUBE ----------
def first_video(page):
    found = re.search(r'"videoRenderer":\{"videoId":"([\w-]{11})"', page)
    return found.group(1) if found else None


def play_youtube(query):
    search = "https://www.youtube.com/results?search_query=" + urllib.parse.quote_plus(query)
    try:
        request = urllib.request.Request(search, headers={"User-Agent": "Mozilla/5.0", "Accept-Language": "id"})
        with urllib.request.urlopen(request, timeout=10) as response:
            video = first_video(response.read().decode("utf-8", "replace"))
    except OSError:
        video = None
    if not video:
        os.startfile(search)
        return False, "Aku buka hasil pencarian %s di YouTube. Pilih yang kamu mau ya." % query
    os.startfile("https://www.youtube.com/watch?v=%s&list=RD%s" % (video, video))
    return True, "Aku buka di YouTube ya, %s." % query


# ---------- VOLUME ----------
def master_volume():
    """-> (persen, bisu) volume utama Windows, atau None kalau tidak bisa dibaca."""
    box = {}

    def work():
        try:
            import ctypes
            import uuid
            ole = ctypes.OleDLL("ole32")
            ole.CoInitializeEx(None, 0)

            def guid(text):
                return (ctypes.c_byte * 16).from_buffer_copy(uuid.UUID(text).bytes_le)

            def call(obj, index, types, *args):
                table = ctypes.cast(obj, ctypes.POINTER(ctypes.POINTER(ctypes.c_void_p)))[0]
                method = ctypes.WINFUNCTYPE(ctypes.HRESULT, ctypes.c_void_p, *types)(table[index])
                method(obj, *args)

            pointer = ctypes.POINTER(ctypes.c_void_p)
            enumerator, device, endpoint = ctypes.c_void_p(), ctypes.c_void_p(), ctypes.c_void_p()
            ole.CoCreateInstance(guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), None, 23,
                                 guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), ctypes.byref(enumerator))
            call(enumerator, 4, (ctypes.c_int, ctypes.c_int, pointer), 0, 1, ctypes.byref(device))
            call(device, 3, (ctypes.c_void_p, ctypes.c_uint, ctypes.c_void_p, pointer),
                 guid("5CDF2C82-841E-4546-9722-0CF74078229A"), 23, None, ctypes.byref(endpoint))
            level, mute = ctypes.c_float(), ctypes.c_int()
            call(endpoint, 9, (ctypes.POINTER(ctypes.c_float),), ctypes.byref(level))
            call(endpoint, 15, (ctypes.POINTER(ctypes.c_int),), ctypes.byref(mute))
            box["value"] = (round(level.value * 100), bool(mute.value))
        except Exception as error:
            log("volume: %r" % error)

    thread = threading.Thread(target=work, daemon=True)
    thread.start()
    thread.join(3)
    return box.get("value")


def volume_note(volume=None):
    """Kalimat peringatan kalau volume terlalu kencang atau pelan, selain itu kosong."""
    volume = volume or master_volume()
    if not volume:
        return ""
    level, muted = volume
    settings = config()
    if muted or level == 0:
        return "Suaranya lagi dibisukan lho."
    try:
        loud = int(settings.get("volume_loud", 70))
        soft = int(settings.get("volume_soft", 15))
    except (TypeError, ValueError):
        loud, soft = 70, 15
    if level > loud:
        return "Volumenya %d persen, kayaknya kekencangan." % level
    if level < soft:
        return "Volumenya cuma %d persen, mungkin terlalu pelan." % level
    return ""


def act(text, earlier=()):
    """Jalankan kalau ucapan itu permintaan musik.

    -> (mulai, balasan), mulai = True kalau musik atau video sekarang berjalan; None kalau bukan permintaan musik."""
    try:
        found = intent(text, earlier)
        if not found:
            return None
        kind, query = found
        if kind == "open":
            open_spotify()
            return False, "Spotify aku buka ya."
        if kind == "open_youtube":
            os.startfile(config().get("apps", {}).get("youtube", {}).get("path") or "https://www.youtube.com")
            return False, "YouTube aku buka ya."
        if kind == "ask":
            return False, "Lagi pengen suasana apa? Santai, semangat, sedih, atau buat fokus?"
        return play_spotify(query) if kind == "spotify" else play_youtube(query)
    except Exception as error:
        print("media: %r" % error, file=sys.stderr)
        return False, "Maaf, aku gagal menjalankannya."


if __name__ == "__main__":
    said = " ".join(sys.argv[1:])
    print("maksud :", intent(said))
    print("balasan:", act(said))
