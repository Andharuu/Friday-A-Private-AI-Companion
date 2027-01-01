# Friday

A private voice assistant and notification overlay for Windows 11. Speech recognition and
conversation run on your laptop. The overlay is drawn with C# and GDI+, and the voice
pipeline is written in Python.

## Features

- **Voice commands** (English): open apps and folders, control music, volume, brightness,
  Wi-Fi, windows and tabs, take screenshots, check battery, weather and PC status.
- **Talk mode** (Indonesian): free conversation with a local LLM through Ollama. It can read
  attached images, PDF, Word and text files, and answers from your notes in `knowledge/`.
- **Music requests in talk mode**: "putar lagu ..." plays a song on Spotify, and mood
  requests ("lagi sedih") open a matching YouTube mix.
- **Overlay**: glass toasts for clipboard, file and battery events, a now-playing card that
  takes its color from the album art, a floating orb, and a type box as a keyboard fallback.
- **Study tools**: class schedule, deadlines, notes, focus timer, study and coding modes,
  weekly stats.
- **Self-healing**: a watchdog restarts the Python process if it dies, hangs, never becomes
  ready, or the laptop wakes from sleep.

## Requirements

| Item | Notes |
|---|---|
| Windows 11, PowerShell 5.1 | The overlay is compiled from `src/` at startup |
| Python 3.10 to 3.12 recommended | Must be on `PATH` as `python`. Check that wheels exist for `vosk`, `ctranslate2` and `winrt-*` before using a newer version |
| Microphone | |
| [Ollama](https://ollama.com) | Talk mode only. Recommended chat model: `aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m` (trained for Indonesian); `gemma3:4b` for images |
| RAM | Roughly 1.5 GB for voice commands. Talk mode with an 8B model needs about 5-6 GB more; Friday warns when free RAM drops below 2 GB |
| Disk | Several GB for models (Vosk, Whisper `small.en` and `small`, Supertonic, Ollama) |

## Install

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

The script installs the Python packages, creates `config.json` from `config.example.json`,
downloads the Vosk and Whisper models, and adds a Startup shortcut (`-NoStartup` skips it).

For talk mode, also run (and make sure `chat_model` in `config.json` matches):

```powershell
ollama pull aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m
ollama pull gemma3:4b
```

The multilingual Whisper `small` model and the Supertonic voice download on first use of
talk mode (about 500 MB and 400 MB). Run talk mode once while online.

Then double-click `friday.vbs` to start without a console window. Change settings with
`friday-settings.vbs` (see below) or by editing `config.json`.

## Usage

Say **"Hey Friday"**, wait for "Listening...", then speak the command. Voice commands are
matched in English. Talk mode speaks Indonesian.

| Group | Examples |
|---|---|
| Music | next song, pause, what's playing, volume fifty |
| Windows | show windows, window four, close window, show desktop |
| Open | open spotify, open semester five, open terminal |
| School | next class, classes tomorrow, add deadline friday, any deadlines |
| System | pc status, brightness thirty, wifi off, sleep, health check |
| Other | study mode, remember this, read my notes, good night, weekly stats |
| Talk mode | let's talk, then speak Indonesian. Say "udahan" or press Ctrl+Alt+X to leave |

Shortcuts:

| Keys | Action |
|---|---|
| Ctrl+Alt+Space | Push to talk |
| Ctrl+Alt+Enter | Open the type box |
| Ctrl+Alt+B | Briefing |
| Ctrl+Alt+X | Leave talk mode |
| Ctrl+Alt+Q | Turn Friday off or on |

Dangerous commands (shutdown, restart, sleep, Wi-Fi) ask for confirmation first.

## Spotify autoplay extension

Talk mode plays songs by opening a Spotify search URL with `?friday=1`. The extension in
`spotify-autoplay/` presses play on the first result. Load it as an unpacked extension in the
Chromium browser that hosts Spotify (`chrome://extensions`, Developer mode, Load unpacked).
Without it, Friday falls back to clicking the first row with the mouse, which is less reliable.

## Settings window

Double-click `FridaySettings.exe`. It is a native Windows app with Friday's dark glass visual style. Tabs cover identity,
listening, talk mode, music moods, apps, folders, hotkeys, modes, class schedule, display,
deadlines (`tugas.txt`), notes (`catatan.txt`) and a diagnostics check.

- Values are validated before saving. A bad hotkey, time, number or regex blocks the save and
  names the field.
- Saving writes `config.json` atomically and keeps the previous version as `config.json.bak`.
  Keys the window does not know about are left untouched.
- The overlay reads `config.json` only at startup. Use **Save and restart Friday**, or restart
  it yourself.

## Configuration

All settings live in `config.json` (template: `config.example.json`). See
[docs/CONFIGURATION.md](docs/CONFIGURATION.md) for every key.

Deadlines are stored in `tugas.txt` as `2026-12-30 | Report`. Notes go to `catatan.txt`.

## Project layout

| Path | Purpose |
|---|---|
| `ClipboardOverlay.ps1` | Compiles `src/` and starts the overlay |
| `src/` | C# overlay: drawing, voice signals, study tools, system monitor, watchdog |
| `friday_ears.py` | Wake word, transcription, command matching |
| `FridaySettings.exe` | Native Windows settings app |
| `settings/FridaySettings.cs` | Settings app source; rebuild with `build-settings.ps1` |
| `friday_doctor.py` | Installation and config diagnostics |
| `friday_chat.py` | Talk mode loop with Ollama, standby, memory extraction |
| `friday_memory.py` | Conversation history (`memory/chat.json`) and local SQLite memory (`memory/friday.db`) |
| `friday_media.py` | Spotify and YouTube actions, volume check |
| `friday_files.py` | Attachment reading, note retrieval, config and RAM helpers |
| `coba.py`, `pancingan.py` | Terminal chat for collecting fine-tuning datasets (`memory/dataset.jsonl`) across balanced topic categories |
| `uji_model.py` | Multi-scenario benchmark to compare Ollama models |
| `spotify-autoplay/` | Browser extension that presses play |
| `knowledge/` | `friday.md` is the persona. Other `.md` and `.txt` files are searched for answers |
| `tests/` | pytest suite |

How the pieces talk to each other: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Development

```powershell
python -m pip install -r requirements-dev.txt
python -m pytest
```

Run `python friday_doctor.py` first when something does not work. It checks packages, config,
microphone, Ollama and models without loading them.

`tests/test_commands.py` covers English command matching. `tests/test_talk.py` covers talk
mode helpers, media intents and attachments. The C# code has no tests. Check it by running
`ClipboardOverlay.ps1`.

To test a music request without audio: `python friday_media.py "putar lagu takkan terganti"`.
To test the microphone pipeline in a terminal: `python friday_ears.py --test`.

## Troubleshooting

| Symptom | Check |
|---|---|
| Friday never says "ready" | Read `friday.log`. Run `python friday_ears.py --setup` to download models. The watchdog restarts a process that is not ready after 4 minutes |
| "Aku nggak bisa menghubungi modelnya" | Ollama is not running or the model is missing. Run `ollama list` |
| Wake word triggers too often | Set `"verify_wake": true` (slower, fewer false triggers) |
| Wake word is hard to trigger | Set `"verify_wake": false`, or pick a name Vosk knows. The log warns when it does not |
| Song search opens but nothing plays | Install the `spotify-autoplay` extension |
| Missing Wi-Fi or media features | Say "health check". It lists missing `winrt-*` packages |

## Privacy

Speech recognition, the chat model and the voice (Supertonic) run locally. Data that leaves
the laptop:

- Reply text sent to Microsoft's speech service when `local_voice` is `off` (`edge-tts`).
- Your coordinates sent to Open-Meteo for weather.
- Search requests to YouTube and Spotify when you ask for music.
- Model downloads (Hugging Face, Vosk, Ollama) on first use.

`friday.log` stores timestamped diagnostics and, by default, a plain-text transcript of talk
mode. Set `"log_chat": false` in `config.json` to redact conversation text from the log. It is
excluded from git, rotated to `friday.log.1` once it passes 1 MB, and safe to delete anytime.
