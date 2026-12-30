# Sutra Flow

Sutra Flow is push-to-talk dictation built into Sutra Island. Hold **Right Ctrl**, speak, and let go. The text is transcribed on your PC, tidied up, and pasted wherever your cursor is.

## Voice writing

- **Hold Right Ctrl** for ordinary dictation. Release to insert.
- **Double-tap Right Ctrl** to start hands-free. Double-tap again to finish, or use the Island’s checkmark. The Island also offers Pause, Resume and Cancel. Press **Esc** to discard the take.
- **Hold Right Ctrl until the dots appear, then tap Space** to give a writing instruction. Keep holding Right Ctrl while speaking. Release it to finish. Quick Ctrl+Space still goes to your app.
- **With a selection**, Flow edits up to 16,000 characters. After you finish the instruction, compare the original and proposed wording. Replace selection requires the original field and selection.
- **With an empty selection**, Flow drafts from your prompt. Review the draft before inserting. Retry regenerates from the same instruction. Copy and Cancel leave your field untouched. Use **Ctrl+Enter** to confirm the visible primary action or **Esc** to dismiss.
- **Ctrl+Alt+F11** runs supported local Island controls after confirmation.

Automatic mode requires a field that exposes its selection to Windows UI Automation. In **Settings → Sutra Flow → Controls**, you can assign separate hands-free, edit and writing shortcuts. Press a dedicated shortcut once to start and again to finish. Click a shortcut field to record a combination, or press Backspace to clear it. A custom hold combination replaces the single-key gestures. A warning means the combination could not be registered.

Edit and Write use the provider in Cleanup even with ordinary AI cleanup turned off. Cloud providers receive the instruction and, for edits, your selection when you release the shortcut or stop recording. Enable **Settings → Sutra Flow → Controls → Ask before sending selected text** if you want an extra confirmation before sharing the selection. The final replacement preview is always required. Use a configured local Ollama provider for local writing.

The Island shows a waveform, elapsed time and recording controls during hands-free listening. Pausing keeps the latest preview readable. Turn off both **Show controls while holding** and **Hold-to-talk preview** to use the compact shortcut, microphone and elapsed-time strip while holding. Keep **Hands-free preview** enabled for live phrases after a double-tap. Both preview settings inherit your previous dictation preview choice until you change one. Live preview processes a rolling five-second window on your device. It defaults to enabled for writing and regular dictation. Existing preferences are preserved. Change each independently in Controls. The final transcript uses the full recording. Recording limits include pauses. A silence setting of 0 disables automatic finish.

### Writing and vocabulary

Set a default profile, or add an override such as `slack=Messages`. Automatic uses the foreground process and, for supported browsers, local window title clues. Recognized standalone terminals use single-line literal text. Always review shell text before running it. Profiles affect local formatting and AI cleanup. Smart formatting handles spoken lists and restarts within this recording.

Under Writing, enter one snippet per line. For example `my signature=Best,\nAlex` inserts two lines when the entire utterance matches. Import appends a text file. Export saves plain text. Replacements apply inside a phrase after cleanup. Avoid secrets in these settings. Vocabulary supports search, a list of recent learned terms and app priorities such as `code=Sutra, Whisper`.

History is off by default. When enabled, it stores up to 100 successful insertions into verified fields in memory, with a configurable expiry of 1 to 1440 minutes. List excluded processes separated by commas. Insert in 3s gives you time to focus the intended field. Turning history off clears it. Failed paste recovery is separate.

Under **Performance**, Automatic recommends a model using processor count, memory, loaded runtime and power. It uses an installed fallback until you approve the suggested download. Efficiency chooses Base Q5, Balanced chooses Base, Accuracy chooses Small Q5, and Maximum Accuracy chooses Large v3. Custom exposes Tiny through Large v3 and Turbo with optional Q5 compression. Earlier Fast and Accurate choices remain Tiny and Small. Large and Turbo are multilingual.

**Run benchmark** synthesizes a short English sentence with an installed Windows English voice. It tests installed models for the selected language family, including load time, warm decode, word error rate, app CPU and working set. The score penalizes warm latency above 1.5 seconds. Results are a local estimate for one phrase, not a guarantee for your voice. Calibration updates the Automatic choice on AC power. Manual choices stay selected.

