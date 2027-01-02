using System.Reflection;
using ThemeMode = DynamicIsland.Windows.Models.ThemeMode;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Border = System.Windows.Controls.Border;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyGraphiteAsync(IslandViewModel vm, TimerAlarmViewModel timerVm, IslandWindow window,
        SettingsService persistence, LoggingService log, DynamicIsland.Q.Core.IQProviderRegistry registry,
        Action<bool,string> check, string output)
    {
        async Task Layout() { await Task.Delay(160); await System.Windows.Application.Current.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle); }
        void Capture(FrameworkElement element, string name)
        {
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var drawing = new DrawingVisual(); using (var context = drawing.RenderOpen()) context.DrawRectangle(new VisualBrush(element) { Stretch=Stretch.Fill }, null, new Rect(0,0,element.ActualWidth,element.ActualHeight)); bitmap.Render(drawing); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        vm.Settings.Theme = ThemeMode.OLED; vm.Settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.Settings.ShowConnectivity = true; vm.Settings.ShowSystemMonitor = true; vm.Settings.ShowClock = true; vm.Settings.ShowDate = true;
        vm.Settings.QuotePlacement = QuotePlacement.Off; vm.Settings.IslandSize = IslandSize.Normal; vm.Settings.IslandWidth = 188; vm.Settings.IslandHeight = 38;
        vm.Settings.ShowWorldClocks = true;
        vm.Settings.WorldClockZones = "Eastern Standard Time";
        typeof(IslandViewModel).GetMethod("OnAudioChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm,
            [null, new AudioState { Availability = AudioAvailability.Available, MasterVolumePercent = 80, OutputDeviceName = "Speakers (Realtek Audio)" }]);
        vm.ApplySettings(); vm.ClearQ(); vm.IsExpanded = true; vm.KeepExpanded = true;
        typeof(IslandViewModel).GetMethod("OnMediaChanged", BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,
            [null, new MediaInfo { Title="Watch The Accountant 2 | Prime Video", SourceAppName="Microsoft Edge", CanPlayPause=true, CanSeek=true, Duration=TimeSpan.FromMinutes(3), Position=TimeSpan.FromMinutes(1), PlaybackState=MediaPlaybackState.Paused }]);
        window.Show(); window.ApplySettings(); await Layout();
        check(vm.CpuText == "—" && vm.RamText == "—" && vm.NetText == "—",
            "System readings start as unavailable until a sample arrives");
        var systemMonitor = (SystemMonitorService)typeof(IslandViewModel).GetField("_systemMonitorService", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!;
        var changes = 0;
        void CountChange(object? sender, SystemStats stats) => changes++;
        systemMonitor.Changed += CountChange;
        var repeatedSample = new SystemStats(10, 40, "0 B/s", 0);
        systemMonitor.PublishSample(repeatedSample);
        systemMonitor.PublishSample(repeatedSample);
        systemMonitor.Changed -= CountChange;
        check(changes == 1 && vm.Performance.Count == 2,
            "Repeated identical system readings remain in history without duplicate change notifications");
        typeof(IslandViewModel).GetMethod("OnSysStatsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, [null, SystemStats.Empty]);
        vm.Performance.Clear();
        var shellForTooltip=(FrameworkElement)window.FindName("GlassShell");
        var compactForTooltip=(FrameworkElement)window.FindName("CompactContent");
        check(shellForTooltip.ToolTip is null && compactForTooltip.ToolTip is string && vm.DateToolTip is not null,
            "Date tooltip stays on the compact island instead of covering the expanded dashboard");
        var deck = (FrameworkElement)window.FindName("GraphiteDeck");
        var viewport = (System.Windows.Controls.ScrollViewer)window.FindName("ExpandedViewport");
        // The volume controls now share the system column. Test their bounds instead of
        // requiring the height of the old standalone footer.
        bool FitsViewport(FrameworkElement control)
        {
            var origin = control.TranslatePoint(new System.Windows.Point(), viewport);
            return control.IsVisible && control.ActualWidth > 0 && control.ActualHeight > 0
                && origin.X >= -1 && origin.Y >= -1
                && origin.X + control.ActualWidth <= viewport.ViewportWidth + 1
                && origin.Y + control.ActualHeight <= viewport.ViewportHeight + 1;
        }
        check(FitsViewport(deck) && deck.ActualWidth >= Math.Min(800, viewport.ViewportWidth - 2)
            && FitsViewport(window.GraphiteDeck.MasterTrack) && FitsViewport(window.GraphiteDeck.MediaPane)
            && viewport.ScrollableWidth < 1 && viewport.ScrollableHeight < 1,
            "Graphite fills its available width without hiding controls offscreen");
        check(vm.InlineWorldClock && !window.LiveWidgetsStrip.IsVisible && window.GraphiteDeck.GraphiteVolumeTile.IsVisible,
            "One clock shares the system column without an extra row");
        var nowField = typeof(IslandViewModel).GetField("_now", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var originalNow = (DateTimeOffset)nowField.GetValue(vm)!;
        var clockSampleNow = new DateTimeOffset(2026, 3, 8, 6, 30, 0, TimeSpan.Zero);
        nowField.SetValue(vm, clockSampleNow);
        var comparisonInstant = clockSampleNow.AddMinutes(120);
        check(vm.ComparisonLocalDate(120) == TimeZoneInfo.ConvertTime(comparisonInstant, TimeZoneInfo.Local).Date &&
            vm.Cities(120).First().Time == TimeZoneInfo.ConvertTime(comparisonInstant, TimeZoneInfo.Local),
            "World-clock comparison uses the same shifted instant across dates and daylight saving transitions");
        nowField.SetValue(vm, originalNow);
        var clockButton = (System.Windows.Controls.Button)((GraphiteIslandView)deck).FindName("WorldClockButton");
        var liveClock = vm.ClockTimeText;
        clockButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Layout();
        var clockDeck = (GraphiteIslandView)deck;
        var citySlider = (System.Windows.Controls.Slider)typeof(GraphiteIslandView).GetField("_citySlider", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(clockDeck)!;
        citySlider.Value = 60;
        await Layout();
        check(clockDeck.HasDrawer && clockButton.IsVisible && vm.ClockTimeText == liveClock && FitsViewport(clockDeck),
            "World-clock comparison keeps the live dashboard visible while its projected times change");
        Capture((FrameworkElement)window.FindName("GlassShell"), "world-clock-context");
        clockDeck.CloseDrawer();
        await Layout();
        Capture((FrameworkElement)window.FindName("GlassShell"), "graphite-island");
        var mediaDeck=(GraphiteIslandView)deck;
        var seekContextField = typeof(GraphiteIslandView).GetField("_seekStartContext", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var fineSeek = (FrameworkElement)mediaDeck.FindName("FineSeek");
        var details = (FrameworkElement)mediaDeck.FindName("TrackDetails");
        var initialMedia = vm.Media;
        seekContextField.SetValue(mediaDeck, new SeekContext(new object(), "old track", TimeSpan.Zero, TimeSpan.FromMinutes(3), true));
        fineSeek.Visibility = Visibility.Visible;
        details.Opacity = 0;
        typeof(IslandViewModel).GetMethod("OnMediaChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, [null, initialMedia with { Title = "A different track" }]);
        check(seekContextField.GetValue(mediaDeck) is null && fineSeek.Visibility == Visibility.Collapsed && details.Opacity == 1,
            "Changing media while scrubbing clears the old seek preview");
        typeof(IslandViewModel).GetMethod("OnMediaChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, [null, initialMedia]);
        var oldLaunchEnabled = vm.Settings.ShowQuickLaunch;
        var oldLaunchItems = vm.Settings.QuickLaunchItems;
        vm.Settings.ShowQuickLaunch = true;
        vm.Settings.QuickLaunchItems = "Fixture|C:\\Sutra-fixture-missing.exe";
        vm.ApplySettings();
        var launchStrip = (System.Windows.Controls.ScrollViewer)mediaDeck.FindName("LaunchStrip");
        var launchButtons = (System.Windows.Controls.StackPanel)mediaDeck.FindName("LaunchButtons");
        var launchToggle = (System.Windows.Controls.Button)mediaDeck.FindName("QuickLaunchToggle");
        check(launchToggle.IsVisible && !launchStrip.IsVisible, "Quick launch stays tucked away until requested");
        launchToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await WaitForSutraAsync(() => launchButtons.Children.Count == 1);
        check(launchStrip.IsVisible && launchButtons.Children[0] is System.Windows.Controls.Button launch &&
            System.Windows.Automation.AutomationProperties.GetName(launch) == "Open Fixture",
            "Configured quick launch is visible and keyboard accessible while media is active");
        var oldShowMeeting = vm.Settings.ShowNextMeeting;
        vm.Settings.ShowNextMeeting = true;
        var meetingChange = typeof(IslandViewModel).GetMethod("OnMeetingChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        meetingChange.Invoke(vm, [null, new MeetingInfo("Fixture meeting", DateTimeOffset.Now.AddMinutes(5), "javascript:alert(1)")]);
        await Layout();
        var meetingHeader = (FrameworkElement)mediaDeck.FindName("HeaderMeeting");
        var join = (System.Windows.Controls.Button)mediaDeck.FindName("HeaderJoin");
        check(meetingHeader.IsVisible && !launchStrip.IsVisible && !join.IsVisible,
            "Upcoming meeting takes header priority and hides unsupported links");
        meetingChange.Invoke(vm, [null, new MeetingInfo("Fixture meeting", DateTimeOffset.Now.AddMinutes(5), "https://example.com/meeting")]);
        await Layout();
        check(join.IsVisible && vm.HasMeetingJoin, "Upcoming meeting exposes a valid web join link");
        meetingChange.Invoke(vm, [null, null]);
        await WaitForSutraAsync(() => launchStrip.IsVisible);
        launchToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        check(!launchStrip.IsVisible && System.Windows.Automation.AutomationProperties.GetName(launchToggle) == "Show quick launch",
            "Quick launch returns after a meeting and can be tucked away again");
        vm.Settings.ShowNextMeeting = oldShowMeeting;
        vm.Settings.ShowQuickLaunch = oldLaunchEnabled;
        vm.Settings.QuickLaunchItems = oldLaunchItems;
        vm.ApplySettings();
        var originalPerformance = vm.Performance.ToArray();
        vm.Performance.Clear();
        var sampleNow = Environment.TickCount64;
        vm.Performance.Enqueue((sampleNow - 30000, new SystemStats(12, 34, "12 KB/s", 12288)));
        vm.Performance.Enqueue((sampleNow - 15000, SystemStats.Empty));
        vm.Performance.Enqueue((sampleNow - 1000, new SystemStats(56, 78, "45 KB/s", 46080)));
        mediaDeck.Open("Performance");
        await Layout();
        mediaDeck.InspectPerformance(.5);
        var historyStrip = (System.Windows.Controls.StackPanel)mediaDeck.FindName("Strip");
        var historyText = VisualDescendants(historyStrip).OfType<System.Windows.Controls.TextBlock>().Select(t => t.Text).ToArray();
        check(historyText.Contains("CPU  12%") && historyText.Contains("Memory  34%") && historyText.Contains("Network  12 KB/s") &&
              VisualDescendants(historyStrip).OfType<System.Windows.Shapes.Line>().Count(line => line.IsVisible) == 3,
            "One inspected time updates all three system graphs and their values");
        mediaDeck.InspectPerformance(.75);
        historyText = VisualDescendants(historyStrip).OfType<System.Windows.Controls.TextBlock>().Select(t => t.Text).ToArray();
        check(historyText.Contains("CPU  —") && historyText.Contains("Memory  —") && historyText.Contains("Network  —") &&
              VisualDescendants(historyStrip).OfType<System.Windows.Shapes.Ellipse>().All(point => !point.IsVisible),
            "Missing system samples show unavailable rather than false zero readings or graph points");
        Capture(shellForTooltip, "performance-linked-history");
        mediaDeck.CloseDrawer();
        vm.Performance.Clear();
        foreach (var sample in originalPerformance) vm.Performance.Enqueue(sample);
        var weatherService = (WeatherService)typeof(IslandViewModel)
            .GetField("_weatherService", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!;
        var lastReadingProperty = typeof(WeatherService).GetProperty("LastReading", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var savedReading = lastReadingProperty.GetValue(weatherService);
        var weatherField = typeof(IslandViewModel).GetField("_weather", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var savedWeather = (WeatherInfo?)weatherField.GetValue(vm);
        var savedLocation = vm.Settings.WeatherLocation;
        vm.Settings.WeatherLocation = "Fixture city";
        lastReadingProperty.SetValue(weatherService, DateTimeOffset.Now.AddHours(-4));
        typeof(IslandViewModel).GetMethod("OnWeatherChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, [null, new WeatherInfo("21°", "", "Clear", "Fixture city")]);
        check(vm.WeatherStatusText.StartsWith("Updated 4h ago") && vm.WeatherSummaryText.Contains(vm.WeatherStatusText),
            "Old weather readings show their age in the dashboard summary");
        lastReadingProperty.SetValue(weatherService, savedReading);
        vm.Settings.WeatherLocation = savedLocation;
        typeof(IslandViewModel).GetMethod("OnWeatherChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, [null, savedWeather]);
        var savedBattery = vm.Battery;
        var savedBatterySetting = vm.Settings.ShowBattery;
        vm.Settings.ShowBattery = true;
        var batteryChanged = typeof(IslandViewModel).GetMethod("OnBatteryChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        batteryChanged.Invoke(vm, [null, BatteryService.DecodeStatus(true, 1, 0, 80, -1)]);
        mediaDeck.Open("Battery");
        await Layout();
        var batteryStrip = (System.Windows.Controls.StackPanel)mediaDeck.FindName("Strip");
        check(VisualDescendants(batteryStrip).OfType<System.Windows.Controls.TextBlock>().Any(t => t.Text == "On external power") &&
              !VisualDescendants(batteryStrip).OfType<System.Windows.Controls.TextBlock>().Any(t => t.Text == "Charging"),
            "Battery details do not claim charging merely because external power is connected");
        mediaDeck.CloseDrawer();
        batteryChanged.Invoke(vm, [null, BatteryService.DecodeStatus(true, 1, 8, 80, -1)]);
        mediaDeck.Open("Battery");
        await Layout();
        check(VisualDescendants(batteryStrip).OfType<System.Windows.Controls.TextBlock>().Any(t => t.Text == "Charging"),
            "Battery details show charging when Windows reports the charging flag");
        mediaDeck.CloseDrawer();
        vm.Settings.ShowBattery = savedBatterySetting;
        batteryChanged.Invoke(vm, [null, savedBattery]);
        var oldCountdownEnabled = vm.Settings.ShowCountdown;
        var oldCountdownDate = vm.Settings.CountdownDate;
        var oldCountdownLabel = vm.Settings.CountdownLabel;
        var oldCountdownArtwork = vm.Settings.CountdownArtworkPath;
        vm.Settings.ShowCountdown = true;
        vm.Settings.CountdownDate = DateTime.Today.AddDays(20).ToString("yyyy-MM-dd");
        vm.Settings.CountdownLabel = "Fixture event";
        var countdownArtwork = System.IO.Path.Combine(output, "countdown-fixture.png");
        using (var artStream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/settings-preview-backdrop.png"))!.Stream)
        using (var destination = File.Create(countdownArtwork)) artStream.CopyTo(destination);
        vm.Settings.CountdownArtworkPath = countdownArtwork;
        vm.ApplySettings();
        mediaDeck.Open("Countdown");
        await Layout();
        var dates = (System.Windows.Controls.StackPanel)mediaDeck.FindName("Strip");
        await WaitForSutraAsync(() => dates.Children.OfType<Border>().Any(b =>
            System.Windows.Automation.AutomationProperties.GetName(b) == "Countdown artwork" && b.Background is ImageBrush));
        check(mediaDeck.HasDrawer && dates.Children.Count >= 9,
            "Countdown opens a dated strip including a distant event date");
        check(dates.Children.OfType<Border>().Any(b => b.Background is ImageBrush { Stretch: Stretch.Uniform }),
            "Countdown displays the selected local artwork without cropping");
        var dayCells = dates.Children.OfType<System.Windows.Controls.StackPanel>()
            .Where(cell => System.Windows.Automation.AutomationProperties.GetName(cell)?.Contains("countdown date") == true ||
                           cell.ToolTip is string && cell.Width == 54).ToArray();
        check(dayCells.Length == 7 && dayCells.All(cell => cell.Children.OfType<System.Windows.Controls.TextBlock>()
                .LastOrDefault() is { } day && int.TryParse(day.Text, out var number) && number is >= 1 and <= 31),
            "Countdown day labels fit their cells while full dates remain available as tooltips");
        Capture(shellForTooltip, "countdown-artwork");
        mediaDeck.CloseDrawer();
        vm.Settings.CountdownDate = DateTime.Today.ToString("yyyy-MM-dd");
        vm.Settings.CountdownArtworkPath = "";
        vm.ApplySettings();
        mediaDeck.Open("Countdown");
        await Layout();
        check(VisualDescendants(dates).OfType<System.Windows.Controls.TextBlock>().Any(t => t.Text == "✦ Today"),
            "A countdown reaching today shows a celebration");
        mediaDeck.CloseDrawer();
        vm.Settings.ShowCountdown = oldCountdownEnabled;
        vm.Settings.CountdownDate = oldCountdownDate;
        vm.Settings.CountdownLabel = oldCountdownLabel;
        vm.Settings.CountdownArtworkPath = oldCountdownArtwork;
        vm.ApplySettings();
        var oldShowStocks = vm.Settings.ShowStocks;
        vm.Settings.ShowStocks = true;
        var changeStocks = typeof(IslandViewModel).GetMethod("OnStocksChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        changeStocks.Invoke(vm, [null, new StockQuote[] {
            new("AAA", 100, 1, [98d, 99d, 100d]),
            new("BBB", 50, -2, [52d, 51d, 50d]) }]);
        vm.ApplySettings();
        mediaDeck.OpenStock("BBB");
        await Layout();
        var stocksStrip = (System.Windows.Controls.StackPanel)mediaDeck.FindName("Strip");
        var selectedDetail = (System.Windows.Controls.StackPanel)stocksStrip.Children[1];
        check(mediaDeck.HasDrawer && ((System.Windows.Controls.TextBlock)selectedDetail.Children[0]).Text.StartsWith("BBB") &&
            VisualDescendants(selectedDetail).OfType<System.Windows.Shapes.Polyline>().Any(),
            "Stock inspection shows the selected symbol and real history");
        changeStocks.Invoke(vm, [null, new StockQuote[] {
            new("AAA", 101, 1, [99d, 100d, 101d]),
            new("BBB", 51, -1, [50d, 50d, 51d]) }]);
        if (stocksStrip.IsMouseOver)
            stocksStrip.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount)
                { RoutedEvent = UIElement.MouseLeaveEvent });
        await Layout();
        selectedDetail = (System.Windows.Controls.StackPanel)stocksStrip.Children[1];
        check(((System.Windows.Controls.TextBlock)selectedDetail.Children[0]).Text.Contains("51") &&
            ((System.Windows.Controls.TextBlock)selectedDetail.Children[0]).Text.StartsWith("BBB"),
            "Stock inspection refreshes values while retaining the selected symbol");
        mediaDeck.OpenStock("AAA");
        selectedDetail = (System.Windows.Controls.StackPanel)stocksStrip.Children[1];
        check(((System.Windows.Controls.TextBlock)selectedDetail.Children[0]).Text.StartsWith("AAA") &&
            vm.Stocks[0].Symbol == "AAA", "Stock inspection changes detail without reordering the watchlist");
        mediaDeck.CloseDrawer();
        vm.Settings.ShowStocks = oldShowStocks;
        changeStocks.Invoke(vm, [null, Array.Empty<StockQuote>()]);
        vm.ApplySettings();
        check(mediaDeck.MediaArtwork.IsVisible && VisualDescendants(mediaDeck.MediaArtwork).OfType<System.Windows.Controls.Image>()
            .Any(image => image.IsVisible && System.Windows.Automation.AutomationProperties.GetName(image) == "Sutra Island artwork fallback"),
            "A missing cover displays the Sutra logo");
        var track = vm.Media;
        check(vm.Settings.AlbumBackdrop && !window.MediaBackdrop.IsVisible, "Default album blur requires artwork");
        vm.Settings.AlbumBackdrop = true;
        vm.ApplySettings();
        using (var artwork = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/settings-preview-backdrop.png"))!.Stream)
        using (var bytes = new MemoryStream())
        {
            artwork.CopyTo(bytes);
            typeof(IslandViewModel).GetMethod("OnMediaChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm,
                [null, track with { Title = "Slow Tide", Artist = "Nova Lane", SourceAppName = "Spotify", CanNext = true, CanPrevious = true, Artwork = bytes.ToArray() }]);
        }
        await Layout();
        var slowTide = vm.Media;
        var wash = vm.AlbumWash;
        var layer = VisualDescendants(window.MediaBackdrop).OfType<AlbumLayer>().Single();
        check(mediaDeck.MediaArtwork.IsVisible && window.MediaBackdrop.IsVisible && window.MediaBackdrop.Opacity == 1 &&
            wash is BitmapSource { IsFrozen: true, PixelWidth: AlbumBlur.Size, PixelHeight: AlbumBlur.Size } &&
            ReferenceEquals(layer.Source, wash) && layer.Background is null,
            "Expanded OLED displays a cached blur and a sharp cover with reduced motion");
        Capture(shellForTooltip, "oled-album");
        vm.KeepExpanded = false;
        vm.IsExpanded = false;
        await Layout();
        check(!window.MediaBackdrop.IsVisible && vm.ShowCompactArt &&
            vm.IslandBaseSurfaceBrush is SolidColorBrush { Color.A: 255, Color.R: 0, Color.G: 0, Color.B: 0 },
            "Compact OLED stays black and keeps the current cover");
        Capture(shellForTooltip, "oled-compact");
        vm.KeepExpanded = true;
        vm.Settings.AlbumBackdrop = false;
        vm.ApplySettings();
        await WaitForSutraAsync(() => mediaDeck.MediaArtwork.IsVisible);
        await Layout();
        check(!window.MediaBackdrop.IsVisible && mediaDeck.MediaArtwork.IsVisible &&
            vm.MediaPanelBrush is SolidColorBrush { Color.A: 255, Color.R: 0, Color.G: 0, Color.B: 0 },
            "Disabling album blur restores solid OLED black without hiding artwork");
        vm.Settings.Theme = ThemeMode.Graphite;
        vm.Settings.AlbumBackdrop = true;
        vm.Settings.AnimationIntensity = AnimationIntensity.Normal;
        vm.ApplySettings();
        await WaitForSutraAsync(() => window.MediaBackdrop.IsVisible);
        await Layout();
        check(ReferenceEquals(wash, vm.AlbumWash) && window.MediaBackdrop.IsVisible,
            "Theme changes reuse the cached artwork");

        void ChangeTrack(MediaInfo info) => typeof(IslandViewModel)
            .GetMethod("OnMediaChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, [null, info]);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, null,
            new byte[] { 30, 48, 255, 255, 10, 18, 38, 255, 40, 90, 255, 255, 32, 180, 255, 255 }, 8)));
        using var cover = new MemoryStream();
        encoder.Save(cover);
        ChangeTrack(slowTide with { Title = "Solar", Artist = "Vela", Artwork = cover.ToArray() });
        await Layout();
        check(layer.Background is ImageBrush previous && ReferenceEquals(previous.ImageSource, wash)
            && !ReferenceEquals(wash, layer.Source), "Changing covers crossfades from the previous blur");
        await WaitForSutraAsync(() => layer.Background is null);
        Capture(shellForTooltip, "graphite-album");
        vm.Settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.ApplySettings();
        await Layout();
        ChangeTrack(slowTide);
        await Layout();
        check(layer.Background is null && ReferenceEquals(layer.Source, vm.AlbumWash),
            "Reduced motion replaces the cover without a fade");
        ChangeTrack(slowTide with { Artwork = [1, 2, 3] });
        await Layout();
        check(!vm.HasArtwork && vm.AlbumWash is null && !window.MediaBackdrop.IsVisible,
            "Invalid artwork clears both images");
        ChangeTrack(slowTide);
        vm.Settings.ShowWorldClocks = false;
        vm.Settings.AlbumBackdrop = true;
        typeof(IslandViewModel).GetMethod("OnMediaChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, [null, track]);
        vm.ApplySettings();
        await Layout();
        check(vm.AlbumWash is null && !window.MediaBackdrop.IsVisible && mediaDeck.MediaArtwork.IsVisible &&
            VisualDescendants(mediaDeck.MediaArtwork).OfType<System.Windows.Controls.Image>()
                .Any(image => image.IsVisible && System.Windows.Automation.AutomationProperties.GetName(image) == "Sutra Island artwork fallback"),
            "Changing to a track without artwork clears the previous cover and shows the Sutra logo");
        var equalizer=(FrameworkElement)mediaDeck.FindName("GraphiteEqualizer");
        vm.Settings.ShowMusicVisualizer=true;vm.ApplySettings();
        typeof(IslandViewModel).GetMethod("OnAudioChanged",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,
            [null,new AudioState { Availability=AudioAvailability.Available, ActiveAudioOutput=true }]);
        await Layout();check(equalizer.IsVisible,"Expanded graphite dashboard shows the visualizer when audio is active");
        vm.Settings.ShowMusicVisualizer=false;vm.ApplySettings();await Layout();check(!equalizer.IsVisible,"Expanded visualizer respects its setting");
        vm.Settings.ShowMusicVisualizer=true;vm.ApplySettings();
        var back=(System.Windows.Controls.Button)mediaDeck.FindName("GraphiteSeekBack");
        var forward=(System.Windows.Controls.Button)mediaDeck.FindName("GraphiteSeekForward");
        check(back.IsVisible && forward.IsVisible && back.IsEnabled && forward.IsEnabled
            && ReferenceEquals(back.Command,vm.SeekBackCommand) && ReferenceEquals(forward.Command,vm.SeekForwardCommand)
            && vm.SeekBackTooltip=="Back 30 seconds" && vm.SeekForwardTooltip=="Forward 30 seconds",
            "Graphite transport exposes enabled back/forward 30-second commands");
        typeof(IslandViewModel).GetMethod("OnAudioChanged",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,
            [null,new AudioState { Availability=AudioAvailability.Available, MasterVolumePercent=36, OutputDeviceName="Fixture output" }]);
        vm.KeepExpanded=false; await Layout();
        var outputButton=(System.Windows.Controls.Button)mediaDeck.FindName("GraphiteOutputButton");
        outputButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        check(window.GraphiteDeck.InlinePanel.IsVisible && window.GraphiteDeck.InlineRows.Children.Count>0,
            "The output button replaces system details with routing controls");
        outputButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        check(!window.GraphiteDeck.InlinePanel.IsVisible,"Clicking the output button again restores the dashboard");

        vm.KeepExpanded=true; vm.IsExpanded=true; window.ApplySettings();

        await VerifyGraphiteMenusAsync(vm,window,check,output,assistant:false);
        await vm.StartChatAsync("Set volume to 35 percent"); window.ApplySettings(); await Layout();
        check(((FrameworkElement)window.FindName("QProviderSelector")).ActualWidth > 100, "Assistant keeps a visible provider selector");
        Capture((FrameworkElement)window.FindName("QShell"), "graphite-assistant");
        await VerifyGraphiteMenusAsync(vm,window,check,output,assistant:true);
        await VerifyComposerKeysAsync(vm, window, check);
        vm.ClearQ(); timerVm.CustomHours="01"; timerVm.CustomMinutes="02"; timerVm.CustomSeconds="03";
        timerVm.StartCustomCommand.Execute(null);
        check(timerVm.ValidationMessage == "", "Timer accepts combined hours, minutes and seconds");
        timerVm.CustomHours="24"; timerVm.CustomMinutes="01"; timerVm.StartCustomCommand.Execute(null);
        check(timerVm.ValidationMessage != "", "Timer rejects combined durations over one day");
        timerVm.CustomHours="NaN"; timerVm.StartCustomCommand.Execute(null);
        check(timerVm.ValidationMessage != "", "Timer rejects non-finite duration fields");
        timerVm.CancelTimerCommand.Execute(null); timerVm.CustomHours="00"; timerVm.CustomMinutes="25"; timerVm.CustomSeconds="00"; timerVm.TimerLabel="Focus session"; timerVm.StartCustomCommand.Execute(null);
        timerVm.TimerLabel="Break"; timerVm.StartPresetCommand.Execute("5");
        // Headless fixtures have no pointer in the timer; isolate layout checks from hover dismissal.
        var leaveTimer=(DispatcherTimer)typeof(IslandWindow).GetField("_timerPanelLeaveTimer",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
        var leaveInterval=leaveTimer.Interval; leaveTimer.Interval=TimeSpan.FromSeconds(30);
        window.ShowTimerPanel(); await Layout();
        var timerView=VisualDescendants(window).OfType<TimerListPanel>().Single();
        var scroller=(System.Windows.Controls.ScrollViewer)timerView.FindName("EditorScroller");
        var timerList=(System.Windows.Controls.ListBox)timerView.FindName("TimerItemsList");
        check(timerList.Items.Count >= 2 && timerList.ActualHeight >= 75, "Timer list displays multiple rows without clipping them to a single line");
        var startButton=VisualDescendants(timerView).OfType<System.Windows.Controls.Button>().Single(button=>ReferenceEquals(button.Command,timerVm.StartCustomCommand));
        var startEdge = startButton.TranslatePoint(new System.Windows.Point(startButton.ActualWidth, startButton.ActualHeight), timerView);
        check(startButton.IsVisible && startEdge.Y <= timerView.ActualHeight + 1 && startEdge.X <= timerView.ActualWidth + 1
            && startEdge.Y - startButton.ActualHeight >= scroller.ActualHeight, "Start timer stays fully visible below the scrollable options");
        scroller.ScrollToEnd(); await Layout();
        check(startButton.TranslatePoint(new System.Windows.Point(startButton.ActualWidth, startButton.ActualHeight), timerView) == startEdge,
            "Scrolling running timers never displaces the custom duration and start button");
        Capture((FrameworkElement)window.FindName("TimerPanelHost"), "graphite-timer");
        timerView.Width=480; timerView.UpdateLayout();
        var options=(FrameworkElement)timerView.FindName("OptionsPanel");
        check(System.Windows.Controls.Grid.GetRow(options)==3 && options.ActualWidth>300, "Narrow timer panel stacks the controls at a usable width");
        timerView.Width=double.NaN; timerView.UpdateLayout();
        window.CloseTimerPanel(); leaveTimer.Interval=leaveInterval;
        using var codex = new AsyncDisposeAdapter(new CodexAppServerClient(log:log));
        var editorVm = new SettingsViewModel(vm.Settings, persistence, new StartupService(log), vm.ApplySettings, ()=>{}, ()=>{}, new FakeSecrets(), registry, new CodexAccountCoordinator(codex.Client,log));
        var editor = new SettingsWindow(editorVm,vm,window) { Opacity=0, ShowActivated=false };
        try
        {
            editorVm.SelectedSectionKey="content"; editor.Show(); await Layout(); editor.UpdateLayout();
            var area = SystemParameters.WorkArea;
            check(editor.ActualWidth > 0 && editor.ActualHeight > 0 &&
                editor.ActualWidth <= area.Width + 1 && editor.ActualHeight <= area.Height + 1,
                "Settings fits the monitor work area at the current display scale");
            Capture((FrameworkElement)editor.Content, "graphite-settings-fitted");
            if (editor.ShowPreviewButton.IsVisible) ClickPreviewControl(editor, "ShowPreviewButton");
            await Layout();
            Rect PaneBounds(FrameworkElement pane) =>
                new(pane.TranslatePoint(new System.Windows.Point(), editor), pane.RenderSize);
            var previewBounds = PaneBounds(editor.PreviewPane);
            var preferencesBounds = PaneBounds(editor.PreferencesPane);
            var overlap = Rect.Intersect(previewBounds, preferencesBounds);
            check(editor.PreviewPane.IsVisible && editor.PreferencesPane.IsVisible &&
                previewBounds.Width > 0 && previewBounds.Height > 0 &&
                preferencesBounds.Width > 0 && preferencesBounds.Height > 0 &&
                (overlap.IsEmpty || overlap.Width <= 1 || overlap.Height <= 1) &&
                (editor.PreviewColumn.ActualWidth > 0
                    ? previewBounds.Left >= preferencesBounds.Right - 1
                    : previewBounds.Bottom <= preferencesBounds.Top + 1),
                $"Settings shows preview and preferences in the available space ({editor.ActualWidth} × {editor.ActualHeight})");
            Capture((FrameworkElement)editor.Content,"graphite-settings");
        }
        finally { editor.Close(); }
    }
}
