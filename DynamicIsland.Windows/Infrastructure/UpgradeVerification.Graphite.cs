using System.Reflection;
using ThemeMode = DynamicIsland.Windows.Models.ThemeMode;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
        Capture((FrameworkElement)window.FindName("GlassShell"), "graphite-island");
        var mediaDeck=(GraphiteIslandView)deck;
        check(!mediaDeck.MediaArtwork.IsVisible, "A missing cover leaves the full width for playback");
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
        await Layout();
        check(!window.MediaBackdrop.IsVisible && mediaDeck.MediaArtwork.IsVisible &&
            vm.MediaPanelBrush is SolidColorBrush { Color.A: 255, Color.R: 0, Color.G: 0, Color.B: 0 },
            "Disabling album blur restores solid OLED black without hiding artwork");
        vm.Settings.Theme = ThemeMode.Graphite;
        vm.Settings.AlbumBackdrop = true;
        vm.Settings.AnimationIntensity = AnimationIntensity.Normal;
        vm.ApplySettings();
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
        check(vm.AlbumWash is null && !window.MediaBackdrop.IsVisible && !mediaDeck.MediaArtwork.IsVisible, "Changing to a track without artwork clears the previous cover");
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
