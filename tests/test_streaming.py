"""Tests for streamed replies: sentence splitting and speak_reply."""
import os
import sys
import threading

import pytest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import friday_chat as chat


def split(pieces, minimum=25):
    parts = chat.Sentences(minimum)
    out = []
    for piece in pieces:
        out += parts.feed(piece)
    return out + parts.flush()


def test_sentences_split_across_chunks():
    text = "Wah, seharian debugging ya, pasti capek banget. Bug yang mana yang bikin kesel? Cerita aja."
    out = split(list(text))        # satu karakter per potongan
    assert out == ["Wah, seharian debugging ya, pasti capek banget.",
                   "Bug yang mana yang bikin kesel?", "Cerita aja."]


def test_short_sentences_are_merged():
    assert split(["Oke. Iya. Siap, aku dengerin kamu sekarang. Lanjut."]) == [
        "Oke. Iya. Siap, aku dengerin kamu sekarang.", "Lanjut."]


def test_decimal_numbers_are_not_split():
    assert split(["Suhunya sekitar 3.5 derajat di luar sana sekarang."]) == [
        "Suhunya sekitar 3.5 derajat di luar sana sekarang."]


def test_flush_returns_remainder_and_empty_is_nothing():
    assert split(["Halo"]) == ["Halo"]
    assert split([]) == []
    assert split(["   "]) == []


def fake_stream(monkeypatch, pieces, error=None):
    def stream(body, cancel, timeout=180):
        for piece in pieces:
            if cancel.is_set():
                return
            yield piece
        if error:
            raise error
    monkeypatch.setattr(chat, "stream_chat", stream)


def run(monkeypatch, pieces, question="aku capek", error=None, limit=900):
    fake_stream(monkeypatch, pieces, error)
    said = []
    reply = chat.speak_reply({}, question, said.append, lambda: None, limit)
    return reply, said


def test_speaks_sentence_by_sentence(monkeypatch):
    reply, said = run(monkeypatch, ["Pasti capek banget hari ini. ", "Mau cerita dulu ", "soal apa yang terjadi?"])
    assert said == ["Pasti capek banget hari ini.", "Mau cerita dulu soal apa yang terjadi?"]
    assert reply == " ".join(said)


def test_intro_is_dropped_unless_user_greets(monkeypatch):
    pieces = ["Halo! Aku Friday. Pasti capek banget hari ini ya."]
    assert run(monkeypatch, pieces, "aku capek")[1] == ["Pasti capek banget hari ini ya."]
    assert run(monkeypatch, pieces, "halo friday")[1][0].startswith("Halo")


def test_markdown_and_emoji_removed(monkeypatch):
    assert run(monkeypatch, ["**Semangat** ya \U0001F600, kamu pasti bisa melewatinya."])[1] == [
        "Semangat ya , kamu pasti bisa melewatinya."]


def test_length_limit_stops_speaking(monkeypatch):
    sentence = "Ini kalimat yang cukup panjang untuk dites. "
    reply, said = run(monkeypatch, [sentence * 10], limit=100)
    assert 1 <= len(said) < 10 and len(reply) <= 100 + len(sentence)


def test_empty_stream_returns_empty(monkeypatch):
    assert run(monkeypatch, []) == ("", [])


def test_stream_error_propagates(monkeypatch):
    with pytest.raises(OSError):
        run(monkeypatch, ["Satu kalimat lengkap dulu ya. "], error=OSError("putus"))


def test_say_error_cancels_model(monkeypatch):
    seen = {}

    def stream(body, cancel, timeout=180):
        seen["cancel"] = cancel
        yield "Kalimat pertama yang cukup panjang. Kalimat kedua."

    def say(text):
        raise chat.StopChat()

    monkeypatch.setattr(chat, "stream_chat", stream)
    with pytest.raises(chat.StopChat):
        chat.speak_reply({}, "x", say, lambda: None)
    assert seen["cancel"].is_set()


def test_stream_chat_parses_ndjson(monkeypatch):
    lines = [b'{"message":{"content":"Ha"}}\n', b'\n', b'{"message":{"content":"lo"}}\n',
             b'{"done":true,"message":{"content":""}}\n', b'{"message":{"content":"tidak"}}\n']

    class Response:
        def __enter__(self):
            return iter(lines)

        def __exit__(self, *args):
            return False

    monkeypatch.setattr(chat.urllib.request, "urlopen", lambda *a, **k: Response())
    assert "".join(chat.stream_chat({}, threading.Event())) == "Halo"


def test_stream_chat_raises_server_error(monkeypatch):
    class Response:
        def __enter__(self):
            return iter([b'{"error":"model not found"}\n'])

        def __exit__(self, *args):
            return False

    monkeypatch.setattr(chat.urllib.request, "urlopen", lambda *a, **k: Response())
    with pytest.raises(OSError):
        list(chat.stream_chat({}, threading.Event()))


def test_question_dropped_after_a_question(monkeypatch):
    fake_stream(monkeypatch, ["Proyekmu lancar, enak banget dengarnya. ", "Kamu pakai strategi apa?"])
    said = []
    reply = chat.speak_reply({}, "lancar", said.append, lambda: None, may_ask=False)
    assert reply == "Proyekmu lancar, enak banget dengarnya." and len(said) == 1


def test_only_a_question_is_still_spoken(monkeypatch):
    fake_stream(monkeypatch, ["Maksud kamu yang mana?"])
    assert chat.speak_reply({}, "x", lambda t: None, lambda: None, may_ask=False) == "Maksud kamu yang mana?"


def test_heavy_mood_carries_over():
    assert "berat" in chat.turn_guide("dia orangnya ceria", ["aku sangat berduka"])[0]
    assert chat.turn_guide("makan apa ya", ["aku sedih", "halo", "oke"])[0] == ""
