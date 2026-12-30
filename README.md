# Sutra Island for Windows

Sutra Island is a Windows desktop companion: a compact, always-on-top island that expands into media controls, system information, timers, and other live activities. It also includes Sutra Assistant and a searchable command palette.

Built with C#, WPF, and .NET 10. The current source version is **2.1.0**. See [release notes](RELEASE_NOTES.md) for changes, [Sutra Assistant](Q.md) for provider setup and privacy details, and [Sutra Flow](SUTRA_FLOW.md) for dictation.

![Graphite island with fixture media](media/graphite-island.png)

The screenshots show the native interface with illustrative verification data. Some predate the 1.11 media layout. Click a gallery image to view it at full size. Older images in `media/` are retained as historical references.

## New in 2.1

Hover over a live activity for its controls or click to keep them open. Click the volume readout for the mixer, the artist for media sessions, and the heart to save the current track title on this PC. The **Up next** list queues Windows sessions for the Next button. Provider queues and likes remain unchanged.

Try **Ctrl+Alt+K** for editable pins, app search and live calculations. Type **apps** or **12 in**. The appearance gallery supports undo across Compare and Desktop previews. Recording indicators support OBS Studio through an opt-in check of the current local recording log.

## Using the island

The floating island starts as a 230 × 44 pill. To change shape, open **Settings → Appearance → Shape presets**. **Balanced** restores the taller 230 × 62 layout. Upgrades preserve custom dimensions and Mac notch mode.

Choose **Settings → Appearance → Theme → OLED** and disable **Album backdrop** for pure black in both sizes. With the backdrop on, adjust its intensity to blend the colors of the current cover into the compact and expanded player. New installs enable the backdrop by default. Saved preferences carry over. If the player has no artwork, the title and controls use the full media column.

In Sutra Assistant chat without screen capture, try “Increase volume to 6% and then unpause.” You can chain up to five controls. If a step fails, the reply shows what ran and what was skipped.

In Settings, press **Ctrl+F** and type a setting name or an action such as “pill” or “failed paste”. Press **Enter** to open the first result. On narrow displays, choose **Show preview** to see your changes and **Back to settings** or **Esc** to return to the same spot.

To set a timer, enter the hours, minutes, and seconds and press **Enter**. The duration stays visible while you scroll running timers.

## Features

- **Media and audio:** album art, playback controls, seek and ±30-second buttons, volume, output selection, and an animated equalizer. Seek availability depends on the active media application.
- **At a glance:** clock, date, battery, memory, network, weather, and optional AirPods/compatible Beats information. Availability depends on Windows, device support, and settings. AirPods battery advertisements report ranges rather than exact percentages.
- **Timers and alarms:** named timers, alarms, a stopwatch, and a compact timer activity.
- **Sutra Assistant:** typed chat, optional local Windows voice, explicit screen help, supported device and island actions, and locally rendered math. Optional web search can provide source links with supported providers and models. Choose a provider and model in Settings. Codex subscription access and API-key providers are separate options. See [Q.md](Q.md), [web search](docs/web-search.md), and [math rendering](docs/math-rendering.md).
- **Sutra Flow dictation:** hold Right Ctrl, speak, and let go to paste clean text at the cursor. Speech is transcribed on this PC with Whisper. See [SUTRA_FLOW.md](SUTRA_FLOW.md).
- **Command palette:** open with `Ctrl+Alt+K` by default to search commands and settings, control media and timers, calculate, convert units, and solve single-variable linear equations. For example, `3x+44x=1253` shows a copyable solution; nonlinear equations and systems of equations are not supported. Press Enter on a result to copy it. Use Up on an empty query to recall a previously run command.
- **Customization:** choose visible activities, appearance, position, keyboard shortcuts, and reduced-motion behavior in Settings.
- **Google search:** type `google <query>` in the command palette to open the results in your default browser. Language, SafeSearch, and empty-query behavior are under Settings → Advanced.
- **Wake phrase training** is optional at step 5 of Setup. Select **Start training** and say “Hey Sutra” five times, pausing between prompts. **Show samples** displays temporary microphone levels and matching examples. Only the voice profile is saved on this PC. Training works with local Whisper or Windows speech and leaves background listening up to you. You can skip this step and train later in Settings → Sutra Assistant.
- **Screenshot history:** copied captures appear in Island clipboard history for the current app session. Choose whether to retain them and the capture limit under Settings → Advanced.

## Open Windows apps and Settings

In the command palette (`Ctrl+Alt+K`) or Sutra Assistant, type or say `open Notepad`, `launch Calculator`, or `open Visual Studio Code`. Desktop and Microsoft Store apps are discovered from Windows. Use `apps` to list installed apps, or `apps Microsoft` to filter them. Ambiguous names ask for a full app name.

