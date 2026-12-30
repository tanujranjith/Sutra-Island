using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class SettingsViewModel
{
    public int AlbumBackdropIntensity
    {
        get => _settings.AlbumBackdropIntensity;
        set => SetSize(v => _settings.AlbumBackdropIntensity = v, value, 0, 100);
    }

    public IReadOnlyList<IslandAppearance> SavedThemes => _settings.SavedThemes;
    internal IslandAppearance CaptureAppearance(string name = "") => IslandAppearance.Capture(_settings, name);

    internal void SetAppearancePreview(IslandAppearance? original) => _settings.AppearanceBeforePreview=original;

    internal void ApplyAppearance(IslandAppearance theme)
    {
        theme.Apply(_settings);
        RaisePropertyChanged(string.Empty);
        _apply();
    }

    internal async Task SaveAppearanceAsync(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 36) throw new ArgumentException("Enter a theme name of up to 36 characters.");
        if (Enum.GetNames<ThemeMode>().Append("OLED black").Append("Midnight").Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) ||
            SavedThemes.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a new name for your theme.");
        await StoreThemesAsync([CaptureAppearance(name), .. SavedThemes]);
    }

    internal Task DeleteAppearanceAsync(IslandAppearance theme) =>
        StoreThemesAsync(SavedThemes.Where(t => t != theme).ToList());

    private async Task StoreThemesAsync(List<IslandAppearance> next)
    {
        var original = _settings.SavedThemes;
        _settings.SavedThemes = next;
        try { await _settingsService.SaveConfirmedAsync(_settings); }
        catch { _settings.SavedThemes = original; throw; }
        RaisePropertyChanged(nameof(SavedThemes));
    }
}
