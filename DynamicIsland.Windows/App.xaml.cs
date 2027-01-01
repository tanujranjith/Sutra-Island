using System.Threading;
using System.Windows;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Q.Core;
using System.Windows.Media;

namespace DynamicIsland.Windows;

public partial class App : System.Windows.Application, ICommandPaletteHost
{
    private static string ShowSettingsSignalName => "Local\\DynamicIsland.Windows.ShowSettings" + Infrastructure.AppDataPaths.InstanceSuffix;
    private Mutex? _singleInstance;
    private EventWaitHandle? _showSettingsSignal;
    private RegisteredWaitHandle? _showSettingsRegistration;
    private LoggingService? _log;
    private SettingsService? _settingsService;
    private StartupService? _startupService;
    private MediaSessionService? _media;
    private AudioSessionService? _audio;
    private BatteryService? _battery;
    private ClockService? _clock;
    private TimerAlarmService? _timerAlarm;
    private ThemeService? _theme;
    private AirPodsService? _airPods;
    private WeatherService? _weather;
    private SystemMonitorService? _sysMon;
    private AudioSpectrumService? _spectrum;
    private StocksService? _stocks;
    private CalendarService? _calendar;
    private NotificationListenerService? _notifications;
    private NotificationHistoryService? _notificationHistory;
    private GlobalHotkeyService? _hotkeys;
    private QShortcutService? _qShortcuts;
    private PrivacySensorService? _privacy;
    private ClipboardService? _clipboard;
    private WindowPositionService? _position;
    private IslandViewModel? _islandViewModel;
    private SettingsViewModel? _settingsViewModel;
    private IslandWindow? _islandWindow;
    private SettingsWindow? _settingsWindow;
    private IslandUpdateMonitor? _updateMonitor;
    private CancellationTokenSource? _updateChecks;
    private WelcomeWindow? _welcomeWindow;
    private TimerAlarmViewModel? _timerViewModel;
    private TrayService? _tray;
    private AppSettings? _settings;
    private volatile bool _isShuttingDown;
    internal bool IsShuttingDown => _isShuttingDown;
    private ScreenContextService? _qScreen;
    private SpeechInputService? _qSpeech;
    private AssistantVoiceController? _voice;
    private int _compactVoiceEscHotkeyId;
    private KeyboardLockService? _keyboardLocks;
    private Services.Flow.FlowController? _flow;
    private ViewModels.FlowSettingsViewModel? _flowSettings;
    /// <summary>Sutra Flow settings for the Settings window (null until startup finishes).</summary>
    public ViewModels.FlowSettingsViewModel? FlowSettings => _flowSettings;
    private readonly System.Diagnostics.Stopwatch _startupWatch = System.Diagnostics.Stopwatch.StartNew();
    private DpapiSecretStore? _qSecrets;
    private CodexAppServerClient? _codexClient;
    private CodexAccountCoordinator? _codexAccount;
    private IQSessionController? _qSession;
    private CommandPaletteWindow? _paletteWindow;
    private CommandRunner? _paletteRunner;
    private CommandPaletteViewModel? _paletteViewModel;
    private int _paletteHotkeyId;
    private int _screenshotHotkeyId;
    private string _registeredScreenshotHotkey="";
    private ScreenshotTool? _screenshots;
    private string _registeredPaletteHotkey = "";
    private bool _paletteShortcutOpening;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault()==BrowserBridge.Origin) { ShutdownMode=ShutdownMode.OnExplicitShutdown; await BrowserBridge.Host(); Shutdown(); return; }
        if (e.Args.FirstOrDefault() == IslandUpdateService.ApplyArgument)
        {
            Shutdown(IslandUpdateService.Apply(e.Args));
            return;
        }
        Infrastructure.TypingAccent.Initialize();
        if (e.Args.Contains("--verify-speech") || e.Args.Contains("--verify-web-search") || e.Args.Contains("--verify-math") || e.Args.Contains("--verify-typing-accent"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (!Infrastructure.AppDataPaths.IsPreview) { Shutdown(2); return; }
            try
            {
                if (e.Args.Contains("--verify-speech"))
                {
                    using var engine = new Services.Flow.WhisperEngine(new Services.LoggingService())
                    {
                        Backend = () => e.Args.Contains("--cuda") ? "CUDA" : e.Args.Contains("--vulkan") ? "Vulkan" : "CPU"
                    };
                    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                    var result = await Task.Run(() => Services.Flow.SpeechCalibration.RunAsync(engine, deadline.Token));
                    File.WriteAllText(Path.Combine(Infrastructure.AppDataPaths.Root,"speech-test.txt"),
                        Services.Flow.SpeechDevice.Backend + Environment.NewLine + result.Report);
                }
                else if (e.Args.Contains("--verify-typing-accent"))
                {
                    await Infrastructure.TypingAccentVerification.RunAsync();
                    await Infrastructure.UpgradeVerification.RunSutraAsync(typingPanelsOnly: true);
                }
                else if (e.Args.Contains("--verify-math")) await Infrastructure.MathRenderingVerification.RunAsync();
                else await Infrastructure.WebSearchVerification.RunAsync();
                Shutdown(0);
            }
            catch (Exception ex) { Directory.CreateDirectory(Infrastructure.AppDataPaths.Root); File.WriteAllText(Path.Combine(Infrastructure.AppDataPaths.Root, "verification-error.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        if(e.Args.Contains("--verify-screenshots"))
        {
            if(!Infrastructure.AppDataPaths.IsPreview){Shutdown(2);return;}
            try{await Infrastructure.ScreenshotVerification.RunAsync();Shutdown(0);}
            catch(Exception ex){Directory.CreateDirectory(Infrastructure.AppDataPaths.Root);File.WriteAllText(Path.Combine(Infrastructure.AppDataPaths.Root,"verification-error.txt"),ex.ToString());Shutdown(1);}
            return;
        }
        Infrastructure.GraphiteMenuSupport.Initialize();
        if (e.Args.Contains("--verify-welcome") || e.Args.Contains("--verify-taskbar") || e.Args.Contains("--verify-notification-motion") || e.Args.Contains("--verify-graphite") || e.Args.Contains("--verify-mascot-bulb") || e.Args.Contains("--verify-composer-keys") || e.Args.Contains("--verify-command-panels") || e.Args.Contains("--verify-sutra-update") || e.Args.Contains("--verify-upgrades") || e.Args.Contains("--verify-q-providers") || e.Args.Contains("--verify-q-compare") || e.Args.Contains("--verify-notification-click"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (!Infrastructure.AppDataPaths.IsPreview) { Shutdown(2); return; }
            try { if (e.Args.Contains("--verify-welcome")) await Infrastructure.UpgradeVerification.RunSutraAsync(welcomeOnly: true); else if (e.Args.Contains("--verify-notification-motion")) await Infrastructure.UpgradeVerification.RunSutraAsync(notificationMotionOnly: true); else if (e.Args.Contains("--verify-graphite")) await Infrastructure.UpgradeVerification.RunSutraAsync(graphiteOnly: true); else if (e.Args.Contains("--verify-mascot-bulb")) await Infrastructure.UpgradeVerification.RunSutraAsync(mascotOnly: true); else if (e.Args.Contains("--verify-composer-keys")) await Infrastructure.UpgradeVerification.RunSutraAsync(composerOnly: true); else if (e.Args.Contains("--verify-command-panels")) await Infrastructure.UpgradeVerification.RunSutraAsync(commandPanelsOnly: true); else if (e.Args.Contains("--verify-sutra-update")) await Infrastructure.UpgradeVerification.RunSutraAsync(); else await Infrastructure.UpgradeVerification.RunAsync(e.Args.Contains("--verify-q-providers"), e.Args.Contains("--verify-q-compare"), e.Args.Contains("--verify-notification-click"), e.Args.Contains("--verify-taskbar")); Shutdown(0); }
            catch (Exception ex) { Directory.CreateDirectory(Infrastructure.AppDataPaths.Root); File.WriteAllText(Path.Combine(Infrastructure.AppDataPaths.Root, "verification-error.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        _log = new LoggingService();
        _log.Info($"Application startup entered: pid={Environment.ProcessId}, version={typeof(App).Assembly.GetName().Version}, exe={Environment.ProcessPath}");
        var openSettingsFromCommandLine = e.Args
            .Any(arg => string.Equals(arg, "--settings", StringComparison.OrdinalIgnoreCase));
        var openWelcomeFromCommandLine = e.Args.Any(arg => string.Equals(arg, "--welcome", StringComparison.OrdinalIgnoreCase));
        var openVoiceSettingsFromCommandLine = e.Args.Any(arg => string.Equals(arg, "--voice-settings", StringComparison.OrdinalIgnoreCase));
        var openAppUpdatesFromCommandLine = e.Args.Contains(IslandUpdateService.OpenAppUpdatesArgument);
        var showIslandFromCommandLine = e.Args
            .Any(arg => string.Equals(arg, "--show-island", StringComparison.OrdinalIgnoreCase));
        var updateCompleted = IslandUpdateService.IsCompletedUpdate(e.Args);
        _singleInstance = new Mutex(false, "Local\\DynamicIsland.Windows.SingleInstance" + Infrastructure.AppDataPaths.InstanceSuffix);
        var firstInstance = TryAcquireInstance(_singleInstance, updateCompleted ? TimeSpan.FromSeconds(3) : TimeSpan.Zero);
        if (!firstInstance)
        {
            _log.Info("Another instance owns the single-instance lock; asking it to open Settings.");
            // Double-clicking the executable should reveal the running app too.
            try
            {
                using var signal = EventWaitHandle.OpenExisting(ShowSettingsSignalName);
                signal.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }
        _showSettingsSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsSignalName);
        _showSettingsRegistration = ThreadPool.RegisterWaitForSingleObject(_showSettingsSignal, (_, _) =>
        {
            if (!_isShuttingDown && !Dispatcher.HasShutdownStarted)
            {
                Dispatcher.BeginInvoke(() => { if (!_isShuttingDown) ShowSettings(); });
            }
        }, null, Timeout.Infinite, executeOnlyOnce: false);

        _settingsService = new SettingsService(_log);
        _log.Info("Loading application settings.");
        try
        {
            _settings = await _settingsService.LoadAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException ex)
        {
            _log.Error("Application settings did not load asynchronously within 10 seconds; retrying synchronously.", ex);
            _settings = _settingsService.LoadSynchronously();
        }
        _log.Info("Application settings loaded.");
        Infrastructure.TypingAccent.SetIntensity(_settings.AnimationIntensity);
        _log.SetDebugEnabled(_settings.DebugLogging);
        _log.Info("Application starting");
        _tray = new TrayService(_settings, ShowSettings,
            () =>
            {
                if (_islandViewModel is not null && _qScreen is not null)
                    OpenStandardChat();
            },
            Recenter, SaveAndApplyAsync, QuitFromTray, ToggleFocus,
            () => _settings?.FocusModeEnabled ?? false);
        _log.Info("System tray icon initialized");

        DispatcherUnhandledException += (_, args) =>
        {
            _log.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            _log.Error("Unhandled application exception", args.ExceptionObject as Exception);
        };

        _startupService = new StartupService(_log);
        _startupService.SetEnabled(_settings.LaunchOnStartup);

        BrowserBridge.Start();
        _media = new MediaSessionService(_log);
        _audio = new AudioSessionService(_log);
        _media.AudioSessions = _audio;
        _battery = new BatteryService();
        _clock = new ClockService();
        _timerAlarm = new TimerAlarmService(_log);
        _theme = new ThemeService();
        ApplyGlobalTheme();
        _theme.SystemThemeChanged += (_, _) => Dispatcher.BeginInvoke(ApplyGlobalTheme);
        _airPods = new AirPodsService(_log);
        _weather = new WeatherService(_log);
        _sysMon = new SystemMonitorService();
        _spectrum = new AudioSpectrumService(_log);
        _stocks = new StocksService(_log);
        _calendar = new CalendarService(_log);
        _notifications = new NotificationListenerService(_log);
        _notificationHistory = new NotificationHistoryService(_log);
        _privacy = new PrivacySensorService(_log) { MonitorRecording=()=>_settings.ShowPrivacyIndicators && _settings.ShowObsRecording };
        _clipboard = new ClipboardService(_log);
        _clipboard.ConfigureScreenshotHistory(_settings.RememberIslandScreenshots, _settings.IslandScreenshotHistoryLimit);
        _qScreen = new ScreenContextService(_log);
        _qSpeech = new SpeechInputService(_log);
        _qSecrets = new DpapiSecretStore(_log);
        _codexClient = new CodexAppServerClient("1.0.6", log: _log);
        _codexAccount = new CodexAccountCoordinator(_codexClient, _log);
        var providers = new QProviderRegistry([
            new OpenAiQProvider(), new AnthropicQProvider(), new GeminiQProvider(), new GroqQProvider(),
            new XaiQProvider(), new OpenRouterQProvider(), new DeepSeekQProvider(), new OllamaQProvider(),
            new CodexQProvider(_codexClient)
        ]);
        _qSession = new QSessionController(providers);
        _battery.LowBattery += (_, pct) => Dispatcher.BeginInvoke(() =>
            _tray?.ShowNotification("Battery low", $"{pct}% remaining — plug in soon."));
        _position = new WindowPositionService();
        _islandViewModel = new IslandViewModel(_settings, _media, _audio, _battery, _clock, _timerAlarm, _theme,
            _weather, _sysMon, _spectrum, _stocks, _calendar, _notifications, _privacy, _notificationHistory,
            _qSession, _qScreen, _qSpeech, _qSecrets, _codexAccount, _airPods, _settingsService, providers);
        _islandViewModel.AttachClipboard(_clipboard);
        _voice = new AssistantVoiceController(_qSpeech, _qSpeech, _qSpeech, _islandViewModel.SubmitVoiceTurnAsync, CancelAssistantResponse);
        _islandViewModel.AttachVoice(_voice);
        _keyboardLocks = new KeyboardLockService(Dispatcher, _log);
        _keyboardLocks.Changed += _islandViewModel.ShowKeyboardLock;
        _timerViewModel = new TimerAlarmViewModel(_timerAlarm, _settings.Use24HourClock);
        _islandWindow = new IslandWindow(_islandViewModel, _timerViewModel, _position, _settingsService, _log, _qScreen);
        _islandWindow.OpenSettingsRequested += (_, _) => ShowSettings();
        _islandWindow.OpenAppUpdatesRequested += (_, _) => PresentSettings(window => window.OpenAppUpdates());
        _screenshots=new ScreenshotTool(_islandWindow,_qScreen,()=>_islandViewModel.IsReducedMotion,_clipboard.RememberScreenshot);
        _islandWindow.ChatRequested+=(_,_)=>OpenStandardChat();
        _islandWindow.ScreenshotRequested+=(_,_)=>_screenshots.Open();
        _islandWindow.OpenQSettingsRequested += (_, _) => PresentSettings(window => window.OpenQSettings());
        _islandWindow.OpenClipboardRequested += (_, _) => _ = ShowClipboardAsync();
        _islandWindow.RecenterRequested += (_, _) => Recenter();
        _islandWindow.Closed += (_, _) => { if (!_isShuttingDown) ShutdownApplication(); };

        _settingsViewModel = new SettingsViewModel(_settings, _settingsService, _startupService,
            ApplySettings, Recenter, () => _settingsWindow?.Hide(), _qSecrets, providers, _codexAccount,
            _islandWindow.ApplyLayoutSettings, _islandViewModel.ModelCatalog);
        _settingsViewModel.AttachWakeTraining(_islandViewModel);
        _islandViewModel.QProviderSelectionChanged += (_, _) => _settingsViewModel.RefreshQProviderControls();
        _media.AvailableAppsChanged += (_, apps) => Dispatcher.BeginInvoke(() =>
            _settingsViewModel.SetAvailableApps(apps));

        _timerAlarm.EventRaised += (_, args) => Dispatcher.BeginInvoke(() =>
            _tray.ShowNotification(args.Title, args.Message));

        var startupInitialized = false;
        var firstRender = false;
        _islandWindow.ContentRendered += (_, _) =>
        {
            if (firstRender) return;
            firstRender = true;
            _log.Debug($"Island first render: startupMs={_startupWatch.Elapsed.TotalMilliseconds:0}.");
            if (startupInitialized) CompleteStartup(e.Args, updateCompleted);
        };
        _islandWindow.Show();
        if (updateCompleted) _islandWindow.KeepUpdateRestartVisible();
        if (!Infrastructure.AppDataPaths.IsPreview) _keyboardLocks.Start();
        _flow = new Services.Flow.FlowController(_settings, _settingsService, Dispatcher, _log, providers, _qSecrets);
        _islandWindow.AttachFlow(_flow);
        // Sutra Assistant listens with Flow's Whisper model too (Windows speech until it's downloaded).
        _qSpeech?.AttachWhisper(new Services.Q.WhisperVoiceInput(_log, _flow.Engine, _settings));
        _islandWindow.AttachAssistantVoiceDots(() => _qSpeech?.Level ?? 0f);
        _voice!.Changed += snapshot => _flow?.SetAssistantVoiceActive(snapshot.State is DynamicIsland.Q.Core.AssistantVoiceState.Listening
            or DynamicIsland.Q.Core.AssistantVoiceState.Thinking or DynamicIsland.Q.Core.AssistantVoiceState.Speaking);
        // The dot grid shows a red X; the reason goes to a notification so it is readable. When the
        // text couldn't be delivered, clicking the notification copies it (the user's clipboard is
        // never changed without that click).
        _flow.StatusChanged += (_, status) =>
        {
            if (status.State != Services.Flow.FlowState.Error || status.Detail == "Didn't hear anything") return;
            if (status.HasUndeliveredText && _flow.HasHeldText)
            {
                var version = _flow.HeldVersion;
                _tray?.ShowNotification("Sutra Flow", status.Detail + ". Click to copy your text.", () =>
                {
                    if (_flow.HeldVersion == version && _flow.HasHeldText && !_flow.CopyHeldText())
                        _tray?.ShowNotification("Sutra Flow", "Clipboard busy. Try Copy again in Sutra Flow settings.");
                });
            }
            else
                _tray?.ShowNotification("Sutra Flow", status.Detail);
        };
        _flow.IslandAction = async (speech, token) =>
        {
            PrepareCommandPalette();
            var prompt = speech.Trim().TrimEnd('.','!','?');
            if (_paletteRunner is null) throw new Services.Flow.FlowException("Island controls unavailable.");
            var controls = new AssistantIslandControls(_paletteRunner, SaveAndApplyAsync);
            var request = controls.DescribeDirect(prompt);
            if (request is null) throw new Services.Flow.FlowException("No matching Island control.");
            var details = $"{request.Command}  {request.Argument}  {request.Value}\n\n{prompt}";
            if (await _flow.ReviewAsync(details, "Island action", token) != "Run") return;
            token.ThrowIfCancellationRequested();
            var result = await controls.TryExecuteDirectAsync(prompt,token);
            if (result != null) _tray?.ShowNotification("Sutra Flow",result.Message);
        };
        _flowSettings = new ViewModels.FlowSettingsViewModel(_settings, _settingsService, _flow);
        _log.Info($"Sutra Flow initialized: enabled={_settings.FlowEnabled}, modelInstalled={_flow.Engine.IsModelInstalled}.");
        if (!Infrastructure.AppDataPaths.IsPreview) _flow.Start();
        _notifications.Configure(TimeSpan.FromSeconds(_settings.NotificationPollSeconds));
        if (_settings.ShowNotifications) _ = _notifications.StartAsync();
        _ = _islandViewModel.ConfigureVoiceAsync();
        if (showIslandFromCommandLine) Recenter();
        // Provider discovery starts on demand when the assistant is opened.
        _hotkeys = new GlobalHotkeyService(_log);
        _hotkeys.Attach(_islandWindow);
        RegisterCoreKeys();
        _islandWindow.WorkspacePinChanged += ApplySystemMonitorSettings;
        RegisterQHotkey();
        RegisterCommandPaletteHotkeyIfChanged();
        // Compact voice orb: interim words, and Esc cancels while (and only while) the orb is up.
        _qSpeech!.PartialTranscript += _islandViewModel.OnVoicePartialTranscript;
        _islandViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(IslandViewModel.CompactVoiceActive) || _hotkeys is null) return;
            if (_islandViewModel.CompactVoiceActive && _compactVoiceEscHotkeyId == 0)
                _compactVoiceEscHotkeyId = _hotkeys.Register("Dismiss voice", 0x4000 /* MOD_NOREPEAT */, 0x1B /* VK_ESCAPE */, _islandViewModel.DismissCompactVoice);
            else if (!_islandViewModel.CompactVoiceActive && _compactVoiceEscHotkeyId != 0)
            { _hotkeys.Unregister(_compactVoiceEscHotkeyId); _compactVoiceEscHotkeyId = 0; }
        };
        _ = Dispatcher.BeginInvoke(async () =>
        {
            RegisterScreenshotHotkey();
            // Measuring and priming another HWND can occupy several opening frames.
            // Shortcuts above still work immediately via the on-demand path.
            if (updateCompleted && !_islandWindow.UpdateConfirmationOpening.IsCompleted)
            {
                await _islandWindow.UpdateConfirmationOpening;
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            if (_isShuttingDown) return;
            try
            {
                PrepareCommandPalette();
                await _paletteWindow!.PrimePresentationAsync();
            }
            catch (Exception ex)
            {
                _log?.Error("Command palette warm-up failed", ex);
            }
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        _clock.Start();
        _battery.Start();
        _audio.Start();
        _timerAlarm.Start();
        _privacy.Start();
        _airPods?.Start();
        _weather.Start();
        _stocks.Start();
        ApplyLiveActivitySettings();
        if (!Infrastructure.AppDataPaths.IsPreview)
        {
            _updateChecks = new CancellationTokenSource();
            _updateMonitor = new IslandUpdateMonitor(
                Path.Combine(Infrastructure.AppDataPaths.Root, "last-update-notification.txt"),
                IslandUpdateService.CheckAsync, _log);
            _ = _updateMonitor.RunAsync(ReportIslandUpdate, _updateChecks.Token);
        }
        // Media discovery continues while the modeless walkthrough is open.
        var mediaStart = _media.StartAsync();
        startupInitialized = true;
        if (firstRender) CompleteStartup(e.Args, updateCompleted);
        if (!_settings.HasOnboarded || openWelcomeFromCommandLine) await ShowWelcomeAsync();
        if (openAppUpdatesFromCommandLine) PresentSettings(window => window.OpenAppUpdates());
        else if (openVoiceSettingsFromCommandLine) PresentSettings(window => window.OpenQSettings());
        else if (openSettingsFromCommandLine) ShowSettings();
        // WinRT media discovery is independent of the requested Settings window.
        if (!_isShuttingDown) await mediaStart;
    }

    private async Task ShowUpdateConfirmationAsync()
    {
        if (_islandWindow is null) return;
        var version = IslandUpdateService.CurrentVersion.ToString(3);
        var shown = await _islandWindow.ShowUpdateConfirmationAsync(version);
        if (!shown && !_isShuttingDown)
            _tray?.ShowNotification("Island updated", $"You're now on v{version}.");
    }

    private void CompleteStartup(string[] args, bool updateCompleted)
    {
        IslandUpdateService.ConfirmRestart(args);
        if (updateCompleted) _ = ShowUpdateConfirmationAsync();
        IslandUpdateService.ScheduleStaleStageCleanup(_log!);
    }

    private static bool TryAcquireInstance(Mutex instance, TimeSpan timeout)
    {
        try { return instance.WaitOne(timeout); }
        catch (AbandonedMutexException) { return true; } // Windows grants ownership when the old process died.
    }

    public async Task ShowWelcomeAsync(Window? owner = null)
    {
        if (_settingsViewModel is null || _settings is null || _settingsService is null || _islandViewModel is null || _islandWindow is null) return;
        if (_welcomeWindow is { IsVisible: true }) { _welcomeWindow.Activate(); return; }
        var welcome = new WelcomeWindow(_settings, _islandViewModel, _islandWindow, _flow, _settingsViewModel);
        _welcomeWindow = welcome;
        if (owner is { IsVisible: true }) { welcome.Owner = owner; welcome.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        welcome.Closed += (_, _) => closed.TrySetResult();
        welcome.Show();
        await closed.Task;
        if (ReferenceEquals(_welcomeWindow, welcome)) _welcomeWindow = null;
        if (!welcome.Completed || _isShuttingDown) return;
        _settings.HasOnboarded = true;
        await _settingsService.SaveAsync(_settings);
        _settingsViewModel?.RefreshRuntimePreferences();
        await _islandViewModel.ConfigureVoiceAsync();
    }

    private void ShowSettings() => PresentSettings(null);

    private void PresentSettings(Action<SettingsWindow>? navigate)
    {
        if (_settingsViewModel is null) return;
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settingsViewModel, _islandViewModel!, _islandWindow!) { Owner = _islandWindow };
            if (_updateMonitor is { } monitor && _updateChecks is { } checks)
                _settingsWindow.CheckLatestAsync = () => monitor.RefreshAsync(checks.Token);
            _settingsWindow.ShowAvailableUpdate(_updateMonitor?.Available);
            _settingsWindow.ContentRendered += (_, _) => _log?.Info(
                $"Settings rendered: pid={Environment.ProcessId}, exe={Environment.ProcessPath}, visible={_settingsWindow.IsVisible}, title={_settingsWindow.Title}, size={_settingsWindow.ActualWidth:0}x{_settingsWindow.ActualHeight:0}, flowSettingsBound={(_settingsWindow.FindName("FlowPage") as FrameworkElement)?.DataContext is FlowSettingsViewModel}.");
            _settingsWindow.OpenTimerRequested += (_, _) => ShowTimerAlarm();
            _settingsWindow.IsVisibleChanged += (_, _) => UpdateKeepExpanded();
            _settingsWindow.Closing += (_, args) =>
            {
                if (_isShuttingDown) return;
                args.Cancel = true;
                _ = _settingsViewModel.SaveAsync();
                _settingsWindow.Hide();
            };
        }
        _settingsWindow.Present(navigate);
    }

    private void ReportIslandUpdate(IslandUpdate? update, bool shouldNotify)
    {
        _settingsWindow?.ShowAvailableUpdate(update);
        _islandWindow?.ReportUpdateAvailability(update?.Version, shouldNotify);
    }

    private void ShowTimerAlarm()
    {
        _islandWindow?.ShowTimerPanel();
    }

    private async Task SaveAndApplyAsync()
    {
        if (_settingsService is null || _settings is null) return;
        await _settingsService.SaveAsync(_settings);
        ApplySettings();
    }

    private void ApplySettings()
    {
        if (_settings is null) return;
        Infrastructure.TypingAccent.SetIntensity(_settings.AnimationIntensity);
        _log?.SetDebugEnabled(_settings.DebugLogging);
        _clipboard?.ConfigureScreenshotHistory(_settings.RememberIslandScreenshots, _settings.IslandScreenshotHistoryLimit);
        RegisterCoreKeys();
        RegisterQHotkey();
        RegisterCommandPaletteHotkeyIfChanged();
        RegisterScreenshotHotkey();
        ApplyGlobalTheme();
        _islandViewModel?.ApplySettings();
        if (_islandViewModel is not null) _ = _islandViewModel.ConfigureVoiceAsync();
        _islandWindow?.ApplySettings();
        ApplyLiveActivitySettings();
        _tray?.SyncChecks();
    }

    // Re-registers only when the stored combo actually changed (or a previous attempt failed),
    // so ordinary settings tweaks don't churn the global hotkey table.
    private void RegisterCommandPaletteHotkeyIfChanged()
    {
        if (_recordingKey) return;
        if (_settings is null) return;
        if (_paletteHotkeyId != 0 &&
            string.Equals(_registeredPaletteHotkey, _settings.CommandPaletteHotkey, StringComparison.OrdinalIgnoreCase))
            return;
        RegisterCommandPaletteHotkey();
    }

    private void RegisterScreenshotHotkey()
    {
        if (_recordingKey) return;
        if(_settings is null || _settingsViewModel is null || _hotkeys is null)return;
        var text=_settings.ScreenshotHotkey;
        if(_screenshotHotkeyId!=0 && _registeredScreenshotHotkey==text)return;
        if(!Infrastructure.HotkeyParser.TryParse(text,out var modifiers,out var key,out var canonical,out var error))
        { _settingsViewModel.SetScreenshotStatus(error??"Invalid shortcut.");return; }
        if(_screenshotHotkeyId!=0)_hotkeys.Unregister(_screenshotHotkeyId);
        _screenshotHotkeyId=_hotkeys.Register("Screenshot",modifiers | 0x4000,key,()=>_screenshots?.Open());
        _registeredScreenshotHotkey=canonical;
        _settingsViewModel.SetScreenshotStatus(_screenshotHotkeyId==0?"Shortcut unavailable; choose another combination. Screenshot is also in the island menu.":"Opens the capture overlay · Region by default · Esc cancels");
    }

    private void RegisterCommandPaletteHotkey()
    {
        if (_hotkeys is null || _settings is null || _settingsViewModel is null) return;
        if (_paletteHotkeyId != 0)
        {
            _hotkeys.Unregister(_paletteHotkeyId);
            _paletteHotkeyId = 0;
        }
        string? parseError = null;
        if (!Infrastructure.HotkeyParser.TryParse(_settings.CommandPaletteHotkey,
                out var modifiers, out var key, out var canonical, out parseError))
        {
            // Fall back to the default so the palette always has a way to open.
            if (!Infrastructure.HotkeyParser.TryParse("Ctrl+Alt+K",
                    out modifiers, out key, out canonical, out _))
            {
                _settingsViewModel.SetCommandPaletteStatus(parseError ?? "Invalid command palette shortcut.");
                return;
            }
            _settings.CommandPaletteHotkey = canonical;
            parseError ??= "Invalid shortcut — using Ctrl + Alt + K.";
        }
        else
        {
            _settings.CommandPaletteHotkey = canonical;
        }
        _paletteHotkeyId = _hotkeys.Register("Command palette",
            modifiers | Interop.NativeMethods.HotkeyModifierNoRepeat, key, ToggleCommandPalette);
        _registeredPaletteHotkey = canonical;
        if (_paletteHotkeyId == 0)
        {
            _settingsViewModel.SetCommandPaletteStatus(
                Infrastructure.AppDataPaths.IsPreview
                    ? "Shortcut inactive in preview mode."
                    : $"Unavailable — {Infrastructure.HotkeyParser.Display(canonical)} may be used by another app.");
        }
        else
        {
            _settingsViewModel.SetCommandPaletteStatus(parseError ?? "");
            _log?.Info($"Command palette shortcut registered: {canonical}");
        }
    }

    private async void ToggleCommandPalette()
    {
        if (_paletteShortcutOpening || _isShuttingDown) return;
        if (_paletteWindow is { IsVisible: true, IsPriming: false, IsDismissing: false })
        {
            _paletteWindow.Dismiss();
            return;
        }
        _paletteShortcutOpening = true;
        try { await OpenCommandPaletteAsync(); }
        catch (Exception ex) { _log?.Error("Command palette shortcut could not open the palette", ex); }
        finally { _paletteShortcutOpening = false; }
    }

    private void PrepareCommandPalette()
    {
        if (_paletteWindow is not null || _islandViewModel is null || _timerViewModel is null || _media is null || _audio is null || _timerAlarm is null) return;
        _paletteRunner ??= new CommandRunner(_islandViewModel, _media, _audio, _timerAlarm, _timerViewModel, this, clipboard: _clipboard);
        _islandViewModel.AttachAssistantControls(new AssistantIslandControls(_paletteRunner, async () =>
        {
            if (_startupService is not null && _settings is not null && _startupService.IsEnabled() != _settings.LaunchOnStartup)
            { _startupService.SetEnabled(_settings.LaunchOnStartup); _settings.LaunchOnStartup = _startupService.IsEnabled(); }
            await SaveAndApplyAsync();
            _settingsViewModel?.RefreshRuntimePreferences();
        }));
        _paletteViewModel ??= new CommandPaletteViewModel(_paletteRunner, _settings, () => _settingsService!.SaveAsync(_settings!));
        _paletteWindow = new CommandPaletteWindow(_paletteViewModel, () => _settings?.ShowIslandInScreenshots ?? false, _islandViewModel);
        _paletteWindow.Deactivated += (_,_) => Dispatcher.BeginInvoke(() =>
        {
            if (_paletteWindow is { IsVisible:true, IsActive:false }) _qScreen?.RememberForeground(nint.Zero);
        });
        new System.Windows.Interop.WindowInteropHelper(_paletteWindow).EnsureHandle();
        _paletteWindow.Measure(new System.Windows.Size(_paletteWindow.Width, double.PositiveInfinity));
        _paletteWindow.WarmLayout();
        _paletteWindow.StartPresentationMaintenance();
    }
    private async void OpenStandardChat()
    {
        if (_isShuttingDown || _islandViewModel?.Settings.QEnabled != true) return;
        try
        {
            if (!_islandViewModel.PinExpanded) _islandViewModel.IsExpanded=false;
            await OpenCommandPaletteAsync(assistant:true);
        }
        catch(Exception ex) { _log?.Error("Could not open Assistant chat",ex); }
    }

    private async Task OpenCommandPaletteAsync(string? initialQuery = null, bool assistant = false)
    {
        // Remember the user's display before the palette takes foreground focus.
        _qScreen?.RememberForeground(nint.Zero);
        if (_islandWindow is null || _islandViewModel is null || _timerViewModel is null ||
            _media is null || _audio is null || _timerAlarm is null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        PrepareCommandPalette();
        var window = _paletteWindow!;
        if (window.IsPriming)
        {
            try { await window.PrimePresentationAsync(); }
            catch (Exception ex) { _log?.Error("Command palette warm-up failed while opening", ex); }
        }
        if (_isShuttingDown) return;
        window.PrepareForShow();
        window.FollowIsland(_islandWindow);
        window.PresentFromIsland(_islandWindow.PaletteAnchorBounds, _islandWindow.PaletteWorkArea, _islandViewModel.IsReducedMotion, VisualTreeHelper.GetDpi(_islandWindow).DpiScaleX);
        window.Activate();
        if (assistant) window.OpenStandardChat();
        else window.FocusQuery();
        if (initialQuery is not null) { _paletteViewModel!.Query = initialQuery; await _paletteViewModel.ExecuteAsync(); }
        _ = Dispatcher.BeginInvoke(() => _log?.Debug($"Palette presented: elapsedMs={watch.Elapsed.TotalMilliseconds:0}."), System.Windows.Threading.DispatcherPriority.Render);
    }

    private void CancelAssistantResponse()
    { if (Dispatcher.CheckAccess()) _islandViewModel?.CancelQ(); else Dispatcher.BeginInvoke(() => _islandViewModel?.CancelQ()); }
    void ICommandPaletteHost.OpenChat(string? question, bool useScreen)
    {
        void OpenChatNow()
        {
            if (_islandViewModel is null || _islandWindow is null) return;
            _ = _islandViewModel.StartChatAsync(question, useScreen);
            _islandWindow.FocusAssistantComposer();
        }
        if (Dispatcher.CheckAccess()) OpenChatNow();
        else Dispatcher.BeginInvoke(OpenChatNow);
    }
    void ICommandPaletteHost.ShowSettingsSearch(string query) => Dispatcher.BeginInvoke(() => PresentSettings(window => window.OpenSearch(query)));
    void ICommandPaletteHost.RecenterIsland() => Recenter();
    Task ICommandPaletteHost.OpenClipboardAsync() => ShowClipboardAsync();
    Task ICommandPaletteHost.OpenCommandPanelAsync(string command) => OpenCommandPaletteAsync(command);
    void ICommandPaletteHost.ShowWorkspace(PaletteCommand command) => Dispatcher.BeginInvoke(() => _islandWindow?.ShowWorkspace(command switch
    {
        PaletteCommand.Transfers => WorkspaceTab.Transfers,
        PaletteCommand.PinWidget => WorkspaceTab.Pinned,
        PaletteCommand.QuickCapture => WorkspaceTab.Capture,
        _ => WorkspaceTab.Tray
    }));
    void ICommandPaletteHost.ShowNotificationHistory() => Dispatcher.BeginInvoke(() => _islandWindow?.ShowHistory());
    async Task ICommandPaletteHost.SetNotificationsAsync(bool enabled)
    { _settings!.ShowNotifications = enabled; await SaveAndApplyAsync(); }
    void ICommandPaletteHost.ShowSettings() => Dispatcher.BeginInvoke(ShowSettings);
    void ICommandPaletteHost.ShowScreenshotTool() => Dispatcher.BeginInvoke(async () =>
    {
        // Let the palette finish its existing dismissal morph before opening the capture UI.
        await Task.Delay(200);
        if (!_isShuttingDown) _screenshots?.Open();
    });

    void ICommandPaletteHost.ShowTimerPanel() => Dispatcher.BeginInvoke(() =>
    {
        _islandWindow?.ShowTimerPanel();
        _islandWindow?.FocusTimerPanel();
    });

    void ICommandPaletteHost.ShowAlarmPanel() => Dispatcher.BeginInvoke(() =>
    {
        if (_islandWindow is null) return;
        _islandWindow.ShowTimerPanel();
        _islandWindow.ShowAlarmTab();
        _islandWindow.FocusTimerPanel();
    });

    void ICommandPaletteHost.ShowStopwatchPanel() => Dispatcher.BeginInvoke(() =>
    {
        if (_islandWindow is null) return;
        _islandWindow.ShowTimerPanel();
        _islandWindow.ShowStopwatchTab();
        _islandWindow.FocusTimerPanel();
    });

    void ICommandPaletteHost.OpenQ(string? question, QMode mode, bool compare) => Dispatcher.BeginInvoke(async () =>
    {
        if (_islandViewModel is null || _islandWindow is null) return;
        await _islandViewModel.StartChatAsync();
        _islandViewModel.SetQMode(mode);
        _islandViewModel.QCompareEnabled = compare;
        if (question is not null) _islandWindow.PrefillQPrompt(question);
        else _islandWindow.FocusAssistantComposer();
    });

    private void RegisterQHotkey()
    {
        if (_recordingKey) return;
        if (_hotkeys is null || _settings is null || _islandViewModel is null || _qScreen is null) return;
        _qShortcuts ??= new QShortcutService(_hotkeys, _log!,
            () => _ = _islandViewModel.StartQAsync(_qScreen.LastForegroundTarget, _settings.QHotkeyShortcut));
        _qShortcuts.Configure(_settings.QEnabled
            ? QActivationPolicy.Resolve(_settings.QActivationKeys, _settings.QActivationHotkey)
            : QActivationShortcuts.None, Infrastructure.IslandKeys.ById("assistant").Read(_settings),
            _settings.QEnabled ? Infrastructure.IslandKeys.ById("assistantCustom").Read(_settings) : "");
        _settingsViewModel?.SetQActivationStatus(_qShortcuts.Status);
    }

    private bool _liveSettingsApplied, _clipboardEnabled;
    private void ApplyLiveActivitySettings()
    {
        if (_settings is null) return;
        _media?.ConfigurePolling(_settings.MediaPollMilliseconds);
        _audio?.ConfigurePolling(_settings.AudioPollMilliseconds);
        _sysMon?.ConfigurePolling(_settings.SystemMonitorPollMilliseconds);
        _timerAlarm?.ConfigurePolling(_settings.TimerPollMilliseconds);
        _clock?.ConfigurePolling(_settings.ClockPollSeconds);
        _weather?.Configure(_settings.WeatherLocation, _settings.WeatherFahrenheit);
        _weather?.SetEnabled(_settings.ShowWeather);
        _weather?.ConfigurePolling(TimeSpan.FromMinutes(_settings.WeatherPollMinutes));
        _stocks?.Configure(_settings.StockSymbols);
        _stocks?.SetEnabled(_settings.ShowStocks);
        _stocks?.ConfigurePolling(TimeSpan.FromMinutes(_settings.StocksPollMinutes));
        if (_battery is not null)
        {
            _battery.LowThreshold = _settings.LowBatteryThreshold;
            _battery.WarningsEnabled = _settings.LowBatteryWarning;
            _battery.ConfigurePolling(TimeSpan.FromSeconds(_settings.BatteryPollSeconds));
        }
        _privacy?.ConfigurePolling(TimeSpan.FromSeconds(_settings.PrivacyPollSeconds));
        _theme?.ConfigurePolling(TimeSpan.FromSeconds(_settings.ThemePollSeconds));
        _airPods?.ConfigurePolling(TimeSpan.FromSeconds(_settings.AirPodsPollSeconds));
        ApplySystemMonitorSettings();
        if (_settings.RealAudioSpectrum) _spectrum?.Start();
        else _spectrum?.Stop();
        _calendar?.ConfigurePolling(TimeSpan.FromMinutes(_settings.CalendarPollMinutes));
        if (_settings.ShowNextMeeting) _ = _calendar!.StartAsync(_liveSettingsApplied); else _calendar!.Stop();
        _notifications?.Configure(TimeSpan.FromSeconds(_settings.NotificationPollSeconds));
        if (_settings.ShowNotifications) _ = _notifications!.StartAsync(_liveSettingsApplied); else _notifications!.Stop();
        if (!_liveSettingsApplied || _clipboardEnabled != _settings.ShowClipboard) { _clipboardEnabled = _settings.ShowClipboard; _clipboard!.Configure(_clipboardEnabled); }
        _liveSettingsApplied = true;
    }

    private void ApplySystemMonitorSettings()
    {
        if (_settings is null) return;
        if (_settings.ShowSystemMonitor || _settings.ShowRamInCompact || _settings.PinnedGlance is IslandGlance.Cpu or IslandGlance.Memory)
            _sysMon?.Start();
        else _sysMon?.Stop();
    }

    // Use the same image-aware history from the island menu and command palette.
    internal async Task DashboardToolAsync(string tool)
    {
        if (tool == "Capture") { _islandWindow?.OpenNoteShortcut(); return; }
        if (tool == "Dictate")
        {
            if (_flow == null || _settings?.FlowEnabled != true) { ShowSettings(); return; }
            if (_islandViewModel != null) _islandViewModel.IsExpanded=false;
            _flow.DashboardDictation();
            return;
        }
        if (tool=="Calculator")
        {
            await OpenCommandPaletteAsync();
            if (_paletteViewModel!=null) _paletteViewModel.Query="0";
            _paletteWindow?.QueryBox.SelectAll();
            return;
        }
        await OpenCommandPaletteAsync(tool.ToLowerInvariant());
    }

    private Task ShowClipboardAsync() => OpenCommandPaletteAsync("clipboard");

    // Pin the island open while any settings window is visible so live size/appearance edits are visible.
    private void UpdateKeepExpanded()
    {
        if (_islandViewModel is null) return;
        var keep = _settingsWindow?.IsVisible == true;
        _islandWindow?.SetSettingsWindowOpen(keep);
        _islandViewModel.KeepExpanded = keep;
        if (!keep) _islandViewModel.IsExpanded = false;
    }

    private void Recenter()
    {
        if (_islandWindow is null || _position is null || _settings is null) return;
        _islandWindow.ForceShow();
        _position.Recenter(_islandWindow, _settings);
        _settingsViewModel?.RefreshPositionControls();
        _ = _settingsService?.SaveAsync(_settings);
    }

    private bool? _appliedDarkTheme;
    private void ApplyGlobalTheme()
    {
        if (_theme is null || _settings is null) return;
        var dark = _theme.IsDark(_settings.Theme);
        if (_appliedDarkTheme == dark) return;
        _appliedDarkTheme = dark;
        SetBrush("SettingsBackgroundBrush", dark ? "#11151C" : "#F3F5F9");
        SetBrush("SettingsHeaderBrush", dark ? "#181D26" : "#F9FBFF");
        SetBrush("SettingsCardBrush", dark ? "#1B222D" : "#FFFFFFFF");
        SetBrush("SettingsCardBorderBrush", dark ? "#354052" : "#16000000");
        SetBrush("SettingsTextBrush", dark ? "#F1F5FB" : "#172033");
        SetBrush("SettingsMutedBrush", dark ? "#9AA8BB" : "#68758A");
        SetBrush("SettingsInputBrush", dark ? "#242D3A" : "#FFFFFFFF");
        SetBrush("SettingsSubtleButtonBrush", dark ? "#303A49" : "#E5EAF1");
    }

    private void SetBrush(string key, string color)
    {
        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
        brush.Freeze();
        Resources[key] = brush;
    }

    internal async Task BackupBeforeRollbackAsync()
    {
        await _settingsService!.SaveConfirmedAsync(_settings!);
        IslandRollback.BackupPreferences("before-rollback-to-2.2.0");
    }

    internal void RestartForUpdate()
    {
        _log?.Info($"Island closing for update: pid={Environment.ProcessId}, exe={Environment.ProcessPath}");
        try { ShutdownApplication(); }
        catch (Exception ex)
        {
            // The helper already accepted this update. A failing service disposer
            // must not leave a closed Settings window and a live parent process.
            _log?.Error("Island update shutdown cleanup failed", ex);
            if (!Dispatcher.HasShutdownStarted) Shutdown();
        }
    }
    internal void LogUpdateFailure(Exception ex) => _log?.Error("Island update failed", ex);

    private async void QuitFromTray()
    {
        if (_isShuttingDown) return;
        try { if (_islandWindow is { IsVisible: true } island) await island.PlayPointMotion(false); }
        finally { ShutdownApplication(); }
    }

    private void ShutdownApplication()
    {
        if (_isShuttingDown) return;
        _isShuttingDown = true;
        _updateChecks?.Cancel();
        _log?.Info("Application shutting down");
        _welcomeWindow?.Close();
        _paletteWindow?.Close();
        _screenshots?.Dispose();
        _tray?.Dispose();
        _timerViewModel?.Dispose();
        _settingsWindow?.Close();
        _islandViewModel?.Dispose();
        _voice?.Dispose();
        _keyboardLocks?.Dispose();
        _flow?.Dispose();
        _qSession?.Dispose();
        _codexClient?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _qSpeech?.Dispose();
        _weather?.Dispose();
        _sysMon?.Dispose();
        _spectrum?.Dispose();
        _stocks?.Dispose();
        _calendar?.Dispose();
        _notifications?.Dispose();
        _notificationHistory?.FlushAsync().GetAwaiter().GetResult();
        _qShortcuts?.Dispose();
        _hotkeys?.Dispose();
        _showSettingsRegistration?.Unregister(null);
        _showSettingsSignal?.Dispose();
        _airPods?.Dispose();
        _privacy?.Dispose();
        _media?.Dispose();
        _audio?.Dispose();
        _battery?.Dispose();
        _clock?.Dispose();
        _timerAlarm?.Dispose();
        _theme?.Dispose();
        _settingsService?.FlushAsync().GetAwaiter().GetResult();
        _log?.FlushAsync().GetAwaiter().GetResult();
        _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        Shutdown();
    }

    private void ToggleDefaultTimer()
    {
        if (_timerAlarm is null) return;
        var displayed = _islandViewModel?.DisplayTimer;
        if (displayed is { Phase: TimerPhase.Running }) _timerAlarm.PauseTimer(displayed.Id);
        else if (displayed is { Phase: TimerPhase.Paused }) _timerAlarm.ResumeTimer(displayed.Id);
        else _timerAlarm.StartTimer(TimeSpan.FromMinutes(10), "Shortcut timer");
    }

    private void ToggleFocus()
    {
        _islandViewModel?.ToggleFocusCommand.Execute(null);
        ApplySettings();
    }
}