Use `open settings` for Windows Settings, `open Bluetooth settings`, `open display settings`, or `windows settings sound` for a specific page. `island settings` opens Sutra Island's preferences. These commands work locally without an AI provider; launch receipts report the request sent to Windows. Only installed app names and supported Settings destinations are accepted.

## Keyboard shortcuts

Open **Settings → Keyboard shortcuts** to search actions and keys, change a binding or restore defaults. Choose a keycap and press a combination. Esc cancels recording. Windows may reserve a shortcut for another app. You can add shortcuts for chat, the screenshot toolbar, timers and widget navigation while keeping their standard controls. Plain labels describe fixed keys and gestures.

### Emoji picker

Press **Ctrl+Alt+J** in a text field or select the smiley in the expanded Island. Type to search locally, use the arrow keys to select, then press Enter to insert or Esc to close. Pin the picker to insert several emoji. The picker copies the emoji when it cannot verify the original field. The last 36 choices are stored locally in `recent-emoji.txt`.

The picker uses [Unicode emoji data](https://unicode.org/Public/emoji/15.1/emoji-test.txt) and [CLDR English annotations](https://github.com/unicode-org/cldr-json) under the Unicode License. [Twemoji graphics](https://github.com/jdecked/twemoji/tree/v15.1.0) by Twitter, Inc. and other contributors are bundled as unmodified PNGs under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Inserted emoji use the destination app’s font.

## Sutra Flow dictation

Voice editing sends your selected text and instruction to your configured provider when you finish speaking. Enable **Ask before sending selected text** in **Settings → Sutra Flow → Controls** to review before sending. You always review the proposed edit before replacement.

Hold **Right Ctrl**, speak, and let go: clean text is pasted wherever your cursor is. While you talk, the island keeps its size and its content dissolves into a dot-matrix voice display; it shimmers while polishing and draws a check when the text lands.

- Speech stays on this PC. Choose a model and confirm its download under **Settings → Sutra Flow → Performance**. Run the local benchmark to compare installed models.
- Cleanup is **Basic** by default (fillers, stutters, spoken punctuation, "new line", "scratch that"), or **AI** through the Sutra Assistant provider and key you already set up. AI cleanup sends text only, never audio, and falls back to Basic.
- A quick tap of Right Ctrl, or Ctrl plus another key, behaves as normal Ctrl.
- whisper.cpp needs the Microsoft Visual C++ 2015-2022 Redistributable (x64), which most PCs already have.
- Turn it off or add vocabulary in **Settings → Sutra Flow**. Full guide, privacy notes, and troubleshooting: [SUTRA_FLOW.md](SUTRA_FLOW.md).

## Screenshots

| Sutra Assistant | Settings and live preview |
| --- | --- |
| [<img src="media/graphite-assistant.png" width="430" alt="Sutra Assistant chat with provider, model, reasoning, and optional screen-context controls">](media/graphite-assistant.png) | [<img src="media/graphite-settings.png" width="430" alt="Settings sidebar, island content switches, and compact live preview">](media/graphite-settings.png) |
| Typed chat with optional screen context. Provider and reply labels here are test data. | Choose visible activities and preview the island as you customize it. |

| Timers, alarms, and stopwatch | Command palette |
| --- | --- |
| [<img src="media/graphite-timer.png" width="430" alt="Timer editor showing two named timers, countdown progress, and custom duration controls">](media/graphite-timer.png) | [<img src="media/graphite-command-palette.png" width="430" alt="Command palette showing audio output, converter, notifications, clipboard, focus, and stopwatch actions">](media/graphite-command-palette.png) |
| Manage named timers, use presets, or enter a custom duration. | Open with `Ctrl+Alt+K` to find actions and tools. |

### Command panels

| Volume | Seek |
| --- | --- |
| [<img src="media/command-volume.png" width="430" alt="Volume panel with output name, live level slider, presets, and mute control">](media/command-volume.png) | [<img src="media/command-seek.png" width="430" alt="Seek panel with track details, elapsed time, position slider, and ten-second skip buttons">](media/command-seek.png) |
| Adjust the level, choose a preset, or mute the current output. | Scrub the active track or use the panel's skip controls. |

| Clipboard history | Unit converter |
| --- | --- |
| [<img src="media/command-clipboard.png" width="430" alt="Clipboard history panel with search, recent text clips, and refresh controls">](media/command-clipboard.png) | [<img src="media/command-convert.png" width="430" alt="Unit converter displaying 72 degrees Fahrenheit converted to Celsius">](media/command-convert.png) |
| Search recent clips and select an item to copy it. | Choose units, enter a value, and copy the live result. |

## Screenshot tool

Use **Ctrl+Alt+S**, or choose **Screenshot** in the island menu, to open the capture overlay directly. Region selection is armed immediately; the floating toolbar switches to window or full-screen capture without leaving the overlay. Images copy automatically with a brief confirmation; the preview offers local PNG saving, drawing, undo, and pinning, then closes after ten seconds or an outside click. See [SCREENSHOTS.md](SCREENSHOTS.md) and [performance notes](PERFORMANCE_NOTES.md).

[<img src="media/screenshot-preview.png" width="580" alt="Local screenshot preview with capture modes and Copy, Save PNG, Draw, Undo, and Pin controls">](media/screenshot-preview.png)

The preview above uses a synthetic annotation example.

## Command examples

Open the palette with `Ctrl+Alt+K`, type a command, and press Enter. Calculator, conversion, and equation results are copied when selected.

| Input | Result or action |
| --- | --- |
| `5% of 1000` | `50` |
| `12 in to ft` | `1 ft` |
| `2(x+3)=14` | `x = 4` |
| `forward 30 seconds` | Seek forward in the active media app |
| `back 30 seconds` | Seek backward in the active media app |
| `screenshot` | Open local screenshot controls |
| `chat` | Open an assistant conversation |

In assistant chat, Enter sends the prompt and Shift+Enter inserts a new line.

## Getting started

Download **Sutra-Island-Setup** from the [latest release](../../releases/latest) for a guided installation with local voices included. The self-contained **DynamicIsland.exe** is also available as a portable option; on its first spoken reply it downloads the approximately 126 MB local voice model. Once installed, voice synthesis runs offline. Each release includes `SHA256SUMS.txt` for verifying the downloads.

Starting with v1.4.7, open **Settings → Advanced → App Updates** and select **Check for updates**. When a new stable GitHub release is available, choose **Download update → Restart Island**. Version 2.1.0 also offers **Roll back to 2.0.0** in this section. Island verifies the download, replaces its executable in place, and reopens with your existing settings. Users on older versions need to install an updater-enabled release once.

Starting with v1.4.8, Island also checks shortly after startup and every six hours while it runs. When it finds a newer stable release, it sends a Windows notification. Click the notification to open **App Updates**, where you can choose when to install.

For the assistant, open **Settings → Sutra Assistant**, choose a provider and model, and add an API key if required. The Codex provider uses an installed supported official Codex runtime or the separately packaged Codex test bundle. Read the [assistant guide](Q.md) before using sign-in or screen help.

Ordinary assistant chat does not automatically capture the screen. Select **Use screen** for the next question or deliberately invoke a screen-help shortcut. A screen-help session can capture context for its follow-ups until you start a regular chat or clear it. Online providers and enabled network widgets make network requests; details are documented in [Q.md](Q.md).

## Build and test

Requirements: Windows 10 version 1809 or later, Windows x64, and the .NET 10 SDK. Run these commands from this repository's root:

```powershell
dotnet restore .\DynamicIsland.slnx
dotnet build .\DynamicIsland.slnx -c Release
dotnet test .\DynamicIsland.Windows.Tests\DynamicIsland.Windows.Tests.csproj -c Release
dotnet run --project .\DynamicIsland.Windows\DynamicIsland.Windows.csproj
```

Publish a self-contained, single-file Windows x64 executable:

```powershell
dotnet publish .\DynamicIsland.Windows\DynamicIsland.Windows.csproj -c Release -r win-x64
```

The project includes its logo assets, so a source checkout does not require files from a neighboring workspace. Local SDKs, build output, and QA captures are excluded from Git. The developer-specific root-app replacement and relaunch instructions, when present, live in `AGENTS.md` in the local workspace.

## Release workflow

`.github/workflows/release.yml` runs tests and publishes a standalone executable plus a separate Codex test bundle when a matching version tag is pushed or the workflow is manually dispatched. The tag must match the version in `DynamicIsland.Windows.csproj`. The workflow also writes SHA-256 checksums; the test bundle uses a pinned, hash-verified official Codex runtime. See [CODEX_TEST_BUILD.md](CODEX_TEST_BUILD.md) and [third-party notices](THIRD_PARTY_NOTICES.md).

A source update or local build does not automatically publish a GitHub Release. Review screenshots and release artifacts before sharing; local QA captures may contain private desktop content and are ignored by Git.


## Repository layout

- `DynamicIsland.Windows/` — WPF application, views, services, Windows interop, and packaged assets.
- `DynamicIsland.Q.Core/` — assistant contracts, prompt composition, and session logic.
- `DynamicIsland.Windows.Tests/` — xUnit tests for app logic.
- `scripts/` — release packaging and verification helpers.
- `media/` — screenshots used in this README.
- `site/` — the Sutra Island landing page (static `index.html`, `styles.css`, `script.js` and images; open `index.html` to preview).
- [RELEASE_NOTES.md](RELEASE_NOTES.md), [Q.md](Q.md), [SUTRA_FLOW.md](SUTRA_FLOW.md), and [CUSTOM_THEME.md](CUSTOM_THEME.md) — release history and additional guides.

## License

[MIT](LICENSE). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for third-party components.
