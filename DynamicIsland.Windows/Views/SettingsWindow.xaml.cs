using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.ComponentModel;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

public partial class SettingsWindow : Window
{
    private void GraphiteHeader_Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }

    private void SettingsNavigation_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        // The wheel is for reading the current page. Short windows still let
        // people reach every tab via the scrollbar or keyboard focus.
        var page = SettingsContentScroller;
        var lines = SystemParameters.WheelScrollLines;
        var step = lines < 0 ? page.ViewportHeight : lines * 16d;
        if (page.ScrollableHeight > 0 && step > 0)
            page.ScrollToVerticalOffset(Math.Clamp(page.VerticalOffset - e.Delta / 120d * step, 0, page.ScrollableHeight));
        e.Handled = true;
    }
    private readonly IslandViewModel _islandViewModel;
    private readonly IslandWindow _islandWindow;
    private bool _previewExpanded;
    private int _previewGeneration;
    private string? _currentSection;
    private bool _previewPaneCollapsed;
    private bool _inlinePreview;
    private bool _showInlinePreview;
    private readonly Dictionary<string, (string Section, FrameworkElement Control)> _settingTargets = new(StringComparer.OrdinalIgnoreCase);
    private Action? _clearSearchHighlight;
    private IslandUpdate? _availableUpdate;

    public event EventHandler? OpenTimerRequested;

    private async void OpenWalkthrough_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is not App app) return;
        Hide(); // Keep the real island unobstructed and interactive during the guide.
        try { await app.ShowWelcomeAsync(); }
        finally { if (!app.IsShuttingDown && !Dispatcher.HasShutdownStarted) { Show(); Activate(); } }
    }

    public SettingsWindow(SettingsViewModel settingsViewModel, IslandViewModel islandViewModel, IslandWindow islandWindow)
    {
        InitializeComponent();
        IslandUpdateVersion.Text = $"Installed version {IslandUpdateService.CurrentVersion.ToString(3)}";

        // The desktop may offer fewer logical pixels at high display scaling.
        // Keep normal three-column sizing on larger monitors.
        var work = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, Math.Max(1, work.Width - 16));
        MinHeight = Math.Min(MinHeight, Math.Max(1, work.Height - 16));
        Width = Math.Min(Width, Math.Max(1, work.Width - 16));
        Height = Math.Min(Height, Math.Max(1, work.Height - 16));
        // Lay out the final columns before Windows can paint the first layered frame.
        UpdateWorkspaceLayout(Width, Height);
        SizeChanged += (_, args) => UpdateWorkspaceLayout(args.NewSize.Width, args.NewSize.Height);
        GraphiteSettingsShell.SizeChanged += (_, _) => GraphiteSettingsShell.Clip =
            new RectangleGeometry(new Rect(0, 0, GraphiteSettingsShell.ActualWidth, GraphiteSettingsShell.ActualHeight), 25, 25);
        _islandViewModel = islandViewModel;
        _islandWindow = islandWindow;
        ExpandedPreviewSurface.Fill = new VisualBrush(_islandWindow.ExpandedPreviewVisual)
        { Stretch = Stretch.Fill };
        _islandWindow.ExpandedPreviewVisual.SizeChanged += ExpandedPreviewVisual_SizeChanged;
        Closed += (_, _) => _islandWindow.ExpandedPreviewVisual.SizeChanged -= ExpandedPreviewVisual_SizeChanged;
        DataContext = settingsViewModel;
        settingsViewModel.PropertyChanged += SettingsOnPropertyChanged;
        Closed += (_, _) => settingsViewModel.PropertyChanged -= SettingsOnPropertyChanged;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                if (_currentSection == "q") settingsViewModel.RefreshAvailableModels();
                return;
            }
            // The same window is reused. Never reopen on a partially faded page.
            SettlePresentation();
            _clearSearchHighlight?.Invoke();
            QApiKeyBox.Clear();
            settingsViewModel.CancelWakeTraining();
        };
        PreviewIslandData.DataContext = islandViewModel;
        PreviewIslandData.SizeChanged += PreviewIslandData_SizeChanged;
        Closed += (_, _) => PreviewIslandData.SizeChanged -= PreviewIslandData_SizeChanged;
        _islandViewModel.PropertyChanged += IslandPreviewOnPropertyChanged;
        Closed += (_, _) => _islandViewModel.PropertyChanged -= IslandPreviewOnPropertyChanged;
        FlowPage.DataContext = (System.Windows.Application.Current as App)?.FlowSettings;
        SetPreviewExpanded(false, animate: false);
        ShowSection("content");
        UpdateNavigationFilter(string.Empty);
    }

    internal void Present(Action<SettingsWindow>? navigate)
    {
        // Keep the top-level window opaque on every frame. In particular, do not
        // show a cached full-brightness frame and then fade it back up from 30%.
        if (!IsVisible && DataContext is SettingsViewModel settings)
        {
            settings.RefreshQProviderControls();
            settings.RefreshRuntimePreferences();
            settings.RefreshPositionControls();
        }
        navigate?.Invoke(this);
        if (!IsVisible)
        {
            Show();
            RevealSelectedTab();
        }
        if (!IsActive && ShowActivated) Activate();
    }

    private async void IslandUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is not App app || app.IsShuttingDown) return;

        var update = _availableUpdate;
        IslandUpdateButton.IsEnabled = false;
        try
        {
            if (update is null)
            {
                IslandUpdateStatus.Text = "Checking for updates…";
                SetUpdateResult(await IslandUpdateService.CheckAsync());
                return;
            }

            await PrepareIslandUpdateAsync(update, IslandUpdateService.PrepareRestartAsync);
            app.RestartForUpdate();
        }
        catch (UnauthorizedAccessException)
        {
            IslandUpdateStatus.Text = "Windows blocked changes to Island's folder. Try running Island from a folder you can write to.";
        }
        catch (Exception ex)
        {
            _availableUpdate = null;
            var reason = ex is InvalidDataException or UpdateHandoffException ? ex.Message : "Try again in a moment.";
            var action = update is null ? "check for updates" : "install the update";
            IslandUpdateStatus.Text = $"Couldn't {action}. {reason}";
            app.LogUpdateFailure(ex);
        }
        finally
        {
            RefreshUpdateButton();
            IslandUpdateButton.IsEnabled = !app.IsShuttingDown;
        }
    }

    internal async Task PrepareIslandUpdateAsync(IslandUpdate update, Func<IslandUpdate, IProgress<int>, Task> prepare)
    {
        // Progress<T> posts to the UI dispatcher. Ignore queued packets after an error
        // or handoff so they cannot overwrite the final status or a later attempt.
        var receiving = true;
        void Report(int percent)
        {
            if (!receiving) return;
            SettingsUpdateMeter.Value = percent;
            IslandUpdateStatus.Text = percent < 100 ? $"Downloading update… {percent}%" : "Verifying update…";
            _islandWindow.ReportUpdateProgress(percent);
        }

        try
        {
            _islandWindow.BeginUpdateProgress(update.Version);
            SettingsUpdateMeter.Visibility = Visibility.Visible;
            SettingsUpdateMeter.Value = 0;
            IslandUpdateStatus.Text = "Downloading update… 0%";
            await prepare(update, new Progress<int>(Report));
            receiving = false;
            IslandUpdateStatus.Text = "Restarting Island…";
            SettingsUpdateMeter.Value = 100;
            _islandWindow.ReportUpdateProgress(100, restarting: true);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
        }
        catch
        {
            receiving = false;
            SettingsUpdateMeter.Visibility = Visibility.Collapsed;
            _islandWindow.EndUpdateProgress();
            throw;
        }
    }

    internal void ShowAvailableUpdate(IslandUpdate? update)
    {
        if (!IslandUpdateButton.IsEnabled || (update is null && _availableUpdate is null)) return;

        SetUpdateResult(update);
        RefreshUpdateButton();
    }

    private void SetUpdateResult(IslandUpdate? update)
    {
        _availableUpdate = update;
        IslandUpdateStatus.Text = update is { } latest
            ? $"Version {latest.Version.ToString(3)} is available. Island will restart after installing."
            : "You're up to date.";
    }

    private void RefreshUpdateButton() =>
        IslandUpdateButton.Content = _availableUpdate is null ? "Check for updates" : "Update and restart";

    private void SettingsSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox { IsVisible: true } toggle ||
            toggle.Template.FindName("Thumb", toggle) is not FrameworkElement thumb) return;
        if (thumb.RenderTransform is not TranslateTransform shift || shift.IsFrozen)
            thumb.RenderTransform = shift = new TranslateTransform();
        if (_islandViewModel.IsReducedMotion)
        {
            shift.BeginAnimation(TranslateTransform.XProperty, null);
            return;
        }

        // The template has already committed the new alignment. Offset from the
        // last visible position, including a prior transition reversed mid-click.
        var from = shift.X + (toggle.IsChecked == true ? -14 : 14);
        var duration = _islandViewModel.Settings.AnimationIntensity == Models.AnimationIntensity.Expressive ? 185 : 130;
        shift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(duration))
            {
                EasingFunction = IslandWindow.IslandMorphEase(true),
                FillBehavior = FillBehavior.Stop
            });
    }

    private void UpdateWorkspaceLayout(double width, double height)
    {
        _inlinePreview = width < 1060;
        if (!_inlinePreview) _showInlinePreview = false;
        var compact = width < 800;
        var shortWindow = height < 650;
        NavigationColumn.Width = new GridLength(compact ? 196 : 216);
        NavigationLayout.Margin = shortWindow ? new Thickness(10, 10, 10, 9) : new Thickness(12, 24, 12, 17);
        SearchField.Margin = shortWindow ? new Thickness(0, 10, 0, 6) : new Thickness(0, 20, 0, 13);
        var inset = compact ? 14 : 41;
        PreferencesBar.Padding = new Thickness(inset, 0, Math.Max(inset, 48), 0);
        SettingsContentScroller.Padding = new Thickness(inset, 6, inset, 30);
        WakeTrainingMascot.Width = WakeTrainingMascot.Height = shortWindow ? 90 : 180;
        PreviewFooter.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        PreviewIslandData.Height = PreviewBackdrop.Height = Math.Clamp(height - 236, 86, 285);
        UpdatePreviewPane();
    }

    private void UpdatePreviewPane()
    {
        var visible = _inlinePreview ? _showInlinePreview : !_previewPaneCollapsed;
        // The inline preview occupies the same grid cell, leaving navigation accessible
        // and preserving the scroll position and focus targets of the settings page.
        Grid.SetColumn(PreviewPane, _inlinePreview ? 1 : 2);
        Grid.SetColumn(SettingsClose, !_inlinePreview && visible ? 2 : 1);
        PreferencesPane.Visibility = _showInlinePreview ? Visibility.Hidden : Visibility.Visible;
        PreviewPane.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PreviewColumn.Width = new GridLength(!_inlinePreview && visible ? 307 : 0);
        ShowPreviewButton.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        CollapsePreviewButton.Content = _inlinePreview ? "Back to settings" : "Collapse preview";
    }

    private void TogglePreviewPane_Click(object sender, RoutedEventArgs e)
    {
        if (_inlinePreview) _showInlinePreview = !_showInlinePreview;
        else _previewPaneCollapsed = !_previewPaneCollapsed;
        UpdatePreviewPane();
        if (PreviewPane.Visibility == Visibility.Visible)
        {
            SurfaceMotion.Enter(PreviewPane, _islandViewModel.Settings.AnimationIntensity, 9, 0);
            if (_inlinePreview) (_previewExpanded ? ExpandedPreviewButton : CompactPreviewButton).Focus();
        }
        else ShowPreviewButton.Focus();
    }

    private void CompactPreview_Click(object sender, RoutedEventArgs e)
    {
        SetPreviewExpanded(false, animate: true);
    }

    private void ExpandedPreview_Click(object sender, RoutedEventArgs e)
    {
        SetPreviewExpanded(true, animate: true);
    }

    private void SetPreviewExpanded(bool expanded, bool animate)
    {
        if (_previewExpanded == expanded && animate) return;
        _previewExpanded = expanded;
        var generation = ++_previewGeneration;
        animate &= !_islandViewModel.IsReducedMotion && IsVisible;

        CompactPreviewButton.Background = expanded ? System.Windows.Media.Brushes.Transparent : BrushFrom("#3A3A3C");
        ExpandedPreviewButton.Background = expanded ? BrushFrom("#3A3A3C") : System.Windows.Media.Brushes.Transparent;
        CompactPreviewButton.Foreground = expanded ? BrushFrom("#98989D") : System.Windows.Media.Brushes.White;
        ExpandedPreviewButton.Foreground = expanded ? System.Windows.Media.Brushes.White : BrushFrom("#98989D");

        if (!animate)
        {
            var (width, height) = PreviewSize(expanded);
            PreviewPill.BeginAnimation(WidthProperty, null);
            PreviewPill.BeginAnimation(HeightProperty, null);
            PreviewPill.Width = width;
            PreviewPill.Height = height;
            CompactPreviewContent.BeginAnimation(OpacityProperty, null);
            ExpandedPreviewContent.BeginAnimation(OpacityProperty, null);
            CompactPreviewContent.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
            ExpandedPreviewContent.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            CompactPreviewContent.Opacity = expanded ? 0 : 1;
            ExpandedPreviewContent.Opacity = expanded ? 1 : 0;
            return;
        }

        var (targetWidth, targetHeight) = PreviewSize(expanded);
        var (oppositeWidth, _) = PreviewSize(!expanded);
        var duration = Infrastructure.IslandMotion.Retarget(_islandWindow.MainIslandMorphDuration(expanded),
            Math.Abs(targetWidth - PreviewPill.Width), Math.Abs(targetWidth - oppositeWidth));
        var ease = IslandWindow.IslandMorphEase(expanded);
        void Resize(DependencyProperty property, double target)
        {
            var current = (double)PreviewPill.GetValue(property);
            PreviewPill.SetCurrentValue(property, target);
            PreviewPill.BeginAnimation(property, new DoubleAnimation(current, target, duration)
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }
        Resize(WidthProperty, targetWidth);
        Resize(HeightProperty, targetHeight);

        var showing = expanded ? ExpandedPreviewContent : CompactPreviewContent;
        var hiding = expanded ? CompactPreviewContent : ExpandedPreviewContent;
        var fromShowing = showing.Opacity;
        var fromHiding = hiding.Opacity;
        showing.Visibility = Visibility.Visible;
        showing.Opacity = 1;
        hiding.Opacity = 0;
        var fadeOut = new DoubleAnimation(fromHiding, 0, duration * .45)
            { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        fadeOut.Completed += (_, _) => { if (generation == _previewGeneration) hiding.Visibility = Visibility.Collapsed; };
        hiding.BeginAnimation(OpacityProperty, fadeOut);
        showing.BeginAnimation(OpacityProperty, new DoubleAnimation(fromShowing, 1, duration * .9)
            { EasingFunction = IslandWindow.IslandMorphEase(false), FillBehavior = FillBehavior.Stop });
    }

    private (double Width, double Height) PreviewSize(bool expanded)
    {
        if (!expanded)
            return (_islandViewModel.PreviewIslandWidth, _islandViewModel.PreviewIslandHeight);

        var source = _islandWindow.ExpandedPreviewVisual;
        var width = source.ActualWidth > 0 ? source.ActualWidth : 900d;
        var height = source.ActualHeight > 0 ? source.ActualHeight : 371d;
        return (width, height);
    }

    private void PreviewIslandData_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var (width, height) = PreviewSize(_previewExpanded);
        PreviewPill.BeginAnimation(WidthProperty, null);
        PreviewPill.BeginAnimation(HeightProperty, null);
        PreviewPill.Width = width;
        PreviewPill.Height = height;
    }

    private void ExpandedPreviewVisual_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_previewExpanded) return;
        var (width, height) = PreviewSize(true);
        PreviewPill.BeginAnimation(WidthProperty, null);
        PreviewPill.BeginAnimation(HeightProperty, null);
        PreviewPill.Width = width;
        PreviewPill.Height = height;
    }

    private void SettlePresentation()
    {
        SurfaceMotion.Settle(SectionSurface);
        SurfaceMotion.Settle(PreviewPane);
        if (PreviewPill.HasAnimatedProperties || CompactPreviewContent.HasAnimatedProperties || ExpandedPreviewContent.HasAnimatedProperties)
            SetPreviewExpanded(_previewExpanded, false);
    }

    private void IslandPreviewOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IslandViewModel.IsReducedMotion) && _islandViewModel.IsReducedMotion)
            SettlePresentation();
        if (e.PropertyName is not (nameof(IslandViewModel.PreviewIslandWidth)
            or nameof(IslandViewModel.PreviewIslandHeight))) return;
        var (width, height) = PreviewSize(_previewExpanded);
        PreviewPill.BeginAnimation(WidthProperty, null);
        PreviewPill.BeginAnimation(HeightProperty, null);
        PreviewPill.Width = width;
        PreviewPill.Height = height;
    }

    private void OpenTimer_Click(object sender, RoutedEventArgs e) => OpenTimerRequested?.Invoke(this, EventArgs.Empty);

    // ---- Command palette shortcut capture ----
    private bool _capturingPaletteHotkey;

    private void ChangePaletteHotkey_Click(object sender, RoutedEventArgs e)
    {
        _capturingPaletteHotkey = true;
        PaletteHotkeyButton.Content = "Press shortcut… Esc cancels";
        PaletteHotkeyButton.Foreground = BrushFrom("#69B5FF");
    }

    private void SettingsWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!_capturingPaletteHotkey)
        {
            if (e.Key == Key.Escape && _showInlinePreview)
            {
                _showInlinePreview = false;
                UpdatePreviewPane();
                ShowPreviewButton.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                SettingsSearchBox.Focus();
                SettingsSearchBox.SelectAll();
                e.Handled = true;
            }
            else if (SettingsSearchBox.IsKeyboardFocusWithin && e.Key == Key.Enter && SettingsMatches.Items.Count > 0)
            {
                e.Handled = true;
                if (!e.IsRepeat) OpenSearch(((SettingSearchEntry)SettingsMatches.Items[0]).Property);
            }
            else if (e.Key == Key.Escape && (SettingsSearchBox.IsKeyboardFocusWithin || SettingsMatches.IsKeyboardFocusWithin))
            {
                SettingsSearchBox.Clear();
                SettingsSearchBox.Focus();
                e.Handled = true;
            }
            return;
        }
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None)
            return; // wait for the actual key
        if (key == Key.Escape)
        {
            EndPaletteHotkeyCapture();
            return;
        }
        var combo = Infrastructure.HotkeyParser.Format(key, Keyboard.Modifiers);
        if (combo is null)
        {
            if (DataContext is SettingsViewModel settings)
                settings.SetCommandPaletteStatus("Use Ctrl, Alt, or Shift plus a letter, digit, F1–F12, or Space.");
            return;
        }
        if (DataContext is SettingsViewModel vm) vm.CommandPaletteShortcut = combo;
        EndPaletteHotkeyCapture();
    }

    private void EndPaletteHotkeyCapture()
    {
        _capturingPaletteHotkey = false;
        PaletteHotkeyButton.Content = "Change";
        PaletteHotkeyButton.Foreground = System.Windows.Media.Brushes.White;
    }

    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Never carry an unsaved credential into another provider's editor.
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.QSelectedProvider)) QApiKeyBox.Clear();
    }

    private async void CustomThemeColor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings) return;
        var picker = new ThemeColorPickerWindow(settings.CustomThemeColorHex) { Owner = this };
        if (picker.ShowDialog() != true) return;
        settings.CustomThemeColorHex = picker.SelectedColorHex;
        await settings.SaveAsync();
    }

    private void FlowProviderKeys_Click(object sender, RoutedEventArgs e) =>
        OpenSearch(nameof(SettingsViewModel.QApiKey));

    private void ChangeKeyProvider_Click(object sender, RoutedEventArgs e) =>
        OpenSearch(nameof(SettingsViewModel.QSelectedProvider));

    private void QApiKeyBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (SaveProviderKey is null) return;
        using var pending = QApiKeyBox.SecurePassword;
        SaveProviderKey.IsEnabled = pending.Length > 0;
    }

    private void SaveQApiKey_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings || string.IsNullOrWhiteSpace(QApiKeyBox.Password)) return;
        settings.QApiKey = QApiKeyBox.Password;
        QApiKeyBox.Clear();
    }

    private void RemoveQApiKey_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings) return;
        settings.QApiKey = "";
        QApiKeyBox.Clear();
    }

    private void IndexSettingControls()
    {
        if (_settingTargets.Count > 0) return;
        // A password box intentionally has no binding to its contents.
        _settingTargets.Add(nameof(SettingsViewModel.QApiKey), ("q", QProviderKeysRow));
        _settingTargets.Add(nameof(IslandUpdateButton), ("advanced", IslandUpdateButton));
        var pages = new (FrameworkElement Page, string Key)[] { (ContentPage, "content"), (AppearancePage, "appearance"), (PositionPage, "position"), (ActivitiesPage, "activities"), (PollingPage, "polling"), (QPage, "q"), (FlowPage, "flow"), (ShortcutsPage, "shortcuts"), (AdvancedPage, "advanced") };
        var properties = new[] { System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
            System.Windows.Controls.Primitives.Selector.SelectedItemProperty, System.Windows.Controls.Primitives.Selector.SelectedValueProperty,
            System.Windows.Controls.TextBox.TextProperty, System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            System.Windows.Controls.Primitives.ButtonBase.CommandProperty };
        foreach (var (page, key) in pages)
        {
            foreach (var control in LogicalDescendants(page).OfType<FrameworkElement>())
            {
                foreach (var property in properties)
                {
                    var binding = System.Windows.Data.BindingOperations.GetBindingExpression(control, property);
                    if (binding?.ParentBinding.Path?.Path is { Length: > 0 } path)
                        _settingTargets.TryAdd(path, (key, control));
                }
            }
        }
    }

    public void OpenSearch(string query)
    {
        IndexSettingControls();
        if (!_settingTargets.TryGetValue(query, out var target))
        {
            var entry = SettingsSearchIndex.Search(query).FirstOrDefault(match => _settingTargets.ContainsKey(match.Property));
            if (entry is null)
            {
                SettingsSearchBox.Text = query;
                if (IsVisible) SettingsSearchBox.Focus();
                else Dispatcher.BeginInvoke(() => SettingsSearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Loaded);
                return;
            }
            target = _settingTargets[entry.Property];
        }

        SettingsSearchBox.Clear();
        if (DataContext is SettingsViewModel settings) settings.SelectedSectionKey = target.Section;
        ShowSection(target.Section);
        Dispatcher.BeginInvoke(() =>
        {
            var control = target.Control;
            if (!control.IsVisible) return;
            control.Focus();
            var row = control as Border ?? LogicalAncestors(control).OfType<Border>().FirstOrDefault();
            var targetRow = row ?? control;
            // Leave room for help text and changes in row height after an action.
            var scroller = SettingsContentScroller;
            if (scroller.ViewportHeight > 0 && targetRow.ActualHeight <= scroller.ViewportHeight)
            {
                var top = targetRow.TranslatePoint(new System.Windows.Point(), scroller).Y;
                var padding = (scroller.ViewportHeight - targetRow.ActualHeight) * .38;
                scroller.ScrollToVerticalOffset(Math.Clamp(scroller.VerticalOffset + top - padding, 0, scroller.ScrollableHeight));
            }
            else targetRow.BringIntoView();
            if (row is not null) HighlightSearchResult(row);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void HighlightSearchResult(Border row)
    {
        // Tint the row without moving the surrounding controls or changing focus geometry.
        _clearSearchHighlight?.Invoke();
        var original = row.Background;
        var tint = new SolidColorBrush(System.Windows.Media.Color.FromArgb(54, 185, 165, 253));
        row.SetCurrentValue(Border.BackgroundProperty, tint);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
        if (!_islandViewModel.IsReducedMotion)
            tint.BeginAnimation(System.Windows.Media.Brush.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(620))
                { BeginTime = TimeSpan.FromSeconds(1.15), EasingFunction = IslandWindow.IslandMorphEase(false) });
        void Restore()
        {
            timer.Stop();
            if (ReferenceEquals(row.Background, tint)) row.SetCurrentValue(Border.BackgroundProperty, original);
            _clearSearchHighlight = null;
        }
        timer.Tick += (_, _) => Restore();
        _clearSearchHighlight = Restore;
        timer.Start();
    }

    private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        { yield return child; foreach (var nested in LogicalDescendants(child)) yield return nested; }
    }
    private static IEnumerable<DependencyObject> LogicalAncestors(DependencyObject child)
    { for (var parent = LogicalTreeHelper.GetParent(child); parent is not null; parent = LogicalTreeHelper.GetParent(parent)) yield return parent; }
    public void OpenQSettings()
    {
        if (DataContext is SettingsViewModel settings) settings.SelectedSectionKey = "q";
        ShowSection("q");
    }

    internal void OpenAppUpdates()
    {
        SettingsSearchBox.Clear();
        if (DataContext is SettingsViewModel settings) settings.SelectedSectionKey = "advanced";
        ShowSection("advanced");
        SettingsContentScroller.ScrollToTop();
    }

    // Use an explicit click handler so Done always waits for the settings file to be written before
    // hiding this modeless window. The previous fire-and-forget command could leave the panel visible.
    private async void Done_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel settings)
            await settings.SaveAsync();
        Hide();
    }

    private void Section_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton { CommandParameter: string key }) return;
        if (DataContext is SettingsViewModel settings) settings.SelectedSectionKey = key;
        ShowSection(key);
        SettingsContentScroller.ScrollToTop();
    }

    private void NavigateFromOverview_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string key }) return;
        if (DataContext is SettingsViewModel settings) settings.SelectedSectionKey = key;
        ShowSection(key);
        SettingsContentScroller.ScrollToTop();
    }

    private void SettingsSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (DataContext is SettingsViewModel settings) settings.SearchText = SettingsSearchBox.Text;
        var query = SettingsSearchBox.Text.Trim();
        if (query.Length > 0) IndexSettingControls();
        var matches = SettingsSearchIndex.Search(query).Where(match => _settingTargets.ContainsKey(match.Property)).Take(4).ToArray();
        SettingsMatches.ItemsSource = matches;
        SettingsMatches.Visibility = matches.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateNavigationFilter(query);
        if (query.Length > 0) SettingsNavigationScroller.ScrollToTop();
        else RevealSelectedTab();
    }

    private void RevealSelectedTab()
    {
        if (!IsVisible) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (SettingsSearchBox.Text.Length > 0 || !IsVisible) return;
            NavigationItems.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>()
                .FirstOrDefault(tab => tab.IsChecked == true)?.BringIntoView();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void SearchMatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { CommandParameter: string property }) OpenSearch(property);
    }

    private void UpdateNavigationFilter(string? search)
    {
        var query = search?.Trim() ?? string.Empty;
        bool Matches(System.Windows.Controls.Primitives.ToggleButton item, params string[] keywords) => query.Length == 0
            || keywords.Any(keyword => keyword.Contains(query, StringComparison.OrdinalIgnoreCase)
                || query.Contains(keyword, StringComparison.OrdinalIgnoreCase));

        OverviewTab.Visibility = Matches(OverviewTab, "overview") ? Visibility.Visible : Visibility.Collapsed;
        ContentTab.Visibility = Matches(ContentTab, "island", "content", "media", "album", "volume", "audio", "battery", "clock", "date", "timer", "equalizer", "ram") ? Visibility.Visible : Visibility.Collapsed;
        AppearanceTab.Visibility = Matches(AppearanceTab, "island", "appearance", "theme", "pill", "shape", "corner", "radius", "height", "width", "size", "color", "colour", "accent", "animation", "font", "scale", "art") ? Visibility.Visible : Visibility.Collapsed;
        PositionTab.Visibility = Matches(PositionTab, "island", "position", "monitor", "offset", "display", "placement", "screen", "taskbar", "anchor", "floating", "mac", "notch") ? Visibility.Visible : Visibility.Collapsed;
        ActivitiesTab.Visibility = Matches(ActivitiesTab, "widgets", "connections", "activities", "weather", "notifications", "notification", "integrations", "network", "wifi", "bluetooth", "stocks", "calendar", "meeting", "clipboard", "privacy", "countdown", "caps", "num", "lock") ? Visibility.Visible : Visibility.Collapsed;
        PollingTab.Visibility = Matches(PollingTab, "polling", "rate", "refresh", "interval", "frequency", "cadence", "window", "screen", "wifi", "wireless", "connectivity", "clock", "date", "media", "playback", "audio", "timer", "battery", "system monitor", "privacy", "theme", "airpods", "notifications", "calendar", "stocks", "weather") ? Visibility.Visible : Visibility.Collapsed;
        QTab.Visibility = Matches(QTab, "q", "assistant", "provider", "model", "api", "prompt", "response", "tokens", "screen", "voice", "speech", "wake", "hey sutra", "training", "cooldown", "confidence") ? Visibility.Visible : Visibility.Collapsed;
        FlowTab.Visibility = Matches(FlowTab, "flow", "sutra flow", "dictation", "dictate", "whisper", "voice", "speech", "transcribe", "push-to-talk", "microphone", "vocabulary", "cleanup", "undelivered", "recover", "language", "copy", "speech model", "ducking") ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsTab.Visibility = Matches(ShortcutsTab, "shortcuts", "behavior", "command palette", "startup", "hotkey", "hover", "click-through", "always on top", "expand") ? Visibility.Visible : Visibility.Collapsed;
        AdvancedTab.Visibility = Matches(AdvancedTab, "advanced", "update", "check for updates", "version", "developer", "backup", "profiles", "warnings", "debug", "import", "export", "reset", "volume warning", "battery warning") ? Visibility.Visible : Visibility.Collapsed;

        BehaviorNavLabel.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var showIslandGroup = query.Length == 0;
        IslandNavLabel.Visibility = showIslandGroup ? Visibility.Visible : Visibility.Collapsed;
        SettingsSearchEmpty.Visibility = SettingsMatches.Visibility == Visibility.Visible || new System.Windows.Controls.Primitives.ToggleButton[] { OverviewTab, ContentTab, AppearanceTab, PositionTab, ActivitiesTab, PollingTab, QTab, FlowTab, ShortcutsTab, AdvancedTab }
            .Any(item => item.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowSection(string key)
    {
        if (_showInlinePreview)
        {
            _showInlinePreview = false;
            UpdatePreviewPane();
        }
        if (_currentSection != key && IsVisible)
            SurfaceMotion.Enter(SectionSurface, _islandViewModel.Settings.AnimationIntensity);
        _currentSection = key;
        if (key == "q" && IsVisible && DataContext is SettingsViewModel editor)
            editor.RefreshAvailableModels();
        OverviewPage.Visibility = key == "overview" ? Visibility.Visible : Visibility.Collapsed;
        ContentPage.Visibility = key == "content" ? Visibility.Visible : Visibility.Collapsed;
        AppearancePage.Visibility = key == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        PositionPage.Visibility = key == "position" ? Visibility.Visible : Visibility.Collapsed;
        ActivitiesPage.Visibility = key == "activities" ? Visibility.Visible : Visibility.Collapsed;
        PollingPage.Visibility = key == "polling" ? Visibility.Visible : Visibility.Collapsed;
        QPage.Visibility = key == "q" ? Visibility.Visible : Visibility.Collapsed;
        FlowPage.Visibility = key == "flow" ? Visibility.Visible : Visibility.Collapsed;
        if (key == "flow") (FlowPage.DataContext as FlowSettingsViewModel)?.Refresh();
        ShortcutsPage.Visibility = key == "shortcuts" ? Visibility.Visible : Visibility.Collapsed;
        AdvancedPage.Visibility = key == "advanced" ? Visibility.Visible : Visibility.Collapsed;

        OverviewTab.IsChecked = key == "overview";
        ContentTab.IsChecked = key == "content";
        AppearanceTab.IsChecked = key == "appearance";
        PositionTab.IsChecked = key == "position";
        ActivitiesTab.IsChecked = key == "activities";
        PollingTab.IsChecked = key == "polling";
        QTab.IsChecked = key == "q";
        FlowTab.IsChecked = key == "flow";
        ShortcutsTab.IsChecked = key == "shortcuts";
        AdvancedTab.IsChecked = key == "advanced";
        RevealSelectedTab();
    }

    private static SolidColorBrush BrushFrom(string color)
    {
        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
