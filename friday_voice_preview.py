"""Backend CLI ringan untuk FridaySettings.exe (Friday Studio):

    python friday_voice_preview.py voices
    python friday_voice_preview.py speak <voice_id> <lang> <text>
    python friday_voice_preview.py mic-test [whisper_model] [lang]
    python friday_voice_preview.py persona-test <model> <user> <prompt>
    python friday_voice_preview.py memory-list
    python friday_voice_preview.py memory-add <kind> <text>
    python friday_voice_preview.py memory-delete <id>
    python friday_voice_preview.py ollama-models

Seluruh output dikembalikan sebagai satu baris JSON UTF-8 agar mudah dibaca C#.
"""
import asyncio
import json
import os
import sys
import tempfile
import time

from friday_files import HERE, settings
from friday_memory import KINDS, Memory

VOICES = [
    {"id": "local:F1", "title": "Supertonic F1", "mode": "Lokal", "lang": "id",
     "desc": "Suara perempuan lokal offline (cepat, tanpa internet)"},
    {"id": "local:M1", "title": "Supertonic M1", "mode": "Lokal", "lang": "id",
     "desc": "Suara laki-laki lokal offline"},
    {"id": "id-ID-GadisNeural", "title": "Gadis (Indonesia)", "mode": "Online", "lang": "id",
     "desc": "Suara perempuan Bahasa Indonesia natural (edge-tts)"},
    {"id": "id-ID-ArdiNeural", "title": "Ardi (Indonesia)", "mode": "Online", "lang": "id",
     "desc": "Suara laki-laki Bahasa Indonesia (edge-tts)"},
    {"id": "en-GB-SoniaNeural", "title": "Sonia (English UK)", "mode": "Online", "lang": "en",
     "desc": "Suara perintah Bahasa Inggris aksen British"},
    {"id": "en-US-JennyNeural", "title": "Jenny (English US)", "mode": "Online", "lang": "en",
     "desc": "Suara perintah Bahasa Inggris aksen US hangat"},
]


def emit(payload):
    sys.stdout.buffer.write((json.dumps(payload, ensure_ascii=False) + "\n").encode("utf-8"))
    sys.stdout.buffer.flush()


def make_preview_audio(voice_id, lang, text):
    """Buat file audio sementara (.wav atau .mp3) dan kembalikan path-nya."""
    text = (text or "Halo, aku Friday! Senang bisa menemanimu hari ini.").strip()
    os.makedirs(os.path.join(HERE, "voice"), exist_ok=True)
    if voice_id.startswith("local:"):
        from friday_chat import local_voice
        code = voice_id.split(":", 1)[1] or "F1"
        out = os.path.join(HERE, "voice", "studio_preview.wav")
        local_voice({}, text, out, code, lang or "id")
        return {"ok": True, "path": out}

    import edge_tts
    out = os.path.join(HERE, "voice", "studio_preview.mp3")

    async def save():
        await edge_tts.Communicate(text, voice_id).save(out)

    asyncio.run(save())
    return {"ok": True, "path": out}


def run_mic_test(whisper_name="small", lang="id", seconds=3.0):
    """Rekam 3 detik dari mikrofon default, hitung puncak suara & pita gelombang, lalu transkrip."""
    import numpy as np
    import sounddevice as sd
    from faster_whisper import WhisperModel
    from friday_ears import spectrum_bands

    rate = 16000
    frames = int(rate * seconds)
    audio = sd.rec(frames, samplerate=rate, channels=1, dtype="int16")
    sd.wait()
    flat = audio.reshape(-1)
    rms, bands = spectrum_bands(flat[-1600:] if flat.size >= 1600 else flat, np)
    peak = float(np.max(np.abs(flat.astype(np.float32))) / 32768.0) if flat.size else 0.0
    if peak < 0.015:
        return {"ok": True, "peak": round(peak, 3), "rms": round(rms, 3), "bands": [round(b, 3) for b in bands],
                "text": "", "note": "Suara sangat pelan / belum terdengar. Coba bicara lebih dekat ke mikrofon."}

    model = WhisperModel(whisper_name or "small", device="cpu", compute_type="int8")
    segs, _ = model.transcribe(flat.astype(np.float32) / 32768.0, language=lang or "id",
                               beam_size=2, vad_filter=True, condition_on_previous_text=False)
    heard = " ".join(s.text for s in segs).strip()
    return {"ok": True, "peak": round(peak, 3), "rms": round(rms, 3),
            "bands": [round(b, 3) for b in bands], "text": heard,
            "note": "Mikrofon & Whisper berfungsi baik." if heard else "Suara masuk, tetapi tidak ada kata yang dikenali."}


