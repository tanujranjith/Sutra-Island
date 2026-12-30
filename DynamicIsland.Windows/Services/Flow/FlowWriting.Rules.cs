using System.Text.RegularExpressions;
namespace DynamicIsland.Windows.Services.Flow;

internal static partial class FlowWriting
{
    internal static bool PreviewEnabled(string mode, bool hold, bool? handsFree, bool writing) => mode switch
    {
        "Hands-free" => handsFree ?? hold,
        "Edit" or "Write" or "Writing" => writing,
        _ => hold
    };

    // Only cleanup review offers a choice of texts. Fail closed on dismiss or stale commands.
    internal static string ChooseCleanup(string decision, string original, string cleaned) => decision switch
    {
        "Apply" => cleaned,
        "Original" => original,
        _ => throw new OperationCanceledException()
    };

    internal static IEnumerable<(string Key,string Value)> Pairs(string? lines) =>
        (lines ?? "").Split('\n').Select(l => l.Split('=',2,StringSplitOptions.TrimEntries))
        .Where(p => p.Length==2 && p[0].Length>0 && p[1].Length>0)
        .Select(p => (p[0],p[1].Replace("\\n","\n")));


    internal static bool Terminal(string? app)=>app?.ToLowerInvariant() is "windowsterminal" or "cmd" or "conhost" or "powershell" or "pwsh" or "wezterm-gui" or "mintty" or "alacritty";
    internal static string Style(string profile)=>profile switch {
        "Messages"=>"Keep it conversational with light punctuation.",
        "Email"=>"Use professional punctuation and separate greetings and sign-offs with line breaks.",
        "Documents"=>"Use complete sentences and paragraph breaks at topic changes.",
        "Notes"=>"Keep headings and organize enumerated items on separate lines.",
        "Prompts"=>"Preserve prompt structure, constraints and exact wording.",
        "Code"=>"Preserve code, identifiers, file names and syntax.", _=>""};
    internal static bool Simple(string raw)=> raw.Length<90 && Regex.IsMatch(raw,@"^[\p{L} ']+[.!?]$") &&
        !Regex.IsMatch(raw,@"\b(actually|wait|scratch|mean|first|second|paragraph|comma|period|um|uh)\b",RegexOptions.IgnoreCase);

    internal static string Correct(string raw)
    {
        const string day="Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday";
        raw=Regex.Replace(raw,$@"(?i)\b({day}|\d+),?\s+(?:actually|make that|no wait|sorry I mean|I meant),?\s+({day}|\d+)\b","$2");
        raw=Regex.Replace(raw,@"(?i)\b(send it to|send this to|call|meet) [\p{L}]+,?\s+(?:no )?wait,?\s+\1 ","$1 ");
        raw=Regex.Replace(raw,@"(?i)(^|[.!?]\s+)[^.!?]+[.!?]\s+delete the last sentence[.!?]?\s*","$1");
        return Regex.Replace(raw,@"(?i)(^|\n\n|new paragraph\s+)[^\n]*?\bstart that paragraph again[.,!]?\s*","$1").Trim();
    }
}
