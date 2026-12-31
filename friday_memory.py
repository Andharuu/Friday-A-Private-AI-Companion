"""Ingatan mode bicara, semuanya lokal di folder memory/.

chat.json  riwayat obrolan dan peran yang sedang dimainkan
friday.db  fakta tentang pengguna: semantik, episodik, hubungan, prosedur, dan yang dia minta diingat

Fakta otomatis hanya diterima kalau modelnya bisa mengutip persis ucapan pengguna.
Perintah ingat/lupakan dijawab kode, bukan model, supaya Friday tidak bisa mengaku mengingat
sesuatu yang tidak tersimpan."""
import contextlib
import json
import os
import re
import sqlite3
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
PATH = os.path.join(HERE, "memory", "chat.json")
KEEP = 200          # pesan yang disimpan di disk
BUDGET = 9000       # karakter riwayat yang dikirim ke model (kira-kira 3000 token)
BATCH = 20          # ucapan yang dibaca sekali ekstraksi

LEAD = r"^(?:(?:friday|oke|ok|eh|tolong|coba|dan) )*"
REMEMBER = re.compile(LEAD + r"(?:ingat|inget|catat)(?: ya| yah)?(?: kalau| kalo| bahwa| ya) (.+)$")
RECALL = re.compile(r"\b(?:apa (?:saja |aja )?(?:sih )?yang kamu (?:ingat|inget)|kamu (?:ingat|inget) apa (?:saja|aja))\b")
FORGET_ALL = re.compile(LEAD + r"(?:lupakan|hapus) (?:semua|semuanya)(?: (?:ingatanmu|ingatan|obrolan kita))?$")
FORGET_LAST = re.compile(LEAD + r"lupakan (?:itu|yang tadi|yang barusan)$")
FORGET = re.compile(LEAD + r"lupakan (?:soal|tentang) (.+)$")

# Permintaan peran harus tetap berlaku walau percakapannya sudah panjang
ROLE = re.compile(r"\b(role ?play(?:ing)?|rode laying|jadi(?:lah)? (?:pacar|teman|guru|kakak|adik)(?:ku| ku)?|"
                  r"pura ?pura(?: jadi)?|be my \w+|you are my \w+|i want you to be|"
                  r"mulai sekarang kamu|from now on|latihan bahasa (?:inggris|jepang))\b")
ROLE_END = re.compile(r"\b(?:(?:udahan|selesai|stop|berhenti) (?:main )?(?:role ?play|peran(?:nya)?|latihan(?:nya)?)|"
                      r"stop role ?play|kembali (?:jadi )?(?:biasa|normal))\b")

# "kemarin aku cerita apa?" dijawab dari riwayat asli; model kecil suka mengarangnya
PAST = re.compile(r"\b(?:ingat|inget)\b.*\b(kemarin|tadi)\b.*\b(?:cerita|ngomong|bilang|obrolin|bahas)\w*\b.*\bapa\b|"
                  r"\b(kemarin|tadi) (?:aku|kita) (?:cerita|ngomong|bilang|ngobrolin|bahas)\w* (?:soal |tentang )?apa\b")

KINDS = ("semantik", "episodik", "hubungan", "prosedur")
SECRET = re.compile(r"password|kata sandi|\bpin\b|\d[\d .-]{7,}\d", re.I)
COMMON = set("aku kamu yang dan atau itu ini apa dengan untuk dari sudah udah lagi mau bisa tidak nggak "
             "kalau kalo sama saja aja juga ada the you and".split())

SCHEMA = {"type": "object", "required": ["facts"], "properties": {"facts": {"type": "array", "items": {
    "type": "object", "required": ["kind", "key", "text", "quote"], "properties": {
        "kind": {"type": "string", "enum": list(KINDS)}, "key": {"type": "string"},
        "text": {"type": "string"}, "quote": {"type": "string"}}}}}}