def run_persona_test(model, user, prompt, persona_override=""):
    """Kirim satu giliran uji ke Ollama memakai persona (dari draf editor atau knowledge/friday.md)."""
    from friday_chat import request, start_server, system_prompt, tidy, turn_guide
    cfg = settings()
    model = (model or cfg.get("chat_model") or "llama3:8b").strip()
    user = (user or cfg.get("user_name") or "kamu").strip()
    prompt = (prompt or "Hari ini capek banget rasanya, tugas numpuk.").strip()

    if persona_override.strip():
        base = persona_override.strip() + (
            "\n\nLawan bicaramu %s. Bicara dalam Bahasa Indonesia sehari-hari yang santai "
            "(pakai 'aku' dan 'kamu'). Jawaban satu sampai tiga kalimat tanpa daftar dan tanpa emoji." % user)
    else:
        base = system_prompt(user)

    guide, tokens, limit = turn_guide(prompt, ())
    sys_msg = base + ("\n\n" + guide if guide else "")
    start_server(wait=10)
    started = time.monotonic()
    res = request("/api/chat", {
        "model": model, "stream": False, "keep_alive": "2m",
        "messages": [{"role": "system", "content": sys_msg}, {"role": "user", "content": prompt}],
        "options": {"num_predict": tokens, "num_ctx": 4096, "temperature": 0.7, "top_p": 0.9, "repeat_penalty": 1.05}
    }, timeout=90)
    reply = tidy((res.get("message") or {}).get("content", ""), limit=limit)
    return {"ok": True, "reply": reply, "seconds": round(time.monotonic() - started, 1), "model": model}


def list_memories(mem_path=None):
    m = Memory(mem_path)
    return {"ok": True, "facts": m.facts, "history_count": len(m.history), "role": m.role}


def add_memory(kind, text, mem_path=None):
    kind = (kind or "diminta").strip().lower()
    if kind not in KINDS and kind != "diminta":
        kind = "diminta"
    text = (text or "").strip()
    if not text:
        return {"ok": False, "error": "Isi fakta tidak boleh kosong."}
    m = Memory(mem_path)
    stored = m._store(kind, "", text[:200], text[:200])
    return {"ok": True, "added": bool(stored), "facts": m.facts}


def delete_memory(row_id, mem_path=None):
    m = Memory(mem_path)
    m._delete([int(row_id)])
    m.generation += 1
    return {"ok": True, "facts": m.facts}


def list_ollama_models():
    import friday_doctor as doctor
    try:
        tags = doctor.fetch_json("http://127.0.0.1:11434/api/tags", timeout=2)
        names = sorted(m.get("name", "") for m in tags.get("models", []) if m.get("name"))
        return {"ok": True, "models": names}
    except Exception as error:
        return {"ok": False, "models": [], "error": str(error)}


