"""Tests for the settings logic (no window needed) and a headless smoke test of the GUI."""
import json
import os
import shutil
import sys
import time

import pytest

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import friday_doctor as doctor
import friday_settings as s

ROOT = os.path.join(os.path.dirname(__file__), "..")


def field(key):
    return next(f for group in (s.GENERAL, s.LISTENING, s.TALK, s.DISPLAY) for f in group if f.key == key)


# ---------- fields ----------
def test_bool_field_roundtrip():
    f = field("wake_word")
    assert s.to_widget(f, None) is True and s.to_widget(f, False) is False
    assert s.from_widget(f, True) is True


def test_flag_field_keeps_text_values_for_csharp():
    f = field("alerts")
    assert s.to_widget(f, "true") is True and s.to_widget(f, "false") is False
    assert s.from_widget(f, True) == "true" and s.from_widget(f, False) == "false"


def test_numstr_is_saved_as_text_like_the_existing_config():
    f = field("break_after")
    assert s.from_widget(f, " 90 ") == "90"
    assert s.to_widget(f, None) == "120"


def test_int_field_validates_range():
    f = field("volume_loud")
    assert s.from_widget(f, "80") == 80
    for bad in ("abc", "101", "-1", ""):
        with pytest.raises(ValueError):
            s.from_widget(f, bad)


def test_coordinate_must_be_number():
    f = field("latitude")
    assert s.from_widget(f, "-7.25") == "-7.25"
    with pytest.raises(ValueError):
        s.from_widget(f, "tujuh")


def test_default_values_are_not_written_but_existing_keys_are_kept():
    config = {}
    s.apply_field(config, field("volume_loud"), "70")
    s.apply_field(config, field("chat_model"), "llama3:8b")
    assert config == {}
    s.apply_field(config, field("volume_loud"), "80")
    assert config == {"volume_loud": 80}
    config = {"alerts": "true"}
    s.apply_field(config, field("alerts"), True)
    assert config == {"alerts": "true"}


# ---------- tables ----------
def test_apps_roundtrip_preserves_unknown_entry_keys():
    config = {"apps": {"spotify": {"path": "a", "args": "", "icon": "x"}}}
    s.apps_apply(config, [("spotify", "b", "--x"), ("code", "code", "")])
    assert config["apps"]["spotify"] == {"path": "b", "args": "--x", "icon": "x"}
    assert config["apps"]["code"] == {"path": "code", "args": ""}


def test_schedule_roundtrip_sorts_and_drops_removed_days():
    config = {"schedule": {"monday": [{"time": "08:00", "name": "A", "room": "1"}], "tuesday": []}}
    rows = s.schedule_rows(config)
    assert rows == [("monday", "08:00", "A", "1")]
    s.schedule_apply(config, [("monday", "10:00", "B", ""), ("monday", "8:30", "C", "2")])
    assert [x["name"] for x in config["schedule"]["monday"]] == ["C", "B"]
    assert config["schedule"]["tuesday"] == []


def test_modes_roundtrip():
    config = {"modes": {"study": {"open": ["open:spotify"], "focus": 25, "extra": 1}}}
    assert s.modes_rows(config) == [("study", "open:spotify", "25")]
    s.modes_apply(config, [("study", "open:code; folder:khs", "")])
    assert config["modes"]["study"] == {"open": ["open:code", "folder:khs"], "focus": 0, "extra": 1}


def test_moods_not_created_when_empty():
    config = {}
    s.moods_apply(config, [])
    assert "moods" not in config
    s.moods_apply(config, [("bosan", "lagu seru")])
    assert config["moods"] == {"bosan": "lagu seru"}


def test_malformed_sections_do_not_crash_loading():
    config = {"apps": ["x"], "folders": 3, "hotkeys": None, "modes": {"a": 1}, "schedule": {"monday": "oops"}}
    assert s.apps_rows(config) == [] and s.folders_rows(config) == [] and s.hotkeys_rows(config) == []
    assert s.modes_rows(config) == [("a", "", "0")] and s.schedule_rows(config) == []


