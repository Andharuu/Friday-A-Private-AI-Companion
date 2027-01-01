"""Mode "let's talk": obrolan bebas dengan model lokal di Ollama. Model dilepas saat selesai."""
import json
import os
import queue
import re
import subprocess
import threading
import time
import urllib.error
import urllib.request

from friday_files import HERE, free_ram, identity, private, read_attachment, retrieve, settings
from friday_media import act, playing_now, volume_note
from friday_memory import Memory

URL = "http://127.0.0.1:11434"
# Hanya kalimat pendek yang memang pamit, supaya "aku sudah selesai ngoding" tidak ikut keluar
EXIT = re.compile(
    r"^((oke|ok|ya|udah|sudah|friday|aku mau) )*"
    # "stop" atau "berhenti" saja bisa berarti menghentikan musik, jadi harus disertai ngobrol/bicara
    r"(keluar|selesai|(?:stop|berhenti) (?:dari )?(?:mode )?(?:bicara|ngobrol|chat)|tutup|udahan|sudahan|"
    r"sudah dulu|udah dulu|dadah|bye|good ?bye|sampai jumpa|that s all|stop talking)"
    r"( (dari )?(mode )?(bicara|ngobrol|chat))?( (ya|deh|dulu|friday|aja))*$")


# Kalimat pendek untuk mengecilkan chat; nama Friday tetap bisa dipanggil sesudahnya
MINIMIZE = re.compile(
    r"^((oke|ok|friday|tolong|coba) )*"
    r"(minimi\w*|minimais|kecilkan|kecilin|sembunyikan|sembunyiin|diam dulu)"
    r"( (chat|chatnya|jendela|jendelanya|box|chat box))?( (ya|deh|dulu|dong|friday|aja))*$")
ENJOY = "Oke, selamat mendengarkan. Panggil aku kalau perlu ya."


class StopChat(Exception):
    """Tombol keluar ditekan."""


class MicStopped(Exception):
    """Mikrofon berhenti mengirim suara."""


