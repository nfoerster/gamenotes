# Spielnotiz

Record playtest feedback without leaving your game. Say **“Feedback”** to capture the active window and start recording. Describe what happened, say **“Stop”**, then pause. Spielnotiz saves a screenshot, audio and a transcript in a Markdown log.

**[Download for Windows x64](https://github.com/nfoerster/spielnotiz/releases/latest/download/Spielnotiz-Windows-x64.zip)** · [Releases and checksums](https://github.com/nfoerster/spielnotiz/releases) · [User guide](app/Guide.txt)

## First session

1. Extract the full ZIP to a writable folder and run `Spielnotiz.exe`. You need 64-bit Windows, .NET Framework 4.8 and a microphone. The executable is unsigned.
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

The Markdown links are relative. Move the entire session folder to keep them working. Back up your sessions and settings before updating. See the [upgrade instructions](app/Guide.txt) for older versions.

## Local processing

Vosk listens for commands and Whisper Small transcribes recordings in the background. Both ship with the Windows download and work offline. Notes keep the language you speak. Optional **English issue drafts** use a separate local Qwen installation through Unsloth Studio or Ollama. Spielnotiz never posts issues to GitHub.

During a session, voices from your speakers or voice chat can trigger a recording. Screenshots may include other windows. Review the audio, images and text before sharing them.

## Build from source

Use Windows PowerShell with .NET Framework 4.8, `curl.exe` and `tar.exe`. From the project root, run

```powershell
.\restore.ps1
.\build.ps1
.\app\Spielnotiz.exe
```

The restore script downloads Vosk, the English and German speech models, whisper.cpp and Whisper Small. It verifies SHA-256 checksums and caches downloads under `.build`. The C# sources are in `src`. The executable and local helper scripts live in `app`.

For tests and a portable ZIP, close the app and run `.\build.ps1 -Test -Package`. Tests use installed US English and German Windows speech synthesis voices and a hidden test window. The ZIP and checksum appear in the project root. Only named runtime and documentation files are packaged.

See [third-party components](app/ThirdParty.txt) for sources and licenses. Optional Qwen models are separate.
