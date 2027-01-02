# Friday

_A little closer to the way a desktop companion should feel._

Friday is a locally operated voice assistant and desktop companion built for Windows 11. It combines conversational AI, voice-driven system interaction, music control, and personal productivity in a single desktop experience.

Its interface is built with C# and GDI+, while Python handles speech recognition, conversational processing, and integrations. The core experience is designed to work directly on your machine, without relying on cloud-based AI services for everyday conversations.

## What Friday Can Do

### Voice & Interaction

- **Desktop Control:** Launch applications, access folders, manage windows and browser tabs, adjust volume and brightness, control Wi-Fi, and perform common system operations through English voice commands.
- **Natural Conversations:** Switch to Indonesian conversational mode and interact with a locally running language model through Ollama.
- **Document Awareness:** Provide images, PDF, Word, and text files as conversational context. Friday can also retrieve information from your personal `knowledge/` collection.

### Media & Entertainment

- **Spotify Integration:** Request individual songs directly through conversational mode.
- **Mood-Based Discovery:** Describe how you feel and let Friday find a suitable YouTube music mix.
- **Now Playing:** Display current playback information in a floating card whose visual colors adapt to the album artwork.

### Desktop Experience

- **Notification Overlay:** Receive translucent notifications for clipboard changes, file activity, and battery events.
- **Floating Interface:** Interact with a desktop orb, notification cards, and a text input for situations where speaking is inconvenient.
- **Visual Feedback:** Keep track of system events and assistant activity without opening a separate application window.

### Study & Productivity

- Keep class schedules and academic deadlines in one place.
- Access personal notes and saved information.
- Use focus timers and dedicated study or coding modes.
- Review weekly productivity statistics.

### Reliability

A dedicated watchdog supervises the Python voice process. It detects crashes, hangs, initialization failures, and problems following system sleep, then attempts to restore the process automatically.

## System Requirements

