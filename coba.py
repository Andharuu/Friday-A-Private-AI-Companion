"""Coba ngobrol dengan Friday lewat terminal (tanpa mikrofon dan suara), sekaligus kumpulkan data latih.

    python coba.py              model dari config.json
    python coba.py NAMA_MODEL   model lain

Sesudah Friday menjawab:
    /bagus            balasan itu pas, simpan
    /ganti TEKS       balasan yang kamu mau; yang lama disimpan sebagai contoh jelek
    /baru             mulai obrolan baru
    /keluar
Biar topiknya merata:
    /topik [KATEGORI] obrolan baru dari pancingan; tanpa kategori = yang datanya paling sedikit
    /lanjut           kirim ucapan pancingan berikutnya
    /kat KATEGORI     tandai obrolan ketikanmu sendiri
    /stat             jumlah data per kategori
Ketik apa saja selain itu untuk lanjut ngobrol. Data disimpan di memory/dataset.jsonl.
Ingatan Friday yang asli tidak dibaca dan tidak diubah."""
import json
import os
import sys
import time

from friday_chat import speak_reply, start_server, system_prompt, turn_guide
from friday_files import HERE
import pancingan

DATASET = os.path.join(HERE, "memory", "dataset.jsonl")


def config():
    try:
        with open(os.path.join(HERE, "config.json"), encoding="utf-8-sig") as f:
            return json.load(f)
    except (OSError, ValueError):
        return {}


class Session:
    def __init__(self, model, user, path=DATASET):
        self.model, self.path = model, path
        self.system = system_prompt(user)
        self.history = []
        self.reset()

    def reset(self, category=None, script=()):
        self.history = []
        self.category, self.script = category, list(script)
        self.opener = self.script[0] if self.script else None

    def next_line(self):
        return self.script.pop(0) if self.script else None

    def send(self, text, say):
        earlier = [m["content"] for m in self.history if m["role"] == "user"]
        guide, tokens, limit = turn_guide(text, earlier)
        previous = self.history[-1]["content"] if self.history else ""
        self.history.append({"role": "user", "content": text})
        system = self.system + ("\n\n" + guide if guide else "")
        body = {"model": self.model, "keep_alive": "10m",
                "messages": [{"role": "system", "content": system}] + self.history[-12:],
                "options": {"num_predict": tokens, "num_ctx": 6144, "temperature": 0.7,
                            "top_p": 0.9, "repeat_penalty": 1.05}}
        try:
            reply = speak_reply(body, text, say, lambda: None, limit, not previous.rstrip().endswith("?"))
        except BaseException:
            self.history.pop()      # giliran gagal jangan tertinggal di riwayat
            raise
        self.history.append({"role": "assistant", "content": reply})
        return reply

    def save(self, better=None):
        """Simpan giliran terakhir. better = balasan pengganti. False kalau belum ada balasan."""
        if not self.history or self.history[-1]["role"] != "assistant":
            return False
        old = self.history[-1]["content"]
        row = {"messages": [{"role": "system", "content": self.system}] + self.history[:-1]
                           + [{"role": "assistant", "content": better or old}]}
        if better:
            row["rejected"] = old
            self.history[-1] = {"role": "assistant", "content": better}     # obrolan lanjut dari yang benar
        row["model"], row["date"] = self.model, time.strftime("%Y-%m-%d")
        if self.category:
            row["kategori"] = self.category
        if self.opener:
            row["pancingan"] = self.opener
        os.makedirs(os.path.dirname(self.path), exist_ok=True)
        with open(self.path, "a", encoding="utf-8") as f:
            f.write(json.dumps(row, ensure_ascii=False) + "\n")
        return True

    def count(self):
        try:
            with open(self.path, encoding="utf-8") as f:
                return sum(1 for line in f if line.strip())
        except OSError:
            return 0


def main():
    settings = config()
    model = sys.argv[1] if len(sys.argv) > 1 else settings.get("chat_model") or "llama3:8b"
    start_server()
    session = Session(model, str(settings.get("user_name") or "kamu"))
    print("Model: %s\nPerintah: /bagus, /ganti TEKS, /baru, /topik, /lanjut, /kat, /stat, /keluar.\n" % model)
    print(pancingan.report() + "\n")

    def chat(text):
        started = time.monotonic()
        print("Friday: ", end="", flush=True)
        try:
            session.send(text, lambda sentence: print(sentence, end=" ", flush=True))
            print("  (%.0f dtk)" % (time.monotonic() - started))
        except OSError as error:
            print("\nGagal menghubungi model: %s\nCek 'ollama list', namanya harus sama persis." % error)

    while True:
        try:
            text = input("Kamu  : ").strip()
        except (EOFError, KeyboardInterrupt):
            break
        word, _, rest = text.partition(" ")
        if not text:
            continue
        if word == "/keluar":
            break
        if word == "/baru":
            session.reset()
            print("-- obrolan baru --")
        elif word == "/topik":
            category, script = pancingan.pick(session.path, rest.strip() or None)
            if not script:
                print("Kategori: " + ", ".join(pancingan.BANK))
                continue
            session.reset(category, script)
            line = session.next_line()
            print("-- obrolan baru: %s --\nKamu  : %s" % (category, line))
            chat(line)
        elif word == "/lanjut":
            line = session.next_line()
            if line:
                print("Kamu  : " + line)
                chat(line)
            else:
                print("Pancingan habis. Lanjut ketik sendiri, atau /topik.")
        elif word == "/kat":
            if rest.strip() in pancingan.BANK:
                session.category = rest.strip()
                print("Obrolan ini ditandai: " + session.category)
            else:
                print("Kategori: " + ", ".join(pancingan.BANK))
        elif word == "/stat":
            print(pancingan.report(session.path))
        elif word == "/bagus" or word == "/ganti":
            better = rest.strip() if word == "/ganti" else None
            if word == "/ganti" and not better:
                print("Tulis balasannya: /ganti Turut berduka ya.")
            elif session.save(better):
                print("Disimpan. Total %d contoh." % session.count())
            else:
                print("Belum ada balasan untuk disimpan.")
        elif word.startswith("/"):
            print("Perintah tidak dikenal.")
        else:
            chat(text)


if __name__ == "__main__":
    main()
