# Spielnotiz

Spielnotiz hält Beobachtungen beim Spielen fest. Sag **„Feedback“**, beschreibe den Fund und sag **„Stop“**. Die Windows-App speichert einen Screenshot vom Beginn der Aufnahme, den Ton und ein deutsches Transkript in einem eigenen Ordner für jede Sitzung.

**[Windows x64 herunterladen](https://github.com/nfoerster/spielnotiz/releases/latest/download/Spielnotiz-Windows-x64.zip)** · [Alle Releases und Prüfsummen](https://github.com/nfoerster/spielnotiz/releases) · [Anleitung](app/Anleitung.txt)

## Erste Sitzung

1. Entpacke die komplette ZIP in einen beschreibbaren Ordner. Starte `Spielnotiz.exe`. Du brauchst Windows x64, .NET Framework 4.8 und ein Mikrofon.
2. Wähle dein Mikrofon und den Bildausschnitt. Klicke **Sitzung starten** und wechsle ins Spiel.
3. Sag **„Feedback“**, warte auf den Signalton und beschreibe den Fund. Sag zum Speichern **„Stop“** und mach eine kurze Pause. Alternativ schaltet **Strg + Umschalt + F9** die Aufnahme um.
4. Wähle **Sitzung beenden** und warte, bis die Transkription abgeschlossen ist. Öffne das Protokoll mit **Text** oder den Sitzungsordner mit **Ordner**.

```text
Protokoll/
└── Sitzung_2026-12-24_15-30-00/
    ├── Findings.md
    ├── Screenshots/
    ├── Audio/
    └── Entwuerfe/     (optional)
```

Die Links in der Markdown-Datei sind relativ. Zum Archivieren kannst du den ganzen Sitzungsordner verschieben. Vor einem Update sichere `Protokoll` und `Einstellungen.txt`.

## Lokale Verarbeitung

Vosk erkennt Sprachbefehle. Whisper Small transkribiert die Aufnahmen im Hintergrund. Beides ist im Windows-Paket enthalten und funktioniert offline. Für optionale Issue-Entwürfe kannst du ein separat installiertes lokales Qwen-Modell über Unsloth Studio oder Ollama verwenden. Spielnotiz veröffentlicht keine Issues.

Während einer Sitzung hört die App auf das Startwort. Auch fremde Stimmen können die Aufnahme auslösen. Screenshots können andere Fenster enthalten. Prüfe Bild, Ton und Text vor der Weitergabe.

## Aus dem Quellcode bauen

Auf Windows x64 mit Windows PowerShell, .NET Framework 4.8, `curl.exe` und `tar.exe` im Projektordner ausführen.

```powershell
.\restore.ps1
.\build.ps1
.\app\Spielnotiz.exe
```

`restore.ps1` lädt Vosk, das deutsche Sprachmodell, whisper.cpp und Whisper Small herunter und prüft die SHA-256-Werte. Die Downloads bleiben unter `.build` zwischengespeichert. Quelldateien liegen unter `src`, die ausführbare App und Hilfsskripte unter `app`.

Für Tests und ein eigenes Windows-Paket die App schließen und `.\build.ps1 -Test -Package` ausführen. Die Tests verwenden eine installierte deutsche Windows-Sprachsynthesestimme und ein ausgeblendetes Testfenster. Die ZIP und ihre Prüfsumme entstehen im Projektordner.

Die [Komponentenübersicht](app/Drittanbieter.txt) nennt die Bezugsquellen und Lizenzen der Drittanbieter. Die optionalen Qwen-Modelle sind separat erhältlich.
