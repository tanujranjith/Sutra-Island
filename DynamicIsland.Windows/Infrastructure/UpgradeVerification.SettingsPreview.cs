using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using CheckBox = System.Windows.Controls.CheckBox;
using RadioButton = System.Windows.Controls.RadioButton;
using Slider = System.Windows.Controls.Slider;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static void ClickPreviewControl(FrameworkElement host, string name)
    {
        var button = (ButtonBase)host.FindName(name);
        if (!button.IsVisible || !button.IsEnabled)
            throw new InvalidOperationException($"Preview control {name} is unavailable.");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static async Task VerifySettingsPreviewAsync(SettingsWindow editor, SettingsViewModel preferences,
        IslandViewModel vm, IslandWindow island, Action<bool, string> check, string output)
    {
        async Task Layout() => await editor.Dispatcher.InvokeAsync(editor.UpdateLayout, DispatcherPriority.ApplicationIdle);
        void Click(string name) => ClickPreviewControl(editor, name);
        var compact = editor.CompactPlayer;
        var expanded = editor.ExpandedPlayer;
        var mini = (NotchBorder)compact.FindName("PreviewPill");
        var deck = (NotchBorder)expanded.FindName("PreviewPill");
        var miniBody = (FrameworkElement)compact.FindName("CompactPreviewContent");
        var deckBody = (FrameworkElement)expanded.FindName("ExpandedPreviewContent");
        var dashboard = (FrameworkElement)expanded.FindName("PreviewDashboard");
        var original = (preferences.IslandWidth, preferences.IslandHeight, preferences.ShowRamInCompact,
            preferences.AlbumBackdrop, vm.Settings.AnimationIntensity, editor.Width);
        try
        {
            if (editor.ShowPreviewButton.IsVisible) Click("ShowPreviewButton");
            Click("CompactPreviewButton");
            await Layout();
            await WaitForSutraAsync(() => miniBody.IsVisible && Math.Abs(mini.Width - island.GlassShell.Width) < .01);
            check(editor.PreviewPane.IsVisible && miniBody.IsVisible && !deckBody.IsVisible &&
                Math.Abs(mini.Height - island.GlassShell.Height) < .01, "Compact preview matches the live pill's logical dimensions");
            Click("ExpandedPreviewButton");
            await Task.Delay(45);
            Click("CompactPreviewButton");
            await Task.Delay(230);
            await WaitForSutraAsync(() => miniBody.IsVisible && !deckBody.IsVisible &&
                miniBody.Opacity == 1 && editor.CompactSurface.Opacity == 1 &&
                editor.CompactSurface.RenderTransform.Value.IsIdentity && Math.Abs(mini.Width - original.IslandWidth) < .01);
            check(!expanded.IsVisible, "Reversing a preview switch restores just the compact foreground");

            preferences.AnimationIntensity = AnimationIntensity.Reduced;
            await Layout();
            Click("ExpandedPreviewButton");
            check(deckBody.IsVisible && !miniBody.IsVisible && editor.ExpandedSurface.Opacity == 1 && deckBody.Opacity == 1 &&
                !editor.ExpandedSurface.HasAnimatedProperties && !editor.ExpandedSurface.RenderTransform.HasAnimatedProperties,
                "Reduced motion switches to the expanded preview immediately");
            Click("ComparePreviewButton");
            await Layout();
            check(miniBody.IsVisible && deckBody.IsVisible && dashboard.IsVisible &&
                ReferenceEquals(miniBody.DataContext, vm) && ReferenceEquals(dashboard.DataContext, vm) &&
                compact.ActualWidth > 0 && expanded.ActualWidth > 0 && compact.ActualHeight > 0 && expanded.ActualHeight > 0,
                "Compare displays both live players using the same Island data");
            var metrics = island.Metrics();
            check(Math.Abs(deck.Width - metrics.eW) < 1 && deck.Height + 1 >= metrics.eH,
                "Expanded preview honors the available work area and dashboard minimum height");
            var ramFields = VisualDescendants(miniBody).OfType<FrameworkElement>()
                .Where(x => x.GetBindingExpression(UIElement.VisibilityProperty)?.ParentBinding.Path?.Path == nameof(IslandViewModel.ShowCompactRam)).ToArray();
            check(ramFields.Length > 0 && ramFields.All(field => !field.IsVisible),
                "Compact preview initially hides the optional RAM lane");
            var ramToggles = FeatureLogicalDescendants(editor).OfType<CheckBox>()
                .Where(x => x.GetBindingExpression(ToggleButton.IsCheckedProperty)?.ParentBinding.Path?.Path == nameof(SettingsViewModel.ShowRamInCompact))
                .ToArray();
            preferences.IslandWidth = 316;
            preferences.IslandHeight = 48;
            ramToggles.Single(x => x.IsVisible).SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            await Layout();
            check(mini.Width == 316 && mini.Height == 48 && island.GlassShell.Width == mini.Width &&
                island.GlassShell.Height == mini.Height && ramFields.Any(field => field.IsVisible) &&
                ramToggles.Length >= 2 && ramToggles.All(toggle => toggle.IsChecked == true) &&
                editor.CompactDimensions.Text.Contains("316 × 48", StringComparison.Ordinal) &&
                Math.Abs(deck.Width - metrics.eW) < 1, "Live compact edits update the preview and Island independently of the expanded size");
            await CaptureSutraAsync(editor, output, "settings-preview-compare");

            var section = preferences.SelectedSectionKey;
            var offset = editor.SettingsContentScroller.VerticalOffset;
            Click("CollapsePreviewButton");
            await Layout();
            check(!editor.PreviewPane.IsVisible && !compact.IsVisible && !expanded.IsVisible && editor.ShowPreviewButton.IsVisible &&
                editor.PreviewColumn.ActualWidth < 1 && preferences.SelectedSectionKey == section,
                "Collapsing preview hides both players and gives their column back to the selected page");
            Click("ShowPreviewButton");
            await Layout();
            check(miniBody.IsVisible && deckBody.IsVisible && preferences.SelectedSectionKey == section &&
                Math.Abs(editor.SettingsContentScroller.VerticalOffset - Math.Min(offset, editor.SettingsContentScroller.ScrollableHeight)) < 2,
                "Reopening Compare restores the selected page and scroll position");

            await VerifyDesktopPreviewAsync(editor, vm, false, check);
            await Layout();
            await VerifyDesktopPreviewAsync(editor, vm, true, check);
            await Layout();
            check(miniBody.IsVisible && deckBody.IsVisible && mini.Width == 288 && mini.Height == 50 &&
                !vm.ShowCompactRam && ramFields.All(field => !field.IsVisible) && ramToggles.All(toggle => toggle.IsChecked == false),
                "Desktop edits remain visible in both linked Settings previews after returning");
            editor.Width = Math.Min(editor.ActualWidth, Math.Max(editor.MinWidth, 890));
            await Layout();
            check((editor.ActualWidth >= 1000 || editor.PreviewColumn.ActualWidth < 1) &&
                editor.PreferencesPane.IsVisible && editor.PreviewPane.IsVisible && compact.IsVisible && expanded.IsVisible,
                "Compare remains accessible when preview moves above narrow preferences");
            await CaptureSutraAsync(editor, output, "small-preview");
            Click("CompactPreviewButton");
        }
        finally
        {
            editor.Width = original.Width;
            preferences.IslandWidth = original.IslandWidth;
            preferences.IslandHeight = original.IslandHeight;
            preferences.ShowRamInCompact = original.ShowRamInCompact;
            preferences.AlbumBackdrop = original.AlbumBackdrop;
            preferences.AnimationIntensity = original.AnimationIntensity;
            await Layout();
        }
    }

    private static async Task VerifyDesktopPreviewAsync(SettingsWindow editor, IslandViewModel vm,
        bool expanded, Action<bool, string> check)
    {
        // ShowDialog pumps a nested dispatcher. Run inside it, always closing the fixture on failure.
        var inspect = editor.Dispatcher.InvokeAsync<Task>(async () =>
        {
            var desktop = System.Windows.Application.Current.Windows.OfType<DesktopPreviewWindow>().FirstOrDefault()
                ?? throw new InvalidOperationException("The desktop preview was not opened.");
            try
            {
                desktop.Opacity = 0;
                async Task Layout() => await desktop.Dispatcher.InvokeAsync(desktop.UpdateLayout, DispatcherPriority.ApplicationIdle);
                await Layout();
                var player = (PreviewPlayer)desktop.FindName("Player");
                var content = (FrameworkElement)player.FindName(expanded ? "ExpandedPreviewContent" : "CompactPreviewContent");
                check(desktop.Owner == editor && desktop.IsExpanded == expanded && content.IsVisible &&
                    ReferenceEquals(content.DataContext, vm), "Desktop preview opens the requested live player in an owned window");
                if (expanded) return;

                ((Slider)desktop.FindName("CompactWidth")).SetCurrentValue(RangeBase.ValueProperty, 288d);
                ((Slider)desktop.FindName("CompactHeight")).SetCurrentValue(RangeBase.ValueProperty, 50d);
                ((CheckBox)desktop.FindName("ShowRam")).SetCurrentValue(ToggleButton.IsCheckedProperty, false);
                var album = (CheckBox)desktop.FindName("AlbumBackdrop");
                var backdrop = !vm.Settings.AlbumBackdrop;
                album.SetCurrentValue(ToggleButton.IsCheckedProperty, backdrop);
                await Layout();
                var pill = (NotchBorder)player.FindName("PreviewPill");
                check(pill.Width == 288 && pill.Height == 50 && !vm.ShowCompactRam && vm.Settings.AlbumBackdrop == backdrop,
                    "Desktop controls change the live dimensions, RAM and album backdrop preferences");
                ((RadioButton)desktop.FindName("ExpandedMode")).SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                await Layout();
                check(desktop.IsExpanded && ((FrameworkElement)player.FindName("PreviewDashboard")).IsVisible,
                    "Desktop mode switches reuse the live expanded dashboard");
                ClickPreviewControl(desktop, "HideControlsButton");
                await Layout();
                check(!((FrameworkElement)desktop.FindName("ControlDrawer")).IsVisible,
                    "Desktop preview can hide the adjustment drawer");
                ClickPreviewControl(desktop, "ShowControlsButton");
                await Layout();
                check(((FrameworkElement)desktop.FindName("ControlDrawer")).IsVisible,
                    "Desktop preview can restore the adjustment drawer");
                ClickPreviewControl(desktop, "DoneButton");
                check(!desktop.IsVisible, "Done immediately returns to Settings with reduced motion");
            }
            finally { if (desktop.IsVisible) desktop.Close(); }
        }, DispatcherPriority.ApplicationIdle);
        try { ClickPreviewControl(editor, expanded ? "DesktopExpandedButton" : "DesktopCompactButton"); }
        catch { inspect.Abort(); throw; }
        await inspect.Task.Unwrap();
    }
}
