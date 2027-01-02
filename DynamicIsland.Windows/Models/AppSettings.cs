namespace DynamicIsland.Windows.Models;

public enum ThemeMode { System, Light, Dark, Custom, Graphite, OLED }
public enum NotificationFilter { All, Allowlist, Blocklist }
public enum IslandSize { Compact, Normal, Large }
public enum IslandVisualMode { Apple, Stats }
public enum AnimationIntensity { Reduced, Normal, Expressive }
public enum PositionMode { TopCenter, TopLeft, TopRight, Manual, MiddleLeft, Center, MiddleRight, BottomLeft, BottomCenter, BottomRight }
public enum QCaptureMode { ActiveWindow, ActiveMonitor }

public sealed record DisplayPlacement(int Width, int Height, double? Left, double? Top, bool Locked);

public sealed class AppSettings
{
    public IslandGlance PinnedGlance { get; set; }
    public List<TrayItem> DropTrayItems { get; set; } = [];
    public List<CapturedNote> CapturedNotes { get; set; } = [];
    public int SchemaVersion { get; set; } = 18;
    public bool LaunchOnStartup { get; set; }
    public bool AlwaysOnTop { get; set; } = true;
    public Dictionary<string,DisplayPlacement> DisplayPlacements { get; set; } = new();
    public bool LockPosition { get; set; }
    public bool TopNotchMode { get; set; }
    public bool ClickThroughWhenCompact { get; set; }
    public bool ExpandOnHover { get; set; } = true;
    public bool ShowMedia { get; set; } = true;
    public bool ShowAlbumArtInCompact { get; set; } = true;
    public int AlbumArtScale { get; set; } = 100; // % size of the album art / icon (70–130)
    public int ExpandedAlbumArtSize { get; set; } = 100; // % size of the album art in the expanded view (40–160)
    public int AlbumCornerRadius { get; set; } = 24; // 0 = square; 24 is the intended Apple-like squircle limit
    public bool ShowMediaProgressRing { get; set; } = true;
    public bool ShowSongTimeRemaining { get; set; } = true;
    public bool ScrollLongTitles { get; set; } = true; // marquee long media titles that don't fit
    public bool StackActivityBubbles { get; set; } = true;
    public bool FocusOnBreak { get; set; }
    public double FocusSessionDurationSeconds { get; set; }
    public bool ShowTimerRing { get; set; } = true;
    public bool ShowVolume { get; set; } = true;
    public bool ShowBattery { get; set; } = true;
    public bool ShowClock { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool ShowCompactDate { get; set; }
    public bool CapsLockNotifications { get; set; } = true;
    public bool NumLockNotifications { get; set; } = true;
    public bool WakeListeningEnabled { get; set; }
    /// <summary>"high", "normal", or "low": how readily the Whisper wake detector reacts to "Hey Sutra".</summary>
    public string AssistantWakeSensitivity { get; set; } = "normal";
    public WakeVoiceProfile? WakeVoiceProfile { get; set; }
    public double WakeConfidenceThreshold { get; set; } = .86;
    public double WakeCooldownSeconds { get; set; } = 4;
    public bool WakeRequireTraining { get; set; }
    public bool VoiceReadAloud { get; set; } = true;
    /// <summary>Voice turns play in the compact island (the voice orb) instead of opening the chat panel.</summary>
    public bool CompactVoiceMode { get; set; } = Infrastructure.CompactVoicePolicy.DefaultEnabled;
    public string VoiceName { get; set; } = "";
    public bool PalettePinsInitialized { get; set; }
    public List<string> PaletteRecentQueries { get; set; } = [];
    public List<string> PaletteFavorites { get; set; } = [];
    public List<string> PaletteRecents { get; set; } = [];
    public bool GoogleSearchEnabled { get; set; } = true;
    public bool GoogleSearchOpenHomepageWhenEmpty { get; set; } = true;
    public bool GoogleSearchSafeSearch { get; set; }
    public string GoogleSearchLanguage { get; set; } = "auto";
    public bool ShowTimerAlarm { get; set; } = true;
    public bool FocusModeEnabled { get; set; }
    public DateTimeOffset? FocusSessionEndsAt { get; set; }
    public bool FocusSessionRestoreEnabled { get; set; }
    public IslandActivity PinnedActivity { get; set; } = IslandActivity.None;
    public Guid? PinnedTimerId { get; set; }
    public bool NotificationHistoryEnabled { get; set; } = true;
    public bool Use24HourClock { get; set; }
    public bool ShowSeconds { get; set; }
    public ThemeMode Theme { get; set; } = ThemeMode.Graphite;
    public string CustomThemeColorHex { get; set; } = "#241C3C";
    public IslandSize IslandSize { get; set; } = IslandSize.Normal;
    public IslandVisualMode IslandVisualMode { get; set; } = IslandVisualMode.Apple;
    public int IslandCornerRadius { get; set; } = 22; // outer island corner radius in DIP (0–48)
    // Direct compact-island dimensions in DIPs. These supplement the simple size presets.
    public const int DefaultIslandWidth = 230;
    public const int DefaultIslandHeight = 44;
    public int IslandWidth { get; set; } = DefaultIslandWidth;
    public int IslandHeight { get; set; } = DefaultIslandHeight;
    public AnimationIntensity AnimationIntensity { get; set; } = AnimationIntensity.Normal;
    public const int MinimumIslandOpeningSpeedPercent = 50;
    public const int MaximumIslandOpeningSpeedPercent = 150;
    public int IslandOpeningSpeedPercent { get; set; } = 100;
    public PositionMode DefaultPosition { get; set; } = PositionMode.TopCenter;
    public string SelectedMediaApp { get; set; } = "Automatic";
    public bool DebugOverlay { get; set; }
    public bool DebugLogging { get; set; }
    // Exclude the Island from supported Windows screenshot and capture APIs by default.
    public bool ShowIslandInScreenshots { get; set; }
    public bool ShowInAltTab { get; set; }
    public int CollapseDelayMilliseconds { get; set; } = 200;
    public int TopOffset { get; set; } = 2; // vertical offset from the selected anchor (DIP)
    public int SideOffset { get; set; } // horizontal offset from the selected anchor (DIP)
    public double? ManualLeftPixels { get; set; }
    public double? ManualTopPixels { get; set; }
    public string? ManualMonitorDeviceName { get; set; }

    // Per-element size customisation. Each is a percentage of the element's default size; InterfaceScale
    // multiplies everything on top. (60–160 per element, 70–150 master — clamped in SettingsService.)
    public int InterfaceScale { get; set; } = 100;
    public int ClockSize { get; set; } = 100;
    public int DateSize { get; set; } = 100;
    public int BatterySize { get; set; } = 100;
    public int MediaTitleSize { get; set; } = 100;
    public int MediaArtistSize { get; set; } = 100;
    public int VolumeSize { get; set; } = 100;
    public int CompactTextSize { get; set; } = 100;

    // ===== Colours & font =====
    public bool UseCustomColors { get; set; }
    public string AccentColorHex { get; set; } = "#5AA7FF";
    public string TextColorHex { get; set; } = "";   // empty = follow theme
    public bool AdaptiveAccent { get; set; } = true; // pull accent from album art
    public bool AlbumBackdrop { get; set; } = true;
    public int AlbumBackdropIntensity { get; set; } = 100;
    public List<IslandAppearance> SavedThemes { get; set; } = [];
    public string FontFamilyName { get; set; } = "Segoe UI Variable Text";
    public const int MinimumIslandFontSizePercent = 80;
    public const int MaximumIslandFontSizePercent = 140;
    public int IslandFontSizePercent { get; set; } = 100;

    // ===== Behaviour =====
    public bool AlwaysExpanded { get; set; }
    public bool IdleDimming { get; set; }
    public int IdleOpacityPercent { get; set; } = 55;
    public bool AutoHideFullscreen { get; set; }
    public bool AutoGrowPill { get; set; } = true;   // pill resizes to fit content (no clipping)

    // ===== Position / monitor =====
    public string PreferredMonitor { get; set; } = ""; // empty = primary; or a device name
    public int OtherDisplays { get; set; }
    public bool FollowActiveScreen { get; set; }       // jump to the monitor with the foreground window

    // ===== Media =====
    public bool ClickArtOpensApp { get; set; } = true;

    // ===== Live activities =====
    public bool ShowWeather { get; set; }
    public string WeatherLocation { get; set; } = "";
    public bool WeatherFahrenheit { get; set; }
    public bool ShowSystemMonitor { get; set; }
    public bool ShowRamInCompact { get; set; } // show RAM usage on the collapsed (compact) island
    public bool RealAudioSpectrum { get; set; } = true;
    public bool ShowMusicVisualizer { get; set; } = true;
    public bool ShowEqualizerInCompact { get; set; } // show the live equalizer on the compact island while audio is playing
    public bool ShowConnectivity { get; set; } = true;

    // ===== Layout order (csv of: media,volume,status) =====
    public string ExpandedOrder { get; set; } = "media,volume,status";

    // ===== First run =====
    public bool HasOnboarded { get; set; }

    // ===== Quick launcher (newline-separated "Name|Path" entries) =====
    public List<string> SavedMedia { get; set; } = [];
    public string[] DashboardActions { get; set; } = ["Timer", "Workspace", "Assistant", "Screenshot"];
    public bool ShowQuickLaunch { get; set; }
    public string QuickLaunchItems { get; set; } = "";

    // ===== Countdown =====
    public bool ShowCountdown { get; set; }
    public string CountdownLabel { get; set; } = "";
    public string CountdownDate { get; set; } = ""; // yyyy-MM-dd
    public string CountdownArtworkPath { get; set; } = "";

    // ===== Quotes =====
    public QuotePlacement QuotePlacement { get; set; } = QuotePlacement.Off;
    // An explicit Static (zero) in an existing file still overrides this default.
    public QuoteRotation QuoteRotation { get; set; } = QuoteRotation.EveryHour;
    public string QuotesText { get; set; } = ""; // one quote per line, optional "| author" suffix
    public int QuoteSize { get; set; } = 100;
    public int QuoteDisplaySeconds { get; set; } // 0 = automatic reading time for timed quotes

    // ===== Stocks / crypto (csv of symbols, e.g. AAPL,MSFT,BTC-USD) =====
    public bool ShowStocks { get; set; }
    public string StockSymbols { get; set; } = "";

    // ===== World clocks (csv of IANA/Windows time-zone ids) =====
    public bool ShowWorldClocks { get; set; }
    public string WorldClockZones { get; set; } = "";

    // ===== Clipboard / notifications / calendar (Windows APIs; may be limited unpackaged) =====
    public bool ShowClipboard { get; set; }
    public bool RememberIslandScreenshots { get; set; } = true;
    public int IslandScreenshotHistoryLimit { get; set; } = 10;
    public bool ShowNotificationPreviews { get; set; }
    public bool ShowNotifications { get; set; }
    public double NotificationPollSeconds { get; set; } = 1;
    // Background refresh cadences. These stay independent so faster local state updates do not
    // force expensive network integrations to refresh at the same rate.
    public int MediaPollMilliseconds { get; set; } = 500;
    public int AudioPollMilliseconds { get; set; } = 400;
    public int SystemMonitorPollMilliseconds { get; set; } = 700;
    public int TimerPollMilliseconds { get; set; } = 500;
    public int ClockPollSeconds { get; set; } = 1;
    public int WindowPollSeconds { get; set; } = 1;
    public int ConnectivityPollSeconds { get; set; } = 2;
    public int BatteryPollSeconds { get; set; } = 2;
    public int PrivacyPollSeconds { get; set; } = 3;
    public int ThemePollSeconds { get; set; } = 5;
    public int AirPodsPollSeconds { get; set; } = 15;
    public int CalendarPollMinutes { get; set; } = 2;
    public int StocksPollMinutes { get; set; } = 3;
    public int WeatherPollMinutes { get; set; } = 30;
    public bool ShowNextMeeting { get; set; }
    // Notification mirroring filter: All shows every toast; Allowlist shows only listed apps; Blocklist hides them.
    public NotificationFilter NotificationFilterMode { get; set; } = NotificationFilter.All;
    public string NotificationAppFilter { get; set; } = ""; // comma-separated app display names (substring match)

    // ===== Privacy sensors (mic/camera in-use indicator) =====
    public bool ShowObsRecording { get; set; }
    public bool ShowPrivacyIndicators { get; set; } = true;

    // ===== Q visual assistant =====
    public bool QEnabled { get; set; } = true;
    public bool QWebSearchEnabled { get; set; }
    public bool QAutoExpandIsland { get; set; } = true;
    public bool QAutoCloseAfterResponse { get; set; }
    public int QAutoCloseDelaySeconds { get; set; } = 10;
    public string QSelectedProvider { get; set; } = "openai";
    public string QSelectedModel { get; set; } = "gpt-6-luna";
    public Dictionary<string, QProviderPreference> QProviderPreferences { get; set; } = new();
    public bool QCompareEnabled { get; set; }
    public string QCompareProvider { get; set; } = "gemini";
    public string QCompareModel { get; set; } = "";
    public string QCompareReasoningEffort { get; set; } = "auto";
    public bool QAskAllDisplays { get; set; } = true;
    public QCaptureMode QCaptureMode { get; set; } = QCaptureMode.ActiveWindow;
    public bool QIncludeScreenImage { get; set; } = true;
    public string QOllamaBaseUrl { get; set; } = "http://localhost:11434";
    public int QTimeoutSeconds { get; set; } = 90;
    public int QMaxResponseTokens { get; set; } = 8192;
    public string QReasoningEffort { get; set; } = "auto";
    public string QAskSystemPrompt { get; set; } = "";
    public string QSaySystemPrompt { get; set; } = "";
    // Global shortcut used to open Q. Ctrl+Alt+Q remains the compatibility default.
    public string QActivationHotkey { get; set; } = "Ctrl+Alt+Q";
    // Global shortcut that opens the command palette. Customisable in Settings → Advanced.
    public string CommandPaletteHotkey { get; set; } = "Ctrl+Alt+K";
    public string ScreenshotHotkey { get; set; } = "Ctrl+Alt+S";
    // Null migrates the former single choice; zero intentionally disables every shortcut.
    public QActivationShortcuts? QActivationKeys { get; set; }
    public List<QShortcut> QShortcuts { get; set; } = [];
    // Empty means Ctrl+Alt+Q opens Q without automatically submitting a quick shortcut.
    public string QHotkeyShortcut { get; set; } = "";
    public bool QDisclosureAccepted { get; set; }

    // ===== Sutra Flow (push-to-talk dictation) =====
    public bool FlowWarm { get; set; } = true;
    public bool FlowLock { get; set; } = true;
    public bool FlowDoubleTap { get; set; } = true;
    public bool FlowBar { get; set; } = false;
    public bool FlowPartial { get; set; } = true;
    // Older profiles used FlowPartial for both gestures. Inherit it until either preference changes.
    public bool? FlowHandsFreePreview { get; set; }
    public bool FlowHistory { get; set; } = false;
    public int FlowSilence { get; set; } = 0;
    public int FlowLimit { get; set; } = 180;
    public int FlowRetention { get; set; } = 30;
    public string FlowModel { get; set; } = "Automatic";
    public string FlowCustomSize { get; set; } = "base";
    public bool FlowQuantized { get; set; } = true;
    public bool FlowPowerAware { get; set; } = true;
    public bool FlowRetry { get; set; } = true;
    public bool FlowDenoise { get; set; } = true;
    public bool FlowContext { get; set; }
    public Dictionary<string,int> FlowCorrectionCounts { get; set; } = new();
    public bool FlowAskBeforeEdit { get; set; }
    public Dictionary<string,string> KeyboardBindings { get; set; } = new();
    public bool FlowCompare { get; set; }
    public string FlowBackend { get; set; } = "CPU";
    public List<SpeechTest> FlowSpeedTests { get; set; } = [];
    public string FlowCalibrated { get; set; } = "";
    public string FlowCalibrationKey { get; set; } = "";
    public string FlowProfile { get; set; } = "Automatic";
    public string FlowProfiles { get; set; } = "";
    public string FlowSnippets { get; set; } = "";
    public string FlowReplacements { get; set; } = "";
    public string FlowAppTerms { get; set; } = "";
    public string FlowExcluded { get; set; } = "";
    // Leave the 1.6 bindings intact for users returning to an earlier executable.
    public string FlowToggleKey { get; set; } = "Ctrl+Alt+F8";
    public string FlowEditKey { get; set; } = "Ctrl+Alt+F9";
    public string FlowWriteKey { get; set; } = "Ctrl+Alt+F10";
    public string FlowAlternateToggleKey { get; set; } = "";
    public string FlowAlternateEditKey { get; set; } = "";
    public string FlowAlternateWriteKey { get; set; } = "";
    public bool FlowWritingPreview { get; set; } = true;
    public string FlowActionKey { get; set; } = "Ctrl+Alt+F11";
    public string FlowHoldKey { get; set; } = "";
    public bool FlowQuickClean { get; set; } = true;
    public string FlowLearned { get; set; } = "";
    public bool FlowEnabled { get; set; } = true;
    public Services.Flow.FlowCleanupMode FlowCleanup { get; set; } = Services.Flow.FlowCleanupMode.Basic;
    /// <summary>Provider for AI cleanup; empty means use the Sutra Assistant's provider.</summary>
    public string FlowAiProvider { get; set; } = "";
    /// <summary>Model for AI cleanup; empty means the Assistant's model (same provider) or the provider's default.</summary>
    public string FlowAiModel { get; set; } = "";
    /// <summary>Reasoning effort for AI cleanup; sent only when the provider and model support it, otherwise auto.</summary>
    public string FlowAiEffort { get; set; } = "low";
    /// <summary>Push-to-talk key: RightCtrl, RightAlt or RightShift.</summary>
    public string FlowPushKey { get; set; } = "RightCtrl";
    /// <summary>Microphone name as Windows lists it; empty follows the Windows default input.</summary>
    public string FlowMicrophone { get; set; } = "";
    /// <summary>Whisper language code ("en", "auto", "es", ...). Anything but English uses the multilingual model.</summary>
    public string FlowLanguage { get; set; } = "en";
    /// <summary>Soft start and stop sounds.</summary>
    public bool FlowSounds { get; set; } = true;
    /// <summary>Automatic punctuation, capitals and lists. Off keeps only what you say out loud.</summary>
    public bool FlowSmartFormatting { get; set; } = true;
    /// <summary>Show "Dictating with Sutra Flow" on the island while listening.</summary>
    public bool FlowCreatorMode { get; set; }
    /// <summary>Words you retype right after a paste are added to the vocabulary.</summary>
    public bool FlowAutoDictionary { get; set; }
    /// <summary>In code editors: spoken casing ("camel case user id") and identifier-aware AI cleanup.</summary>
    public bool FlowCodeVariables { get; set; } = true;
    /// <summary>In Cursor and Windsurf: "at index dot tsx" becomes @index.tsx.</summary>
    public bool FlowFileTagging { get; set; } = true;
    /// <summary>Expressive mode: keep uhs, ohs, hmms and drawn-out sounds instead of cleaning them away.</summary>
    public bool FlowExpressive { get; set; }
    /// <summary>Turn other apps' audio down while Flow is listening.</summary>
    public bool FlowDuckAudio { get; set; } = true;
    /// <summary>How loud other apps stay while Flow listens, as a percent of their volume.</summary>
    public int FlowDuckPercent { get; set; } = 10;
    // Names and terms Whisper and the cleanup should spell exactly as written.
    public List<string> FlowVocabulary { get; set; } = [];
    public long FlowWordsDictated { get; set; }

    // ===== Battery warnings =====
    public bool ShowBatteryTime { get; set; }
    public bool LowBatteryWarning { get; set; } = true;
    public int LowBatteryThreshold { get; set; } = 15;

    // ===== Volume warning =====
    public bool VolumeWarningEnabled { get; set; } = true;
    public int VolumeWarningThreshold { get; set; } = 60;

    internal IslandAppearance? AppearanceBeforePreview {get;set;}
    internal AppSettings ForPersistence()
    {
        if(AppearanceBeforePreview is not {} original)return this;
        var snapshot=Clone();
        original.Apply(snapshot);
        snapshot.AppearanceBeforePreview=null;
        return snapshot;
    }
    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    /// <summary>Resets every setting on this instance back to its default value (in place, so existing
    /// references held by the view-models keep pointing at the same object).</summary>
    public void ResetToDefaults() => CopyFrom(new AppSettings());

    /// <summary>Copies every read/write property from <paramref name="other"/> into this instance.</summary>
    public void CopyFrom(AppSettings other)
    {
        foreach (var property in typeof(AppSettings).GetProperties())
            if (property is { CanRead: true, CanWrite: true })
                property.SetValue(this, property.GetValue(other));
    }
}
