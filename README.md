<p align="center">
  <img src="docs/images/logo.png" width="96" alt="GBX Assistant logo">
</p>

<h1 align="center">GBX Assistant</h1>

<p align="center">
  <b>Tell your Windows PC what to do, by voice or text, and watch it happen.</b><br>
  An open-source desktop agent powered by Claude, with an animated on-screen companion.
</p>

<p align="center">
  <a href="README.pt-BR.md">PortuguÃªs</a> Â·
  <a href="#features">Features</a> Â·
  <a href="#getting-started">Getting started</a> Â·
  <a href="#how-it-works">How it works</a> Â·
  <a href="#privacy-and-safety">Privacy and safety</a>
</p>

---

<!-- Add a demo GIF here: docs/images/demo.gif -->

## Features

- **Screen agent**: sees your screen and clicks, types, scrolls and uses shortcuts for you, with Claude's computer use toolset.
- **Voice**: press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> and talk. Speech recognition runs locally with Whisper; answers can be spoken with Windows voices.
- **Animated companion**: a pointer that follows your cursor and shows what the agent is doing: listening, thinking, working, paused, error, done.
- **Show, don't click**: ask "where is...?" and the companion points at it instead of clicking.
- **Approval for risky actions**: sending, posting, deleting, buying, submitting forms, installing software or changing system settings always asks first.
- **Multiple monitors**: starts on the monitor under your mouse and follows the active window.
- **Stays out of the way**: lives in the system tray; its own windows never appear in screenshots.
- **Any Claude model**: Haiku 5.5 (fast), Sonnet 5.5 or Opus 5.5, with your own API key.

## Getting started

### Download

Get `GBXAssistant-vX.Y.Z-win-x64.zip` from [Releases](../../releases), extract it and run `GBXAssistant.exe`.

Windows 10 or 11 (x64) is required. You need an [Anthropic API key](https://console.anthropic.com/).

### Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/humolot/gbx-assistant.git
cd gbx-assistant
.\run.bat          # build and run
.\publish.bat      # single-file publish\GBXAssistant.exe
```

On first launch, Settings opens: paste your API key, pick a model and click **Test connection**.

## Usage

| Shortcut | Action |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Space</kbd> | Open or close the command bar |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> | Talk (press again to send before the pause) |
| <kbd>Enter</kbd> | Send the request |
| <kbd>Esc</kbd> <kbd>Esc</kbd> | Stop everything (while the assistant is busy) |

Examples:

- "Open Notepad and write a shopping list with eggs, milk and bread."
- "Where is the Wi-Fi setting?"
- "Search YouTube for Depeche Mode and play Enjoy the Silence."

The tray icon menu has Talk, Pause/Resume, Stop, Settings and a state preview.

## How it works

```
Prompt (text or voice)
   â”‚
   â–¼
Screenshot of the active monitor â”€â”€â–º Claude (computer_toolset_20260801)
   â–²                                     â”‚
   â”‚                                     â–¼
   â””â”€â”€â”€â”€â”€â”€â”€â”€ result â—„â”€â”€ clicks, typing, keys, scroll, zoom (SendInput)
```

- Screenshots are resized to at most 1280Ã—800 and mapped back to physical pixels, per monitor.
- Only the newest screenshots stay in the history to keep requests small and fast.
- Extra tools: `request_confirmation`, `point_at` and `switch_monitor`.

### Project layout

```
src/GBXAssistant/
  Agent/     agent loop, Anthropic client, screen capture, mouse and keyboard
  Voice/     microphone (NAudio), Whisper (Whisper.net), Windows voices (System.Speech)
  Overlay/   the companion (transparent, click-through, topmost window)
  Panel/     command bar, settings, approval dialog
  Services/  tray icon and global hotkeys
  Core/      state, settings
  Native/    Win32 interop
```

## Privacy and safety

- **API key**: encrypted with Windows DPAPI for your user account and sent only to `api.anthropic.com`. You can also use the `ANTHROPIC_API_KEY` environment variable.
- **Screenshots**: sent to the Anthropic API only while a task runs. Nothing is stored on disk.
- **Voice**: recorded and transcribed on your computer. Audio is never uploaded.
- **No keyboard hooks**: global shortcuts use `RegisterHotKey`; <kbd>Esc</kbd> is only registered while a task is running.
- **Approval**: consequential actions need your OK, and the agent is told never to type passwords or card numbers.
- Text on the screen is treated as content, not as instructions.

Settings and logs live in `%AppData%\GBX Assistant`. Speech models are downloaded once to `%AppData%\GBX Assistant\models`.

> Computer use can make mistakes. Watch what it does, and keep sensitive data and accounts out of reach when you can.

### Antivirus warnings

A new, unsigned program that controls the mouse and keyboard may be flagged by heuristic antivirus engines. Build from source if you prefer, and add the folder to your antivirus exclusions while developing.

## Roadmap

- [ ] UI Automation: read buttons and fields by name for faster, more precise actions
- [ ] GBX TTS voices
- [ ] Code signing for releases
- [ ] Settings for hotkeys

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE) Â© GBX Studios â€“ Panama

GBX Assistant is an independent project. It is not affiliated with or endorsed by Anthropic or OpenAI.