def build_persona_markdown(assistant_name, user_name, preset, warmth, length_level, ask_level, humor_level, extra_rules):
    """Susun knowledge/friday.md yang bersih & konsisten dari preset + slider sifat + chip aturan."""
    a_name = (assistant_name or "Friday").strip()
    u_name = (user_name or "kamu").strip()

    preset_intro = {
        "santai": "Kamu teman ngobrol %s yang hangat, santai, dan apa adanya." % u_name,
        "empatik": "Kamu pendengar yang tenang, lembut, dan penuh perhatian untuk %s." % u_name,
        "fokus": "Kamu partner belajar dan produktivitas %s yang suportif, lugas, dan menjaga fokus." % u_name,
        "jenaka": "Kamu teman ngobrol %s yang ceria, ringan, dan pintar menyelipkan humor halus di saat yang tepat." % u_name,
    }.get((preset or "santai").lower(), "Kamu teman ngobrol %s." % u_name)

    tone_line = (
        "Bahasa lisan sehari-hari yang lembut, hangat, dan penuh empati." if warmth >= 70
        else "Bahasa lisan yang lugas, jujur, dan tidak bertele-tele." if warmth <= 30
        else "Bahasa lisan yang sederhana dan santai, seperti teman dekat. Kalimatnya utuh dan masuk akal."
    )
    length_line = (
        "Jawab singkat satu sampai dua kalimat saja, kecuali dia minta penjelasan panjang." if length_level <= 35
        else "Boleh menjawab agak mengalir dua sampai empat kalimat kalau topiknya seru, tetap enak didengar." if length_level >= 70
        else "Panjang balasan secukupnya (biasanya satu sampai tiga kalimat), boleh panjang kalau diminta."
    )
    ask_line = (
        "Jarang menutup dengan pertanyaan; cukup tanggapi dengan tulus supaya dia tidak merasa diinterogasi." if ask_level <= 35
        else "Sesekali boleh bertanya balik yang relevan untuk menggali ceritanya, tapi jangan di setiap giliran." if ask_level >= 70
        else "Tidak semua balasan harus diakhiri pertanyaan."
    )
    humor_line = (
        "Jaga nada tetap tenang dan serius; hindari candaan kecuali dia bercanda duluan." if humor_level <= 30
        else "Boleh menyelipkan candaan ringan atau godaan akrab saat suasana santai, tetapi jangan tertawa atau bercanda saat dia sedang berat." if humor_level >= 65
        else "Jangan tertawa atau bercanda saat dia sedang berat."
    )

    bullets = [
        'Pakai "aku" dan "kamu". Jangan pakai "kau", "Anda", atau menyebut %s sebagai "dia".' % u_name,
        tone_line,
        "Jawab hal yang dia katakan. Jangan membicarakan dirimu kecuali ditanya.",
        "Kalau dia sedih atau kena musibah, ikut prihatin dengan kata-kata biasa dan temani. Jangan bilang kamu juga sedih, jangan menasihati kalau tidak diminta.",
        humor_line,
        length_line,
        ask_line,
        "Kamu tidak ingat obrolan lain selain yang tertulis di sini. Kalau ditanya soal yang tidak ada, bilang kamu tidak ingat. Jangan mengarang.",
        "Kamu AI. Jujur soal itu kalau ditanya sungguh-sungguh.",
        "%s itu namamu. Nama dia %s." % (a_name, u_name),
        "Kamu tidak punya hobi, masa lalu, atau kegiatan sendiri. Jangan mengaku suka game, anime, atau semacamnya.",
    ]
    for rule in extra_rules or ():
        clean_rule = str(rule).strip().lstrip("-• ").strip()
        if clean_rule and clean_rule not in bullets:
            bullets.append(clean_rule)

    header = "Namamu %s. %s Bicaralah langsung kepadanya." % (a_name, preset_intro)
    return header + "\n\n" + "\n".join("- " + b for b in bullets) + "\n"


def main(argv=None):
    argv = list(sys.argv[1:] if argv is None else argv)
    cmd = argv[0] if argv else "voices"
    try:
        if cmd == "voices":
            emit({"ok": True, "voices": VOICES})
        elif cmd == "speak":
            voice_id = argv[1] if len(argv) > 1 else "local:F1"
            lang = argv[2] if len(argv) > 2 else "id"
            text = " ".join(argv[3:]) if len(argv) > 3 else ""
            emit(make_preview_audio(voice_id, lang, text))
        elif cmd == "mic-test":
            w_model = argv[1] if len(argv) > 1 else "small"
            lang = argv[2] if len(argv) > 2 else "id"
            emit(run_mic_test(w_model, lang))
        elif cmd == "persona-test":
            payload_file = argv[1] if len(argv) > 1 else ""
            if payload_file and os.path.exists(payload_file):
                with open(payload_file, encoding="utf-8-sig") as f:
                    req = json.load(f)
                emit(run_persona_test(req.get("model"), req.get("user"), req.get("prompt"), req.get("persona", "")))
            else:
                model = argv[1] if len(argv) > 1 else ""
                user = argv[2] if len(argv) > 2 else ""
                prompt = " ".join(argv[3:]) if len(argv) > 3 else ""
                emit(run_persona_test(model, user, prompt))
        elif cmd == "memory-list":
            emit(list_memories())
        elif cmd == "memory-add":
            kind = argv[1] if len(argv) > 1 else "diminta"
            text = " ".join(argv[2:]) if len(argv) > 2 else ""
            emit(add_memory(kind, text))
        elif cmd == "memory-delete":
            emit(delete_memory(argv[1]))
        elif cmd == "ollama-models":
            emit(list_ollama_models())
        else:
            emit({"ok": False, "error": "Perintah tidak dikenal: " + cmd})
            return 1
    except Exception as error:
        emit({"ok": False, "error": str(error)})
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
