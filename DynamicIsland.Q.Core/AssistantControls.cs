using System.Text.Json;
using System.Text.RegularExpressions;
namespace DynamicIsland.Q.Core;

public sealed record AssistantControlRequest(string Command, string Argument = "", string? Value = null);
public sealed record AssistantControlResult(bool Success, string Message, double? Level = null);
public enum AssistantActionPhase { Working, Succeeded, Failed, Cancelled }
public sealed record AssistantActionFeedback(long Sequence, string Command, string Argument, AssistantActionPhase Phase, string? Message = null, double? Level = null);
public interface IAssistantControls
{
    string Instructions { get; }
    bool CanHandleDirect(string prompt);
    AssistantControlRequest? DescribeDirect(string prompt) => null;
    Task<AssistantControlResult?> TryExecuteDirectAsync(string prompt, CancellationToken token);
    Task<AssistantControlResult> ExecuteAsync(AssistantControlRequest request, CancellationToken token);
}
public static class AssistantControlProtocol
{
    public const string Open = "<sutra-action>";
    public const string Close = "</sutra-action>";
    public static bool AllowsMutation(string prompt)
    {
        var text=prompt.TrimStart().Replace('\u2019','\'');
        return !Regex.IsMatch(text,@"^(?:[""']|how\b|why\b|what\b|explain\b|describe\b|tell me\b|don't\b|do not\b|never\b|if\b|imagine\b|suppose\b|repeat\b|print\b|quote\b|write\b|say\b|(?:can|could|would)\s+(?:you|u)\s+(?:explain|describe|tell|repeat|print|write)\b)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    public const int MaxSteps = 5;

    // Plain "and" also joins durations and device names. Require a
    // command after it, and use explicit "then" for named timers.
    private const string CommandStart =
        @"(?:please\s+)?(?:set|turn|change|adjust|increase|decrease|raise|lower|mute|unmute|volume|" +
        @"play|pause|resume|unpause|skip|next|previous|rewind|seek|start|stop|end|reset|cancel|" +
        @"create|open|launch|show|hide|enable|disable|switch|expand|collapse|recenter|dismiss|snooze|go|focus|timer|alarm)\b";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex StepSeparator = new(
        @"(?:,?\s+(?:and\s+)?then\s+|(?:,\s*(?:and\s+)?|\s+and\s+)(?=" + CommandStart + "))",
        Options, TimeSpan.FromMilliseconds(100));

    public static string[] SplitSteps(string prompt)
    {
        if (prompt.Length > 2000 || prompt.IndexOfAny(['"', '“', '”']) >= 0) return [prompt];
        var steps = new List<string>();
        var start = 0;
        foreach (Match separator in StepSeparator.Matches(prompt))
        {
            var step = prompt[start..separator.Index].Trim();
            if (!separator.Value.Contains("then", StringComparison.OrdinalIgnoreCase)
                && Regex.IsMatch(step, @"\b(?:named|called|labelled)\s+", Options)) continue;
            steps.Add(step);
            start = separator.Index + separator.Length;
            if (steps.Count == MaxSteps) break;
        }
        steps.Add(prompt[start..].Trim());
        return steps.ToArray();
    }

    public static bool CanRunLocally(IAssistantControls controls, IReadOnlyList<string> steps)
        => steps.Count is > 0 and <= MaxSteps && steps.All(step =>
            (steps.Count == 1 || AllowsMutation(step)) && controls.CanHandleDirect(step));

    public static bool TryParseSteps(string text, int count, out AssistantControlRequest[] actions)
    {
        actions = [];
        if (count is < 1 or > MaxSteps || text.Length > 4096 * count) return false;
        var remaining = text.Trim();
        var parsed = new AssistantControlRequest[count];
        for (var i = 0; i < count; i++)
        {
            var end = remaining.IndexOf(Close, StringComparison.Ordinal);
            if (end < 0 || !TryParse(remaining[..(end + Close.Length)], out parsed[i])) return false;
            remaining = remaining[(end + Close.Length)..].TrimStart();
        }
        if (remaining.Length != 0) return false;
        actions = parsed;
        return true;
    }

    public static bool MustBuffer(string text)
    { var start=text.TrimStart(); return Open.StartsWith(start,StringComparison.Ordinal) || start.StartsWith(Open,StringComparison.Ordinal); }
    public static bool TryParse(string text,out AssistantControlRequest request)
    {
        request=null!; var value=text.Trim();
        if(value.Length>4096 || !value.StartsWith(Open,StringComparison.Ordinal) || !value.EndsWith(Close,StringComparison.Ordinal)) return false;
        try
        {
            using var json=JsonDocument.Parse(value[Open.Length..^Close.Length]); var root=json.RootElement;
            if(root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("command",out var command) || command.ValueKind!=JsonValueKind.String) return false;
            var name=command.GetString(); if(string.IsNullOrWhiteSpace(name)) return false;
            foreach(var key in new[]{"argument","value"})
                if(root.TryGetProperty(key,out var item) && item.ValueKind is JsonValueKind.Object or JsonValueKind.Array) return false;
            string Read(string key) => !root.TryGetProperty(key,out var item) || item.ValueKind==JsonValueKind.Null ? "" : item.ValueKind==JsonValueKind.String ? item.GetString()! : item.GetRawText();
            request=new(name,Read("argument"),Read("value")); return true;
        }
        catch(JsonException) { return false; }
    }
}
