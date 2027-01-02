using System.Text.RegularExpressions;

namespace DynamicIsland.Q.Core;

/// <summary>Recognizes direct requests to inspect the user's current screen.</summary>
public static class QScreenRequest
{
    private static readonly Regex Request = new(
        @"^\s*(?:(?:hey\s+sutra|sutra)\s*[,!]?\s*)?(?:(?:can|could|would|will)\s+you\s+|please\s+)?(?:look\s+at|check|inspect|read|see|view|analy[sz]e)\s+(?:(?:my|the|this|current)\s+)?(?:screen|display)\b(?=\s*(?:$|[,.?!:;]|(?:and|to|for|so|please|then|now|right\s+now)\b))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(500));
    private static readonly Regex Negation = new(
        @"\b(?:do\s+not|don['’]?t|never|without)\b[^.!?]{0,50}\b(?:capture|read|look|see|inspect|share|send|use)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(500));

    public static bool IsExplicit(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 16000) return false;
        try { return !Negation.IsMatch(prompt) && Request.IsMatch(prompt); }
        catch (RegexMatchTimeoutException) { return false; }
    }
}