def request(path, body=None, timeout=180):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(URL + path, data, {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout) as response:
        return json.load(response)


def stream_chat(body, cancel, timeout=180):
    """Hasilkan potongan teks dari /api/chat secara bertahap. Berhenti begitu `cancel` diset."""
    req = urllib.request.Request(URL + "/api/chat", json.dumps(dict(body, stream=True)).encode(),
                                 {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout) as response:
        for line in response:
            if cancel.is_set():
                return
            if not line.strip():
                continue
            part = json.loads(line)
            if part.get("error"):
                raise OSError(part["error"])
            piece = (part.get("message") or {}).get("content", "")
            if piece:
                yield piece
            if part.get("done"):
                return


BOUNDARY = re.compile(r"(?<=[.!?])\s+|\n+")


class Sentences:
    """Memotong teks yang datang sepotong-sepotong menjadi kalimat utuh.

    Kalimat yang lebih pendek dari `minimum` karakter digabung dengan berikutnya, supaya
    suara tidak terpotong-potong ("Oke." lalu "Iya."), dan "3.5" atau "Dr. Budi" tidak terbelah."""

    def __init__(self, minimum=25):
        self.minimum = minimum
        self.buffer = ""

    def feed(self, piece):
        self.buffer += piece
        found = []
        while True:
            cut = next((m for m in BOUNDARY.finditer(self.buffer) if m.start() >= self.minimum), None)
            if not cut:
                return found
            found.append(self.buffer[:cut.start()])
            self.buffer = self.buffer[cut.end():]

    def flush(self):
        rest, self.buffer = self.buffer.strip(), ""
        return [rest] if rest else []


GREETED = re.compile(r"\b(siapa|who are you|kenalan|namamu|halo|hai|hello|hey|hi)\b")


def speak_reply(body, question, say, beat, limit=900, may_ask=True):
    """Minta jawaban dari model lalu bacakan kalimat demi kalimat selagi model masih menulis.

    Mengembalikan teks yang dibacakan ('' kalau model tidak mengeluarkan apa pun)."""
    cancel = threading.Event()
    pieces = queue.Queue()

    def produce():
        try:
            for piece in stream_chat(body, cancel):
                pieces.put(piece)
            pieces.put(None)
        except Exception as error:
            pieces.put(error)

    threading.Thread(target=produce, daemon=True).start()
    splitter, spoken = Sentences(), []
    strip_intro = not GREETED.search(question.lower())      # sapaan dibuang kecuali pengguna menyapa
    size = 0
    held = []       # pertanyaan yang ditahan karena balasan sebelumnya sudah bertanya

    def deliver(sentences):
        nonlocal strip_intro, size
        if not may_ask:
            parts = [p for chunk in sentences for p in re.split(r"(?<=[.!?])\s+", chunk)]
            held.extend(p for p in parts if p.rstrip().endswith("?"))
            sentences = [p for p in parts if not p.rstrip().endswith("?")]
        for sentence in sentences:
            sentence = tidy(sentence, limit)
            if strip_intro:
                sentence = INTRO.sub("", sentence).strip()
            if not sentence:
                continue
            strip_intro = False
            if spoken and size + len(sentence) > limit:
                return True
            say(sentence)
            spoken.append(sentence)
            size += len(sentence) + 1
        return False

    try:
        finished = False
        while not finished:
            beat()
            try:
                item = pieces.get(timeout=1)
            except queue.Empty:
                continue
            if isinstance(item, Exception):
                raise item
            if item is None:
                finished = True
                if deliver(splitter.flush()):
                    break
            elif deliver(splitter.feed(item)):
                break
        if not spoken and held:     # isinya cuma pertanyaan: tetap dibacakan
            may_ask = True
            deliver(held[:1])
    finally:
        cancel.set()        # hentikan model kalau obrolan diputus atau batas panjang tercapai
    return " ".join(spoken)


def while_beating(job, beat):
    """Jalankan job yang lama sambil tetap memberi tanda hidup ke watchdog."""
    result = {}

    def work():
        try:
            result["value"] = job()
        except Exception as error:
            result["error"] = error

    thread = threading.Thread(target=work, daemon=True)
    thread.start()
    while thread.is_alive():
        beat()
        thread.join(1)
    if "error" in result:
        raise result["error"]
    return result["value"]


def start_server(wait=30):
    """Pastikan Ollama menjawab; kalau belum jalan, nyalakan dan tunggu sampai `wait` detik."""
    try:
        request("/api/tags", timeout=3)
        return
    except OSError:
        pass
    subprocess.Popen(["ollama", "serve"], creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    end = time.monotonic() + wait
    while time.monotonic() < end:
        time.sleep(1)
        try:
            request("/api/tags", timeout=3)
            return
        except OSError:
            pass
    raise OSError("Ollama tidak menjawab dalam %d detik" % wait)


EMOJI = re.compile("[\U0001F000-\U0001FAFF\u2600-\u27BF\u2B00-\u2BFF\uFE0F\u200D]")


def tidy(text, limit=900):
    """Buang markdown dan emoji supaya enak dibacakan; huruf beraksen tetap dipertahankan."""
    text = EMOJI.sub("", re.sub(r"[*_#`>]", "", text))
    text = " ".join(text.split())
    if len(text) <= limit:
        return text
    cut = text[:limit]
    stop = max(cut.rfind(mark) for mark in (". ", "! ", "? "))     # potong di batas kalimat
    return cut[:stop + 1] if stop > limit // 2 else cut


INTRO = re.compile(
    r"^(?:(?:halo|hai|hi|hello|hey)\b[^.!?]*[.!?]+\s*"
    r"|(?:(?:aku|saya) (?:adalah |ini )?friday|i am friday|i m friday|i'm friday)\b[^.!?]*[.!?]+\s*)+", re.I)


def no_intro(reply, question):
    """Buang sapaan/perkenalan di awal balasan, kecuali memang ditanya atau disapa."""
    if re.search(r"\b(siapa|who are you|kenalan|namamu|halo|hai|hello|hey|hi)\b", question.lower()):
        return reply
    return INTRO.sub("", reply).strip() or reply


def local_voice(cache, text, path, voice, language):
    """Suara offline Supertonic ke file wav. cache menyimpan modelnya selama mode bicara."""
    if "tts" not in cache:
        from supertonic import TTS
        cache["tts"] = TTS(auto_download=True)
    tts = cache["tts"]
    wav, _ = tts.synthesize(text, voice_style=tts.get_voice_style(voice), lang=language)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tts.save_audio(wav, path)


def keep_alive():
    """Lama model ditahan di memori setelah giliran terakhir; pendek = RAM cepat lega saat standby."""
    return str(settings().get("chat_keep_alive") or "5m")


def ollama_ctx():
    """Kecilkan konteks Ollama otomatis saat sisa RAM tipis agar tidak terjadi HTTP 500 OOM."""
    memory = free_ram()
    if memory and memory[0] < 2.2:
        return 2048
    return 4096


def ram_note(limit=2.0):
    """Peringatan sebelum memuat model kalau RAM hampir habis (log lama mencatat MemoryError)."""
    memory = free_ram()
    if memory and memory[0] < limit:
        return "RAM laptopmu tinggal %.1f GB, jadi aku mungkin agak lambat. Tutup beberapa aplikasi kalau bisa ya." % memory[0]
    return ""


def auto_memory():
    """"auto_memory": false di config.json mematikan pencatatan otomatis."""
    try:
        with open(os.path.join(HERE, "config.json"), encoding="utf-8-sig") as f:
            return str(json.load(f).get("auto_memory", True)).lower() != "false"
    except (OSError, ValueError, AttributeError):
        return True


def take_notes(memory, model, log):
    """Baca ucapan yang belum dibaca dan simpan fakta yang bisa dikutip."""
    def ask(messages, schema):
        body = {"model": model, "stream": False, "keep_alive": "5m", "messages": messages, "format": schema,
                "options": {"temperature": 0, "num_predict": 500, "num_ctx": 6144}}
        return request("/api/chat", body)["message"]["content"]

    try:
        added = memory.learn(ask)
        if added:
            log("catatan baru: %d" % added)
    except Exception as error:      # gagal mencatat tidak boleh menjatuhkan obrolan
        log("catatan: %r" % error)


# Dia minta jawaban panjang: batas panjangnya dilonggarkan untuk giliran itu
LONG = re.compile(r"\b(panjang|paragraf|lengkap|detail|rinci|ceritakan|ceritain|dongeng|long(er)?)\b", re.I)
HEAVY = re.compile(r"\b(sedih|galau|nangis|meninggal|wafat|kecewa|patah hati|putus|capek|lelah|stres+|cemas|"
                   r"takut|kesepian|sendirian|bingung banget|marah|kesal|kesel|duka|berduka|kehilangan)\b", re.I)


def turn_guide(text, earlier=()):
    """-> (petunjuk khusus giliran ini, batas token, batas karakter yang dibacakan)."""
    notes, tokens, limit = [], 220, 900
    if LONG.search(text):
        notes.append("Dia minta jawaban panjang: penuhi jumlah paragraf yang dia sebut, abaikan batas satu "
                     "sampai tiga kalimat. Tetap bahasa lisan, tidak puitis.")
        tokens, limit = 800, 3500
    # suasana berat tidak hilang hanya karena kalimat berikutnya tidak menyebut "sedih"
    if any(HEAVY.search(line) for line in list(earlier)[-2:] + [text]):
        notes.append("Dia sedang berat. Paling banyak tiga kalimat pendek. Sebut satu hal spesifik yang dia "
                     "ceritakan barusan. Tanpa nasihat, tanpa 'aku di sini kalau mau cerita', tanpa 'semangat'.")
    return " ".join(notes), tokens, limit


def system_prompt(user):
    """Dipakai obrolan asli dan coba.py, supaya yang diuji sama persis."""
    return (identity() + "\n\nLawan bicaramu %s. Bicara dalam Bahasa Indonesia sehari-hari yang santai "
              "(pakai 'aku' dan 'kamu'); pakai bahasa Inggris kalau dia minta latihan bahasa Inggris. "
              "Jawabanmu dibacakan dengan suara, jadi biasanya satu sampai tiga kalimat, boleh lebih panjang "
              "kalau dia memang minta penjelasan atau cerita. Tanpa daftar dan tanpa emoji. "
              "Kalau ada lampiran, jawab berdasarkan isinya. "
              "Jangan memperkenalkan diri, menyapa ulang, atau menyebutkan kemampuanmu kecuali ditanya. "
              "Permintaan membuka Spotify atau memutar lagu dan video ditangani program terpisah: "
              "jangan pernah mengaku sudah membuka, memutar, atau mengubah apa pun. Kamu juga tidak bisa "
              "mengubah pengaturan laptop di mode bicara." % user)


def chat(model, user, say, hear, beat, log, show=lambda text: None,
         attach=lambda: [], vision="gemma3:4b", standby=None):
    """say(teks) membacakan dan menunggu selesai; hear() mengembalikan ucapan ('' = diam).

    standby() menyembunyikan jendela lalu menunggu dipanggil; True kalau dipanggil lewat suara."""
    system = system_prompt(user)
    memory = Memory()
    loaded = False
    try:
        def load():
            start_server()
            return request("/api/generate", {"model": model, "keep_alive": keep_alive(),
                                             "options": {"num_ctx": ollama_ctx()}})

        warning = ram_note()
        if warning:
            log("RAM: " + warning)
        while_beating(load, beat)
        loaded = True
        greeting = ("Aku di sini lagi. Mau lanjut atau ada cerita baru?" if memory.history
                    else "Halo %s, aku dengerin. Gimana harimu?" % user)
        say("%s (%s)" % (greeting, warning) if warning else greeting)
        last = time.monotonic()
        before = playing_now()

        def rest(message):
            """Standby: obrolan tetap diingat, lanjut lagi begitu dipanggil."""
            nonlocal last, before
            if message:
                say(message)
            if auto_memory():       # dicatat selagi standby, tidak menahan obrolan
                threading.Thread(target=take_notes, args=(memory, model, log), daemon=True).start()
            log("standby")
            if standby():
                say("Iya?")
            log("lanjut ngobrol")
            last = time.monotonic()
            before = playing_now()

        while True:
            beat()
            if time.monotonic() - last >= 180:      # 3 menit diam
                rest("Aku standby dulu ya. Panggil aja kalau perlu.")
                continue
            text = hear()
            now = playing_now()
            if now and not before:      # musik/video baru dinyalakan sendiri: jangan ganggu
                before = now
                rest(" ".join(filter(None, [volume_note(), ENJOY])))
                continue
            before = now
            if not text:
                continue
            log("obrolan: '%s'" % private(text))
            said = " ".join(re.sub(r"[^a-z0-9 ]", " ", text.lower()).split())
            if EXIT.match(said):
                break
            if MINIMIZE.match(said):
                rest("Oke, aku kecil dulu. Panggil aku kalau perlu ya.")
                continue
            files = attach()
            answer = None if files else memory.command(text)
            if answer:
                show(text)
                say(answer)
                last = time.monotonic()
                continue
            if not files:           # permintaan musik dikerjakan kode, bukan model
                earlier = [m["content"] for m in memory.history[-12:] if m["role"] == "user"]
                action = while_beating(lambda: act(text, earlier), beat)
                if action:
                    began, done = action
                    show(text)
                    log("aksi: %s" % private(done))
                    memory.add("user", text)
                    memory.add("assistant", done)
                    if began:
                        rest(" ".join(filter(None, [done, volume_note(), ENJOY])))
                        continue
                    say(done)
                    last = time.monotonic()
                    continue
            content, images, names = text, [], []
            for path in files:
                name = os.path.basename(path)
                try:
                    kind, data = read_attachment(path)
                except Exception as error:
                    log("lampiran %s: %r" % (name, error))
                    content += "\n\n[File %s gagal dibaca: %s]" % (name, error)
                    continue
                names.append(name)
                if kind == "image":
                    images.append(data)
                else:
                    content += "\n\n[Isi file %s]\n%s" % (name, data)
            show(text + "".join("\n[lampiran: %s]" % n for n in names))
            # isi lampiran hanya dikirim untuk giliran ini; riwayat cukup menyimpan ucapannya
            memory.note_role(text)
            if not memory.role:     # selama role play, ucapannya bukan fakta
                memory.observe(text)
            memory.add("user", text + "".join("\n[lampiran: %s]" % n for n in names))
            context = "\n\n".join(filter(None, [system, memory.context(text)]))
            found = retrieve(text)
            if found:
                context += "\n\nCatatan yang mungkin relevan:\n" + "\n---\n".join(found)
            # lampiran butuh tempat di konteks, jadi riwayatnya dipendekkan
            messages = [{"role": "system", "content": context}] + memory.recent(3000 if files else 9000)
            messages[-1] = {"role": "user", "content": content}
            said_before = [m["content"] for m in messages[1:-1] if m["role"] == "user"]
            guide, tokens, limit = turn_guide(text, said_before)
            previous = next((m["content"] for m in reversed(messages[1:-1]) if m["role"] == "assistant"), "")
            may_ask = not previous.rstrip().endswith("?")
            if guide:
                messages[0] = {"role": "system", "content": context + "\n\n" + guide}
            body = {"model": model, "stream": False, "keep_alive": keep_alive(), "messages": messages,
                    "options": {"num_predict": max(tokens, 320) if files else tokens, "num_ctx": ollama_ctx(),
                                # penalti pengulangan yang tinggi merusak bahasa Indonesia (aku, kamu, yang)
                                "temperature": 0.7, "top_p": 0.9, "repeat_penalty": 1.05}}
            if images:      # llama3 tidak bisa melihat: giliran ini dipakai model penglihatan
                messages[-1] = {"role": "user", "content": content, "images": images}
                body.update(model=vision, keep_alive=0)
            try:
                reply = speak_reply(body, text, say, beat, limit, may_ask)
                if not reply:
                    reply = "Maaf, bisa diulang?"
                    say(reply)
            except urllib.error.HTTPError as error:
                if not images:
                    raise
                log("model gambar: %r" % error)
                reply = "Model untuk melihat gambar belum ada. Jalankan ollama pull %s dulu ya." % vision
                say(reply)
            memory.add("assistant", reply)
            log("friday: '%s'" % private(reply))     # supaya hasil uji bisa dinilai dari log; "log_chat": false menyembunyikannya
            last = time.monotonic()
            # selagi ada musik, jawab sekali lalu standby lagi (kecuali sedang bertanya balik)
            if playing_now() and not reply.endswith("?"):
                rest("")
        say("Oke, sampai nanti.")
        if auto_memory():
            while_beating(lambda: take_notes(memory, model, log), beat)
    except StopChat:
        log("obrolan diputus lewat tombol")
    except MicStopped as error:
        log("obrolan: %s" % error)
        raise       # biar watchdog menjalankan ulang telinga
    except Exception as error:
        log("obrolan ERROR: %r" % error)
        say("Aku nggak bisa menghubungi modelnya. Cek log ya.")
    finally:
        if loaded:
            try:
                request("/api/generate", {"model": model, "keep_alive": 0}, timeout=30)
                log("model dilepas")
            except Exception as error:
                log("gagal melepas model: %r" % error)
