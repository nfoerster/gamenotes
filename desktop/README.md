# GameNotes for macOS and Linux

Extract the entire archive. On macOS, move GameNotes.app to Applications before launching it. The app is ad hoc signed and has not been notarized by Apple. Only open a build you trust. In System Settings → Privacy & Security, allow Microphone and Screen Recording for GameNotes. Restart after changing permissions if prompted.

On Linux, open the extracted GameNotes folder and run `./GameNotes`. Use a desktop session with X11 or XWayland, PulseAudio or ALSA, libpng, fontconfig and xdg-utils. X11 supports global shortcuts and active-window capture. Full desktop capture includes all monitors. Wayland has no global shortcut in this build. Full desktop capture on Wayland needs a compatible screenshot tool (Spectacle, grim or gnome-screenshot) and permission from the compositor. If a capture fails, the recording and transcript are still saved. Consider an X11 login if your compositor blocks screenshots.

## Record a note

Choose a microphone, English or German, and the capture area. Start a session and switch to the game. Say **Feedback**, wait for the chime and describe what you saw. Say **Stop** and pause. You can also use **Ctrl + Shift + F9** on macOS and X11 or the recording button. On Mac keyboards you may need Fn. Leave the app running during the session. Closing the window ends the session and finishes queued transcripts.

Click **End session** and wait for the microphone to switch off. The session selector opens older logs. Click **Notes** for Findings.md or **Folder** for the session folder. Sessions live in `~/GameNotes/Sessions`. Keep the Audio and Screenshots folders next to Findings.md. To import older notes, copy Sessions or Protokoll into `~/GameNotes`.

The microphone listens throughout the session. Other voices can trigger recording. Screenshots may contain private content. Check each file before sharing it. Speech recognition and transcription run locally. Neither requires Python, an account or a network connection.

## Optional issue drafts

Install and start Ollama separately, then run `ollama pull qwen3.5:9b` or `ollama pull qwen4:35b-a3b`. Choose the matching model and **Create drafts**. The app sends the observation and screenshot to the local service on 127.0.0.1. Review the English drafts in the session folder before sharing them. Nothing is posted to GitHub. Unsloth Studio is experimental and requires a compatible local Studio Python environment, GAMENOTES_STUDIO_PYTHON and the optional Qwen files under ~/GameNotes/Unsloth. The native packages do not install these optional tools.

## Components and source

The package includes Notices.txt with runtime and font licenses.

GameNotes uses .NET 10, Avalonia and Inter, SkiaSharp, miniaudio 0.11.23 (MIT-0), Vosk (Apache 2.0, macOS 0.3.44 or Linux 0.3.45), German and US English Vosk models, whisper.cpp and Whisper Small. ThirdParty.txt lists download sources for the shared models and Windows-specific dependencies. The Windows DLLs are excluded from these packages. See [the build script](https://github.com/nfoerster/gamenotes/blob/main/desktop/build.sh) for platform-specific sources and checksums.
