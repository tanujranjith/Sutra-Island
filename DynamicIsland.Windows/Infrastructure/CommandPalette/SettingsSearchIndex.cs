namespace DynamicIsland.Windows.Infrastructure.CommandPalette;

public sealed record SettingSearchEntry(string Property, string Name, string Description);
public static class SettingsSearchIndex
{
    public static readonly SettingSearchEntry[] All =
    [
        new("ShowClock", "Clock", "Show the local time in the island"),
        new("ShowDate", "Date", "Show the date in the expanded island"),
        new("ShowCompactDate", "Compact date", "Show the date beneath the compact clock"),
        new("CapsLockNotifications", "Caps Lock notifications", "Show lock-key feedback"),
        new("NumLockNotifications", "Num Lock notifications", "Show lock-key feedback"),
        new("WakeListeningEnabled", "Hey Sutra wake listening", "Enable local microphone wake detection"),
        new("WakeSensitivity", "Wake sensitivity", "How readily Sutra Assistant reacts to Hey Sutra"),
        new("TrainWakeCommand", "Train Hey Sutra", "Record five local wake phrase examples to reduce accidental activations"),
        new("WakeConfidenceThreshold", "Windows wake recognition confidence", "Adjust Windows speech recognition confidence to reject accidental sounds"),
        new("WakeCooldownSeconds", "Wake cooldown", "Minimum seconds between accepted wake phrases"),
        new("WakeRequireTraining", "Require voice training", "Wait for a saved voice profile before wake listening"),
        new("RememberIslandScreenshots", "Remember Island screenshots", "Keep copied captures in session clipboard history"),
        new("IslandScreenshotHistoryLimit", "Screenshot history limit", "Choose the maximum captures retained in memory"),
        new("VoiceReadAloud", "Read voice replies aloud", "Speak replies to voice questions"),
        new("CompactVoiceMode", "Compact voice mode", "Voice turns stay in the compact island instead of the chat panel"),
        new("VoiceName", "Assistant voice", "Choose a local voice"),
        new("IslandUpdateButton", "App updates", "Check for updates or install a new version of Sutra Island"),
        new("QApiKey", "Provider API keys", "Manage saved API keys for Sutra Assistant and Flow cleanup"),
        new("QSelectedProvider", "Assistant provider", "Choose an AI service or local model"),
        new("QSelectedModel", "Assistant model", "Choose the model for chat"),
        new("QIncludeScreenImage", "Screen images", "Include an image when screen help is requested"),
        new("QWebSearchEnabled", "Automatic web search", "Enable web search so Sutra can look up current information in chat and voice"),
        new("QEnabled", "Enable Sutra Assistant", "Chat and screen help"),
        new("ShowNotifications", "Windows notifications", "Mirror Windows notification banners"),
        new("NotificationPollSeconds", "Notification recovery interval", "Seconds between recovery snapshots"),
        new("MediaPollMilliseconds", "Media polling rate", "Playback update interval in milliseconds"),
        new("ClockPollSeconds", "Clock polling rate", "Clock, date, and world clock refresh interval in seconds"),
        new("WindowPollSeconds", "Window and screen polling rate", "Fullscreen, display, and window health check interval in seconds"),
        new("ConnectivityPollSeconds", "Connectivity polling rate", "Wi-Fi status check interval in seconds"),
        new("AudioPollMilliseconds", "Audio polling rate", "Audio session update interval in milliseconds"),
        new("SystemMonitorPollMilliseconds", "System monitor polling rate", "CPU, memory, and network update interval in milliseconds"),
        new("TimerPollMilliseconds", "Timer and alarm polling rate", "Timer progress and alarm check interval in milliseconds"),
        new("BatteryPollSeconds", "Battery polling rate", "Battery status refresh interval in seconds"),
        new("PrivacyPollSeconds", "Privacy indicator polling rate", "Camera and microphone status interval in seconds"),
        new("ThemePollSeconds", "Theme polling rate", "Windows theme change check interval in seconds"),
        new("AirPodsPollSeconds", "AirPods polling rate", "Paired device connection check interval in seconds"),
        new("CalendarPollMinutes", "Calendar polling rate", "Meeting refresh interval in minutes"),
        new("StocksPollMinutes", "Stocks polling rate", "Quote refresh interval in minutes"),
        new("WeatherPollMinutes", "Weather polling rate", "Forecast refresh interval in minutes"),
        new("ShowClipboard", "Clipboard history", "Enable Windows clipboard integration"),
        new("ShowWeather", "Weather", "Show current conditions"),
        new("ShowNextMeeting", "Calendar meetings", "Show upcoming meetings"),
        new("ShowPrivacyIndicators", "Privacy indicators", "Show microphone and camera activity"),
        new("ShowMedia", "Media", "Show the active music and video session"),
        new("ShowAlbumArtInCompact", "Compact album artwork", "Show album art in the compact island"),
        new("ShowVolume", "Show volume in island", "Show or hide the island's system audio controls"),
        new("ShowBattery", "Battery", "Show battery level and charging"),
        new("ShowSystemMonitor", "System monitor", "Show RAM and network activity"),
        new("RealAudioSpectrum", "Audio spectrum", "Use real loopback audio for the equalizer"),
        new("Theme", "Theme", "Choose OLED black, Graphite, system, light, dark or custom colors"),
        new("AnimationIntensity", "Animation intensity", "Normal, expressive, or reduced motion"),
        new("IslandOpeningSpeedPercent", "Island opening speed", "Adjust how fast the main island expands"),
        new("ApplyIslandPresetCommand", "Pill and shape presets", "Restore the default collapsed island or choose Minimal, Balanced or Roomy"),
        new("Enabled", "Sutra Flow", "Enable or disable push-to-talk dictation"),
        new("FlowToggleKey", "Hands-free shortcut", "Sutra Flow toggle dictation"),
        new("FlowEditKey", "Edit selection", "Sutra Flow voice command mode"),
        new("FlowWriteKey", "Write for me", "Sutra Flow generate writing"),
        new("FlowActionKey", "Island action", "Sutra Flow local controls"),
        new("FlowHistory", "Private history", "Recent Sutra Flow transcripts"),
        new("FlowAppTerms", "Prioritize words by app", "Sutra Flow vocabulary for individual apps"),
        new("FlowProfiles", "Writing style by app", "Choose an app and writing style"),
        new("FlowReplacements", "Preferred spelling", "Correct words after dictation"),
        new("FlowExcluded", "Excluded apps", "Skip dictation in selected apps"),
        new("FlowSnippets", "Snippets", "Sutra Flow reusable text"),
        new("FlowPartial", "Hold-to-talk preview", "Sutra Flow dictation live preview partial transcription"),
        new("FlowHandsFreePreview", "Hands-free preview", "Sutra Flow double-tap live transcription"),
        new("FlowProfile", "Writing style", "Sutra Flow app profiles"),
        new("FlowModel", "Whisper size", "Sutra Flow performance"),
        new("PushKey", "Sutra Flow push-to-talk key", "Choose a shortcut for dictation"),
        new("Microphone", "Sutra Flow microphone", "Choose the dictation input device"),
        new("Language", "Sutra Flow language", "Choose the speech recognition language"),
        new("Cleanup", "Sutra Flow cleanup", "Choose basic or AI cleanup for dictation"),
        new("Vocabulary", "Sutra Flow vocabulary", "Teach dictation names and spellings"),
        new("AutoDictionary", "Sutra Flow dictionary", "Learn corrected words automatically"),
        new("DuckAudio", "Sutra Flow audio ducking", "Lower other audio while dictating"),
        new("SmartFormatting", "Sutra Flow smart formatting", "Format dictated text"),
        new("AiProvider", "Sutra Flow AI provider", "Choose which service cleans up dictation"),
        new("AiModel", "Sutra Flow AI model", "Choose the model for dictation cleanup"),
        new("CreatorMode", "Sutra Flow creator mode", "Show the creator label during dictation"),
        new("CopyHeldTextCommand", "Recover undelivered dictation", "Copy Sutra Flow text after a failed paste"),
        new("DownloadModelCommand", "Sutra Flow speech model", "Download Whisper for local transcription"),
        new("IslandWidth", "Island width", "Compact island size in DIPs"),
        new("IslandHeight", "Island height", "Compact island size in DIPs"),
        new("TopNotchMode", "Mac notch mode", "Anchor to the top center of the display with curved MacBook notch shoulders"),
        new("DefaultPosition", "Island position", "Screen placement and anchoring"),
        new("KeyboardShortcuts", "Keyboard shortcuts", "Change hotkeys for the Island, command palette, screenshots, dictation and Assistant"),
        new("AskBeforeEdit", "Ask before sending selected text", "Sutra Flow editing privacy"),
        new("GoogleSearchEnabled", "Google search in command palette", "Search the web with your default browser"),
        new("GoogleSearchOpenHomepageWhenEmpty", "Open Google without a query", "Open the Google homepage when no search text is entered"),
        new("GoogleSearchSafeSearch", "Google SafeSearch", "Filter explicit search results"),
        new("GoogleSearchLanguage", "Google results language", "Choose a language for Google search results"),
        new("ExpandOnHover", "Expand on hover", "Open the island when the pointer enters"),
        new("LaunchOnStartup", "Launch on startup", "Start with Windows"),
        new("AlwaysOnTop", "Always on top", "Keep the island above other windows"),
        new("DebugLogging", "Debug logging", "Record integration and performance diagnostics"),
        new("Use24HourClock", "24-hour clock", "Choose the time format"),
        new("ShowSeconds", "Clock seconds", "Show seconds in the clock")
,
        new("IsDropDownOpen", "Island content", "Choose what appears in the island."),
        new("ShowTimerAlarm", "Timer & alarm", "Open this island preference"),
        new("ShowRamInCompact", "RAM in compact view", "Keep memory usage visible while the island is collapsed."),
        new("ShowEqualizerInCompact", "Equalizer in compact view", "Show animated audio bars while the island is collapsed and audio is playing."),
        new("IslandVisualMode", "Island style", "Apple is clean and minimal; Stats keeps more live information visible."),
        new("IslandSize", "Island size", "Open this island preference"),
        new("IslandCornerRadius", "Corner radius", "Open this island preference"),
        new("InterfaceScale", "Interface scale", "Open this island preference"),
        new("FontFamilyName", "Font", "Open this island preference"),
        new("IslandFontSizePercent", "Island font size", "Adjust the size of island text for any font"),
        new("AdaptiveAccent", "Adaptive accent", "Pull the accent colour from current album art."),
        new("AlbumBackdrop", "Album backdrop", "Blur album colors behind the expanded player. Compact stays untinted."),
        new("UseCustomColors", "Use custom colours", "Open this island preference"),
        new("AccentColorHex", "Accent colour", "Open this island preference"),
        new("TextColorHex", "Text colour", "Open this island preference"),
        new("AlbumArtSize", "Compact size", "Open this island preference"),
        new("ExpandedAlbumArtSize", "Expanded size", "Open this island preference"),
        new("AlbumCornerRadius", "Corner radius", "Open this island preference"),
        new("SideOffset", "Side offset", "Open this island preference"),
        new("TopOffset", "Top / bottom offset", "Open this island preference"),
        new("PreferredMonitor", "Preferred monitor", "Open this island preference"),
        new("FollowActiveScreen", "Follow active screen", "Open this island preference"),
        new("LockPosition", "Lock position", "Open this island preference"),
        new("WeatherLocation", "Location", "City name or location used by the weather service."),
        new("WeatherFahrenheit", "Use Fahrenheit", "Open this island preference"),
        new("ShowMusicVisualizer", "Music visualizer", "Show animated bars that react to playback in the expanded island."),
        new("ShowConnectivity", "Wi-Fi", "Open this island preference"),
        new("QuotesText", "Your quotes", "Edit the list of quotes and optional authors"),
        new("QuotePlacement", "Quote placement", "Turn quotes off or show them in the compact Island, expanded Island or both"),
        new("QuoteRotation", "Quote rotation", "Keep quotes static, rotate on expansion or set a timed interval from every minute to hourly"),
        new("QuoteDisplaySeconds", "Quote reading time", "Set the display duration for timed quotes to automatic or a fixed number of seconds"),
        new("QuoteSize", "Quote text size", "Change the font size of your quotes and their authors"),
        new("ShowStocks", "Stocks and crypto", "Open this island preference"),
        new("StockSymbols", "Stock watchlist", "Add or remove ticker symbols"),
        new("ShowWorldClocks", "World clocks", "Open this island preference"),
        new("WorldClockZones", "World clocks", "Choose time zones"),
        new("ShowCountdown", "Countdown", "Open this island preference"),
        new("CountdownLabel", "Countdown label", "Open this island preference"),
        new("CountdownDate", "Countdown date", "Open this island preference"),
        new("CountdownArtworkPath", "Countdown artwork", "Choose an optional local event image"),
        new("NotificationHistoryEnabled", "Notification history", "Open this island preference"),
        new("NotificationFilterMode", "Notification filter", "Open this island preference"),
        new("NotificationAppFilter", "Notification apps", "Choose which app names to filter"),
        new("AssistantCustomLabel", "Custom Assistant shortcut", "Assign or clear a keyboard shortcut to open Sutra Assistant."),
        new("QCtrlAltQ", "Sutra Assistant activation shortcuts", "Enable any combination. Each shortcut runs the same Sutra Assistant action."),
        new("QShiftA", "Sutra Assistant activation shortcuts", "Enable any combination. Each shortcut runs the same Sutra Assistant action."),
        new("QAutoExpandIsland", "Auto-expand island for Sutra Assistant", "Expand the island automatically when the Sutra Assistant shortcut or Sutra Assistant action is used."),
        new("QAutoCloseAfterResponse", "Auto-close Sutra Assistant after response", "Close the Sutra Assistant session automatically after a response finishes."),
        new("QAutoCloseDelaySeconds", "Sutra Assistant auto-close delay", "How long to keep the completed response visible before closing Sutra Assistant."),
        new("QHotkeyShortcut", "Hotkey quick action", "Optionally run a Sutra Assistant quick shortcut immediately after the selected Sutra Assistant shortcut opens and captures the screen."),
        new("QReasoningEffort", "Reasoning effort", "Auto uses the provider default; explicit values are sent when supported by the selected model."),
        new("QAskAllDisplays", "Ask Screen on all displays", "Multi-monitor capture with the active display prioritized"),
        new("QCaptureMode", "Capture source", "Open this island preference"),
        new("QOllamaBaseUrl", "Ollama base URL", "Open this island preference"),
        new("QAskSystemPrompt", "Ask instructions", "Optional instructions added after Sutra Assistant\u2019s built-in Ask behavior."),
        new("QSaySystemPrompt", "Say instructions", "Optional instructions added after Sutra Assistant\u2019s built-in Say behavior."),
        new("Name", "Listen for \u201cHey Sutra\u201d", "Opt in to local wake detection. Say \u201cHey Sutra\u201d and your question, in one breath or after the dots appear. Uses Sutra Flow\u2019s on-device Whisper model; until it has downloaded, Windows speech recognition is used."),
        new("Prompt", "Listen for \u201cHey Sutra\u201d", "Opt in to local wake detection. Say \u201cHey Sutra\u201d and your question, in one breath or after the dots appear. Uses Sutra Flow\u2019s on-device Whisper model; until it has downloaded, Windows speech recognition is used."),
        new("QTimeoutSeconds", "Timeout seconds", "Open this island preference"),
        new("QMaxResponseTokens", "Maximum response tokens", "Includes hidden reasoning tokens. Default: 8,192."),
        new("ClickThroughWhenCompact", "Click-through when compact", "Open this island preference"),
        new("AlwaysExpanded", "Always expanded", "Open this island preference"),
        new("AutoGrowPill", "Auto-grow to fit content", "Open this island preference"),
        new("AutoHideFullscreen", "Hide in fullscreen", "Temporarily hide over fullscreen apps and games."),
        new("SelectedMediaApp", "Preferred media app", "Open this island preference"),
        new("ShowMediaProgressRing", "Media progress ring", "Open this island preference"),
        new("ShowSongTimeRemaining", "Song time remaining", "Open this island preference"),
        new("ScrollLongTitles", "Scroll long titles", "Open this island preference"),
        new("ClickArtOpensApp", "Click artwork to open app", "Open this island preference"),
        new("ShowBatteryTime", "Battery time remaining", "Open this island preference"),
        new("LowBatteryWarning", "Low-battery warning", "Open this island preference"),
        new("LowBatteryThreshold", "Low-battery threshold", "Open this island preference"),
        new("VolumeWarningEnabled", "Volume warning", "Open this island preference"),
        new("VolumeWarningThreshold", "Volume threshold", "Open this island preference"),
        new("SelectedPreset", "Import or export settings", "Open this island preference"),
        new("NewPresetName", "Import or export settings", "Open this island preference"),
        new("DebugOverlay", "Debug overlay", "Open this island preference"),
        new("ShowIslandInScreenshots", "Show Island in screenshots", "Turn on only when you want the Island included in screenshots; off excludes it where Windows supports capture affinity."),
        new("ShowInAltTab", "Show island in Alt-Tab", "Open this island preference"),
    ];

