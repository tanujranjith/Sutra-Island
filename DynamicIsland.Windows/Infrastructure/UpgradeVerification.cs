using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using ThemeMode = DynamicIsland.Windows.Models.ThemeMode;

namespace DynamicIsland.Windows.Infrastructure;

// Opt-in native fixture harness. No media, Bluetooth, microphone, screen capture or provider service is started.
internal static partial class UpgradeVerification
{
    public static async Task RunAsync(bool providersOnly = false, bool comparisonOnly = false, bool notificationClickOnly = false, bool taskbarOnly = false)
    {
        providersOnly |= comparisonOnly;
        if (!AppDataPaths.IsPreview) throw new InvalidOperationException("Verification requires ISLAND_PREVIEW=1.");
        Directory.CreateDirectory(AppDataPaths.Root);
        var output = Path.Combine(AppDataPaths.Root, "captures"); Directory.CreateDirectory(output);
        using var bindingLog = new TextWriterTraceListener(Path.Combine(output, "bindings.log"));
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingLog);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        var log = new LoggingService(); var settingsService = new SettingsService(log);
        var settings = new AppSettings { HasOnboarded = true, AlwaysOnTop = false, ShowConnectivity = false,
            ShowWeather = true, ShowCountdown = true, CountdownLabel = "Project launch", CountdownDate = "2026-12-15", ShowNotifications = true,
            AnimationIntensity = AnimationIntensity.Reduced, ShowIslandInScreenshots = true, QDisclosureAccepted = true };
        using var media = new MediaSessionService(log); using var audio = new AudioSessionService(log);
        using var battery = new BatteryService(); using var clock = new ClockService(); using var timers = new TimerAlarmService(log);
        using var theme = new ThemeService(); using var weather = new WeatherService(log); using var monitor = new SystemMonitorService();
        using var spectrum = new AudioSpectrumService(log); using var stocks = new StocksService(log); using var calendar = new CalendarService(log);
        var notificationSource = new NotificationSourceFixture();
        using var notifications = new NotificationListenerService(log, notificationSource); using var privacy = new PrivacySensorService(log);
        var qFixture = new ProviderFixture("fixture", holdAfterFirstChunk: true);
        var fixtures = new[] { "openai", "gemini", "anthropic", "codex", "ollama" }
            .Select(id => new ProviderFixture(id)).Append(qFixture).ToArray();
        if (providersOnly) settings.QSelectedModel = "openai-default";
        var registry = new QProviderRegistry(fixtures);
        IQSecretStore secrets = providersOnly ? new DpapiSecretStore(log) : new FakeSecrets();
        var history = new NotificationHistoryService(log); using var q = new QSessionController(registry);
        var screen = new ScreenContextService(log);
        var fakeDisplay = new FakeScreen();
        using var vm = new IslandViewModel(settings, media, audio, battery, clock, timers, theme, weather, monitor, spectrum, stocks,
            calendar, notifications, privacy, history, q, fakeDisplay, new FakeSpeech(), secrets, qProviders: registry);
        using var timerVm = new TimerAlarmViewModel(timers, false);
        var position = new WindowPositionService();
        var window = new IslandWindow(vm, timerVm, position, settingsService, log, screen)
        { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
        var closingFixture = false;
        window.Closing += (_, args) => { if (!closingFixture) args.Cancel = true; };
        void CloseFixture() { closingFixture = true; window.Close(); }
        window.Show();
        var shell = (NotchBorder)window.FindName("GlassShell");
        var report = new List<string>();
        void Check(bool value, string description)
        {
            if (value) { report.Add("PASS " + description); return; }
            report.Add("FAIL " + description);
            File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            throw new InvalidOperationException(description);
        }
        if(Environment.GetEnvironmentVariable("ISLAND_VERIFY_INTERRUPTS")=="1")
        {
            settings.IslandWidth=154; settings.TopNotchMode=true; settings.AnimationIntensity=AnimationIntensity.Normal;
            settings.FlowSounds=settings.FlowDuckAudio=settings.ExpandOnHover=settings.AutoHideFullscreen=false;
            settings.ShowVolume=true;
            vm.ApplySettings();window.ApplySettings();
            using var panelFlow=new Services.Flow.FlowController(settings,settingsService,window.Dispatcher,log,registry,secrets);
            window.AttachFlow(panelFlow);
            const BindingFlags access=BindingFlags.Instance|BindingFlags.NonPublic;
            void Flow(bool active){
                panelFlow.GetType().GetField("_mode",access)!.SetValue(panelFlow,"Hands-free");
                panelFlow.GetType().GetMethod("Publish",access)!.Invoke(panelFlow,[new Services.Flow.FlowStatus(active?Services.Flow.FlowState.Listening:Services.Flow.FlowState.Idle)]);
            }
            async Task Panel(string name)
            {
                await Task.Delay(650);
                window.UpdateLayout();
                await CaptureSutraAsync(window,output,name);
                File.AppendAllText(Path.Combine(output,"sizes.txt"),$"{name} {shell.ActualWidth}x{shell.ActualHeight} markup={window.MarkupHost.IsVisible} flow={window.FlowOverlay.IsVisible} workspace={window.WorkspaceMenuOpen}\n");
            }
            vm.IsExpanded=true;
            await Panel("dashboard");
            var original=shell.ActualWidth;
            Flow(true);
            await Panel("dashboard-flow");
            Check(window.FlowOverlay.IsVisible && Math.Abs(shell.ActualWidth-570)<2 && shell.ActualHeight<=166,"Flow owns the expanded dashboard dimensions");
            Flow(false);
            await Panel("dashboard-return");
            Check(Math.Abs(shell.ActualWidth-original)<2,"Flow restores the dashboard");
            vm.IsExpanded=false;
            await Task.Delay(550);
            var shot=new ScreenshotPreview(_=>{});
            shot.SetImage(BitmapSource.Create(154,124,96,96,PixelFormats.Bgra32,null,new byte[154*124*4],616));
            shot.PresentInline(window,window.PaletteWorkArea);
            shot.AddArrow(new System.Windows.Point(16,92),new System.Windows.Point(130,20));
            await Panel("markup");
            Flow(true);
            await Panel("markup-flow");
            Check(!window.MarkupHost.IsVisible && window.FlowOverlay.IsVisible && Math.Abs(shell.ActualWidth-570)<2,"Flow controls are above markup");
            Flow(false);
            await Panel("markup-return");
            Check(window.MarkupHost.IsVisible && shot.AnnotationCanvas.Strokes.Count==1,"Markup returns with annotations");
            window.ToggleEmoji();
            await Panel("markup-emoji");
            Check(window.EmojiHost.IsVisible && !window.MarkupHost.IsVisible,"Emoji takes precedence over markup");
            window.ToggleEmoji();
            await Panel("markup-return-emoji");
            Check(window.MarkupHost.IsVisible && shot.PreviewFits,"Markup returns after Emoji");
            window.OpenNoteShortcut();
            await Panel("markup-note");
            var input=window.WorkspacePanel.NoteInput;
            Check(input.IsVisible && !window.MarkupHost.IsVisible,"Quick Capture takes precedence over markup");
            input.Text="Save this draft";
            input.Select(5,4);
            Flow(true);
            await Panel("note-flow");
            Check(window.WorkspaceMenuOpen && window.FlowOverlay.IsVisible && window.WorkspacePanelHost.Opacity==0,"Flow suspends the note");
            Flow(false);
            await Panel("note-return");
            Check(input.IsVisible && window.WorkspacePanelHost.Opacity==1 && input.SelectedText=="this","Quick Capture restores draft and selection");
            window.ToggleEmoji();
            await Panel("note-emoji");
            Check(window.EmojiHost.IsVisible && window.WorkspaceMenuOpen,"Emoji suspends the note");
            typeof(IslandWindow).GetMethod("InsertEmoji",access)!.Invoke(window,["🌎",false]);
            await Panel("note-inserted");
            Check(input.IsVisible && input.Text=="Save 🌎 draft" && input.CaretIndex==7 && window.WorkspacePanelHost.IsHitTestVisible,"Emoji replaces the selection and restores Quick Capture");
            window.CloseWorkspaceMenu();
            await Panel("restored");
            Check(window.MarkupHost.IsVisible && shot.PreviewFits && shot.AnnotationCanvas.Strokes.Count==1,"Nested tools leave the screenshot intact");
            shot.Close();
            await Panel("end");
            Check(shell.ActualWidth<=154 && !window.WorkspaceMenuOpen,"Compact dimensions return");
            File.WriteAllLines(Path.Combine(output,"checks.txt"),report);
            CloseFixture();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_MARKUP") == "1")
        {
            settings.IslandWidth = 154;
            settings.TopNotchMode = true;
            settings.ExpandOnHover = settings.AutoHideFullscreen = false;
            settings.AnimationIntensity = AnimationIntensity.Normal;
            vm.ApplySettings();
            window.ApplySettings();
            window.SetCaptureHidden(true);
            window.Hide();
            var preview = new ScreenshotPreview(_ => { });
            var tile = new DrawingVisual();
            using (var dc = tile.RenderOpen())
            {
                dc.DrawRectangle(System.Windows.Media.Brushes.SteelBlue, null, new Rect(0,0,154,124));
                dc.DrawRoundedRectangle(System.Windows.Media.Brushes.MidnightBlue, null, new Rect(4,4,146,116),8,8);
                dc.DrawEllipse(System.Windows.Media.Brushes.LightSkyBlue,null,new System.Windows.Point(77,62),30,30);
            }
            var sample = new RenderTargetBitmap(154,124,96,96,PixelFormats.Pbgra32);
            sample.Render(tile);
            preview.SetImage(sample);
            preview.BeginSurfaceRestore();
            preview.PresentInline(window, window.PaletteWorkArea);
            window.SetCaptureHidden(false);
            window.Show();
            preview.EndSurfaceRestore();
            async Task CheckPreview(string name)
            {
                await Task.Delay(600);
                window.UpdateLayout();
                await CaptureSutraAsync(window,output,name);
                Check(window.MarkupHost.ActualWidth >= 576 && preview.PreviewFits,
                    $"{name} fits the image and eight controls at {window.MarkupHost.ActualWidth} DIPs");
            }
            await CheckPreview("region");
            await Task.Delay(1400);
            Check(!vm.IsExpanded, "Screenshot opens over compact Island");
            vm.DismissVisibleBanner();
            var minimumWidth = shell.ActualWidth;
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(25);
                if (shell.ActualWidth >= minimumWidth) continue;
                minimumWidth = shell.ActualWidth;
                if (minimumWidth <= 160) break;
            }
            await CaptureSutraAsync(window,output,"during-banner");
            Check(minimumWidth >= 576, $"Banner refresh preserves screenshot width (minimum {minimumWidth})");
            await CheckPreview("after-banner");
            preview.ToggleEditor();
            await CheckPreview("expanded");
            preview.ToggleEditor();
            await CheckPreview("compact");
            preview.Close();
            await Task.Delay(600);
            Check(!window.MarkupHost.IsVisible && shell.ActualWidth <= 154, "Closing restores compact dimensions");
            File.WriteAllLines(Path.Combine(output,"checks.txt"), report);
            CloseFixture();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_LAYOUT") == "1")
        {
            // Exercise the shipping templates in a fresh preview profile, without
            // starting media, microphone, desktop capture or audio control services.
            settings.Theme=ThemeMode.OLED;
            settings.ExpandOnHover=settings.AutoHideFullscreen=settings.ShowCountdown=false;
            settings.QuotePlacement=QuotePlacement.Off;
            settings.ShowClock=settings.ShowRamInCompact=settings.ShowVolume=true;
            settings.ShowSystemMonitor=settings.ShowBattery=true;
            settings.IslandWidth=191;
            settings.IslandHeight=38;
            settings.TopNotchMode=false;
            vm.ApplySettings();
            window.ApplySettings();
            var deck=window.GraphiteDeck;
            async Task LayoutShot(string name, Window? target=null)
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var view=target??window;
                view.UpdateLayout();
                await CaptureSutraAsync(view,output,name);
                bindingLog.Flush();
            }
            void Level(int percent) => Invoke("OnAudioChanged",null,new AudioState {
                Availability=AudioAvailability.Available, MasterVolumePercent=percent,OutputDeviceName="Speakers (Realtek Audio)" });
            Level(6);
            Invoke("OnBatteryChanged",null,new BatteryState(true,84,true,true));
            await LayoutShot("compact");
            Check(shell.BorderThickness.Left==0 && shell.BorderBrush==null,"The compact shell has no perimeter stroke");
            vm.IsExpanded=true;
            vm.KeepExpanded=true;
            vm.ApplySettings();
            await LayoutShot("idle");
            settings.ShowStocks=true;
            Invoke("OnStocksChanged",null,new StockQuote[]{
                new("ANT",144.7,-5.7,[152,151,151.5,149,150,148,146,147,146,146.3,144,144.7]),
                new("BLUE",203.17,2.13,[199,198,200,199,200,202,201,203,202,203.17]),
                new("FLAT",71,0,[])});
            await LayoutShot("watchlist");
            Check(window.StockStrip.IsVisible && vm.Stocks[0].Ink!=vm.Stocks[1].Ink && vm.Stocks[2].Spark==null
                && vm.Stocks[0].Spark?.Count==12,"Stocks show real history, distinguish losses and omit missing history");
            settings.ShowStocks=false;
            Invoke("OnStocksChanged",null,Array.Empty<StockQuote>());
            Check(deck.QuickPanel.IsVisible && !deck.MediaPane.IsVisible,"No overlapping playback controls after a settings refresh");
            typeof(GraphiteIslandView).GetMethod("EditActions_Click",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(deck,[deck,new RoutedEventArgs()]);
            await LayoutShot("edit");
            Check(deck.EditorDone.IsVisible && deck.ControlStrip.ComputedHorizontalScrollBarVisibility!=Visibility.Visible,
                "The action editor keeps Done and hides the platform scrollbar");
            Check(deck.ControlStrip.ScrollableWidth<=1,"Editor fits whole shortcut tiles");
            deck.StripForward.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await LayoutShot("edit-page2");
            Check(deck.StripBack.IsEnabled && deck.ControlStrip.ScrollableWidth<=1,"Paging keeps the next group inside its bounds");
            deck.CloseDrawer();
            Invoke("OnMediaChanged",null,new MediaInfo {Title="One line\n\n"+new string('W',200)+"\nlast line", Artist="Sutra",
                SourceAppName="Player",PlaybackState=MediaPlaybackState.Paused,CanPlayPause=true,CanPrevious=true,CanNext=true,
                CanSeek=true,Duration=TimeSpan.FromSeconds(251),Position=TimeSpan.FromSeconds(92)});
            foreach (var size in new[]{IslandSize.Compact,IslandSize.Large,IslandSize.Normal})
            {
                settings.IslandSize=size;
                vm.ApplySettings();
                window.ApplySettings();
                await LayoutShot("player-"+size);
                Check(!deck.QuickPanel.IsVisible && deck.MediaPane.IsVisible && deck.MasterTrack.ActualWidth>36 &&
                    window.ExpandedViewport.ScrollableWidth<=1 && window.ExpandedViewport.ScrollableHeight<=1,
                    size+" player keeps transport and volume inside the shell");
            }
            using (var asset=System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/settings-preview-backdrop.png"))!.Stream)
            using (var png=new MemoryStream())
            {
                asset.CopyTo(png);
                settings.AlbumBackdrop=true;
                settings.AlbumBackdropIntensity=75;
                Invoke("OnMediaChanged",null,vm.Media with {Title="Midnight Crossing",Artwork=png.ToArray()});
                vm.ApplySettings();
                window.ApplySettings();
            }
            await LayoutShot("artwork");
            Check(vm.AlbumWash!=null && window.MediaBackdrop.IsVisible,"Album artwork supplies the blurred backdrop");
            var originalGrow = settings.AutoGrowPill;
            foreach (var grow in new[] { false, true })
            {
                settings.AutoGrowPill = grow;
                window.ApplySettings();
                await LayoutShot($"monitor-before-{grow}");
                var originalHeight = shell.ActualHeight;
                var originalViewport = window.ExpandedViewport.ActualHeight;
                deck.Open("Performance");
                await LayoutShot($"monitor-open-{grow}");
                Check(deck.HasDrawer && shell.ActualHeight > originalHeight + 50,
                    $"Performance expands the player (auto-grow {grow})");
                if (grow) deck.Open("Performance");
                else deck.CloseDrawer();
                await LayoutShot($"monitor-closed-{grow}");
                Check(!deck.HasDrawer && Math.Abs(shell.ActualHeight - originalHeight) <= 1 &&
                    Math.Abs(window.ExpandedViewport.ActualHeight - originalViewport) <= 1,
                    $"Performance closes to original height (auto-grow {grow}). Shell {originalHeight} → {shell.ActualHeight}, viewport {originalViewport} → {window.ExpandedViewport.ActualHeight}");
            }
            settings.AutoGrowPill = originalGrow;
            window.ApplySettings();
            var choicesProperty = typeof(MediaSessionService).GetProperty("Choices", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var originalChoices = media.Choices;
            var originalSaved = settings.SavedMedia;
            var originalPlayer = vm.Media;
            Invoke("OnMediaChanged", null, vm.Media with { CanNext = false });
            var edgeSession = new MediaSessionService.Choice("msedge", "Gemini Pro Next WILL BE INSANE\n" + new string('W',100),
                "Microsoft Edge · Playing", null!, null);
            var musicSession = new MediaSessionService.Choice("music", "Midnight Crossing", "Music · Paused", null!, null);
            settings.SavedMedia = [];
            choicesProperty.SetValue(media, new[] { edgeSession });
            deck.Open("Up next");
            await LayoutShot("queue-session");
            Check(deck.InlinePanel.ActualHeight is > 90 and < 145 && deck.InlineRows.Children.Count == 1 && !deck.QueueSaved.IsVisible && !deck.QueueSkip.IsVisible &&
                deck.InlineScroll.ScrollableWidth <= 1, "One session has no placeholder favorites or unavailable next action");
            deck.CloseDrawer();
            settings.SavedMedia = ["Midnight Crossing  ·  Nova Lane", "After Hours  ·  Luna"];
            choicesProperty.SetValue(media, new[] { edgeSession, musicSession });
            deck.Open("Up next");
            void PressQueueAction(string action)
            {
                var row = (Grid)deck.InlineRows.Children[0];
                var button = row.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<System.Windows.Controls.Button>())
                    .Single(b => Equals(b.ToolTip, action));
                var face = (Border)button.Template.FindName("Chrome", button);
                Check(face.ActualHeight > 0 && face.CornerRadius == new CornerRadius(Math.Min(face.ActualHeight, face.ActualWidth) / 2),
                    action + " uses semicircular ends at the rendered size");
                button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }
            await LayoutShot("queue-multiple");
            PressQueueAction("Add to queue");
            await LayoutShot("queue-added");
            Check(vm.UpNext.Count == 1 && deck.InlineRows.Children.Count == 2 && deck.InlineScroll.ScrollableWidth <= 1,
                "Queuing keeps both sources visible without duplicating the queued session");
            PressQueueAction("Remove from queue");
            Check(vm.UpNext.Count == 0 && deck.InlineRows.Children.Count == 2, "Remove returns the session to available media");
            deck.QueueSaved.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await LayoutShot("queue-saved");
            Check(deck.InlineTitle.Text == "Saved tracks" && deck.InlineRows.Children.Count == 2, "Saved tracks have their own view");
            deck.CloseDrawer();
            choicesProperty.SetValue(media, originalChoices);
            settings.SavedMedia = originalSaved;
            Invoke("OnMediaChanged", null, originalPlayer);
            deck.Open("Mixer");
            await LayoutShot("mixer");
            Check(deck.AudioTabs.IsVisible && deck.SystemPane.Opacity==0 && deck.MediaPane.Opacity==1,"Mixer replaces system controls only");
            deck.OutputTab.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await LayoutShot("outputs");
            deck.CloseDrawer();
            vm.KeepExpanded=false;
            vm.IsExpanded=false;
            await LayoutShot("compact-artwork");
            Check(window.CompactWash.IsVisible,"Compact playback keeps the artwork colors");
            settings.TopNotchMode=true;
            vm.ApplySettings();
            window.ApplySettings();
            var volumeLatency = Stopwatch.StartNew();
            var levelFrame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void ObserveLevel(object? sender, EventArgs args)
            {
                if (!window.GameLevel.IsVisible || window.LevelSlider.Value != 16) return;
                volumeLatency.Stop();
                levelFrame.TrySetResult();
            }
            CompositionTarget.Rendering += ObserveLevel;
            try
            {
                Level(16);
                await levelFrame.Task.WaitAsync(TimeSpan.FromSeconds(3));
                File.AppendAllText(Path.Combine(output, "motion.txt"), $"First volume render callback {volumeLatency.Elapsed.TotalMilliseconds:F1}ms\n");
            }
            finally { CompositionTarget.Rendering -= ObserveLevel; }
            await LayoutShot("volume-notch");
            Check(window.CompactWash.IsVisible && !window.CompactForeground.IsVisible &&
                window.GameLevel.Background.ToString() == System.Windows.Media.Brushes.Transparent.ToString() && window.VolumePercent.Foreground.ToString() == vm.PrimaryTextBrush.ToString(),
                "Volume retains album colors without painting the playback text underneath");
            // Sample the top shoulders inside the notch, beyond the old rounded album mask.
            var wash = window.CompactWash;
            var image = new RenderTargetBitmap((int)wash.ActualWidth, (int)wash.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(wash);
            var edge = new byte[image.PixelWidth * 4];
            image.CopyPixels(new Int32Rect(0, 0, image.PixelWidth, 1), edge, edge.Length, 0);
            Check(edge[3] > 0 && edge[^1] > 0 && shell.Clip != null,
                "The album wash covers both top corners and the shell owns the notch clip");
            var left = window.OpenCompactMixer.TranslatePoint(new System.Windows.Point(), shell).X;
            var right = window.VolumeDrawerButton.TranslatePoint(new System.Windows.Point(window.VolumeDrawerButton.ActualWidth,0),shell).X;
            Check(window.VolumePercent.Text=="16%" && left >= 20 && shell.ActualWidth-right >= 18 &&
                window.LevelSlider.ActualWidth > 140, $"Notch volume leaves room on both edges ({left}, {shell.ActualWidth-right})");
            settings.TopNotchMode=false;
            vm.ApplySettings();
            window.ApplySettings();
            Level(100);
            await LayoutShot("volume-full");
            Check(window.VolumePercent.ActualWidth >= window.VolumePercent.DesiredSize.Width && window.VolumePercent.Text=="100%",
                "Three-digit volume fits beside the mixer button");
            for(var i=1;i<=99;i++) Level(i);
            await WaitForSutraAsync(() => window.GameLevel.IsVisible && window.LevelSlider.Value == 99);
            await LayoutShot("volume");
            Check(window.GameLevel.IsVisible && window.LevelSlider.Value==99 && window.LevelSlider.ActualWidth>120,
                "Volume reflects the newest of 99 rapid changes");
            window.VolumeDrawerButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await LayoutShot("compact-mixer");
            Check(!window.NotifBanner.IsVisible,"A warning cannot cover the mixer");
            Check(window.CompactAudio.IsVisible && window.CompactAudio.ActualHeight<285 && deck.AudioTabs.IsVisible,
                "Compact mixer fits its content");
            deck.CloseDrawer();
            var runner=new CommandPalette.CommandRunner(vm,media,new PaletteAudioFixture(),timers,timerVm,new SutraPaletteHost(vm,window));
            var model=new CommandPaletteViewModel(runner,settings);
            var menu=new CommandPaletteWindow(model,()=>true,vm){ShowActivated=false,Opacity=0};
            model.Pins.Clear();
            model.Pins.Add("Seek");
            settings.PaletteRecentQueries = ["expand","play","pause","next"];
            menu.FollowIsland(window);
            await menu.PrimePresentationAsync();
            menu.WarmHiddenPresentation();
            menu.Opacity=1;
            window.Opacity=1;
            async Task MeasureMotion(string name, Action start, Func<double> sample, Func<bool> done)
            {
                var frames = new List<double>();
                var watch = Stopwatch.StartNew();
                double last = sample();
                void Observe(object? sender, EventArgs args)
                {
                    double value = sample();
                    if (value == last) return;
                    last = value;
                    frames.Add(watch.Elapsed.TotalMilliseconds);
                }
                CompositionTarget.Rendering += Observe;
                try
                {
                    start();
                    await WaitForSutraAsync(done);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }
                finally { CompositionTarget.Rendering -= Observe; }
                var gaps = frames.Zip(frames.Skip(1),(a,b)=>b-a).ToArray();
                File.AppendAllText(Path.Combine(output,"motion.txt"),
                    $"{name} changed render samples={frames.Count} first={frames.FirstOrDefault():F1}ms last={frames.LastOrDefault():F1}ms rate={(gaps.Length>0?1000/gaps.Average():0):F1}/s worst interval={gaps.DefaultIfEmpty().Max():F1}ms\n");
            }
            menu.PrepareForShow();
            await MeasureMotion("palette",()=>menu.PresentFromIsland(window.PaletteAnchorBounds,window.PaletteWorkArea,false,VisualTreeHelper.GetDpi(window).DpiScaleX),
                ()=>menu.PresentationProgress,()=>menu.PresentationProgress>=1);
            async Task CheckCenter(string name)
            {
                await LayoutShot(name,menu);
                var anchor=window.PaletteAnchorBounds;
                FrameworkElement surface = menu.SearchSurface.IsVisible ? menu.SearchSurface : menu.PaletteSurface;
                var center=surface.PointToScreen(new System.Windows.Point(surface.ActualWidth/2,0));
                File.AppendAllText(Path.Combine(output,"centers.txt"),$"{name} visible={center.X}, width={surface.ActualWidth} anchor={anchor.Left+anchor.Width/2}\n");
                var scale=VisualTreeHelper.GetDpi(window).DpiScaleX;
                Check(surface.ActualWidth>0 && Math.Abs(center.X-(anchor.Left+anchor.Width/2)*scale)<2,name+" tracks the visible Island center");
            }
            await CheckCenter("palette");
            model.Query="ask";
            await CheckCenter("palette-ask");
            var selectedCommand = (ListBoxItem)menu.SuggestionList.ItemContainerGenerator.ContainerFromIndex(0);
            var glyph = (System.Windows.Shapes.Path)selectedCommand.Template.FindName("CommandSymbol",selectedCommand);
            Check(selectedCommand.IsSelected && glyph.Data != null && glyph.Stroke == menu.FindResource("CommandAccent"),
                "Selected command uses the same blue as home icons");
            model.Query="convert";
            await model.ExecuteAsync();
            model.ConversionValue="5 lb to kg";
            await CheckCenter("converter");
            Check(model.ConversionResult=="2.26796185 kg","Conversion uses typed units");
            model.ClosePanel();
            settings.QEnabled=true;
            menu.OpenStandardChat();
            await CheckCenter("assistant");
            menu.Close();
            settings.AnimationIntensity=AnimationIntensity.Normal;
            timerVm.StopwatchPrimaryCommand.Execute(null);
            await WaitForSutraAsync(()=>window.StopwatchOrb.IsVisible);
            await MeasureMotion("stopwatch",()=>window.OpenOrbit(window.StopwatchOrb,true),
                ()=>window.PeekProgress,()=>window.PeekProgress>=1);
            window.OrbitClose.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await WaitForSutraAsync(()=>!window.TimerPeek.IsVisible);
            timerVm.StopwatchPrimaryCommand.Execute(null);
            settings.AnimationIntensity=AnimationIntensity.Reduced;
            var strip=new ScreenshotPreview(_=>{});
            strip.SetImage(BitmapSource.Create(441,30,96,96,PixelFormats.Bgra32,null,new byte[441*30*4],441*4));
            strip.PresentInline(window,new Rect(0,0,1024,768));
            await LayoutShot("screenshot");
            Check(window.MarkupHost.ActualHeight is >100 and <320,"Short capture fits its toolbar");
            strip.Close();
            Invoke("OnMediaChanged",null,MediaInfo.Empty);
            Level(6);
            using var client = new AsyncDisposeAdapter(new CodexAppServerClient(log:log));
            var editor=new SettingsViewModel(settings,settingsService,new StartupService(log),vm.ApplySettings,
                ()=>{},()=>{},secrets,registry,new CodexAccountCoordinator(client.Client,log));
            var options=new SettingsWindow(editor,vm,window){Opacity=0,ShowActivated=false};
            options.Show();
            typeof(SettingsWindow).GetMethod("ShowSection",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(options,["position"]);
            await Task.Delay(350);
            await LayoutShot("position",options);
            Check(options.HorizontalOffsetTitle.IsVisible && options.VerticalOffsetTitle.IsVisible &&
                options.HorizontalOffsetSlider.ActualWidth>50 && options.VerticalOffsetSlider.ActualWidth>50,
                "Both position offsets have visible labels and reachable tracks");
            var live=new DesktopPreviewWindow(editor,vm,true,window){Owner=options,Opacity=0,ShowActivated=false};
            live.Show();
            await Task.Delay(420);
            await LayoutShot("preview",live);
            live.HideControlsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await WaitForSutraAsync(() => live.ShowControlsButton.IsVisible && Math.Abs(live.DrawerShell.ActualWidth - 202) < 1 &&
                Math.Abs(live.DrawerShell.ActualHeight - 52) < 1);
            await LayoutShot("folded",live);
            Check(live.ShowControlsButton.IsVisible && Math.Abs(live.DrawerShell.ActualWidth-202)<1 &&
                Math.Abs(live.DrawerShell.ActualHeight-52)<1,"Folded controls leave no blank drawer");
            live.Close(); options.Close();
            File.WriteAllLines(Path.Combine(output,"checks.txt"),report);
            CloseFixture();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_QUOTES") == "1")
        {
            // Use persistent presentation so snapshots never depend on wall-clock timing.
            settings.ExpandOnHover = false;
            settings.AutoHideFullscreen = false;
            settings.ShowRamInCompact = true;
            settings.Theme = ThemeMode.OLED;
            settings.QuoteRotation = QuoteRotation.Static;
            settings.QuotePlacement = QuotePlacement.Both;
            settings.IslandWidth = 360;
            settings.IslandHeight = 44;
            settings.QuotesText = "Look up. | Ada";
            vm.IsExpanded = false;
            vm.ApplySettings();
            window.ApplySettings();
            await Capture("quote-roll");
            Check(window.QuoteRoll.IsVisible && !window.QuoteShelf.IsVisible && window.CompactStatusLane.IsVisible
                && window.CompactMediaSlot.Opacity == 0 && window.QuoteRollText.Text == "Look up.",
                "A fitting quote uses the left slot and leaves status visible");

            settings.IslandWidth = 72;
            settings.IslandHeight = 38;
            settings.QuoteSize = 160;
            settings.QuotesText = string.Concat(Enumerable.Repeat("Watch the last light before the street turns blue. ", 20)) + "| Ada";
            vm.ApplySettings();
            window.ApplySettings();
            await Capture("quote-shelf");
            var preview = window.QuoteScroller.ActualHeight;
            Check(!window.QuoteRoll.IsVisible && window.QuoteShelf.IsVisible && window.QuoteToggle.IsVisible
                && window.QuoteByline.Text == "— Ada" && window.CompactMediaSlot.Opacity == 1
                && preview > 0 && preview <= window.QuoteProseText.LineHeight * 4 + 1,
                "Narrow Island opens a bounded preview with attribution");
            window.QuoteToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await Capture("quote-reading");
            Check(window.QuoteScroller.ActualHeight > preview && window.QuoteScroller.ScrollableHeight > 0
                && window.QuoteToggleLabel.Text == "Show less", "The entire quote can be read");
            window.QuoteToggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await Capture("quote-folded");
            Check(Math.Abs(window.QuoteScroller.ActualHeight - preview) < 1, "Show less restores the preview");

            settings.IslandWidth = 230;
            settings.QuoteSize = 100;
            // Do not let pointer-leave dismiss the dashboard during a slow render.
            vm.KeepExpanded = true;
            vm.IsExpanded = true;
            vm.ApplySettings();
            window.ApplySettings();
            await Capture("quote-dashboard");
            Check(window.ExpandedViewport.IsVisible && window.QuoteShelf.IsVisible && !window.QuoteRoll.IsVisible
                && window.QuoteShelf.Margin.Top + 2 >= window.ExpandedViewport.ActualHeight,
                "The expanded quote sits below the dashboard");
            vm.SetQuoteObscured(true);
            await Capture("quote-interrupted");
            Check(!window.QuoteRoll.IsVisible && !window.QuoteShelf.IsVisible,
                "An intervening activity clears both quote surfaces");
            bindingLog.Flush();
            File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            CloseFixture();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_FLOW") == "1")
        {
            var oldFlowSettings = new AppSettings { SchemaVersion = 17, FlowDoubleTap = false, FlowEditKey = "Ctrl+Shift+W" };
            typeof(SettingsService).GetMethod("Normalize", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [oldFlowSettings]);
            Check(oldFlowSettings.FlowDoubleTap && oldFlowSettings.FlowAlternateToggleKey == "" && oldFlowSettings.FlowAlternateWriteKey == "",
                "Stock bindings migrate to gestures");
            Check(oldFlowSettings.FlowAlternateEditKey == "Ctrl+Shift+W" && oldFlowSettings.FlowWriteKey == "Ctrl+Alt+F10",
                "Custom shortcuts and rollback keys survive migration");
            settings.FlowSounds = settings.FlowDuckAudio = false;
            settings.AnimationIntensity = AnimationIntensity.Expressive;
            settings.TopNotchMode = true;
            vm.ApplySettings();
            window.ApplySettings();
            using var flow = new Services.Flow.FlowController(settings, settingsService, window.Dispatcher, log, registry, secrets);
            window.AttachFlow(flow);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Present(Services.Flow.FlowState state, string mode)
            {
                typeof(Services.Flow.FlowController).GetField("_mode", flags)!.SetValue(flow, mode);
                typeof(Services.Flow.FlowController).GetMethod("Publish", flags)!.Invoke(flow, [new Services.Flow.FlowStatus(state)]);
            }
            async Task Snapshot(string name)
            {
                await Task.Delay(520);
                await Capture(name);
                Check(Math.Abs(shell.VisibleSize.Width - shell.ActualWidth) < 2, name + " finished its shell animation");
            }
            var partialBeforeHold = settings.FlowPartial;
            settings.FlowBar = settings.FlowPartial = false;
            Present(Services.Flow.FlowState.Listening, "Hold");
            await Snapshot("voice-glow");
            settings.FlowPartial = partialBeforeHold;
            Check(window.FlowHoldMic.IsVisible && window.FlowClock.IsVisible, "Hold shows the microphone and elapsed time");
            Present(Services.Flow.FlowState.Listening, "Hands-free");
            await Snapshot("hands-free");
            Check(((FrameworkElement)window.FindName("FlowPause")).IsVisible, "Pause is available");
            var badge = (SutraMascotView)window.FindName("FlowSymbol");
            Check(badge.AccentActive && badge.State == QRunState.Listening, "Listening animates the Assistant ripple");
            Check(((Border)window.FindName("FlowOverlay")).Background.ToString()=="#FF000000","Flow uses solid black");
            Present(Services.Flow.FlowState.Released, "Hands-free");
            await Snapshot("finishing");
            var dots = (FlowDotMatrixView)window.FindName("FlowDots");
            var finishingLabel = (FrameworkElement)window.FindName("FlowFinishing");
            Check(dots.IsVisible && !finishingLabel.IsVisible, "Hands-free release keeps the dot grid visible");
            Present(Services.Flow.FlowState.Polishing, "Hands-free");
            await Snapshot("hands-free-polishing");
            Check(dots.IsVisible && dots.IsRendering && !finishingLabel.IsVisible, "Hands-free processing animates the dot grid without a label");
            dots.ReducedMotion = true;
            Check(!dots.IsRendering, "Reduced motion stops the hands-free processing pulse");
            dots.ReducedMotion = false;
            typeof(Services.Flow.FlowController).GetMethod("Publish", flags)!.Invoke(flow,
                [new Services.Flow.FlowStatus(Services.Flow.FlowState.Copied,"Focus changed. Item was copied to your clipboard")]);
            await Snapshot("clipboard");
            Check(((FrameworkElement)window.FindName("FlowCopiedNotice")).IsVisible,"Clipboard confirmation visible");
            Present(Services.Flow.FlowState.Listening, "Edit");
            await Snapshot("edit-listening");
            Present(Services.Flow.FlowState.Polishing, "Edit");
            await Snapshot("processing");
            Check(badge.AccentActive && badge.State == QRunState.Thinking, "Processing animates the Assistant orbit");
            badge.SetCurrentValue(SutraMascotView.ReducedMotionProperty, true);
            Check(!badge.AccentActive, "Reduced motion stops the orbit");
            badge.SetCurrentValue(SutraMascotView.ReducedMotionProperty, false);
            if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_EDIT")=="1")
                await VerifyEditTargetAsync(flow,settings,log,Check);
            var decision = flow.ReviewAsync("Could you send me the slides by Friday? Thanks!", "Edit",
                CancellationToken.None, "Send me the slides by Friday.");
            await Snapshot("edit");
            Check(!badge.AccentActive && ((SutraMascotView)window.FindName("FlowReviewIcon")).Expression == SutraMascotExpression.Happy,
                "Review stops listening motion and acknowledges the draft");
            var accept = (System.Windows.Controls.Button)window.FindName("FlowAccept");
            Check(!accept.Focusable && accept.IsVisible, "Review button is non-focusable");
            object[] activation = { nint.Zero, 0x21, nint.Zero, nint.Zero, false };
            var activationResult = typeof(IslandWindow).GetMethod("FlowMouseActivation", flags)!.Invoke(window, activation);
            Check(activationResult is nint value && value == 3 && (bool)activation[4], "Clicks preserve the foreground app");
            Check(accept.ActualWidth > 95 && accept.ActualHeight >= 30, "Confirmation action fits");
            accept.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(await decision.WaitAsync(TimeSpan.FromSeconds(2)) == "Apply", "Review resolves on click");
            var original = string.Join("\n", Enumerable.Repeat("Original sentence.", 40));
            var cleanup = flow.ReviewAsync("Cleaned up.", "Cleanup", CancellationToken.None, original);
            await Snapshot("cleanup");
            var useOriginal = (System.Windows.Controls.Button)window.FindName("FlowUseOriginal");
            Check(useOriginal.IsVisible && !useOriginal.Focusable, "Cleanup offers non-activating original insertion");
            Check(((TextBlock)window.FindName("FlowOriginal")).ActualHeight > 60 &&
                ((ScrollViewer)window.FindName("FlowScroll")).ScrollableHeight > 0, "Original transcription scrolls in full");
            useOriginal.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(await cleanup.WaitAsync(TimeSpan.FromSeconds(2)) == "Original", "Original insertion resolves explicitly");
            var draft = flow.ReviewAsync(string.Join("\n", Enumerable.Repeat("A line of a longer draft.", 55)), "Write", CancellationToken.None);
            await Snapshot("write");
            Check(!useOriginal.IsVisible, "Drafting cannot insert the unprocessed instruction");
            Check(((ScrollViewer)window.FindName("FlowScroll")).ScrollableHeight > 0, "Long writing scrolls");
            flow.ResolveReview("Cancel");
            Check(await draft == "Cancel", "Cancel returns without applying");
            Present(Services.Flow.FlowState.Pasted, "Write");
            await Snapshot("done");
            Present(Services.Flow.FlowState.Idle, "Hold");
            await Snapshot("idle");
            Check(!((FrameworkElement)window.FindName("FlowOverlay")).IsVisible, "Flow leaves the original content visible");
            if(Environment.GetEnvironmentVariable("ISLAND_VERIFY_BOARD")=="1")
            {
                window.ToggleEmoji();
                var picker=(Border)window.FindName("EmojiHost");
                Check(vm.IsReducedMotion || picker.Opacity==0,"Picker starts behind the opening shell");
                await Snapshot("emoji");
                var host=(Border)window.FindName("EmojiHost");
                var board=(EmojiBoard)host.Child;
                Check(picker.Opacity==1 && Math.Abs(picker.ActualWidth-picker.Width)<1,"Picker settles at its final width");
                var fullHeight=shell.VisibleSize.Height;
                if(!vm.IsReducedMotion)
                {
                    window.ToggleEmoji();
                    Check(!picker.IsHitTestVisible && picker.IsVisible,"Picker remains on canvas during dismissal");
                    await Task.Delay(45);
                    var before=picker.Opacity;
                    window.ToggleEmoji();
                    Check(Math.Abs(picker.Opacity-before)<.01,"Reopening continues from the current opacity");
                    await Task.Delay(400);
                    Check(picker.IsVisible && picker.Opacity==1 && Math.Abs(shell.VisibleSize.Height-fullHeight)<1,"Reversed picker reaches full size");
                }
                Check(board.Results.Children.Count>=2,"Emoji catalog loaded");
                static bool Black(System.Windows.Media.Brush b) => b is SolidColorBrush fill && fill.Color==Colors.Black && fill.Opacity==1;
                Check(Black(host.Background) && Black(((Border)board.Content).Background),"Emoji host and board use opaque OLED black");
                board.Query.Text="a";
                await Task.Delay(100);
                var count=board.Results.Children.Count;
                Check(count<110 && board.Scroll.ScrollableHeight>1000,"Broad search renders only visible rows");
                board.Scroll.ScrollToBottom();
                await Task.Delay(120);
                Check(board.Scroll.VerticalOffset>1000 && board.Results.Children.Count<110,"Recycled rows after scrolling");
                board.Query.Text="heart eyes";
                await Snapshot("emoji-search");
                Check(board.Sample.Content is System.Windows.Controls.Image,"Offline emoji keyword search");
                var reply=new AssistantReplyView {BodyFontSize=16,BodyLineHeight=24,ReducedMotion=true};
                const string answer="## Build results\n\n| Package | Status | Action |\n|---|---|---|\n| NAudio | Missing | Restore |\n| Whisper.net | Missing | Restore |\n\n**Run in your project folder**\n```sh\ndotnet restore\ndotnet build\n```";
                host.Child=new Border{Padding=new Thickness(24),Child=reply};
                reply.RawText=reply.Text=answer;
                await Snapshot("rich-answer");
                Check(reply.Blocks.IsVisible && reply.Blocks.Children.Count==4,"Rich heading, table and code rendering");
                var reader=new ScrollViewer{Height=110,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
                ((Border)host.Child).Child=null;
                host.Child=reader;
                reader.Content=reply;
                window.UpdateLayout();
                var table=(ScrollViewer)((Grid)((Border)reply.Blocks.Children[1]).Child).Children[0];
                void Wheel(UIElement source,int delta)
                {
                    source.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                        Environment.TickCount,delta){RoutedEvent=UIElement.PreviewMouseWheelEvent});
                    window.UpdateLayout();
                }
                Wheel((UIElement)table.Content,-120);
                await Task.Delay(60);
                Check(reader.VerticalOffset>0,"Wheel over a table scrolls the answer down");
                Wheel(reply.Blocks.Children[3],120);
                await Task.Delay(60);
                Check(reader.VerticalOffset==0,"Wheel over code scrolls the answer back up");
                host.Child=board;
                window.ToggleEmoji();
                await Task.Delay(340);
                Check(host.Visibility==Visibility.Collapsed,"Picker closes after transition");
                vm.IsExpanded=true;
                await Task.Delay(350);
                window.ToggleEmoji();
                await Task.Delay(400);
                Check(picker.Opacity==1 && Math.Abs(picker.ActualWidth-picker.Width)<1,"Dashboard to picker keeps the grid width fixed");
                window.ToggleEmoji();
                await Task.Delay(350);
                for(int attempt=0;attempt<2;attempt++)
                {
                    var preview=new ScreenshotPreview(_=>{},_=>{}) {Opacity=0,ShowActivated=false};
                    preview.SetImage(BitmapSource.Create(96,64,96,96,PixelFormats.Bgra32,null,new byte[96*64*4],96*4));
                    preview.Present(new Rect(200,0,180,40),new Rect(0,0,attempt==0?1200:380,800),true);
                    preview.ShowCopiedToast();
                    preview.UpdateLayout();
                    var notice=preview.CopyNotice;
                    var center=notice.TranslatePoint(new System.Windows.Point(notice.ActualWidth/2,0),preview);
                    Check(notice.IsVisible && Math.Abs(center.X-preview.ActualWidth/2)<2 && preview.OwnedWindows.Count==0,
                        "Screenshot confirmation centered inside the preview");
                    preview.Close();
                }
                var runner=new CommandPalette.CommandRunner(vm,media,new PaletteAudioFixture(),timers,timerVm,new SutraPaletteHost(vm,window));
                var chatVm=new CommandPaletteViewModel(runner,settings);
                var chat=new CommandPaletteWindow(chatVm,()=>true,vm){Opacity=0,ShowActivated=false};
                settings.QEnabled=true;
                chat.PrepareForShow();
                chat.PresentFromIsland(new Rect(250,0,180,40),new Rect(0,0,900,800),true);
                chat.OpenStandardChat();
                chat.UpdateLayout();
                Check(chat.SearchCard.IsVisible && chat.SearchBox.IsVisible && !chat.ScreenReading.IsVisible &&
                    chat.SearchCard.Background is SolidColorBrush brush && brush.Color==Colors.Black,"Chat opens black Ask composer without screen capture");
                async Task FollowUp(string prompt)
                {
                    await WaitForSutraAsync(()=>!vm.QCanStop && chat.SearchComposer.IsVisible);
                    chat.SearchBox.Text=prompt;
                    chat.SendSearchFollowUp.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    await WaitForSutraAsync(()=>vm.QState==QRunState.Complete && chat.SearchComposer.IsVisible && vm.QPromptText==prompt);
                }
                await FollowUp("Hello");
                Check(fakeDisplay.Captures==0,"Regular chat stays screen-free");
                chat.Dismiss();
                chat.PrepareForShow();
                chat.PresentFromIsland(new Rect(250,0,180,40),new Rect(0,0,900,800),true);
                chatVm.Query="ask screen Describe this display";
                Check(await chat.TryOpenSearchCommandAsync() && fakeDisplay.Captures==1,"Ask Screen captures once on first question");
                await WaitForSutraAsync(()=>vm.QState==QRunState.Complete && vm.QPromptText=="Describe this display");
                await FollowUp("What changed?");
                Check(fakeDisplay.Captures==2 && chat.SearchHeading.Text=="Ask Screen",$"Ask Screen captures again on follow-up ({fakeDisplay.Captures}, {chat.SearchHeading.Text})");
                chat.Dismiss();
                chat.Close();
                timers.StartTimer(TimeSpan.FromMinutes(25),"Deep work");
                var id=timers.State.Timer.Id;
                timers.AddMinute();
                Check(timers.State.Timer.TotalSeconds==1560 && timers.TimerRemaining.TotalMinutes>25,"Adds a minute to a running timer");
                timers.StartTimer(TimeSpan.FromMinutes(5),"Tea");
                timers.StartTimer(TimeSpan.FromMinutes(20),"20 min timer");
                timers.State.Timer.Phase=TimerPhase.Completed;
                timers.SelectTimer(id);
                window.ShowTimerPanel();
                await Task.Delay(550);
                await CaptureSutraAsync(window,output,"timers-main");
            }
            File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            CloseFixture();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_MAIN_MOTION") == "1")
        {
            settings.AnimationIntensity = AnimationIntensity.Expressive;
            settings.IslandOpeningSpeedPercent = 150;
            settings.IslandWidth = 173;
            settings.IslandHeight = 38;
            settings.ExpandOnHover = false;
            settings.AlwaysOnTop = true;
            window.Opacity = 1;
            window.ApplySettings();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            for (var cycle = 0; cycle < 6; cycle++)
            {
                var openingSamples = new List<(double Time, double Width)> { (0, shell.VisibleSize.Width) };
                var watch = Stopwatch.StartNew();
                void Record(object? sender, EventArgs args) => openingSamples.Add((watch.Elapsed.TotalMilliseconds, shell.VisibleSize.Width));
                shell.VisibleSizeChanged += Record;
                vm.IsExpanded = true;
                await WaitForSutraAsync(() => shell.UseLayoutRounding);
                shell.VisibleSizeChanged -= Record;
                var travel = openingSamples[^1].Width - openingSamples[0].Width;
                var steps = openingSamples.Zip(openingSamples.Skip(1), (a, b) => (b.Width - a.Width) / travel).ToArray();
                Check(travel > 0 && steps.Length > 1 && steps.All(step => step >= 0),
                    $"Opening {cycle}: samples={steps.Length}, largest step={steps.DefaultIfEmpty().Max():P1}, elapsed={openingSamples[^1].Time:0.0}ms");
                File.WriteAllLines(Path.Combine(output, "main-motion.txt"), report);
                vm.IsExpanded = false;
                await WaitForSutraAsync(() => shell.UseLayoutRounding);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
            CloseFixture();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (Environment.GetEnvironmentVariable("ISLAND_VERIFY_WORKSPACE") == "1")
        {
            await VerifyWorkspaceAsync(window, settingsService, Check, output);
            Check(true, "Workspace verification completed");
            File.WriteAllLines(Path.Combine(output, "workspace-checks.txt"), report);
            settings.AutoHideFullscreen = settings.ExpandOnHover = false;
            settings.ShowMedia = settings.ShowPrivacyIndicators = settings.ShowNextMeeting = true;
            settings.IslandWidth = 260;
            settings.IslandVisualMode = IslandVisualMode.Apple;
            vm.ApplySettings();
            window.ApplySettings();
            vm.IsExpanded = false;
            Invoke("OnPrivacyChanged", null, new PrivacySensorState(["Camera fixture"], ["Mic fixture"]));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.CameraSensor.IsVisible && window.MicSensor.IsVisible && vm.CameraDetail.Contains("Camera fixture") &&
                vm.MicDetail.Contains("Mic fixture"), "Inline camera and microphone indicators attribute active sensors");
            Invoke("OnPrivacyChanged", null, PrivacySensorState.None);
            Invoke("OnMeetingChanged", null, new MeetingInfo("Planning", DateTimeOffset.Now.AddHours(1), ""));
            Check(!vm.MeetingDue, "Later appointments stay out of the activity row");
            Invoke("OnMeetingChanged", null, new MeetingInfo("Planning", DateTimeOffset.Now.AddMinutes(4), ""));
            Check(vm.MeetingDue, "An imminent meeting activates the meeting orb");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.MeetingOrb.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await CaptureSutraAsync(window,output,"meeting");
            window.OrbitClose.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Invoke("OnMeetingChanged", null, new MeetingInfo("Planning", DateTimeOffset.Now.AddHours(-2), ""));
            Check(!vm.MeetingDue, "Ended meetings are removed");
            Invoke("OnMediaChanged", null, MediaInfo.Empty);
            window.ToggleFromShortcut();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var dashboard = window.GraphiteDeck;
            Check(vm.IsExpanded && dashboard.Actions.Children.Count == 4, "Idle dashboard opens with four actions");
            vm.ApplySettings();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(dashboard.QuickPanel.IsVisible && !dashboard.MediaPane.IsVisible,
                "Refreshing settings cannot paint an empty player over quick actions");
            Check(shell.BorderThickness.Left==0 && shell.BorderBrush==null,"The Island does not paint a light perimeter");
            await CaptureSutraAsync(window,output,"idle-actions");
            typeof(GraphiteIslandView).GetMethod("EditActions_Click",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(dashboard,[dashboard,new RoutedEventArgs()]);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(dashboard.EditorDone.IsVisible && dashboard.ControlStrip.ComputedHorizontalScrollBarVisibility!=Visibility.Visible &&
                dashboard.StripForward.IsVisible,"The action editor pages horizontally and keeps Done visible");
            await CaptureSutraAsync(window,output,"idle-editor");
            dashboard.CloseDrawer();
            Invoke("OnMediaChanged", null, new MediaInfo { Title="Midnight Crossing", Artist="Sutra", SourceAppName="Music", PlaybackState=MediaPlaybackState.Paused,CanPlayPause=true,CanPrevious=true,CanNext=true,CanSeek=true,Duration=TimeSpan.FromSeconds(251),Position=TimeSpan.FromSeconds(92) });
            Invoke("OnWeatherChanged", null, new WeatherInfo("20°","", "Clear", "Seattle") { Hours=["10 AM   20°","11 AM   21°","Noon   23°","1 PM   23°"] });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(dashboard.MediaPane.IsVisible && !dashboard.QuickPanel.IsVisible, "Paused sessions retain the player");
            settings.AlbumBackdrop = true;
            settings.AlbumBackdropIntensity = 80;
            vm.ApplySettings();
            using (var art = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/settings-preview-backdrop.png"))!.Stream)
            using (var imageBuffer = new MemoryStream())
            {
                art.CopyTo(imageBuffer);
                Invoke("OnMediaChanged", null, vm.Media with { Artwork = imageBuffer.ToArray() });
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            settings.ShowVolume=true;
            settings.ShowWorldClocks=true;
            settings.WorldClockZones="Eastern Standard Time,Pacific Standard Time,India Standard Time";
            Invoke("OnBatteryChanged",null,new BatteryState(true,84,true,true));
            for(int i=0;i<30;i++) vm.Performance.Enqueue((Environment.TickCount64-30000+1000*i,new SystemStats(32+i%7*5,57+i%9,"1.2 MB/s",1e6+4e5*Math.Sin(i))));
            settings.ShowSystemMonitor=true;
            settings.ShowCountdown=false;
            settings.ShowNextMeeting=false;
            Invoke("OnAudioChanged",null,new AudioState {Availability=AudioAvailability.Available,MasterVolumePercent=64,OutputDeviceName="Speakers"});
            vm.ApplySettings();
            window.ApplySettings();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await CaptureSutraAsync(window,output,"expanded-player");
            const BindingFlags internals=BindingFlags.NonPublic|BindingFlags.Instance;
            typeof(GraphiteIslandView).GetField("_fine",internals)!.SetValue(dashboard,true);
            typeof(GraphiteIslandView).GetMethod("PaintTime",internals)!.Invoke(dashboard,[.4]);
            await CaptureSutraAsync(window,output,"seeking");
            typeof(GraphiteIslandView).GetMethod("SeekLost",internals)!.Invoke(dashboard,[dashboard,null]);
            foreach(var (panel,name) in new[]{("Up next","queue"),("Wi-Fi","wifi")})
            {
                dashboard.Open(panel);
                await Task.Delay(320);
                await CaptureSutraAsync(window,output,name);
                dashboard.CloseDrawer();
            }
            dashboard.Open("Mixer");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(dashboard.InlinePanel.IsVisible && !dashboard.HasDrawer && dashboard.MediaPane.IsVisible,"Mixer occupies the system column while playback remains visible");
            await CaptureSutraAsync(window,output,"mixer");
            dashboard.CloseDrawer();
            Check(vm.AlbumWash != null && window.MediaBackdrop.IsVisible && !window.CompactWash.IsVisible,"Album colors fill the expanded player");
            vm.IsExpanded = false;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.CompactWash.IsVisible && window.CompactWash.Source==vm.AlbumWash,"Compact mode uses the same blurred colors");
            await CaptureSutraAsync(window,output,"compact-wash");
            settings.AlbumBackdrop = false;
            vm.ApplySettings();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!window.CompactWash.IsVisible,"Disabling album colors clears the compact background");
            vm.IsExpanded = true;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!window.MediaBackdrop.IsVisible,"Disabling album colors clears the expanded background");
            Invoke("OnAirPodsChanged",null,new AirPodsState{IsAvailable=true,IsConnected=true,ModelName="AirPods Pro",DeviceName="AirPods Pro",LeftBatteryPercent=87,RightBatteryPercent=74,CaseBatteryPercent=53,LastUpdated=DateTimeOffset.Now});
            await CaptureSutraAsync(window,output,"oled-player");
            // Resizing the drawer can move its edge under a stationary test pointer.
            // Keep the dashboard open while inspecting each drawer independently.
            bool previouslyPinned = vm.KeepExpanded;
            vm.KeepExpanded = true;
            foreach (var panel in new[] { "Performance", "World clocks", "Battery", "Sources", "Weather" })
            {
                dashboard.Open(panel);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(panel=="Sources" ? dashboard.InlinePanel.IsVisible && dashboard.InlineRows.Children.Count>=2 :
                    dashboard.HasDrawer && dashboard.Strip.Children.Count >= (panel=="Weather" ? 3 : 1), $"The {panel} drawer has live content");
                await CaptureSutraAsync(window,output,"drawer-"+panel.Replace(" ","-").ToLowerInvariant());
                if(panel=="Performance")
                {
                    ((System.Windows.Controls.Button)dashboard.Strip.Children[0]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    await CaptureSutraAsync(window,output,"drawer-graph");
                }
                dashboard.CloseDrawer();
            }
            vm.KeepExpanded = previouslyPinned;
            window.ToggleFromShortcut();
            Invoke("OnAirPodsChanged",null,new AirPodsState());
            using var themeClient = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
            var themeEditor = new SettingsViewModel(settings, settingsService, new StartupService(log), vm.ApplySettings,
                () => { }, () => { }, secrets, registry, new CodexAccountCoordinator(themeClient.Client, log));
            var appearanceWindow = new SettingsWindow(themeEditor,vm,window) { Opacity = 0, ShowActivated = false };
            appearanceWindow.Show();
            var desktop = new DesktopPreviewWindow(themeEditor,vm,true,window){Owner=appearanceWindow,Opacity=0,ShowActivated=false};
            desktop.Show();
            await Task.Delay(450);
            await CaptureSutraAsync(desktop,output,"desktop-fit");
            var swatchesLeft = desktop.AccentSwatches.TranslatePoint(new System.Windows.Point(),desktop).X;
            var selectorRight = desktop.ModeSelector.TranslatePoint(new System.Windows.Point(desktop.ModeSelector.ActualWidth,0),desktop).X;
            Check(swatchesLeft > selectorRight,"Accent swatches do not cover the preview mode switch");
            desktop.HideControlsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await Task.Delay(350);
            desktop.UpdateLayout();
            Check(desktop.ShowControlsButton.IsVisible && Math.Abs(desktop.DrawerShell.ActualWidth - 202)<1 &&
                Math.Abs(desktop.DrawerShell.ActualHeight - 52)<1,"Folded preview leaves only the 202 by 52 controls button");
            await CaptureSutraAsync(desktop,output,"preview-folded");
            desktop.ShowControlsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await Task.Delay(350);
            Check(desktop.ControlDrawer.IsVisible && desktop.DrawerShell.ActualWidth==948,"Preview expands again");
            desktop.Close();
            foreach(var section in new[]{"overview","content","appearance","position","activities","polling","shortcuts","advanced"})
            {
                typeof(SettingsWindow).GetMethod("ShowSection",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(appearanceWindow,[section]);
                if(section=="appearance")appearanceWindow.ComparePreviewButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if(section=="position")
                {
                    appearanceWindow.UpdateLayout();
                    Check(appearanceWindow.NavigationBrandName.IsVisible && appearanceWindow.NavigationColumn.ActualWidth>=230,
                        "Settings keeps the complete sidebar when the preview is open");
                    Check(appearanceWindow.HorizontalOffsetTitle.ActualWidth>110 && appearanceWindow.VerticalOffsetTitle.ActualWidth>110 &&
                        appearanceWindow.HorizontalOffsetSlider.ActualWidth>100 && appearanceWindow.VerticalOffsetSlider.ActualWidth>100,
                        "Position labels have their own row above both sliders");
                }
                await CaptureSutraAsync(appearanceWindow,output,"settings-"+section);
            }
            var before=themeEditor.AlbumBackdropIntensity;
            themeEditor.AlbumBackdropIntensity = 37;
            await settingsService.SaveAsync(settings);
            Check((await settingsService.LoadAsync()).AlbumBackdropIntensity==before,"Unrelated saves exclude previewed colors");
            typeof(SettingsWindow).GetMethod("FinishTheme",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(appearanceWindow,[false]);
            Check(themeEditor.AlbumBackdropIntensity==before,"Cancel restores the original appearance");
            themeEditor.AlbumBackdropIntensity = 37;
            await themeEditor.SaveAppearanceAsync("Forest");
            var storedTheme = (await settingsService.LoadAsync()).SavedThemes.Single(t => t.Name == "Forest");
            Check(storedTheme.Intensity == 37, "A custom appearance survives reloading settings");
            themeEditor.AlbumBackdropIntensity = 10;
            themeEditor.ApplyAppearance(storedTheme);
            Check(themeEditor.AlbumBackdropIntensity == 37, "Applying an appearance restores album intensity");
            await themeEditor.DeleteAppearanceAsync(storedTheme);
            Check(!(await settingsService.LoadAsync()).SavedThemes.Any(t => t.Name == "Forest"), "Removing a saved theme persists");
            appearanceWindow.Close();
            window.AdjustPlacement();
            Check(window.PlacementEditor.IsVisible && window.PlacementEditor.Width==settings.IslandWidth, "Placement opens at the current size");
            await CaptureSutraAsync(window,output,"placement");
            window.PlacementDone(window,new RoutedEventArgs());
            Check(!window.PlacementEditor.IsVisible, "Done dismisses placement");
            var markup = new ScreenshotPreview(_=>{});
            var blank = System.Windows.Media.Imaging.BitmapSource.Create(120,80,96,96,System.Windows.Media.PixelFormats.Bgra32,null,new byte[120*80*4],480);
            markup.SetImage(blank);
            markup.PresentInline(window,new Rect(0,0,1024,768));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.MarkupHost.IsVisible && !markup.IsVisible,"Markup renders inside the Island with no extra visible HWND");
            markup.AddArrow(new System.Windows.Point(12,10),new System.Windows.Point(72,49));
            Check(markup.AnnotationCanvas.Strokes.Count==1 && markup.RenderImage()!=blank,"Drawing an arrow changes the captured image");
            await CaptureSutraAsync(window,output,"markup-arrow");
            markup.Undo();
            Check(markup.RenderImage()==blank,"Undo restores the original screenshot");
            await CaptureSutraAsync(window,output,"markup");
            markup.SetImage(BitmapSource.Create(441,30,96,96,PixelFormats.Bgra32,null,new byte[441*30*4],441*4));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            Check(window.MarkupHost.ActualHeight is > 100 and < 320,"Short captures shrink the whole inline editor");
            await CaptureSutraAsync(window,output,"markup-strip");
            markup.Close();
            Check(!window.MarkupHost.IsVisible,"Closing markup restores the Island");
            Invoke("OnMediaChanged",null,new MediaInfo {Title="Midnight Crossing",Artist="Sutra",SourceAppName="Player",PlaybackState=MediaPlaybackState.Playing,CanPlayPause=true,CanNext=true,CanPrevious=true,Duration=TimeSpan.FromMinutes(4),Position=TimeSpan.FromSeconds(66),Artwork=vm.Media.Artwork});
            await VerifyReleaseInteractions(window,vm,timerVm,output,Check);
            Invoke("OnAudioChanged",null,new AudioState { Availability=AudioAvailability.Available, MasterVolumePercent=42,OutputDeviceName="Speakers" });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.GameLevel.IsVisible,"Changing audio reveals compact volume controls");
            await CaptureSutraAsync(window,output,"volume");
            for(int level=3; level<=99;level+=3)
                Invoke("OnAudioChanged",null,new AudioState { Availability=AudioAvailability.Available, MasterVolumePercent=level,OutputDeviceName="Speakers" });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.GameLevel.IsVisible && window.LevelSlider.Value==99 && window.LevelSlider.ActualWidth>120,
                "Rapid notifications keep one volume control open at the latest level");
            window.OpenCompactMixer.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!vm.IsExpanded && window.CompactAudio.IsVisible && dashboard.InlinePanel.IsVisible && !window.GameLevel.IsVisible,"Volume opens an attached compact mixer without expanding");
            await CaptureSutraAsync(window,output,"compact-mixer");
            dashboard.CloseDrawer();
            Check(!window.CompactAudio.IsVisible,"Compact mixer restores the regular Island");
            settings.ShowObsRecording=true;
            Invoke("OnPrivacyChanged",null,new PrivacySensorState(false,false) { Recording=true });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.RecordingSensor.IsVisible && vm.PrivacySourceNames.Contains("OBS Studio"), "Confirmed recording is attributed inline");
            await CaptureSutraAsync(window,output,"privacy");
            Invoke("OnPrivacyChanged",null,PrivacySensorState.None);
            settings.ShowObsRecording=false;
            settings.QEnabled=true;
            settings.QAutoExpandIsland=true;
            await vm.StartChatAsync();
            window.ApplySettings();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(window.QContent.IsVisible && window.QPlayer.IsVisible && window.QShell.Margin.Top >= window.QPlayer.ActualHeight && window.QShell.Margin.Left == 0,
                "Expanded Assistant leaves the player available on a wide display");
            await CaptureSutraAsync(window,output,"assistant-player");
            typeof(QSessionController).GetMethod("Publish",internals)!.Invoke(q,[q.Snapshot with {
                State=QRunState.Complete, Prompt="Set volume to 64% and start a five minute timer",
                Response="Volume set to 64%. Your five minute timer is running.", Status="Done",
                Action=new AssistantActionFeedback(2,"timer","5 minutes",AssistantActionPhase.Succeeded,"Timer started"),
                EarlierActions=[new AssistantActionFeedback(1,"volume","64",AssistantActionPhase.Succeeded,"Volume set to 64%",64)]
            }]);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(vm.QHasActionFeedback && vm.QEarlierActions?.Count==1, "The Assistant retains both action results in order");
            await CaptureSutraAsync(window,output,"assistant-steps");
            vm.ClearQ();
            vm.IsExpanded=false;
            var launcher = new CommandPalette.CommandRunner(vm,media,new PaletteAudioFixture(),timers,timerVm,new SutraPaletteHost(vm,window));
            var paletteVm = new CommandPaletteViewModel(launcher,settings);
            var palette = new CommandPaletteWindow(paletteVm,()=>true,vm) { ShowActivated=false };
            palette.PrepareForShow();
            palette.PresentFromIsland(new Rect(270,0,180,40),new Rect(0,0,960,820),true);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(palette.HomeRows.IsVisible && paletteVm.Pins.Count>0,"Command palette opens to editable pins");
            await CaptureSutraAsync(palette,output,"palette");
            void PressTile(System.Windows.Controls.Button tile) => tile.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            System.Windows.Controls.Button PinToggle() => (System.Windows.Controls.Button)((DockPanel)palette.HomeRows.Children[0]).Children[0];
            PressTile(PinToggle());
            var pins=(System.Windows.Controls.Primitives.UniformGrid)palette.HomeRows.Children[1];
            PressTile((System.Windows.Controls.Button)((Grid)pins.Children[0]).Children[0]);
            Check(palette.HomeRows.Children.Count==4,"Select a pinned tile to swap or remove it");
            Check(((System.Windows.Controls.Panel)palette.HomeRows.Children[3]).Children.OfType<System.Windows.Controls.Button>()
                .All(b => b.Content is StackPanel face && face.Children.Count >= 2), "Replacement commands include icons and labels");
            var oldPin=paletteVm.Pins[0];
            PressTile((System.Windows.Controls.Button)((System.Windows.Controls.Primitives.UniformGrid)palette.HomeRows.Children[3]).Children[0]);
            Check(paletteVm.Pins[0]==oldPin,"Pin replacement is a draft before Done");
            await CaptureSutraAsync(palette,output,"pin-editor");
            PressTile(PinToggle());
            Check(paletteVm.Pins[0]!=oldPin,"Done commits the pin replacement");
            paletteVm.Query="12 in";
            Check(paletteVm.Suggestions.Count>=3 && palette.InlineAnswer.IsVisible,"A partial conversion exposes selectable equivalents");
            await CaptureSutraAsync(palette,output,"conversion");
            paletteVm.Query="12 in to cm";
            await CaptureSutraAsync(palette,output,"conversion-final");
            paletteVm.Query="2x + 3 = 11";
            Check(palette.InlineAnswer.IsVisible && palette.InlineAnswer.Content.ToString()!.Contains("4"),"Equation resolves beside the query");
            await CaptureSutraAsync(palette,output,"algebra");
            paletteVm.Query="";paletteVm.Query="48 * 25 + 80";
            await CaptureSutraAsync(palette,output,"calculator");
            paletteVm.Query="apps";
            await Task.Delay(2000);
            Check(palette.HomeRows.IsVisible && !palette.SuggestionList.IsVisible,"Apps uses its own searchable surface");
            await CaptureSutraAsync(palette,output,"apps");
            var catalog=(CommandPalette.WindowsAppEntry[])typeof(CommandPaletteWindow).GetField("_matches",internals)!.GetValue(palette)!;
            if(catalog.FirstOrDefault(a=>catalog.Count(b=>b.Name.Contains(a.Name,StringComparison.OrdinalIgnoreCase))==1) is {} app)
            {
                paletteVm.Query="apps "+app.Name[0];
                await Task.Delay(400);
                await CaptureSutraAsync(palette,output,"app-list");
                paletteVm.Query="apps "+app.Name;
                await Task.Delay(400);
                await CaptureSutraAsync(palette,output,"app-inline");
            }
            palette.Dismiss();
            palette.PrepareForShow();
            palette.FollowIsland(window);
            palette.PresentFromIsland(window.PaletteAnchorBounds,window.PaletteWorkArea,true,VisualTreeHelper.GetDpi(window).DpiScaleX);
            async Task CheckPanelPosition(string mode)
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var actual=palette.PaletteMorph.PointToScreen(new System.Windows.Point(palette.PaletteMorph.ActualWidth/2,0));
                var center=shell.PointToScreen(new System.Windows.Point(shell.ActualWidth/2,shell.ActualHeight));
                Check(Math.Abs(actual.X-center.X)<=2 && Math.Abs(actual.Y-center.Y-12*VisualTreeHelper.GetDpi(window).DpiScaleY)<=2,
                    $"{mode} hugs the visible Island in screen pixels ({actual}, anchor {center})");
            }
            await CheckPanelPosition("Palette");
            palette.OpenStandardChat();
            await CheckPanelPosition("Assistant");
            await CaptureSutraAsync(palette,output,"attached-assistant");
            palette.Close();
            await RecordTourAsync(window,vm,timers,output,Check);
            bindingLog.Flush();
            File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            CloseFixture();
            PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (notificationClickOnly)
        {
            await VerifyNotificationClicksAsync(settings, vm, window, Check);
            File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            CloseFixture(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        if (taskbarOnly)
        {
            await VerifyPlacementAsync(settings, settingsService, vm, window, Check, output);
            bindingLog.Flush(); File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            CloseFixture(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        var migrationPath = Path.Combine(AppDataPaths.Root, "migration.json");
        const string legacy = """{"Timer":{"Label":"Legacy tea","Phase":2,"TotalSeconds":300,"PausedRemainingSeconds":120},"Alarm":{"Phase":1,"Label":"Legacy wake","Hour":8,"TargetAt":"2099-01-01T08:00:00+00:00"}}""";
        File.WriteAllText(migrationPath, legacy);
        using (var migration = new TimerAlarmService(log, migrationPath))
        {
            Check(migration.State.Timer.Label == "Legacy tea" && migration.TimerRemaining.TotalSeconds == 120, "Persisted legacy timer migrates without losing remaining time");
            Check(File.ReadAllText(migrationPath + ".pre-v2.bak") == legacy, "Migration retains an exact pre-upgrade backup");
        }
        const string future = "{\"Version\":99,\"FutureData\":\"preserve\"}";
        File.WriteAllText(migrationPath, future);
        using (var futureService = new TimerAlarmService(log, migrationPath))
        { futureService.StartTimer(TimeSpan.FromMinutes(1), "Temporary"); Check(futureService.StorageWarning.Length > 0, "Future storage exposes a visible warning"); }
        Check(File.ReadAllText(migrationPath) == future, "Newer-version data is never overwritten");
        void Invoke(string name, params object?[] args) => typeof(IslandViewModel).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(vm, args);
        async Task Capture(string name)
        {
            // Let a simulated desktop exceed the host machine's window tracking limit.
            // Keep the real shell and its content constrained to the chosen work area.
            if (position.VerificationWorkArea is { } desktop)
            {
                var bounds = window.Metrics(desktop);
                window.MinWidth = bounds.winW;
                window.MinHeight = bounds.winH;
                window.ApplySettings();
            }
            window.UpdateLayout(); await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            Check(shell.ActualWidth <= window.ActualWidth, $"{name}: shell fits window width ({shell.ActualWidth}/{window.ActualWidth})");
            Check(shell.ActualHeight <= window.ActualHeight, $"{name}: shell fits window height ({shell.ActualHeight}/{window.ActualHeight})");
            foreach (var scale in Environment.GetEnvironmentVariable("ISLAND_VERIFY_BOARD")=="1" ? new[]{1d} : new[] { 1d, 1.5d, 2d })
            {
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * scale), (int)Math.Ceiling(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render((Visual)window.Content);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output, $"{name}-{scale * 100:0}.png")); encoder.Save(file);
            }
        }
        if (providersOnly)
        {
            if (comparisonOnly) await VerifyComparisonAsync(settings, settingsService, vm, window, q, secrets, position, Check, Capture, output);
            else await VerifyProvidersAsync(settings, settingsService, log, vm, window, q, secrets, registry, position, Check, Capture);
            bindingLog.Flush(); File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
            CloseFixture(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
            return;
        }
        Invoke("OnMediaChanged", null, new MediaInfo { Title = "Midnight Drive — an intentionally long track title for layout verification", Artist = "Island Studio", SourceAppName = "Fixture player", PlaybackState = MediaPlaybackState.Playing, Duration = TimeSpan.FromMinutes(4), Position = TimeSpan.FromSeconds(90), CanPlayPause = true, CanSeek = true });
        Invoke("OnWeatherChanged", null, new WeatherInfo("72°", "\uE706", "Clear skies", "Indianapolis"));
        Invoke("OnPrivacyChanged", null, new PrivacySensorState(["Fixture camera"], ["Fixture microphone"]));
        timers.StartTimer(TimeSpan.FromMinutes(5), "Tea"); var first = timers.State.Timer.Id;
        timers.StartTimer(TimeSpan.FromMinutes(25), "Focus"); var second = timers.State.Timer.Id;
        Check(timerVm.Timers.Count == 2, "Both timer choices visible");
        timerVm.SelectedTimerId = first; timerVm.TimerPrimaryCommand.Execute(null);
        Check(timers.State.Timers.Single(t => t.Id == first).Phase == TimerPhase.Paused && timers.State.Timers.Single(t => t.Id == second).Phase == TimerPhase.Running, "Selected timer controls leave other timer running");
        timers.SetAlarm(8, 0, false, "Tomorrow", AlarmRepeat.Daily);
        Check(vm.PrimaryActivity == IslandActivity.Media, "Scheduled alarm does not replace music");
        vm.PinTimerCommand.Execute(null); Check(vm.PrimaryActivity == IslandActivity.Timer, "Selected timer pin takes priority");
        vm.UnpinActivityCommand.Execute(null);
        // Exercise real motion too: reduced-motion snapshots cannot detect transient scrollbars
        // or an expanded subtree that gets resized on every shell animation frame.
        var viewport = (ScrollViewer)window.FindName("ExpandedViewport");
        var expandedContent = (FrameworkElement)window.FindName("ExpandedContent");
        var compactContent = (FrameworkElement)window.FindName("CompactContent");
        settings.AnimationIntensity = AnimationIntensity.Expressive;
        vm.IsExpanded = false; window.ApplySettings();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var shellShadow = shell.Effect;
        vm.IsExpanded = true; window.UpdateLayout();
        var stableShellClip = shell.Clip;
        Check(!shell.UseLayoutRounding && !shell.SnapsToDevicePixels, "Main island permits fractional motion during expansion");
        Check(viewport.UseLayoutRounding && viewport.SnapsToDevicePixels, "The expanded viewport keeps its layout rounding during the morph");
        Check(expandedContent.CacheMode is null, "Expanded content stays sharp without a temporary bitmap cache");
        Check(shellShadow is not null && shell.Effect is null, "Expansion avoids compositing the full shell through a shadow effect");
        var stableViewport = viewport.RenderSize;
        var stableShellSize = shell.RenderSize;
        Check(shell.VisibleSize.Width < stableShellSize.Width, "Expansion starts at compact visual bounds");
        var samples = new List<double> { shell.VisibleSize.Width };
        var contentResizes = 0;
        SizeChangedEventHandler countResize = (_, _) => contentResizes++;
        expandedContent.SizeChanged += countResize;
        for (var frame = 0; frame < 5; frame++)
        {
            await Task.Delay(35); window.UpdateLayout();
            Check(viewport.ComputedVerticalScrollBarVisibility != Visibility.Visible && viewport.ComputedHorizontalScrollBarVisibility != Visibility.Visible,
                $"Expansion frame {frame}: no outer scrollbar");
            Check(viewport.RenderSize == stableViewport, $"Expansion frame {frame}: stable content viewport ({stableViewport} to {viewport.RenderSize})");
            Check(shell.RenderSize == stableShellSize, $"Expansion frame {frame}: shell layout stays fixed");
            samples.Add(shell.VisibleSize.Width);
        }
        Check(samples.Zip(samples.Skip(1)).All(pair => pair.First <= pair.Second)
            && samples.Distinct().Count() >= 3, "The shell clip advances monotonically through intermediate widths");
        await WaitForSutraAsync(() => shell.UseLayoutRounding); window.UpdateLayout();
        expandedContent.SizeChanged -= countResize;
        Check(contentResizes <= 1, "Expanded content avoids per-frame layout resizing");
        Check(ReferenceEquals(shell.Clip, stableShellClip), "Main island reuses the rounded clip across expansion frames");
        Check(shell.UseLayoutRounding && shell.SnapsToDevicePixels, "Main island restores sharp pixel alignment after expansion");
        Check(ReferenceEquals(shell.Effect, shellShadow), "The settled island restores its original shadow");
        Check(Math.Abs(shell.ActualWidth - viewport.ActualWidth) < 1 && Math.Abs(shell.ActualHeight - viewport.ActualHeight) < 1,
            "Expansion lands on the content viewport bounds");
        await Capture("expansion-settled");
        vm.IsExpanded = false; await WaitForSutraAsync(() => shell.VisibleSize.Width < shell.ActualWidth - 1); window.UpdateLayout();
        var midCollapse = shell.VisibleSize;
        var midCollapseOpacity = expandedContent.Opacity;
        Check(shell.Effect is null, "Collapse also skips the full-shell shadow effect");
        window.ApplySettings();
        Check(shell.VisibleSize == midCollapse && Math.Abs(expandedContent.Opacity - midCollapseOpacity) < 0.001,
            "An unrelated layout refresh leaves the running collapse intact");
        vm.IsExpanded = true;
        Check(shell.VisibleSize == midCollapse && Math.Abs(expandedContent.Opacity - midCollapseOpacity) < 0.001,
            "Reversing a collapse continues from the visible shape and content opacity");
        await WaitForSutraAsync(() => shell.UseLayoutRounding); window.UpdateLayout();
        Check(Math.Abs(shell.ActualWidth - viewport.ActualWidth) < 1, "Interrupted morph returns to the expanded bounds");
        // A single rendering tick may change the mask more than once before
        // layout settles. Record every change the attached alert strip observes.
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        // Inline privacy indicators reserve a minimum 232 DIPs even with a narrower preference.
        var compactTarget = window.Metrics().cW;
        var lastWidth = shell.VisibleSize.Width;
        var lastHeight = shell.VisibleSize.Height;
        var monotonicCollapse = true;
        void CheckCollapseBounds(object? sender, EventArgs args)
        {
            var size = shell.VisibleSize;
            monotonicCollapse &= size.Width <= lastWidth + 1 && size.Height <= lastHeight + 1;
            lastWidth = size.Width;
            lastHeight = size.Height;
        }
        shell.VisibleSizeChanged += CheckCollapseBounds;
        vm.IsExpanded = false; window.UpdateLayout();
        await WaitForSutraAsync(() => shell.VisibleSize.Width < shell.ActualWidth - 1); window.UpdateLayout();
        Check(expandedContent.Visibility == Visibility.Visible && !expandedContent.IsHitTestVisible,
            "Collapse keeps the outgoing content mounted and disables its controls during the shrink");
        Check(viewport.Visibility == Visibility.Visible && shell.VisibleSize.Width > compactTarget && shell.VisibleSize.Width < shell.ActualWidth,
            "Collapse uses the expanded layout bounds until the morph completes");
        await WaitForSutraAsync(() => shell.UseLayoutRounding); window.UpdateLayout();
        shell.VisibleSizeChanged -= CheckCollapseBounds;
        Check(monotonicCollapse && Math.Abs(lastWidth - compactTarget) < 1,
            $"Collapse never reports the old expanded size to the clip or alert anchors (monotone={monotonicCollapse}, width={lastWidth}, target={compactTarget})");
        Check(Math.Abs(shell.ActualWidth - compactTarget) < 1 && compactContent.Visibility == Visibility.Visible,
            "Collapse commits the compact layout after the morph");
        Check(viewport.Visibility == Visibility.Hidden && !expandedContent.IsVisible && !expandedContent.IsHitTestVisible
            && expandedContent.IsMeasureValid && expandedContent.RenderSize.Width > 0,
            "The compact island retains measured expanded content without exposing it");
        File.WriteAllLines(Path.Combine(output, "motion-checks.txt"), report);
        await VerifyNotificationListenerAsync(log, Check);
        await VerifyTimerMotionAsync(settings, vm, window, Check, output);
        await VerifyNotificationMotionAsync(settings, vm, window, Check, output);
        await VerifyNotificationClicksAsync(settings, vm, window, Check);
        settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.IsExpanded = true; window.ApplySettings(); await Capture("apple-no-airpods");
        var widgets = (ScrollViewer)window.FindName("LiveWidgetsScroller");
        report.Add($"Widgets: viewport={widgets.ViewportWidth}, extent={widgets.ExtentWidth}, weather={vm.WeatherWidgetWidth}, countdown={vm.CountdownWidgetWidth}, rail={vm.LiveWidgetRailWidth}");
        Check(widgets.ScrollableWidth < 1, "Two widgets fill the lane without false overflow");
        Invoke("OnAirPodsChanged", null, new AirPodsState { IsAvailable = true, IsConnected = true, ModelName = "AirPods Pro", DeviceName = "Fixture AirPods", LeftBatteryPercent = 90, RightBatteryPercent = 80, CaseBatteryPercent = 70, LastUpdated = DateTimeOffset.Now });
        await Capture("apple-airpods");
        settings.IslandVisualMode = IslandVisualMode.Stats; vm.ApplySettings(); window.ApplySettings(); await Capture("stats");
        settings.IslandVisualMode = IslandVisualMode.Apple; settings.InterfaceScale = 150; settings.MediaTitleSize = 160; vm.ApplySettings(); window.ApplySettings(); await Capture("large-text");
        window.ShowTimerPanel(); await Capture("timers");
        var timerHost = (Grid)window.FindName("TimerTabContent");
        var timerPanel = (TimerListPanel)timerHost.Children[0];
        var scroller = (ScrollViewer)timerPanel.FindName("EditorScroller");
        report.Add($"Timer scrolling: viewport={scroller.ViewportHeight}, extent={scroller.ExtentHeight}, height={scroller.ActualHeight}");
        Check(scroller.ExtentHeight <= scroller.ViewportHeight + 1 || scroller.ScrollableHeight > 0, "Timer editor either fits or scrolls overflow instead of clipping controls");
        scroller.ScrollToEnd(); await Capture("timers-scrolled");
        typeof(IslandWindow).GetMethod("AlarmTab_Click", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [null, new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)]);
        await Capture("alarms");
        var alarmPanel = (AlarmListPanel)((Grid)window.FindName("AlarmTabContent")).Children[0];
        ((ScrollViewer)alarmPanel.FindName("EditorScroller")).ScrollToEnd(); await Capture("alarms-scrolled");
        window.CloseTimerPanel();
        await q.BeginAsync(QMode.Ask, "fixture", "fixture-default", null);
        var qSubmission = q.SubmitAsync("Fixture question", QMode.Ask, "fixture", "fixture-default", null, null, false);
        await qFixture.FirstChunkSent.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        vm.IsExpanded = true; window.ApplySettings();
        var prompt = (System.Windows.Controls.TextBox)window.FindName("QPromptBox"); prompt.Text = "Keep this unfinished question";
        var alarm = timers.State.Alarms[0]; alarm.Phase = AlarmPhase.Ringing; alarm.RingStartedAt = DateTimeOffset.Now;
        timers.SelectAlarm(alarm.Id);
        Check(vm.ShowQSurface && vm.HasUrgentAlert, "Q stays open while an alarm rings");
        Check(prompt.Text == "Keep this unfinished question", "Q draft survives alarm arrival");
        qFixture.ContinueAfterFirstChunk.TrySetResult(true);
        await qSubmission;
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(vm.QResponse.EndsWith("another chunk") && vm.ShowQSurface, "Q response continues updating while an alarm is visible");
        await Capture("q-with-alert"); vm.DismissUrgentCommand.Execute(null); q.Clear();
        vm.InteractionProtected = true;
        Invoke("OnNotificationBatch", null, new NotificationInfo[] { new("Mail", "First", "One", 1, DateTimeOffset.Now, "fixture.mail"), new("Mail", "Second", "Two", 2, DateTimeOffset.Now, "fixture.mail") });
        Check(!vm.ShowNotification && history.Items.Count == 2, "Protected interaction queues notifications and saves both items");
        vm.InteractionProtected = false; Invoke("PumpNotifications");
        Check(vm.NotificationTitle.Contains("(+1)"), "Notification burst has grouped banner");
        var sequence = vm.BannerSeq;
        Invoke("PumpNotifications");
        Check(vm.BannerSeq == sequence, "Polling does not replay the banner animation");
        await Capture("notification-burst"); vm.DismissCurrentNotificationCommand.Execute(null);
        Check(history.Items.Count == 0, "Grouped dismissal targets displayed items");
        Check(notificationSource.Dismissed.TakeLast(2).Select(item => item.Id).Order().SequenceEqual(new uint?[] { 1, 2 }),
            "X dismissal reaches both grouped source notifications");
        ((System.Collections.IList)typeof(IslandViewModel)
            .GetField("_recentAcceptedNotifications", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(vm)!).Clear();
        for (uint duplicate = 10; duplicate < 12; duplicate++)
        {
            Invoke("OnNotificationBatch", null, new NotificationInfo[] { new("Mail", "Second", "Two", duplicate, DateTimeOffset.Now, "fixture.mail") });
            Invoke("PumpNotifications");
            Check(!vm.ShowNotification && history.Items.Count == 0, $"X dismissal suppresses recreated copy {duplicate - 9} after the arrival debounce expires");
        }
        settings.ShowNotifications = false; Invoke("PumpNotifications");
        Check(!vm.ShowNotification, "Disabling notifications clears the banner");
        settings.ShowNotifications = true; settings.FocusModeEnabled = true;
        settings.NotificationFilterMode = NotificationFilter.Allowlist; settings.NotificationAppFilter = "Mail";
        Invoke("OnNotificationBatch", null, new NotificationInfo[] { new("Mail", "Allowed", "", 3, DateTimeOffset.Now, "fixture.mail"), new("Chat", "Blocked", "", 4, DateTimeOffset.Now, "fixture.chat") });
        Check(history.Items.Count == 1 && !vm.ShowNotification, "Focus Mode saves only allowlisted notifications without showing a banner");
        settings.FocusModeEnabled = false; settings.NotificationHistoryEnabled = false; settings.NotificationFilterMode = NotificationFilter.Blocklist;
        Invoke("OnNotificationBatch", null, new NotificationInfo[] { new("Mail", "Blocked", "", 5, DateTimeOffset.Now, "fixture.mail"), new("Chat", "Ephemeral", "", 6, DateTimeOffset.Now, "fixture.chat") });
        Check(history.Items.Count == 1, "History-disabled arrivals do not persist");
        settings.ShowNotifications = false; Invoke("PumpNotifications");
        settings.ShowNextMeeting = true;
        typeof(CalendarService).GetMethod("SetStatus", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(calendar, [IntegrationState.PermissionRequired, "Allow calendar access", "ms-settings:privacy-calendar"]);
        Check(vm.ShowNextMeeting && vm.MeetingTitle == "Allow calendar access" && !vm.HasMeetingJoin, "Calendar permission failure is visible without a misleading Join action");
        calendar.Stop(); Check(calendar.Status.State == IntegrationState.Disabled, "Stopping calendar clears integration status");
        notifications.Stop(); notifications.Stop(); Check(notifications.Status.State == IntegrationState.Disabled, "Repeated notification stop is safe");
        settings.ShowNextMeeting = false;
        settings.ShowWorldClocks = true; settings.WorldClockZones = "UTC,Eastern Standard Time,Pacific Standard Time,India Standard Time";
        vm.ApplySettings(); vm.IsExpanded = true; window.ApplySettings(); await Capture("widget-overflow");
        widgets.ScrollToRightEnd(); await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(widgets.HorizontalOffset > 0, "Extra widgets are reachable by scrolling");
        settings.ShowWorldClocks = false; vm.ApplySettings(); window.ApplySettings();
        position.VerificationWorkArea = (640, 480);
        window.ApplySettings(); await Capture("narrow-apple");
        Check(shell.ActualWidth <= 616 && shell.ActualHeight <= 404, "Narrow working area bounds both dimensions");
        viewport.ScrollToRightEnd(); await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(viewport.ScrollableWidth < 1 && viewport.HorizontalOffset == 0, "The constrained dashboard fits without hidden horizontal scrolling");
        viewport.ScrollToLeftEnd();
        window.ShowTimerPanel(); await Capture("narrow-timers"); window.CloseTimerPanel();
        await q.BeginAsync(QMode.Ask, "fixture", "fixture", null); vm.IsExpanded = true; window.ApplySettings(); await Capture("narrow-q");
        var composerPosition = prompt.TranslatePoint(new System.Windows.Point(0, 0), shell);
        Check(composerPosition.Y + prompt.ActualHeight <= shell.ActualHeight + 1, "Q composer stays reachable in a short working area");
        q.Clear(); position.VerificationWorkArea = null;
        // Both settings and standalone timer windows must resolve their real resources and bindings.
        using var codex = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
        var account = new CodexAccountCoordinator(codex.Client, log);
        var settingsVm = new SettingsViewModel(settings, settingsService, new StartupService(log), () => { }, () => { }, () => { }, new FakeSecrets(), new QProviderRegistry([]), account);
        var settingsWindow = new SettingsWindow(settingsVm, vm, window) { Opacity = 0, ShowActivated = false }; settingsWindow.Show(); settingsWindow.UpdateLayout(); settingsWindow.Close();
        var timerWindow = new TimerAlarmWindow(window) { DataContext = timerVm, Opacity = 0, ShowActivated = false }; timerWindow.Show(); timerWindow.UpdateLayout(); timerWindow.Close();
        bindingLog.Flush(); File.WriteAllLines(Path.Combine(output, "checks.txt"), report);
        CloseFixture(); PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingLog);
    }
    private sealed class FakeScreen : IQScreenContextService
    {
        public async Task<QScreenContext?> CaptureAsync(nint window, DynamicIsland.Q.Core.QCaptureMode mode, CancellationToken token)
        { Captures++; await Task.Delay(25, token).ConfigureAwait(false); return null; }
        public int Captures { get; private set; }
    }
    private sealed class FakeSpeech : IQSpeechInputService { public bool IsAvailable => false; public Task<string?> DictateAsync(CancellationToken token) => Task.FromResult<string?>(null); }
    private static async Task VerifyProvidersAsync(AppSettings settings, SettingsService persistence, LoggingService log,
        IslandViewModel vm, IslandWindow window, QSessionController q, IQSecretStore secrets, QProviderRegistry registry,
        WindowPositionService position, Action<bool, string> check, Func<string, Task> capture)
    {
        using var codex = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
        var account = new CodexAccountCoordinator(codex.Client, log);
        var editor = new SettingsViewModel(settings, persistence, new StartupService(log), vm.ApplySettings,
            () => { }, () => { }, secrets, registry, account);
        vm.QProviderSelectionChanged += (_, _) => editor.RefreshQProviderControls();
        var settingsWindow = new SettingsWindow(editor, vm, window) { Opacity = 0, ShowActivated = false };
        settingsWindow.Show(); settingsWindow.OpenQSettings(); settingsWindow.UpdateLayout();
        var previousTheme = settings.Theme;
        editor.Theme = ThemeMode.Custom; editor.CustomThemeColorHex = "#123D38";
        typeof(SettingsWindow).GetMethod("ShowSection", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(settingsWindow, ["appearance"]);
        settingsWindow.UpdateLayout();
        check(editor.IsCustomTheme && ((System.Windows.Controls.Button)settingsWindow.FindName("CustomThemeColorButton")).IsVisible,
            "Custom theme reveals the color picker control in Appearance");
        var appearanceBitmap = new RenderTargetBitmap((int)Math.Ceiling(settingsWindow.ActualWidth), (int)Math.Ceiling(settingsWindow.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        appearanceBitmap.Render((Visual)settingsWindow.Content);
        var appearanceEncoder = new PngBitmapEncoder(); appearanceEncoder.Frames.Add(BitmapFrame.Create(appearanceBitmap));
        using (var file = File.Create(Path.Combine(AppDataPaths.Root, "captures", "custom-theme-settings.png"))) appearanceEncoder.Save(file);
        editor.Theme = previousTheme; settingsWindow.OpenQSettings();
        var keyBox = (PasswordBox)settingsWindow.FindName("QApiKeyBox");
        void ClickKey(string handler) => typeof(SettingsWindow).GetMethod(handler, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(settingsWindow, [settingsWindow, new RoutedEventArgs()]);
        foreach (var id in new[] { "openai", "gemini", "anthropic" })
        {
            editor.QSelectedProvider = id;
            keyBox.Password = "fixture-only-key-" + id;
            ClickKey("SaveQApiKey_Click");
            check(keyBox.Password.Length == 0 && secrets.Get(id) == "fixture-only-key-" + id, id + ": key saved through editor and input cleared");
        }
        foreach (var id in new[] { "openai", "gemini", "anthropic" })
            check(new DpapiSecretStore(log).Get(id) == "fixture-only-key-" + id, id + ": independently encrypted key survives store reload");
        check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(AppDataPaths.Root, "q-secrets.dat"))).Contains("fixture-only-key"),
            "Credentials are not plaintext on disk");
        editor.QSelectedProvider = "openai";
        keyBox.Password = "unsaved-draft";
        editor.QSelectedProvider = "gemini";
        check(keyBox.Password.Length == 0 && secrets.Get("openai") == "fixture-only-key-openai", "Changing provider discards only unsaved input, not saved keys");
        await q.BeginAsync(QMode.Ask, settings.QSelectedProvider, settings.QSelectedModel, null);
        vm.IsExpanded = true; window.ApplySettings(); window.UpdateLayout();
        var selector = (System.Windows.Controls.ComboBox)window.FindName("QProviderSelector");
        var models = (System.Windows.Controls.ComboBox)window.FindName("QModelSelector");
        var prompt = (System.Windows.Controls.TextBox)window.FindName("QPromptBox");
        prompt.Text = "Unsent draft survives provider switches";
        foreach (var id in new[] { "openai", "gemini", "anthropic" })
        {
            selector.SelectedValue = id;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            check(vm.QSelectedProvider == id && editor.QSelectedProvider == id, id + ": panel selection reaches both view models");
            check(vm.QSelectedModel == id + "-default" && Equals(models.SelectedItem, vm.QSelectedModel), id + ": model dropdown updates to the correct provider");
            vm.QSelectedModel = id + "-custom"; vm.QReasoningEffort = "high";
            await vm.SubmitQAsync("Synthetic fixture question");
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var fixture = (ProviderFixture)registry.Find(id)!;
            check(fixture.LastCredential == "fixture-only-key-" + id && fixture.LastModel == id + "-custom", id + ": request uses only that provider's key and model");
        }
        selector.SelectedValue = "gemini";
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        check(vm.QSelectedModel == "gemini-custom" && vm.QReasoningEffort == "high", "Switching back restores custom model and effort with live bindings");
        check(prompt.Text == "Unsent draft survives provider switches", "Provider switch preserves the unsent prompt");
        await persistence.SaveAsync(settings);
        var reloaded = await persistence.LoadAsync();
        check(reloaded.QSelectedProvider == "gemini" && reloaded.QSelectedModel == "gemini-custom"
            && reloaded.QProviderPreferences["openai"].Model == "openai-custom", "Provider and per-provider models persist across reload");
        check(!File.ReadAllText(persistence.SettingsPath).Contains("fixture-only-key"), "Settings export contains no API keys");
        ClickKey("RemoveQApiKey_Click");
        check(secrets.Get("gemini") is null && secrets.Get("openai") is not null && secrets.Get("anthropic") is not null,
            "Remove key affects only the selected provider");
        editor.QSelectedProvider = "codex"; check(!editor.QShowApiKey, "Codex keeps account sign-in instead of API keys");
        editor.QSelectedProvider = "ollama";
        check(editor.QShowApiKey && !editor.QHasProviderKey && editor.QApiKeyHelp.Contains("without a key")
            && editor.QApiKeyHelp.Contains("web search"), "Local Ollama needs no key and its optional web search key stays available");
        editor.QSelectedProvider = "gemini";
        settings.QShortcuts = [new() { Name = "MCQ/OPEN", Prompt = "Fixture" }, new() { Name = "Explain", Prompt = "Fixture" }, new() { Name = "?", Prompt = "Fixture" }];
        vm.ApplySettings();
        void CheckToolbar()
        {
            var actions = (ScrollViewer)window.FindName("QQuickActions");
            var toolbar = (FrameworkElement)window.FindName("QShell");
            var top = actions.TranslatePoint(new System.Windows.Point(), toolbar);
            check(actions.ActualHeight >= 29 && top.Y >= 0 && top.Y + actions.ActualHeight <= toolbar.ActualHeight + 1,
                $"Entire shortcut row fits inside the assistant (top {top.Y}, height {actions.ActualHeight}, available {toolbar.ActualHeight})");
            var promptTop = prompt.TranslatePoint(new System.Windows.Point(), toolbar);
            check(top.Y + actions.ActualHeight + 10 <= promptTop.Y, $"Shortcut buttons have clearance above the composer (bottom {top.Y + actions.ActualHeight}, input {promptTop.Y})");
        }
        position.VerificationWorkArea = (1920, 1080); window.ApplySettings(); await capture("q-provider-selector");
        CheckToolbar();
        selector.IsDropDownOpen = true; window.UpdateLayout(); selector.IsDropDownOpen = false;
        position.VerificationWorkArea = (640, 480); window.ApplySettings(); await capture("q-provider-narrow");
        CheckToolbar();
        var shell = (FrameworkElement)window.FindName("GlassShell");
        var composer = prompt.TranslatePoint(new System.Windows.Point(), shell);
        check(composer.Y + prompt.ActualHeight <= shell.ActualHeight + 1, "Provider controls leave composer reachable on narrow screens");
        check(selector.ActualWidth > 0 && selector.TranslatePoint(new System.Windows.Point(), shell).X >= 0, "Provider selector remains reachable on narrow screens");
        settings.QShortcuts = Enumerable.Range(1, 12).Select(i => new QShortcut { Name = "Quick action " + i, Prompt = "Fixture" }).ToList();
        vm.ApplySettings(); window.UpdateLayout();
        var overflow = (ScrollViewer)window.FindName("QQuickActions");
        overflow.ScrollToRightEnd(); await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        check(overflow.HorizontalOffset > 0, "Overflow shortcuts are reachable by horizontal scrolling");
        var actionTrack = VisualDescendants(overflow).OfType<System.Windows.Controls.Primitives.Track>()
            .First(track => track.IsVisible && track.Orientation == System.Windows.Controls.Orientation.Horizontal);
        check(!actionTrack.IsDirectionReversed && actionTrack.ActualWidth > 100 && actionTrack.Thumb.ActualHeight >= 8,
            "Shortcut overflow has a draggable horizontal thumb");
        await capture("q-provider-overflow");
        CheckToolbar();
        settingsWindow.Close();
    }

    private static async Task VerifyComparisonAsync(AppSettings settings, SettingsService persistence, IslandViewModel vm,
        IslandWindow window, QSessionController session, IQSecretStore secrets, WindowPositionService position,
        Action<bool, string> check, Func<string, Task> capture, string output)
    {
        secrets.Set("gemini", "fixture-gemini"); secrets.Set("openai", "fixture-openai");
        settings.QShortcuts = [new() { Name = "Repeat activation", Prompt = "Explain binary search in plain English." }];
        settings.QAutoExpandIsland = false;
        foreach (var compare in new[] { false, true })
        {
            vm.QCompareEnabled = compare;
            vm.QSelectedProvider = "gemini"; vm.QCompareProvider = "openai";
            for (var repeat = 0; repeat < 6; repeat++)
            {
                if (repeat == 2) vm.ClearQ();
                await vm.StartQAsync(default, "Repeat activation");
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                check(vm.QState == QRunState.Complete && (compare ? vm.QLeftCanCopy && vm.QRightCanCopy : vm.QCanCopyResponse),
                    $"Shortcut activation {repeat + 1} completes after asynchronous capture (Compare={compare})");
            }
            vm.ClearQ();
            var closedActivation = vm.StartQAsync(default, "Repeat activation");
            vm.ClearQ();
            await closedActivation;
            check(vm.QState == QRunState.Idle, $"Closing during capture does not reopen Q (Compare={compare})");
            var stoppedActivation = vm.StartQAsync(default, "Repeat activation");
            vm.CancelQ();
            await stoppedActivation;
            check(!vm.QCanStop && vm.QState == QRunState.Cancelled, $"Stopping capture exits busy state (Compare={compare})");
            var superseded = vm.StartQAsync(default, "Repeat activation");
            var newest = vm.StartQAsync(default, "Repeat activation");
            await Task.WhenAll(superseded, newest);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            check(vm.QState == QRunState.Complete, $"Rapid repeated activation uses the newest request (Compare={compare})");
            vm.ClearQ();
        }
        settings.QAutoExpandIsland = true;
        await session.BeginAsync(QMode.Ask, "openai", "openai-default", null);
        var menuButton = (System.Windows.Controls.Button)window.FindName("QMenuButton");
        var menu = menuButton.ContextMenu;
        menu.DataContext = vm; menu.PlacementTarget = menuButton; menu.IsOpen = true;
        var toggle = menu.Items.OfType<System.Windows.Controls.MenuItem>().Single(item => Equals(item.Header, "Compare two providers"));
        toggle.IsChecked = true; menu.IsOpen = false;
        vm.QSelectedProvider = "gemini"; vm.QCompareProvider = "openai";
        var initialComparison = (QComparisonView)window.FindName("QComparisonPanel");
        var providerControl = (System.Windows.Controls.ComboBox)initialComparison.FindName("SecondProvider");
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        providerControl.SelectedItem = vm.QCompareProviderOptions.First(p => p.Id == "anthropic");
        check(vm.QCompareProvider == "anthropic", "Second provider can be changed through its UI selector");
        providerControl.SelectedItem = vm.QCompareProviderOptions.First(p => p.Id == "openai");
        check(vm.QCompareEnabled && vm.QCompareProvider != vm.QSelectedProvider, "Compare toggle binds and selects two distinct providers");
        await vm.SubmitQAsync("Explain binary search in plain English.");
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        check(vm.QLeftLabel == "Gemini:" && vm.QRightLabel == "OAI:", "Collapsed labels match the selected providers");
        check(vm.QLeftCompact == "Halve the search each step." && vm.QRightCompact == "Check the middle, then repeat.", "Both actual answers appear in compact lines");
        check(vm.QState == QRunState.Complete && vm.QLeftCanCopy && vm.QRightCanCopy, "Both provider responses complete independently and are copyable");
        var originalRight = vm.QRightAnswer;
        await vm.RetryComparisonAsync(false);
        check(vm.QRightAnswer == originalRight, "Retrying one column preserves the other answer");
        settings.QShortcuts = [new() { Name = "MCQ/OPEN", Prompt = "fixture" }, new() { Name = "Explain", Prompt = "fixture" }];
        vm.ApplySettings(); position.VerificationWorkArea = (1920, 1080);
        vm.IsExpanded = true; window.ApplySettings(); await capture("compare-expanded");
        var comparison = (QComparisonView)window.FindName("QComparisonPanel");
        check(comparison.IsVisible, "Expanded comparison panel is visible");
        check(Equals(((System.Windows.Controls.ComboBox)comparison.FindName("SecondModel")).SelectedItem, vm.QCompareModel), "Second model stays selected after streaming");
        var secondProvider = (System.Windows.Controls.ComboBox)comparison.FindName("SecondProvider");
        check(secondProvider.SelectedItem is QProviderChoice choice && choice.Id == vm.QCompareProvider
            && ((TextBlock)secondProvider.Template.FindName("SelectedLabel", secondProvider)).Text == choice.Name,
            "Second provider template renders the actual selected provider name");
        var leftText = (AssistantReplyView)comparison.FindName("LeftResponse");
        var rightText = (AssistantReplyView)comparison.FindName("RightResponse");
        check(leftText.Text == vm.QLeftAnswer && rightText.Text == vm.QRightAnswer, "Expanded columns bind the two independent answers");
        var shell = (FrameworkElement)window.FindName("GlassShell");
        void Crop(string name)
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * 2), (int)Math.Ceiling(window.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            bitmap.Render((Visual)window.Content);
            var origin = shell.TranslatePoint(new System.Windows.Point(), (UIElement)window.Content);
            var crop = new CroppedBitmap(bitmap, new Int32Rect((int)Math.Round(origin.X * 2), (int)Math.Round(origin.Y * 2),
                (int)Math.Round(shell.ActualWidth * 2), (int)Math.Round(shell.ActualHeight * 2)));
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(crop));
            using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
        }
        Crop("compare-expanded-detail");
        vm.IsExpanded = false; window.ApplySettings(); await capture("compare-collapsed"); Crop("compare-collapsed-detail");
        var compact = (FrameworkElement)window.FindName("QCompactComparison");
        check(compact.IsVisible && compact.ActualHeight >= 46 && shell.ActualHeight >= 68, "Collapsed view fits two labeled lines without overlap");
        check(!vm.ShowCompactStatusContent, "Clock and normal status do not compete with comparison answers");
        check(shell.ActualWidth >= 480, "Compare mode reserves readable compact width without changing normal settings");
        vm.IsExpanded = true; position.VerificationWorkArea = (640, 480); window.ApplySettings(); await capture("compare-narrow");
        var scroller = (ScrollViewer)comparison.FindName("ComparisonScroller");
        var rightCard = (FrameworkElement)comparison.FindName("RightCard");
        check(double.IsNaN(rightCard.Height) && rightCard.ActualHeight < 260 && scroller.ScrollableHeight > 0
            && !vm.FollowLatestAnswer, "Stacked answers fit their text and keep the assistant open while there is more to read");
        check(((ScrollViewer)comparison.FindName("LeftScroller")).VerticalScrollBarVisibility == ScrollBarVisibility.Disabled
            && ((ScrollViewer)comparison.FindName("RightScroller")).VerticalScrollBarVisibility == ScrollBarVisibility.Disabled,
            "Stacked cards share a single scroll owner");
        scroller.ScrollToBottom(); await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await capture("compare-narrow-scrolled");
        check(scroller.VerticalOffset > 0 && vm.FollowLatestAnswer, "Both stacked answers remain reachable and reading resumes at the end");
        var prompt = (FrameworkElement)window.FindName("QPromptBox"); var point = prompt.TranslatePoint(new System.Windows.Point(), shell);
        check(point.Y + prompt.ActualHeight <= shell.ActualHeight + 1, "Compare composer remains on-screen on a small display");
        await persistence.SaveAsync(settings); var loaded = await persistence.LoadAsync();
        check(loaded.QCompareEnabled && loaded.QCompareProvider == "openai", "Compare mode and second provider persist");
        position.VerificationWorkArea = (1920, 1080);
        foreach (var hex in new[] { "#241C3C", "#F3D8B6" })
        {
            settings.Theme = ThemeMode.Custom; settings.CustomThemeColorHex = hex;
            vm.ApplySettings(); vm.IsExpanded = true; window.ApplySettings(); await capture("theme-compare-" + hex[1..]);
            var surfaceColor = ((SolidColorBrush)((Border)window.FindName("QShell")).Background).Color;
            check(surfaceColor.ToString() == "#FF" + hex[1..], "Q shell uses custom background " + hex);
            check(((SolidColorBrush)((Border)comparison.FindName("LeftCard")).Background).Color.ToString()
                == "#FF" + vm.QThemePalette.Card[1..], "Comparison cards follow custom theme " + hex);
            vm.IsExpanded = false; window.ApplySettings(); await capture("theme-compact-" + hex[1..]);
        }
        await persistence.SaveAsync(settings); loaded = await persistence.LoadAsync();
        check(loaded.Theme == ThemeMode.Custom && loaded.CustomThemeColorHex == "#F3D8B6", "Custom mode and color persist");
        settings.Theme = ThemeMode.Light; vm.ApplySettings(); vm.IsExpanded = true; window.ApplySettings(); await capture("theme-compare-light");
        check(!vm.IsDarkTheme && vm.QThemePalette == ThemePalette.Light, "Light mode remains available after Custom");
        settings.Theme = ThemeMode.Dark; vm.ApplySettings(); window.ApplySettings(); await capture("theme-compare-dark");
        check(vm.IsDarkTheme && vm.QThemePalette == ThemePalette.Dark, "Dark mode remains available after Custom");
        var picker = new ThemeColorPickerWindow("#241C3C") { ShowActivated = false, Opacity = 0 };
        picker.Show();
        var hexInput = (System.Windows.Controls.TextBox)picker.FindName("HexInput");
        hexInput.Text = "#BADHEX";
        check(!((System.Windows.Controls.Button)picker.FindName("ApplyButton")).IsEnabled, "Picker rejects invalid HEX without applying it");
        hexInput.Text = "#123D38";
        check(picker.SelectedColorHex == "#123D38", "Picker HEX updates the draft color");
        ((Slider)picker.FindName("Red")).Value = 128;
        check(picker.SelectedColorHex == "#803D38", "Picker RGB sliders update the HEX color");
        hexInput.Text = "#241C3C"; picker.UpdateLayout();
        var pickerBitmap = new RenderTargetBitmap((int)Math.Ceiling(picker.ActualWidth), (int)Math.Ceiling(picker.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        pickerBitmap.Render((Visual)picker.Content);
        var pickerEncoder = new PngBitmapEncoder(); pickerEncoder.Frames.Add(BitmapFrame.Create(pickerBitmap));
        using (var pickerFile = File.Create(Path.Combine(output, "custom-color-picker.png"))) pickerEncoder.Save(pickerFile);
        picker.Close();
        check(settings.CustomThemeColorHex == "#F3D8B6", "Closing color picker without Use color leaves saved color unchanged");
        using (var pixels = new System.Drawing.Bitmap(3, 3))
        {
            pixels.SetPixel(1, 2, System.Drawing.Color.FromArgb(18, 61, 56));
            check(ScreenColorPicker.Sample(pixels, new(-1920, -200, 3, 3), new(-1919, -198)) == "#123D38",
                "Eyedropper returns exact RGB at negative monitor coordinates");
        }
        vm.ClearQ(); check(!vm.IsQActive && vm.QLeftCompact == "Waiting for your question…", "New-question cleanup clears both answers");
        toggle.IsChecked = false; await session.BeginAsync(QMode.Ask, "gemini", "gemini-default", null);
        await vm.SubmitQAsync("Single question");
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        check(vm.QSingleMode && vm.QResponse == "Halve the search each step.", "Single-provider mode still works after comparison");
    }

    private sealed class ProviderFixture(string id, bool holdAfterFirstChunk = false) : IQProvider
    {
        public TaskCompletionSource<bool> FirstChunkSent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> ContinueAfterFirstChunk { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public QProviderInfo Info { get; } = new(id, id, QProviderCapabilities.Text | QProviderCapabilities.Streaming, id + "-default");
        public string? LastCredential { get; private set; }
        public string? LastModel { get; private set; }
        public QRequest? LastRequest { get; private set; }
        public bool UseSearch { get; set; }
        public Task<IReadOnlyList<QModelInfo>> GetModelsAsync(string? credential, CancellationToken cancellationToken, string? baseUrl = null)
            => Task.FromResult<IReadOnlyList<QModelInfo>>([]);
        public async IAsyncEnumerable<QStreamEvent> StreamAsync(QRequest request, string? credential, string? baseUrl,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            LastCredential = credential; LastModel = request.Model; LastRequest = request;
            yield return new QStreamEvent.Started();
            if (UseSearch && request.WebSearch)
            {
                yield return new QStreamEvent.Search(true);
                yield return new QStreamEvent.Source(new("https://example.org/forecast", "Forecast"));
                yield return new QStreamEvent.Search(false);
            }
            if (holdAfterFirstChunk)
            {
                yield return new QStreamEvent.Text("First response chunk");
                FirstChunkSent.TrySetResult(true);
                await ContinueAfterFirstChunk.Task.WaitAsync(cancellationToken);
                yield return new QStreamEvent.Text(", followed by another chunk");
            }
            else
            {
                await Task.Yield();
                yield return new QStreamEvent.Text(id == "gemini" ? "Halve the search each step." : id == "openai" ? "Check the middle, then repeat." : "Local fixture response — no network request.");
            }
            yield return new QStreamEvent.Completed();
        }
    }
    private sealed class FakeSecrets : IQSecretStore { public string? Get(string id) => null; public void Set(string id, string? value) { } public void Remove(string id) { } }
    private sealed class AsyncDisposeAdapter(CodexAppServerClient client) : IDisposable { public CodexAppServerClient Client => client; public void Dispose() => client.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
}
