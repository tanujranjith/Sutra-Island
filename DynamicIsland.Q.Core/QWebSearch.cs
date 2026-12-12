using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DynamicIsland.Q.Core;

public sealed record QWebSource(string Url, string Title, int? StartIndex = null, int? EndIndex = null, string? CitedText = null)
{
    public string Domain => Uri.TryCreate(Url, UriKind.Absolute, out var uri) ? uri.Host : Url;
}

public static partial class QWebSearch
{
    // Only explicit instructions override the model's decision. The topic of the
    // question (and the context of a follow-up) is for the model to interpret.
    private const RegexOptions Phrase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace | RegexOptions.NonBacktracking;

    [GeneratedRegex("""
        \b(?:
            (?:do\s+not|don['’]?t|never|without|avoid|no(?:\s+need\s+to)?)\s+(?:(?:using|use)\s+)?
            (?:(?:web\s+)?search(?:es|ing)?|brows(?:e|ing)|googl(?:e|ing)|(?:the\s+)?(?:web|internet)
              |(?:go|going)\s+online|look(?:ing)?\s+(?:(?:it|this|that|anything)\s+)?up)
          | offline\s+only | (?:answer|work)\s+(?:offline|from\s+memory)
          | (?:use\s+only|only\s+use)\s+(?:(?:my|the|this|these)\s+(?:notes|text|document|context|screen|passage)|what\s+I\s+(?:provided|pasted))
        )\b
        """, Phrase)]
    internal static partial Regex OptOut();

    [GeneratedRegex("""
        ^\s*(?:(?:can|could|would|will)\s+you\s+)?(?:please\s+)?
        (?:search\s+(?:the\s+web|the\s+internet|online)|web\s+search\s+for
          |(?:check|verify|find)\s+online|browse\s+the\s+(?:web|internet)
          |look\s+(?:(?:it|this|that)\s+)?up)\b
        """, Phrase)]
    internal static partial Regex ExplicitLookup();

    public static bool Supports(string? provider, string? model)
    {
        var m = (model ?? "").ToLowerInvariant();
        return provider?.ToLowerInvariant() switch
        {
            "openai" => (m.StartsWith("gpt-6") || m.StartsWith("gpt-5") || m.StartsWith("gpt-4.1") || m.StartsWith("gpt-4o") || m.StartsWith("o3")) && !m.Contains("nano") && !m.Contains("search-preview"),
            "anthropic" => m.StartsWith("claude-"),
            "gemini" => m.StartsWith("gemini-") && !m.Contains("1.5"),
            "groq" => m.StartsWith("openai/gpt-oss-") || m is "groq/compound" or "groq/compound-mini",
            "xai" => m.StartsWith("grok-4"),
            "deepseek" => m is "deepseek-flash" or "deepseek-v4-pro",
            "openrouter" or "ollama" or "codex" => true,
            _ => false
        };
    }

    public static string Description(string? provider, string? model) => provider?.ToLowerInvariant() switch
    {
        "groq" when !Supports(provider, model) => "Choose openai/gpt-oss-120b, openai/gpt-oss-20b, or a Groq Compound model for web search.",
        "deepseek" when !Supports(provider, model) => "Choose deepseek-flash or deepseek-v4-pro for DeepSeek web search.",
        "ollama" => "Your local model decides when to search. Add an Ollama API key below for cloud lookups. Local answers need no key.",
        "openrouter" => "The model decides when to search in chat and voice. OpenRouter search charges may apply.",
        "anthropic" => "Claude can search when needed. Web search must also be enabled for your Anthropic organization.",
        "codex" => "Lets Codex search the live web when needed. Your account’s managed search restrictions still apply.",
        _ when !Supports(provider, model) => "The selected model does not advertise a supported web-search integration. Choose a supported model to use this setting.",
        _ => "Sutra decides when to look up facts in chat and voice. Say “don’t search” to skip a lookup. Provider charges may apply."
    };

    public static bool IsWebUrl(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && !string.IsNullOrWhiteSpace(uri.Host);

    public static int Utf16Offset(string text, int codePoints)
    {
        var offset = 0;
        foreach (var rune in text.EnumerateRunes()) { if (codePoints-- <= 0) break; offset += rune.Utf16SequenceLength; }
        return offset;
    }

    private static readonly string[] SourceContainers = ["annotations", "annotation", "url_citation", "citation", "citations",
        "sources", "results", "content", "output", "message", "delta", "choices", "content_block", "action", "item",
        "response", "search_results", "browser_results", "executed_tools", "server_tool_calls", "calls", "call", "page", "web", "groundingChunks"];

    // Almost every streaming event is plain text. Only materialize the answer for
    // citation-bearing events that can actually refer to its character offsets.
    internal static IEnumerable<QWebSource> StreamSources(JsonElement value, string data, StringBuilder answer)
        => data.Contains("\"url\"", StringComparison.Ordinal) || data.Contains("\"uri\"", StringComparison.Ordinal)
            ? ReadSources(value, data.Contains("\"start_index\"", StringComparison.Ordinal) ? answer.ToString() : null)
            : [];

    public static IEnumerable<QWebSource> ReadSources(JsonElement value, string? text = null, int depth = 0)
    {
        if (depth > 12) yield break;
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in value.EnumerateArray()) foreach (var source in ReadSources(child, text, depth + 1)) yield return source;
            yield break;
        }
        if (value.ValueKind != JsonValueKind.Object) yield break;
        var url = ProviderJson.String(value, "url");
        if (url.Length == 0) url = ProviderJson.String(value, "uri");
        if (IsWebUrl(url))
        {
            var title = ProviderJson.String(value, "title");
            int? start = Number(value, "start_index"), end = Number(value, "end_index");
            var cited = ProviderJson.String(value, "cited_text");
            if (cited.Length == 0 && text is not null && start >= 0 && end > start)
            {
                var a = Utf16Offset(text, start.Value); var b = Utf16Offset(text, end.Value);
                if (b > a && b <= text.Length) cited = text[a..b];
            }
            yield return new(url, title.Length > 0 ? title : new Uri(url).Host, start, end, cited.Length > 0 ? cited : null);
        }
        // Follow only documented tool/citation containers, never arbitrary response strings.
        foreach (var key in SourceContainers)
            if (value.TryGetProperty(key, out var child)) foreach (var source in ReadSources(child, text, depth + 1)) yield return source;
    }

    public static IEnumerable<QWebSource> MarkdownSources(string text)
    {
        foreach (Match match in Regex.Matches(text, @"\[([^\]\r\n]+)\]\((https?://[^\s)]+)\)"))
            if (IsWebUrl(match.Groups[2].Value)) yield return new(match.Groups[2].Value, match.Groups[1].Value, CitedText: match.Value);
    }

    private static int? Number(JsonElement value, string key) => value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number) ? number : null;
}
