# Sutra web search

Open **Settings → Sutra Assistant → Automatic web search**. The switch uses the existing `QWebSearchEnabled` preference. New installs start with it off. Turning it on allows the selected model to decide independently for each chat message, voice question and side of a comparison.

Ask about a forecast or a changing fact and Sutra can check current sources. Follow up with “summarize that” and the model can use the previous answer directly. To request a lookup, say “search the web for…” or “look this up.” To skip one, say “don’t search” or “answer from memory.” The switch stays as you set it. If you explicitly request a search while the switch is off or the model lacks support, the answer includes a notice. Say mode, Flow transcription cleanup and directly handled island commands do not request web tools.

| Provider | Integration | Availability / setup |
| --- | --- | --- |
| OpenAI | Responses API hosted web_search | Automatic tool choice by default. Explicit lookup requests can require the web tool. Supports selected GPT-6/GPT-5/GPT-4.1/GPT-4o/o3 models. Minimal reasoning is raised to low for search. |
| Anthropic | Messages API web_search_20250305, max_uses 5 | Claude models; organization must enable web search. Basic search avoids requiring dynamic-filtering code execution. |
| Gemini | generateContent Google Search grounding (googleSearch) | Current Gemini models; reads grounding chunks/supports and renders the supplied Google Search suggestions HTML. |
| Groq | GPT-OSS browser_search; Compound enabled_tools web_search + visit_website | openai/gpt-oss-120b, openai/gpt-oss-20b, groq/compound, groq/compound-mini. Other Groq models show a model-selection note. |
| xAI / Grok | Responses API hosted web_search | Grok-4 family; plain chat retains the existing Chat Completions path. |
| DeepSeek | deepseek-flash server tools; deepseek-v4-pro Responses web_search | deepseek-flash supports the recently released deepseek_web_search/deepseek_read_url tools. Older v4-flash is not silently substituted. |
| OpenRouter | Optional `openrouter:web_search` server tool | The model decides whether to use the tool. Sutra requests one search with up to five results where the provider supports limits. It strips the old `:online` suffix from outgoing requests. Workspace overrides can still apply. |
| Ollama | Local response with an optional cloud lookup | A direct answer needs no cloud key. With a saved key, the local model can request a single lookup. The cloud service receives the current question and search key. Sutra excludes the screenshot, OCR, and conversation history from that request. The selected local model answers using the returned sources. |
| Codex | Per-thread config web_search live/disabled | Uses the signed-in account and respects managed restrictions. No global Codex config is edited. |

The globe animates while an active search is reported. Providers that report only final metadata can display sources without a pending globe. Ordinary Markdown links alone do not mark an answer as searched. Each turn clears the prior activity, source cards and notices. Source cards are deduplicated by URL, citation links accept only HTTP(S), and reduced motion stops the globe and shimmer loops.

## Official sources

- OpenAI: https://developers.openai.com/api/docs/guides/tools-web-search
- OpenAI model support: https://developers.openai.com/api/docs/models/gpt-6.1-terra
- Anthropic: https://platform.claude.com/docs/en/agents-and-tools/tool-use/web-search-tool
- Gemini: https://ai.google.dev/gemini-api/docs/google-search
- Gemini generateContent schema: https://ai.google.dev/api/generate-content
- Groq: https://console.groq.com/docs/tool-use/built-in-tools
- Groq GPT-OSS search: https://console.groq.com/docs/tool-use/built-in-tools/browser-search
- Grok: https://docs.x.ai/developers/tools/web-search
- DeepSeek: https://api-docs.deepseek.com/guides/web_tools/
- DeepSeek Responses: https://api-docs.deepseek.com/guides/responses_api/
- [OpenRouter web search server tool](https://openrouter.ai/docs/guides/features/server-tools/web-search)
- Ollama: https://docs.ollama.com/capabilities/web-search
- Codex thread config schema: https://github.com/openai/codex/blob/main/codex-rs/app-server-protocol/schema/json/v2/ThreadStartParams.json

## Verification

The `WebSearchTests` suite exercises provider request and stream handling, opt-outs, comparison, follow-ups, cancellation, citations, and Ollama credential routing. Run `--verify-web-search` to exercise the WPF activity and citation views. Run `--verify-sutra-update` with `ISLAND_VERIFY_FEATURE_SETTINGS=1` to check the Settings switch and the chat and voice paths. Both require `ISLAND_PREVIEW=1` and an isolated `ISLAND_PREVIEW_DATA` directory. These checks use simulated replies and require no live account.