The CPU runtime is included. Install an optional pinned Vulkan or CUDA package and restart Island to change runtimes. The loaded runtime is shown next to the hardware summary. CUDA needs compatible NVIDIA drivers and CUDA dependencies. If the chosen runtime cannot load, CPU is the fallback. Battery optimization skips extra decoding passes and warm-up, avoids background segmentation, and favors small models in Automatic.

Adaptive audio reduces inter-word noise and adjusts quiet speech without discarding samples. Smart retries check low-confidence short clips with beam search. Under Cleanup, Review changes shows a comparison before insertion in supported fields. Choose **Insert original** for the unedited transcription or **Insert cleaned** for the suggested text. Ctrl+Enter accepts the cleaned text. Esc cancels both. Scroll to read the full original and proposed wording. Use nearby names is off by default. It uses capitalized words in up to 240 preceding characters in verified non-password fields as local spelling hints. As with all dictation, recognized words can reach your provider if you enable Polished or writing tools.

## Browser media

Island uses Windows media information and local browser tab accessibility labels automatically. It looks for an audio indicator or matching track title and falls back to the browser name when uncertain. The browser may hide these labels or localize them. For explicit tab selection and site hostnames, go to **Settings → Advanced → Preferences → Browser media → Enable bridge**. In Chrome or Edge, open Manage extensions, enable Developer mode, click Load unpacked and select the folder Island opened. Use the extension popup to choose between audible tabs. Install in each browser you use. Disconnect removes the native host registration. Remove the extension in the browser as well.

The extension needs tab access to read the host. It sends browser family, hostname and tab ID locally for the chosen audible, unmuted, non-private tab. No audio, page content, full URLs or titles are sent. The most recently detected source wins by default. With artwork opening enabled, clicking artwork can return to that tab. Track details, artwork and playback controls depend on Windows media sessions. When multiple tabs play, Windows may control a different track. Without a media session the Island can show the site alone.

## Using it

1. Click into any text field: a document, a chat box, a browser address bar.
2. Hold **Right Ctrl** and talk. After about a quarter of a second the island's content dissolves into a dot grid, and the columns move with your voice.
3. Let go. Transcription starts as the dots flatten into a row. The dots shimmer during processing and draw a green check after a successful paste.

A single quick tap of Right Ctrl does nothing. Pressing another key within 0.3 seconds (Right Ctrl+C, Right Ctrl+V) works as a normal shortcut and cancels the dictation. After that the optional keyboard lock blocks stray keys while Space starts voice writing. Press **Esc** to cancel.

### Recovering text

If a paste fails, click the notification or right-click the island and choose **Copy undelivered dictation**. Under **Settings → Sutra Flow → Undelivered dictation**, you can see the remaining time, copy the text, or discard it. Flow keeps only the most recent undelivered text in memory for up to two minutes. If typing stopped partway through, only the missing portion is held.

### Island states

| What you see | Meaning |
| --- | --- |
| Dot columns rippling from the center | Listening |
| Dots collapse into one row | Key released, recording stopped |
| Diagonal shimmer | Transcribing and cleaning up |
| Green check | Pasted |
| Red X | Something went wrong; a Windows notification says why |

## Settings

**Settings → Sutra Flow**

