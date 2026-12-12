using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyUpdateConfirmationAsync(IslandWindow window, IslandViewModel vm,
        Action<bool, string> check, string output, string scenario)
    {
        var reduced = scenario == "reduced";
        vm.Settings.IslandWidth = 173;
        vm.Settings.IslandHeight = 38;
        vm.Settings.IslandCornerRadius = 18;
        vm.Settings.AnimationIntensity = reduced ? AnimationIntensity.Reduced : AnimationIntensity.Expressive;
        vm.Settings.IslandOpeningSpeedPercent = 150;
        vm.ApplySettings();
        window.Show();
        var version = IslandUpdateService.CurrentVersion.ToString(3);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var run = window.ShowUpdateConfirmationAsync(version);
        var overlay = window.UpdateConfirmation;
        await WaitForSutraAsync(() => overlay.IsVisible || run.IsCompleted);
        check(overlay.IsVisible && !overlay.IsHitTestVisible && elapsed.ElapsedMilliseconds < 600,
            $"Confirmation starts at first layout without blocking input ({elapsed.ElapsedMilliseconds} ms)");
        if (scenario == "interrupt")
        {
            var opening = window.UpdateConfirmationOpening;
            check(!opening.IsCompleted, "Palette warm-up waits for the opening animation");
            window.SetSettingsWindowOpen(true);
            await Task.WhenAll(opening, run).WaitAsync(TimeSpan.FromSeconds(1));
            check(await run && !overlay.IsVisible && vm.IsCompact,
                "Settings cancels the reveal, releases startup work and avoids a second notification");
            return;
        }
        if (reduced)
            check(overlay.Opacity == 1 && window.UpdateConfirmationContent.Opacity == 1 && window.UpdateConfirmationCheck.StrokeDashOffset == 0,
                "Reduced motion shows the completed confirmation immediately");
        await WaitForSutraAsync(() => window.UpdateConfirmationCheck.StrokeDashOffset == 0 && window.UpdateConfirmationContent.Opacity == 1);
        check(window.UpdateConfirmationVersion.Text.EndsWith(version) && overlay.Opacity == 1 && elapsed.ElapsedMilliseconds < 850,
            $"Version and check are fully visible ({elapsed.ElapsedMilliseconds} ms, configured opening {window.MainIslandMorphDuration(true).TotalMilliseconds:F0} ms)");
        await CaptureSutraAsync(window, output, "update-confirmation");
        await window.UpdateConfirmationOpening.WaitAsync(TimeSpan.FromSeconds(1));
        check(!run.IsCompleted && overlay.IsVisible, "Palette can warm up during the reading pause");
        check(await run.WaitAsync(TimeSpan.FromSeconds(5)), "Confirmation displayed successfully");
        check(reduced ? elapsed.ElapsedMilliseconds >= 3100 : elapsed.ElapsedMilliseconds is >= 1800 and < 3200,
            $"Confirmation finishes on time ({elapsed.ElapsedMilliseconds} ms)");
        check(!overlay.IsVisible && vm.IsCompact && window.GlassShell.ActualWidth == 173 && window.GlassShell.ActualHeight == 38,
            "Returns to the original compact island with no lingering overlay");
        check(!await window.ShowUpdateConfirmationAsync(version), "Confirmation does not replay on a duplicate event");
    }

    private static async Task VerifyUpdateProgressAsync(IslandWindow window, SettingsWindow editor,
        IslandViewModel vm, Action<bool, string> check, string output)
    {
        var settings = vm.Settings;
        var original = (settings.IslandWidth, settings.AnimationIntensity, settings.TopNotchMode);
        var shell = window.GlassShell;
        var meter = window.UpdateMeter;
        var current = IslandUpdateService.CurrentVersion;
        var next = new Version(current.Major, current.Minor, current.Build + 1);
        var update = new IslandUpdate(next, new Uri("https://example.invalid/fixture"), 100, new byte[32]);
        async Task Idle() => await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        void CapturePill(string name)
        {
            var bitmap = new RenderTargetBitmap((int)shell.ActualWidth * 2, (int)shell.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawRectangle(new VisualBrush(shell) { Stretch = Stretch.Fill }, null, new Rect(shell.RenderSize));
            bitmap.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png"));
            png.Save(file);
        }

        // Simulate a busy UI thread in this isolated preview only. The next rendered
        // frame must catch up with the clock instead of replaying missed frames.
        settings.AnimationIntensity = AnimationIntensity.Expressive;
        var compactWidth = shell.ActualWidth;
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        vm.IsExpanded = true;
        var target = shell.Width;
        await WaitForSutraAsync(() => shell.VisibleSize.Width > compactWidth);
        Thread.Sleep(110);
        var frame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnFrame(object? sender, EventArgs args) => frame.TrySetResult();
        CompositionTarget.Rendering += OnFrame;
        try { await frame.Task.WaitAsync(TimeSpan.FromSeconds(4)); }
        finally { CompositionTarget.Rendering -= OnFrame; }
        var fraction = (shell.VisibleSize.Width - compactWidth) / (target - compactWidth);
        check(fraction >= .67 && fraction <= 1.001 && window.ExpandedContent.RenderTransform.Value.IsIdentity,
            $"Island catches up after a delayed frame with stationary text ({fraction:P0} at {elapsed.ElapsedMilliseconds} ms)");
        await WaitForSutraAsync(() => shell.UseLayoutRounding);
        check(shell.VisibleSize.Width == target, $"Expansion reaches full width after a stall ({elapsed.ElapsedMilliseconds} ms)");
        editor.Hide();
        for (var i = 0; i < 3; i++)
        {
            if (i == 1) editor.Present(view => view.OpenSearch("check for updates"));
            else editor.Present(view => view.OpenAppUpdates());
            check(editor.AdvancedPage.IsVisible && !DependencyPropertyHelper.GetValueSource(editor, UIElement.OpacityProperty).IsAnimated
                && !editor.SectionSurface.HasAnimatedProperties && !editor.SectionSurface.RenderTransform.HasAnimatedProperties,
                "Settings opens directly on its destination without a whole-window or page fade");
            await Idle();
            check(editor.GraphiteSettingsShell.Clip is RectangleGeometry clip && clip.Rect.Size == editor.GraphiteSettingsShell.RenderSize
                && (editor.ActualWidth >= 1060 || editor.PreviewColumn.Width.Value == 0),
                "Reopening Settings keeps its rounded outline and fitted columns");
            if (i < 2)
            {
                editor.OpenQSettings();
                var page = editor.SectionSurface;
                check(page.HasAnimatedProperties && page.RenderTransform.HasAnimatedProperties,
                    "Switching pages inside Settings still has a transition");
                // BeginAnimation attaches the clocks now. Their first values arrive on a render tick.
                await WaitForSutraAsync(() => page.Opacity < 1 && page.RenderTransform.Value.OffsetY > 0);
                editor.Hide();
                check(!page.HasAnimatedProperties && !page.RenderTransform.HasAnimatedProperties &&
                    page.Opacity == 1 && page.RenderTransform.Value.IsIdentity,
                    "Closing mid-transition clears the cached page offset and opacity");
            }
        }
        window.SetSettingsWindowOpen(true);
        vm.KeepExpanded = true;
        window.ApplySettings();
        await Idle();
        IProgress<int>? sender = null;
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var download = editor.PrepareIslandUpdateAsync(update, (_, progress) =>
        {
            sender = progress;
            return stopped.Task;
        });
        sender!.Report(37);
        await WaitForSutraAsync(() => shell.UseLayoutRounding && meter.IsVisible && meter.Value == 37);
        await Idle();
        check(vm.IsCompact && shell.ActualWidth == 173 && shell.ActualHeight == 38 && !window.CompactContent.IsVisible
            && !window.StatsCompactContent.IsVisible, "Update takes the compact slot while Settings is open");
        check(window.UpdatePercent.Text == "37%" && editor.SettingsUpdateMeter.Value == 37 &&
            editor.IslandUpdateStatus.Text.Contains("37%") && editor.SettingsUpdateMeter.IsVisible,
            "Settings and the compact island show the same download percentage");
        var fill = (FrameworkElement)meter.Template.FindName("PART_Indicator", meter);
        check(meter.ActualWidth > 90 && Math.Abs(fill.ActualWidth - .37 * meter.ActualWidth) <= 1,
            "The painted track advances in proportion to downloaded bytes");
        CapturePill("update-pill-37");
        await CaptureSutraAsync(editor, output, "update-settings-37");
        vm.IsExpanded = true;
        await WaitForSutraAsync(() => shell.UseLayoutRounding && window.GraphiteDeck.HeaderUpdate.IsVisible);
        sender.Report(64);
        await Idle();
        check(window.GraphiteDeck.HeaderUpdateMeter.Value == 64 && !window.GraphiteDeck.MediaSubtitle.IsVisible,
            "Opening the media deck keeps update progress in the header");
        await CaptureSutraAsync(window, output, "update-expanded");
        editor.Hide();
        window.SetSettingsWindowOpen(false);
        vm.KeepExpanded = false;
        settings.IslandWidth = 72;
        settings.TopNotchMode = true;
        settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.IsExpanded = false;
        vm.ApplySettings(); window.ApplySettings();
        sender.Report(99);
        await Idle();
        check(meter.Value == 99 && !meter.HasAnimatedProperties && window.UpdatePercent.Text == "99%" &&
            shell.ActualWidth >= 168 && settings.IslandWidth == 72, "Update stays readable after hiding Settings without changing a tiny preset");
        CapturePill("update-notch-99");
        sender.Report(100);
        await Idle();
        check(window.UpdateStageLabel.Text == "Verifying" && meter.Value == 100 && window.UpdatePercent.Text.Length == 0,
            "Finishing a download shows verification before restart");
        stopped.SetException(new IOException("Fixture download interrupted"));
        try { await download; }
        catch (IOException) { }
        sender.Report(75);
        await Idle();
        check(!meter.IsVisible && !editor.SettingsUpdateMeter.IsVisible && shell.ActualWidth == 72 && window.CompactContent.IsVisible,
            "Failure restores compact controls and late progress cannot resurrect the meter");

        (settings.IslandWidth, settings.AnimationIntensity, settings.TopNotchMode) = original;
        editor.Show();
        window.SetSettingsWindowOpen(true);
        vm.KeepExpanded = true;
        vm.ApplySettings(); window.ApplySettings();
        await editor.PrepareIslandUpdateAsync(update, (_, progress) => { progress.Report(5); return Task.CompletedTask; });
        await WaitForSutraAsync(() => shell.UseLayoutRounding);
        await Idle();
        check(meter.IsVisible && meter.Value == 100 && window.UpdateStageLabel.Text == "Restarting"
            && editor.IslandUpdateStatus.Text.Contains("Restarting"), "Restart handoff wins over delayed progress");
        CapturePill("update-restart");
        window.EndUpdateProgress();
        check(vm.IsExpanded, "Ending an update restores a previously open dashboard");
        window.SetSettingsWindowOpen(false);
        vm.KeepExpanded = false;
        vm.IsExpanded = false;
        window.ApplySettings();
        await WaitForSutraAsync(() => shell.UseLayoutRounding);
    }
}
