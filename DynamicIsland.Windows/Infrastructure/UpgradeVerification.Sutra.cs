using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.Services.Flow;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    internal static async Task RunSutraAsync(bool commandPanelsOnly = false, bool composerOnly = false, bool mascotOnly = false, bool graphiteOnly = false, bool notificationMotionOnly = false, bool welcomeOnly = false, bool typingPanelsOnly = false)
    {
        if (!AppDataPaths.IsPreview) throw new InvalidOperationException("Verification requires preview isolation.");
        var output = Path.Combine(AppDataPaths.Root, "captures"); Directory.CreateDirectory(output);
        var report = new List<string>();
        void Check(bool condition, string label)
        { report.Add((condition ? "PASS " : "FAIL ") + label); File.WriteAllLines(Path.Combine(output, "sutra-checks.txt"), report); if (!condition) throw new InvalidOperationException(label); }
        async Task Idle() => await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var log = new LoggingService(); log.SetDebugEnabled(true);
        var settings = new AppSettings { HasOnboarded = true, ShowNotifications = true, NotificationHistoryEnabled = true, ShowWeather = false, ShowSystemMonitor = false, QDisclosureAccepted = true, QSelectedProvider = "fixture", QSelectedModel = "fixture-default", ShowIslandInScreenshots = true, AlwaysOnTop = false, ExpandOnHover = false, AutoHideFullscreen = false };
        var persistence = new SettingsService(log);
        File.WriteAllText(persistence.SettingsPath, "{\"SchemaVersion\":12,\"NotificationPollSeconds\":4,\"ShowDate\":false,\"QSelectedProvider\":\"ollama\",\"QSelectedModel\":\"local\"}");
        var migrated = await persistence.LoadAsync();
        Check(migrated.SchemaVersion == new AppSettings().SchemaVersion && migrated.NotificationPollSeconds == 1 && !migrated.ShowCompactDate && !migrated.WakeListeningEnabled && !migrated.ShowDate && migrated.QSelectedModel == "local", "Settings migration preserves preferences and adds opt-in voice/compact date defaults");
        File.WriteAllText(persistence.SettingsPath, "{\"SchemaVersion\":12,\"NotificationPollSeconds\":8}");
        Check((await persistence.LoadAsync()).NotificationPollSeconds == 8, "Custom notification polling interval survives migration");
        File.WriteAllText(persistence.SettingsPath, """{"SchemaVersion":16,"IslandWidth":230,"IslandHeight":62,"IslandCornerRadius":22}""");
        var stock = await persistence.LoadAsync();
        Check(stock.IslandHeight == 44 && stock.IslandWidth == 230 && stock.IslandCornerRadius == 22, "Old stock shape upgrades to the pill");
        File.WriteAllText(persistence.SettingsPath, """{"SchemaVersion":16,"IslandWidth":173,"IslandHeight":38,"IslandCornerRadius":18}""");
        var custom = await persistence.LoadAsync();
        Check(custom.IslandHeight == 38 && custom.IslandWidth == 173 && custom.IslandCornerRadius == 18, "Custom compact dimensions survive migration");
        using var media = new MediaSessionService(log); using var audio = new AudioSessionService(log); using var battery = new BatteryService(); using var clock = new ClockService();
        using var timers = new TimerAlarmService(log); using var theme = new ThemeService(); using var weather = new WeatherService(log); using var monitor = new SystemMonitorService();
        var privacyFixture = PrivacySensorState.None;
        using var spectrum = new AudioSpectrumService(log); using var stocks = new StocksService(log); using var calendar = new CalendarService(log);
        using var privacy = new PrivacySensorService(log, Environment.GetEnvironmentVariable("ISLAND_VERIFY_PRIVACY") == "1" ? () => privacyFixture : null);
        var source = new NotificationSourceFixture { Snapshot = [new("Fixture", "Before first expansion", "Startup delivery", 901, DateTimeOffset.Now, "fixture.startup")] };
        using var notifications = new NotificationListenerService(log, source);
        var history = new NotificationHistoryService(log);
        var registry = new QProviderRegistry([new ProviderFixture("fixture"), new ProviderFixture("gemini")]);
        using var q = new QSessionController(registry);
        var screen = new CountingScreen();
        using var vm = new IslandViewModel(settings, media, audio, battery, clock, timers, theme, weather, monitor, spectrum, stocks, calendar, notifications, privacy, history, q, screen, new FakeSpeech(), new FakeSecrets(), qProviders: registry);
        using var timerVm = new TimerAlarmViewModel(timers, false);
        var position = new WindowPositionService();
        var window = new IslandWindow(vm, timerVm, position, persistence, log, new ScreenContextService(log)) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false, Title = "Sutra verification " + Guid.NewGuid().ToString("N") };
        var closingFixture = false;
        window.Closing += (_, args) =>
        {
            File.AppendAllText(Path.Combine(output, "island-close-trace.txt"), Environment.StackTrace + Environment.NewLine);
            // Desktop window-management utilities can send WM_CLOSE to an
            // invisible duplicate Island. Keep this isolated fixture alive until
            // its own cleanup so a passing test cannot be cut short.
            if (!closingFixture) args.Cancel = true;
        };
        var bindingLog = new TextWriterTraceListener(Path.Combine(output, "sutra-bindings.log"));
        var bindingClosed = false;
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingLog); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        try
        {
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_GRAPHITE_CORE") == "1")
            {
                await VerifyGraphiteAsync(vm, timerVm, window, persistence, log, registry, Check, output);
                Check(true, "Dashboard core checks completed");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_TOOL_PANELS") == "1")
            {
                window.Show(); window.ApplySettings();
                var fixtureAudio = new PaletteAudioFixture();
                var fixtureClipboard = new PaletteClipboardFixture();
                var fixtureOutputs = new PaletteOutputFixture();
                var toolRunner = new CommandRunner(vm, media, fixtureAudio, timers, timerVm, new SutraPaletteHost(vm, window),
                    new PaletteSeekFixture(), fixtureClipboard, fixtureOutputs);
                var toolPaletteVm = new CommandPaletteViewModel(toolRunner, settings, () => persistence.SaveAsync(settings));
                var toolPalette = new CommandPaletteWindow(toolPaletteVm, () => true, vm) { Opacity = 0, ShowActivated = false };
                try
                {
                    await VerifyToolPanelsAsync(toolPaletteVm, toolPalette, fixtureClipboard, fixtureOutputs, history, window, Check, output);
                    Check(true, "Command tool panels completed");
                }
                finally { toolPalette.Close(); }
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_REPLY_MOTION") == "1")
            {
                await VerifyAssistantReplyMotionAsync(Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"),
                    "Assistant reply motion has no WPF binding errors");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_FACE_MATERIAL") == "1")
            {
                await VerifyFaceMaterialAsync(vm, window, media, timers, timerVm, persistence, log, registry, Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"),
                    "Theme-matched island surfaces have no WPF binding errors");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_WIFI_INDICATOR") == "1")
            {
                settings.AnimationIntensity = AnimationIntensity.Reduced;
                settings.ShowConnectivity = true;
                settings.ShowEqualizerInCompact = false;
                settings.IslandWidth = 173;
                settings.IslandHeight = 38;
                vm.ApplySettings();
                window.Show();
                window.ApplySettings();
                await Task.Delay(250);
                ((DispatcherTimer)typeof(IslandViewModel).GetField("_connectivityTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!).Stop();
                var update = typeof(IslandViewModel).GetMethod("UpdateWifiState", BindingFlags.Instance | BindingFlags.NonPublic)!;
                update.Invoke(vm, [false]);
                await Task.Delay(2700);
                Check(!vm.ShowCompactWifiFeedback, "The initial Wi-Fi state does not remain as a notification");
                update.Invoke(vm, [true]);
                await Task.Delay(100);
                Check(vm.ShowCompactWifiFeedback && window.CompactWifiFeedback.IsVisible &&
                    !window.CompactEqualizerLane.IsVisible, $"Wi-Fi feedback appears in the compact slot with the equalizer disabled (flag={vm.ShowCompactWifiFeedback}, view={window.CompactWifiFeedback.IsVisible}, equalizer={window.CompactEqualizerLane.IsVisible}, expanded={vm.IsExpanded}, lock={vm.ShowCompactLockFeedback}, window={window.IsVisible})");
                vm.ShowKeyboardLock("Caps Lock", true);
                await Task.Delay(100);
                Check(window.CompactLockFeedback.IsVisible && !window.CompactWifiFeedback.IsVisible &&
                    window.CompactLockFeedback.Text == "CAPS ON" && !window.NotifBanner.IsVisible,
                    "Caps Lock takes the compact status slot instead of hiding the Island");
                vm.ShowKeyboardLock("Num Lock", false);
                await Task.Delay(100);
                Check(window.CompactLockFeedback.Text == "NUM OFF", "Rapid lock changes show the latest state");
                await Task.Delay(2700);
                Check(!vm.ShowCompactWifiFeedback && !window.CompactWifiFeedback.IsVisible && !window.CompactLockFeedback.IsVisible,
                    "Wi-Fi and keyboard feedback clear and restore the previous compact layout");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_AIRPODS_RINGS") == "1")
            {
                settings.AnimationIntensity = AnimationIntensity.Reduced;
                settings.ShowVolume = true;
                vm.ApplySettings();
                typeof(IslandViewModel).GetMethod("OnAudioChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(vm, [null, new AudioState { Availability = AudioAvailability.Available, OutputDeviceName = "Fixture output" }]);
                vm.IsExpanded = true;
                window.Show();
                window.ApplySettings();
                var change = typeof(IslandViewModel).GetMethod("OnAirPodsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
                change.Invoke(vm, [null, new AirPodsState { IsAvailable = true, IsConnected = true,
                    DeviceName = "Fixture AirPods", LeftBatteryPercent = 70 }]);
                await Task.Delay(200);
                window.UpdateLayout();
                var deck = window.GraphiteDeck;
                var left = (AirPodsBatteryRing)deck.FindName("LeftBatteryRing");
                var right = (AirPodsBatteryRing)deck.FindName("RightBatteryRing");
                var chargingCase = (AirPodsBatteryRing)deck.FindName("CaseBatteryRing");
                Check(left.IsVisible && left.Percent == 70 && !right.IsVisible && !chargingCase.IsVisible,
                    $"AirPods output shows only the reported battery readings (expanded={vm.IsExpanded}, show={vm.ShowAirPods}, volume={vm.ShowVolume}, tile={deck.GraphiteVolumeTile.IsVisible}, left={left.IsVisible}/{left.Percent}, right={right.IsVisible}, case={chargingCase.IsVisible})");
                change.Invoke(vm, [null, new AirPodsState { IsAvailable = true, IsConnected = true,
                    DeviceName = "Fixture AirPods", RightBatteryPercent = 80, CaseBatteryPercent = 50 }]);
                await Task.Delay(150);
                Check(!left.IsVisible && right.IsVisible && chargingCase.IsVisible &&
                    right.Percent == 80 && chargingCase.Percent == 50, "AirPods readings reflow as components change");
                change.Invoke(vm, [null, new AirPodsState { IsAvailable = true, IsConnected = true,
                    DeviceName = "Fixture AirPods", LeftBatteryPercent = 90, RightBatteryPercent = 80, CaseBatteryPercent = 50 }]);
                await Task.Delay(150);
                window.UpdateLayout();
                var content = new FormattedText("L 90–99%", System.Globalization.CultureInfo.CurrentUICulture,
                    System.Windows.FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10, System.Windows.Media.Brushes.White,
                    VisualTreeHelper.GetDpi(left).PixelsPerDip);
                var last = chargingCase.TranslatePoint(new System.Windows.Point(), deck.GraphiteVolumeTile);
                Check(left.IsVisible && right.IsVisible && chargingCase.IsVisible && content.Width <= left.ActualWidth - 20 &&
                    last.X + chargingCase.ActualWidth <= deck.GraphiteVolumeTile.ActualWidth + 1,
                    "Three AirPods readings fit the output tile with readable battery ranges");
                await CaptureSutraAsync(window, output, "airpods-readable");
                change.Invoke(vm, [null, AirPodsState.Unavailable]);
                await Task.Delay(100);
                Check(!right.IsVisible && !chargingCase.IsVisible, "Disconnected AirPods hide battery readings");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_MOTION_RATE") == "1")
            {
                var visibleMotion = Environment.GetEnvironmentVariable("ISLAND_VERIFY_VISIBLE_MOTION") == "1";
                if (visibleMotion)
                {
                    // This opt-in fixture exercises the compositor rather than an
                    // opacity-zero window, while never accepting desktop input.
                    window.Opacity = 1;
                    window.Topmost = false;
                    window.IsHitTestVisible = false;
                }
                settings.AnimationIntensity = AnimationIntensity.Normal;
                settings.ExpandOnHover = false;
                settings.IslandOpeningSpeedPercent = 100;
                vm.ApplySettings();
                window.Show();
                window.ApplySettings();
                await Task.Delay(500);
                var measurements = new List<string>();
                foreach (var opening in new[] { true, false, true, false })
                {
                    var samples = new List<double>();
                    var sampleClock = Stopwatch.StartNew();
                    var previous = window.GlassShell.VisibleSize;
                    void Observe(object? _, EventArgs __)
                    {
                        var size = window.GlassShell.VisibleSize;
                        if (size != previous) { samples.Add(sampleClock.Elapsed.TotalMilliseconds); previous = size; }
                    }
                    CompositionTarget.Rendering += Observe;
                    try
                    {
                        vm.IsExpanded = opening;
                        await Task.Delay(700);
                    }
                    finally { CompositionTarget.Rendering -= Observe; }
                    var gaps = samples.Zip(samples.Skip(1), (a,b) => b-a).ToArray();
                    measurements.Add($"{(opening ? "open" : "close")} samples={samples.Count} averageFps={(gaps.Length == 0 ? 0 : 1000 / gaps.Average()):F1} longestGapMs={(gaps.Length == 0 ? 0 : gaps.Max()):F1}");
                    Check(samples.Count >= 3, "Dashboard motion renders multiple intermediate frames");
                }
                File.WriteAllLines(Path.Combine(output, "dashboard-frame-rates.txt"), measurements);
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_SCREEN_REQUEST") == "1")
            {
                await vm.StartChatAsync("hello");
                Check(screen.Captures == 0 && q.Snapshot.Context is null, "Ordinary typed chat does not capture");
                await vm.SubmitQAsync("Can you look at my screen and explain it?");
                Check(screen.Captures == 1 && q.Snapshot.Context is not null && !vm.QUseScreenNext, "Explicit typed request captures once");
                await vm.SubmitQAsync("ordinary follow up");
                Check(screen.Captures == 1 && q.Snapshot.Context is null, "Following question does not reuse screen context");
                await vm.SubmitVoiceTurnAsync("Please check my screen", CancellationToken.None);
                Check(screen.Captures == 2 && !vm.QUseScreenNext, "Explicit spoken request captures once");
                await vm.SubmitQAsync("do not look at my screen");
                Check(screen.Captures == 2 && q.Snapshot.Context is null, "Negative request does not capture");
                vm.QCompareEnabled = true;
                await vm.SubmitQAsync("look at my screen");
                Check(screen.Captures == 3 && !vm.QUseScreenNext && !string.IsNullOrWhiteSpace(vm.QLeftAnswer) && !string.IsNullOrWhiteSpace(vm.QRightAnswer), "Comparison shares a single explicit screen capture");
                vm.QCompareEnabled = false;
                settings.QDisclosureAccepted = false;
                await vm.SubmitQAsync("look at my screen");
                Check(screen.Captures == 3, "Disclosure is required before screen capture");
                return;
            }
            if (typingPanelsOnly)
            {
                settings.AnimationIntensity = AnimationIntensity.Expressive;
                var typingRunner = new CommandRunner(vm, media, new PaletteAudioFixture(), timers, timerVm, new SutraPaletteHost(vm, window));
                using var typingCodex = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
                var typingSettings = new SettingsViewModel(settings, persistence, new StartupService(log), vm.ApplySettings,
                    () => { }, () => { }, new FakeSecrets(), registry, new CodexAccountCoordinator(typingCodex.Client, log));
                await TypingAccentVerification.VerifyPanelsAsync(window, vm, typingSettings, typingRunner, Check);
                return;
            }
            if (welcomeOnly)
            {
                window.Show(); await Idle();
                var compact = (FrameworkElement)window.FindName("CompactContent");
                var startupLogo = VisualDescendants(compact).OfType<SutraLogoView>().Single(logo => logo.IsVisible);
                var startupImage = (System.Windows.Controls.Image)startupLogo.FindName("LogoImage");
                var firstFrame = startupImage.Source;
                await WaitForSutraAsync(() => !ReferenceEquals(firstFrame, startupImage.Source));
                Check(startupImage.Source is BitmapSource, "The compact Island logo animates on startup");
                startupLogo.SetCurrentValue(UIElement.VisibilityProperty, Visibility.Collapsed);
                var settledFrame = startupImage.Source;
                startupLogo.SetCurrentValue(UIElement.VisibilityProperty, Visibility.Visible);
                await Task.Delay(100);
                Check(ReferenceEquals(settledFrame, startupImage.Source), "Hiding and showing the compact logo leaves the final frame in place");
                settings.AnimationIntensity = AnimationIntensity.Expressive;
                vm.ApplySettings();
                var dashboard = (GraphiteIslandView)window.FindName("GraphiteDeck");
                var expandedLogo = (System.Windows.Controls.Image)dashboard.FindName("ExpandedBrandLogo");
                var stillLogo = System.Windows.Application.Current.FindResource("SutraIslandLogo");
                for (int i = 0; i < 3; i++)
                {
                    vm.IsExpanded = true;
                    window.ApplySettings();
                    await WaitForSutraAsync(() => expandedLogo.IsVisible);
                    Check(ReferenceEquals(expandedLogo.Source, stillLogo), "The expanded header shows the still logo in Expressive mode");
                    vm.IsExpanded = false;
                    window.ApplySettings();
                    await WaitForSutraAsync(() => !expandedLogo.IsVisible);
                }
                settings.AnimationIntensity = AnimationIntensity.Normal;
                vm.ApplySettings();
                using var welcomeCodex = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
                var welcomeSettings = new SettingsViewModel(settings, persistence, new StartupService(log), vm.ApplySettings,
                    () => { }, () => { }, new FakeSecrets(), registry, new CodexAccountCoordinator(welcomeCodex.Client, log));
                welcomeSettings.AttachWakeTraining(vm);
                await VerifyWelcomeAsync(settings, vm, window, welcomeSettings, Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Welcome has no WPF binding errors");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_PRIVACY")=="1")
            {
                await VerifyPrivacyAsync(vm, window, privacy, state => privacyFixture = state, Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Privacy indicators render without WPF binding errors");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_CONFIRMATION") is { Length: > 0 } scenario)
            {
                await VerifyUpdateConfirmationAsync(window, vm, Check, output, scenario);
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_NOTCH")=="1")
            {
                await VerifyNotchAsync(vm, window, persistence, log, registry, Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Notch settings and preview have no WPF binding errors");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_BACKDROP")=="1") { await VerifyDesktopFrostAsync(vm,window,output); return; }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_PERFORMANCE")=="1") { await VerifyPerformanceAsync(vm,Check,output); return; }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_LEVEL_MOTION")=="1")
            {
                settings.IslandWidth = 173;
                settings.IslandHeight = 38;
                settings.AnimationIntensity = AnimationIntensity.Expressive;
                vm.IsExpanded = false;
                vm.ApplySettings();
                window.Show();
                window.ApplySettings();
                await Task.Delay(550);
                await WaitForSutraAsync(() => Math.Abs(window.GlassShell.VisibleSize.Width - window.Metrics().cW) < 1 &&
                    Math.Abs(window.GlassShell.VisibleSize.Height - window.Metrics().cH) < 1);
                var before = window.GlassShell.VisibleSize;
                void ShowLevel() => typeof(IslandWindow).GetMethod("ShowDesktopLevel",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, null);
                ShowLevel();
                Check(window.GlassShell.VisibleSize.Width < 326, "Volume begins at the compact width");
                await WaitForSutraAsync(() => window.GameLevel.IsVisible && window.GameLevel.Opacity > .99 &&
                    window.GlassShell.VisibleSize.Width >= 326 && !window.CompactForeground.IsVisible);
                Check(window.GameLevel.IsVisible && window.GameLevel.Opacity == 1 &&
                    window.GlassShell.VisibleSize.Width >= 326 && !window.CompactForeground.IsVisible,
                    "Volume expands and fully replaces compact content");
                vm.ShowKeyboardLock("Caps Lock", true);
                window.UpdateLayout();
                Check(window.LevelLockFeedback.IsVisible && !window.VolumePercent.IsVisible && window.LevelSlider.IsVisible,
                    "Keyboard lock feedback remains visible without blocking the volume slider");
                ShowLevel();
                Check(window.GameLevel.Opacity == 1, "Repeated changes preserve the current level face");
                // The fixture has no user interaction. Do not let the real desktop
                // cursor hovering over its invisible window keep the slider open.
                window.GameLevel.IsHitTestVisible = false;
                try
                {
                    await WaitForSutraAsync(() => !window.GameLevel.IsVisible);
                    await WaitForSutraAsync(() => window.CompactForeground.IsVisible && window.CompactForeground.Opacity > .99 &&
                        Math.Abs(window.GlassShell.VisibleSize.Width - window.Metrics().cW) < 1 &&
                        Math.Abs(window.GlassShell.VisibleSize.Height - window.Metrics().cH) < 1);
                }
                catch (TimeoutException)
                {
                    File.WriteAllText(Path.Combine(output, "level-timeout.txt"),
                        $"level={window.GameLevel.Visibility}/{window.GameLevel.IsVisible}, mouse={window.GameLevel.IsMouseOver}, capture={window.GameLevel.IsMouseCaptureWithin}, " +
                        $"compact={window.CompactForeground.Visibility}/{window.CompactForeground.Opacity}, " +
                        $"before={before}, after={window.GlassShell.VisibleSize}, lock={vm.IsLockBannerActive}, expanded={vm.IsExpanded}");
                    throw;
                }
                Check(window.CompactForeground.IsVisible && window.CompactForeground.Opacity == 1 &&
                    Math.Abs(window.GlassShell.VisibleSize.Width - window.Metrics().cW) < 1 &&
                    Math.Abs(window.GlassShell.VisibleSize.Height - window.Metrics().cH) < 1, "Volume returns to the configured compact bounds");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_VOLUME_SPACING")=="1")
            {
                await VerifyVolumeSpacingAsync(vm, timers, window, Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Volume and compact spacing render without WPF binding errors");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_FEATURE_SETTINGS")=="1")
            {
                if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_SETTINGS_ONLY") != "1")
                    await VerifyGoogleBrowserAsync(vm, window, media, timers, timerVm, Check, output);
                await VerifyFeatureSettingsAsync(vm, window, persistence, log, registry, Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Feature settings render without WPF binding errors");
                return;
            }
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_TIMER_ONLY")=="1")
            {
                timers.StartTimer(TimeSpan.FromMinutes(5),"Fixture");
                window.Show(); await Idle();
                await VerifyTimerMotionAsync(settings,vm,window,Check,output);
                return;
            }
            if (notificationMotionOnly)
            {
                window.Show();
                await Idle();
                if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_BUBBLES") == "1")
                {
                    await VerifyBubbleRoutingAsync(window, vm, timers, timerVm, Check, output);
                    return;
                }
                await VerifyNotificationMotionAsync(settings, vm, window, Check, output);
                await VerifyNotificationClicksAsync(settings, vm, window, Check);
                vm.TimerEditorOpen = false;
                vm.IsExpanded = false;
                timers.StartTimer(TimeSpan.FromMinutes(5), "Timer press test");
                await Idle();
                Check(window.CompactTimerOrb.IsVisible, "An active timer exposes its own bubble");
                window.CompactTimerOrb.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left)
                    { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                Check(vm.TimerEditorOpen, "Pressing the timer bubble still opens the timer editor");
                window.CloseTimerPanel();
                timers.CancelTimer();
                bindingLog.Flush();
                PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close();
                bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output,"sutra-bindings.log")).Contains("Error:"), "Standalone notification presentation has no WPF binding errors");
                return;
            }
            if (graphiteOnly) { await VerifyGraphiteAsync(vm, timerVm, window, persistence, log, registry, Check, output); await VerifyGraphiteMaterialAsync(vm,window,timerVm,media,timers,persistence,log,history,Check,output); bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog); bindingLog.Close(); bindingClosed = true; Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Graphite screens render without WPF binding errors"); return; }
            if (mascotOnly)
            {
                await VerifyCompactVoiceMotionAsync(vm, Check, output);
                await VerifyMascotMotionAsync(Check, output);
                await VerifyMascotCornerBulbAsync(Check, output);
                await VerifyAssistantReplyMotionAsync(Check, output);
                bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Mascot corner bulb verification completed without WPF binding errors");
                return;
            }
            if (composerOnly)
            {
                window.Show(); await Idle();
                var shell = (NotchBorder)window.FindName("GlassShell");
                Check(shell.ActualHeight == 44 && shell.CornerRadius.TopLeft == shell.ActualHeight / 2, "Default shell has full pill ends");
                spectrum.Start();
                await Task.Delay(120);
                var stopWatch = Stopwatch.StartNew();
                spectrum.Stop();
                Check(stopWatch.Elapsed < TimeSpan.FromSeconds(1), "An idle spectrum worker wakes for shutdown without a join timeout");
                var logo = VisualDescendants(shell).OfType<SutraLogoView>().First(v => v.IsVisible);
                await WaitForSutraAsync(() => logo.HasAnimationFrames);
                logo.ReducedMotion = true;
                Check(!logo.HasAnimationFrames && ((System.Windows.Controls.Image)logo.FindName("LogoImage")).Source is BitmapSource and not CroppedBitmap,
                    "Settled logo releases its animation frames and displays a standalone image");
                await CaptureSutraAsync(window, output, "default-pill");
                settings.IslandWidth = 173; settings.IslandHeight = 38; settings.IslandCornerRadius = 18;
                settings.ShowRamInCompact = true;
                vm.ApplySettings(); window.ApplySettings(); await Idle();
                await CaptureSutraAsync(window, output, "narrow-pill");
                settings.FlowEnabled = settings.FlowSounds = settings.FlowDuckAudio = false;
                using var flow = new FlowController(settings, persistence, window.Dispatcher, log, registry, new FakeSecrets());
                var flowVm = new FlowSettingsViewModel(settings, persistence, flow);
                window.AttachFlow(flow);
                var flowMenu = (System.Windows.Controls.MenuItem)window.FindName("FlowCopyMenu");
                typeof(FlowController).GetMethod("Hold", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(flow, ["fixture only"]);
                Check(flowMenu.Visibility == Visibility.Visible && flowVm.CopyHeldTextCommand.CanExecute(null) &&
                    flowVm.HeldDescription.Contains("Clears in"), "Undelivered Flow text enables recovery with a countdown");
                var publishFlow = typeof(FlowController).GetMethod("Publish", BindingFlags.Instance | BindingFlags.NonPublic)!;
                publishFlow.Invoke(flow, [new FlowStatus(FlowState.Error, "Focus changed", HasUndeliveredText: true)]);
                await Task.Delay(420);
                var hint = (TextBlock)window.FindName("FlowRecoveryHint");
                Check(hint.IsVisible && hint.ActualWidth > 0 && hint.ActualWidth + 56 <= shell.ActualWidth,
                    "Narrow pill shows a recovery hint with room for the error mark");
                await CaptureSutraAsync(window, output, "flow-hint");
                publishFlow.Invoke(flow, [new FlowStatus(FlowState.Idle)]);
                using var fixtureCodex = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
                var fullUpdates = 0;
                var fixtureEditorVm = new SettingsViewModel(settings, persistence, new StartupService(log),
                    () => { fullUpdates++; vm.ApplySettings(); window.ApplySettings(); }, () => { }, () => { },
                    new FakeSecrets(), registry, new CodexAccountCoordinator(fixtureCodex.Client, log), window.ApplyLayoutSettings);
                var fixtureEditor = new SettingsWindow(fixtureEditorVm, vm, window) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
                try
                {
                    var flowPage = (FrameworkElement)fixtureEditor.FindName("FlowPage");
                    flowPage.DataContext = flowVm;
                    fixtureEditor.Show(); await Idle();
                    await VerifyUpdateProgressAsync(window, fixtureEditor, vm, Check, output);
                    var findBox = (System.Windows.Controls.TextBox)fixtureEditor.FindName("SettingsSearchBox");
                    var results = (ItemsControl)fixtureEditor.FindName("SettingsMatches");
                    findBox.Text = "Flow failed paste";
                    await Idle();
                    Check(results.IsVisible && results.Items[0] is SettingSearchEntry { Property: "CopyHeldTextCommand" }, "Settings surfaces a direct match for a failed Flow paste");
                    ((System.Windows.Controls.Button)VisualDescendants(results).First(item => item is System.Windows.Controls.Button))
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    await Idle();
                    Check(flowPage.IsVisible, "Search reaches recovery in Sutra Flow");
                    await CaptureSutraAsync(fixtureEditor, output, "flow-recovery");
                    flowVm.DiscardHeldTextCommand.Execute(null);
                    Check(flowMenu.Visibility == Visibility.Collapsed && !flowVm.CopyHeldTextCommand.CanExecute(null),
                        "Discard removes both Flow recovery actions");
                    findBox.Text = "pill";
                    await Idle();
                    Check(results.IsVisible && results.Items[0] is SettingSearchEntry { Property: "ApplyIslandPresetCommand" }, "Searching for pill finds the appearance presets");
                    await CaptureSutraAsync(fixtureEditor, output, "settings-search");
                    fixtureEditor.OpenSearch(nameof(SettingsViewModel.ShowRamInCompact)); await Idle();
                    var ramToggle = FeatureLogicalDescendants(fixtureEditor).OfType<System.Windows.Controls.CheckBox>()
                        .Single(x => x.IsVisible && x.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)
                            ?.ParentBinding.Path?.Path == nameof(SettingsViewModel.ShowRamInCompact));
                    var click = typeof(System.Windows.Controls.Primitives.ToggleButton).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!;
                    var updates = fullUpdates;
                    click.Invoke(ramToggle, null);
                    Check(fullUpdates == updates + 1 && !settings.ShowRamInCompact, "A settings toggle applies once");
                    var thumb = (FrameworkElement)ramToggle.Template.FindName("Thumb", ramToggle);
                    Check(thumb.RenderTransform is TranslateTransform { HasAnimatedProperties: true }, "A visible switch slides when clicked");
                    click.Invoke(ramToggle, null);
                    click.Invoke(ramToggle, null);
                    await WaitForSutraAsync(() => Math.Abs(((TranslateTransform)thumb.RenderTransform).X) < .001);
                    Check(ramToggle.IsChecked == false && !settings.ShowRamInCompact, "Rapid switch reversals keep the final preference");
                    fixtureEditor.OpenSearch("ApplyIslandPresetCommand"); await Idle();
                    var shapeUpdates = fullUpdates;
                    var priorScale = fixtureEditorVm.InterfaceScale;
                    var priorClockSize = vm.CompactClockFontSize;
                    fixtureEditorVm.InterfaceScale = 110;
                    Check(fullUpdates == shapeUpdates && vm.CompactClockFontSize > priorClockSize,
                        "Changing interface scale updates typography without a service restart");
                    fixtureEditorVm.InterfaceScale = priorScale;
                    fixtureEditorVm.IslandWidth = 85;
                    await Idle();
                    Check(vm.IsHolePunchMode && !vm.ShowCompactStatusContent && shell.Width == 85,
                        "Dragging width across the hole-punch boundary updates the live layout");
                    var pillOption = (System.Windows.Controls.RadioButton)fixtureEditor.FindName("ShapePill");
                    Check(fixtureEditorVm.ActiveIslandPreset == "Custom" && pillOption.IsChecked == false,
                        "Manual dimensions clear the shape selection");
                    fixtureEditorVm.ApplyIslandPresetCommand.Execute("Pill"); await Idle();
                    Check(pillOption.IsChecked == true && fixtureEditorVm.ActiveIslandPreset == "Pill", "The active shape is marked in Settings");
                    Check(fullUpdates == shapeUpdates && vm.ShowCompactStatusContent,
                        "Layout edits update the island without reconfiguring unrelated services");
                    Check(shell.ActualWidth == 230 && shell.ActualHeight == 44 && shell.CornerRadius.TopLeft == 22 &&
                        fixtureEditorVm.SelectedSectionKey == "appearance", "Pill preset restores the stock shape from custom dimensions");
                    await Task.Delay(245);
                    await CaptureSutraAsync(fixtureEditor, output, "pill-settings");
                    await VerifySettingsPreviewAsync(fixtureEditor, fixtureEditorVm, vm, window, Check, output);
                }
                finally { fixtureEditor.Close(); }
                vm.IsExpanded = true;
                await Task.Delay(55);
                vm.IsExpanded = false;
                await WaitForSutraAsync(() => shell.VisibleSize.Width == 230 && shell.Width == 230);
                Check(((FrameworkElement)window.FindName("CompactContent")).Opacity == 1 &&
                    window.ExpandedContent.RenderTransform.Value.IsIdentity && shell.UseLayoutRounding, "Reversing the main morph settles cleanly");
                window.ShowTimerPanel(); await Task.Delay(80); window.CloseTimerPanel();
                await WaitForSutraAsync(() => !vm.TimerEditorOpen);
                Check(!((FrameworkElement)window.FindName("TimerPanelHost")).IsVisible,
                    "Closing the timer during entry retires its presentation");
                var dots = (FlowDotMatrixView)window.FindName("FlowDots");
                var overlay = (FrameworkElement)window.FindName("FlowOverlay");
                publishFlow.Invoke(flow, [new FlowStatus(FlowState.Listening)]);
                Check(dots.IsRendering, "Flow renders live input");
                publishFlow.Invoke(flow, [new FlowStatus(FlowState.Pasted)]);
                await WaitForSutraAsync(() => !dots.IsRendering);
                await CaptureSutraAsync(window, output, "flow-check");
                publishFlow.Invoke(flow, [new FlowStatus(FlowState.Polishing)]);
                Check(dots.IsRendering, "Flow shows processing while work is in progress");
                settings.AnimationIntensity = AnimationIntensity.Reduced;
                vm.ApplySettings(); window.ApplySettings(); await Idle();
                Check(!dots.IsRendering && overlay.IsVisible && overlay.Opacity == 1, "Switching to reduced motion settles a visible Flow pose without frame callbacks");
                publishFlow.Invoke(flow, [new FlowStatus(FlowState.Idle)]);
                Check(!overlay.IsVisible, "Reduced motion retires the Flow overlay immediately");
                settings.AnimationIntensity = AnimationIntensity.Normal;
                vm.ApplySettings(); window.ApplySettings();
                position.VerificationWorkArea = (640, 480);
                await VerifyComposerKeysAsync(vm, window, Check);
                bindingLog.Flush();
                PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                bindingLog.Close(); bindingClosed = true;
                Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Composer keyboard verification completed without WPF binding errors");
                return;
            }
            var paletteMotionOnly = Environment.GetEnvironmentVariable("ISLAND_VERIFY_PALETTE_MOTION") == "1";
            if (commandPanelsOnly || paletteMotionOnly)
            {
                if (commandPanelsOnly)
                {
                    await VerifyBrandingAndMiniPlaybackAsync(vm, window, Check, output);
                    await VerifyComposerKeysAsync(vm, window, Check);
                }
                var panelAudio = new PaletteAudioFixture();
                var panelMedia = new PaletteSeekFixture();
                var panelClipboard = new PaletteClipboardFixture(); var panelOutputs = new PaletteOutputFixture();
                var panelHost = new SutraPaletteHost(vm, window);
                var panelRunner = new CommandRunner(vm, media, panelAudio, timers, timerVm, panelHost, panelMedia, panelClipboard, panelOutputs);
                var panelVm = new CommandPaletteViewModel(panelRunner, settings, () => persistence.SaveAsync(settings));
                var panelWindow = new CommandPaletteWindow(panelVm, () => true) { Opacity = 0, ShowActivated = false };
                try
                {
                    if (paletteMotionOnly)
                    {
                        await VerifyPalettePresentationAsync(panelVm, panelWindow, log, Check, output);
                        await VerifyAssistantActionMotionAsync(Check, output);
                        bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                        bindingLog.Close(); bindingClosed = true;
                        Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Palette and Assistant actions have no WPF binding errors");
                        return;
                    }
                    await VerifyCommandPanelsAsync(panelVm, panelWindow, panelAudio, timers, Check, output);
                    await VerifySeekPanelAsync(panelVm, panelWindow, panelMedia, Check, output);
                    await VerifyToolPanelsAsync(panelVm, panelWindow, panelClipboard, panelOutputs, history, window, Check, output);
                    await VerifyClipboardImagesAndCaretsAsync(panelVm, panelWindow, panelClipboard, window, Check, output);
                    await VerifyPalettePresentationAsync(panelVm, panelWindow, log, Check, output);
                    await VerifyDelayedOutputLayoutAsync(panelVm, panelWindow, panelOutputs, Check, output);
                    await VerifyInstalledCodexVersionAsync(window, log, Check);
                    await VerifyPercentageCalculatorAsync(panelVm, panelWindow, Check, output);
                    panelVm.Query="screenshot";
                    Check(panelVm.SelectedSuggestion?.Command?.Id==PaletteCommand.Screenshot,"Screenshot appears in command palette search");
                    await panelVm.ExecuteAsync();
                    Check(panelHost.OpenedScreenshot,"Screenshot command routes to the local capture tool");
                    await VerifyAssistantIslandControlsAsync(vm, panelRunner, panelAudio, panelOutputs, panelHost, persistence, Check);
                    await VerifyAssistantActionMotionAsync(Check, output);
                    await VerifyAssistantReplyMotionAsync(Check, output);
                    await VerifyMascotMotionAsync(Check, output);
                    await VerifyMascotCornerBulbAsync(Check, output);
                    bindingLog.Flush();
                    PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
                    bindingLog.Close(); bindingClosed = true;
                    Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Command panels have no WPF binding errors");
                }
                finally { panelWindow.Close(); }
                return;
            }
            await notifications.StartAsync();
            Check(history.Items.Count == 1 && !vm.ShowNotification, "Notification received before visual readiness remains queued");
            window.Show(); await Idle(); window.UpdateLayout();
            var banner = (NotificationMorphHost)window.FindName("NotifBanner");
            Check(vm.ShowNotification && !vm.IsExpanded && banner.Visibility == Visibility.Visible, "First notification appears while collapsed without expansion or input");
            await WaitForSutraAsync(() => banner.RevealProgress > .99);
            window.UpdateLayout();
            Check(banner.RevealProgress > .99 && ((TextBlock)window.FindName("NotifTitleText")).Text == "Before first expansion", "First banner completes the existing morph with correct text");
            var bottom = banner.TranslatePoint(new System.Windows.Point(0, banner.ActualHeight), window).Y;
            Check(bottom <= window.ActualHeight + 1, "Banner fits inside the compact window bounds");
            vm.DismissVisibleBanner(); await Idle();
            Check(!vm.ShowNotification && source.Dismissed.Count == 1, "Banner dismissal reaches its original Windows source");
            var latency = Stopwatch.StartNew();
            source.Snapshot = [new("Fixture", "Second arrival", "Event delivery", 902, DateTimeOffset.Now, "fixture.second")]; source.Added!();
            await Idle(); window.UpdateLayout();
            Check(vm.ShowNotification && banner.Visibility == Visibility.Visible, "Event-driven delivery works without hover");
            report.Add($"METRIC accepted-event-to-layout-ms={latency.Elapsed.TotalMilliseconds:0.0}");
            vm.ShowKeyboardLock("Caps Lock", true); await Idle();
            Check(vm.IsLockBannerActive && vm.BannerTitle == "Caps Lock On" && !vm.ShowNotification, "Caps Lock temporarily replaces ordinary notification");
            Check(((Border)window.FindName("NotifCard")).MinWidth == 180, "Lock feedback uses the smaller banner layout");
            await Task.Delay(420); await CaptureSutraAsync(window, output, "caps-lock");
            vm.ShowKeyboardLock("Num Lock", false); Check(vm.BannerTitle == "Num Lock Off", "Rapid lock toggles replace feedback with latest state");
            Check(history.Items.Count == 1, "Lock feedback never enters Windows notification history");
            await Task.Delay(2100); await Idle();
            Check(!vm.IsLockBannerActive && vm.ShowNotification && vm.NotificationTitle == "Second arrival", "Interrupted notification resumes after lock feedback expires");
            vm.DismissVisibleBanner(); vm.SetFocusMode(true); vm.ShowKeyboardLock("Caps Lock", false);
            Check(vm.ShowBanner && vm.BannerTitle == "Caps Lock Off", "Lock feedback remains visible in Focus mode");
            vm.DismissVisibleBanner(); vm.SetFocusMode(false);
            timers.StartTimer(TimeSpan.FromSeconds(1), "Urgent fixture");
            var urgentTimer = timers.State.Timers.Last(); urgentTimer.Phase = TimerPhase.Completed; timers.SelectTimer(urgentTimer.Id);
            vm.ShowKeyboardLock("Caps Lock", true);
            Check(vm.HasUrgentAlert && !vm.IsLockBannerActive, "Urgent timer alerts take priority over lock feedback");
            vm.DismissUrgentCommand.Execute(null); vm.DismissVisibleBanner();
            settings.CapsLockNotifications = false; vm.ShowKeyboardLock("Caps Lock", true); Check(!vm.IsLockBannerActive, "Caps Lock feedback toggle disables only that key"); settings.CapsLockNotifications = true;
            vm.InteractionProtected = true;
            source.Snapshot = [new("Fixture", "Deferred arrival", "Queued", 903, DateTimeOffset.Now, "fixture.deferred")]; source.Added!(); await Idle();
            Check(!vm.ShowNotification, "Protected interaction defers ordinary banners");
            vm.InteractionProtected = false;
            Check(vm.ShowNotification && vm.NotificationTitle == "Deferred arrival", "Ending interaction presents pending notification immediately"); vm.DismissVisibleBanner();
            // Functional visibility checks should not race an in-flight expansion.
            // Motion timing is exercised separately below with normal animation enabled.
            settings.AnimationIntensity = AnimationIntensity.Reduced;
            settings.ShowBattery = false; settings.ShowClock = false; settings.ShowDate = true; settings.ShowCompactDate = true;
            vm.ApplySettings(); vm.IsExpanded = true; window.ApplySettings(); await Idle(); window.UpdateLayout();
            var dates = VisualDescendants(window).OfType<TextBlock>().Where(x => System.Windows.Data.BindingOperations.GetBindingExpression(x, TextBlock.TextProperty)?.ParentBinding.Path?.Path == "DateText").ToArray();
            Check(dates.Any(x => x.IsVisible && x.ActualHeight > 0), "Expanded date renders with battery and clock disabled");
            await CaptureSutraAsync(window, output, "date-desktop");
            settings.IslandVisualMode = IslandVisualMode.Stats; vm.ApplySettings(); window.ApplySettings(); await Idle();
            Check(dates.Any(x => x.IsVisible), "Stats expanded date renders independently of battery and clock");
            vm.IsExpanded = false; window.ApplySettings(); await Idle();
            Check(VisualDescendants(window).OfType<TextBlock>().Any(x => x.IsVisible && System.Windows.Data.BindingOperations.GetBindingExpression(x, TextBlock.TextProperty)?.ParentBinding.Path?.Path == "CompactDateText"), "Optional compact date renders with clock disabled");
            var priorWidth = settings.IslandWidth; var priorHeight = settings.IslandHeight;
            settings.IslandWidth = 90; settings.IslandHeight = 48; vm.ApplySettings(); window.ApplySettings(); await Idle();
            Check(!vm.ShowCompactDate && (string?)((FrameworkElement)window.FindName("CompactContent")).ToolTip == vm.DateLongText, "Hole-punch layout preserves the date through its tooltip");
            settings.IslandWidth = priorWidth; settings.IslandHeight = priorHeight; vm.ApplySettings(); window.ApplySettings();
            settings.ShowCompactDate = false; vm.ApplySettings(); Check(!vm.ShowCompactDate, "Compact date switch applies immediately");
            settings.IslandVisualMode = IslandVisualMode.Apple; vm.ApplySettings(); window.ApplySettings();
            await vm.StartChatAsync("hello");
            Check(screen.Captures == 0 && q.Snapshot.Context is null && vm.QResponse.Length > 0, "Ordinary assistant chat answers without screen capture");
            await vm.StartChatAsync("follow up"); Check(screen.Captures == 0, "Follow-up chat does not trigger screen capture");
            ((System.Windows.Controls.CheckBox)window.FindName("UseScreenCheckBox")).IsChecked = true;
            Check(vm.QUseScreenNext, "Visible Use screen control enables one-shot context capture");
            await vm.SubmitQAsync("screen question");
            Check(screen.Captures == 1 && !vm.QUseScreenNext, "Use screen captures exactly once and resets its toggle");
            await vm.SubmitQAsync("ordinary follow up"); Check(screen.Captures == 1 && q.Snapshot.Context is null, "Next ordinary question clears previous screen context");
            vm.QCompareEnabled = true; await vm.SubmitQAsync("compare ordinary options");
            Check(screen.Captures == 1 && !string.IsNullOrWhiteSpace(vm.QLeftAnswer) && !string.IsNullOrWhiteSpace(vm.QRightAnswer), "Ordinary comparison answers from both providers without screen capture");
            vm.QCompareEnabled = false;
            typeof(IslandViewModel).GetMethod("OnVoiceChanged", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(vm, [new AssistantVoiceSnapshot(AssistantVoiceState.Listening, "Listening…")]);
            Check(vm.PinExpanded && vm.IsExpanded, "Voice listening keeps the auto-expanded assistant visible without stealing focus");
            Check(((TextBlock)window.FindName("VoiceStatusText")).Text.StartsWith("Listening"), "Voice listening status is visible in the assistant composer");
            typeof(IslandViewModel).GetMethod("OnVoiceChanged", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(vm, [new AssistantVoiceSnapshot(AssistantVoiceState.Off, "Voice ready")]);
            await VerifyWakeLifetimeAsync(settings, vm, Check);
            vm.KeepExpanded = true; vm.IsExpanded = true; window.ApplySettings(); await Task.Delay(450); await Idle();
            await CaptureSutraAsync(window, output, "sutra-assistant"); vm.KeepExpanded = false;
            vm.ClearQ(); await Idle();
            var host = new SutraPaletteHost(vm, window);
            var paletteAudio = new PaletteAudioFixture();
            var runner = new CommandRunner(vm, media, paletteAudio, timers, timerVm, host);
            var paletteVm = new CommandPaletteViewModel(runner, settings, () => persistence.SaveAsync(settings));
            var prepare = Stopwatch.StartNew();
            var palette = new CommandPaletteWindow(paletteVm, () => true) { Opacity = 0, ShowActivated = false };
            new System.Windows.Interop.WindowInteropHelper(palette).EnsureHandle(); palette.Measure(new System.Windows.Size(palette.Width, double.PositiveInfinity));
            palette.WarmLayout();
            await palette.PrimePresentationAsync();
            report.Add($"METRIC palette-prepare-ms={prepare.Elapsed.TotalMilliseconds:0.0}");
            try
            {
                var samples = new List<double>();
                for (var i = 0; i < 8; i++)
                {
                    palette.PrepareForShow(); var watch = Stopwatch.StartNew(); palette.Show(); await Idle(); palette.UpdateLayout(); samples.Add(watch.Elapsed.TotalMilliseconds); palette.Hide();
                }
                report.Add($"METRIC palette-first-ms={samples[0]:0.0}, palette-reopen-p95-ms={samples.Skip(1).Max():0.0}");
                Check(samples[0] < 300 && samples.Skip(1).Max() < 150, "Reusable palette meets first-open and subsequent-open latency targets");
                paletteVm.Reset(); var chatIndex = paletteVm.Suggestions.ToList().FindIndex(x => x.Command?.Id == PaletteCommand.Chat); paletteVm.SelectedIndex = chatIndex;
                await paletteVm.ExecuteAsync(); Check(host.OpenedChat, "Empty-query Enter executes highlighted suggestion");
                paletteVm.Query = "pause"; paletteVm.SelectedIndex = paletteVm.Suggestions.ToList().FindIndex(x => x.Command?.Id == PaletteCommand.PauseTimer);
                Check(PaletteSelection.Resolve(paletteVm.Query, paletteVm.SelectedSuggestion?.Command)?.Command.Id == PaletteCommand.PauseTimer, "Palette selection overrides a different raw-query command");
                paletteVm.Query = "volume"; await paletteVm.ToggleFavoriteAsync();
                var loaded = await persistence.LoadAsync();
                Check(loaded.PaletteFavorites.Contains("Volume") && loaded.PaletteRecents.Contains("Chat"), "Favorite and recent identifiers survive settings reload");
                Check(!File.ReadAllText(persistence.SettingsPath).Contains("ordinary follow up"), "Palette persistence does not retain questions or command arguments");
                paletteVm.Query = "compact date"; Check(paletteVm.Suggestions.Any(x => x.Argument == "ShowCompactDate"), "Settings names and descriptions appear in palette search");
                palette.Show(); await Idle(); await CaptureSutraAsync(palette, output, "command-hub"); palette.Hide();
                paletteVm.Query = "12 in to ft"; Check(paletteVm.SelectedSuggestion?.CalculationValue == "1 ft", "Existing unit conversion remains available");
                await VerifyCommandPanelsAsync(paletteVm, palette, paletteAudio, timers, Check, output);
            }
            finally { palette.Close(); }
            using var codex = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
            var editorVm = new SettingsViewModel(settings, persistence, new StartupService(log), vm.ApplySettings, () => { }, () => { }, new FakeSecrets(), registry, new CodexAccountCoordinator(codex.Client, log));
            var editor = new SettingsWindow(editorVm, vm, window) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false, Title = "Settings verification " + Guid.NewGuid().ToString("N") };
            try
            {
                editor.Show(); editor.OpenSearch("ShowCompactDate"); await Idle(); Check(editorVm.SelectedSectionKey == "content", "Settings search opens the correct section");
                editor.OpenSearch("WakeListeningEnabled"); await Idle(); Check(editorVm.SelectedSectionKey == "q", "Wake settings can be located directly from the command hub");
                var wakeSwitch = VisualDescendants(editor).OfType<System.Windows.Controls.CheckBox>().Single(x =>
                    System.Windows.Data.BindingOperations.GetBindingExpression(x, System.Windows.Controls.CheckBox.IsCheckedProperty)?.ParentBinding.Path?.Path == "WakeListeningEnabled");
                wakeSwitch.IsChecked = true;
                await WaitForSutraAsync(() => System.Text.Json.JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(persistence.SettingsPath))?.WakeListeningEnabled == true);
                vm.ClearQ(); editorVm.RefreshRuntimePreferences(); await Idle();
                Check(editor.IsVisible && settings.WakeListeningEnabled && wakeSwitch.IsChecked == true,
                    "Wake switch persists immediately while Settings stays open and remains enabled after chat closes");
                wakeSwitch.IsChecked = false;
                await WaitForSutraAsync(() => System.Text.Json.JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(persistence.SettingsPath))?.WakeListeningEnabled == false);
                Check(!settings.WakeListeningEnabled, "Explicit wake opt-out persists immediately without closing Settings");
            }
            finally { editor.Close(); }
            Check(window.IsLoaded, "Closing the Settings fixture leaves the island window available");
            await VerifyNotificationListenerAsync(log, Check);
            settings.AnimationIntensity = AnimationIntensity.Normal; vm.ApplySettings();
            await VerifyNotificationMotionAsync(settings, vm, window, Check, output);
            await VerifyNotificationClicksAsync(settings, vm, window, Check);
            bindingLog.Flush();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog); bindingLog.Close(); bindingClosed = true;
            Check(!File.ReadAllText(Path.Combine(output, "sutra-bindings.log")).Contains("Error:"), "Native surfaces have no WPF binding errors");
            await history.FlushAsync();
            File.WriteAllLines(Path.Combine(output, "sutra-checks.txt"), report);
        }
        finally { closingFixture = true; window.Close(); if (!bindingClosed) { bindingLog.Flush(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog); bindingLog.Dispose(); } }
    }
    private static async Task WaitForSutraAsync(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition())
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(4)) throw new TimeoutException("The desktop verification did not reach the expected state within four seconds.");
            await Task.Delay(20);
        }
    }
    private static async Task VerifyWelcomeAsync(AppSettings settings, IslandViewModel vm, IslandWindow island,
        SettingsViewModel editor, Action<bool, string> check, string output)
    {
        var originalVoice = settings.VoiceName;
        var guide = new WelcomeWindow(settings, vm, island, null, editor) { ShowInTaskbar = false };
        async Task Idle() => await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        void Click(string name)
        {
            var button = (System.Windows.Controls.Button)guide.FindName(name);
            check(button.IsVisible && button.IsEnabled, $"{name} is available in setup");
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        async Task Step(int number)
        {
            await Idle();
            var progress = (TextBlock)guide.FindName("ProgressLabel");
            check(progress.IsVisible && progress.Text == $"Step {number} of 6", $"Setup identifies step {number} of 6");
            check(!guide.Completed && !settings.WakeListeningEnabled && settings.WakeVoiceProfile is null
                && settings.VoiceName == originalVoice, $"Step {number} leaves saved voice and wake preferences unchanged");
        }
        guide.Show();
        try
        {
            await Step(1); await CaptureSutraAsync(guide, output, "welcome-intro");
            Click("NextButton"); await Step(2);
            var gallery = guide.GalleryPicker;
            var presets = gallery.Choices.Children.OfType<System.Windows.Controls.RadioButton>().ToArray();
            check(gallery.IsVisible && presets.Length == 4 && presets.All(p => p.IsVisible && p.ActualWidth > 0),
                "Setup presents all four size options");
            var originalPreset = editor.ActiveIslandPreset;
            gallery.Select("Roomy");
            await Idle();
            check(gallery.SelectedTile() is { ActualWidth: 260, ActualHeight: 70 } && editor.ActiveIslandPreset == originalPreset,
                "The landing tile matches Roomy without applying a preset on focus");
            gallery.Populate(editor, vm, false);
            await Idle();
            var expanded = vm.IsExpanded;
            Click("ToggleIslandButton"); await Idle();
            check(vm.IsExpanded != expanded, "Guide controls the real island expansion");
            await CaptureSutraAsync(guide, output, "welcome-live-island");
            var fit = new DesktopPreviewWindow(editor,vm,false,island){Owner=guide,ShowActivated=false};
            fit.UseSetup(editor,gallery);
            fit.Show();
            await Task.Delay(450);
            await CaptureSutraAsync(fit,output,"welcome-fit");
            fit.Close();
            Click("NextButton"); await Step(3);
            check(((System.Windows.Controls.TextBox)guide.FindName("PracticeText")).IsEnabled, "Dictation practice field is available");
            await CaptureSutraAsync(guide, output, "welcome-flow");
            Click("NextButton"); await Step(4);
            var combo = (System.Windows.Controls.ComboBox)guide.FindName("VoiceChoice");
            check(combo.Items.Count >= 2 && combo.SelectedItem is string, "Voice choices and default are available");
            await CaptureSutraAsync(guide, output, "welcome-voice");
            combo.IsDropDownOpen = true; await Idle(); await Task.Delay(100); await Idle();
            var popup = (System.Windows.Controls.Primitives.Popup)combo.Template.FindName("PART_Popup", combo);
            check(popup.IsOpen && popup.Child is FrameworkElement, "Voice dropdown opens with its themed popup");
            var child = (FrameworkElement)popup.Child;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(child.ActualWidth), (int)Math.Ceiling(child.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(child); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(output, "welcome-voice-dropdown.png"))) encoder.Save(file);
            combo.IsDropDownOpen = false;
            combo.SelectedIndex = 1;
            var wake = (System.Windows.Controls.CheckBox)guide.FindName("WakeChoice");
            check(wake.IsVisible && wake.IsChecked == false, "Wake listening starts unchecked on the voice step");
            Click("NextButton"); await Step(5);
            var panel = (WelcomeTrainingView)guide.FindName("TrainingPanel");
            var next = (System.Windows.Controls.Button)guide.FindName("NextButton");
            var start = (System.Windows.Controls.Button)guide.FindName("StartTrainingButton");
            var samples = (FrameworkElement)guide.FindName("SampleDetailsButton");
            check(panel.IsVisible && !panel.WakeRequested && !panel.ShowSamples && !samples.IsVisible
                && start.IsVisible && start.IsEnabled && next.Content?.ToString()?.StartsWith("Skip for now", StringComparison.Ordinal) == true,
                "Optional training offers Start and Skip without opening sample details");
            check(editor.WakeTrainingStage == WakeTrainingStage.Idle && !editor.IsWakeTraining && !editor.WakeTrainingListening,
                "Opening training leaves the microphone idle");
            await CaptureSutraAsync(guide, output, "welcome-training");

            // Exercise the sample drawer with generated meter traces. Never start capture.
            const BindingFlags fields=BindingFlags.NonPublic|BindingFlags.Instance;
            var active=typeof(SettingsViewModel).GetField("_wakeTrainingCancellation",fields)!;
            var trainingProgress=typeof(SettingsViewModel).GetField("_wakeTrainingProgress",fields)!;
            var refresh=typeof(SettingsViewModel).GetMethod("RefreshWakeTraining",fields)!;
            using (var enrollment=new CancellationTokenSource())
            {
                active.SetValue(editor,enrollment);
                trainingProgress.SetValue(editor,new WakeTrainingProgress(WakeTrainingStage.Listening,2,"Say Hey Sutra")
                {
                    SelectedTraces=Enumerable.Range(1,2).Select(t=>Enumerable.Range(0,24)
                        .Select(i=>(float)Math.Abs(.7*Math.Sin((i+t)*.32))).ToArray()).ToArray()
                });
                refresh.Invoke(editor,null);
                panel.ShowSamples=true;
                await Task.Delay(450);
                await CaptureSutraAsync(guide,output,"welcome-samples");
                panel.ShowSamples=false;
                active.SetValue(editor,null);
                trainingProgress.SetValue(editor,null);
                refresh.Invoke(editor,null);
            }

            // Simulate reopening with an existing on-device profile, without opening a microphone.
            using (var training = new WakeTrainingSession())
            {
                var example = Enumerable.Range(0, 192).Select(i => Math.Sin(i * .21)).ToArray();
                for (int i = 0; i < WakeDetectionPolicy.RequiredSamples; ++i) training.Add(example, 1);
                check(training.TryCreateProfile(out var profile), "A synthetic setup profile is available");
                settings.WakeVoiceProfile = profile;
                editor.RefreshRuntimePreferences(); await Idle();
                var optIn = (System.Windows.Controls.CheckBox)panel.FindName("WakeSwitch");
                check(editor.WakeTrainingComplete && !panel.ShowSamples && optIn.IsVisible && !panel.WakeRequested
                    && !settings.WakeListeningEnabled && start.Content?.ToString() == "Train again",
                    "Existing profile shows retraining and separate wake consent");
                optIn.IsChecked = true;
                check(panel.WakeRequested && !settings.WakeListeningEnabled,
                    "The setup switch does not apply its pending choice immediately");
                optIn.IsChecked = false;
                await CaptureSutraAsync(guide, output, "welcome-trained");
                settings.WakeVoiceProfile = null;
                editor.RefreshRuntimePreferences(); await Idle();
            }
            Click("NextButton"); await Step(6);
            check(!panel.IsVisible && editor.WakeTrainingStage == WakeTrainingStage.Idle
                && next.Content?.ToString()?.StartsWith("Finish", StringComparison.Ordinal) == true,
                "Skipping training reaches Ready without starting enrollment");
            await CaptureSutraAsync(guide, output, "welcome-ready");
            Click("BackButton"); await Step(5);
            check(panel.IsVisible && editor.WakeTrainingStage == WakeTrainingStage.Idle,
                "Returning from Ready waits for an explicit training request");
            Click("BackButton"); await Step(4);
            check(!panel.IsVisible && combo.SelectedIndex == 1 && wake.IsChecked == false,
                "Going back restores the pending voice choice without changing wake consent");
            wake.IsChecked = true;
            Click("NextButton"); await Step(5);
            check(panel.WakeRequested && editor.WakeTrainingStage == WakeTrainingStage.Idle,
                "Requesting wake listening does not start training");

            // FakeSpeech reaches the unavailable-provider branch before any microphone call.
            Click("StartTrainingButton"); await Idle();
            check(editor.WakeTrainingStage == WakeTrainingStage.Failed && !editor.IsWakeTraining
                && !editor.WakeTrainingListening && editor.WakeTrainingAcceptedCount == 0 && !settings.WakeListeningEnabled,
                "Start handles unavailable speech input without recording or enabling wake listening");
            Click("NextButton"); await Step(6);
            Click("NextButton");
            check(guide.Completed && settings.VoiceName == LocalSpeechOutput.Voices[1]
                && settings.WakeListeningEnabled && settings.WakeVoiceProfile is null,
                "Finish applies the chosen local voice and explicit wake preference without a training profile");
        }
        finally { if (guide.IsVisible) guide.Close(); }
    }

    private static async Task VerifyWakeLifetimeAsync(AppSettings settings, IslandViewModel vm, Action<bool, string> check)
    {
        var previousAutoClose = settings.QAutoCloseAfterResponse;
        var previousDelay = settings.QAutoCloseDelaySeconds;
        var platform = new SutraVoiceLifetimeFixture();
        using var voice = new AssistantVoiceController(platform, platform, platform, vm.SubmitVoiceTurnAsync, vm.CancelQ);
        vm.AttachVoice(voice);
        try
        {
            settings.WakeListeningEnabled = true;
            settings.QAutoCloseAfterResponse = true;
            settings.QAutoCloseDelaySeconds = 1;
            await vm.ConfigureVoiceAsync();
            platform.TriggerWake();
            await WaitForSutraAsync(() => platform.DictationCount == 1 && vm.QState == QRunState.Complete && voice.Snapshot.State == AssistantVoiceState.WakeListening);
            await WaitForSutraAsync(() => !vm.IsQActive);
            check(settings.WakeListeningEnabled && platform.WakeActive && voice.Snapshot.State == AssistantVoiceState.WakeListening,
                "Auto-closing a completed voice chat keeps wake listening enabled");
            platform.TriggerWake();
            await WaitForSutraAsync(() => platform.DictationCount == 2 && vm.QState == QRunState.Complete && voice.Snapshot.State == AssistantVoiceState.WakeListening);
            check(vm.IsQActive, "Hey Sutra opens another voice turn after the prior chat auto-closes");
            vm.ClearQ();
            check(platform.WakeActive && voice.Snapshot.State == AssistantVoiceState.WakeListening,
                "Manually closing chat also preserves idle wake listening");
            settings.WakeListeningEnabled = false;
            await vm.ConfigureVoiceAsync();
            platform.TriggerWake(); await Task.Delay(50);
            check(!platform.WakeActive && voice.Snapshot.State == AssistantVoiceState.Off && platform.DictationCount == 2,
                "Explicitly disabling wake releases the microphone and prevents another turn");
        }
        finally
        {
            settings.WakeListeningEnabled = false;
            await vm.ConfigureVoiceAsync();
            settings.QAutoCloseAfterResponse = previousAutoClose;
            settings.QAutoCloseDelaySeconds = previousDelay;
            vm.ClearQ();
        }
    }
    private sealed class SutraVoiceLifetimeFixture : IWakeWordInput, IQSpeechInputService, ISpeechOutput
    {
        public event Action? WakeDetected;
        public bool IsAvailable => true;
        public bool WakeActive { get; private set; }
        private int _dictationCount;
        public int DictationCount => Volatile.Read(ref _dictationCount);
        public void TriggerWake() => WakeDetected?.Invoke();
        public Task StartWakeAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); WakeActive = true; return Task.CompletedTask; }
        public Task StopWakeAsync() { WakeActive = false; return Task.CompletedTask; }
        public Task<string?> DictateAsync(CancellationToken token)
        { token.ThrowIfCancellationRequested(); Interlocked.Increment(ref _dictationCount); return Task.FromResult<string?>("Voice fixture question"); }
        public Task SpeakAsync(string text, string voice, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.CompletedTask; }
        public void StopSpeaking() { }
    }
    private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject parent)
    { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var item in VisualDescendants(child)) yield return item; } }
    private static Task CaptureSutraAsync(Window window, string output, string name)
    {
        window.UpdateLayout(); var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render((Visual)window.Content); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file); return Task.CompletedTask;
    }
    private sealed class CountingScreen : IQScreenContextService
    {
        public int Captures { get; private set; }
        public Task<QScreenContext?> CaptureAsync(nint window, DynamicIsland.Q.Core.QCaptureMode mode, CancellationToken token)
        { Captures++; return Task.FromResult<QScreenContext?>(new("Fixture", "test", 20, 20, "fixture OCR", null, DateTimeOffset.Now)); }
    }
    private sealed class SutraPaletteHost(IslandViewModel vm, IslandWindow window) : ICommandPaletteHost
    {
        public string LastPanel = "", LastSetting = "";
        public bool OpenedChat { get; private set; }
        public bool OpenedScreenshot { get; private set; }
        public Uri? LastBrowserDestination { get; private set; }
        public void OpenDefaultBrowser(Uri destination) => LastBrowserDestination = destination;
        public void ShowScreenshotTool() => OpenedScreenshot=true;
        public void ShowSettings() { }
        public void ShowTimerPanel() { }
        public void ShowAlarmPanel() { }
        public void ShowStopwatchPanel() { }
        public void OpenQ(string? question, QMode mode, bool compare) { }
        public void OpenChat(string? question, bool useScreen = false) { OpenedChat = true; }
        public void ShowSettingsSearch(string query) { LastSetting = query; }
        public Task OpenCommandPanelAsync(string command) { LastPanel = command; return Task.CompletedTask; }
        public void RecenterIsland() { }
        public Task OpenClipboardAsync() => Task.CompletedTask;
        public void ShowNotificationHistory() => window.ShowHistory();
        public Task SetNotificationsAsync(bool enabled) { vm.Settings.ShowNotifications = enabled; return Task.CompletedTask; }
    }
}
