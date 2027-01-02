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

    private void VoiceTestVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is false && sender is FrameworkElement { DataContext: FlowSettingsViewModel flow })
            flow.StopVoiceTest();
    }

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
    private string? _currentSection;
    private bool _previewPaneCollapsed;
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
        RollbackButton.Content = $"Roll back to {RollbackVersion}";
        IslandUpdateVersion.Text = $"Installed version {IslandUpdateService.CurrentVersion.ToString(3)}";

        // The desktop may offer fewer logical pixels at high display scaling.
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
        System.Windows.Data.Binding Face() => new(nameof(IslandViewModel.IslandFaceBrush)) { Source = islandViewModel };
        System.Windows.Data.Binding Ink() => new(nameof(IslandViewModel.PrimaryTextBrush)) { Source = islandViewModel };
        System.Windows.Data.BindingOperations.SetBinding(GraphiteSettingsShell, Border.BackgroundProperty, Face());
        System.Windows.Data.BindingOperations.SetBinding(SettingsNavigation, Border.BackgroundProperty, Face());
        System.Windows.Data.BindingOperations.SetBinding(this, ForegroundProperty, Ink());
        System.Windows.Data.BindingOperations.SetBinding(SettingsSearchBox, System.Windows.Controls.Control.ForegroundProperty, Ink());
        System.Windows.Data.BindingOperations.SetBinding(SettingsSearchBox, System.Windows.Controls.TextBox.CaretBrushProperty, Ink());
        Resources["SettingsTextBrush"] = islandViewModel.PrimaryTextBrush;
        Resources["Muted"] = islandViewModel.SecondaryTextBrush;
        _islandWindow = islandWindow;
        _islandWindow.UpdateActionRequested += IslandUpdate_Click;
        Closed += (_, _) =>
        {
            (FlowPage.DataContext as FlowSettingsViewModel)?.StopVoiceTest();
            _islandWindow.UpdateActionRequested -= IslandUpdate_Click;
            _stagedUpdate?.Dispose();
        };
        Deactivated += (_,_) => StopRecordingKey();
        DataContext = settingsViewModel;
        settingsViewModel.PropertyChanged += SettingsOnPropertyChanged;
        Closed += (_, _) => settingsViewModel.PropertyChanged -= SettingsOnPropertyChanged;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _lastAppearance=settingsViewModel.CaptureAppearance();
                if (_currentSection == "q") settingsViewModel.RefreshAvailableModels();
                return;
            }
            StopRecordingKey();
            FinishTheme(false);
            // The same window is reused. Never reopen on a partially faded page.
            SettlePresentation();
            _clearSearchHighlight?.Invoke();
            QApiKeyBox.Clear();
            settingsViewModel.CancelWakeTraining();
        };
        InitializePreview();
        _islandViewModel.PropertyChanged += IslandPreviewOnPropertyChanged;
        Closed += (_, _) => _islandViewModel.PropertyChanged -= IslandPreviewOnPropertyChanged;
        FlowPage.DataContext = (System.Windows.Application.Current as App)?.FlowSettings;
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

    private IslandUpdateService.StagedUpdate? _stagedUpdate;
    private bool _updateFailed;
    private static string RollbackVersion => IslandRollback.Previous.Version.ToString(3);
    internal Func<Task<IslandUpdate?>> CheckLatestAsync { get; set; } = () => IslandUpdateService.CheckAsync();

    private async void Rollback_Click(object sender, RoutedEventArgs e)
    {
        if (!IslandUpdateButton.IsEnabled || System.Windows.Application.Current is not App app || app.IsShuttingDown) return;
        if (System.Windows.MessageBox.Show(this,
            $"Restart Sutra Island with version {RollbackVersion}? Current data stays in place. Newer preferences may be unavailable in the older version. A verified download is used if no local copy is available.",
            "Roll back Sutra Island", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            != MessageBoxResult.Yes) return;

        IslandUpdateButton.IsEnabled = RollbackButton.IsEnabled = false;
        var receiving = true;
        try
        {
            IslandUpdateStatus.Text = $"Preparing version {RollbackVersion}…";
            SettingsUpdateMeter.Value = 0;
            SettingsUpdateMeter.Visibility = Visibility.Visible;
            var progress = new Progress<int>(percent =>
            {
                if (!receiving) return;
                SettingsUpdateMeter.Value = percent;
                IslandUpdateStatus.Text = $"Preparing version {RollbackVersion}… {percent}%";
            });
            using var previous = await IslandUpdateService.StageAsync(IslandRollback.Previous, progress);
            receiving = false;
            if (app.IsShuttingDown) return;
            IslandUpdateStatus.Text = "Backing up settings and restarting…";
            await app.BackupBeforeRollbackAsync();
            if (app.IsShuttingDown) return;
            await previous.RestartAsync();
            app.RestartForUpdate();
        }
        catch (Exception ex)
        {
            app.LogUpdateFailure(ex);
            IslandUpdateStatus.Text = "Rollback could not start. Check your connection and free disk space, then try again.";
        }
        finally
        {
            receiving = false;
            SettingsUpdateMeter.Visibility = Visibility.Collapsed;
            RollbackButton.IsEnabled = IslandUpdateButton.IsEnabled = !app.IsShuttingDown;
        }
    }

    private async void IslandUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is not App app || app.IsShuttingDown) return;

        if (!IslandUpdateButton.IsEnabled) return;
        var update = ReferenceEquals(sender, RecheckUpdateButton) ? null : _availableUpdate;
        RollbackButton.IsEnabled = IslandUpdateButton.IsEnabled = false;
        try
        {
            if (update is null)
            {
                IslandUpdateStatus.Text = "Checking for updates…";
                var latest = await CheckLatestAsync();
                if (app.IsShuttingDown) return;
                if (_stagedUpdate != null && latest != null && _availableUpdate is { } stagedRelease &&
                    latest.Version == stagedRelease.Version && latest.Sha256.SequenceEqual(stagedRelease.Sha256))
                {
                    IslandUpdateStatus.Text = $"Version {latest.Version.ToString(3)} is ready. Restart Island to finish.";
                    return;
                }
                if (_stagedUpdate != null || _updateFailed)
                {
                    _stagedUpdate?.Dispose();
                    _stagedUpdate = null;
                    SettingsUpdateMeter.Visibility = Visibility.Collapsed;
                    _islandWindow.EndUpdateProgress();
                }
                _updateFailed = false;
                SetUpdateResult(latest);
                _islandWindow.ReportUpdateAvailability(latest?.Version, false);
                return;
            }

            _updateFailed = false;
            if (_stagedUpdate is { } staged)
            {
                _stagedUpdate = null;
                using (staged)
                {
                    IslandUpdateStatus.Text = "Restarting Island…";
                    _islandWindow.ReportUpdateProgress(100, restarting: true);
                    await staged.RestartAsync();
                    app.RestartForUpdate();
                }
                return;
            }

            await PrepareIslandUpdateAsync(update, async (candidate, progress) =>
            {
                _stagedUpdate = await IslandUpdateService.StageAsync(candidate, progress);
            });
        }
        catch (UnauthorizedAccessException) when (update != null)
        {
            IslandUpdateStatus.Text = "Windows blocked changes to Island's folder. Try running Island from a folder you can write to.";
        }
        catch (Exception ex)
        {

            var reason = ex is InvalidDataException or UpdateHandoffException ? ex.Message : "Try again in a moment.";
            var action = update is null ? "check for updates" : "install the update";
            IslandUpdateStatus.Text = $"Couldn't {action}. {reason}" +
                (update == null && _availableUpdate != null ? $" Last known version · {_availableUpdate.Version.ToString(3)}" : "");
            app.LogUpdateFailure(ex);
        }
        finally
        {
            if (update != null && _stagedUpdate == null && !app.IsShuttingDown)
            {
                _updateFailed = true;
                SettingsUpdateMeter.Visibility = Visibility.Collapsed;
                _islandWindow.ShowUpdateResult(false);
            }
            RefreshUpdateButton();
            RollbackButton.IsEnabled = IslandUpdateButton.IsEnabled = !app.IsShuttingDown;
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
            IslandUpdateStatus.Text = $"Version {update.Version.ToString(3)} is ready. Restart Island to finish.";
            SettingsUpdateMeter.Value = 100;
            _islandWindow.ShowUpdateResult(true);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
        }
        catch
        {
            receiving = false;
            SettingsUpdateMeter.Visibility = Visibility.Collapsed;
            _islandWindow.ShowUpdateResult(false);
            throw;
        }
    }

    internal void ShowAvailableUpdate(IslandUpdate? update)
    {
        if (!IslandUpdateButton.IsEnabled || _stagedUpdate != null || _updateFailed || (update is null && _availableUpdate is null)) return;

        SetUpdateResult(update);
        RefreshUpdateButton();
    }

    private void SetUpdateResult(IslandUpdate? update)
    {
        _availableUpdate = update;
        IslandUpdateStatus.Text = update is { } latest
            ? $"Version {latest.Version.ToString(3)} is available. Choose when to restart after downloading."
            : "You're up to date.";
    }

    private void RefreshUpdateButton()
    {
        RecheckUpdateButton.Visibility = _availableUpdate == null ? Visibility.Collapsed : Visibility.Visible;
        IslandUpdateButton.Content = _stagedUpdate != null ? "Restart Island" : _updateFailed ? "Retry" :
            _availableUpdate is null ? "Check for updates" : "Download update";
    }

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
        var from = shift.X + (toggle.IsChecked == true ? -19 : 19);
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
        var compact = width < 850;
        var shortWindow = height < 650;
        FlowPerformanceWave.Width = compact ? 76 : 148;
        FlowModelHeading.FontSize = compact ? 19 : 24;
        SearchField.Margin = shortWindow ? new Thickness(0, 10, 0, 6) : new Thickness(0, 22, 0, 16);
        WakeTrainingMascot.Width = WakeTrainingMascot.Height = shortWindow ? 90 : 180;
        UpdatePreviewPane(width, height);
    }

    private void OpenTimer_Click(object sender, RoutedEventArgs e) => OpenTimerRequested?.Invoke(this, EventArgs.Empty);

    private void SettingsWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_recording != null) { RecordShortcut(e); return; }
        if (e.OriginalSource is System.Windows.Controls.TextBox { Tag: string tag } && tag.StartsWith("Flow")) return;
        if(e.Key==Key.Escape && _galleryOriginal!=null && !SettingsSearchBox.IsKeyboardFocusWithin)
        { FinishTheme(false); e.Handled=true; return; }
        var actionKey=Infrastructure.IslandKeys.ActionKey("Settings and widgets",e);
        if (Infrastructure.IslandKeys.Is("find",e))
            {
                FocusSearch();
                e.Handled = true;
            }
            else if (SettingsSearchBox.IsKeyboardFocusWithin && actionKey == Key.Enter && SettingsMatches.Items.Count > 0)
            {
                e.Handled = true;
                if (!e.IsRepeat) OpenSearch(((SettingSearchEntry)SettingsMatches.Items[0]).Property);
            }
            else if (actionKey == Key.Escape && (SettingsSearchBox.IsKeyboardFocusWithin || SettingsMatches.IsKeyboardFocusWithin))
            {
                SettingsSearchBox.Clear();
                if (_previewLayout.UsesRail) CloseNavigation();
                else SettingsSearchBox.Focus();
                e.Handled = true;
            }
    }

    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsVisible && !_finishingTheme && _lastAppearance!=null && sender is SettingsViewModel editor &&
            editor.CaptureAppearance()!=_lastAppearance)
            BeginTheme(editor);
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

    private void EnableTrainedWake_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel { WakeTrainingComplete: true, WakeListeningEnabled: false } settings)
            settings.WakeListeningEnabled = true;
    }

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
        _settingTargets.Add("AccentColorHex", ("appearance", AccentColorButton));
        _settingTargets.Add("TextColorHex", ("appearance", TextColorButton));
        _settingTargets.Add("CountdownDate", ("activities", CountdownPicker));
        _settingTargets.Add("CountdownArtworkPath", ("activities", CountdownArtworkInput));
        _settingTargets.Add("KeyboardShortcuts", ("keyboard", KeySearch));
        _settingTargets.Add("CommandPaletteHotkey", ("keyboard", KeySearch));
        _settingTargets.Add(nameof(IslandUpdateButton), ("advanced", IslandUpdateButton));
        var pages = new (FrameworkElement Page, string Key)[] { (ContentPage, "content"), (AppearancePage, "appearance"), (PositionPage, "position"), (ActivitiesPage, "activities"), (PollingPage, "polling"), (QPage, "q"), (FlowPage, "flow"), (ShortcutsPage, "shortcuts"), (AdvancedPage, "advanced") };
        var properties = new[] { System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
            System.Windows.Controls.Primitives.Selector.SelectedItemProperty, System.Windows.Controls.Primitives.Selector.SelectedValueProperty,
            EntryEditor.ValueProperty, System.Windows.Controls.TextBox.TextProperty, System.Windows.Controls.Primitives.RangeBase.ValueProperty,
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

    private void ClearCountdownDate(object sender, RoutedEventArgs e) =>
        CountdownPicker.SetCurrentValue(System.Windows.Controls.DatePicker.SelectedDateProperty, null);

    private void BrowseCountdownArtwork(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose countdown artwork",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) == true && DataContext is SettingsViewModel settings)
            settings.CountdownArtworkPath = picker.FileName;
    }

    private void ClearCountdownArtwork(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel settings) settings.CountdownArtworkPath = "";
    }

    private async void ChooseColor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings) return;
        var accent = sender == AccentColorButton;
        var picker = new ThemeColorPickerWindow(accent ? settings.AccentColorHex : settings.EffectiveTextColor) { Owner = this };
        if (picker.ShowDialog() != true) return;
        settings.UseCustomColors = true;
        if (accent)
        {
            settings.AdaptiveAccent = false;
            settings.AccentColorHex = picker.SelectedColorHex;
        }
        else settings.TextColorHex = picker.SelectedColorHex;
        await settings.SaveAsync();
    }

    private async void ResetTextColor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings) return;
        settings.TextColorHex = "";
        await settings.SaveAsync();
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
        // Select the enclosing tab before WPF measures and scrolls to a search hit.
        foreach (var panel in LogicalAncestors(target.Control).OfType<StackPanel>())
            if (panel.Tag is System.Windows.Controls.RadioButton tab) tab.IsChecked = true;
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
        var tint = new SolidColorBrush(System.Windows.Media.Color.FromArgb(54, 144, 211, 255));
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
        AssistantGeneral.IsChecked = true;
        ShowSection("q");
        SettingsContentScroller.ScrollToTop();
    }

    internal void OpenAppUpdates()
    {
        SettingsSearchBox.Clear();
        if (DataContext is SettingsViewModel settings) settings.SelectedSectionKey = "advanced";
        AdvancedUpdates.IsChecked = true;
        ShowSection("advanced");
        SettingsContentScroller.ScrollToTop();
    }

    // Use an explicit click handler so Done always waits for the settings file to be written before
    // hiding this modeless window. The previous fire-and-forget command could leave the panel visible.
    private async void Done_Click(object sender, RoutedEventArgs e)
    {
        FinishTheme(true);
        if (DataContext is SettingsViewModel settings)
            await settings.SaveAsync();
        Hide();
    }

    private void Section_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton { CommandParameter: string key } || _currentSection == key) return;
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
        if (query.Length > 0) ShowNavigation();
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
        FlowTab.Visibility = Matches(FlowTab, "flow", "sutra flow", "dictation", "dictate", "whisper", "voice", "speech", "transcribe", "push-to-talk", "microphone", "vocabulary", "cleanup", "undelivered", "recover", "language", "copy", "speech model", "ducking", "snippets", "write for me", "hands-free", "history", "edit selection", "shortcuts", "performance", "writing") ? Visibility.Visible : Visibility.Collapsed;
        KeyboardTab.Visibility = Matches(KeyboardTab,"keyboard","shortcuts","hotkey","command palette","key bindings","screenshot") ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsTab.Visibility = Matches(ShortcutsTab, "shortcuts", "behavior", "command palette", "startup", "hotkey", "hover", "click-through", "always on top", "expand") ? Visibility.Visible : Visibility.Collapsed;
        AdvancedTab.Visibility = Matches(AdvancedTab, "advanced", "update", "check for updates", "version", "developer", "backup", "profiles", "warnings", "debug", "import", "export", "reset", "volume warning", "battery warning") ? Visibility.Visible : Visibility.Collapsed;

        BehaviorNavLabel.Visibility = query.Length == 0 && !RailVisible ? Visibility.Visible : Visibility.Collapsed;
        var showIslandGroup = query.Length == 0 && !RailVisible;
        IslandNavLabel.Visibility = showIslandGroup ? Visibility.Visible : Visibility.Collapsed;
        SettingsSearchEmpty.Visibility = SettingsMatches.Visibility == Visibility.Visible || new System.Windows.Controls.Primitives.ToggleButton[] { OverviewTab, ContentTab, AppearanceTab, PositionTab, ActivitiesTab, PollingTab, QTab, FlowTab, KeyboardTab, ShortcutsTab, AdvancedTab }
            .Any(item => item.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowSection(string key)
    {
        if (_currentSection != key && IsVisible)
            SurfaceMotion.Enter(SectionSurface, _islandViewModel.Settings.AnimationIntensity);
        if (_currentSection != key) _savedPreviewOffset = 0;
        _currentSection = key;
        _navigationOpen = false;
        UpdatePreviewPane();
        if (key == "q" && IsVisible && DataContext is SettingsViewModel editor)
            editor.RefreshAvailableModels();
        OverviewPage.Visibility = key == "overview" ? Visibility.Visible : Visibility.Collapsed;
        ContentPage.Visibility = key == "content" ? Visibility.Visible : Visibility.Collapsed;
        AppearancePage.Visibility = key == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        PositionPage.Visibility = key == "position" ? Visibility.Visible : Visibility.Collapsed;
        ActivitiesPage.Visibility = key == "activities" ? Visibility.Visible : Visibility.Collapsed;
        PollingPage.Visibility = key == "polling" ? Visibility.Visible : Visibility.Collapsed;
        QPage.Visibility = key == "q" ? Visibility.Visible : Visibility.Collapsed;
        PreferencesPane.Background = null;
        FlowPage.Visibility = key == "flow" ? Visibility.Visible : Visibility.Collapsed;
        if (key == "flow") (FlowPage.DataContext as FlowSettingsViewModel)?.Refresh();
        KeyboardPage.Visibility = key == "keyboard" ? Visibility.Visible : Visibility.Collapsed;
        KeyboardTab.IsChecked = key == "keyboard";
        if (key == "keyboard") DrawKeyboard();
        else StopRecordingKey();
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
