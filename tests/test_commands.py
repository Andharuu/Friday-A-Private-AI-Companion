import os
import sys
from datetime import date

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
import friday_ears as f

# Jangan bergantung pada config.json milik pemakai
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
    "Shut up": "be quiet", "Shut down": "shutdown", "Yes": "confirm", "No": "cancel", "Later.": "later", "No, thanks.": "cancel",
    "Not now": "later",
    "Health check": "health", "Remember this": "remember", "Read my notes": "notes",
    "Remind me in ten minutes": "remind 10", "Lock the computer": "lock the computer",
    "the clock is wrong": None,
    "Let me type": "type box", "Open keyboard": "type box",
    "Let's talk": "lets talk", "Friday, can you skip this song please": "next song",
    "Play some music": "play music", "Turn off the laptop": "shutdown",
    "we should play football next week": None, "you can stop by later": None,
    "what are the next steps": None,
}

for text, want in [("Hey Friday", True), ("Friday.", True), ("see you on Friday", False), ("it is free day", False)]:
    assert f.said_name(text) == want, text

failed = {t: f.match(t) for t, want in CASES.items() if f.match(t) != want}
monday = date(2026, 12, 28)
for text, want in [("tomorrow", "2026-12-29"), ("friday", "2027-01-01"), ("december 30", "2026-12-30")]:
    if f.parse_date(text, monday) != want:
        failed[text] = f.parse_date(text, monday)

print("%d kasus, gagal: %s" % (len(CASES) + 3, failed or "tidak ada"))
sys.exit(1 if failed else 0)
