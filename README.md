# Friday

**A private desktop companion for Windows 11.**

Friday brings voice interaction, local AI conversations, system controls, and everyday productivity tools into a lightweight desktop overlay. Speech recognition and conversations run on your own machine, with a C# and GDI+ interface backed by a Python voice pipeline.

## Features

- **Voice Commands (English):** Launch applications and folders, manage music, adjust volume and brightness, control Wi-Fi, navigate windows and tabs, capture screenshots, and check battery, weather, and system status.
- **Conversational Mode (Indonesian):** Have natural conversations with a locally hosted LLM through Ollama. Friday can interpret attached images, PDF, Word, and text documents, as well as retrieve relevant information from your personal `knowledge/` directory.
- **Music Integration:** Request specific songs in Indonesian using Spotify, or ask for music based on your current mood to discover matching YouTube mixes.
- **Desktop Overlay:** A collection of interactive visual elements, including translucent notifications for clipboard, file, and battery events; an album-art-inspired now-playing card; a floating orb; and a keyboard-accessible text input.
- **Study & Productivity:** Manage class schedules, assignments, personal notes, focus sessions, study and coding modes, and weekly activity statistics.
- **Automatic Recovery:** A background watchdog monitors the Python process and restarts it when it crashes, becomes unresponsive, fails to initialize, or encounters problems after the laptop resumes from sleep.

## Requirements

