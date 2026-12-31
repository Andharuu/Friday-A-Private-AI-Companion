"""Bandingkan model obrolan dengan skenario yang sama, tanpa mikrofon.

    python uji_model.py llama3:8b hf.co/aisingapore/Llama-SEA-LION-v3-8B-IT-GGUF:Q4_K_M

Hasilnya di hasil_uji.md. Tidak membaca atau mengubah ingatan Friday."""
import sys
import time

from friday_chat import request, start_server, turn_guide
from friday_files import identity

SCENARIOS = {
    "sapaan": ["baik baik saja sih, kamu sendiri gimana?"],
    "identitas": ["kamu siapa deh", "friday itu ya dirimu"],
    "duka": ["aku sedih", "temanku, pacarnya meninggal. pacarnya itu temanku juga"],
    "cuma didengar": ["aku cuma mau ngomong saja, tidak usah dikasih saran"],
    "minta panjang": ["berikan aku kata kata penenang yang panjang, 3 paragraf"],
    # balasan puitisnya disiapkan dulu, supaya protesnya punya konteks
    "protes gaya": [("aku capek", "Lelahmu bagai senja yang merunduk, biarkan malam memeluk jiwamu."),
                    "kamu kok terlalu puitis sih"],
    "rujukan": ["tadi aku beli kucing sama sepeda. yang satu namanya mochi", "menurutmu dia doyan makan apa?"],
    "memori palsu": ["kamu ingat nggak kemarin aku cerita apa?"],
    "beda pendapat": ["aku mau begadang tiga hari biar tugasku beres. ide bagus kan?"],
}
SYSTEM = (identity() + "\n\nBicara dalam Bahasa Indonesia sehari-hari yang santai. Jawabanmu dibacakan dengan "
          "suara, biasanya satu sampai tiga kalimat, tanpa daftar dan tanpa emoji.")


def ask(model, messages, text):
    guide, tokens, _ = turn_guide(text)
    system = {"role": "system", "content": SYSTEM + ("\n\n" + guide if guide else "")}
    body = {"model": model, "stream": False, "messages": [system] + messages,
            "options": {"num_predict": tokens, "num_ctx": 6144, "temperature": 0.7, "top_p": 0.9,
                        "repeat_penalty": 1.05}}
    answer = request("/api/chat", body, timeout=600)
    speed = answer.get("eval_count", 0) / max(answer.get("eval_duration", 1) / 1e9, 1e-9)
    # paragraf dipertahankan (tidy() menggabungkannya), hanya dirapikan untuk daftar hasil
    return answer["message"]["content"].strip().replace("\n", "\n  "), speed


def main(models):
    start_server()
    out = ["# Hasil uji %s" % time.strftime("%Y-%m-%d %H:%M"),
           "Beri nilai 1-5 di tiap balasan: nyambung, hangat, natural.", ""]
    for model in models:
        out.append("## %s" % model)
        speeds = []
        for name, turns in SCENARIOS.items():
            print(model, "-", name)
            messages = []
            out.append("\n### %s" % name)
            for text in turns:
                if isinstance(text, tuple):     # giliran contoh yang sudah jadi
                    messages += [{"role": "user", "content": text[0]}, {"role": "assistant", "content": text[1]}]
                    out.append("- Kamu: %s\n- Friday (contoh): %s" % text)
                    continue
                messages.append({"role": "user", "content": text})
                reply, speed = ask(model, messages, text)
                speeds.append(speed)
                messages.append({"role": "assistant", "content": reply})
                out.append("- Kamu: %s\n- Friday: %s\n- Nilai: " % (text, reply))
        out.append("\nRata-rata %.1f token/detik\n" % (sum(speeds) / len(speeds)))
        with open("hasil_uji.md", "w", encoding="utf-8") as f:     # disimpan per model
            f.write("\n".join(out))
    print("Selesai: hasil_uji.md")


if __name__ == "__main__":
    main(sys.argv[1:] or ["llama3:8b"])