    // Settings entries are immutable and reused for every palette query. Keep the combined
    // search corpus once so typing does not rebuild a string for every entry and word.
    private static readonly Dictionary<SettingSearchEntry, string> SearchTextByEntry = BuildSearchTextByEntry();

    private static Dictionary<SettingSearchEntry, string> BuildSearchTextByEntry()
    {
        var searchTextByEntry = new Dictionary<SettingSearchEntry, string>(ReferenceEqualityComparer.Instance);
        foreach (var entry in All)
            searchTextByEntry[entry] = $"{entry.Name} {entry.Description} {entry.Property}";
        return searchTextByEntry;
    }

    private static string SearchTextFor(SettingSearchEntry entry) =>
        SearchTextByEntry.TryGetValue(entry, out var cached)
            ? cached
            : $"{entry.Name} {entry.Description} {entry.Property}";

    public static IEnumerable<SettingSearchEntry> Search(string query)
    {
        var term = query.Trim();
        if (term.Length == 0) return [];
        var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        return All.Where(entry =>
        {
            var searchText = SearchTextFor(entry);
            foreach (var word in words)
                if (!searchText.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;

            return true;
        }).OrderBy(entry =>
            entry.Name.Equals(term, comparison) || entry.Property.Equals(term, comparison) ? 0 :
            entry.Name.StartsWith(term, comparison) ? 1 :
            entry.Name.Contains(term, comparison) ? 2 : 3).Take(8);
    }
}
