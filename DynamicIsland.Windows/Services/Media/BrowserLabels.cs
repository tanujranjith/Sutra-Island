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
}
