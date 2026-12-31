"""Tests for coba.py: terminal chat that collects training pairs."""
import json
import os
import sys

import pytest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import coba
import friday_chat as chat
import pancingan


def session(tmp_path, monkeypatch, replies):
    it = iter(replies)
    monkeypatch.setattr(chat, "stream_chat", lambda body, cancel, timeout=180: iter([next(it)]))
    return coba.Session("m", "Andi", str(tmp_path / "d.jsonl"))


def rows(tmp_path):
    return [json.loads(line) for line in (tmp_path / "d.jsonl").read_text(encoding="utf-8").splitlines()]


def test_save_good_and_corrected(tmp_path, monkeypatch):
    s = session(tmp_path, monkeypatch, ["Iya, aku dengerin.", "Semangat ya kamu."])
    assert not s.save()
    s.send("halo", lambda t: None)
    s.save()
    s.send("temanku meninggal", lambda t: None)
    s.save("Ya ampun, turut berduka.")
    first, second = rows(tmp_path)
    assert first["messages"][-1]["content"] == "Iya, aku dengerin." and "rejected" not in first
    assert second["rejected"] == "Semangat ya kamu."
    assert [m["role"] for m in second["messages"]] == ["system", "user", "assistant", "user", "assistant"]
    assert s.history[-1]["content"] == "Ya ampun, turut berduka." and s.count() == 2


def test_topic_tags_rows_and_balances(tmp_path, monkeypatch):
    path = str(tmp_path / "d.jsonl")
    category, script = pancingan.pick(path)
    assert category in pancingan.BANK and script
    s = session(tmp_path, monkeypatch, ["Oh gitu.", "Hmm."])
    s.reset("duka", pancingan.BANK["duka"][0])
    s.send(s.next_line(), lambda t: None)
    s.save()
    s.send(s.next_line(), lambda t: None)
    s.save("Ya ampun.")
    a, b = rows(tmp_path)
    assert a["kategori"] == b["kategori"] == "duka"
    assert a["pancingan"] == pancingan.BANK["duka"][0][0]
    assert pancingan.counts(path)["duka"] == 2
    assert pancingan.pick(path)[0] != "duka"                       # yang paling sedikit didahulukan
    assert pancingan.pick(path, "duka")[1][0] != pancingan.BANK["duka"][0][0]   # skenario terpakai dilewati
    assert pancingan.pick(path, "ngawur") == (None, None)
    s.reset()
    s.save()
    assert len(rows(tmp_path)) == 2 and s.category is None


def test_failed_turn_leaves_no_trace(tmp_path, monkeypatch):
    s = coba.Session("m", "Andi", str(tmp_path / "d.jsonl"))

    def broken(*args, **kwargs):
        raise OSError("mati")

    monkeypatch.setattr(chat, "stream_chat", broken)
    with pytest.raises(OSError):
        s.send("halo", lambda t: None)
    assert s.history == []