| Component        | Details                                                                                                                                                                     |
| ---------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Operating System | Windows 11, PowerShell 5.1. The overlay is compiled from `src/` during startup.                                                                                             |
| Python           | Python 3.10–3.12 recommended. Must be available through `PATH` as `python`. Check wheel compatibility for `vosk`, `ctranslate2`, and `winrt-*` before using newer versions. |
| Microphone       | Required for voice interaction.                                                                                                                                             |
| Ollama           | Required for conversational mode. [Download Ollama](https://ollama.com).                                                                                                    |
| RAM              | Approximately 1.5 GB for voice commands. Conversational mode with an 8B model requires another 5–6 GB. Friday issues a warning when available memory falls below 2 GB.      |
| Storage          | Several GB for Vosk, Whisper `small.en` and `small`, Supertonic, and Ollama models.                                                                                         |

**Recommended Ollama models:**

- `aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m` — optimized for Indonesian conversations.
- `gemma3:4b` — recommended for image understanding.

## Installation

Run the installer from the project directory:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

The installer handles the initial setup:

- Installs the required Python packages.
- Creates `config.json` using `config.example.json` as a template.
- Downloads the Vosk and Whisper speech recognition models.
- Creates a Windows Startup shortcut. Use `-NoStartup` to skip this step.

To enable conversational mode, download the recommended Ollama models:

```powershell
ollama pull aisingapore/Llama-SEA-LION-v3-8B-IT:q4_k_m
ollama pull gemma3:4b
```

The multilingual Whisper `small` model and Supertonic voice are downloaded automatically the first time conversational mode is used. Their downloads require approximately 500 MB and 400 MB respectively.

Run conversational mode once while connected to the internet to complete the initial downloads.

Once setup is complete, launch Friday by double-clicking `friday.vbs`. This starts the application without opening a console window.

Configuration can be managed through `friday-settings.vbs` or by editing `config.json` directly.

## Usage

Say **"Hey Friday"**, wait for the listening indicator, and speak your command.

Friday supports English voice commands and Indonesian conversations.

| Category      | Example Commands                                                                                |
| ------------- | ----------------------------------------------------------------------------------------------- |
| Music         | `next song`, `pause`, `what's playing`, `volume fifty`                                          |
| Windows       | `show windows`, `window four`, `close window`, `show desktop`                                   |
| Applications  | `open spotify`, `open semester five`, `open terminal`                                           |
| Academics     | `next class`, `classes tomorrow`, `add deadline friday`, `any deadlines`                        |
| System        | `pc status`, `brightness thirty`, `wifi off`, `sleep`, `health check`                           |
| Productivity  | `study mode`, `remember this`, `read my notes`, `good night`, `weekly stats`                    |
| Conversations | `let's talk`, then continue speaking in Indonesian. Say `udahan` or press `Ctrl+Alt+X` to exit. |

### Keyboard Shortcuts

| Shortcut         | Action                   |
| ---------------- | ------------------------ |
| `Ctrl+Alt+Space` | Activate push-to-talk    |
| `Ctrl+Alt+Enter` | Open the text input      |
| `Ctrl+Alt+B`     | Open the daily briefing  |
| `Ctrl+Alt+X`     | Exit conversational mode |
| `Ctrl+Alt+Q`     | Toggle Friday on or off  |

Commands that can affect system availability or connectivity, such as shutdown, restart, sleep, and Wi-Fi control, require confirmation before execution.

## Spotify Autoplay Extension

Friday can initiate music playback directly from conversational mode by opening a Spotify search URL containing the `?friday=1` parameter.

The optional extension in `spotify-autoplay/` automatically selects and plays the first search result.

To enable it:

1. Open `chrome://extensions` in the Chromium browser used for Spotify.
2. Enable Developer mode.
3. Select **Load unpacked**.
4. Choose the `spotify-autoplay/` directory.

Without the extension, Friday attempts to start playback by clicking the first result with mouse automation. This fallback is less reliable.

## Settings

Friday includes a native Windows settings application, accessible through `FridaySettings.exe`.

The interface follows the application's dark, translucent visual style and provides dedicated sections for:

- Identity and assistant behavior.
- Listening and voice recognition.
- Conversational mode.
- Music moods and preferences.
- Applications and folders.
- Keyboard shortcuts.
- Operating modes.
- Class schedules and display settings.
- Deadlines (`tugas.txt`) and personal notes (`catatan.txt`).
- System diagnostics.

### Configuration Safety

The settings application includes several safeguards:

- **Input validation:** Invalid shortcuts, time values, numbers, and regular expressions prevent saving. The application identifies the problematic field.
- **Atomic updates:** Changes are written to `config.json` atomically, with the previous configuration preserved as `config.json.bak`.
- **Unknown key preservation:** Configuration entries not managed by the settings application remain untouched.

The overlay loads its configuration during startup. After making changes, use **Save and restart Friday** or restart the application manually to apply them.

## Configuration

All application settings are stored in `config.json`, with `config.example.json` serving as the default template.

For a complete reference of available configuration keys, see [Configuration Guide](docs/CONFIGURATION.md).

Personal data is stored separately:

- `tugas.txt` — deadlines using the `YYYY-MM-DD | Description` format.
- `catatan.txt` — personal notes.

## Project Structure

| File / Directory             | Description                                                                                                                             |
| ---------------------------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| `ClipboardOverlay.ps1`       | Compiles the C# source and launches the desktop overlay.                                                                                |
| `src/`                       | C# overlay implementation, including rendering, voice signals, productivity tools, system monitoring, and watchdog.                     |
| `friday_ears.py`             | Wake-word detection, speech transcription, and command recognition.                                                                     |
| `FridaySettings.exe`         | Native Windows configuration application.                                                                                               |
| `settings/FridaySettings.cs` | Settings application source code. Rebuild using `build-settings.ps1`.                                                                   |
| `friday_doctor.py`           | Installation verification and configuration diagnostics.                                                                                |
| `friday_chat.py`             | Conversational engine, including Ollama integration, standby behavior, and memory extraction.                                           |
| `friday_memory.py`           | Conversation history (`memory/chat.json`) and local SQLite memory (`memory/friday.db`).                                                 |
| `friday_media.py`            | Spotify and YouTube integration, including media controls and volume checks.                                                            |
| `friday_files.py`            | Document processing, note retrieval, configuration utilities, and RAM monitoring.                                                       |
| `coba.py`, `pancingan.py`    | Terminal-based dataset collection for model fine-tuning (`memory/dataset.jsonl`), organized into balanced topic categories.             |
| `uji_model.py`               | Multi-scenario benchmarking for comparing Ollama models.                                                                                |
| `spotify-autoplay/`          | Chromium extension for automatic Spotify playback.                                                                                      |
| `knowledge/`                 | Personal knowledge base. `friday.md` defines the assistant persona, while other Markdown and text files provide searchable information. |
| `tests/`                     | Automated pytest suite.                                                                                                                 |

For a deeper explanation of the components and their interactions, see [Architecture Overview](docs/ARCHITECTURE.md).

## Development

Install the development dependencies:

```powershell
python -m pip install -r requirements-dev.txt
```

Run the automated tests:

```powershell
python -m pytest
```

When troubleshooting, start with:

```powershell
python friday_doctor.py
```

The diagnostic utility checks installed packages, configuration, microphone availability, Ollama connectivity, and model availability without loading the models into memory.

### Testing Coverage

- `tests/test_commands.py` — English voice command recognition and matching.
- `tests/test_talk.py` — Conversational mode utilities, media intents, and attachment handling.

The C# overlay currently has no automated test coverage. Its behavior can be checked by running `ClipboardOverlay.ps1`.

Additional manual testing:

```powershell
# Test a music request without using the microphone
python friday_media.py "putar lagu takkan terganti"

# Test the microphone and speech recognition pipeline
python friday_ears.py --test
```

## Troubleshooting

| Issue                                             | Suggested Action                                                                                                                                                          |
| ------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Friday never announces that it is ready           | Inspect `friday.log`. Run `python friday_ears.py --setup` to download the required models. The watchdog restarts processes that fail to become ready within four minutes. |
| "Aku nggak bisa menghubungi modelnya"             | Check whether Ollama is running and the selected model is installed using `ollama list`.                                                                                  |
| Wake word activates too frequently                | Set `"verify_wake": true` in `config.json` to reduce false activations at the cost of additional processing.                                                              |
| Wake word is difficult to detect                  | Set `"verify_wake": false` or choose a name that Vosk can recognize more reliably. Check the log for recognition warnings.                                                |
| Spotify opens a search but does not play anything | Verify that the `spotify-autoplay` extension is installed and enabled.                                                                                                    |
| Wi-Fi or media controls are unavailable           | Run `health check` to identify missing `winrt-*` dependencies.                                                                                                            |

## Privacy

Friday is designed to keep its core processing on your own machine.

Speech recognition, conversational inference, and voice synthesis through Supertonic run locally. However, certain features require external services.

**Information sent outside your laptop:**

- Reply text is sent to Microsoft's speech service when `local_voice` is disabled and `edge-tts` is used.
- Location coordinates are sent to Open-Meteo when requesting weather information.
- Search requests are sent to Spotify and YouTube when using music discovery and playback features.
- Model and dependency downloads require connections to their respective providers, including Hugging Face, Vosk, and Ollama.

### Conversation Logs

By default, `friday.log` records timestamped diagnostics and plain-text transcripts of conversational sessions.

To prevent conversation text from being written to the log, set:

```json
"log_chat": false
```

The log is excluded from Git, automatically rotated into `friday.log.1` after exceeding 1 MB, and can be safely deleted whenever needed.
