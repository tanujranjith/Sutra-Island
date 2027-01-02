using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Q.Core;
using MediaBrush = System.Windows.Media.Brush;
using ThemeMode = DynamicIsland.Windows.Models.ThemeMode;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class IslandViewModel : ObservableObject, IDisposable
{
    private const double MinimumVisibleSpectrumLevel = 0.06;
    private static readonly ConcurrentDictionary<string, MediaBrush> BrushCache =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<(double Size, double Radius), Geometry> RingGeometryCache = new();
    private readonly MediaSessionService _mediaService;
    private readonly AudioSessionService _audioService;
    private readonly BatteryService _batteryService;
    private readonly ClockService _clockService;
    private readonly TimerAlarmService _timerAlarmService;
    private readonly ThemeService _themeService;
    private readonly WeatherService _weatherService;
    private readonly SystemMonitorService _systemMonitorService;
    private readonly AudioSpectrumService _spectrumService;
    private readonly StocksService _stocksService;
    private readonly CalendarService _calendarService;
    private readonly NotificationListenerService _notificationService;
    private readonly NotificationHistoryService _notificationHistoryService;
    private readonly SettingsService _settingsPersistence;
    private readonly PrivacySensorService _privacyService;
    private readonly AirPodsService? _airPodsService;
    private AirPodsState _airPods = AirPodsState.Unavailable;
    private PrivacySensorState _privacy = PrivacySensorState.None;
    private readonly System.Windows.Threading.DispatcherTimer _notificationTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly System.Windows.Threading.DispatcherTimer _volumeWarningTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly System.Windows.Threading.DispatcherTimer _airPodsBannerTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly System.Windows.Threading.DispatcherTimer _wifiFeedbackTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private bool _wifiInitialized;
    private bool _compactWifiFeedback;
    private bool _volumeWarningActive;
    private bool _airPodsBannerActive;
    private int _bannerSeq;
    private int _privacySeq;
    private bool _prevAboveVolumeThreshold = true; // initialised true so first audio event never triggers
    private DateTimeOffset _volumeWarnCooldownUntil = DateTimeOffset.MinValue;
    private int _lastWarnedVolumePercent;
    private IReadOnlyList<StockQuote> _stocks = [];
    private IReadOnlyList<StockTile> _stockTiles = [];
    private IReadOnlyList<WorldClock> _worldClocks = [];
    private IReadOnlyList<LaunchEntry> _launchItems = [];
    private readonly System.Windows.Threading.DispatcherTimer _visualizerTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly System.Windows.Threading.DispatcherTimer _connectivityTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _wifiConnected, _wifiRefreshInProgress, _wifiRefreshRequested, _disposed;
    private readonly System.Windows.Threading.DispatcherTimer _qAutoCloseTimer = new();
    private readonly System.Windows.Threading.DispatcherTimer _timerUiTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private double _visualizerPhase;
    private readonly VisualizerMotion _visualizerMotion = new();
    private readonly TextPresentationCache _responsePresentation = new(CleanQResponseCore);
    private readonly System.Diagnostics.Stopwatch _visualizerClock = new();
    private (string Label, TimeZoneInfo Zone)[] _worldClockZones = [];
    private string _worldClockConfig = string.Empty;
    private string[] _expandedOrder = ["media", "volume", "status"];
    private MeetingInfo? _meeting;
    private NotificationInfo? _notification;
    private NotificationHistoryItem? _currentNotificationHistoryItem;
    private int _notificationSeq;
    private MediaInfo _media = MediaInfo.Empty;
    private AudioState _audio = AudioState.Unknown;
    private WeatherInfo? _weather;
    private SystemStats _sysStats = SystemStats.Empty;
    private readonly double[] _spectrum = new double[AudioSpectrumService.BandCount];
    private string? _adaptiveAccent;
    private bool _sampledArtworkColor;
    private BatteryState _battery = BatteryState.Unavailable;
    private DateTimeOffset _now = DateTimeOffset.Now;
    private bool _isExpanded;
    private bool _keepExpanded;
    private bool _isDarkTheme = true;
    private BitmapImage? _artwork;
    private byte[]? _artworkBytes;
    private readonly IQSessionController _qSession;
    private readonly IQScreenContextService _qScreen;
    private readonly IQSpeechInputService _qSpeech;
    private readonly Services.Q.IQSecretStore _qSecrets;
    private readonly IQProviderRegistry _qProviders;
    private readonly CodexAccountCoordinator? _codexAccount;
    private IReadOnlyList<CodexModel> _codexModels = [];
    internal QModelCatalog ModelCatalog { get; }
    private string _qModelRefreshStatus = "Refresh available models";
    private QSessionSnapshot _qSnapshot = new(QRunState.Idle, QMode.Ask, string.Empty, string.Empty, "Ready", null, null, "", "");
    private nint _qTargetWindow;

    public IslandViewModel(AppSettings settings, MediaSessionService mediaService,
        AudioSessionService audioService, BatteryService batteryService, ClockService clockService,
        TimerAlarmService timerAlarmService, ThemeService themeService, WeatherService weatherService,
        SystemMonitorService systemMonitorService, AudioSpectrumService spectrumService,
        StocksService stocksService, CalendarService calendarService,
        NotificationListenerService notificationService, PrivacySensorService privacyService,
        NotificationHistoryService notificationHistoryService,
        IQSessionController qSession, IQScreenContextService qScreen, IQSpeechInputService qSpeech,
        Services.Q.IQSecretStore qSecrets, CodexAccountCoordinator? codexAccount = null, AirPodsService? airPodsService = null, SettingsService? settingsService = null,
        IQProviderRegistry? qProviders = null)
    {
        Settings = settings;
        _settingsPersistence = settingsService ?? new SettingsService(new LoggingService());
        _mediaService = mediaService;
        _audioService = audioService;
        _batteryService = batteryService;
        _clockService = clockService;
        _timerAlarmService = timerAlarmService;
        _themeService = themeService;
        _weatherService = weatherService;
        _systemMonitorService = systemMonitorService;
        _spectrumService = spectrumService;
        _stocksService = stocksService;
        _calendarService = calendarService;
        _notificationService = notificationService;
        _privacyService = privacyService;
        _notificationHistoryService = notificationHistoryService;
        _qSession = qSession;
        _qScreen = qScreen;
        _qSpeech = qSpeech;
        _qSecrets = qSecrets;
        _qProviders = qProviders ?? new QProviderRegistry([]);
        ModelCatalog = new QModelCatalog(_qProviders, qSecrets.Get);
        ModelCatalog.Changed += OnModelsChanged;
        _qComparison = new QComparisonController(_qProviders);
        _qComparison.Changed += OnQComparisonChanged;
        EnsureCompareProvider();
        _codexAccount = codexAccount;
        if (_codexAccount is not null)
        {
            _codexModels = _codexAccount.Snapshot.Models ?? [];
            _codexAccount.Changed += OnCodexAccountChanged;
        }
        _airPodsService = airPodsService;
        if (_airPodsService != null)
        {
            _airPods = _airPodsService.Current;
            _airPodsService.Changed += OnAirPodsChanged;
        }

        PreviousCommand = new RelayCommand(() => _ = _mediaService.PreviousAsync(), () => Media.CanPrevious);
        PlayPauseCommand = new RelayCommand(() => _ = _mediaService.TogglePlayPauseAsync(), () => Media.CanPlayPause);
        NextCommand = new RelayCommand(() => _ = PlayNextAsync(), () => Media.CanNext || UpNext.Count>0);
        SeekBackCommand = new RelayCommand(() => _ = _mediaService.SeekByAsync(TimeSpan.FromSeconds(-SeekBackSeconds)), () => CanSeek);
        SeekForwardCommand = new RelayCommand(() => _ = _mediaService.SeekByAsync(TimeSpan.FromSeconds(SeekForwardSeconds)), () => CanSeek);
        ToggleMuteCommand = new RelayCommand(() => _audioService.QueueMuteToggle(),
            () => Audio.Availability == AudioAvailability.Available);
        AdjustVolumeCommand = new RelayCommand<string>(delta =>
        {
            if (int.TryParse(delta, out var amount))
                _audioService.QueueVolumeStep(amount);
        });
        ToggleExpandedCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        RefreshCodexAccountCommand = new RelayCommand(() => _ = _codexAccount?.RefreshAsync());
        RefreshQModelsCommand = new RelayCommand(() => _ = RefreshQModelsAsync(force: true));
        CodexPrimaryActionCommand = new RelayCommand(() => _ = CodexPrimaryActionAsync());
        SignOutCodexCommand = new RelayCommand(() => _ = SignOutCodexAsync());

        _mediaService.Changed += OnMediaChanged;
        _audioService.Changed += OnAudioChanged;
        _weatherService.Changed += OnWeatherChanged;
        _systemMonitorService.Sampled += OnSysStatsChanged;
        _stocksService.Changed += OnStocksChanged;
        _calendarService.Changed += OnMeetingChanged;
        _notificationService.BatchReceived += OnNotificationBatch;
        _calendarService.StatusChanged += OnIntegrationStatusChanged;
        _notificationService.StatusChanged += OnIntegrationStatusChanged;
        _privacyService.Changed += OnPrivacyChanged;
        _notificationTimer.Interval = TimeSpan.FromSeconds(1); _notificationTimer.Tick += (_, _) => PumpNotifications(); _notificationTimer.Start();
        _volumeWarningTimer.Tick += (_, _) => { _volumeWarningTimer.Stop(); _volumeWarningActive = false; RaiseMany(nameof(ShowBanner), nameof(IsAirPodsBannerActive), nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody)); };
        _airPodsBannerTimer.Tick += (_, _) => { _airPodsBannerTimer.Stop(); _airPodsBannerActive = false; RaiseMany(nameof(ShowBanner), nameof(IsAirPodsBannerActive), nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody)); };
        _wifiFeedbackTimer.Tick += (_, _) => { _wifiFeedbackTimer.Stop(); _compactWifiFeedback = false; RaisePropertyChanged(nameof(ShowCompactWifiFeedback)); };
        _quoteTimer.Tick += OnQuoteTimer;
        _visualizerTimer.Tick += (_, _) =>
        {
            if (!ShouldAnimateVisualizer)
            {
                SyncVisualizerTicker();
                return;
            }

            var elapsed = _visualizerClock.Elapsed;
            _visualizerClock.Restart();
            if (UseRealSpectrum) _spectrumService.CopyLatestBands(_spectrum);
            UpdateVisualizerMotion(elapsed.TotalSeconds, !IsReducedMotion);
            RaiseVisualizerProperties();
        };
        _connectivityTimer.Tick += async (_, _) => await RefreshWifiAsync();
        _qAutoCloseTimer.Tick += (_, _) =>
        {
            _qAutoCloseTimer.Stop();
            if (CanAutoCloseAssistant) ClearQ();
        };
        LaunchCommand = new RelayCommand<string>(LaunchApp);
        OpenMeetingCommand = new RelayCommand(() => { if (HasMeetingJoin) OpenUrl(_meeting!.JoinUrl); });
        SeekCommand = new RelayCommand<double>(f => _ = _mediaService.SeekFractionAsync(f));
        OpenMediaAppCommand = new RelayCommand(() => { if (Settings.ClickArtOpensApp) _mediaService.LaunchSource(); });
        OpenWifiSettingsCommand = new RelayCommand(() => LaunchApp("ms-settings:network-wifi"));
        OpenBluetoothSettingsCommand = new RelayCommand(() => LaunchApp("ms-settings:bluetooth"));
        ToggleFavoriteCommand = new RelayCommand(() => IsFavorite = !IsFavorite);
        SelectOutputDeviceCommand = new RelayCommand<string>(id => { if (!string.IsNullOrEmpty(id)) _=Task.Run(()=>_audioService.SetDefaultOutputDevice(id)); });
        ToggleFocusCommand = new RelayCommand(() =>
        {
            SetFocusMode(!Settings.FocusModeEnabled);
        });
        OpenNotificationHistoryCommand = new RelayCommand(RefreshNotificationHistory);
        ClearNotificationHistoryCommand = new RelayCommand(() =>
        {
            _notificationHistoryService.Clear();
            RefreshNotificationHistory();
        });
        DismissCurrentNotificationCommand = new RelayCommand(DismissCurrentNotification);
        OpenNotificationCommand = new RelayCommand<NotificationHistoryItem>(OpenNotification);
        DismissHistoryItemCommand = new RelayCommand<NotificationHistoryItem>(item =>
        {
            if (item is null) return;
            _notificationHistoryService.Dismiss(item.Id);
            RefreshNotificationHistory();
        });
        RefreshNotificationHistory();
        _batteryService.Changed += OnBatteryChanged;
        InitializeFocusSession();
        _clockService.Tick += OnClockTick;
        _timerAlarmService.Changed += OnTimerAlarmChanged;
        _timerUiTimer.Tick += (_, _) => RaiseMany(nameof(TimerText), nameof(TimerProgress), nameof(TimerRemainingProgress));
        SyncTimerUiTicker();
        _themeService.SystemThemeChanged += OnSystemThemeChanged;
        _qSession.Changed += OnQChanged;
        ApplySettings();
    }

    public AppSettings Settings { get; }
    public QRunState QState => QCompareEnabled && _qComparison.Snapshot.State != QRunState.Idle ? _qComparison.Snapshot.State : _qSnapshot.State;
    public AssistantActionFeedback? QActionFeedback => _qSnapshot.Action;
    public IReadOnlyList<AssistantActionFeedback>? QEarlierActions => _qSnapshot.EarlierActions;
    public bool QHasActionFeedback => QActionFeedback is not null;
    public QMode QCurrentMode => _qSnapshot.Mode;
    public bool QShowThinkingBulb => !QIsSearching;
    public bool QIsSearching => _qSnapshot.IsSearching;
    public int QWebSourceCount => QWebSources.Select(s => s.Url).Distinct().Count();
    public bool QSearchUsed => _qSnapshot.SearchUsed;
    public IReadOnlyList<QWebSource> QWebSources => _qSnapshot.Sources ?? [];
    public string QSearchNotice => _qSnapshot.SearchNotice ?? "";
    public string QSearchSuggestions => _qSnapshot.SearchSuggestionsHtml ?? "";
    public string QSearchStatus => QIsSearching ? _qSnapshot.Status : QSearchUsed ? "Search complete" : "";
    public string QStatusText => _qSnapshot.Status;
    public string QHeaderStatusText => QIsSearching ? "Searching…" : QState switch
    {
        QRunState.Capturing => "Reading…",
        QRunState.Ready => "Ready",
        QRunState.Listening => "Listening…",
        QRunState.Thinking => "Thinking…",
        QRunState.Streaming => "Responding…",
        QRunState.Complete => QActionFeedback?.Phase == AssistantActionPhase.Failed ? "Action failed" : "Complete",
        QRunState.Cancelled => "Cancelled",
        QRunState.Error => "Needs attention",
        _ => "Ready"
    };
    public string QResponse => _qSnapshot.Response;
    public string QPromptText => _qSnapshot.Prompt;
    public string QPromptDisplay => string.IsNullOrWhiteSpace(QPromptText) ? "Ask a question or control the island: volume, media, timers, focus and settings." : QPromptText;
    public bool QHasPrompt => !string.IsNullOrWhiteSpace(QPromptText);
    public bool QShowInlineThinking => QActionFeedback is null && (QState is QRunState.Capturing or QRunState.Thinking or QRunState.Streaming);
    public bool QCanStop => VoiceBusy || QState is QRunState.Capturing or QRunState.Listening or QRunState.Thinking or QRunState.Streaming;
    public bool QCanCopyResponse => !string.IsNullOrWhiteSpace(QResponse);
    public bool QCanRetry => !string.IsNullOrWhiteSpace(QPromptText) && QState is QRunState.Complete or QRunState.Cancelled or QRunState.Error;
    public bool QShowResponseActions => QCanStop || QCanCopyResponse || QCanRetry;
    public string QInlineStatusText => QIsSearching ? _qSnapshot.Status : QState switch
    {
        QRunState.Capturing => "Reading…",
        QRunState.Thinking => "Thinking…",
        QRunState.Streaming => "Responding…",
        _ => string.Empty
    };
    public string QResponseDisplay => string.IsNullOrWhiteSpace(QResponse)
        ? QState switch
        {
            QRunState.Capturing => string.Empty,
            QRunState.Listening => "Listening for your question…",
            QRunState.Thinking or QRunState.Streaming => string.Empty,
            QRunState.Error when !string.IsNullOrWhiteSpace(QError) => QError,
            _ => "Ask a question or control the island. Choose Use screen for help with a window."
        }
        : CleanQResponseText(QResponse);
    public string QError => _qSnapshot.Error ?? string.Empty;
    public string QSourceText => _qSnapshot.Context is { } context
        ? context.ExternalDisplays.Count > 0 ? $"{context.ExternalDisplays.Count + 1} displays · {context.ProcessName} active"
            : string.IsNullOrWhiteSpace(context.ProcessName) ? "Active window" : context.ProcessName
        : QUseScreenNext ? "Screen for next question" : "Chat · no screen";
    public string QCompactText => QState switch
    {
        QRunState.Capturing => "Sutra Assistant · Reading…",
        QRunState.Thinking or QRunState.Streaming => "Sutra Assistant · Thinking…",
        QRunState.Complete => string.IsNullOrWhiteSpace(QResponse) ? "Sutra Assistant · Complete" : QResponse.Replace(Environment.NewLine, " "),
        QRunState.Error => "Sutra Assistant · Try again",
        _ => "Sutra Assistant · Ready"
    };
    public bool IsQActive => QState != QRunState.Idle;
    public bool ShowQSurface => IsQActive && !_qInSearch && !TimerEditorOpen;
    public bool QIsAsk => QCurrentMode == DynamicIsland.Q.Core.QMode.Ask;
    public bool QIsSay => QCurrentMode == DynamicIsland.Q.Core.QMode.Say;
    public bool QIsListening => QState == QRunState.Listening;
    public bool QNeedsConsent => !Settings.QDisclosureAccepted;
    public bool QSpeechAvailable => _qSpeech.IsAvailable;
    private static readonly IReadOnlyList<QShortcut> DefaultConversationPrompts = [
        new() { Name = "Explain simply", Prompt = "Explain your last answer in simpler language." },
        new() { Name = "Show an example", Prompt = "Show a concrete example of your last answer." }
    ];
    public IReadOnlyList<QShortcut> QConversationPrompts => QHasShortcuts ? QShortcuts : DefaultConversationPrompts;
    public bool QShowConversationPrompts => !QCanStop && !QNeedsConsent && (QHasShortcuts || QCanCopyResponse);
    public string QCompactProviderLabel => QIsCodexSelected ? "Codex" : QSelectedProviderLabel.Split(" · ")[0];
    public string QReasoningEffortLabel => System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(QReasoningEffort);
    public IReadOnlyList<QShortcut> QShortcuts => Settings.QShortcuts ?? [];
    public bool QHasShortcuts => QShortcuts.Count > 0;
    public IReadOnlyList<QProviderChoice> QProviderOptions => _qProviders.Providers
        .Select(provider => new QProviderChoice(provider.Info.Id, provider.Info.Id == "codex"
            ? CodexProviderLabel.For(_codexAccount?.Snapshot.Account) : provider.Info.DisplayName)).ToArray();
    public bool QCanChangeProvider => !QCanStop;
    public string QSelectedProviderLabel => QIsCodexSelected
        ? CodexProviderLabel.For(_codexAccount?.Snapshot.Account)
        : _qProviders.Find(Settings.QSelectedProvider)?.Info.DisplayName ?? Settings.QSelectedProvider;
    public event EventHandler? QProviderSelectionChanged;
    public string QSelectedProvider
    {
        get => Settings.QSelectedProvider;
        set
        {
            if (!QCanChangeProvider || string.IsNullOrWhiteSpace(value)
                || string.Equals(Settings.QSelectedProvider, value, StringComparison.OrdinalIgnoreCase)
                || _qProviders.Find(value) is not { } provider) return;
            var selected = QProviderSelection.Switch(Settings.QProviderPreferences ??= new(),
                Settings.QSelectedProvider, Settings.QSelectedModel, Settings.QReasoningEffort,
                provider.Info.Id, provider.Info.DefaultModel);
            Settings.QSelectedProvider = provider.Info.Id;
            Settings.QSelectedModel = selected.Model;
            Settings.QReasoningEffort = selected.ReasoningEffort;
            NormalizeProviderReasoningEffort();
            _ = RefreshQModelsAsync(force: true);
            EnsureCompareProvider();
            if (QCompareEnabled) RefreshComparisonModels();
            ResetComparisonAnswers();
            RaiseQProperties();
            QProviderSelectionChanged?.Invoke(this, EventArgs.Empty);
            _ = PersistSettingsAsync();
        }
    }
    public string QSelectedModel
    {
        get => Settings.QSelectedModel;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || string.Equals(Settings.QSelectedModel, value, StringComparison.Ordinal)) return;
            Settings.QSelectedModel = value.Trim();
            ResetComparisonAnswers();
            NormalizeProviderReasoningEffort();
            RaisePropertyChanged();
            _ = PersistSettingsAsync();
            RaiseQProperties();
        }
    }
    public IReadOnlyList<string> QModelOptions => IsCodexSelected && _codexModels.Count > 0
        ? _codexModels.Select(model => model.Id).ToArray()
        : ModelCatalog.Options(QSelectedProvider, QSelectedModel);
    public string QModelRefreshStatus => IsCodexSelected ? _qModelRefreshStatus : ModelCatalog.Status(QSelectedProvider);
    public string QReasoningEffort
    {
        get => Settings.QReasoningEffort;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var effort = value.Trim().ToLowerInvariant();
            if (string.Equals(Settings.QReasoningEffort, effort, StringComparison.OrdinalIgnoreCase)) return;
            Settings.QReasoningEffort = effort;
            NormalizeProviderReasoningEffort();
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(QReasoningEffortLabel));
            _ = PersistSettingsAsync();
        }
    }
    public IReadOnlyList<string> QReasoningEffortOptions => IsCodexSelected
        ? CodexModelSelectionPolicy.EffortOptions(SelectedCodexModel)
        : QProviderPolicy.EffortOptions(Settings.QSelectedProvider, Settings.QSelectedModel);
    public bool QIsCodexSelected => string.Equals(Settings.QSelectedProvider, "codex", StringComparison.OrdinalIgnoreCase);
    private bool IsCodexSelected => QIsCodexSelected;
    private CodexModel? SelectedCodexModel => _codexModels.FirstOrDefault(model =>
        string.Equals(model.Id, Settings.QSelectedModel, StringComparison.OrdinalIgnoreCase));
    public bool QCodexIsConnected => _codexAccount?.Snapshot.IsConnected == true;
    public bool QShowCodexSignOut => QIsCodexSelected && QCodexIsConnected;
    public string QCodexChipText => _codexAccount?.Snapshot switch
    {
        { State: CodexAccountState.Connected, UsedPercent: int used } => $"ChatGPT · {used}% used",
        { State: CodexAccountState.Connected } => "ChatGPT connected",
        { State: CodexAccountState.LimitReached } => "Codex limit reached",
        { State: CodexAccountState.LoginPending, PendingLogin: { } login } => $"Code {login.UserCode}",
        { State: CodexAccountState.Checking } => "Checking Codex…",
        { State: CodexAccountState.RuntimeUnavailable } => "Codex unavailable",
        { State: CodexAccountState.Error } => "Codex needs attention",
        _ => "Sign in to ChatGPT"
    };
    public string QCodexAccountDetails
    {
        get
        {
            var snapshot = _codexAccount?.Snapshot;
            if (snapshot is null) return "Codex account status is unavailable.";
            if (!string.IsNullOrWhiteSpace(snapshot.Error)) return snapshot.Error;
            var plan = snapshot.Account?.PlanType ?? "ChatGPT plan";
            var reset = snapshot.RateLimit?.ResetsAt is { } at ? $" · resets {at.LocalDateTime:g}" : string.Empty;
            var runtime = snapshot.Runtime is { } info ? $" · Codex {info.Version ?? "unknown"} ({info.Source})" : string.Empty;
            return $"{plan}{reset}{runtime}";
        }
    }
    public bool IsEdgePill => Settings.DefaultPosition is PositionMode.TopLeft or PositionMode.TopRight;
    public bool IsHolePunchMode => Settings.IslandWidth <= 90 && Settings.IslandHeight <= 48;
    // While the compact voice orb owns a voice turn, the island underneath keeps its media/system
    // content, so it fades back in unchanged when the orb hands the island back.
    private bool ShowQInCompact => IsQActive && !_qInSearch && !_compactVoice.IsActive;
    public bool ShowCompactMediaContent => ShowMedia && !ShowQInCompact && !IsHolePunchMode;
    public bool ShowCompactQContent => ShowQInCompact && (!IsHolePunchMode || QCompareEnabled);
    public bool ShowCompactHolePunchQOutput => ShowQInCompact && IsHolePunchMode && !QCompareEnabled;
    public bool ShowCompactArtSurface => !ShowQInCompact && ((ShowMedia && !IsHolePunchMode) || (IsHolePunchMode && HasArtwork));
    public bool ShowCompactStatusContent => !IsHolePunchMode && !QShowCompactComparison;

    private string CleanQResponseText(string response) => _responsePresentation.Format(response);
    private static string CleanQResponseCore(string response) => ResponseTextFormatter.Format(response);
    public MediaInfo Media { get => _media; private set { if (SetProperty(ref _media, value)) UpdateArtwork(value.Artwork); } }
    public AudioState Audio { get => _audio; private set => SetProperty(ref _audio, value); }
    public BatteryState Battery { get => _battery; private set => SetProperty(ref _battery, value); }
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!SetProperty(ref _isExpanded, value)) return;
            if (value) OnExpandedDuringCompactVoice();
            UpdateQuote(modeChanged: true);
            RaiseExpansionProperties();
            RaisePropertyChanged(nameof(ShowCompactLockFeedback));
        }
    }
    private double _nativeFrostInset;
    public double NativeFrostInset { get=>_nativeFrostInset; set {if(SetProperty(ref _nativeFrostInset,value))RaiseMany(nameof(IslandSurfaceBrush), nameof(IslandBaseSurfaceBrush));} }
    private bool _nativeFrostActive;
    public bool NativeFrostActive { get => _nativeFrostActive; set { if(SetProperty(ref _nativeFrostActive,value)) RaiseThemeProperties(); } }
    public bool IsCompact => !IsExpanded;
    // When a settings window is open we pin the island expanded so size/appearance changes are visible live.
    public bool KeepExpanded { get => _keepExpanded; set { if (SetProperty(ref _keepExpanded, value)) { RaisePropertyChanged(nameof(PinExpanded)); if (value) IsExpanded = true; } } }
    public bool IsDarkTheme { get => _isDarkTheme; private set => SetProperty(ref _isDarkTheme, value); }
    public ThemePalette QThemePalette => Settings.Theme == ThemeMode.Custom ? ThemePalette.Custom(Settings.CustomThemeColorHex)
        : IsDarkTheme ? ThemePalette.Dark : ThemePalette.Light;
    private bool IsCustomTheme => Settings.Theme == ThemeMode.Custom;
    private MediaBrush? CustomTextBrush => Settings.UseCustomColors && !string.IsNullOrWhiteSpace(Settings.TextColorHex)
        ? FrozenBrush(Settings.TextColorHex) : null;
    public MediaBrush PrimaryTextBrush => IsCustomTheme ? FrozenBrush(QThemePalette.Text) : CustomTextBrush ?? (IsDarkTheme ? FrozenBrush("#F4F2F4") : FrozenBrush("#172033"));
    public MediaBrush SecondaryTextBrush => IsCustomTheme ? FrozenBrush(QThemePalette.Muted) : CustomTextBrush ?? (IsDarkTheme ? FrozenBrush("#9998A4") : FrozenBrush("#526078"));
    public MediaBrush AccentTextBrush => AccentBrush;
    // Effective accent: album-art adaptive > custom > default. Drives the accent brush used across the island.
    private string EffectiveAccentHex =>
        Settings.AdaptiveAccent && _adaptiveAccent is not null ? _adaptiveAccent
        : Settings.UseCustomColors ? Settings.AccentColorHex
        : IsDarkTheme ? "#F2F2F2" : "#252525";
    public MediaBrush AccentBrush => FrozenBrush(EffectiveAccentHex);
    public MediaBrush AccentSoftBrush => FrozenBrush(WithAlpha(EffectiveAccentHex, 0x33));
    public MediaBrush IslandSurfaceBrush => IsCustomTheme ? FrozenBrush(QThemePalette.Surface)
        : IsDarkTheme ? System.Windows.Media.Brushes.Black : FrozenBrush("#FFF5F5F7");
    public MediaBrush IslandCardBrush => IsCustomTheme ? FrozenBrush(QThemePalette.Card)
        : IsDarkTheme ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White;
    public MediaBrush IslandDividerBrush => IsCustomTheme ? FrozenBrush(QThemePalette.Border) : IsDarkTheme ? FrozenBrush("#FF35343E") : FrozenBrush("#FFD1D1D6");
    // Shell controls and progress bars need real theme-aware contrast. The old shared
    // AppleWhite resources disappeared against the light island surface.
    public MediaBrush ShellControlBrush => IsCustomTheme ? FrozenBrush(QThemePalette.Text) : IsDarkTheme ? FrozenBrush("#FFF5F5F7") : FrozenBrush("#FF1C1C1E");
    public MediaBrush ShellControlHoverBrush => IsDarkTheme ? FrozenBrush("#1FFFFFFF") : FrozenBrush("#14000000");
    // Media progress is part of the island's accent system, so it follows the same
    // artwork/custom accent as the visualizer, timer orb, and timer activity panel.
    public MediaBrush ProgressFillBrush => AccentBrush;
    public MediaBrush ProgressTrackBrush => IsCustomTheme ? FrozenBrush(QThemePalette.Border) : IsDarkTheme ? FrozenBrush("#FF36363A") : FrozenBrush("#FFD1D1D6");
    public System.Windows.Media.FontFamily UiFontFamily
    {
        get { try { return new System.Windows.Media.FontFamily(Settings.FontFamilyName); } catch { return new System.Windows.Media.FontFamily("Segoe UI Variable Text"); } }
    }
    public MediaBrush PanelBrush => IsDarkTheme ? FrozenBrush("#16FFFFFF") : FrozenBrush("#B8FFFFFF");
    public MediaBrush PanelBorderBrush => IsDarkTheme ? FrozenBrush("#28FFFFFF") : FrozenBrush("#280C213B");
    public ImageSource? Artwork => _artwork;
    public ImageSource? AlbumWash { get; private set; }
    public bool AlbumBackdropEnabled => Settings.AlbumBackdrop && Settings.AlbumBackdropIntensity > 0 && AlbumWash is not null;
    public double AlbumWashOpacity => (IsCustomTheme || CustomTextBrush is not null ? .14 : IsDarkTheme ? 1 : .18)
        * Math.Clamp(Settings.AlbumBackdropIntensity, 0, 100) / 100d;
    private ImageSource? _faceWash;
    private MediaBrush? _faceBase, _faceBrush;
    private double _faceOpacity = -1;
    public MediaBrush IslandFaceBrush
    {
        get
        {
            var backdrop = AlbumBackdropEnabled ? AlbumWash : null;
            var surface = IslandSurfaceBrush;
            var opacity = backdrop is null ? 0 : AlbumWashOpacity;
            if (_faceBrush is not null && ReferenceEquals(_faceWash, backdrop) &&
                ReferenceEquals(_faceBase, surface) && _faceOpacity == opacity) return _faceBrush;
            _faceWash = backdrop; _faceBase = surface; _faceOpacity = opacity;
            if (backdrop is null) return _faceBrush = surface;
            var bounds = new RectangleGeometry(new Rect(0, 0, 1, 1));
            var overlay = new ImageBrush(backdrop) { Stretch = Stretch.Fill, Opacity = opacity };
            var drawing = new DrawingGroup();
            drawing.Children.Add(new GeometryDrawing(surface, null, bounds));
            drawing.Children.Add(new GeometryDrawing(overlay, null, bounds));
            var result = new DrawingBrush(drawing) { Stretch = Stretch.Fill };
            if (result.CanFreeze) result.Freeze();
            return _faceBrush = result;
        }
    }
    public MediaBrush MediaPanelBrush => AlbumBackdropEnabled ? System.Windows.Media.Brushes.Transparent
        : Settings.Theme == ThemeMode.OLED ? System.Windows.Media.Brushes.Black : ShellControlHoverBrush;
    public MediaBrush MediaDetailBrush => AlbumBackdropEnabled && !IsCustomTheme && CustomTextBrush is null
        ? FrozenBrush(IsDarkTheme ? "#E5E5EA" : "#303344") : SecondaryTextBrush;
    public MediaBrush MediaControlBrush => AlbumBackdropEnabled ? PrimaryTextBrush : AccentBrush;
    public MediaBrush MediaTrackBrush => AlbumBackdropEnabled
        ? FrozenBrush(IsDarkTheme ? "#52FFFFFF" : "#44000000") : ProgressTrackBrush;
    public bool InlineWorldClock => ShowWorldClocks && WorldClocks.Count == 1;
    public bool ShowMediaFooter => ShowVolume || ShowConnectivity || InlineWorldClock;
    public bool HasArtwork => _artwork is not null;
    public bool ShowCompactArt => Settings.ShowAlbumArtInCompact && HasArtwork && PrimaryActivity == IslandActivity.Media;
    public double AlbumScale => Math.Clamp(Settings.AlbumArtScale, 70, 130) / 100.0;
    public double ExpandedAlbumScale => AlbumScale * Math.Clamp(Settings.ExpandedAlbumArtSize, 40, 160) / 100.0;
    public double PreviewIslandWidth => Math.Clamp(Settings.IslandWidth, 72, 360);
    public double PreviewIslandHeight => Math.Clamp(Settings.IslandHeight, 38, 90);
    // Keep the two album-size controls useful without allowing them to break the compact/expanded layouts.
    // Keep artwork comfortably inside the compact pill so a large album-art preference cannot
    // crowd out the title and status lane on small custom heights.
    public double CompactAlbumSize => Math.Clamp((Settings.IslandHeight - 12) * AlbumScale, 26, Math.Clamp(Settings.IslandHeight - 8, 30, 52));
    private bool NarrowCompact => Settings.IslandWidth < 205;
    public Thickness CompactDividerMargin => new(0, 0, NarrowCompact ? 6 : 12, 0);
    public Thickness CompactRamMargin => new(0, 0, NarrowCompact ? 7 : 13, 0);
    public string CompactMediaTitle => Media.HasSession ? MediaTitle : NarrowCompact || ShowCompactRam ? "Sutra" : "Sutra Island";
    public string CompactMediaSubtitle => Media.HasSession ? MediaArtist : NarrowCompact && ShowCompactRam ? "Idle" : NarrowCompact || ShowCompactRam ? "No media" : "No media playing";
    public double ExpandedAlbumSize => Math.Clamp(120 * ExpandedAlbumScale, 48, 140);
    // Preview sizes must match real island sizes exactly, otherwise the settings preview truncates
    // titles differently from the live pill (e.g. "Outside T..." in preview vs "Outs..." live).
    public double PreviewCompactAlbumSize => CompactAlbumSize;
    public double PreviewExpandedAlbumSize => ExpandedAlbumSize;
    // Album / icon corner radius deliberately stops at a squircle, never a circle.
    public double AlbumRadiusFraction => Math.Clamp(Settings.AlbumCornerRadius, 0, 30) / 100.0;
    public double CompactAlbumRadius => (CompactAlbumSize / 2) * AlbumRadiusFraction;
    public double ExpandedAlbumRadius => (ExpandedAlbumSize / 2) * AlbumRadiusFraction;
    public double PreviewCompactAlbumRadius => CompactAlbumRadius;
    public double PreviewExpandedAlbumRadius => ExpandedAlbumRadius;
    public CornerRadius CompactIconCorner => new(CompactAlbumRadius);
    public CornerRadius ExpandedIconCorner => new(ExpandedAlbumRadius);
    public CornerRadius PreviewCompactIconCorner => CompactIconCorner;
    public CornerRadius PreviewExpandedIconCorner => ExpandedIconCorner;
    public Geometry CompactRingGeometry => RoundedSquare(32, 32 * AlbumRadiusFraction);
    public Geometry ExpandedRingGeometry => RoundedSquare(66, 66 * AlbumRadiusFraction);
    public double CompactRingPerimeterUnits => RoundedSquarePerimeter(32, 32 * AlbumRadiusFraction) / 2.5;
    public double ExpandedRingPerimeterUnits => RoundedSquarePerimeter(66, 66 * AlbumRadiusFraction) / 3.0;
    private bool HasMediaDuration => Media.HasSession && Media.Duration.TotalSeconds > 0;
    public bool ShowCompactMediaRing => ShowCompactArt && Settings.ShowMediaProgressRing && HasMediaDuration;
    public bool ShowCompactTimerRing => PrimaryActivity == IslandActivity.Timer && Settings.ShowTimerRing;
    public bool ShowCompactRingTrack => ShowCompactMediaRing || ShowCompactTimerRing;
    public bool ShowTimerOrb => IsCompact && !TimerEditorOpen && DisplayTimer is not null;
    public double TimerRemainingProgress => Math.Clamp(100d - TimerProgress, 0d, 100d);
    public double TimerOrbPerimeterUnits => Math.PI * 36d / 3d;
    public bool ShowExpandedMediaRing => Settings.ShowMedia && HasArtwork && Settings.ShowMediaProgressRing && HasMediaDuration;
    public bool ShowMedia => Settings.ShowMedia;
    public bool ScrollTitles => Settings.ScrollLongTitles;
    public bool ShowVolume => Settings.ShowVolume && Audio.Availability == AudioAvailability.Available;
    public bool ShowBattery => Settings.ShowBattery && Battery.IsAvailable;
    public bool IsCharging => ShowBattery && Battery.IsCharging;
    public bool ShowBatteryLevel => ShowBattery && !Battery.IsCharging;
    // Keep the compact island calm: when plugged in, use the right edge for a
    // tiny charging readout instead of trying to squeeze in both the clock and
    // battery percentage.
    public bool IsPowerConnected => ShowBattery && Battery.IsPluggedIn;
    public bool ShowCompactChargingIndicator => IsPowerConnected;
    public bool ShowCompactSecondary => !IsPowerConnected;
    public bool ShowClock => Settings.ShowClock;
    public bool ShowTimerAlarm => Settings.ShowTimerAlarm;
    public bool DebugOverlay => Settings.DebugOverlay;
    public bool IsReducedMotion => Settings.AnimationIntensity == AnimationIntensity.Reduced || !System.Windows.SystemParameters.ClientAreaAnimation;
    public bool IsPlaying => Media.IsPlaying;
    public bool IsMuted => Audio.SystemMuted;
    private bool _visualizerSurfaceVisible = true;
    public bool VisualizerSurfaceVisible
    {
        get => _visualizerSurfaceVisible;
        set { if (_visualizerSurfaceVisible == value) return; _visualizerSurfaceVisible = value; SyncVisualizerTicker(); UpdateQuote(); }
    }
    public bool IsAudioActive => Audio.Availability == AudioAvailability.Available && Audio.ActiveAudioOutput && !Audio.SystemMuted;
    public bool ShowAudioStatusText => !IsAudioActive;
    public bool ShowDate => Settings.ShowDate;
    public bool ShowCompactDate => Settings.ShowCompactDate && !IsHolePunchMode;
    public bool ShowCompactBattery => ShowBattery && !ShowCompactDate;
    public string? DateToolTip => ShowDate || Settings.ShowCompactDate ? DateLongText : null;
    public bool ShowClockOrDate => ShowClock || ShowDate;
    public string CompactDateText => _now.ToString("m", System.Globalization.CultureInfo.CurrentCulture);
    public bool IsAppleStyle => Settings.IslandVisualMode == IslandVisualMode.Apple;
    public bool IsStatsStyle => Settings.IslandVisualMode == IslandVisualMode.Stats;
    // ===== Mic / camera in-use indicators (read from the Windows privacy consent store) =====
    public bool ShowCameraInUse => Settings.ShowPrivacyIndicators && _privacy.Camera;
    public bool ShowMicInUse => Settings.ShowPrivacyIndicators && _privacy.Microphone;
    public bool ShowRecording => Settings.ShowPrivacyIndicators && Settings.ShowObsRecording && _privacy.Recording;
    public bool ShowPrivacyInUse => ShowCameraInUse || ShowMicInUse || ShowRecording;
    public string CameraDetail => "Camera · " + FormatAppList(_privacy.CameraApps);
    public string MicDetail => "Mic · " + FormatAppList(_privacy.MicrophoneApps);
    public bool InlineSensors => !IsStatsStyle && ShowCompactMediaContent && ShowCompactStatusContent;
    public string PrivacyActivityText => ShowRecording ? "OBS recording" : (ShowCameraInUse, ShowMicInUse) switch
    {
        (true, true) => "Camera and microphone in use",
        (true, false) => "Camera in use",
        (false, true) => "Microphone in use",
        _ => "No sensor activity"
    };
    public IReadOnlyList<string> PrivacyCameraApps => ShowCameraInUse ? _privacy.CameraApps : Array.Empty<string>();
    public IReadOnlyList<string> PrivacyMicApps => ShowMicInUse ? _privacy.MicrophoneApps : Array.Empty<string>();
    public bool HasPrivacySource => ShowPrivacyInUse && PrivacySourceNames.Count > 0;
    public IReadOnlyList<string> PrivacySourceNames
    {
        get
        {
            if (!ShowPrivacyInUse) return Array.Empty<string>();
            return _privacy.CameraApps
                .Concat(_privacy.MicrophoneApps).Concat(ShowRecording ? new[] {"OBS Studio"} : Array.Empty<string>())
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
                .Take(4)
                .ToArray();
        }
    }
    /// <summary>Compact one-liner for the expanded card, e.g. "Chrome" or "Chrome • Teams".</summary>
    public string PrivacySourceText => HasPrivacySource
        ? string.Join(" • ", PrivacySourceNames)
        : string.Empty;
    /// <summary>Sensor-grouped detail for tooltips / screen readers.</summary>
    public string PrivacyDetailText
    {
        get
        {
            if (!ShowPrivacyInUse) return PrivacyActivityText;
            var parts = new List<string>();
            if (ShowRecording) parts.Add("Recording · OBS Studio");
            if (ShowCameraInUse) parts.Add("Camera: " + FormatAppList(_privacy.CameraApps));
            if (ShowMicInUse) parts.Add("Microphone: " + FormatAppList(_privacy.MicrophoneApps));
            var sources = string.Join("  •  ", parts);
            return $"{PrivacyActivityText} — {sources}";
        }
    }
    private static string FormatAppList(IReadOnlyList<string> apps)
    {
        if (apps.Count == 0) return "Unknown app";
        var shown = apps.Take(3);
        var text = string.Join(", ", shown);
        if (apps.Count > 3) text += $" +{apps.Count - 3} more";
        return text;
    }
    public string PrivacyActivityGlyph => ShowRecording ? "\uE7C8" : ShowCameraInUse
        ? char.ConvertFromUtf32(0xE714)
        : char.ConvertFromUtf32(0xE720);
    public MediaBrush PrivacyIndicatorBrush => FrozenBrush(ShowRecording ? "#FFFF525A" : ShowCameraInUse ? "#FF30D158" : "#FFFF9F0A");
    public int PrivacySeq => _privacySeq;

    // ===== AirPods =====
    public AirPodsState AirPods => _airPods;
    public bool ShowAirPods => _airPods.IsConnected && _airPods.IsAvailable && !FocusModeEnabled;
    public bool ShowAirPodsCard => ShowAirPods;
    public string AirPodsName => _airPods.DisplayName;
    public string AirPodsModelName => _airPods.ModelName;
    public string AirPodsLeftBatteryText => FormatAirPodsBattery(_airPods.LeftBatteryPercent);
    public string AirPodsRightBatteryText => FormatAirPodsBattery(_airPods.RightBatteryPercent);
    public string AirPodsCaseBatteryText => FormatAirPodsBattery(_airPods.CaseBatteryPercent);
    public string AirPodsBatterySummary
    {
        get
        {
            var parts = new List<string>();
            if (_airPods.LeftBatteryAvailable) parts.Add($"L {FormatAirPodsBattery(_airPods.LeftBatteryPercent)}{(_airPods.LeftCharging ? " ⚡" : "")}");
            if (_airPods.RightBatteryAvailable) parts.Add($"R {FormatAirPodsBattery(_airPods.RightBatteryPercent)}{(_airPods.RightCharging ? " ⚡" : "")}");
            if (_airPods.CaseBatteryAvailable) parts.Add($"Case {FormatAirPodsBattery(_airPods.CaseBatteryPercent)}{(_airPods.CaseCharging ? " ⚡" : "")}");
            return parts.Count > 0 ? string.Join("  •  ", parts) : "Connected";
        }
    }
    public string AirPodsCompactBatteryText
    {
        get
        {
            var parts = new List<string>();
            if (_airPods.LeftBatteryAvailable) parts.Add($"L {FormatAirPodsBattery(_airPods.LeftBatteryPercent)}");
            if (_airPods.RightBatteryAvailable) parts.Add($"R {FormatAirPodsBattery(_airPods.RightBatteryPercent)}");
            if (_airPods.CaseBatteryAvailable) parts.Add($"C {FormatAirPodsBattery(_airPods.CaseBatteryPercent)}");
            return parts.Count > 0 ? string.Join("  ", parts) : "Connected";
        }
    }
    public bool ShowAirPodsLeft => _airPods.LeftBatteryAvailable;
    public bool ShowAirPodsRight => _airPods.RightBatteryAvailable;
    public bool ShowAirPodsCase => _airPods.CaseBatteryAvailable;
    public bool AirPodsLeftCharging => _airPods.LeftCharging;
    public bool AirPodsRightCharging => _airPods.RightCharging;
    public bool AirPodsCaseCharging => _airPods.CaseCharging;

    private static string FormatAirPodsBattery(int? percent)
    {
        if (!percent.HasValue) return "—";
        var value = Math.Clamp(percent.Value, 0, 100);
        if (value < 100 && value % 10 == 0)
            return $"{value}-{value + 9}%";
        return $"{value}%";
    }
    public string AirPodsStatusText
    {
        get
        {
            if (!_airPods.IsConnected) return string.Empty;
            if (_airPods.BothInCase && _airPods.CaseLidOpen) return "Case open";
            if (_airPods.BothInEar) return "In ear";
            if (_airPods.LeftInEar) return "Left in ear";
            if (_airPods.RightInEar) return "Right in ear";
            if (_airPods.BothInCase) return "In case";
            return "Connected";
        }
    }

    // ===== Per-element font sizes (each = default × element% × interface%) =====
    private double Scaled(int elementPercent, double baseSize, bool isGlyph = false) =>
        baseSize * Math.Clamp(elementPercent, 60, 160) / 100.0 * InterfaceScaleFactor * (isGlyph ? 1 : IslandFontSizeFactor);
    public double IslandFontSizeFactor => Math.Clamp(Settings.IslandFontSizePercent,
        AppSettings.MinimumIslandFontSizePercent, AppSettings.MaximumIslandFontSizePercent) / 100d;
    public double InterfaceScaleFactor => Math.Clamp(Settings.InterfaceScale, 70, 150) / 100.0;
    public double ClockFontSize => Scaled(Settings.ClockSize, 17);
    public double DateFontSize => Scaled(Settings.DateSize, 10);
    public double BatteryGlyphFontSize => Scaled(Settings.BatterySize, 11, isGlyph: true);
    public double BatteryTextFontSize => Scaled(Settings.BatterySize, 10);
    public double ChargingGlyphFontSize => Scaled(Settings.BatterySize, 11, isGlyph: true);
    public double ChargingTextFontSize => Scaled(Settings.BatterySize, 11);
    public double CompactChargingTextFontSize => Scaled(Settings.BatterySize, 10);
    public double MediaTitleFontSize => Scaled(Settings.MediaTitleSize, 14);
    public double MediaArtistFontSize => Scaled(Settings.MediaArtistSize, 11);
    public double VolumeFontSize => Scaled(Settings.VolumeSize, 13);
    public double CompactGlyphFontSize => Scaled(Settings.CompactTextSize, 12, isGlyph: true);
    public double CompactPrimaryFontSize => Scaled(Settings.CompactTextSize, 13);
    public double CompactSecondaryFontSize => Scaled(Settings.CompactTextSize, 11);
    public double CompactClockFontSize => Scaled(Settings.CompactTextSize, 11);
    public double ExpandedMediaTitleFontSize => Scaled(Settings.MediaTitleSize, 18);
    public double ExpandedMediaArtistFontSize => Scaled(Settings.MediaArtistSize, 13);

    // ===== Focus mode / Weather =====
    public bool FocusModeEnabled => Settings.FocusModeEnabled;
    public string FocusModeText => FocusModeEnabled ? "Focus on" : "Focus off";
    public bool ShowWeather => !FocusModeEnabled && Settings.ShowWeather;
    internal DateTimeOffset? LastWeatherReading => _weatherService.LastReading;
    internal Task RefreshWeatherAsync() => _weatherService.RefreshAsync();
    public string WeatherGlyph => _weather?.Glyph ?? char.ConvertFromUtf32(0xE753);
    public string WeatherTempText => _weather?.TempText
        ?? (string.IsNullOrWhiteSpace(Settings.WeatherLocation) ? "Set location" :
            _weatherService.LocationNotFound ? "Not found" : _weatherService.LastRefreshFailed ? "Unavailable" : "Loading…");
    public string WeatherDescText => _weather?.Description
        ?? (string.IsNullOrWhiteSpace(Settings.WeatherLocation) ? "Open Settings to choose a city" :
            _weatherService.LocationNotFound ? "Location not found" : _weatherService.LastRefreshFailed ? "Weather unavailable" : Settings.WeatherLocation);
    public string WeatherCityText => _weather?.City ?? Settings.WeatherLocation;
    public string WeatherSummaryText => _weather is not null && WeatherStatusText.Length > 0
        ? $"{WeatherDescText} · {WeatherStatusText}" : WeatherDescText;
    public string WeatherStatusText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Settings.WeatherLocation)) return "Choose a location in Settings";
            if (_weather is null) return _weatherService.LocationNotFound ? "Location not found" :
                _weatherService.LastRefreshFailed ? "Weather unavailable" : "Getting weather…";
            if (_weatherService.LastReading is not { } reading) return "";
            var age = DateTimeOffset.Now - reading;
            if (!_weatherService.LastRefreshFailed && age <= _weatherService.FreshnessLimit) return "";
            var minutes = Math.Max(1, (int)age.TotalMinutes);
            var lastUpdate = minutes < 60 ? $"Updated {minutes}m ago" : $"Updated {minutes / 60}h ago";
            return _weatherService.LastRefreshFailed ? lastUpdate + " · refresh failed" : lastUpdate;
        }
    }

    // ===== System monitor =====
    public bool ShowSystemMonitor => !FocusModeEnabled && Settings.ShowSystemMonitor;
    public bool ShowCompactRam => Settings.ShowRamInCompact;
    public string CpuText => _sysStats.HasCpu ? $"{_sysStats.CpuPercent}%" : "—";
    public string RamText => _sysStats.HasRam ? $"{_sysStats.RamPercent}%" : "—";
    public string NetText => _sysStats.HasNetwork ? _sysStats.NetworkText : "—";
    // Numeric RAM load (0–100) for the mini-card progress bar in the redesigned status panel.
    public double RamPercentValue => Math.Clamp(_sysStats.RamPercent, 0, 100);
    // Rolling network-throughput sparkline (last N samples, drawn into a small box).
    private const int SparkHistoryLength = 24;
    private readonly Queue<double> _netHistory = new();
    private PointCollection _netSparkline = Sparkline([], 46, 16);
    public PointCollection NetSparkline => _netSparkline; // auto-scaled to the window's peak

    // Builds a polyline for a series in a w×h box. Without fixed bounds it auto-scales to the sample range.
    private static PointCollection Sparkline(IEnumerable<double> source, double w, double h, double? fixedMin = null, double? fixedMax = null)
    {
        var samples = source as IReadOnlyList<double> ?? source.ToArray();
        var pts = new PointCollection();
        if (samples.Count == 0)
        {
            pts.Add(new System.Windows.Point(0, h));
            pts.Add(new System.Windows.Point(w, h));
            pts.Freeze();
            return pts;
        }
        var min = fixedMin ?? samples.Min();
        var max = fixedMax ?? samples.Max();
        var range = Math.Max(1e-9, max - min);
        var step = samples.Count > 1 ? w / (samples.Count - 1) : w;
        for (int i = 0; i < samples.Count; i++)
        {
            var x = i * step;
            var norm = Math.Clamp((samples[i] - min) / range, 0, 1);
            pts.Add(new System.Windows.Point(x, h - norm * (h - 1) - 0.5));
        }
        pts.Freeze();
        return pts;
    }

    // ===== Countdown =====
    public bool ShowCountdown => !FocusModeEnabled && Settings.ShowCountdown && !string.IsNullOrWhiteSpace(Settings.CountdownDate);
    public string CountdownText
    {
        get
        {
            if (!DateTime.TryParse(Settings.CountdownDate, out var target)) return string.Empty;
            var days = (target.Date - _now.Date).Days;
            var label = string.IsNullOrWhiteSpace(Settings.CountdownLabel) ? "" : " · " + Settings.CountdownLabel;
            return days > 0 ? $"{days}d{label}" : days == 0 ? $"Today{label}" : $"{-days}d ago{label}";
        }
    }

    // ===== World clocks =====
    public bool ShowWorldClocks => !FocusModeEnabled && Settings.ShowWorldClocks && WorldClocks.Count > 0;
    public IReadOnlyList<WorldClock> WorldClocks => _worldClocks;
    private static string ShortZone(string id)
    {
        var t = id.Replace(" Standard Time", "").Replace(" Daylight Time", "");
        var slash = t.LastIndexOf('/');
        return (slash >= 0 ? t[(slash + 1)..] : t).Replace('_', ' ');
    }

    // ===== Stocks =====
    public bool ShowStocks => !FocusModeEnabled && Settings.ShowStocks && _stocks.Count > 0;
    public IReadOnlyList<StockTile> Stocks => _stockTiles;

    // ===== Next meeting =====
    public bool ShowNextMeeting => !FocusModeEnabled && Settings.ShowNextMeeting;
    public string MeetingTitle => _meeting?.Title ?? CalendarStatusText;
    public string MeetingWhen => _meeting?.CountdownText ?? (_calendarService.Status.State == IntegrationState.Ready ? "" : "Open Settings to resolve");
    public bool HasMeetingJoin => Uri.TryCreate(_meeting?.JoinUrl, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    public bool ShowHeaderMeeting => MeetingDue;

    // ===== Battery time =====
    public bool ShowBatteryTime => Settings.ShowBatteryTime && Battery.IsAvailable && !Battery.IsCharging && Battery.MinutesRemaining > 0;
    public string BatteryTimeText => Battery.TimeRemainingText;

    // ===== Quick launch =====
    public bool ShowQuickLaunch => !FocusModeEnabled && Settings.ShowQuickLaunch && LaunchItems.Count > 0;
    public IReadOnlyList<LaunchEntry> LaunchItems => _launchItems;

    public bool ShowClipboard => Settings.ShowClipboard;
    // True when any of the grouped live-activity widgets is enabled (so the panel can be shown/hidden cleanly).
    public bool ShowGraphiteWidgets => !FocusModeEnabled && (ShowStocks || ShowCountdown || ShowNextMeeting || (ShowWorldClocks && !InlineWorldClock) || ShowBatteryTime);
    public bool ShowGraphiteAccessories => ShowAirPodsCard || ShowGraphiteWidgets;
    public bool ShowWidgetsPanel => !FocusModeEnabled && (ShowWeather || ShowStocks || ShowCountdown || ShowNextMeeting
        || ShowWorldClocks || ShowBatteryTime || ShowConnectivity);
    public Thickness LiveWidgetRailMargin => new(ShowAirPodsCard ? 8 : 0, 8, 0, 0);
    public double LiveWidgetRailWidth => WindowSizingPolicy.WidgetViewport(AccessoryLaneWidth, ShowAirPodsCard);
    private double _accessoryLaneWidth = 688;
    private double AccessoryLaneWidth => _accessoryLaneWidth;
    public void SetAccessoryLaneWidth(double width)
    {
        if (!double.IsFinite(width) || width <= 0 || Math.Abs(_accessoryLaneWidth - width) < 1) return;
        _accessoryLaneWidth = width; RaiseLiveWidgetLayoutProperties();
    }
    private int LiveWidgetCount =>
        (ShowWeather ? 1 : 0) +
        (ShowCountdown ? 1 : 0) +
        (ShowNextMeeting ? 1 : 0) +
        (ShowBatteryTime ? 1 : 0) +
        (ShowWorldClocks ? WorldClocks.Count : 0) +
        (ShowStocks ? Stocks.Count : 0) +
        (ShowConnectivity ? 1 : 0);
    private double GetLiveWidgetCardWidth(double minimum) => ShowAirPodsCard
        ? minimum
        : WindowSizingPolicy.WidgetWidth(LiveWidgetRailWidth, LiveWidgetCount, minimum);
    public double WeatherWidgetWidth => GetLiveWidgetCardWidth(180d);
    public double CountdownWidgetWidth => GetLiveWidgetCardWidth(136d);
    public double MeetingWidgetWidth => GetLiveWidgetCardWidth(190d);
    public double BatteryTimeWidgetWidth => GetLiveWidgetCardWidth(142d);
    public double StockWidgetWidth => Math.Min(340, GetLiveWidgetCardWidth(244));
    public double SmallLiveWidgetWidth => GetLiveWidgetCardWidth(132d);
    public bool ShowConnectivity => Settings.ShowConnectivity;
    public bool WifiConnected => _wifiConnected;
    public bool ShowCompactWifiFeedback => _compactWifiFeedback;
    public string WifiStatusText => WifiConnected ? "Connected" : "Offline";
    public MediaBrush WifiStatusBrush => FrozenBrush(WifiConnected ? "#FF30D158" : "#FFFF9F0A");
    public bool BluetoothAvailable => _airPods.IsAvailable;
    public string BluetoothStatusText => BluetoothAvailable ? "Available" : "Unavailable";
    public MediaBrush BluetoothStatusBrush => FrozenBrush(BluetoothAvailable ? "#FF30D158" : "#FFFF9F0A");
    private async Task RefreshWifiAsync()
    {
        if (_disposed || !Settings.ShowConnectivity) return;
        if (_wifiRefreshInProgress) { _wifiRefreshRequested = true; return; }
        _wifiRefreshInProgress = true;
        try
        {
            var connected = await Task.Run(IsWifiConnected);
            await OnUiAsync(() =>
            {
                if (!_disposed && Settings.ShowConnectivity) UpdateWifiState(connected);
            });
        }
        finally
        {
            await OnUiAsync(() =>
            {
                _wifiRefreshInProgress = false;
                if (!_wifiRefreshRequested) return;
                _wifiRefreshRequested = false;
                if (!_disposed && Settings.ShowConnectivity) _ = RefreshWifiAsync();
            });
        }
    }
    private void UpdateWifiState(bool connected)
    {
        var changed = _wifiInitialized && _wifiConnected != connected;
        _wifiInitialized = true;
        if (_wifiConnected != connected)
        {
            _wifiConnected = connected;
            RaiseMany(nameof(WifiConnected), nameof(WifiStatusText), nameof(WifiStatusBrush));
        }
        if (!changed) return;
        _compactWifiFeedback = true;
        RaisePropertyChanged(nameof(ShowCompactWifiFeedback));
        _wifiFeedbackTimer.Stop();
        _wifiFeedbackTimer.Start();
    }
    private static bool IsWifiConnected()
    {
        try { return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && n.OperationalStatus == OperationalStatus.Up); }
        catch { return false; }
    }
    private void RaiseLiveWidgetLayoutProperties() => RaiseMany(
        nameof(LiveWidgetRailWidth), nameof(LiveWidgetRailMargin), nameof(WeatherWidgetWidth), nameof(CountdownWidgetWidth),
        nameof(MeetingWidgetWidth), nameof(BatteryTimeWidgetWidth), nameof(SmallLiveWidgetWidth), nameof(StockWidgetWidth));
    // Secondary widgets surfaced under the status panel in the redesigned expanded island (weather and the
    // system monitor get their own cards, so they're excluded here). Collapses the strip when nothing's on.
    public bool ShowStatusExtras => ShowBatteryLevel || IsCharging
        || (!FocusModeEnabled && (ShowStocks || ShowCountdown || ShowNextMeeting || ShowWorldClocks))
        || ShowBatteryTime;

    // ===== Outer island corner radius (user-chosen via the slider, 0–48 DIP) =====
    private double ClampedCornerRadius => Math.Clamp(Settings.IslandCornerRadius, 0, 48);
    public bool IsTopNotch => Settings.TopNotchMode;
    public CornerRadius IslandCornerRadius => new(ClampedCornerRadius);
    public CornerRadius IslandInnerCornerRadius => new(Math.Max(0, ClampedCornerRadius - 1));

    // ===== Notification banner (transient) =====
    public bool ShowNotification => !IsLockBannerActive && _notification is not null && NotificationContent.HasVisibleContent(_notification) && Settings.ShowNotifications && !FocusModeEnabled && !SuppressOrdinaryBanners;
    public string NotificationApp => _notification?.App ?? string.Empty;
    public string NotificationTitle => _notification?.Title ?? string.Empty;
    public string NotificationBody => _notification?.Body ?? string.Empty;
    public int NotificationSeq => _notificationSeq;
    public ObservableCollection<NotificationHistoryItem> NotificationHistory { get; } = [];
    public bool HasNotificationHistory => NotificationHistory.Count > 0;
    public bool ShowEmptyNotificationHistory => !HasNotificationHistory;

    // ===== Unified banner (Windows notification, volume warning, or AirPods) =====
    // Privacy activity has its own attached indicator/drop-down presentation in IslandWindow.
    public bool IsAirPodsBannerActive => !IsLockBannerActive && _airPodsBannerActive && !FocusModeEnabled && !ShowNotification
        && !(_volumeWarningActive && Settings.VolumeWarningEnabled);
    public bool ShowBanner => IsLockBannerActive || !SuppressOrdinaryBanners && (ShowNotification || (_volumeWarningActive && Settings.VolumeWarningEnabled && !FocusModeEnabled)
        || IsAirPodsBannerActive);
    public string BannerApp
    {
        get
        {
            if (IsLockBannerActive) return "Keyboard";
            if (ShowNotification) return NotificationContent.Truncate(NotificationApp, 48);
            if (_volumeWarningActive && Settings.VolumeWarningEnabled) return "Volume";
            if (IsAirPodsBannerActive) return _airPods.DisplayName;
            return string.Empty;
        }
    }
    public string BannerTitle
    {
        get
        {
            if (IsLockBannerActive) return _lockFeedbackText;
            if (ShowNotification) return Settings.ShowNotificationPreviews ? NotificationContent.Truncate(NotificationTitle, 120) : "New notification";
            if (_volumeWarningActive && Settings.VolumeWarningEnabled) return "High volume";
            if (IsAirPodsBannerActive) return BuildAirPodsBannerTitle();
            return string.Empty;
        }
    }
    public string BannerBody
    {
        get
        {
            if (IsLockBannerActive) return "";
            if (ShowNotification) return Settings.ShowNotificationPreviews ? NotificationContent.Truncate(NotificationBody, 260) : string.Empty;
            if (_volumeWarningActive && Settings.VolumeWarningEnabled) return $"Volume is at {_lastWarnedVolumePercent}% — consider lowering it to protect your hearing.";
            if (IsAirPodsBannerActive) return BuildAirPodsBannerBody();
            return string.Empty;
        }
    }
    // Increments once per new banner event so the view plays the entrance animation exactly once.
    public int BannerSeq => _bannerSeq;

    private string BuildAirPodsBannerTitle()
    {
        var parts = new List<string>();
        if (_airPods.LeftBatteryAvailable) parts.Add($"L {FormatAirPodsBattery(_airPods.LeftBatteryPercent)}{(_airPods.LeftCharging ? " ⚡" : "")}");
        if (_airPods.RightBatteryAvailable) parts.Add($"R {FormatAirPodsBattery(_airPods.RightBatteryPercent)}{(_airPods.RightCharging ? " ⚡" : "")}");
        if (_airPods.CaseBatteryAvailable) parts.Add($"Case {FormatAirPodsBattery(_airPods.CaseBatteryPercent)}{(_airPods.CaseCharging ? " ⚡" : "")}");
        if (parts.Count == 0) return _airPods.ModelName;
        return string.Join("   ", parts);
    }

    private string BuildAirPodsBannerBody()
    {
        var details = new List<string>();
        if (_airPods.BothInCase && _airPods.CaseLidOpen) details.Add("Case open");
        else if (_airPods.BothInCase) details.Add("In case");
        if (_airPods.LeftInEar || _airPods.RightInEar)
        {
            if (_airPods.BothInEar) details.Add("In ear");
            else if (_airPods.LeftInEar) details.Add("Left in ear");
            else if (_airPods.RightInEar) details.Add("Right in ear");
        }
        if (_airPods.LeftCharging || _airPods.RightCharging || _airPods.CaseCharging)
        {
            var ch = new List<string>();
            if (_airPods.LeftCharging) ch.Add("L charging");
            if (_airPods.RightCharging) ch.Add("R charging");
            if (_airPods.CaseCharging) ch.Add("Case charging");
            if (ch.Count > 0) details.Add(string.Join(", ", ch));
        }
        return details.Count > 0 ? string.Join("  •  ", details) : "Connected";
    }

    // ===== Audio spectrum (real, from loopback) =====
    public bool UseRealSpectrum => Settings.RealAudioSpectrum && _spectrumService.IsActive && IsAudioActive;
    public bool ShowAnimatedWave => IsAudioActive && !UseRealSpectrum;
    public bool ShowMusicVisualizer => Settings.ShowMusicVisualizer && IsAudioActive;
    // Compact-island equalizer: same live bars as the expanded visualizer, but gated behind
    // its own option so the collapsed pill stays calm unless the user opts in. Q and the
    // Q-compare surface own the compact lane while active, so hide there to avoid overlap.
    public bool ShowCompactEqualizer => Settings.ShowEqualizerInCompact && IsAudioActive && !ShowQInCompact && !QShowCompactComparison && !IsHolePunchMode;
    public double VisualizerBar0Height => VisualizerHeight(0);
    public double VisualizerBar1Height => VisualizerHeight(1);
    public double VisualizerBar2Height => VisualizerHeight(2);
    public double VisualizerBar3Height => VisualizerHeight(3);
    public double VisualizerBar4Height => VisualizerHeight(4);
    public double VisualizerBar5Height => VisualizerHeight(5);
    public double VisualizerBar6Height => VisualizerHeight(6);
    private double VisualizerHeight(int index)
    {
        // Motion is advanced on the visualizer timer so bars interpolate smoothly instead of
        // jumping between raw analyzer frames.
        return 6 + (Math.Clamp(_visualizerMotion.Level(index), 0, 1) * 20);
    }
    private void UpdateVisualizerMotion(double elapsedSeconds, bool lively)
    {
        if (UseRealSpectrum && HasUsableSpectrum())
        {
            _visualizerMotion.Advance(_spectrum, elapsedSeconds, lively);
            return;
        }

        // Keep the bars moving when loopback reports active but the sampled audio is below
        // the analyzer floor (or the capture stream temporarily contains silence).
        if (lively)
            _visualizerPhase += elapsedSeconds * 7.5;

        Span<double> targets = stackalloc double[VisualizerMotion.BandCount];
        for (var band = 0; band < VisualizerMotion.BandCount; band++)
            targets[band] = 0.05 + (0.85 * ((Math.Sin((_visualizerPhase * (0.85 + (band * 0.08))) + (band * 0.9)) + 1) / 2));
        _visualizerMotion.Advance(targets, elapsedSeconds, lively);
    }
    private bool HasUsableSpectrum()
    {
        foreach (var band in _spectrum)
            if (band >= MinimumVisibleSpectrumLevel)
                return true;
        return false;
    }
    private static readonly System.ComponentModel.PropertyChangedEventArgs[] VisualizerChanges =
    [
        new(nameof(VisualizerBar0Height)), new(nameof(VisualizerBar1Height)), new(nameof(VisualizerBar2Height)),
        new(nameof(VisualizerBar3Height)), new(nameof(VisualizerBar4Height)), new(nameof(VisualizerBar5Height)),
        new(nameof(VisualizerBar6Height))
    ];

    private void RaiseVisualizerProperties()
    {
        foreach (var change in VisualizerChanges) RaiseCachedPropertyChanged(change);
    }
    private bool ShouldAnimateVisualizer => !_disposed && VisualizerSurfaceVisible && !TimerEditorOpen &&
        !ShowQSurface && IsAudioActive && (IsExpanded ? ShowMusicVisualizer : ShowCompactEqualizer);

    private void SyncVisualizerTicker()
    {
        var animate = ShouldAnimateVisualizer;
        _spectrumService.SetAnalysisRequested(animate && Settings.RealAudioSpectrum);
        if (animate == _visualizerTimer.IsEnabled) return;
        if (animate)
        {
            // Resume from a fresh frame interval, never integrate the hidden/idle time.
            _visualizerClock.Restart();
            _visualizerTimer.Start();
        }
        else
        {
            _visualizerTimer.Stop();
            _visualizerClock.Reset();
        }
    }
    public double SpectrumBand0 => Band(0);
    public double SpectrumBand1 => Band(1);
    public double SpectrumBand2 => Band(2);
    public double SpectrumBand3 => Band(3);
    public double SpectrumBand4 => Band(4);
    public double SpectrumBand5 => Band(5);
    public double SpectrumBand6 => Band(6);
    private double Band(int i) => i < _spectrum.Length ? Math.Clamp(_spectrum[i], 0, 1.0) : 0;

    // ===== Expanded module order (album is fixed at column 0; these occupy 1..3) =====
    private string[] Order => _expandedOrder;
    public int MediaColumn => ColumnOf("media", 1);
    public int VolumeColumn => ColumnOf("volume", 2);
    public int StatusColumn => ColumnOf("status", 3);
    private int ColumnOf(string key, int fallback)
    {
        var i = Array.IndexOf(Order, key);
        return i < 0 ? fallback : i + 1;
    }

    // ===== Behaviour =====
    public bool PinExpanded => KeepExpanded || (Settings.AlwaysExpanded && !IsHolePunchMode) || (VoiceBusy && Settings.QAutoExpandIsland && !CompactVoiceActive);
    public string PlaybackLabel => Media.PlaybackState switch
    {
        MediaPlaybackState.Playing => "NOW PLAYING",
        MediaPlaybackState.Paused => "PAUSED",
        _ => "MEDIA"
    };
    public string MediaTitle => Media.HasSession ? (Media.DisplayTitle ?? "Media") : "No media playing";
    public string MediaArtist => Media.HasSession
        ? Media.DisplayArtist
        : "Start playback in any supported app";
    public string PlayPauseGlyph => Media.IsPlaying ? "\uE769" : "\uE768";
    // Keep the progress binding read-only at runtime; WPF otherwise attempts to write back
    // when the ProgressBar initializes and aborts startup.
    public double MediaProgress
    {
        get => Media.Duration.TotalSeconds <= 0 ? 0
            : Math.Clamp(Media.Position.TotalSeconds / Media.Duration.TotalSeconds * 100, 0, 100);
        set { }
    }
    public bool ShowMediaTimes => Media.HasSession && Media.Duration.TotalSeconds > 0;
    public string CompactStatusText => Media.IsPlaying && ShowMediaTimes ? MediaTimeRemaining : ClockTimeText;
    public string MediaElapsedText => ShowMediaTimes ? FormatClockTime(Media.Position) : string.Empty;
    public string MediaTotalText => ShowMediaTimes ? FormatClockTime(Media.Duration) : string.Empty;
    public string MediaTimeRemaining
    {
        get
        {
            if (!ShowMediaTimes) return string.Empty;
            var remaining = Media.Duration - Media.Position;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            return "-" + FormatClockTime(remaining);
        }
    }
    // The trailing label honours the "Song time remaining" toggle: countdown when on, total length when off.
    public string MediaTrailingTimeText => Settings.ShowSongTimeRemaining ? MediaTimeRemaining : MediaTotalText;
    private static string FormatClockTime(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}"
            : $"{t.Minutes}:{t.Seconds:D2}";
    }
    // "NOW PLAYING" squircle chip, explicit badge and favourite heart for the redesigned media card.
    public bool ShowNowPlaying => Media.HasSession;
    public bool ShowExplicitBadge => Media.HasSession && Media.IsExplicit;
    private bool _isFavorite;
    public bool IsFavorite { get => _isFavorite; private set { if (SetProperty(ref _isFavorite, value)) RaisePropertyChanged(nameof(FavoriteGlyph)); } }
    public string FavoriteGlyph => IsFavorite ? "\uEB52" : "\uEB51"; // filled heart vs outline
    // Rewind / fast-forward controls (30s back, 30s forward). Enabled only when the active session reports
    // it can change position AND exposes a duration; otherwise the buttons disable and explain why via tooltip.
    private const int SeekBackSeconds = 30;
    private const int SeekForwardSeconds = 30;
    public bool CanSeek => Media.CanSeek && Media.Duration.TotalSeconds > 0;
    public string SeekBackTooltip => CanSeek ? $"Back {SeekBackSeconds} seconds" : "This source doesn't support seeking";
    public string SeekForwardTooltip => CanSeek ? $"Forward {SeekForwardSeconds} seconds" : "This source doesn't support seeking";
    public string VolumeText => $"{Audio.MasterVolumePercent}%";
    public string VolumeGlyph => Audio.SystemMuted ? "\uE74F" : Audio.MasterVolumePercent == 0 ? "\uE992" : "\uE767";
    public string AudioStatusText => Audio.StatusText;
    public string OutputDeviceText => string.IsNullOrWhiteSpace(Audio.OutputDeviceName) ? "System default" : Audio.OutputDeviceName;

    // ===== Output-device picker (populated on demand when the island's output row is clicked) =====
    public System.Collections.ObjectModel.ObservableCollection<OutputDeviceItem> OutputDevices { get; } = [];
    internal async Task<OutputDeviceItem[]> ReadOutputDevicesAsync()
    {
        var devices=await Task.Run(_audioService.GetOutputDevices);
        return devices.Select(d=>new OutputDeviceItem(d.Id,d.Name,d.Id==Audio.OutputDeviceId)).ToArray();
    }
    public void RefreshOutputDevices()
    {
        OutputDevices.Clear();
        var current = Audio.OutputDeviceId;
        foreach (var (id, name) in _audioService.GetOutputDevices())
            OutputDevices.Add(new OutputDeviceItem(id, name, string.Equals(id, current, StringComparison.Ordinal)));
    }
    public ICommand SelectOutputDeviceCommand { get; private set; } = null!;
    public string ClockText => _now.ToString(Settings.Use24HourClock
        ? (Settings.ShowSeconds ? "HH:mm:ss" : "HH:mm")
        : (Settings.ShowSeconds ? "h:mm:ss tt" : "h:mm tt"));
    // Split clock for the large expanded display: time without the meridiem, plus a separate AM/PM chip.
    public string ClockTimeText => _now.ToString(Settings.Use24HourClock
        ? (Settings.ShowSeconds ? "HH:mm:ss" : "HH:mm")
        : (Settings.ShowSeconds ? "h:mm:ss" : "h:mm"));
    public string ClockAmPm => Settings.Use24HourClock ? string.Empty : _now.ToString("tt");
    public string DateText => _now.ToString("ddd, MMM d");
    public string DateLongText => _now.ToString("dddd, MMMM d");
    public string BatteryText => !Battery.IsAvailable ? string.Empty : $"{Battery.Percentage}%";
    public string ChargingText => Battery.IsPluggedIn ? $"{Battery.Percentage}%" : string.Empty;
    public string BatteryGlyph => Battery.IsCharging ? "\uE83E" : "\uE850";
    public string TimerText => TimerAlarmService.FormatDuration(_timerAlarmService.Remaining(PrimaryTimer));
    public double TimerProgress => (PrimaryTimer.TotalSeconds <= 0 ? 0 : Math.Clamp(1 - _timerAlarmService.Remaining(PrimaryTimer).TotalSeconds / PrimaryTimer.TotalSeconds, 0, 1)) * 100;
    public string AlarmText => PrimaryAlarm.Phase switch
    {
        AlarmPhase.Ringing => "Alarm ringing",
        AlarmPhase.Snoozed => $"Snoozed until {PrimaryAlarm.SnoozeUntil:t}",
        AlarmPhase.Scheduled => $"Alarm {TimerAlarmService.FormatAlarmTime(PrimaryAlarm)}"
            + (PrimaryAlarm.Repeat == AlarmRepeat.Once ? "" : $" · {TimerAlarmService.FormatRepeat(PrimaryAlarm.Repeat)}"),
        _ => "No alarm"
    };

    public string CompactGlyph => IsQActive ? "S"
        : PrimaryActivity switch
        {
            IslandActivity.Alarm => "\uEA8F",
            IslandActivity.Timer => "\uE916",
            IslandActivity.Muted => "\uE74F",
            IslandActivity.Audio => "\uE995",
            IslandActivity.Charging => "\uE83E",
            IslandActivity.Media => Media.IsPlaying ? "\uE768" : "\uE769",
            _ => "\uE121"
        };

    public string CompactPrimaryText => IsQActive
        ? QCompactText
        : PrimaryActivity switch
        {
            IslandActivity.Alarm => PrimaryAlarm.Phase == AlarmPhase.Ringing
                ? "Alarm" : TimerAlarmService.FormatAlarmTime(PrimaryAlarm),
            IslandActivity.Timer => PrimaryTimer.Phase == TimerPhase.Completed
                ? "Timer done" : TimerText,
            IslandActivity.Muted => "Muted",
            IslandActivity.Media => Media.DisplayTitle,
            IslandActivity.Audio => "Audio active",
            IslandActivity.Charging => "Charging",
            _ => ClockText
        };

    public string CompactSecondaryText => PrimaryActivity != IslandActivity.None && Settings.ShowClock
        ? ClockText : string.Empty;

    public IslandActivity PrimaryActivity => ActivityPolicy.Select(
        _timerAlarmService.State.Alarms.Any(a => a.Phase == AlarmPhase.Ringing),
        _timerAlarmService.State.Timers.Any(t => t.Phase == TimerPhase.Completed && !t.CompletionAcknowledged),
        IsQActive && !_qInSearch, Settings.PinnedActivity, Settings.PinnedActivity == IslandActivity.Media ? Settings.ShowMedia && Media.HasSession : DisplayTimer?.Id == Settings.PinnedTimerId,
        Audio.SystemMuted, Settings.ShowMedia && Media.HasSession, Audio.ActiveAudioOutput, Battery.IsCharging);
    public ICommand PreviousCommand { get; }
    public ICommand PlayPauseCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand SeekBackCommand { get; }
    public ICommand SeekForwardCommand { get; }
    public ICommand ToggleMuteCommand { get; }
    public ICommand AdjustVolumeCommand { get; }
    public ICommand ToggleExpandedCommand { get; }
    public ICommand RefreshCodexAccountCommand { get; }
    public ICommand RefreshQModelsCommand { get; }
    public ICommand CodexPrimaryActionCommand { get; }
    public ICommand SignOutCodexCommand { get; }
    public ICommand SeekCommand { get; private set; } = null!;
    public ICommand OpenMediaAppCommand { get; private set; } = null!;
    public ICommand LaunchCommand { get; private set; } = null!;
    public ICommand OpenMeetingCommand { get; private set; } = null!;
    public ICommand ToggleFavoriteCommand { get; private set; } = null!;
    public ICommand ToggleFocusCommand { get; private set; } = null!;
    public ICommand OpenNotificationHistoryCommand { get; private set; } = null!;
    public ICommand ClearNotificationHistoryCommand { get; private set; } = null!;
    public ICommand DismissCurrentNotificationCommand { get; private set; } = null!;
    public ICommand OpenNotificationCommand { get; private set; } = null!;
    public ICommand DismissHistoryItemCommand { get; private set; } = null!;
    public ICommand OpenWifiSettingsCommand { get; private set; } = null!;
    public ICommand OpenBluetoothSettingsCommand { get; private set; } = null!;

    public void ApplySettings()
    {
        var connectivityInterval = TimeSpan.FromSeconds(Math.Clamp(Settings.ConnectivityPollSeconds, 1, 60));
        if (_connectivityTimer.Interval != connectivityInterval) _connectivityTimer.Interval = connectivityInterval;
        if (!Settings.ShowConnectivity) { _connectivityTimer.Stop(); _wifiRefreshRequested = false; _wifiInitialized = false; _wifiFeedbackTimer.Stop(); _compactWifiFeedback = false; RaisePropertyChanged(nameof(ShowCompactWifiFeedback)); }
        else if (!_disposed && !_connectivityTimer.IsEnabled)
        {
            _ = RefreshWifiAsync();
            _connectivityTimer.Start();
        }
        EnsureCompareProvider();
        if (QCompareEnabled && _qComparison.Snapshot.Left.State != QRunState.Idle
            && (_qComparison.Snapshot.Left.ProviderId != QSelectedProvider || _qComparison.Snapshot.Left.Model != QSelectedModel)) ResetComparisonAnswers();
        _mediaService.SetPreferredApp(Settings.SelectedMediaApp);
        IsDarkTheme = IsCustomTheme ? ThemePalette.Custom(Settings.CustomThemeColorHex).IsDark : _themeService.IsDark(Settings.Theme);
        ApplyExpansionPreference();
        UpdateCachedSettings();
        RaiseSettingsChanged();
        RaisePropertyChanged(nameof(PinExpanded));
        RaisePropertyChanged(nameof(UiFontFamily));
        RaiseQProperties();
    }

    private void ApplyExpansionPreference()
    {
        if (Settings.AlwaysExpanded && !IsHolePunchMode) IsExpanded = true;
        else if (IsHolePunchMode && !IsQActive && !KeepExpanded) IsExpanded = false;
    }

    // Geometry sliders can fire on every pointer move. Keep their work local to the
    // live island and preview, including the visibility changes at hole-punch size.
    internal void ApplyLayoutSettings()
    {
        ApplyExpansionPreference();
        SyncVisualizerTicker();
        RaiseLayoutProperties();
        RaiseMany(nameof(CompactMediaTitle), nameof(CompactMediaSubtitle), nameof(ShowCompactMediaContent),
            nameof(ShowCompactQContent), nameof(ShowCompactHolePunchQOutput), nameof(ShowCompactArtSurface),
            nameof(InlineSensors), nameof(ShowCompactStatusContent), nameof(ShowCompactEqualizer), nameof(ShowCompactDate),
            nameof(ShowCompactBattery), nameof(DateToolTip));
    }

    public void RememberQTarget(nint targetWindow)
    {
        if (targetWindow != nint.Zero) _qTargetWindow = targetWindow;
    }

    private CancellationTokenSource? _qActivation;
    private void CancelQActivation()
    {
        var pending = _qActivation;
        _qActivation = null;
        pending?.Cancel();
    }

    private DynamicIsland.Q.Core.QCaptureMode ScreenCaptureMode(QMode mode)
    {
        if (mode == QMode.Ask && Settings.QAskAllDisplays && System.Windows.Forms.Screen.AllScreens.Length > 1)
            return DynamicIsland.Q.Core.QCaptureMode.AllDisplays;
        return Settings.QCaptureMode == Models.QCaptureMode.ActiveMonitor
            ? DynamicIsland.Q.Core.QCaptureMode.ActiveMonitor : DynamicIsland.Q.Core.QCaptureMode.ActiveWindow;
    }

    public async Task StartQAsync(nint targetWindow = default, string? hotkeyShortcutName = null, string? initialPrompt = null)
    {
        // Publish Ready and submit the shortcut on the same dispatcher. Worker continuations
        // could otherwise submit while the UI still said Capturing and silently skip the prompt.
        var ui = System.Windows.Application.Current?.Dispatcher;
        if (ui is not null && !ui.CheckAccess())
        {
            await ui.InvokeAsync(() => StartQAsync(targetWindow, hotkeyShortcutName, initialPrompt)).Task.Unwrap();
            return;
        }
        if (!Settings.QEnabled) return;
        _qInSearch = false;
        _qScreenSession = true; QUseScreenNext = false;
        CancelQActivation();
        var activation = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Clamp(Settings.QTimeoutSeconds, 5, 300)));
        _qActivation = activation;
        bool IsCurrent() => ReferenceEquals(_qActivation, activation) && !activation.IsCancellationRequested;
        if (targetWindow != nint.Zero) _qTargetWindow = targetWindow;
        _qAutoCloseTimer.Stop();
        _qSession.Clear();
        _qComparison.Clear();
        if (Settings.QAutoExpandIsland) IsExpanded = true;
        _qSnapshot = new QSessionSnapshot(QRunState.Capturing, QMode.Ask, string.Empty, string.Empty,
            "Reading screen…", null, null, Settings.QSelectedProvider, Settings.QSelectedModel);
        RaiseQProperties();
        if (!IsCodexSelected) _ = RefreshQModelsAsync();
        if (QCompareEnabled) RefreshComparisonModels();
        try
        {
            await RefreshCodexModelsAsync();
            activation.Token.ThrowIfCancellationRequested();
            if (!IsCurrent()) return;
            var context = await _qScreen.CaptureAsync(_qTargetWindow,
                ScreenCaptureMode(QMode.Ask), activation.Token);
            activation.Token.ThrowIfCancellationRequested();
            if (!IsCurrent()) return;
            await _qSession.BeginAsync(QMode.Ask, Settings.QSelectedProvider, Settings.QSelectedModel, context, activation.Token);
            if (!IsCurrent()) return;
            var shortcutName = string.IsNullOrWhiteSpace(hotkeyShortcutName) ? null : hotkeyShortcutName.Trim();
            var shortcutPrompt = shortcutName is null ? null : Settings.QShortcuts?.FirstOrDefault(shortcut =>
                string.Equals(shortcut.Name, shortcutName, StringComparison.OrdinalIgnoreCase))?.Prompt;
            var prompt = string.IsNullOrWhiteSpace(initialPrompt) ? shortcutPrompt : initialPrompt.Trim();
            if (!string.IsNullOrWhiteSpace(prompt)) await SubmitQAsync(prompt);
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(_qActivation, activation))
            {
                _qSnapshot = _qSnapshot with { State = QRunState.Cancelled, Status = "Capture stopped", Error = null };
                RaiseQProperties();
            }
        }
        catch (Exception ex)
        {
            if (IsCurrent())
            {
                _qSnapshot = _qSnapshot with { State = QRunState.Error, Status = "Capture failed", Error = ex.Message };
                RaiseQProperties();
            }
        }
        finally
        {
            if (ReferenceEquals(_qActivation, activation)) _qActivation = null;
            activation.Dispose();
        }
    }

    public async Task SubmitQAsync(string prompt, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(prompt) || QState is QRunState.Capturing or QRunState.Listening or QRunState.Thinking or QRunState.Streaming) return;
        if (!Settings.QDisclosureAccepted)
        {
            OnUi(() => RaiseQProperties());
            return;
        }
        var captureScreen = _qScreenSession || QUseScreenNext || DynamicIsland.Q.Core.QScreenRequest.IsExplicit(prompt);
        if (QCompareEnabled)
        {
            QUseScreenNext = false;
            await SubmitComparisonAsync(prompt, captureScreen);
            return;
        }
        QUseScreenNext = false;
        var localControl = !captureScreen && _qSnapshot.Mode == QMode.Ask && _assistantControls is { } controls && AssistantControlProtocol.CanRunLocally(controls, AssistantControlProtocol.SplitSteps(prompt));
        if (!localControl) await RefreshCodexModelsAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var baseUrl = string.Equals(Settings.QSelectedProvider, "ollama", StringComparison.OrdinalIgnoreCase) ? Settings.QOllamaBaseUrl : null;
        var credential = localControl ? null : _qSecrets.Get(Settings.QSelectedProvider);
        var customSystemPrompt = _qSnapshot.Mode == QMode.Say ? Settings.QSaySystemPrompt : Settings.QAskSystemPrompt;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Settings.QTimeoutSeconds));
        await _qSession.SubmitAsync(prompt, _qSnapshot.Mode, Settings.QSelectedProvider, Settings.QSelectedModel, credential, baseUrl,
            Settings.QIncludeScreenImage,
            token => _qScreen.CaptureAsync(_qTargetWindow, ScreenCaptureMode(_qSnapshot.Mode), token),
            cancellationToken: timeout.Token,
            maxResponseTokens: Settings.QMaxResponseTokens,
            customSystemPrompt: customSystemPrompt,
            reasoningEffort: Settings.QReasoningEffort, contextPolicy: captureScreen ? QContextPolicy.Capture : QContextPolicy.None, webSearch: Settings.QWebSearchEnabled).ConfigureAwait(false);
    }

    public async Task<string?> DictateQAsync()
    {
        if (!_qSpeech.IsAvailable || _wakeTraining) return null;
        OnUi(() => _qSnapshot = _qSnapshot with { State = QRunState.Listening, Status = "Listening…", Error = null });
        var text = await _qSpeech.DictateAsync(CancellationToken.None).ConfigureAwait(false);
        OnUi(() => _qSnapshot = _qSnapshot with { State = QRunState.Ready, Status = string.IsNullOrWhiteSpace(text) ? "Ready for a question" : "Dictation ready", Prompt = text ?? string.Empty });
        RaiseQProperties();
        return text;
    }

    public void SetQMode(QMode mode)
    {
        OnUi(() =>
        {
            _qSnapshot = _qSnapshot with { Mode = mode };
            RaiseQProperties();
        });
    }

    public void AcceptQDisclosure()
    {
        Settings.QDisclosureAccepted = true;
        _ = PersistSettingsAsync();
        RaiseQProperties();
    }

    public void CancelQ()
    {
        var capturing = _qActivation is not null && QState == QRunState.Capturing;
        CancelQActivation(); _qAutoCloseTimer.Stop(); _qComparison.Cancel(); _qSession.Cancel();
        if (capturing) { _qSnapshot = _qSnapshot with { State = QRunState.Cancelled, Status = "Capture stopped", Error = null }; RaiseQProperties(); }
    }
    public void ClearQ() { _voice?.Stop(); _qScreenSession = false; QUseScreenNext = false; CancelQActivation(); _qAutoCloseTimer.Stop(); _qComparison.Clear(); _qSession.Clear(); _responsePresentation.Clear(); IsExpanded = false; }
    public void CopyQResponse() { if (!string.IsNullOrWhiteSpace(QResponse)) System.Windows.Clipboard.SetText(QResponse); }

    private async Task RefreshCodexModelsAsync(bool force = false)
    {
        if ((!IsCodexSelected && !(QCompareEnabled && QCompareProvider == "codex")) || _codexAccount is null || (!force && _codexModels.Count > 0)) return;
        try
        {
            await _codexAccount.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            var models = _codexAccount.Snapshot.Models ?? [];
            if (models.Count == 0) return;
            await OnUiAsync(() =>
            {
                _codexModels = models;
                var changed = false;
                if (IsCodexSelected && SelectedCodexModel is null)
                {
                    Settings.QSelectedModel = models.FirstOrDefault(model => model.IsDefault)?.Id ?? models[0].Id;
                    changed = true;
                }
                changed |= NormalizeProviderReasoningEffort();
                RaiseMany(nameof(QSelectedModel), nameof(QModelOptions), nameof(QReasoningEffort), nameof(QReasoningEffortOptions));
                if (changed) _ = PersistSettingsAsync();
            }).ConfigureAwait(false);
        }
        catch
        {
            // Submission surfaces the concrete app-server/account error. Keep fallback
            // selectors available if discovery is temporarily unavailable.
        }
    }

    private async Task RefreshQModelsAsync(bool force = false)
    {
        var providerId = Settings.QSelectedProvider;
        if (string.IsNullOrWhiteSpace(providerId)) return;
        if (IsCodexSelected)
        {
            await OnUiAsync(() =>
            {
                _qModelRefreshStatus = "Loading Codex models…";
                RaisePropertyChanged(nameof(QModelRefreshStatus));
            });
            await RefreshCodexModelsAsync(force).ConfigureAwait(false);
            await OnUiAsync(() =>
            {
                if (!IsCodexSelected) return;
                _qModelRefreshStatus = _codexModels.Count > 0
                    ? $"{_codexModels.Count} Codex models available"
                    : "Sign in to Codex in Settings to load models.";
                RaisePropertyChanged(nameof(QModelRefreshStatus));
            });
            return;
        }
        await ModelCatalog.RefreshAsync(providerId, Settings.QOllamaBaseUrl, force);
    }

    private void OnModelsChanged(string providerId)
    {
        if (providerId == QCompareProvider) RaisePropertyChanged(nameof(QCompareModelOptions));
        if (providerId != QSelectedProvider) return;
        if (NormalizeProviderReasoningEffort()) _ = PersistSettingsAsync();
        RaiseMany(nameof(QModelOptions), nameof(QReasoningEffort), nameof(QReasoningEffortOptions), nameof(QModelRefreshStatus));
    }

    private async Task CodexPrimaryActionAsync()
    {
        if (_codexAccount is null) return;
        if (_codexAccount.Snapshot.IsConnected) { await _codexAccount.RefreshAsync().ConfigureAwait(false); return; }
        try
        {
            var login = await _codexAccount.StartLoginAsync().ConfigureAwait(false);
            Process.Start(new ProcessStartInfo { FileName = login.VerificationUrl, UseShellExecute = true });
            await _codexAccount.CompleteLoginAsync(login).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch { await _codexAccount.RefreshAsync().ConfigureAwait(false); }
    }

    private async Task SignOutCodexAsync()
    {
        if (_codexAccount?.Snapshot.IsConnected != true) return;
        var choice = System.Windows.MessageBox.Show(
            "Signing out here also signs out official Codex apps using this Windows profile. Continue?",
            "Sign out of ChatGPT / Codex", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
        if (choice == System.Windows.MessageBoxResult.Yes) await _codexAccount.LogoutAsync().ConfigureAwait(false);
    }

    private void OnCodexAccountChanged(CodexAccountSnapshot snapshot) => OnUi(() =>
    {
        _codexModels = snapshot.Models ?? _codexModels;
        NormalizeProviderReasoningEffort();
        RaiseMany(nameof(QProviderOptions), nameof(QSelectedProvider), nameof(QSelectedProviderLabel), nameof(QCodexIsConnected), nameof(QShowCodexSignOut), nameof(QCodexChipText), nameof(QCodexAccountDetails),
            nameof(QModelOptions), nameof(QSelectedModel), nameof(QReasoningEffortOptions), nameof(QReasoningEffort));
    });

    private bool NormalizeProviderReasoningEffort()
    {
        var normalized = IsCodexSelected
            ? CodexModelSelectionPolicy.NormalizeEffort(SelectedCodexModel, Settings.QReasoningEffort)
            : QProviderPolicy.NormalizeEffort(Settings.QSelectedProvider, Settings.QSelectedModel, Settings.QReasoningEffort);
        if (string.Equals(normalized, Settings.QReasoningEffort, StringComparison.OrdinalIgnoreCase)) return false;
        Settings.QReasoningEffort = normalized;
        return true;
    }

    private void OnQChanged(QSessionSnapshot snapshot) => OnUi(() =>
    {
        if (snapshot != _qSession.Snapshot) return;
        var textOnly = snapshot.State == QRunState.Streaming &&
            _qSnapshot.State == QRunState.Streaming &&
            snapshot == _qSnapshot with { Response = snapshot.Response };
        if (snapshot.State == QRunState.Idle) _responsePresentation.Clear();
        _qSnapshot = snapshot;
        if (textOnly)
        {
            RaiseMany(nameof(QResponse), nameof(QResponseDisplay), nameof(QCanCopyResponse), nameof(QShowResponseActions));
            OnCompactVoiceQChanged();
            return;
        }
        RaiseQProperties();
        OnCompactVoiceQChanged();
        PumpNotifications();
    });

    private void RaiseQProperties()
    {
        SyncVisualizerTicker();
        RaiseMany(nameof(QEarlierActions), nameof(QActionFeedback), nameof(QHasActionFeedback));
        RaiseComparisonProperties();
        RaisePropertyChanged(nameof(QCanChangeProvider));
        UpdateQAutoCloseTimer();
        RaiseMany(nameof(QConversationPrompts), nameof(QShowConversationPrompts), nameof(QCompactProviderLabel), nameof(QReasoningEffortLabel));
        RaiseMany(nameof(QShowThinkingBulb), nameof(QWebSourceCount), nameof(QIsSearching), nameof(QSearchUsed), nameof(QWebSources), nameof(QSearchNotice), nameof(QSearchSuggestions), nameof(QSearchStatus));
        RaiseMany(nameof(QState), nameof(AssistantMascotState), nameof(QCurrentMode), nameof(QStatusText), nameof(QHeaderStatusText), nameof(QResponse), nameof(QResponseDisplay), nameof(QPromptText), nameof(QPromptDisplay), nameof(QHasPrompt), nameof(QInlineStatusText), nameof(QShowInlineThinking), nameof(QCanStop), nameof(QCanCopyResponse), nameof(QCanRetry), nameof(QShowResponseActions), nameof(QError), nameof(QShortcuts), nameof(QHasShortcuts), nameof(QSelectedModel), nameof(QModelOptions), nameof(QReasoningEffort), nameof(QReasoningEffortOptions), nameof(QIsCodexSelected), nameof(QCodexIsConnected), nameof(QShowCodexSignOut), nameof(QCodexChipText), nameof(QCodexAccountDetails),
        nameof(QSourceText), nameof(QCompactText), nameof(IsQActive), nameof(ShowQSurface), nameof(QIsAsk), nameof(QIsSay), nameof(QIsListening),
        nameof(QNeedsConsent), nameof(QSpeechAvailable), nameof(QSelectedProvider), nameof(QSelectedProviderLabel), nameof(ShowCompactMediaContent), nameof(ShowCompactQContent), nameof(ShowCompactHolePunchQOutput), nameof(ShowCompactArtSurface), nameof(InlineSensors), nameof(ShowCompactStatusContent),
        nameof(PrimaryActivity), nameof(CompactGlyph), nameof(CompactPrimaryText), nameof(CompactSecondaryText), nameof(ShowCompactArt),
        nameof(ShowCompactMediaRing), nameof(ShowCompactTimerRing), nameof(ShowCompactRingTrack), nameof(ShowCompactEqualizer));
    }

    private bool _followLatestAnswer = true;
    internal bool FollowLatestAnswer
    {
        get => _followLatestAnswer;
        set
        {
            if (_followLatestAnswer == value) return;
            _followLatestAnswer = value;
            UpdateQAutoCloseTimer();
        }
    }
    private bool CanAutoCloseAssistant => FollowLatestAnswer && !HasAssistantDraft && !_qInSearch &&
        CompactVoicePolicy.AllowPanelAutoClose(Settings.QAutoCloseAfterResponse, VoiceBusy, CompactVoiceActive, QState);

    public bool HasAssistantDraft { get; private set; }
    public void SetAssistantDraftPresent(bool present)
    {
        if (HasAssistantDraft == present) return;
        HasAssistantDraft = present;
        UpdateQAutoCloseTimer();
    }

    private void UpdateQAutoCloseTimer()
    {
        _qAutoCloseTimer.Stop();
        if (!CanAutoCloseAssistant) return;
        _qAutoCloseTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(Settings.QAutoCloseDelaySeconds, 1, 300));
        _qAutoCloseTimer.Start();
    }

    private void OnMediaChanged(object? sender, MediaInfo value) => OnUi(() =>
    {
        var previous = Media;
        Media = value;
        if (Infrastructure.MediaPresentation.HasPresentationChanged(previous, value))
        {
            RaiseMediaPresentationChanged();
            return;
        }

        // The normal playing update changes only position and UpdatedAt. Refresh just the
        // progress/time bindings instead of re-evaluating the entire island twice per second.
        RaiseMany(nameof(MediaProgress), nameof(CompactStatusText), nameof(MediaElapsedText), nameof(MediaTimeRemaining),
            nameof(MediaTrailingTimeText));
    });
    private void OnAudioChanged(object? sender, AudioState value) => OnUi(() =>
    {
        var isAbove = Settings.VolumeWarningEnabled
            && value.Availability == AudioAvailability.Available
            && !value.SystemMuted
            && value.MasterVolumePercent > Settings.VolumeWarningThreshold;
        var prevAbove = _prevAboveVolumeThreshold;
        _prevAboveVolumeThreshold = isAbove;

        var previous = Audio;
        Audio = value;
        if (previous == (value with { MasterVolumePercent = previous.MasterVolumePercent }))
            RaiseMany(nameof(VolumeText), nameof(VolumeGlyph));
        else
            RaiseAudioProperties();

        if (_volumeWarningActive && value.MasterVolumePercent != _lastWarnedVolumePercent)
        {
            _lastWarnedVolumePercent=value.MasterVolumePercent;
            if (!isAbove)
            {
                _volumeWarningActive=false;
                _volumeWarningTimer.Stop();
                RaiseMany(nameof(ShowBanner),nameof(BannerApp),nameof(BannerTitle));
            }
            RaisePropertyChanged(nameof(BannerBody));
        }
        if (isAbove && !prevAbove && DateTimeOffset.Now >= _volumeWarnCooldownUntil)
            TriggerVolumeWarning(value.MasterVolumePercent);
    });
    private void OnWeatherChanged(object? sender, WeatherInfo? value) => OnUi(() =>
    {
        _weather = value;
        RaiseMany(nameof(ShowWeather), nameof(WeatherGlyph), nameof(WeatherTempText), nameof(WeatherDescText),
            nameof(WeatherCityText), nameof(WeatherStatusText), nameof(WeatherSummaryText), nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel), nameof(LiveWidgetRailWidth));
    });
    private void OnSysStatsChanged(object? sender, SystemStats value) => OnUi(() =>
    {
        var changed = _sysStats != value;
        _sysStats = value;
        var stamp = Environment.TickCount64;
        while (Performance.TryPeek(out var first) && stamp - first.At > 60000) Performance.Dequeue();
        Performance.Enqueue((stamp, value));
        if (value.HasNetwork) _netHistory.Enqueue(value.NetBytesPerSec);
        while (_netHistory.Count > SparkHistoryLength) _netHistory.Dequeue();
        _netSparkline = Sparkline(_netHistory, 46, 16);
        if (changed)
            RaiseMany(nameof(ShowSystemMonitor), nameof(ShowCompactRam), nameof(CpuText), nameof(RamText), nameof(NetText), nameof(RamPercentValue));
        RaisePropertyChanged(nameof(NetSparkline));
    });
    private void OnStocksChanged(object? sender, IReadOnlyList<StockQuote> value) => OnUi(() =>
    {
        _stocks = value;
        _stockTiles = value
            .Select(q => new StockTile(q.Symbol, q.PriceText, q.ChangeText, q.ChangePercent, q.History.Count > 1 ? Sparkline(q.History, 100, 26) : null))
            .ToArray();
        RaiseLiveWidgetLayoutProperties();
        RaiseMany(nameof(ShowStocks), nameof(Stocks), nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel), nameof(LiveWidgetRailWidth));
    });
    private void OnMeetingChanged(object? sender, MeetingInfo? value) => OnUi(() =>
    {
        _meeting = value;
        RaiseMany(nameof(ShowNextMeeting), nameof(ShowHeaderMeeting), nameof(MeetingTitle), nameof(MeetingWhen), nameof(HasMeetingJoin),
            nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel), nameof(LiveWidgetRailWidth));
    });
    private void RefreshNotificationHistory()
    {
        NotificationHistory.Clear();
        foreach (var item in _notificationHistoryService.Items)
            NotificationHistory.Add(item);
        _unseenNotifications.IntersectWith(NotificationHistory.Select(item => item.Id));
        RaisePropertyChanged(nameof(UnseenCount));
        RaisePropertyChanged(nameof(HasNotificationHistory));
        RaisePropertyChanged(nameof(ShowEmptyNotificationHistory));
    }

    private void DismissCurrentNotification()
    {
        if (_currentNotificationHistoryItem is not null)
            _notificationHistoryService.Dismiss(_currentNotificationHistoryItem.Id);
        if (_currentGroup is { } group) foreach (var item in group.Items) _notificationHistoryService.Dismiss(item.Id);
        ClearCurrentNotificationBanner(dismissFromSource: true);
        RefreshNotificationHistory();
    }

    private static void OpenNotification(NotificationHistoryItem? item)
    {
        if (item is null) return;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = true };
            start.ArgumentList.Add(string.IsNullOrWhiteSpace(item.AppId) ? "shell:AppsFolder" : "shell:AppsFolder\\" + item.AppId);
            System.Diagnostics.Process.Start(start);
        }
        catch { }
    }
    private Task PersistSettingsAsync() => _settingsPersistence.SaveAsync(Settings);

    // Allowlist shows only matching apps; blocklist hides them. Matching is case-insensitive substring.
    private bool PassesNotificationFilter(string app)
    {
        if (Settings.NotificationFilterMode == NotificationFilter.All) return true;
        var terms = (Settings.NotificationAppFilter ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0) return Settings.NotificationFilterMode == NotificationFilter.Blocklist;
        var matches = terms.Any(t => app.Contains(t, StringComparison.OrdinalIgnoreCase));
        return Settings.NotificationFilterMode == NotificationFilter.Allowlist ? matches : !matches;
    }

    private void OnPrivacyChanged(object? sender, PrivacySensorState value) => OnUi(() =>
    {
        var changed = value != _privacy;
        _privacy = value;
        if (changed && ShowPrivacyInUse) _privacySeq++;
        RaiseMany(nameof(CameraDetail), nameof(MicDetail), nameof(ShowRecording), nameof(ShowCameraInUse), nameof(ShowMicInUse), nameof(ShowPrivacyInUse),
            nameof(PrivacyActivityText), nameof(PrivacyActivityGlyph), nameof(PrivacyIndicatorBrush), nameof(PrivacySeq),
            nameof(PrivacyCameraApps), nameof(PrivacyMicApps), nameof(PrivacySourceNames),
            nameof(PrivacySourceText), nameof(PrivacyDetailText), nameof(HasPrivacySource),
            nameof(ShowStatusExtras), nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel));
    });

    private void TriggerVolumeWarning(int volumePercent)
    {
        _lastWarnedVolumePercent = volumePercent;
        _volumeWarningActive = true;
        _volumeWarnCooldownUntil = DateTimeOffset.Now.AddSeconds(60);
        _bannerSeq++;
        RaiseMany(nameof(ShowBanner), nameof(IsAirPodsBannerActive), nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody), nameof(BannerSeq));
        _volumeWarningTimer.Stop();
        _volumeWarningTimer.Start();
    }

    private static void LaunchApp(string? pathOrUri)
    {
        if (string.IsNullOrWhiteSpace(pathOrUri)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = pathOrUri, UseShellExecute = true }); }
        catch { }
    }
    private static void OpenUrl(string url) => LaunchApp(url);

    private static string WithAlpha(string hex, byte alpha)
    {
        var h = hex.TrimStart('#');
        if (h.Length == 8) h = h[2..];
        return h.Length == 6 ? $"#{alpha:X2}{h}" : hex;
    }

    private void OnBatteryChanged(object? sender, BatteryState value) => OnUi(() => { Battery = value; RaiseBatteryProperties(); });
    // Only the time strings change each second — re-raising everything (brushes/geometries) every tick
    // was needless CPU churn (which the system monitor then read back as inflated usage).
    private void OnClockTick(object? sender, DateTimeOffset value) => OnUi(() =>
    {
        var dateChanged = _now.Date != value.Date || _now.Offset != value.Offset;
        var minuteChanged = _now.Minute != value.Minute || _now.Hour != value.Hour || dateChanged;
        _now = value;
        if (dateChanged) RaiseMany(nameof(DateText), nameof(DateLongText), nameof(DateToolTip), nameof(CompactDateText));
        if (minuteChanged && Settings.ShowWeather) RaiseMany(nameof(WeatherStatusText), nameof(WeatherSummaryText));
        UpdateWorldClockValues();
        RaiseMany(nameof(ShowHeaderMeeting), nameof(ClockText), nameof(CompactStatusText), nameof(ClockTimeText), nameof(ClockAmPm),
            nameof(CompactPrimaryText), nameof(CompactSecondaryText),
            nameof(CountdownText), nameof(WorldClocks), nameof(MeetingWhen));
    });
    private void RaiseMany(params string[] names) { foreach (var n in names) RaisePropertyChanged(n); }
    private void OnTimerAlarmChanged(object? sender, EventArgs e) => OnUi(() =>
    {
        RefreshActivities();
        RaiseMany(
            nameof(TimerText), nameof(TimerProgress), nameof(TimerRemainingProgress), nameof(ShowTimerOrb), nameof(AlarmText), nameof(PrimaryActivity),
            nameof(CompactGlyph), nameof(CompactPrimaryText), nameof(CompactSecondaryText),
            nameof(ShowCompactArt), nameof(ShowCompactMediaRing), nameof(ShowCompactTimerRing),
            nameof(ShowCompactRingTrack));
        SyncTimerUiTicker();
    });
    private void SyncTimerUiTicker()
    {
        if (_timerAlarmService.State.Timers.Any(t => t.Phase == TimerPhase.Running))
        {
            if (!_timerUiTimer.IsEnabled) _timerUiTimer.Start();
        }
        else _timerUiTimer.Stop();
    }
    private void OnSystemThemeChanged(object? sender, EventArgs e) => OnUi(() =>
    {
        IsDarkTheme = IsCustomTheme ? ThemePalette.Custom(Settings.CustomThemeColorHex).IsDark : _themeService.IsDark(Settings.Theme);
        RaiseThemeProperties();
    });

    // Targeted media presentation update — only properties derived from media state.
    // Structural/layout properties (IsStatsStyle, IsAppleStyle, IsCompact, PinExpanded, etc.)
    // are intentionally excluded so a track change never triggers ApplyLayout/AnimatePill.
    private void RaiseMediaPresentationChanged()
    {
        RaiseMany(nameof(CompactMediaTitle), nameof(CompactMediaSubtitle), nameof(MediaTitle), nameof(MediaArtist), nameof(PlaybackLabel), nameof(IsPlaying), nameof(PlayPauseGlyph),
            nameof(MediaProgress), nameof(ShowMediaTimes), nameof(CompactStatusText), nameof(MediaElapsedText), nameof(MediaTotalText),
            nameof(MediaTimeRemaining), nameof(MediaTrailingTimeText), nameof(ShowNowPlaying), nameof(ShowExplicitBadge),
            nameof(CanSeek), nameof(SeekBackTooltip), nameof(SeekForwardTooltip),
            nameof(PrimaryActivity), nameof(CompactGlyph), nameof(CompactPrimaryText), nameof(CompactSecondaryText),
            nameof(ShowCompactArt), nameof(ShowCompactMediaRing), nameof(ShowExpandedMediaRing), nameof(ShowCompactRingTrack),
            nameof(AlbumBackdropEnabled), nameof(MediaDetailBrush),
            nameof(MediaPanelBrush), nameof(MediaControlBrush), nameof(MediaTrackBrush),
            nameof(Artwork), nameof(HasArtwork), nameof(ShowMedia), nameof(ScrollTitles));
        // Adaptive accent may have changed via UpdateArtwork; ensure brushes update in place.
        if (Settings.AdaptiveAccent)
            RaiseMany(nameof(AccentBrush), nameof(AccentSoftBrush), nameof(AccentTextBrush), nameof(ProgressFillBrush));
        RaiseMediaCommandsCanExecute();
    }

    private void RaiseMediaCommandsCanExecute()
    {
        (PreviousCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (PlayPauseCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (NextCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (SeekBackCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (SeekForwardCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }

    private void RaiseAudioProperties()
    {
        SyncVisualizerTicker();
        RaiseMany(nameof(VolumeText), nameof(VolumeGlyph), nameof(OutputDeviceText), nameof(AudioStatusText),
            nameof(IsMuted), nameof(IsAudioActive), nameof(ShowAudioStatusText), nameof(ShowVolume), nameof(ShowMediaFooter),
            nameof(ShowMedia), nameof(PrimaryActivity), nameof(CompactGlyph), nameof(CompactPrimaryText), nameof(CompactSecondaryText),
            nameof(ShowCompactArt), nameof(ShowCompactMediaRing), nameof(ShowCompactRingTrack),
            nameof(UseRealSpectrum), nameof(ShowAnimatedWave), nameof(ShowMusicVisualizer), nameof(ShowCompactEqualizer));
        (ToggleMuteCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }

    private void RaiseBatteryProperties()
    {
        RaiseMany(nameof(BatteryText), nameof(ChargingText), nameof(BatteryGlyph),
            nameof(ShowBattery), nameof(ShowCompactBattery), nameof(IsCharging), nameof(IsPowerConnected), nameof(ShowBatteryLevel),
            nameof(ShowCompactChargingIndicator), nameof(ShowCompactSecondary), nameof(ShowBatteryTime), nameof(BatteryTimeText),
            nameof(ShowStatusExtras), nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel), nameof(LiveWidgetRailWidth), nameof(PrimaryActivity),
            nameof(CompactGlyph), nameof(CompactPrimaryText), nameof(CompactSecondaryText),
            nameof(ShowCompactArt), nameof(ShowCompactMediaRing), nameof(ShowCompactRingTrack));
    }

    private void RaiseThemeProperties()
    {
        RaiseMany(nameof(PrimaryTextBrush), nameof(SecondaryTextBrush), nameof(MediaDetailBrush), nameof(MediaPanelBrush), nameof(AlbumWashOpacity), nameof(IslandFaceBrush),
            nameof(MediaControlBrush), nameof(MediaTrackBrush), nameof(AccentTextBrush), nameof(PanelBrush),
            nameof(PanelBorderBrush), nameof(AccentBrush), nameof(AccentSoftBrush), nameof(IslandSurfaceBrush), nameof(IslandCardBrush), nameof(IslandDividerBrush),
            nameof(ShellControlBrush), nameof(ShellControlHoverBrush), nameof(ProgressFillBrush), nameof(ProgressTrackBrush), nameof(UiFontFamily), nameof(QThemePalette), nameof(IslandBaseSurfaceBrush));
    }

    private void RaiseExpansionProperties()
    {
        SyncVisualizerTicker();
        RaiseMany(nameof(IslandBaseSurfaceBrush), nameof(IsCompact), nameof(ShowTimerOrb), nameof(ShowQuoteInCompact), nameof(ShowQuoteInExpanded));
    }

    public void SetFocusMode(bool enabled)
    {
        if (!enabled && FocusSessionActive) EndFocusSession(restore: false);
        if (Settings.FocusModeEnabled == enabled) return;
        Settings.FocusModeEnabled = enabled;
        _ = PersistSettingsAsync();
        RaiseFocusModeProperties();
        PumpNotifications();
    }

    private void RaiseFocusModeProperties()
    {
        RaiseMany(nameof(FocusModeEnabled), nameof(FocusModeText),
            nameof(ShowWeather), nameof(ShowSystemMonitor), nameof(ShowCountdown), nameof(ShowStocks), nameof(ShowWorldClocks),
            nameof(ShowNextMeeting), nameof(ShowHeaderMeeting), nameof(ShowQuickLaunch), nameof(ShowBatteryTime), nameof(InlineWorldClock), nameof(ShowMediaFooter), nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel),
            nameof(LiveWidgetRailWidth), nameof(ShowStatusExtras),
            nameof(ShowNotification), nameof(ShowBanner), nameof(IsAirPodsBannerActive),
            nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody), nameof(ShowAirPods), nameof(ShowAirPodsCard));
    }

    private void RaiseAirPodsProperties()
    {
        RaiseMany(nameof(AirPods), nameof(ShowAirPods), nameof(ShowAirPodsCard), nameof(AirPodsName), nameof(AirPodsModelName),
            nameof(AirPodsLeftBatteryText), nameof(AirPodsRightBatteryText), nameof(AirPodsCaseBatteryText), nameof(AirPodsBatterySummary),
            nameof(AirPodsCompactBatteryText),
            nameof(ShowAirPodsLeft), nameof(ShowAirPodsRight), nameof(ShowAirPodsCase),
            nameof(AirPodsLeftCharging), nameof(AirPodsRightCharging), nameof(AirPodsCaseCharging),
            nameof(AirPodsStatusText), nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody),
            nameof(BluetoothAvailable), nameof(BluetoothStatusText), nameof(BluetoothStatusBrush));
        RaiseLiveWidgetLayoutProperties();
    }

    private void OnAirPodsChanged(object? sender, AirPodsState value) => OnUi(() =>
    {
        var previous = _airPods;
        if (previous.Equals(value)) return;
        _airPods = value;
        RaiseAirPodsProperties();

        if (ShouldTriggerAirPodsBanner(previous, value))
            TriggerAirPodsBanner();
        else if (!value.IsConnected)
        {
            // Clear transient banner if AirPods disconnected
            if (_airPodsBannerActive)
            {
                _airPodsBannerActive = false;
                _airPodsBannerTimer.Stop();
                RaiseMany(nameof(ShowBanner), nameof(IsAirPodsBannerActive), nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody));
            }
        }
    });

    private bool ShouldTriggerAirPodsBanner(AirPodsState previous, AirPodsState next)
    {
        if (!AirPodsConnectionPolicy.IsNewConnection(previous, next)) return false;
        if (FocusModeEnabled) return false;
        // Lower priority than urgent activities
        if (PrimaryActivity is IslandActivity.Alarm or IslandActivity.Timer or IslandActivity.Q) return false;
        // Battery, charging and case metadata can fluctuate between continuity packets.
        // They update the visible card but never replay the connection banner.
        return true;
    }

    private void TriggerAirPodsBanner()
    {
        var wasActive = _airPodsBannerActive;
        _airPodsBannerActive = true;
        _airPodsBannerTimer.Stop();
        _airPodsBannerTimer.Start();
        if (wasActive)
        {
            RaiseMany(nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody));
            return;
        }
        _bannerSeq++;
        RaiseMany(nameof(ShowBanner), nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody), nameof(BannerSeq), nameof(IsAirPodsBannerActive));
    }

    private void RaiseLayoutProperties()
    {
        RaiseMany(nameof(IsCompact), nameof(IsAppleStyle), nameof(IsStatsStyle), nameof(PinExpanded), nameof(IsEdgePill), nameof(IsHolePunchMode), nameof(ShowCompactLockFeedback), nameof(IsTopNotch),
            nameof(IslandCornerRadius), nameof(IslandInnerCornerRadius),
            nameof(CompactDividerMargin), nameof(CompactRamMargin), nameof(CompactAlbumSize), nameof(ExpandedAlbumSize), nameof(PreviewCompactAlbumSize), nameof(PreviewExpandedAlbumSize),
            nameof(CompactAlbumRadius), nameof(ExpandedAlbumRadius), nameof(PreviewCompactAlbumRadius), nameof(PreviewExpandedAlbumRadius),
            nameof(CompactIconCorner), nameof(ExpandedIconCorner), nameof(PreviewCompactIconCorner), nameof(PreviewExpandedIconCorner),
            nameof(CompactRingGeometry), nameof(ExpandedRingGeometry), nameof(CompactRingPerimeterUnits), nameof(ExpandedRingPerimeterUnits),
            nameof(AlbumScale), nameof(ExpandedAlbumScale), nameof(PreviewIslandWidth), nameof(PreviewIslandHeight),
            nameof(MediaColumn), nameof(VolumeColumn), nameof(StatusColumn), nameof(InterfaceScaleFactor), nameof(IslandFontSizeFactor),
            nameof(ClockFontSize), nameof(DateFontSize), nameof(BatteryGlyphFontSize), nameof(BatteryTextFontSize),
            nameof(ChargingGlyphFontSize), nameof(ChargingTextFontSize), nameof(CompactChargingTextFontSize),
            nameof(MediaTitleFontSize), nameof(MediaArtistFontSize), nameof(VolumeFontSize),
            nameof(CompactGlyphFontSize), nameof(CompactPrimaryFontSize), nameof(CompactSecondaryFontSize), nameof(CompactClockFontSize),
            nameof(ExpandedMediaTitleFontSize), nameof(ExpandedMediaArtistFontSize), nameof(QuoteTextFontSize), nameof(QuoteAuthorFontSize));
    }

    private void RaiseSettingsChanged()
    {
        SyncVisualizerTicker();
        // Settings affect many subsystems — raise grouped notifications but keep structural
        // visual-mode notifications precise (handled via layout/theme groups).
        // Recompute from the current artwork when AdaptiveAccent is toggled live; otherwise
        // enabling it after startup would wait until the next track change to take effect.
        SampleArtworkAccent();
        RaiseLayoutProperties();
        RaiseThemeProperties();
        RaiseMediaPresentationChanged();
        RaiseAudioProperties();
        RaiseBatteryProperties();
        RaiseFocusModeProperties();
        RaiseMany(nameof(ShowClock), nameof(ShowDate), nameof(ShowCompactDate), nameof(ShowCompactBattery), nameof(DateToolTip), nameof(ShowClockOrDate), nameof(ShowTimerAlarm), nameof(DebugOverlay), nameof(IsReducedMotion),
            nameof(CameraDetail), nameof(MicDetail), nameof(ShowRecording), nameof(ShowCameraInUse), nameof(ShowMicInUse), nameof(ShowPrivacyInUse), nameof(PrivacyActivityText), nameof(PrivacyActivityGlyph),
            nameof(PrivacyIndicatorBrush), nameof(PrivacySourceText), nameof(PrivacyDetailText), nameof(HasPrivacySource),
            nameof(PrivacyCameraApps), nameof(PrivacyMicApps), nameof(PrivacySourceNames),
            nameof(ShowWeather), nameof(WeatherGlyph), nameof(WeatherTempText), nameof(WeatherDescText), nameof(WeatherCityText),
            nameof(ShowSystemMonitor), nameof(ShowCompactRam), nameof(CpuText), nameof(RamText), nameof(NetText),
            nameof(RamPercentValue), nameof(NetSparkline), nameof(ShowCountdown), nameof(CountdownText),
            nameof(ShowWorldClocks), nameof(WorldClocks), nameof(ShowQuotes), nameof(ShowQuoteInCompact), nameof(ShowQuoteInExpanded),
            nameof(QuoteText), nameof(QuoteAuthor), nameof(QuoteAuthorDisplay), nameof(ShowQuoteAuthor),
            nameof(ShowStocks), nameof(Stocks),
            nameof(ShowNextMeeting), nameof(MeetingTitle), nameof(MeetingWhen), nameof(HasMeetingJoin),
            nameof(ShowBatteryTime), nameof(BatteryTimeText), nameof(ShowQuickLaunch), nameof(LaunchItems),
            nameof(ShowNotification), nameof(ShowBanner), nameof(IsAirPodsBannerActive),
            nameof(BannerApp), nameof(BannerTitle), nameof(BannerBody),
            nameof(ShowClipboard), nameof(InlineWorldClock), nameof(ShowMediaFooter), nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel), nameof(LiveWidgetRailWidth), nameof(ShowStatusExtras),
            nameof(UseRealSpectrum), nameof(ShowAnimatedWave), nameof(ShowMusicVisualizer), nameof(ShowCompactEqualizer), nameof(ShowConnectivity), nameof(PinExpanded), nameof(ScrollTitles));
        RaiseLiveWidgetLayoutProperties();
        RaiseMediaCommandsCanExecute();
        (ToggleMuteCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }

    private void RaiseComputed()
    {
        // Legacy broad refresh — preserved for compatibility but delegates to grouped helpers
        // to keep notification semantics consistent. Prefer targeted helpers for runtime events.
        RaiseSettingsChanged();
    }

    private static MediaBrush FrozenBrush(string value) => BrushCache.GetOrAdd(value, static color =>
    {
        var brush = (MediaBrush)new System.Windows.Media.BrushConverter().ConvertFromString(color)!;
        brush.Freeze();
        return brush;
    });

    public void RefreshLaunchAndZones()
    {
        UpdateCachedSettings();
        RaiseMany(nameof(ShowQuickLaunch), nameof(LaunchItems), nameof(ShowWorldClocks), nameof(WorldClocks),
            nameof(ShowGraphiteWidgets), nameof(ShowGraphiteAccessories), nameof(ShowWidgetsPanel), nameof(LiveWidgetRailWidth));
        RaiseLiveWidgetLayoutProperties();

    }

    private void UpdateCachedSettings()
    {
        _expandedOrder = (Settings.ExpandedOrder ?? "media,volume,status")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (_expandedOrder.Length == 0) _expandedOrder = ["media", "volume", "status"];

        ConfigureQuotes();

        var launchItems = new List<LaunchEntry>();
        foreach (var line in (Settings.QuickLaunchItems ?? "")
                     .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('|', 2);
            var name = parts[0].Trim();
            var path = parts.Length > 1 ? parts[1].Trim() : parts[0].Trim();
            if (path.Length > 0)
                launchItems.Add(new LaunchEntry(name, path,
                    string.IsNullOrEmpty(name) ? "?" : name[..1].ToUpperInvariant()));
        }
        _launchItems = launchItems;

        var config = Settings.WorldClockZones ?? string.Empty;
        if (!string.Equals(config, _worldClockConfig, StringComparison.Ordinal))
        {
            _worldClockConfig = config;
            var zones = new List<(string Label, TimeZoneInfo Zone)>();
            foreach (var id in config.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try { zones.Add((ShortZone(id), TimeZoneInfo.FindSystemTimeZoneById(id))); }
                catch { }
            }
            _worldClockZones = zones.ToArray();
        }
        UpdateWorldClockValues();
    }

    private void UpdateWorldClockValues()
    {
        if (_worldClockZones.Length == 0)
        {
            _worldClocks = [];
            return;
        }

        var format = Settings.Use24HourClock ? "HH:mm" : "h:mm tt";
        _worldClocks = _worldClockZones
            .Select(zone => new WorldClock(zone.Label, TimeZoneInfo.ConvertTime(_now, zone.Zone).ToString(format)))
            .ToArray();
    }

    private static double RoundedSquarePerimeter(double size, double radius)
    {
        radius = Math.Clamp(radius, 0, size / 2);
        return 4 * (size - 2 * radius) + 2 * Math.PI * radius;
    }

    // Builds a rounded-square outline starting at top-centre (so the progress dash begins at the top).
    private static Geometry RoundedSquare(double s, double r)
    {
        r = Math.Clamp(r, 0.0001, s / 2);
        return RingGeometryCache.GetOrAdd((s, r), static key => BuildRoundedSquare(key.Size, key.Radius));
    }

    private static Geometry BuildRoundedSquare(double s, double r)
    {
        var figure = new PathFigure { StartPoint = new System.Windows.Point(s / 2, 0), IsClosed = true };
        var size = new System.Windows.Size(r, r);
        void Line(double x, double y) => figure.Segments.Add(new LineSegment(new System.Windows.Point(x, y), true));
        void Arc(double x, double y) => figure.Segments.Add(
            new ArcSegment(new System.Windows.Point(x, y), size, 0, false, SweepDirection.Clockwise, true));
        Line(s - r, 0); Arc(s, r);
        Line(s, s - r); Arc(s - r, s);
        Line(r, s); Arc(0, s - r);
        Line(0, r); Arc(r, 0);
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    private void SampleArtworkAccent()
    {
        // Decode at most once per cover, including monochrome covers with no accent.
        if (!Settings.AdaptiveAccent || _sampledArtworkColor) return;
        _adaptiveAccent = Infrastructure.ImageColor.Dominant(_artworkBytes);
        _sampledArtworkColor = true;
    }

    private void UpdateArtwork(byte[]? bytes)
    {
        if (ReferenceEquals(bytes, _artworkBytes)) return;
        var oldAdaptive = _adaptiveAccent;
        _artworkBytes = bytes;
        _sampledArtworkColor = false;
        _adaptiveAccent = null;
        SampleArtworkAccent();
        var accentChanged = !string.Equals(oldAdaptive, _adaptiveAccent, StringComparison.OrdinalIgnoreCase);
        _artwork = null;
        AlbumWash = null;
        if (bytes is not null)
        {
            try
            {
                var image = new BitmapImage();
                using var stream = new MemoryStream(bytes);
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.DecodePixelWidth = 256;
                image.EndInit();
                image.Freeze();
                _artwork = image;
                // Only the backdrop is downsampled. Reuse it for every frame and layout change.
                const int size = AlbumBlur.Size;
                var scaled = new TransformedBitmap(image, new ScaleTransform(
                    (double)size / image.PixelWidth, (double)size / image.PixelHeight));
                var samples = new FormatConvertedBitmap(scaled, PixelFormats.Pbgra32, null, 0);
                var pixels = new byte[size * size * 4];
                samples.CopyPixels(pixels, size * 4, 0);
                AlbumBlur.Apply(pixels);
                var wash = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgr32, null, pixels, size * 4);
                wash.Freeze();
                AlbumWash = wash;
            }
            catch { }
        }
        RaisePropertyChanged(nameof(AlbumWash));
        RaisePropertyChanged(nameof(IslandFaceBrush));
        RaisePropertyChanged(nameof(Artwork));
        RaisePropertyChanged(nameof(HasArtwork));
        // In-place artwork update must not trigger structural layout transitions.
        RaisePropertyChanged(nameof(ShowCompactArt));
        RaisePropertyChanged(nameof(ShowCompactMediaRing));
        RaisePropertyChanged(nameof(ShowExpandedMediaRing));
        RaisePropertyChanged(nameof(ShowCompactRingTrack));
        if (accentChanged && Settings.AdaptiveAccent)
            RaiseMany(nameof(AccentBrush), nameof(AccentSoftBrush), nameof(AccentTextBrush), nameof(ProgressFillBrush));
    }

    private static void OnUi(Action action)
    {
        var app = System.Windows.Application.Current;
        if (app is null) { action(); return; }
        var dispatcher = app.Dispatcher;
        if (dispatcher.CheckAccess()) action(); else dispatcher.BeginInvoke(action);
    }

    private static Task OnUiAsync(Action action)
    {
        var app = System.Windows.Application.Current;
        if (app is null || app.Dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        return app.Dispatcher.InvokeAsync(action).Task;
    }

    public void Dispose()
    {
        _disposed = true;
        _responsePresentation.Clear();
        _mediaService.Changed -= OnMediaChanged;
        _audioService.Changed -= OnAudioChanged;
        _weatherService.Changed -= OnWeatherChanged;
        _systemMonitorService.Sampled -= OnSysStatsChanged;
        _stocksService.Changed -= OnStocksChanged;
        _calendarService.Changed -= OnMeetingChanged;
        _notificationService.BatchReceived -= OnNotificationBatch;
        _calendarService.StatusChanged -= OnIntegrationStatusChanged;
        _notificationService.StatusChanged -= OnIntegrationStatusChanged;
        if (_clipboardIntegration is not null) _clipboardIntegration.StatusChanged -= OnIntegrationStatusChanged;
        _privacyService.Changed -= OnPrivacyChanged;
        _notificationTimer.Stop();
        _volumeWarningTimer.Stop();
        _airPodsBannerTimer.Stop();
        _quoteTimer.Stop();
        _quoteTimer.Tick -= OnQuoteTimer;
        PropertyChanged -= OnQuoteActivityChanged;
        _visualizerTimer.Stop();
        _connectivityTimer.Stop();
        _wifiFeedbackTimer.Stop();
        _qAutoCloseTimer.Stop();
        _timerUiTimer.Stop();
        _focusSessionTimer.Stop();
        _batteryService.Changed -= OnBatteryChanged;
        _clockService.Tick -= OnClockTick;
        _timerAlarmService.Changed -= OnTimerAlarmChanged;
        _themeService.SystemThemeChanged -= OnSystemThemeChanged;
        _qSession.Changed -= OnQChanged;
        _lockFeedbackTimer.Stop();
        if (_voice is not null) _voice.Changed -= OnVoiceChanged;
        CancelQActivation();
        ModelCatalog.Changed -= OnModelsChanged;
        _qComparison.Changed -= OnQComparisonChanged;
        _qComparison.Dispose();
        if (_codexAccount is not null) _codexAccount.Changed -= OnCodexAccountChanged;
        _qSession.Clear();
        if (_airPodsService != null) _airPodsService.Changed -= OnAirPodsChanged;
    }
}

public sealed record WorldClock(string Label, string Time);
public sealed record LaunchEntry(string Name, string Path, string Glyph);
public sealed record OutputDeviceItem(string Id, string Name, bool IsCurrent);
public sealed record StockTile(string Symbol, string PriceText, string ChangeText, double Change, System.Windows.Media.PointCollection? Spark)
{
    public string Ink => Change switch { > 0 => "#71E3B6", < 0 => "#FF858A", _ => "#C0C7D2" };
    public string Wash => Change switch { > 0 => "#193F32", < 0 => "#461E27", _ => "#262930" };
}
