"""Static and binary checks for native Friday Settings."""
import os
import struct

ROOT = os.path.join(os.path.dirname(__file__), "..")
SRC = os.path.join(ROOT, "settings", "FridaySettings.cs")
EXE = os.path.join(ROOT, "FridaySettings.exe")


def test_native_settings_source_has_required_pages():
    text = open(SRC, encoding="utf-8").read()
    for page in ("General", "Listening", "Conversation", "Appearance", "Behavior",
                 "Apps & folders", "Schedule", "Data", "Diagnostics", "Advanced"):
        assert 'AddPage("%s"' % page in text


def test_native_settings_preserves_backup_and_atomic_write():
    text = open(SRC, encoding="utf-8").read()
    assert 'Path + ".tmp"' in text
    assert 'Path + ".bak"' in text
    assert "File.Replace(temp, Path" in text


def test_native_settings_binary_is_windows_gui_executable():
    assert os.path.getsize(EXE) > 20_000
    data = open(EXE, "rb").read(512)
    assert data[:2] == b"MZ"
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    assert data[pe:pe + 4] == b"PE\0\0"
    optional = pe + 24
    subsystem = struct.unpack_from("<H", data, optional + 68)[0]
    assert subsystem == 2  # IMAGE_SUBSYSTEM_WINDOWS_GUI: no console window
