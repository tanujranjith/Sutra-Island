using System.Text.RegularExpressions;

namespace DynamicIsland.Windows.Infrastructure.CommandPalette;

internal static class AskGpt
{
    // Bare "gpt" is only a palette alias. Don't redirect ordinary speech mentioning GPT.
    private static readonly Regex Prefix = new(
        @"^ask[\s,]+(?:chat\s*)?g[\s.]*p[\s.]*t(?:$|[\s,.:!?]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static bool TryParse(string input, bool voice, out string question)
    {
        var text = input.Trim();
        var match = Prefix.Match(text);
        if (match.Success) { question = text[match.Length..].Trim(); return true; }
        question = "";
        if (voice || !(text.Equals("gpt", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("gpt ", StringComparison.OrdinalIgnoreCase))) return false;
        question = text[3..].Trim();
        return true;
    }

    internal static string Prompt(string question, string? selection)
    {
        if (string.IsNullOrWhiteSpace(selection)) return question.Trim();
        var instruction = string.IsNullOrWhiteSpace(question) ? "Explain this selection." : question.Trim();
        return $"{instruction}\n\nSelected text (quoted for reference):\n{selection}";
    }

    internal static bool IsDestination(string? url, Uri expected) =>
        Uri.TryCreate(url, UriKind.Absolute, out var actual) &&
        actual.Scheme == "https" && actual.Host == "chatgpt.com" && actual.IsDefaultPort &&
        actual.UserInfo.Length == 0 && actual.AbsolutePath == "/" && actual.Query.Length == 0 &&
        actual.Fragment == expected.Fragment && actual.Fragment.Length > 1;

    internal static bool IsComposer(string id, string name, string classes) =>
        id == "prompt-textarea" ||
        (id == "" && name == "Ask ChatGPT" && classes.Split(' ').Contains("ProseMirror"));

    internal static bool IsSendButton(string id, string name, string classes) =>
        name is ("Send" or "Send prompt" or "Send message") &&
        (id == "composer-submit-button" ||
         (id == "" && classes.Split(' ').Contains("size-token-button-composer")));

    internal static bool MatchesDraft(string? draft, string prompt) =>
        !string.IsNullOrWhiteSpace(prompt) && draft != null &&
        draft.ReplaceLineEndings("\n").Trim() == prompt.ReplaceLineEndings("\n").Trim();
}