- **Push-to-talk dictation:** turns Flow on or off. On by default.
- **Cleanup:**
  - *Verbatim* pastes exactly what Whisper heard.
  - *Clean* (default) runs on your PC: removes "um" and "uh", collapses stutters ("the the"), turns spoken "comma", "period", "question mark", "new line", and "new paragraph" into punctuation, handles "scratch that", and fixes capitals. It does not resolve changes of mind like "tomato soup... actually no, chicken parmesan"; that needs AI.
  - *Polished* runs Clean first, then asks the provider and model chosen under **AI cleanup provider**, **AI cleanup model**, and **AI cleanup reasoning** (by default, the same ones as Sutra Assistant) to resolve self-corrections ("Monday, no wait, Tuesday", or a whole restarted sentence) and spoken lists. If the provider is slow (over 8 seconds) or errors, or if the result looks unfaithful (much longer, much shorter without a spoken correction, or using words you didn't say), Flow falls back to the Basic text. Codex is not used for cleanup.
- **Vocabulary:** comma-separated names and terms (for example `Sutra, Tanuj, DCCC`). Whisper and AI cleanup use them as the spelling to match.
- **Speech model** shows the current Whisper model and download progress. Choose **Download** if the file is missing or **Retry** after a failed download. Changing language or model does not approve any download.
- **Manage provider keys** opens the Assistant's saved provider settings. Choose a provider before entering its key. Opening the page leaves your current selection unchanged.
- **Usage:** total words dictated.

## Speech model

Balanced uses Whisper `base.en` (about 148 MB) through whisper.cpp. It is not bundled in the exe. Choose Download to install it into:

```
%LOCALAPPDATA%\DynamicIsland.Windows\SutraFlow\models\ggml-base.en.bin
```

Model files are downloaded from a fixed upstream revision and checked against pinned SHA-256 digests before use. If verification fails or the transfer receives no data for 90 seconds, open **Settings → Sutra Flow** and choose **Retry**.

The whisper.cpp native libraries are embedded in the exe and extracted on first use to `%LOCALAPPDATA%\DynamicIsland.Windows\SutraFlow\runtime\<version>\`. Expect about one to two seconds of transcription for a short sentence on a typical CPU.

## Privacy

- Audio never leaves your PC. Hold mode records while the key is down. Toggle modes record until stopped, cancelled or timed out. Recordings are kept in memory and discarded after transcription.
- With AI cleanup, the transcript, cleanup instructions and up to 60 vocabulary entries are sent to the selected provider using its configured key. The code-editor name is also included when code-aware cleanup is active. Local basic cleanup does not send that request.
- Auto-add corrected words is off for new settings. If enabled, it reads the original non-password field through Windows accessibility after dictation, skips fields over 20,000 characters, compares later edits, and saves learned words to local vocabulary. Vocabulary may be included in AI cleanup requests. Existing explicit settings are preserved.
- Flow captures the window and caret at key-down, then checks them again at key-up and before pasting. It also requests a Windows UI Automation field ID asynchronously at each point. If focus changes or a field cannot be verified, it holds the text for you to copy. The asynchronous field-ID read cannot completely rule out a very fast same-window focus change with indistinguishable native focus and caret readings.
- When focus moves after dictation starts in a verified field, Flow copies the completed text to the clipboard and shows a notice. This replaces the previous clipboard contents. Voice editing and writing commands are excluded.
- For other delivery failures, your clipboard is left alone. You have two minutes to click the notification or use **Copy** under Settings → Sutra Flow → Undelivered dictation. Flow keeps the missing text in memory only.
- Known limits: apps that do not expose a stable focused field through UI Automation cannot be verified safely; dictation is held for you to copy instead of being pasted automatically. In apps like Chrome, the first dictation after launch may be held while accessibility wakes up.
- Pasting briefly puts the text on the clipboard. It is marked to stay out of Windows clipboard history (Win+V) and cloud clipboard. About half a second later Flow attempts to restore the captured clipboard formats, including supported images, rich text, copied files, and privacy markers. Restore is best-effort: a locked clipboard can prevent it, and a small race remains between checking the clipboard and changing it. If a change is detected after Flow writes its text, Flow leaves the newer clipboard alone. If the clipboard holds something Flow can't save and restore exactly, Flow doesn't touch the clipboard and types only short single-line text (up to 48 UTF-16 units) as keystrokes. Longer passages are held for safe manual copying. It never types Enter, so it can't send a message or submit a form; multi-line text is held for you to copy. If Windows stops the typing partway, only the part that wasn't typed is held, so copying it never repeats what's already in the field.
- Turning Flow off in Settings stops a recording and abandons any dictation still being transcribed or cleaned up; nothing is pasted. A recording still held after three minutes is stopped and discarded as a safety cutoff.
- While Flow is recording, Island hides itself from its own microphone privacy indicator, since the dot grid already shows that the mic is on. Windows' own mic indicator still appears.

## Troubleshooting

| Problem | Fix |
| --- | --- |
| Whisper model downloading or queued | Wait for the download to finish (progress in Settings → Sutra Flow). |
| Notification: "Install the Microsoft Visual C++ Redistributable (x64)" | whisper.cpp needs the Visual C++ 2015–2022 runtime, including `vcomp140.dll`. Install the x64 redistributable from Microsoft and restart Island. |
| Notification: "Microphone access blocked" or "No microphone found" | Windows Settings → Privacy & security → Microphone: allow desktop apps. Check the default input device. |
| Red X with no notification | The recording was too short or too quiet. Hold the key a little longer and speak up. |
| Notification: "Didn't catch that" | Whisper heard nothing, or only a stock phrase like "Thank you" in a recording with almost no speech (a known Whisper habit on silence). A clearly spoken "Thank you" is pasted normally. |
| Focus changed. Item was copied to your clipboard | Click where you want the completed dictation, then press Ctrl+V. |
| Notification: "Can't paste into an admin window" | Windows blocks typing from a normal app into one running as administrator. Click the notification to copy the text and paste it yourself, or run Island as administrator. |
| Notification: "Windows blocked the paste" | Windows refused the keystrokes (for example on the lock screen or a secure desktop). Click the notification to copy the text. |
| Notification: "Your clipboard couldn't be saved, so multi-line text wasn't typed" | The clipboard held something Flow can't restore exactly, and typing line breaks could send or submit. Click the notification to copy the text. |
| Notification: "Couldn't paste; the clipboard is busy" | Another app kept the clipboard locked. Click the notification to copy the text once it frees up. |

Logs are in `%LOCALAPPDATA%\DynamicIsland.Windows\logs`, with lines starting `Sutra Flow:`.

## How it works

```
Right Ctrl held ─► FlowHotkeyHook ─► FlowRecorder (16 kHz mono, NAudio WinMM)
Right Ctrl up   ─► WhisperEngine (whisper.cpp) ─► FlowTextCleaner (Basic)
                ─► FlowAiCleaner (optional, Sutra Assistant provider) ─► FlowTextInjector (clipboard + Ctrl+V)
FlowPipeline runs one dictation at a time and publishes FlowStatus ─► IslandWindow.Flow / FlowDotMatrixView
```

| File | Role |
| --- | --- |
| `Services/Flow/FlowPipeline.cs` | The dictation lifecycle with no Windows dependencies: one session at a time (a new press is refused until the previous one finishes), a cancellation token per session that turning Flow off cancels, stage-by-stage checks, paste outcomes, settle timing. Unit-tested in `FlowPipelineTests`. |
| `Services/Flow/FlowController.cs` | Wires the hook, recorder, Whisper, cleanup, and paster into the pipeline; marshals status to the UI. |
| `Services/Flow/FlowHotkeyHook.cs` | Low-level keyboard hook on its own thread with its own message loop. The callback only queues events to a serial worker, so CPU-heavy transcription can't push it past Windows' `LowLevelHooksTimeout` (which silently removes slow hooks). The optional keyboard lock suppresses stray keys during a hold; injected keys are ignored. |
| `Services/Flow/FlowRecorder.cs` | Microphone capture and the smoothed loudness level that drives the dots. Each recording owns its device and samples; on release it records a 150 ms tail, then keeps every buffer until Windows reports the device stopped, so the last word isn't clipped. |
| `Services/Flow/WhisperEngine.cs` | Model download, native library extraction, transcription. |
| `Services/Flow/FlowTextCleaner.cs` | Basic cleanup rules and the safety check for AI output. Unit-tested in `FlowTextCleanerTests`. |
| `Services/Flow/FlowAiCleaner.cs` | AI cleanup prompt and provider call. |
| `Services/Flow/FlowTextInjector.cs` | Checks focus (window, focused child window, UI Automation element) and elevation, writes the clipboard with history exclusion, sends Ctrl+V and verifies Windows accepted it, then restores the previous clipboard only if its sequence number is unchanged. Falls back to Unicode typing (single-line only, no control keys) when the clipboard can't be fully restored. Restore is best-effort and a partial keystroke sequence can have effects even if delivery is reported as incomplete. |
| `Views/FlowDotMatrixView.cs` | The dot grid. Draws only while visible. |
| `Views/IslandWindow.Flow.cs` | Shows and hides the overlay with the island's standard motion. |
| `ViewModels/FlowSettingsViewModel.cs` | Settings → Sutra Flow. |

## Tests

`FlowPipelineTests` covers the lifecycle with fake audio and paste: rapid presses during processing, disabling mid-dictation, focus changes (window, caret, field, tab), blocked and elevated pastes, text handed back on failure, shortcut cancel, settle, and the "Thank you" rule. `FlowKeyGateTests` covers the shortcut window, the lock, and Esc. `FlowTextCleanerTests` covers Basic cleanup and the AI safety check. The CI workflow runs them on every pull request. The hook, microphone, Whisper, and clipboard code still need a manual check on Windows.

Settings live in `settings.json` as `FlowEnabled`, `FlowCleanup`, `FlowAiProvider` (empty means use the Assistant's), `FlowAiModel` (empty means the Assistant's model with the same provider, otherwise the provider's default), `FlowAiEffort` (default `low`; falls back to `auto` when the model doesn't support it), `FlowVocabulary`, and `FlowWordsDictated`. Keys come from the Sutra Assistant key store.

## Not yet included

- Hands-free (toggle) mode.
- A choice of push-to-talk key.
- Switching Sutra Assistant's voice input from Windows speech to Whisper.
- A command palette entry.

## Credits

Inspired by [WhimprFlow](https://github.com/Blueturboguy07/WhimprFlow) (MIT). Flow's AI cleanup instructions and examples are adapted from WhimprFlow's cleanup prompt; the rest is a native C# implementation. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).


## Lowering other audio while listening

When **Lower other audio while listening** is on (the default), Flow turns other apps down in Windows' per-app volume mixer while you hold Right Ctrl. It brings them back once the recording's tail has been captured. The master volume is never touched.

- Level: Mute, 10%, 20% (default), 30%, or 50% of each app's own volume (`FlowDuckAudio`, `FlowDuckPercent`).
- Only sessions that are playing are lowered. Sutra Island's own audio and Windows system sounds are left alone.
- A session is restored only if it's still at the volume Flow set, so a change you make mid-dictation is kept.
- The volumes Flow lowered are written to `%LOCALAPPDATA%\DynamicIsland.Windows\SutraFlow\ducked.json` until they're restored. If the island exits unexpectedly, the next launch restores them.
- The rules are in `FlowDucking` (pure, covered by `FlowDuckingTests`). The Core Audio work is in `FlowAudioDucker`, on a background queue with a 120 ms fade.


## Expressive mode

**Expressive mode** (`FlowExpressive`, off by default) keeps hesitations and drawn-out sounds such as "uhhhh", "hmm", and "OOOOHHhhhh" instead of cleaning them away.

- Whisper gets a prompt written in that style ("Umm, uhhh... hmm. Ohhh, okay..."), which nudges it to write the sounds down rather than drop them. Whisper decides how many letters a drawn-out sound gets, so the exact length isn't guaranteed.
- Basic cleanup skips filler removal and still fixes repeated words, spoken punctuation, and capitals.
- AI cleanup adds an EXPRESSIVE MODE rule that keeps those sounds exactly as written. It uses expressive examples in place of the filler-removal one.


## Settings added Nov 3 (Wispr-style settings pass)

| Setting | Key | Default | What it does |
|---|---|---|---|
| Push-to-talk key | `FlowPushKey` | Right Ctrl | Right Ctrl, Right Alt, or Right Shift. Right Alt's own press and release are swallowed so the app menu bar doesn't open, which means AltGr characters won't type while it's selected. |
| Microphone | `FlowMicrophone` | Windows default | Picks a WinMM input by name and falls back to the default if that mic is unplugged. |
| Language | `FlowLanguage` | English | English uses `ggml-base.en`. Auto-detect and other languages download `ggml-base.bin` (148 MB) once. AI cleanup is told never to translate. |
| Smart formatting | `FlowSmartFormatting` | on | Off: no automatic capitals, closing period, or lists. Spoken punctuation still works. |
| Dictation sounds | `FlowSounds` | on | Synthesized cues: start, stop (played after the mic's tail), and error. |
| Variable recognition | `FlowCodeVariables` | on | In VS Code, Cursor, Windsurf, and other editors: "camel/snake/pascal/kebab/constant case …" becomes an identifier, and AI cleanup gets a code-editor rule. |
| File tagging | `FlowFileTagging` | on | In Cursor and Windsurf: "at index dot tsx" becomes `@index.tsx` (known extensions only, single-word names). |
| Creator mode | `FlowCreatorMode` | off | "Dictating with Sutra Flow" shows on the island while dictating. |
| Vocabulary import | — | — | .txt or .csv files, one term per line or comma-separated. Up to 300 terms; Whisper uses the first 60. |
| Reset Sutra Flow | — | — | Resets every `Flow*` setting except the word count. The model stays on disk. |

The target app is the foreground process when the key goes down. `FlowCodeText` is pure and covered by `FlowCodeTextTests`.

Launch at login is available under Shortcuts & behavior.
