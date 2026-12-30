using System.Text.Json;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Infrastructure;

namespace DynamicIsland.Windows.Services;

public sealed class SettingsService(LoggingService log)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly Infrastructure.OrderedBackgroundWork _writes = new();
    private static WorkspaceNoteCommit? _pendingNotes;
    private readonly string _directory = DynamicIsland.Windows.Infrastructure.AppDataPaths.Root;

    public string SettingsPath => Path.Combine(_directory, "settings.json");

    public async Task<AppSettings> LoadAsync()
    {
        Directory.CreateDirectory(_directory);
        if (!File.Exists(SettingsPath)) return new AppSettings { FollowActiveScreen = true };

        try
        {
            await using var stream = File.OpenRead(SettingsPath);
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions)
                ?? new AppSettings();
            Normalize(settings);
            return settings;
        }
        catch (Exception ex)
        {
            try
            {
                var backup = Path.Combine(_directory,
                    $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                File.Move(SettingsPath, backup, true);
            }
            catch { }
            log.Error("Settings were invalid and defaults were restored", ex);
            var defaults = new AppSettings();
            await SaveAsync(defaults);
            return defaults;
        }
    }

    public AppSettings LoadSynchronously()
    {
        Directory.CreateDirectory(_directory);
        if (!File.Exists(SettingsPath)) return new AppSettings { FollowActiveScreen = true };

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions)
                ?? new AppSettings();
            Normalize(settings);
            return settings;
        }
        catch (Exception ex)
        {
            log.Error("Synchronous settings fallback failed; defaults were restored", ex);
            return new AppSettings();
        }
    }

    public Task SaveAsync(AppSettings settings) => QueueSave(settings, confirm: false);

    internal Task SaveConfirmedAsync(AppSettings settings) => QueueSave(settings, confirm: true);

    private Task QueueSave(AppSettings settings, bool confirm)
    {
        Normalize(settings);
        // Capture mutable UI-owned preferences before scheduling file work.
        try
        {
            lock (_writes)
            {
                var snapshot = JsonSerializer.SerializeToUtf8Bytes(settings.ForPersistence(), JsonOptions);
                if (_pendingNotes is not { } pending || !pending.AppliesTo(settings.CapturedNotes))
                    return _writes.Enqueue(() => SaveSnapshotAsync(snapshot, confirm));

                // A preference changed while a note was being saved. Keep that preference either
                // way, but include the staged notes list only if the preceding write succeeds.
                var staged = settings.Clone();
                staged.CapturedNotes = pending.Proposed;
                var alternate = JsonSerializer.SerializeToUtf8Bytes(staged.ForPersistence(), JsonOptions);
                return _writes.Enqueue(() => SaveSnapshotAsync(pending.ChooseSnapshot(snapshot, alternate), confirm));
            }
        }
        catch (Exception ex)
        {
            log.Error("Unable to save settings", ex);
            if (confirm) throw;
            return Task.CompletedTask;
        }
    }

    public Task FlushAsync() => _writes.FlushAsync();

    internal async Task SaveWorkspaceNotesAsync(AppSettings settings, List<CapturedNote> notes)
    {
        WorkspaceNoteCommit pending;
        Task write;
        lock (_writes)
        {
            if (_pendingNotes is not null) throw new InvalidOperationException("A note is still saving. Try again shortly.");
            var staged = settings.Clone();
            staged.CapturedNotes = notes;
            Normalize(staged);
            var snapshot = JsonSerializer.SerializeToUtf8Bytes(staged.ForPersistence(), JsonOptions);
            pending = new WorkspaceNoteCommit(settings.CapturedNotes, notes);
            write = _writes.Enqueue(() => pending.WriteAsync(() => SaveSnapshotAsync(snapshot, confirm: true)));
            _pendingNotes = pending;
        }
        await write;
        lock (_writes)
        {
            _pendingNotes = null;
            settings.CapturedNotes = pending.Confirm(settings.CapturedNotes);
        }
    }

    private async Task SaveSnapshotAsync(byte[] snapshot, bool confirm = false)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            var temporary = SettingsPath + ".tmp";
            if (confirm)
            {
                await WorkspaceNoteCommit.ReplaceFileAsync(SettingsPath, snapshot).ConfigureAwait(false);
                return;
            }
            await File.WriteAllBytesAsync(temporary, snapshot).ConfigureAwait(false);
            File.Move(temporary, SettingsPath, true);
        }
        catch (Exception ex)
        {
            log.Error("Unable to save settings", ex);
            if (confirm) throw;
        }
    }

    private static void Normalize(AppSettings settings)
    {
        var previousSchema = settings.SchemaVersion;
        settings.AlbumBackdropIntensity = Math.Clamp(settings.AlbumBackdropIntensity, 0, 100);
        settings.SavedThemes = (settings.SavedThemes ?? []).Where(t => t != null &&
            !string.IsNullOrWhiteSpace(t.Name) && Enum.IsDefined(t.Theme) &&
            ThemeColor.TryParse(t.Surface, out _) && ThemeColor.TryParse(t.Accent, out _) &&
            (string.IsNullOrEmpty(t.Text) || ThemeColor.TryParse(t.Text, out _))).ToList();
        if (previousSchema < 16 && settings.Theme is ThemeMode.System or ThemeMode.Dark) settings.Theme = ThemeMode.Graphite;
        if (previousSchema < 4 && settings.QMaxResponseTokens == 1200)
            settings.QMaxResponseTokens = 8192;
        if (previousSchema < 6)
            settings.ShowIslandInScreenshots = false;
        if (previousSchema < 10)
            settings.QAutoExpandIsland = true;
        if (previousSchema < 12)
            settings.RealAudioSpectrum = true;
        if (previousSchema < 13 && settings.NotificationPollSeconds == 4) settings.NotificationPollSeconds = 1;
        settings.PaletteFavorites = (settings.PaletteFavorites ?? []).Where(x => Enum.TryParse<Infrastructure.CommandPalette.PaletteCommand>(x, out _)).Distinct().ToList();
        settings.PaletteRecents = (settings.PaletteRecents ?? []).Where(x => Enum.TryParse<Infrastructure.CommandPalette.PaletteCommand>(x, out _)).Distinct().Take(10).ToList();
        settings.VoiceName ??= "";
        settings.AssistantWakeSensitivity = settings.AssistantWakeSensitivity?.ToLowerInvariant() is "high" or "low"
            ? settings.AssistantWakeSensitivity.ToLowerInvariant() : "normal";
        settings.WakeConfidenceThreshold = Math.Clamp(double.IsFinite(settings.WakeConfidenceThreshold) ? settings.WakeConfidenceThreshold : .86, .80, .97);
        settings.WakeCooldownSeconds = Math.Clamp(double.IsFinite(settings.WakeCooldownSeconds) ? settings.WakeCooldownSeconds : 4, 1, 15);
        if (settings.WakeVoiceProfile is not null && !settings.WakeVoiceProfile.IsValid) settings.WakeVoiceProfile = null;
        settings.IslandScreenshotHistoryLimit = Math.Clamp(settings.IslandScreenshotHistoryLimit, 1, 30);
        settings.GoogleSearchLanguage = Infrastructure.CommandPalette.GoogleSearch.NormalizeLanguage(settings.GoogleSearchLanguage);
        // Only migrate the old stock floating shape. Leave custom sizes and notch profiles alone.
        if (previousSchema < 17 && !settings.TopNotchMode && settings.IslandSize == IslandSize.Normal &&
            settings.IslandWidth == 230 && settings.IslandHeight == 62 && settings.IslandCornerRadius == 22)
            settings.IslandHeight = AppSettings.DefaultIslandHeight;
        if (previousSchema < 18)
        {
            var single = string.IsNullOrWhiteSpace(settings.FlowHoldKey);
            settings.FlowAlternateToggleKey = single && settings.FlowToggleKey == "Ctrl+Alt+F8" ? "" : settings.FlowToggleKey;
            settings.FlowAlternateEditKey = single && settings.FlowEditKey == "Ctrl+Alt+F9" ? "" : settings.FlowEditKey;
            settings.FlowAlternateWriteKey = single && settings.FlowWriteKey == "Ctrl+Alt+F10" ? "" : settings.FlowWriteKey;
            if (single && settings.FlowToggleKey == "Ctrl+Alt+F8") settings.FlowDoubleTap = true;
        }
        settings.SchemaVersion = Math.Max(18, settings.SchemaVersion);
        settings.NotificationPollSeconds = Math.Clamp(double.IsFinite(settings.NotificationPollSeconds) ? settings.NotificationPollSeconds : 1, 0.1, 30);
        settings.MediaPollMilliseconds = Math.Clamp(settings.MediaPollMilliseconds, 100, 3000);
        settings.AudioPollMilliseconds = Math.Clamp(settings.AudioPollMilliseconds, 100, 3000);
        settings.SystemMonitorPollMilliseconds = Math.Clamp(settings.SystemMonitorPollMilliseconds, 200, 5000);
        settings.TimerPollMilliseconds = Math.Clamp(settings.TimerPollMilliseconds, 100, 2000);
        settings.ClockPollSeconds = Math.Clamp(settings.ClockPollSeconds, 1, 60);
        settings.WindowPollSeconds = Math.Clamp(settings.WindowPollSeconds, 1, 10);
        settings.ConnectivityPollSeconds = Math.Clamp(settings.ConnectivityPollSeconds, 1, 60);
        settings.BatteryPollSeconds = Math.Clamp(settings.BatteryPollSeconds, 1, 60);
        settings.PrivacyPollSeconds = Math.Clamp(settings.PrivacyPollSeconds, 1, 60);
        settings.ThemePollSeconds = Math.Clamp(settings.ThemePollSeconds, 1, 60);
        settings.AirPodsPollSeconds = Math.Clamp(settings.AirPodsPollSeconds, 1, 120);
        settings.CalendarPollMinutes = Math.Clamp(settings.CalendarPollMinutes, 1, 60);
        settings.StocksPollMinutes = Math.Clamp(settings.StocksPollMinutes, 1, 60);
        settings.WeatherPollMinutes = Math.Clamp(settings.WeatherPollMinutes, 1, 180);
        if (settings.PinnedActivity is not (IslandActivity.None or IslandActivity.Media or IslandActivity.Timer)) settings.PinnedActivity = IslandActivity.None;
        settings.SelectedMediaApp = string.IsNullOrWhiteSpace(settings.SelectedMediaApp)
            ? "Automatic" : settings.SelectedMediaApp;
        settings.CollapseDelayMilliseconds = Math.Clamp(settings.CollapseDelayMilliseconds, 100, 5000);
        if (!Enum.IsDefined(settings.Theme)) settings.Theme = ThemeMode.System;
        settings.CustomThemeColorHex = Infrastructure.ThemeColor.TryParse(settings.CustomThemeColorHex, out var themeColor)
            ? themeColor.Hex : Infrastructure.ThemePalette.DefaultCustomColor;
        if (!Enum.IsDefined(settings.IslandSize)) settings.IslandSize = IslandSize.Normal;
        if (!Enum.IsDefined(settings.IslandVisualMode)) settings.IslandVisualMode = IslandVisualMode.Apple;
        settings.IslandWidth = Math.Clamp(settings.IslandWidth, 72, 360);
        settings.IslandHeight = Math.Clamp(settings.IslandHeight, 38, 90);
        if (!Enum.IsDefined(settings.AnimationIntensity)) settings.AnimationIntensity = AnimationIntensity.Normal;
        settings.IslandOpeningSpeedPercent = Math.Clamp(settings.IslandOpeningSpeedPercent,
            AppSettings.MinimumIslandOpeningSpeedPercent, AppSettings.MaximumIslandOpeningSpeedPercent);
        if (!Enum.IsDefined(settings.DefaultPosition)) settings.DefaultPosition = PositionMode.TopCenter;
        if (settings.DefaultPosition == PositionMode.Manual &&
            (settings.ManualLeftPixels is null || settings.ManualTopPixels is null))
            settings.DefaultPosition = PositionMode.TopCenter;
        settings.InterfaceScale = Math.Clamp(settings.InterfaceScale, 70, 150);
        settings.ClockSize = Math.Clamp(settings.ClockSize, 60, 160);
        settings.DateSize = Math.Clamp(settings.DateSize, 60, 160);
        settings.BatterySize = Math.Clamp(settings.BatterySize, 60, 160);
        settings.MediaTitleSize = Math.Clamp(settings.MediaTitleSize, 60, 160);
        settings.MediaArtistSize = Math.Clamp(settings.MediaArtistSize, 60, 160);
        settings.VolumeSize = Math.Clamp(settings.VolumeSize, 60, 160);
        settings.CompactTextSize = Math.Clamp(settings.CompactTextSize, 60, 160);
        settings.AlbumCornerRadius = Math.Clamp(settings.AlbumCornerRadius, 0, 30);
        settings.IdleOpacityPercent = Math.Clamp(settings.IdleOpacityPercent, 20, 100);
        if (string.IsNullOrWhiteSpace(settings.AccentColorHex)) settings.AccentColorHex = "#5AA7FF";
        if (string.IsNullOrWhiteSpace(settings.FontFamilyName)) settings.FontFamilyName = "Segoe UI Variable Text";
        settings.IslandFontSizePercent = Math.Clamp(settings.IslandFontSizePercent,
            AppSettings.MinimumIslandFontSizePercent, AppSettings.MaximumIslandFontSizePercent);
        if (string.IsNullOrWhiteSpace(settings.ExpandedOrder)) settings.ExpandedOrder = "media,volume,status";
        settings.LowBatteryThreshold = Math.Clamp(settings.LowBatteryThreshold, 5, 50);
        settings.VolumeWarningThreshold = Math.Clamp(settings.VolumeWarningThreshold, 10, 100);
        settings.NotificationPollSeconds = Math.Clamp(double.IsFinite(settings.NotificationPollSeconds) ? settings.NotificationPollSeconds : 1, 0.1, 30);
        if (!Enum.IsDefined(settings.QCaptureMode)) settings.QCaptureMode = Models.QCaptureMode.ActiveWindow;
        settings.QSelectedProvider = string.IsNullOrWhiteSpace(settings.QSelectedProvider) ? "openai" : settings.QSelectedProvider.Trim();
        settings.QSelectedModel = string.IsNullOrWhiteSpace(settings.QSelectedModel) ? "gpt-4o-mini" : settings.QSelectedModel.Trim();
        settings.QOllamaBaseUrl = string.IsNullOrWhiteSpace(settings.QOllamaBaseUrl) ? "http://localhost:11434" : settings.QOllamaBaseUrl.TrimEnd('/');
        settings.QTimeoutSeconds = Math.Clamp(settings.QTimeoutSeconds, 10, 300);
        settings.QAutoCloseDelaySeconds = Math.Clamp(settings.QAutoCloseDelaySeconds, 1, 300);
        settings.QMaxResponseTokens = Math.Clamp(settings.QMaxResponseTokens, 2048, 32768);
        settings.QReasoningEffort = settings.QReasoningEffort?.Trim().ToLowerInvariant() switch
        {
              "none" or "minimal" or "low" or "medium" or "high" or "xhigh" or "max" or "ultra" => settings.QReasoningEffort.Trim().ToLowerInvariant(),
            _ => "auto"
        };
        settings.QProviderPreferences ??= new();
        settings.QProviderPreferences[settings.QSelectedProvider.ToLowerInvariant()] =
            new(settings.QSelectedModel, settings.QReasoningEffort);
        settings.QAskSystemPrompt ??= "";
        settings.QSaySystemPrompt ??= "";
        settings.QActivationHotkey = string.Equals(settings.QActivationHotkey, "Shift+A", StringComparison.OrdinalIgnoreCase)
            ? "Shift+A"
            : "Ctrl+Alt+Q";
        settings.QShortcuts ??= [];
        settings.QActivationKeys = QActivationPolicy.Resolve(settings.QActivationKeys, settings.QActivationHotkey);
        settings.QHotkeyShortcut ??= "";
        if (!string.IsNullOrWhiteSpace(settings.QHotkeyShortcut) &&
            !settings.QShortcuts.Any(shortcut => string.Equals(shortcut.Name, settings.QHotkeyShortcut, StringComparison.OrdinalIgnoreCase)))
            settings.QHotkeyShortcut = "";
        if (!Enum.IsDefined(settings.QuotePlacement)) settings.QuotePlacement = QuotePlacement.Off;
        if (!Enum.IsDefined(settings.QuoteRotation)) settings.QuoteRotation = QuoteRotation.EveryHour;
        settings.QuotesText ??= "";
        settings.QuoteDisplaySeconds = QuoteOptions.NormalizeDisplaySeconds(settings.QuoteDisplaySeconds);
        settings.QuoteSize = Math.Clamp(settings.QuoteSize, 60, 160);
    }

    public string PresetsDir => Path.Combine(_directory, "presets");
    private string PresetPath(string name) => Path.Combine(PresetsDir, SanitizeName(name) + ".json");
    private static string SanitizeName(string name) =>
        string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim();

    public IReadOnlyList<string> ListPresets()
    {
        try
        {
            if (!Directory.Exists(PresetsDir)) return [];
            return Directory.GetFiles(PresetsDir, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).OrderBy(n => n).ToList();
        }
        catch { return []; }
    }

    public async Task SavePresetAsync(AppSettings settings, string name)
    {
        Directory.CreateDirectory(PresetsDir);
        await ExportAsync(settings, PresetPath(name));
    }

    public Task<AppSettings?> LoadPresetAsync(string name) => ImportAsync(PresetPath(name));

    public void DeletePreset(string name)
    {
        try { var p = PresetPath(name); if (File.Exists(p)) File.Delete(p); }
        catch (Exception ex) { log.Error("Unable to delete preset", ex); }
    }

    /// <summary>Writes the current settings to an arbitrary file (for sharing/backup).</summary>
    public async Task ExportAsync(AppSettings settings, string path)
    {
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, settings, JsonOptions);
    }

    /// <summary>Reads settings from an arbitrary file. Returns null if it can't be parsed.</summary>
    public async Task<AppSettings?> ImportAsync(string path)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions);
            if (settings is null) return null;
            Normalize(settings);
            return settings;
        }
        catch (Exception ex) { log.Error("Unable to import settings", ex); return null; }
    }
}
