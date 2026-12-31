"""Command matching tests. Run with `pytest` or `python tests/test_commands.py`."""
import os
import sys
from datetime import date

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import friday_ears as f

# Do not depend on the user's config.json
f.APPS = ["spotify", "code"]
f.MODES = ["study", "coding"]
f.FOLDERS = ["college", "khs", "drive d"]

CASES = {
    "Next music.": "next song", "Stop": "pause music", "Volume fifty": "volume:50",
    "Volume up": "volume up", "Open Spotify": "open:spotify", "Open VS Code": "open:code",
    "Open semester five": "folder:semester:5", "Open K H S": "folder:khs",
    "Window four": "window:4", "Close this app": "close window", "Next tab": "next tab",
    "PC status": "system", "What's the temperature?": "weather", "Wi-Fi off": "wifi:off",
    "Open command prompt": "shell:cmd", "Study mode": "mode:study", "Next class": "next class",
    "Shut up": "be quiet", "Shut down": "shutdown", "Yes": "confirm", "No": "cancel",
    "Later.": "later", "No, thanks.": "cancel", "Not now": "later",
    "Health check": "health", "Remember this": "remember", "Read my notes": "notes",
    "Remind me in ten minutes": "remind 10", "Lock the computer": "lock the computer",
    "the clock is wrong": None,
    "Let me type": "type box", "Open keyboard": "type box",
    "Let's talk": "lets talk", "Friday, can you skip this song please": "next song",
    "Play some music": "play music", "Turn off the laptop": "shutdown",
    "we should play football next week": None, "you can stop by later": None,
    "what are the next steps": None,
}

WAKE = [("Hey Friday", True), ("Friday.", True), ("see you on Friday", False), ("it is free day", False)]
DATES = [("tomorrow", "2026-12-29"), ("friday", "2027-01-01"), ("december 30", "2026-12-30")]


def test_commands():
    failed = {t: f.match(t) for t, want in CASES.items() if f.match(t) != want}
    assert not failed, failed


def test_wake_name():
    for text, want in WAKE:
        assert f.said_name(text) == want, text


def test_parse_date():
    monday = date(2026, 12, 28)
    for text, want in DATES:
        assert f.parse_date(text, monday) == want, text


def test_verify_wake_respects_config_key():
    # verify_wake: false must not be overridden by the strict_wake default
    assert f.VERIFY_WAKE == f.CONFIG.get("verify_wake", f.CONFIG.get("strict_wake", False))


if __name__ == "__main__":
    failures = 0
    for name, test in list(globals().items()):
        if name.startswith("test_") and callable(test):
            try:
                test()
            except AssertionError as error:
                failures += 1
                print("FAIL %s: %s" % (name, error))
    print("failed: %d" % failures if failures else "all passed")
    sys.exit(1 if failures else 0)
