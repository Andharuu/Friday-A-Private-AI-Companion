# Configuration

Most settings can be changed in the settings window (`friday-settings.vbs`). This page
documents the underlying `config.json` keys.

Friday reads `config.json` in the project folder. `install.ps1` creates it from
`config.example.json`. The file is git-ignored. Missing keys fall back to the defaults below.
Restart Friday after editing.

## Identity and voice

| Key | Default | Description |
|---|---|---|
| `assistant_name` | `Friday` | Wake word and name. Must exist in the Vosk dictionary |
| `user_name` | `kamu` (talk mode) | How Friday addresses you |
| `voice` | `en-GB-SoniaNeural` | edge-tts voice for spoken replies |
| `local_voice` | `F1` | Supertonic voice for talk mode. `off` uses edge-tts instead |
| `latitude`, `longitude` | | Sent to Open-Meteo for weather |

## Listening

| Key | Default | Description |
|---|---|---|
| `wake_word` | `true` | `false` means push to talk only (Ctrl+Alt+Space) |
| `follow_up` | `false` | After a repeatable command (next song, volume), keep listening for up to 3 more |
| `verify_wake` | `false` | Re-check the wake word with Whisper. Fewer false triggers, harder to call. `strict_wake` is the older name and is used only when `verify_wake` is absent |
| `whisper_model` | `small.en` | Command model. Use `base.en` if it feels slow |

## Talk mode

| Key | Default | Description |
|---|---|---|
| `chat_model` | `llama3:8b` (code fallback); `aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m` in `config.example.json` | Ollama model for conversation |
| `auto_memory` | `true` | Take notes about you from chat, stored locally in `memory/` |
| `log_chat` | `true` | Write talk-mode transcripts to `friday.log`. `false` logs only character counts |
| `chat_keep_alive` | `5m` | How long Ollama keeps the chat model in memory after a turn (e.g. `2m`, `5m`) |
| `vision_model` | `gemma3:4b` | Ollama model used on turns with an image |
| `chat_language` | `id` | Whisper and Supertonic language |
| `chat_whisper_model` | `small` | Multilingual Whisper model, downloaded on first use |
| `volume_loud` | `70` | Friday warns when master volume is above this percent |
| `volume_soft` | `15` | Friday warns when master volume is below this percent |
| `moods` | built in | Map of regex to YouTube search. Entries override or extend the built-in moods. Invalid regexes are skipped and logged |

Example:

```json
"moods": { "bosan|jenuh": "lagu seru untuk menghilangkan bosan" }
```

## Apps, folders, hotkeys

```json
"apps": { "spotify": { "path": "https://open.spotify.com", "args": "" } }
```

`path` can be an executable, a URL, or a command on `PATH`. For a Spotify web app installed
from Brave or Chrome, set `path` to the browser `.exe` and `args` to `--app-id=<id>`. Friday
then launches song searches inside that window.

`folders` maps spoken names to paths. `{n}` in a path is replaced by a number ("open
semester five" uses `Semester {n}`). `hotkeys` maps key combinations to actions such as
`folder:college`.

## Study

`modes` define what "study mode" or "coding mode" opens (`open` list of `open:<app>` and
`folder:<name>` actions) and the focus timer length in minutes. `schedule` lists classes per
weekday with `time` (24-hour `HH:MM`), `name` and `room`. `start_coding` lists apps opened by
coding mode.

## Display

| Key | Values | Description |
|---|---|---|
| `orb` | `auto`, `always`, `false` | Floating orb visibility |
| `clipboard_toasts` | `"false"` | Turn off clipboard toasts |
| `alerts` | `"true"` | Proactive offers (low battery, upcoming class, break) |
| `project_folder` | path | Folder opened by coding mode |

## Overlay behavior (read by the C# code)

Defaults are taken from the `Setting(...)` and `Number(...)` calls in `src/`.

| Key | Default | Description |
|---|---|---|
| `proactive` | `true` | Friday may offer help on its own (break, class, deadline) |
| `proactive_gap` | `20` | Minimum minutes between offers |
| `snooze_minutes` | `30` | How long an offer stays quiet after "later" |
| `break_after` | `120` | Minutes of activity before a break offer |
| `quiet_from`, `quiet_to` | `22`, `7` | Hours (24-hour) when offers are muted |
| `orb_position` | `right` | `left` or `right` |
| `talk_close` | `true` | Close open apps when talk mode starts, after asking |
| `talk_keep` | empty | Comma-separated apps that stay open when `talk_close` is on |
| `type_key` | empty | Extra key for the type box |
| `task_view_offset` | `0` | Offset for the "window N" command |
| `chat_voice` | `id-ID-GadisNeural` | edge-tts voice for talk mode when `local_voice` is `off` |

## Checking your config

```powershell
python friday_doctor.py
```

The doctor reports unknown keys, wrong types, invalid `moods` patterns, missing packages, the
microphone, Ollama and models, and downloaded Whisper models. It exits with code 1 only on
failures, not warnings.

## Files Friday creates

| File | Purpose |
|---|---|
| `friday.log`, `friday.log.1` | Timestamped log (`YYYY-MM-DD HH:MM:SS`). Rotated to `.1` above 1 MB at startup |
| `friday_alive` | Heartbeat read by the watchdog |
| `friday_cmd.txt`, `friday_type.txt`, `friday_files.txt`, `*.flag` | Short-lived messages between Python and the overlay |
| `friday_stats.csv` | Weekly stats |
| `friday_art.bin` | Album art for the now-playing card |
| `tugas.txt`, `catatan.txt` | Deadlines and notes |

All of them are git-ignored.
