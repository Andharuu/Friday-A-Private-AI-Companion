"""Tests for chat memory: persistence, window, role play, remember/forget."""
import os
import sys
from types import SimpleNamespace

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import friday_chat as chat
import friday_ears as ears
from friday_memory import Memory


def make(tmp_path):
    return Memory(str(tmp_path / "m" / "chat.json"))


def test_persists_across_restart(tmp_path):
    m = make(tmp_path)
    m.add("user", "halo")
    assert m.command("ingat ya aku suka kopi") == "Oke, aku ingat: aku suka kopi."
    again = make(tmp_path)
    assert again.recent() == [{"role": "user", "content": "halo"}]
    assert "aku suka kopi" in again.context()


def test_questions_and_reminders_are_not_commands(tmp_path):
    m = make(tmp_path)
    for text in ["ingat gak kemarin", "ingatkan aku jam 5", "lupakan saja", "aku ingat kalau dulu hujan"]:
        assert m.command(text) is None, text


def test_forget(tmp_path):
    m = make(tmp_path)
    m.command("ingat ya aku suka kopi")
    m.command("ingat ya aku punya kucing")
    m.add("user", "kopi tadi pahit")
    assert m.command("lupakan soal kopi").startswith("Sudah")
    assert [f["text"] for f in m.facts] == ["aku punya kucing"] and m.history == []
    m.command("lupakan semua")
    assert make(tmp_path).facts == []


def test_window_keeps_newest_within_budget(tmp_path):
    m = make(tmp_path)
    for i in range(30):
        m.add("user", "%02d" % i + "x" * 98)
    picked = m.recent(1000)
    assert len(picked) == 10 and picked[-1]["content"].startswith("29")


def test_role_survives_long_chat_until_ended(tmp_path):
    m = make(tmp_path)
    m.note_role("kita main role playing, jadilah pacarku")
    for i in range(100):
        m.add("user", "ngobrol biasa")
    assert "jadilah pacarku" in make(tmp_path).context()
    m.note_role("udahan role play ya")
    assert m.context() == ""


def test_phantom_only_dropped_when_unsure():
    seg = lambda t, p, l: SimpleNamespace(text=t, no_speech_prob=p, avg_logprob=l)
    assert ears.invented(seg(" Terima kasih.", 0.4, -0.3))
    assert not ears.invented(seg(" Terima kasih.", 0.01, -0.2))
    assert not ears.invented(seg(" Terima kasih sudah dengerin aku.", 0.4, -0.9))


def test_chat_sends_history_and_facts(tmp_path, monkeypatch):
    import friday_memory
    monkeypatch.setattr(friday_memory, "PATH", str(tmp_path / "chat.json"))
    bodies = []
    monkeypatch.setattr(chat, "start_server", lambda: None)
    monkeypatch.setattr(chat, "request", lambda *a, **k: {})
    monkeypatch.setattr(chat, "playing_now", lambda: None)
    monkeypatch.setattr(chat, "act", lambda t, e: None)
    monkeypatch.setattr(chat, "speak_reply", lambda body, q, say, beat, limit=900, may_ask=True: bodies.append(body) or "iya")
    monkeypatch.setattr(chat, "auto_memory", lambda: False)
    monkeypatch.setattr(chat, "auto_memory", lambda: False)

    def session(lines):
        it, said = iter(lines), []
        chat.chat("x", "A", said.append, lambda: next(it, "keluar"), lambda: None, lambda t: None)
        return said

    session(["ingat ya aku alergi udang", "namaku andi"])
    said = session(["kamu tahu namaku"])
    assert said[0].startswith("Aku di sini lagi")
    messages = bodies[-1]["messages"]
    assert "alergi udang" in messages[0]["content"]
    assert [m["content"] for m in messages[1:]] == ["namaku andi", "iya", "kamu tahu namaku"]


def answer(*facts):
    import json
    return lambda messages, schema: json.dumps({"facts": [dict(zip(("kind", "key", "text", "quote"), f)) for f in facts]})


def test_learn_requires_real_quote(tmp_path):
    m = make(tmp_path)
    m.observe("aku kuliah di Lamongan jurusan informatika")
    added = m.learn(answer(("semantik", "kuliah", "Kuliah di Lamongan", "aku kuliah di Lamongan"),
                           ("semantik", "hewan", "Punya anjing", "aku punya anjing")))
    assert added == 1 and [f["text"] for f in m.facts] == ["Kuliah di Lamongan"]
    assert m._query("SELECT * FROM pending") == []


def test_newer_fact_replaces_older(tmp_path):
    m = make(tmp_path)
    for city in ("Surabaya", "Lamongan"):
        m.observe("sekarang aku tinggal di " + city)
        m.learn(answer(("semantik", "tempat tinggal", "Tinggal di " + city, "tinggal di " + city)))
    assert [f["text"] for f in m.facts] == ["Tinggal di Lamongan"]
    assert m.relevant("kamu tahu aku tinggal dimana") == ["Tinggal di Lamongan"]


def test_bad_model_output_keeps_queue(tmp_path):
    m = make(tmp_path)
    m.observe("aku suka hujan deras")
    logged = []
    chat.take_notes(SimpleNamespace(learn=lambda ask: m.learn(lambda *a: "bukan json")), "x", logged.append)
    assert logged and len(m._query("SELECT * FROM pending")) == 1


def test_secrets_and_forgotten_are_not_stored(tmp_path):
    m = make(tmp_path)
    m.observe("password wifi aku rahasia123")
    assert m.learn(answer(("semantik", "wifi", "Password wifi rahasia123", "password wifi aku"))) == 0
    m.observe("aku suka banget kopi hitam")

    def slow(messages, schema):
        m.command("lupakan soal kopi")
        return answer(("semantik", "minum", "Suka kopi", "suka banget kopi"))(messages, schema)

    assert m.learn(slow) == 0 and m.facts == []


def test_old_json_facts_are_migrated(tmp_path):
    (tmp_path / "chat.json").write_text('{"history": [], "facts": [{"text": "aku alergi udang"}]}', encoding="utf-8")
    m = Memory(str(tmp_path / "chat.json"))
    assert [f["text"] for f in m.facts] == ["aku alergi udang"]
    assert len(Memory(str(tmp_path / "chat.json")).facts) == 1


def test_turn_guide_lengthens_only_when_asked():
    assert chat.turn_guide("berikan kata penenang 3 paragraf")[1:] == (800, 3500)
    guide, tokens, limit = chat.turn_guide("temanku pacarnya meninggal")
    assert "berat" in guide and (tokens, limit) == (220, 900)
    assert chat.turn_guide("halo") == ("", 220, 900)


def test_past_questions_answered_from_history(tmp_path):
    m = make(tmp_path)
    assert m.command("kamu ingat nggak kemarin aku cerita apa?").startswith("Aku nggak punya")
    m.history = [{"role": "user", "content": "temanku lagi sakit nih", "date": "2000-01-01"},
                 {"role": "assistant", "content": "semoga cepat sembuh", "date": "2000-01-01"}]
    m.add("user", "tugasku numpuk banget hari ini")
    assert m.command("kemarin aku cerita apa") == "Yang tercatat, kamu bilang: temanku lagi sakit nih."
    assert "tugasku numpuk" in m.command("tadi aku ngomong apa")
    assert m.command("kemarin aku beli kucing") is None
    assert all(set(x) == {"role", "content"} for x in m.recent())