PROMPT = """Kamu mencatat hal tentang PENGGUNA yang masih berguna diingat minggu depan.
Jenis: semantik (fakta tetap: nama, kuliah, kesukaan), episodik (kejadian yang dia alami),
hubungan (panggilan atau candaan antara dia dan asisten), prosedur (cara dia ingin diperlakukan).
Aturan:
- Hanya dari ucapan di bawah. Jangan menyimpulkan atau menebak.
- quote = potongan ucapan aslinya, disalin persis.
- text = satu kalimat pendek tentang pengguna.
- key = 1-3 kata topiknya untuk fakta semantik (contoh: nama, hewan peliharaan); selain itu kosong.
- Abaikan pertanyaan, basa-basi, perintah ke asisten, peran/role play, dan kalimat yang tidak jelas.
- Kalau tidak ada yang layak, kembalikan {"facts": []}."""


def clean(text):
    return " ".join(re.sub(r"[^\w ]", " ", text.lower()).split())


class Memory:
    def __init__(self, path=None):
        self.path = path or PATH
        self.db = os.path.join(os.path.dirname(self.path), "friday.db")
        self.history, self.role = [], ""
        self.learning = threading.Lock()
        self.generation = 0         # naik setiap ada yang dilupakan
        os.makedirs(os.path.dirname(self.path), exist_ok=True)
        with self._open() as con:
            con.execute("CREATE TABLE IF NOT EXISTS facts (id INTEGER PRIMARY KEY, kind TEXT, key TEXT, "
                        "text TEXT, quote TEXT, created TEXT, status TEXT DEFAULT 'aktif')")
            con.execute("CREATE TABLE IF NOT EXISTS pending (id INTEGER PRIMARY KEY, text TEXT)")
            con.execute("CREATE VIRTUAL TABLE IF NOT EXISTS search USING fts5(text)")
        old = []
        try:
            with open(self.path, encoding="utf-8") as f:
                data = json.load(f)
            self.history = [m for m in data.get("history", []) if m.get("role") and m.get("content")]
            self.role = str(data.get("role", ""))
            old = list(data.get("facts", []))
        except (OSError, ValueError, AttributeError):
            if os.path.exists(self.path):       # rusak: simpan salinannya, jangan ditimpa diam-diam
                os.replace(self.path, self.path + ".rusak")
        if old:                                 # pindahan dari versi sebelumnya
            for fact in old:
                self._store("diminta", "", fact["text"], fact["text"])
            self.save()

    @contextlib.contextmanager
    def _open(self):
        con = sqlite3.connect(self.db, timeout=10)
        try:
            con.execute("PRAGMA secure_delete = ON")    # yang dilupakan benar-benar hilang
            with con:
                yield con
        finally:
            con.close()

    def _query(self, sql, *args):
        with self._open() as con:
            return con.execute(sql, args).fetchall()

    def _store(self, kind, key, text, quote):
        with self._open() as con:
            if con.execute("SELECT 1 FROM facts WHERE status = 'aktif' AND lower(text) = lower(?)", (text,)).fetchone():
                return False
            if key:     # topik yang sama: yang baru menggantikan, yang lama ditandai usang
                con.execute("UPDATE facts SET status = 'usang' WHERE kind = ? AND key = ?", (kind, key))
            row = con.execute("INSERT INTO facts (kind, key, text, quote, created) VALUES (?, ?, ?, ?, ?)",
                              (kind, key, text, quote, time.strftime("%Y-%m-%d"))).lastrowid
            con.execute("INSERT INTO search (rowid, text) VALUES (?, ?)", (row, text + " " + quote))
        return True

    def _delete(self, ids):
        with self._open() as con:
            for row in ids:
                con.execute("DELETE FROM facts WHERE id = ?", (row,))
                con.execute("DELETE FROM search WHERE rowid = ?", (row,))

    @property
    def facts(self):
        rows = self._query("SELECT id, kind, text, created FROM facts WHERE status = 'aktif' ORDER BY id")
        return [{"id": i, "kind": k, "text": t, "date": d} for i, k, t, d in rows]

    def save(self):
        with open(self.path + ".tmp", "w", encoding="utf-8") as f:
            json.dump({"history": self.history[-KEEP:], "role": self.role}, f, ensure_ascii=False, indent=1)
        os.replace(self.path + ".tmp", self.path)

    def add(self, role, content):
        self.history.append({"role": role, "content": content, "date": time.strftime("%Y-%m-%d")})
        del self.history[:-KEEP]
        self.save()

    def observe(self, text):
        """Antrekan ucapan pengguna untuk dibaca saat standby."""
        if len(clean(text).split()) >= 3 and not ROLE.search(clean(text)):
            with self._open() as con:
                con.execute("INSERT INTO pending (text) VALUES (?)", (text,))

    def learn(self, ask):
        """ask(pesan, skema) -> teks JSON dari model. Mengembalikan jumlah fakta baru."""
        if not self.learning.acquire(blocking=False):
            return 0
        try:
            rows = self._query("SELECT id, text FROM pending ORDER BY id LIMIT ?", BATCH)
            if not rows:
                return 0
            generation = self.generation
            said = [clean(text) for _, text in rows]
            answer = ask([{"role": "system", "content": PROMPT},
                          {"role": "user", "content": "\n".join("- " + text for _, text in rows)}], SCHEMA)
            found = json.loads(answer).get("facts", [])
            if generation != self.generation:       # ada yang dilupakan selagi model bekerja
                return 0
            added = 0
            for fact in found:
                kind, text = fact.get("kind"), str(fact.get("text", "")).strip()
                quote = clean(str(fact.get("quote", "")))
                if (kind in KINDS and text and len(text) <= 200 and len(quote.split()) >= 2
                        and any(" %s " % quote in " %s " % line for line in said)
                        and not SECRET.search(text + " " + quote)):
                    key = clean(str(fact.get("key", "")))[:40] if kind == "semantik" else ""
                    added += self._store(kind, key, text, quote)
            with self._open() as con:
                con.execute("DELETE FROM pending WHERE id <= ?", (rows[-1][0],))
            return added
        finally:
            self.learning.release()

    def recent(self, budget=BUDGET):
        """Pesan terbaru yang muat dalam anggaran; pesan terakhir selalu ikut."""
        picked, size = [], 0
        for message in reversed(self.history):
            size += len(message["content"])
            if picked and size > budget:
                break
            picked.append(message)
        return [{"role": m["role"], "content": m["content"]} for m in reversed(picked)]

    def note_role(self, text):
        said = clean(text)
        if ROLE_END.search(said):
            self.role = ""
        elif ROLE.search(said):
            # permintaan lanjutan menambah, bukan menghapus yang sebelumnya
            self.role = (self.role + " / " + text if self.role else text)[-400:]
        else:
            return
        self.save()

    def relevant(self, query, limit=8):
        words = [w for w in clean(query).split() if len(w) > 2 and w not in COMMON][:20]
        if not words:
            return []
        rows = self._query("SELECT f.text FROM search JOIN facts f ON f.id = search.rowid "
                           "WHERE search MATCH ? AND f.status = 'aktif' ORDER BY rank LIMIT ?",
                           " OR ".join('"%s"' % w for w in words), limit)
        return [r[0] for r in rows]

    def context(self, query=""):
        """Tambahan untuk system prompt: yang selalu berlaku, yang relevan, dan yang terbaru."""
        facts = self.facts
        always = [f["text"] for f in facts if f["kind"] == "prosedur"][-10:]
        picked = ([f["text"] for f in facts if f["kind"] == "diminta"][-20:] + self.relevant(query)
                  + [f["text"] for f in facts if f["kind"] != "prosedur"][-5:])
        picked = list(dict.fromkeys(picked))
        parts = []
        if always:
            parts.append("Cara dia ingin diperlakukan:\n" + "\n".join("- " + t for t in always))
        if picked:
            parts.append("Catatanmu tentang dia (selain obrolan di bawah, hanya ini yang boleh kamu sebut "
                         "sebagai ingatan; pakai kalau nyambung, jangan dibacakan semua):\n"
                         + "\n".join("- " + t for t in picked))
        if self.role:
            parts.append("Peran atau latihan yang dia minta dan MASIH BERLAKU: \"%s\". Tetap jalankan sampai "
                         "dia bilang selesai, tanpa mengumumkannya lagi." % self.role)
        return "\n\n".join(parts)

    def recall_past(self, when):
        """Kutip ucapan dia sendiri dari hari ini ("tadi") atau hari sebelumnya ("kemarin")."""
        today = time.strftime("%Y-%m-%d")
        said = [m for m in self.history if m["role"] == "user" and len(m["content"].split()) >= 3
                and not PAST.search(clean(m["content"]))
                and (m.get("date") == today) == (when == "tadi") and m.get("date")]
        if when != "tadi" and said:     # hari terakhir sebelum hari ini saja
            said = [m for m in said if m["date"] == said[-1]["date"]]
        if not said:
            return "Aku nggak punya catatan obrolan %s." % ("tadi" if when == "tadi" else "sebelum hari ini")
        quotes = "; ".join(m["content"].split("\n")[0][:100] for m in said[-4:])
        return "Yang tercatat, kamu bilang: %s." % quotes.rstrip(".")

    def command(self, text):
        """Balasan kalau ucapan itu perintah ingatan, selain itu None."""
        said = clean(text)
        found = REMEMBER.match(said)
        if found:
            self._store("diminta", "", found.group(1), found.group(1))
            return "Oke, aku ingat: %s." % found.group(1)
        past = PAST.search(said)
        if past:
            return self.recall_past(past.group(1) or past.group(2))
        if RECALL.search(said):
            facts = self.facts
            if not facts:
                return "Belum ada yang aku simpan tentang kamu."
            return "Ada %d catatan. Yang terbaru: %s." % (len(facts), "; ".join(f["text"] for f in facts[-8:]))
        if FORGET_ALL.match(said):
            self.generation += 1
            with self._open() as con:
                for table in ("facts", "search", "pending"):
                    con.execute("DELETE FROM " + table)
            self.history, self.role = [], ""
            self.save()
            return "Sudah, semua ingatan dan obrolan kita aku hapus."
        if FORGET_LAST.match(said):
            facts = self.facts
            self.generation += 1
            with self._open() as con:       # ucapan barusan jangan sampai disimpan belakangan
                con.execute("DELETE FROM pending")
            if not facts:
                return "Nggak ada catatan yang bisa aku hapus."
            self._delete([facts[-1]["id"]])
            return "Oke, sudah aku lupakan: %s." % facts[-1]["text"]
        found = FORGET.match(said)
        if not found:
            return None
        topic = found.group(1)
        has = re.compile(r"\b%s\b" % re.escape(topic)).search
        self.generation += 1
        ids = [r[0] for r in self._query("SELECT id, text, quote, key FROM facts")
               if has(clean(" ".join(str(part) for part in r[1:])))]
        self._delete(ids)
        waiting = [r[0] for r in self._query("SELECT id, text FROM pending") if has(clean(r[1]))]
        with self._open() as con:
            for row in waiting:
                con.execute("DELETE FROM pending WHERE id = ?", (row,))
        before = len(self.history)
        self.history = [m for m in self.history if not has(clean(m["content"]))]
        if has(clean(self.role)):
            self.role = ""
        self.save()
        if ids or waiting or before != len(self.history):
            return "Sudah aku hapus yang soal %s." % topic
        return "Aku nggak menyimpan apa pun soal %s." % topic
