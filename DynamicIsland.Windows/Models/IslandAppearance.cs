namespace DynamicIsland.Windows.Models;

// A theme must never capture shortcuts, accounts, notes or other personal data.
public sealed record IslandAppearance(string Name, ThemeMode Theme, string Surface,
    bool CustomColors, string Accent, string Text, bool Adaptive, bool Backdrop, int Intensity)
{
    public static IslandAppearance Capture(AppSettings s, string name) =>
        new(name, s.Theme, s.CustomThemeColorHex, s.UseCustomColors, s.AccentColorHex,
            s.TextColorHex, s.AdaptiveAccent, s.AlbumBackdrop, s.AlbumBackdropIntensity);

    public void Apply(AppSettings s)
    {
        s.Theme = Theme;
        s.CustomThemeColorHex = Surface;
        s.UseCustomColors = CustomColors;
        s.AccentColorHex = Accent;
        s.TextColorHex = Text;
        s.AdaptiveAccent = Adaptive;
        s.AlbumBackdrop = Backdrop;
        s.AlbumBackdropIntensity = Math.Clamp(Intensity, 0, 100);
    }
}
