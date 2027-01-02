using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using ThemeMode = DynamicIsland.Windows.Models.ThemeMode;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyFaceMaterialAsync(IslandViewModel vm, IslandWindow window, MediaSessionService media,
        TimerAlarmService timers, TimerAlarmViewModel timerVm, SettingsService persistence, LoggingService log,
        IQProviderRegistry registry, Action<bool, string> check, string output)
    {
        vm.Settings.Theme = ThemeMode.OLED;
        vm.Settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.Settings.AlbumBackdrop = false;
        vm.Settings.IslandWidth = 188;
        vm.Settings.IslandHeight = 38;
        vm.Settings.ShowMedia = true;
        vm.ApplySettings();
        window.Show();
        window.ApplySettings();
        using var source = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/settings-preview-backdrop.png"))!.Stream;
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        var mediaChange = typeof(IslandViewModel).GetMethod("OnMediaChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        mediaChange.Invoke(vm, [null, new MediaInfo { Title = "Fixture", Artist = "Fixture", SourceAppName = "Fixture",
            PlaybackState = MediaPlaybackState.Playing, CanPlayPause = true, Artwork = bytes.ToArray() }]);
        var airpodsChange = typeof(IslandViewModel).GetMethod("OnAirPodsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        airpodsChange.Invoke(vm, [null, new AirPodsState { IsAvailable = true, IsConnected = true, DeviceName = "Test AirPods",
            ModelName = "AirPods Pro", LeftBatteryPercent = 90, RightBatteryPercent = 80, LastUpdated = DateTimeOffset.Now }]);
        await WaitForSutraAsync(() => vm.IsAirPodsBannerActive && window.AirPodsCompactBanner.IsVisible);
        await Task.Delay(150);
        window.UpdateLayout();
        var shell = window.GlassShell;
        var banner = window.AirPodsCompactBanner;
        var origin = banner.TranslatePoint(new System.Windows.Point(), shell);
        check(vm.IslandFaceBrush is SolidColorBrush { Color.A: 255, Color.R: 0, Color.G: 0, Color.B: 0 } &&
            ReferenceEquals(banner.Background, vm.IslandFaceBrush), "OLED uses a solid black AirPods face when album colors are off");
        check(Math.Abs(origin.X) < 1 && Math.Abs(banner.ActualWidth - shell.ActualWidth) < 2 &&
            window.AirPodsConnectionImage.ActualHeight <= shell.ActualHeight,
            "AirPods connection face covers the entire pill and its artwork fits inside");
        await CaptureSutraAsync(window, output, "airpods-oled");

        vm.Settings.AlbumBackdrop = true;
        vm.ApplySettings();
        await Task.Delay(120);
        window.UpdateLayout();
        var face = vm.IslandFaceBrush;
        check(face is DrawingBrush { IsFrozen: true } && ReferenceEquals(face, vm.IslandFaceBrush) &&
            ReferenceEquals(banner.Background, face), "AirPods uses the cached album-colored face when extraction is enabled");
        var width = (int)Math.Ceiling(shell.ActualWidth);
        var height = (int)Math.Ceiling(shell.ActualHeight);
        var observedVisual = new DrawingVisual();
        using (var dc = observedVisual.RenderOpen()) dc.DrawRectangle(new VisualBrush(shell) { Stretch = Stretch.Fill }, null, new Rect(0, 0, width, height));
        var observed = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        observed.Render(observedVisual);
        var expectedVisual = new DrawingVisual();
        using (var dc = expectedVisual.RenderOpen()) dc.DrawRectangle(face, null, new Rect(0, 0, width, height));
        var expected = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        expected.Render(expectedVisual);
        void Save(BitmapSource image, string name)
        {
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(Path.Combine(output, name + ".png")); encoder.Save(stream);
        }
        Save(observed, "airpods-album-shell"); Save(expected, "airpods-album-expected");
        bool MatchesAt(int x)
        {
            var actualPixel = new byte[4]; var expectedPixel = new byte[4];
            var rect = new Int32Rect(x, height / 2, 1, 1);
            observed.CopyPixels(rect, actualPixel, 4, 0); expected.CopyPixels(rect, expectedPixel, 4, 0);
            File.AppendAllText(Path.Combine(output, "face-pixels.txt"), $"x={x} actual={string.Join(',', actualPixel)} expected={string.Join(',', expectedPixel)}\n");
            return Enumerable.Range(0, 4).All(i => Math.Abs(actualPixel[i] - expectedPixel[i]) <= 3);
        }
        await CaptureSutraAsync(window, output, "airpods-album");
        check(MatchesAt(10) && MatchesAt(width - 11),
            "Album colors continue across both edges of the AirPods face without black seams");

        var surfaceNames = new[] { "QShell", "QPlayer", "TimerPanelHost", "FlowOverlay", "EmojiHost", "MarkupHost", "AirPodsCard", "WorkspaceGlanceOverlay" };
        check(surfaceNames.All(name => window.FindName(name) is Border element && ReferenceEquals(element.Background, face)) &&
            ReferenceEquals(window.NotifBanner.RevealFill, face) && ReferenceEquals(window.GraphiteDeck.Drawer.Background, face) &&
            ReferenceEquals(window.GraphiteDeck.InlinePanel.Background, face) && ReferenceEquals(window.CompactVoice.Background, face) &&
            ReferenceEquals(window.CompactAudio.Background, face) && ReferenceEquals(window.PeekSurface.Background, face) &&
            ReferenceEquals(window.PeekBridge.Fill, face) && ReferenceEquals(window.UpdateConfirmation.Background, face),
            "Assistant, timer, volume panels, voice, emoji, capture, notifications and AirPods share the same face material");

        using var account = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
        var editor = new SettingsViewModel(vm.Settings, persistence, new StartupService(log), vm.ApplySettings,
            () => { }, () => { }, new FakeSecrets(), registry, new CodexAccountCoordinator(account.Client, log));
        var settingsWindow = new SettingsWindow(editor, vm, window) { Opacity = 0, ShowActivated = false };
        var workspace = new WorkspaceWindow(window) { Owner = window, Opacity = 0, ShowActivated = false };
        var runner = new CommandRunner(vm, media, new PaletteAudioFixture(), timers, timerVm, new SutraPaletteHost(vm, window),
            new PaletteSeekFixture(), new PaletteClipboardFixture(), new PaletteOutputFixture());
        var palette = new CommandPaletteWindow(new CommandPaletteViewModel(runner, vm.Settings), () => true, vm)
            { Opacity = 0, ShowActivated = false };
        try
        {
            settingsWindow.Show(); workspace.Show();
            palette.PresentFromIsland(new Rect(300, 0, 188, 38), new Rect(0, 0, 1920, 1080), reducedMotion: true);
            await Task.Delay(120);
            check(ReferenceEquals(((Border)settingsWindow.FindName("GraphiteSettingsShell")).Background, face) &&
                ReferenceEquals(((Border)settingsWindow.FindName("SettingsNavigation")).Background, face) &&
                ReferenceEquals(workspace.Background, face) && ReferenceEquals(((Border)palette.FindName("PaletteSurface")).Background, face) &&
                ReferenceEquals(((NotificationMorphHost)palette.FindName("PaletteMorph")).RevealFill, face),
                "Settings, Workspace and command palette follow the same album-colored material");
            vm.Settings.AlbumBackdrop = false;
            vm.ApplySettings();
            await Task.Delay(80);
            var blackFace = vm.IslandFaceBrush;
            check(blackFace is SolidColorBrush { Color.R: 0, Color.G: 0, Color.B: 0 } &&
                ReferenceEquals(((Border)settingsWindow.FindName("GraphiteSettingsShell")).Background, blackFace) &&
                ReferenceEquals(workspace.Background, blackFace) && ReferenceEquals(((Border)palette.FindName("PaletteSurface")).Background, blackFace),
                "Turning extraction off updates open Settings, Workspace and command palette immediately");
            vm.Settings.AlbumBackdrop = true;
            vm.ApplySettings();
            await Task.Delay(80);
            face = vm.IslandFaceBrush;
            check(face is DrawingBrush && ReferenceEquals(((Border)settingsWindow.FindName("GraphiteSettingsShell")).Background, face) &&
                ReferenceEquals(workspace.Background, face) && ReferenceEquals(((Border)palette.FindName("PaletteSurface")).Background, face),
                "Turning extraction on updates the open surfaces to the current album");
            var screenshot = new ScreenshotPreview(_ => { }) { Opacity = 0, ShowActivated = false };
            try
            {
                screenshot.PresentInline(window, window.PaletteWorkArea);
                var card = (Border)typeof(ScreenshotPreview).GetField("_card", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(screenshot)!;
                check(ReferenceEquals(card.Background, face), "Screenshot preview follows the current face material");
            }
            finally { screenshot.Close(); }
        }
        finally { palette.Close(); workspace.Close(); settingsWindow.Close(); }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, null,
            new byte[] { 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255 }, 8)));
        using var otherCover = new MemoryStream(); encoder.Save(otherCover);
        mediaChange.Invoke(vm, [null, new MediaInfo { Title = "Another track", SourceAppName = "Fixture",
            PlaybackState = MediaPlaybackState.Playing, Artwork = otherCover.ToArray() }]);
        await Task.Delay(80);
        check(!ReferenceEquals(face, vm.IslandFaceBrush) && ReferenceEquals(banner.Background, vm.IslandFaceBrush) &&
            ReferenceEquals(window.NotifBanner.RevealFill, vm.IslandFaceBrush),
            "Changing albums refreshes every face instead of retaining the previous cover colors");

        vm.Settings.ShowMedia = false;
        vm.ApplySettings();
        check(vm.AlbumBackdropEnabled && vm.IslandFaceBrush is DrawingBrush,
            "An active album continues to color activity faces when the media display is hidden");
        var intensity = vm.Settings.AlbumBackdropIntensity;
        vm.Settings.AlbumBackdropIntensity = 0;
        vm.ApplySettings();
        check(ReferenceEquals(vm.IslandFaceBrush, vm.IslandSurfaceBrush), "Zero album intensity falls back to the selected theme");
        vm.Settings.AlbumBackdropIntensity = intensity;
        vm.Settings.AlbumBackdrop = false;
        vm.Settings.Theme = ThemeMode.Light;
        vm.ApplySettings();
        check(ReferenceEquals(vm.IslandFaceBrush, vm.IslandSurfaceBrush) && vm.IslandFaceBrush is SolidColorBrush { Color.R: > 220, Color.G: > 220, Color.B: > 220 },
            "With extraction off, non-OLED surfaces follow the selected theme");
        mediaChange.Invoke(vm, [null, MediaInfo.Empty]);
        vm.Settings.AlbumBackdrop = true;
        vm.ApplySettings();
        check(!vm.AlbumBackdropEnabled && ReferenceEquals(vm.IslandFaceBrush, vm.IslandSurfaceBrush),
            "Missing artwork falls back to the selected theme");
    }
}
