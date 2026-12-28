"""Lampiran (gambar, PDF, Word, teks) dan pengetahuan Friday (folder knowledge/)."""
import base64
import glob
import math
import os
import re
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
KNOWLEDGE = os.path.join(HERE, "knowledge")
IMAGES = (".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif")
LIMIT = 6000        # karakter per file, supaya muat di konteks model


def read_attachment(path):
    """-> ("image", base64) atau ("text", isi). ValueError kalau tidak bisa dibaca."""
    if os.path.getsize(path) > 10_000_000:
        raise ValueError("file lebih dari 10 MB")
    kind = os.path.splitext(path)[1].lower()
    if kind in IMAGES:
        with open(path, "rb") as f:
            return "image", base64.b64encode(f.read()).decode()
    if kind == ".pdf":
        from pypdf import PdfReader
        text = "\n".join(page.extract_text() or "" for page in PdfReader(path).pages)
    elif kind == ".docx":
        with zipfile.ZipFile(path) as z:
            xml = z.read("word/document.xml").decode("utf-8")
        text = re.sub(r"<[^>]+>", "", xml.replace("</w:p>", "\n"))
    else:
        with open(path, "rb") as f:
            raw = f.read()
        if b"\0" in raw:
            raise ValueError("jenis file ini belum bisa dibaca")
        text = raw.decode("utf-8-sig", "replace")
    if not text.strip():
        raise ValueError("tidak ada teks di dalamnya")
    return "text", text[:LIMIT] + ("\n[dipotong]" if len(text) > LIMIT else "")


def identity():
    try:
        with open(os.path.join(KNOWLEDGE, "friday.md"), encoding="utf-8-sig") as f:
            return f.read().strip()
    except OSError:
        return "Kamu adalah Friday, asisten di laptop ini."


def words(text):
    return set(w for w in re.findall(r"[a-z0-9]+", text.lower()) if len(w) > 2)


def retrieve(query, top=3):
    """Potongan catatan di knowledge/ (selain friday.md) yang paling cocok dengan pertanyaan."""
    chunks = []
    for path in glob.glob(os.path.join(KNOWLEDGE, "*")):
        if os.path.basename(path) == "friday.md" or not path.lower().endswith((".md", ".txt")):
            continue
        with open(path, encoding="utf-8-sig", errors="replace") as f:
            for part in re.split(r"\n\s*\n", f.read()):
                if part.strip():
                    chunks.append((words(part + " " + os.path.basename(path)), part.strip()[:800]))
    wanted = words(query)
    # kata yang jarang muncul bobotnya lebih besar
    weight = {w: math.log(1 + len(chunks) / (1 + sum(w in c for c, _ in chunks))) for w in wanted}
    scored = sorted(((sum(weight[w] for w in wanted & c), text) for c, text in chunks), reverse=True)
    return [text for score, text in scored[:top] if score > 0]
