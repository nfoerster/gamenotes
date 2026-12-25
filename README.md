# GameNotes

Record playtest feedback without leaving your game. Say **“Feedback”** to capture the active window and start recording. Describe what happened, say **“Stop”**, then pause. GameNotes saves a screenshot, audio and a transcript in a Markdown log.

## Downloads

| Platform | Package | Setup |
| --- | --- | --- |
| macOS 14+ · Apple silicon | [GameNotes for M-series Macs](https://github.com/nfoerster/gamenotes/releases/latest/download/GameNotes-macOS-arm64.zip) | Extract and move GameNotes.app to Applications. |
| macOS 14+ · Intel | [GameNotes for Intel Macs](https://github.com/nfoerster/gamenotes/releases/latest/download/GameNotes-macOS-x64.zip) | Extract and move GameNotes.app to Applications. |
| Linux x86-64 | [GameNotes for Linux](https://github.com/nfoerster/gamenotes/releases/latest/download/GameNotes-Linux-x64.tar.gz) | Extract the archive and run `./GameNotes` inside the folder. |
| Windows x64 | [GameNotes for Windows](https://github.com/nfoerster/gamenotes/releases/latest/download/GameNotes-Windows-x64.zip) | Extract the ZIP and run `GameNotes.exe`. Requires .NET Framework 4.8. |

[Releases and SHA-256 checksums](https://github.com/nfoerster/gamenotes/releases) · [Mac and Linux guide](desktop/README.md) · [Windows guide](app/Guide.txt)

The Mac builds are ad hoc signed and have no Apple notarization. Grant microphone and screen recording access in System Settings. Windows builds are unsigned. On Linux, X11 supports active window capture and the global shortcut. Wayland has desktop capture only, subject to compositor support and permissions. Use voice commands or the app buttons on Wayland.

## First session

1. Start GameNotes with a microphone connected. Keep the entire extracted package together.
2. Select your microphone, spoken language (**English** or **German**) and capture area. Click **Start session**, then switch to your game.
3. Say **“Feedback”**, wait for the chime and describe the problem. Say **“Stop”** and pause briefly to save. You can also press **Ctrl + Shift + F9** to start or stop recording.
4. Choose **End session** and wait for pending transcripts. Click **Notes** to open the log or **Folder** to see all files in that session.

```text
Sessions/
└── Session_2026-12-24_15-30-00/
    ├── Findings.md
    ├── Screenshots/
    ├── Audio/
    └── Drafts/         (optional)
```

On macOS and Linux, find your sessions under `~/GameNotes/Sessions`. On Windows they live next to the executable. The Markdown links are relative. Move the entire session folder to keep them working. Back up your sessions and settings before updating.

## Local processing

Vosk listens for commands and Whisper Small transcribes recordings in the background. Both ship with every package and work offline. Notes keep the language you speak. Optional **English issue drafts** use a separate local Qwen installation through Ollama or Unsloth Studio. GameNotes never posts issues to GitHub.

During a session, voices from your speakers or voice chat can trigger a recording. Screenshots may include other windows. Review the audio, images and text before sharing them.

## Build from source

### macOS and Linux

Install .NET SDK 10, Python 3, CMake, a C/C++ toolchain, curl, unzip and shasum. Use Xcode Command Line Tools on macOS. On Ubuntu, install `build-essential libpng-dev libx11-dev xvfb xauth libfontconfig1`. Run `bash desktop/build.sh` from the repository root on the target architecture. The script downloads verified dependencies, builds the native audio and capture helpers, publishes a self-contained .NET app and runs speech, file and window tests before packaging. The [build workflow](.github/workflows/desktop.yml) also tests a virtual Linux audio input.

### Windows

Use Windows PowerShell with .NET Framework 4.8, `curl.exe` and `tar.exe`. From the project root, run

```powershell
.\restore.ps1
.\build.ps1
.\app\GameNotes.exe
```

The restore script downloads Vosk, the English and German speech models, whisper.cpp and Whisper Small. It verifies SHA-256 checksums and caches downloads under `.build`. The C# sources are in `src`. The executable and local helper scripts live in `app`.

For tests and a portable ZIP, close the app and run `.\build.ps1 -Test -Package`. Tests use installed US English and German Windows speech synthesis voices and a hidden test window. The ZIP and checksum appear in the project root. Only named runtime and documentation files are packaged.

See [third-party components](app/ThirdParty.txt) for sources and licenses. Optional Qwen models are separate.
