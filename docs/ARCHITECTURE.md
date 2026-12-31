# Architecture

Friday is two processes. `ClipboardOverlay.ps1` compiles every file in `src/` into one C#
class (`ClipboardOverlay`) and runs it. The overlay starts `friday_ears.py` as a child
process and keeps it alive.

```
 microphone --> friday_ears.py --named events + files--> ClipboardOverlay (C#)
                  |  Vosk: wake word                       draws toasts, orb, chat window
                  |  Whisper: command text                 runs commands, speaks replies
                  |  match(): text -> command string       watchdog restarts the child
                  `-- friday_chat.py (talk mode) --> Ollama (local HTTP, port 11434)
                          `-- friday_media.py (Spotify, YouTube)  friday_files.py (attachments, notes)
```

## Command flow

1. Vosk listens for the assistant name with a tiny grammar (name, "hey name", unknown).
2. On a hit, the overlay is told to show "Listening". The recording stops after silence.
3. Whisper `small.en` transcribes. `match()` in `friday_ears.py` turns the text into a command
   string such as `volume:50`, `open:spotify` or `next song`. Rules are ordered, most
   specific first. Sentences over 12 words are treated as chatter and ignored.
4. `prepare()` runs commands that need Python (Wi-Fi, health, now playing). The command goes
   to the overlay.
5. The overlay executes it and may answer with `say:<text>`.

## Python and overlay messages

| Direction | Mechanism |
|---|---|
| Python to overlay | `friday_cmd.txt` written to a temp file and renamed, then the `Friday_Command` event is set |
| Overlay to Python | Named events `Friday_Listen`, `Friday_PTT`, `Friday_Busy`, `Friday_Thinking`, plus `friday_type.txt` and `friday_files.txt` from the type box |
| Stop talk mode | `friday_stop.flag` |
| Liveness | `friday_alive` is touched every 5 seconds. The overlay restarts Python when it is older than 90 seconds, when the process exits, when it is not ready 4 minutes after launch, or after the laptop resumes from sleep |

Python exits when the overlay process (`--parent <pid>`) ends.

## Talk mode

`friday_chat.chat()` runs inside the Python process after the overlay raises
`friday_chat.flag`.

1. Start Ollama if needed and load the model (`keep_alive` 5 minutes). Release it on exit.
2. Loop: record speech, transcribe with multilingual Whisper `small`, then:
   - exit and minimize phrases are handled first (`EXIT`, `MINIMIZE`);
   - without attachments, `friday_media.act()` gets the first chance. It returns
     `(started, reply)` for music requests, so the model never claims to have played anything;
   - otherwise the text, attachment contents and the three best matching notes go to
     `/api/chat`. Images switch the turn to the vision model.
3. After 3 minutes of silence, or when music starts playing, Friday goes to standby and wakes
   on the name, Ctrl+Alt+Space or typed input.

History keeps the last 40 messages. Only the last 12 are sent. Attachment text is sent for the
turn it arrives and then replaced in history by a short marker.

## Music

`friday_media.intent()` classifies an utterance as `open`, `open_youtube`, `spotify`,
`youtube` or `ask`. Spotify songs open a search URL with `?friday=1`. The browser extension
presses play, and `wait_for()` confirms through Windows media sessions (WinRT) that a matching
track plays. If not, `double_click_first_row()` clicks the first result as a last resort.
YouTube requests scrape the search page for the first video ID and fall back to the search
page.

## Knowledge

`knowledge/friday.md` is the persona prompt. Other `.md` and `.txt` files are split into
paragraphs and ranked by IDF-weighted word overlap with the question. Unreadable files are
skipped.

## Tests

`pytest` covers `match()`, date parsing, media intents, attachment reading, retrieval and
chat helpers. Everything that needs a microphone, Ollama, WinRT or a window is out of scope
for the suite.
