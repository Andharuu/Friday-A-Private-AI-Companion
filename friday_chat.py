"""Mode "let's talk": obrolan bebas dengan model lokal di Ollama. Model dilepas saat selesai."""
import json
import os
import re
import subprocess
import threading
import time
import urllib.error
import urllib.request

from friday_files import identity, read_attachment, retrieve
from friday_media import act, playing_now, started, volume_note

URL = "http://127.0.0.1:11434"
# Hanya kalimat pendek yang memang pamit, supaya "aku sudah selesai ngoding" tidak ikut keluar
EXIT = re.compile(
    r"^((oke|ok|ya|udah|sudah|friday|aku mau) )*"
    r"(keluar|selesai|berhenti|stop|tutup|udahan|sudahan|sudah dulu|udah dulu|dadah|bye|good ?bye|"
    r"sampai jumpa|that s all|stop talking)"
    r"( (dari )?(mode )?(bicara|ngobrol|chat))?( (ya|deh|dulu|friday|aja))*$")


# Kalimat pendek untuk mengecilkan chat; nama Friday tetap bisa dipanggil sesudahnya
MINIMIZE = re.compile(
    r"^((oke|ok|friday|tolong|coba) )*"
    r"(minimi\w*|minimais|kecilkan|kecilin|sembunyikan|sembunyiin|diam dulu)"
    r"( (chat|chatnya|jendela|jendelanya|box|chat box))?( (ya|deh|dulu|dong|friday|aja))*$")
ENJOY = "Oke, selamat mendengarkan. Panggil aku kalau perlu ya."


class StopChat(Exception):
    """Tombol keluar ditekan."""


def request(path, body=None, timeout=180):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(URL + path, data, {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout) as response:
        return json.load(response)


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


def start_server():
    try:
        request("/api/tags", timeout=3)
    except OSError:
        subprocess.Popen(["ollama", "serve"], creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        time.sleep(4)


def tidy(text):
    """Buang markdown dan emoji supaya enak dibacakan."""
    text = re.sub(r"[*_#`>]", "", text)
    text = text.encode("ascii", "ignore").decode()
    return " ".join(text.split())[:900]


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


def chat(model, user, say, hear, beat, log, show=lambda text: None,
         attach=lambda: [], vision="gemma3:4b", standby=None):
    """say(teks) membacakan dan menunggu selesai; hear() mengembalikan ucapan ('' = diam).

    standby() menyembunyikan jendela lalu menunggu dipanggil; True kalau dipanggil lewat suara."""
    system = (identity() + "\n\nLawan bicaramu %s. Selalu jawab dalam Bahasa Indonesia sehari-hari yang santai "
              "dan natural (pakai 'aku' dan 'kamu'), satu sampai tiga kalimat, tanpa daftar dan tanpa emoji. "
              "Kalau ada lampiran, jawab berdasarkan isinya. "
              "Jangan memperkenalkan diri, menyapa ulang, atau menyebutkan kemampuanmu kecuali ditanya. "
              "Permintaan membuka Spotify atau memutar lagu dan video ditangani program terpisah: "
              "jangan pernah mengaku sudah membuka, memutar, atau mengubah apa pun." % user)
    history = []
    loaded = False
    try:
        def load():
            start_server()
            return request("/api/generate", {"model": model, "keep_alive": "5m"})

        while_beating(load, beat)
        loaded = True
        say("Halo %s, aku dengerin. Gimana harimu?" % user)
        last = time.monotonic()
        before = playing_now()

        def rest(message):
            """Standby: obrolan tetap diingat, lanjut lagi begitu dipanggil."""
            nonlocal last, before
            if message:
                say(message)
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
            log("obrolan: '%s'" % text)
            said = " ".join(re.sub(r"[^a-z0-9 ]", " ", text.lower()).split())
            if EXIT.match(said):
                break
            if MINIMIZE.match(said):
                rest("Oke, aku kecil dulu. Panggil aku kalau perlu ya.")
                continue
            files = attach()
            if not files:           # permintaan musik dikerjakan kode, bukan model
                earlier = [m["content"] for m in history if m["role"] == "user"]
                done = while_beating(lambda: act(text, earlier), beat)
                if done:
                    show(text)
                    log("aksi: %s" % done)
                    history.append({"role": "user", "content": text})
                    history.append({"role": "assistant", "content": done})
                    if started(done):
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
            history.append({"role": "user", "content": content})
            context = system
            found = retrieve(text)
            if found:
                context += "\n\nCatatan yang mungkin relevan:\n" + "\n---\n".join(found)
            messages = [{"role": "system", "content": context}] + history[-12:]
            body = {"model": model, "stream": False, "keep_alive": "5m", "messages": messages,
                    "options": {"num_predict": 320 if files else 180, "num_ctx": 6144}}
            if images:      # llama3 tidak bisa melihat: giliran ini dipakai model penglihatan
                messages[-1] = {"role": "user", "content": content, "images": images}
                body.update(model=vision, keep_alive=0)
            try:
                answer = while_beating(lambda: request("/api/chat", body), beat)
                reply = no_intro(tidy(answer["message"]["content"]), text) or "Maaf, bisa diulang?"
            except urllib.error.HTTPError as error:
                if not images:
                    raise
                log("model gambar: %r" % error)
                reply = "Model untuk melihat gambar belum ada. Jalankan ollama pull %s dulu ya." % vision
            history.append({"role": "assistant", "content": reply})
            say(reply)
            last = time.monotonic()
            # selagi ada musik, jawab sekali lalu standby lagi (kecuali sedang bertanya balik)
            if playing_now() and not reply.endswith("?"):
                rest("")
        say("Oke, sampai nanti.")
    except StopChat:
        log("obrolan diputus lewat tombol")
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
