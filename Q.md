# Sutra Assistant

Ordinary chat starts without screen capture. Select **Use screen** for a question or deliberately invoke a screen-help shortcut to include screen context. Provider availability, models and account access depend on the configured provider.

**Use screen** applies to the next chat question. A screen-help shortcut starts a screen session: follow-up questions in that session can capture screen context again until you start a regular chat or clear the session. Screen image inclusion also depends on your settings and provider capabilities.

## Editing a question

Press **Enter** to send or **Shift + Enter** to start a new line. With an empty prompt, press **Up** or choose **Edit** under the reply to bring back the previous question. Edit it, then press **Enter** when ready.

**Retry** resends the last question. Retry and quick actions keep any follow-up you're drafting. Auto-close pauses while you have a draft or scroll up to read. Choose the down arrow to follow the latest text and resume the countdown.

## Compare answers

In the Assistant menu, select **Compare two providers**. Pick a provider and model for each answer. **Copy** and **Retry** apply to their own answer. On smaller screens the two answers share one scroll area above the composer. Auto-close pauses until you reach the end.

To reach more quick actions, scroll the mouse wheel over the shortcuts or drag the horizontal scrollbar.

## Control the island

Typed chat and Hey Sutra share the island's existing controls. Clear requests run locally; the selected provider can map other natural phrasing to the same actions. Results come from the control service, including errors.

- "Set volume to 10" or "Increase volume by five"; mute/unmute; play/pause, next/previous, and seek.
- "Set a timer for five minutes called tea", pause/resume/cancel named timers, set/cancel alarms, dismiss/snooze ringing alarms, and start/pause/reset the stopwatch or record a lap.
- Start/end focus sessions, enable/disable notification mirroring, dismiss banners, open/clear island notification history, open clipboard history, recenter/expand/collapse the island, and open command panels or settings.
- Change standard preferences through their setting names: compact date, clock/battery visibility, dimensions, theme, colours, layout, polling, and other scalar island settings. Audio output selection uses device names and checks the selected endpoint.

Chain up to five explicit commands with “then”, for example “Increase volume to 6% and then unpause.” Sutra Assistant runs the steps in order and shows a receipt for each one. If a step fails, later steps are skipped. Earlier changes stay in effect. **Retry** repeats the whole request.

Say mode and screen help do not run controls. Clipboard contents are not sent to the provider by the clipboard-open action. Provider credentials and system prompts cannot be rewritten by an island action.


Sutra Assistant supports ordinary chat, screen help, and local Windows voice. Open Ctrl+Alt+K and choose **chat** for a conversation without screen capture. Use **Use screen** for one question, or invoke the existing screen-help shortcut intentionally.

Sutra Assistant is Sutra Island’s on-demand assistant. Use the configured screen-help
shortcut (`Ctrl+Alt+Q` by default) from another application to explicitly capture
context and ask a question. By default, Sutra Assistant expands the Island automatically. Disable
**Auto-expand island for Sutra Assistant** in **Settings → Sutra Assistant** if you want Sutra Assistant to stay
compact when it is invoked.

## Voice

In **Settings → Sutra Assistant**, enable **Listen for “Hey Sutra”** to opt in.
Installed English Windows speech recognition and microphone access are required.
Say the phrase, wait for the Listening cue, and ask your question. The transcript
streams in the island, then the completed reply is spoken with the selected
Windows voice. Repeat the wake phrase for each follow-up; the conversation is
retained until New chat, Close, or the existing auto-close preference clears it.

Wake listening is off by default. Voice replies can be disabled with **Read voice
replies aloud**; typed replies are silent. Stop cancels recognition, generation,
and speech. Turning wake listening off releases the microphone. The palette also
provides `voice`, `stop assistant`, `read reply`, `wake on`, and `wake off`.
Closing the chat, including auto-close after a reply, keeps wake listening enabled.
The wake switch is saved immediately; turn it off explicitly to stop wake listening.
Windows recognition/synthesis stays local; the transcribed question is sent to the
configured AI provider. Screen content is included only when explicitly requested.

## Setup

1. Open **Settings → Sutra Assistant**.
2. Enable the assistant, select a provider and model, and add the provider API key when one is
   required.
3. Choose **Active window** or **Active monitor** as the capture source.
4. Decide whether to send the captured PNG to vision-capable models. OCR text is
   extracted from the capture for context.
5. Choose **Reasoning effort**. **Auto** uses the provider/model default; explicit
   values are sent when supported by the selected model.
6. Use **Test connection**, then invoke Sutra Assistant with the selected **Sutra Assistant activation
   shortcut**.

In **Settings → Sutra Assistant**, enable **Auto-close Sutra Assistant after response** if you want
completed Sutra Assistant sessions to close automatically. **Sutra Assistant auto-close delay** controls the
wait before closing, from 1 to 300 seconds; it is off by default.

### ChatGPT / Codex sign-in

The **Codex** provider uses the official Codex app-server. With ChatGPT sign-in,
it uses eligible subscription access without an OpenAI Platform API key. Its label
shows **Codex · Subscription**, **Codex · API key**, or **Codex · Sign in**, based
on the shared account's authentication mode. For the simplest test, download the Codex test ZIP from
the latest release, extract the whole folder, and run the included app executable.
The standalone executable remains available for users
who already have a supported official Codex installation.