| Component  | Specification                                                                                                                                                              |
| ---------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| OS         | Windows 11 with PowerShell 5.1                                                                                                                                             |
| Python     | Python 3.10–3.12 recommended; must be accessible as `python` through `PATH`. Verify wheel availability for `vosk`, `ctranslate2`, and `winrt-*` when using newer releases. |
| Microphone | Required for voice interaction.                                                                                                                                            |
| Ollama     | Required for conversational mode. [ollama.com](https://ollama.com)                                                                                                         |
| Memory     | Around 1.5 GB for voice commands. An 8B conversational model requires an additional 5–6 GB. A warning appears when free RAM drops below 2 GB.                              |
| Storage    | Several GB for speech recognition, voice synthesis, and language models.                                                                                                   |

### Suggested Language Models

| Model                                        | Primary Use                    |
| -------------------------------------------- | ------------------------------ |
| `aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m` | Indonesian conversational mode |
| `gemma3:4b`                                  | Image understanding            |

## Getting Started

### 1. Install Friday

From the project directory, execute:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

The installation script prepares the environment by installing Python dependencies, generating `config.json` from the example configuration, downloading Vosk and Whisper models, and optionally registering Friday in Windows Startup.

To install without creating a Startup shortcut:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -NoStartup
```

### 2. Prepare Ollama

Install the models required for conversational mode:

```powershell
ollama pull aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m
ollama pull gemma3:4b
```

### 3. Complete First-Run Downloads

On its first conversational session, Friday downloads the multilingual Whisper `small` model and Supertonic voice assets.

| Asset           | Approximate Size |
| --------------- | ---------------: |
| Whisper `small` |           500 MB |
| Supertonic      |           400 MB |

An internet connection is required for these initial downloads. Start conversational mode at least once while online.

### 4. Launch

Double-click `friday.vbs` to start Friday without displaying a terminal window.

For configuration, use `friday-settings.vbs` or modify `config.json` directly.

## Everyday Interaction

Friday operates through two interaction modes.

**Voice commands** use English and are activated through the wake phrase:

> Hey Friday

Wait until the listening indicator appears before speaking.

**Conversational mode** uses Indonesian and allows more flexible, context-aware interaction. Say `let's talk` to enter, then `udahan` or press `Ctrl+Alt+X` to return.

### Command Reference

| Area         | Examples                                                                     |
| ------------ | ---------------------------------------------------------------------------- |
| Music        | `next song`, `pause`, `what's playing`, `volume fifty`                       |
| Desktop      | `show windows`, `window four`, `close window`, `show desktop`                |
| Applications | `open spotify`, `open semester five`, `open terminal`                        |
| Academics    | `next class`, `classes tomorrow`, `add deadline friday`, `any deadlines`     |
| System       | `pc status`, `brightness thirty`, `wifi off`, `sleep`, `health check`        |
| Productivity | `study mode`, `remember this`, `read my notes`, `good night`, `weekly stats` |
| Conversation | `let's talk`                                                                 |

### Keyboard Controls

| Shortcut         | Function                  |
| ---------------- | ------------------------- |
| `Ctrl+Alt+Space` | Push-to-talk              |
| `Ctrl+Alt+Enter` | Open text input           |
| `Ctrl+Alt+B`     | Daily briefing            |
| `Ctrl+Alt+X`     | Leave conversational mode |
| `Ctrl+Alt+Q`     | Enable or disable Friday  |

Operations involving potentially disruptive system changes, including shutdown, restart, sleep, and Wi-Fi control, require explicit confirmation.

## Music Playback

Friday's Spotify integration can open search results directly from a conversational request.

For automatic playback, an optional Chromium extension is provided in `spotify-autoplay/`. It detects Spotify search URLs containing the `?friday=1` parameter and automatically starts the first result.

To install:

1. Navigate to `chrome://extensions`.
2. Enable Developer mode.
3. Click **Load unpacked**.
4. Select the `spotify-autoplay/` folder.

If the extension is unavailable, Friday uses mouse automation to select the first search result instead. This alternative may be less consistent.

## Personalization & Settings

Friday comes with a native Windows configuration application: `FridaySettings.exe`.

Rather than requiring manual edits for every preference, the application provides a graphical interface for managing the assistant.

Available settings include:

- Assistant identity and behavior.
- Microphone and listening preferences.
- Conversational mode.
- Music moods.
- Application and folder shortcuts.
- Keyboard bindings.
- Operating modes.
- Class schedules.
- Display preferences.
- Academic deadlines and personal notes.
- System diagnostics.

### Safe Configuration Updates

The settings application validates user input before applying changes.

- Invalid hotkeys, time formats, numerical values, and regular expressions prevent the save operation and identify the affected field.
- Configuration changes are written atomically to avoid partially written files.
- A backup of the previous configuration is maintained as `config.json.bak`.
- Unrecognized configuration keys are preserved rather than discarded.

Changes take effect after Friday restarts. Use **Save and restart Friday** or restart the application manually.

## Configuration Files

The primary configuration is stored in `config.json`, generated from `config.example.json`.

For a detailed explanation of every available setting, refer to [docs/CONFIGURATION.md](docs/CONFIGURATION.md).

Friday also maintains separate files for personal information:

| File          | Purpose                                      |
| ------------- | -------------------------------------------- | ------------ |
| `tugas.txt`   | Academic deadlines, formatted as `YYYY-MM-DD | Description` |
| `catatan.txt` | Personal notes                               |

## Under the Hood

Friday is divided into several components, each responsible for a specific part of the experience.

| Component                    | Responsibility                                                                                     |
| ---------------------------- | -------------------------------------------------------------------------------------------------- |
| `ClipboardOverlay.ps1`       | Compiles and launches the C# overlay.                                                              |
| `src/`                       | Overlay rendering, voice signals, study utilities, system monitoring, and watchdog implementation. |
| `friday_ears.py`             | Wake-word detection, speech transcription, and command processing.                                 |
| `FridaySettings.exe`         | Native Windows settings interface.                                                                 |
| `settings/FridaySettings.cs` | Settings application source, rebuilt through `build-settings.ps1`.                                 |
| `friday_doctor.py`           | Environment checks and diagnostic reporting.                                                       |
| `friday_chat.py`             | Conversational processing, Ollama communication, standby handling, and memory extraction.          |
| `friday_memory.py`           | Conversation history in `memory/chat.json` and persistent SQLite storage in `memory/friday.db`.    |
| `friday_media.py`            | Music discovery, Spotify and YouTube actions, and volume checks.                                   |
| `friday_files.py`            | Attachment processing, note retrieval, configuration utilities, and memory monitoring.             |
| `coba.py`, `pancingan.py`    | Dataset collection for fine-tuning experiments, stored in `memory/dataset.jsonl`.                  |
| `uji_model.py`               | Multi-scenario evaluation of Ollama models.                                                        |
| `spotify-autoplay/`          | Browser extension for Spotify playback automation.                                                 |
| `knowledge/`                 | Personal knowledge repository, including the `friday.md` assistant persona.                        |
| `tests/`                     | Automated test suite.                                                                              |

More information about the internal design and communication between components is available in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Development & Testing

Install the development requirements:

```powershell
python -m pip install -r requirements-dev.txt
```

Execute the test suite:

```powershell
python -m pytest
```

For initial diagnostics, run:

```powershell
python friday_doctor.py
```

The diagnostic tool checks dependencies, configuration integrity, microphone availability, Ollama connectivity, and installed models without loading the models themselves.

### Current Test Coverage

| Test File                | Coverage                                                         |
| ------------------------ | ---------------------------------------------------------------- |
| `tests/test_commands.py` | English command matching                                         |
| `tests/test_talk.py`     | Conversational helpers, media intents, and attachment processing |

The C# overlay does not currently have automated tests. Its behavior can be inspected by launching `ClipboardOverlay.ps1`.

Individual components can also be tested manually:

```powershell
# Test Spotify and music handling
python friday_media.py "putar lagu takkan terganti"

# Test microphone input and speech recognition
python friday_ears.py --test
```

## Troubleshooting

| Problem                                    | What to Check                                                                                                                                 |
| ------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------- |
| Friday does not reach the ready state      | Inspect `friday.log` and run `python friday_ears.py --setup`. The watchdog restarts processes that remain unready for more than four minutes. |
| Cannot connect to the conversational model | Make sure Ollama is running and the selected model exists. Check with `ollama list`.                                                          |
| Wake word triggers unexpectedly            | Enable `"verify_wake": true` to add verification and reduce false activations.                                                                |
| Wake word is rarely detected               | Disable verification with `"verify_wake": false`, or choose a name more easily recognized by Vosk.                                            |
| Spotify search opens without playback      | Check that the `spotify-autoplay/` extension is installed and active.                                                                         |
| Wi-Fi or media functions are missing       | Run `health check` to identify missing `winrt-*` packages.                                                                                    |

## Privacy & Local Processing

Friday keeps its primary AI pipeline on the local machine.

Speech recognition, conversational inference, and Supertonic voice synthesis operate locally. No external AI inference service is required for the standard conversational workflow.

Some optional features still communicate with external services.

### External Connections

| Service                        | Data or Activity                                                  |
| ------------------------------ | ----------------------------------------------------------------- |
| Microsoft Speech               | Reply text when `local_voice` is disabled and `edge-tts` is used. |
| Open-Meteo                     | Location coordinates for weather requests.                        |
| Spotify                        | Music search requests and playback navigation.                    |
| YouTube                        | Music and mood-based discovery requests.                          |
| Hugging Face, Vosk, and Ollama | Initial model and dependency downloads.                           |

### Local Conversation History

Friday records timestamped diagnostics and, by default, plain-text conversational transcripts in `friday.log`.

To disable transcript logging, update `config.json`:

```json
"log_chat": false
```

The log file is excluded from Git and automatically rotated to `friday.log.1` when it exceeds 1 MB. It can also be deleted manually at any time.
