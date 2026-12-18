namespace DynamicIsland.Windows.Services;

internal static partial class BrowserBridge
{
    static readonly (string domain,string label)[] Brands=[
        ("music.apple.com","Apple Music"),("music.youtube.com","YouTube Music"),("youtube.com","YouTube"),
        ("spotify.com","Spotify"),("soundcloud.com","SoundCloud"),("twitch.tv","Twitch"),
        ("netflix.com","Netflix"),("tidal.com","TIDAL"),("music.amazon.com","Amazon Music"),("vimeo.com","Vimeo")];
    internal static string Label(string host)
    {
        foreach(var (domain,label) in Brands)if(host==domain||host.EndsWith("."+domain,StringComparison.Ordinal))return label;
        return host.StartsWith("www.")?host[4..]:host;
    }
    internal static string? MatchTabs(IEnumerable<string> names, string? track)
    {
        var audible = new HashSet<string?>();
        var matching = new HashSet<string?>();
        var both = new HashSet<string?>();
        foreach (var name in names)
        {
            var text = name.Trim();
            bool playing = false;
            foreach (var suffix in new[] { " - Audio playing", " - Playing audio", ", Audio playing", ", Playing audio", " - Playing sound", " - Sound playing" })
            {
                if (!text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                text = text[..^suffix.Length].Trim();
                playing = true;
                break;
            }
            if (text.EndsWith("Audio muted", StringComparison.OrdinalIgnoreCase) ||
                text.EndsWith("Sound muted", StringComparison.OrdinalIgnoreCase)) continue;
            string? site = null;
            foreach (var (domain, label) in Brands)
            {
                if (text.Equals(label, StringComparison.OrdinalIgnoreCase) ||
                    text.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                    new[] { " - ", " | ", " — ", " – ", " • ", " · ", " on " }.Any(separator =>
                        text.EndsWith(separator + label, StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith(label + separator, StringComparison.OrdinalIgnoreCase)))
                {
                    site = label;
                    break;
                }
            }
            if (playing) audible.Add(site);
            if (string.IsNullOrWhiteSpace(track) || track.Trim().Length < 4 ||
                !text.Contains(track.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            matching.Add(site);
            if (playing) both.Add(site);
        }
        var candidates = both.Count > 0 ? both : audible.Count > 0 ? audible : matching;
        return candidates.Count == 1 ? candidates.Single() : null;
    }
}
