"""Tests for friday_doctor and log rotation."""
import json
import os
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import friday_doctor as doctor
import friday_ears as ears


def levels(results):
    return {name: level for level, name, _ in results}


def test_python_version_levels():
    assert doctor.check_python((3, 9, 0))[0][0] == doctor.FAIL
    assert doctor.check_python((3, 12, 1))[0][0] == doctor.OK
    assert doctor.check_python((3, 14, 0))[0][0] == doctor.WARN


def test_missing_required_is_fail_and_optional_is_warn():
    found = levels(doctor.check_packages(lambda name: name != "vosk" and name != "pypdf"))
    assert found["vosk"] == doctor.FAIL
    assert found["pypdf"] == doctor.WARN
    assert "numpy" in found and found["numpy"] == doctor.OK


def test_has_module_handles_missing_parent():
    assert doctor.has_module("json")
    assert not doctor.has_module("no_such_parent.child")


def test_config_missing_invalid_and_valid(tmp_path):
    config, found = doctor.load_config(str(tmp_path / "none.json"))
    assert config == {} and found[0][0] == doctor.WARN

    bad = tmp_path / "bad.json"
    bad.write_text("{oops", encoding="utf-8")
    assert doctor.load_config(str(bad))[1][0][0] == doctor.FAIL

    good = tmp_path / "good.json"
    good.write_text(json.dumps({"wake_word": True, "volume_loud": 70}), encoding="utf-8")
    assert doctor.load_config(str(good))[1] == [(doctor.OK, "config.json", "valid")]


def test_config_flags_type_unknown_key_and_bad_regex():
    found = doctor.check_config({"wake_word": "yes", "volume_loud": True, "mystery": 1,
                                 "moods": {"(": "x"}})
    text = " ".join(detail for _, _, detail in found)
    assert "wake_word harus bool" in text
    assert "volume_loud harus int" in text
    assert "kunci tidak dikenal: mystery" in text
    assert "pola '('" in text


def test_example_config_passes():
    path = os.path.join(os.path.dirname(__file__), "..", "config.example.json")
    assert doctor.load_config(path)[1] == [(doctor.OK, "config.json", "valid")]


def test_ollama_down_is_warning_only():
    def down(url):
        raise OSError("refused")
    assert levels(doctor.check_ollama({}, fetch=down)) == {"ollama": doctor.WARN}


def test_ollama_model_presence():
    def up(url):
        return {"models": [{"name": "llama3:8b"}]}
    found = levels(doctor.check_ollama({}, fetch=up))
    assert found["model chat"] == doctor.OK
    assert found["model gambar"] == doctor.WARN
    missing = levels(doctor.check_ollama({"chat_model": "qwen2.5:7b"}, fetch=up))
    assert missing["model chat"] == doctor.FAIL


def test_model_name_without_tag_means_latest():
    assert doctor.model_present("nomic-embed-text", {"nomic-embed-text:latest"})
    assert not doctor.model_present("llama3", {"llama3:8b"})


def test_microphone_check():
    assert doctor.check_microphone(lambda kind: {"name": "Mic"})[0][0] == doctor.OK

    def none(kind):
        raise RuntimeError("no device")
    assert doctor.check_microphone(none)[0][0] == doctor.FAIL


def test_whisper_cache(tmp_path):
    hub = tmp_path / ".cache" / "huggingface" / "hub" / "models--Systran--faster-whisper-small.en"
    hub.mkdir(parents=True)
    found = levels(doctor.check_whisper_cache({}, home=str(tmp_path)))
    assert found["whisper perintah"] == doctor.OK
    assert found["whisper obrolan"] == doctor.WARN


def test_rotate_log(tmp_path):
    log = tmp_path / "friday.log"
    log.write_text("x" * 50, encoding="utf-8")
    ears.rotate_log(str(log), limit=100)
    assert log.exists()
    ears.rotate_log(str(log), limit=10)
    assert not log.exists() and (tmp_path / "friday.log.1").read_text(encoding="utf-8") == "x" * 50