# ---------- validation ----------
def test_validate_catches_bad_hotkey_time_and_regex():
    config = {"hotkeys": {"ctrl+alt+kk": "x", "ctrl+alt+k": "ok"},
              "schedule": {"monday": [{"time": "25:00", "name": "A", "room": ""}]},
              "moods": {"(": "x"}}
    text = " ".join(s.validate(config))
    assert "ctrl+alt+kk" in text and "25:00" in text and "'('" in text
    assert s.validate({"hotkeys": {"ctrl+alt+k": "x"}}) == []


# ---------- files ----------
def test_write_config_keeps_backup_and_unicode(tmp_path):
    path = str(tmp_path / "config.json")
    s.write_config({"user_name": "Andharu"}, path)
    s.write_config({"user_name": "Raffi é"}, path)
    assert json.load(open(path, encoding="utf-8"))["user_name"] == "Raffi é"
    assert json.load(open(path + ".bak", encoding="utf-8"))["user_name"] == "Andharu"
    assert not os.path.exists(path + ".tmp")


def test_read_config_missing_and_invalid(tmp_path):
    assert s.read_config(str(tmp_path / "none.json")) == {}
    bad = tmp_path / "bad.json"
    bad.write_text("[1]", encoding="utf-8")
    with pytest.raises(ValueError):
        s.read_config(str(bad))


def test_every_form_key_is_known_to_doctor():
    for group in (s.GENERAL, s.LISTENING, s.TALK, s.DISPLAY):
        for f in group:
            assert f.key in doctor.KEYS, f.key


# ---------- GUI smoke test (needs a display; skipped otherwise) ----------
@pytest.fixture
def app(tmp_path, monkeypatch):
    tk = pytest.importorskip("tkinter")
    for name in ("config.json", "config.example.json"):
        if os.path.exists(os.path.join(ROOT, name)):
            shutil.copy(os.path.join(ROOT, name), tmp_path / "config.json")
            break
    monkeypatch.setattr(s, "HERE", str(tmp_path))
    monkeypatch.setattr(s.messagebox, "showerror", lambda *a, **k: None)
    window = None
    for attempt in range(3):        # Tcl kadang gagal membaca init.tcl sesaat di Windows
        try:
            window = s.App(str(tmp_path / "config.json"))
            break
        except tk.TclError as error:
            last = error
            time.sleep(0.5)
    if window is None:
        pytest.skip("Tk tidak bisa dibuat: %s" % str(last)[:80])
    window.withdraw()
    yield window
    window.destroy()


def test_gui_save_changes_nothing_when_untouched(app, tmp_path):
    before = json.load(open(app.path, encoding="utf-8"))
    assert app.save() is True
    after = json.load(open(app.path, encoding="utf-8"))
    assert after == before


def test_gui_edit_saves_value_and_keeps_unknown_keys(app, tmp_path):
    data = json.load(open(app.path, encoding="utf-8"))
    data["custom_unknown"] = {"keep": True}
    json.dump(data, open(app.path, "w", encoding="utf-8"))
    app.load()
    general = app.tabs[0]
    general.vars["user_name"].set("Budi")
    app.tabs[1].vars["follow_up"].set(True)
    assert app.save() is True
    saved = json.load(open(app.path, encoding="utf-8"))
    assert saved["user_name"] == "Budi" and saved["follow_up"] is True and saved["custom_unknown"] == {"keep": True}


def test_gui_rejects_invalid_value(app):
    talk = next(t for t in app.tabs if isinstance(t, s.Form) and "chat_model" in t.vars)
    talk.vars["volume_loud"].set("banyak")
    before = open(app.path, encoding="utf-8").read()
    assert app.save() is False
    assert open(app.path, encoding="utf-8").read() == before
