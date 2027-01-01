"""Tests for talk mode: media intents, attachments, knowledge retrieval, chat helpers."""
import os
import sys
import zipfile

import pytest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import friday_chat as chat
import friday_ears as ears
import friday_files as files
import friday_media as media


@pytest.fixture(autouse=True)
def no_user_config(monkeypatch):
    monkeypatch.setattr(media, "config", lambda: {})


# ---------- media intents ----------
@pytest.mark.parametrize("text, want", [
    ("buka youtube", ("open_youtube", None)),
    ("buka spotify", ("open", None)),
    ("putar lagu takkan terganti", ("spotify", "takkan terganti")),
    ("putar lagu sedih", ("youtube", "lagu indonesia menenangkan saat sedih")),
    ("setel volume 50", None),
    ("setel alarm jam 5", None),
    ("aku lagi ngoding", None),
])
def test_intent(text, want):
    assert media.intent(text) == want


def test_invalid_mood_regex_does_not_crash(monkeypatch):
    monkeypatch.setattr(media, "config", lambda: {"moods": {"(": "x", "bosan": "lagu seru"}})
    assert media.mood_of("aku bosan") == "lagu seru"


def test_act_survives_bad_input(monkeypatch):
    def boom(*args):
        raise RuntimeError("boom")
    monkeypatch.setattr(media, "intent", boom)
    assert media.act("putar lagu") == (False, "Maaf, aku gagal menjalankannya.")


def test_act_ignores_non_music():
    assert media.act("apa kabar") is None


def test_matches_ignores_generic_words():
    assert media.matches("lagu takkan terganti", "Takkan Terganti", "Artist")
    assert not media.matches("lagu cinta", "Lagu Lain", "Artist")


# ---------- chat helpers ----------
@pytest.mark.parametrize("text", ["keluar", "udahan", "oke bye", "stop ngobrol", "berhenti bicara"])
def test_exit_phrases(text):
    assert chat.EXIT.match(text)


@pytest.mark.parametrize("text", ["stop", "berhenti", "aku sudah selesai ngoding"])
def test_not_exit_phrases(text):
    assert not chat.EXIT.match(text)


def test_tidy_keeps_accents_and_drops_emoji():
    assert chat.tidy("**Café** enak \U0001F600!") == "Café enak !"


def test_tidy_cuts_at_sentence_boundary():
    text = ("Kalimat satu yang cukup panjang. " * 40).strip()
    out = chat.tidy(text, limit=100)
    assert len(out) <= 100 and out.endswith(".")


# ---------- files ----------
def test_read_text_and_docx(tmp_path):
    note = tmp_path / "a.txt"
    note.write_text("halo dunia", encoding="utf-8")
    assert files.read_attachment(str(note)) == ("text", "halo dunia")

    doc = tmp_path / "a.docx"
    with zipfile.ZipFile(doc, "w") as z:
        z.writestr("word/document.xml", "<w:p><w:t>Tom &amp; Jerry</w:t><w:br/><w:t>dua</w:t></w:p>")
    kind, text = files.read_attachment(str(doc))
    assert kind == "text" and "Tom & Jerry" in text and "&amp;" not in text


def test_binary_rejected(tmp_path):
    blob = tmp_path / "a.bin"
    blob.write_bytes(b"\0\1\2")
    with pytest.raises(ValueError):
        files.read_attachment(str(blob))


def test_retrieve_skips_unreadable_file(tmp_path, monkeypatch):
    (tmp_path / "ok.md").write_text("jadwal ujian matematika hari senin", encoding="utf-8")
    (tmp_path / "bad.md").write_text("rahasia", encoding="utf-8")
    monkeypatch.setattr(files, "KNOWLEDGE", str(tmp_path))
    real_open = open

    def flaky(path, *args, **kwargs):
        if str(path).endswith("bad.md"):
            raise PermissionError("locked")
        return real_open(path, *args, **kwargs)

    monkeypatch.setattr("builtins.open", flaky)
    assert files.retrieve("ujian matematika") == ["jadwal ujian matematika hari senin"]


# ---------- live voice meter & streaming record ----------
def test_voice_meter_and_record_progress():
    np = pytest.importorskip("numpy")
    import queue as q
    import struct

    t = np.arange(1600, dtype=np.float32) / 16000.0
    tone = (np.sin(2 * np.pi * 440 * t) * 14000).astype(np.int16)
    rms, bands = ears.spectrum_bands(tone, np)
    assert 0.2 < rms <= 1.0 and len(bands) == 12 and max(bands) > 0.1

    meter = ears.VoiceMeter(tag="Friday_VoiceMeter_Test")
    meter.write(2, rms, bands)
    raw = bytes(meter.buf[:64]) if meter.buf is not None else bytes(meter.raw)
    tick, state, read_rms, *read_bands = struct.unpack(ears.VoiceMeter.FMT, raw)
    assert tick == 1 and state == 2 and abs(read_rms - rms) < 1e-4 and len(read_bands) == 12

    audio = q.Queue()
    for _ in range(12):
        audio.put(tone.tobytes())
    silence = np.zeros(1600, dtype=np.int16).tobytes()
    for _ in range(10):
        audio.put(silence)

    progress_calls = []
    sound = ears.record(audio, np, floor=50.0, longest=30, pause=4,
                        meter=meter, on_progress=lambda chunks: progress_calls.append(len(chunks)))
    assert sound is not None and len(progress_calls) >= 1
    meter.close()