In Sutra Assistant settings, choose **Codex · Sign in**, select **Sign in with ChatGPT**, and
enter the displayed device code at the official verification URL. The app-server
owns the OAuth login and token-refresh lifecycle; Sutra Island receives account
status but never reads, copies, logs, or stores the OAuth token.

Runtime lookup is deterministic: a bundled and SHA-256-verified Codex 0.151.0
runtime is preferred, then a supported official per-user installation, then
`codex.exe` on `PATH`. A present but modified/incomplete bundle is rejected rather
than silently bypassed. The bundled ZIP is intentionally a test distribution so
the Codex version can be pinned while the app-server protocol evolves.

This provider uses Codex service access associated with the signed-in ChatGPT account,
including the account's Codex-specific model availability and rate limits. It does
not turn a ChatGPT subscription into a general OpenAI API key. Subscription
authentication does not use API-platform billing or credits; API-key
authentication uses the configured account's API access. **OpenAI · API key**
remains a separate provider for Platform API billing.

The signed-in account is shared with official Codex apps on the same Windows user
profile. Signing out from Sutra Island therefore signs that shared Codex profile
out everywhere; the UI warns before doing so. Model and effort choices come from
`model/list`, and Sutra Assistant passes the exact selected model and supported effort into each
turn. The displayed usage percentage and reset time come from Codex rate-limit
status. Access is subject to the account's eligible Codex subscription limits and
may vary by plan, model, region, rollout, and OpenAI policy.

Provider credentials are stored outside `settings.json` in a Windows user-scoped
DPAPI-protected file. They are not included in exported presets or repository
files. Ollama can be configured with its local base URL and does not require an
API key.

## Ask, Say, and shortcuts

- **Ask** answers, explains, solves, or analyzes the visible context.
- **Say** suggests concise first-person wording for what to say next; it does not
  claim that an action was taken.
- Type a prompt, use Windows dictation when available, or send follow-ups from
  the composer. Enter sends; Shift+Enter inserts a new line. The composer no longer
  has an Ask/Say toggle; `say` remains available in the command palette.
- Enter `ask <question>` in the command palette to submit without screen capture.
  Use `ask screen <question>` for explicit screen help. Bare `ask` opens chat for typing.
- Use **Stop**, **Copy**, **Retry**, **New question**, and **Close Sutra Assistant** as the session
  state allows.
- Under **Sutra Assistant activation shortcuts**, enable any combination of `Ctrl+Alt+Q`,
  `Shift+A`, `Shift+comma`, `Shift+period`, and typing lowercase `var`.
  Changes are saved and apply immediately. Existing single-shortcut selections
  are preserved; new installations default to Ctrl+Alt+Q only.
- Type lowercase `v`, `a`, `r` consecutively in the same window within two
  seconds total. Uppercase or mixed-case input, other keys, and switching windows
  break the sequence. The typed letters remain in the text field. The listener
  tracks sequence progress only and does not record typed text.
- Disable **Enable Sutra Assistant** or uncheck a shortcut to release its keyboard registration.
- Create one-click prompt buttons under **Quick shortcuts** in Sutra Assistant settings. The
  **Hotkey quick action** setting can optionally run one of those shortcuts after
  the screen capture completes. Leave it as **None** to open Sutra Assistant without
  auto-submitting.

## Providers

The built-in provider registry supports OpenAI, Anthropic, Google Gemini, Groq,
xAI/Grok, OpenRouter, DeepSeek, and Ollama. Each adapter uses its provider's native
current contract instead of assuming that every API is interchangeable:

- OpenAI uses the [Responses API](https://developers.openai.com/api/reference/resources/responses/methods/create)
  with `max_output_tokens`, `reasoning.effort`, and Responses image parts.
- Anthropic uses the [Messages API](https://platform.claude.com/docs/en/api/messages/create)
  with `x-api-key`, `anthropic-version`, `output_config.effort`, and Anthropic SSE events.
- Gemini uses [`streamGenerateContent`](https://ai.google.dev/api/generate-content)
  with the key in `x-goog-api-key`, `thinkingConfig`, Gemini history roles, and `inlineData` images.
- Groq uses its [OpenAI-compatible chat endpoint](https://console.groq.com/docs/api-reference)
  with `max_completion_tokens` and model-supported reasoning effort.
- xAI uses [streaming Chat Completions](https://docs.x.ai/developers/model-capabilities/text/streaming)
  with Grok reasoning effort and image content.
- OpenRouter uses [Chat Completions](https://openrouter.ai/docs/quickstart), discovers
  model capabilities, and maps its per-model reasoning metadata.
- DeepSeek uses its [Chat Completions API](https://api-docs.deepseek.com/api/create-chat-completion/)
  with its thinking and reasoning controls; screenshots are sent only to a selected vision model.
- Ollama uses the native local [`/api/chat`](https://docs.ollama.com/api/chat) and
  `/api/tags` APIs, including NDJSON streaming, `think`, and base64 `images`.

Use the **Inference provider** dropdown in the Sutra Assistant panel to switch providers for your next question. Each provider remembers its model and reasoning effort, including across restarts. Switching is disabled while Sutra Assistant is capturing, listening, or answering.

### Compare two providers

Open the Sutra Assistant header's **… → Compare two providers**, choose a different provider/model in each answer column, and use **Send to both**. Sutra Assistant captures the screen once per prompt and sends the same prompt and enabled screen context to both providers, using their separately saved credentials. Each provider uses its own API billing/account limits. Each answer streams independently; one provider failing does not discard the other answer. Follow-ups keep separate histories, never mixing the other provider's responses. Changing a provider/model resets comparison answers; **New question** clears both histories.

Expanded mode shows two independently scrollable answers with separate **Copy** and **Retry** actions. Small screens stack the answer panels in a scrollable area above the shared composer. **Stop both** cancels both requests. Retry affects only its answer and reuses that question's captured context while honoring the current image-sharing setting.

Collapsed comparison shows `Gemini: answer` and `OAI: answer` (labels follow the selected providers). Long answers are ellipsized; hovering a line shows its full text, and opening the island shows both full answers. Comparison temporarily reserves a wider 480-DIP compact island with two readable rows; turning Compare off restores the ordinary configured size. Compare mode and the second provider/model persist across restarts.

Choose **… → Sutra Assistant settings and API keys** in Sutra Assistant (or open Settings → Sutra Assistant), select a provider, paste its key, and click **Save key**. Repeat for other providers: each keeps its own independently encrypted key. The saved-key summary lists configured providers without revealing credentials. **Remove key** only removes the selected provider's key. An empty input is not a missing-key indicator: saved credentials are never filled back into the editor. Codex uses the shared Codex account and Ollama does not require an API key.

Model lists load automatically when Sutra Assistant opens or its provider changes, using the
saved credential or Codex account. Use the refresh icon beside the model selector
to reload them; its tooltip reports the result. Settings also discovers models
through **Test connection**. Enter an exact model ID in the editable model field
when needed. Suggested models remain available as a fallback and do not guarantee
account access. The provider registry is fixed in the app. Codex effort choices
come from live model metadata; API-provider choices use model-specific app rules. **Auto**
omits an explicit effort whenever possible so the provider/model default wins;
selecting another effort sends that exact supported value.

Provider APIs and model catalogs evolve independently. Preview models can be renamed
or retired, an account may not have every suggested model, and some models ignore or
reject effort/image fields they do not support. Use **Test connection** after changing
a provider or model. API-key providers use that vendor's API billing and rate limits;
they do not consume a ChatGPT subscription. Only **Codex · Subscription** uses eligible
Codex subscription limits.

## Privacy and data flow

Sutra Assistant captures only when invoked. The captured pixels, OCR text, and conversation
history remain in memory for the current request/session and are discarded when Sutra Assistant
is cleared or the application exits. If **Send screen image** is enabled and the
selected model supports images, the captured PNG is included in that provider
request; otherwise the request uses text/OCR context only.

Sutra Assistant does not provide a local model or its own account system. Choosing a hosted provider
means the prompt and any enabled screen image are sent to that provider. Review
the provider’s terms before using Sutra Assistant with sensitive windows, and avoid capturing
passwords, private messages, financial data, or other information you would not
send to that provider.

For Codex, Sutra Assistant creates a temporary isolated workspace under the app's local-data
folder, requests read-only operation with approvals disabled, rejects any tool or
interactive approval request, and deletes only the app-owned Codex thread after
the request. Temporary image files are deleted after the turn, including cancellation
or image-preparation failures. If the service is unavailable, the local thread ledger
allows owned-thread cleanup to be retried on a later start. Diagnostics are
local and sanitized: they can include runtime source/version, model, effort, and
failure category, but not prompts, screenshots, device codes, OAuth tokens, or
raw account credentials. These controls reduce risk; they do not make hosted
inference private from OpenAI.

## Troubleshooting

- If Sutra Assistant does not open, confirm **Enable Sutra Assistant** is on and that another application is
  not reserving the selected Sutra Assistant activation shortcut. `Shift+A` may also interfere
  with normal typing, so `Ctrl+Alt+Q` is recommended.
- If the capture is empty, retry with **Active monitor** or bring the source window
  to the foreground. Protected or minimized windows may not expose pixels.
- If a provider returns an error, verify the key, model, Ollama URL, and network
  access, then use **Retry** or **Test connection**.
- If the Codex provider cannot start, re-download and fully extract the bundled
  test ZIP, or install/update official Codex so a supported `codex.exe` is found.
- If sign-in expires, use the account control in Sutra Assistant settings or the expanded Island
  to sign in again. If a usage limit is reached, wait for the displayed reset time
  or use a different configured provider.
- Codex app-server is an evolving integration surface. Sutra Assistant currently uses it through
  local stdio and does not grant Codex command execution, file changes, or MCP
  actions from the Sutra Assistant flow.
- If a model responds without text, Sutra Assistant reports an actionable error instead of
  showing a misleading completed response.
