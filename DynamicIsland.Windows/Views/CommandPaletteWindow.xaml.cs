using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

public partial class CommandPaletteWindow : Window
{
    private readonly CommandPaletteViewModel _viewModel;
    private readonly Func<bool>? _showInScreenshots;
    private readonly Infrastructure.CommandPalette.PaletteCommandHistory _commandHistory=new();
    private bool _applyingHistory;
    private bool _syncingSelection;
    private Task? _primeTask;
    private System.Windows.Media.Imaging.RenderTargetBitmap? _warmBitmap;
    public bool IsPriming { get; private set; }

    public CommandPaletteWindow(CommandPaletteViewModel viewModel, Func<bool>? showInScreenshots = null, IslandViewModel? assistant = null)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _showInScreenshots = showInScreenshots;
        DataContext = _viewModel;
        if (assistant is not null)
        {
            System.Windows.Data.Binding Face() => new(nameof(IslandViewModel.IslandFaceBrush)) { Source = assistant };
            System.Windows.Data.Binding Ink() => new(nameof(IslandViewModel.PrimaryTextBrush)) { Source = assistant };
            System.Windows.Data.BindingOperations.SetBinding(PaletteSurface, Border.BackgroundProperty, Face());
            System.Windows.Data.BindingOperations.SetBinding(PaletteMorph, NotificationMorphHost.RevealFillProperty, Face());
            System.Windows.Data.BindingOperations.SetBinding(SearchWorking, Border.BackgroundProperty, Face());
            System.Windows.Data.BindingOperations.SetBinding(this, ForegroundProperty, Ink());
            System.Windows.Data.BindingOperations.SetBinding(QueryBox, System.Windows.Controls.Control.ForegroundProperty, Ink());
        }
        AttachSearch(assistant);

        // Keep the morph surface stable throughout its opening animation.
        _viewModel.CloseRequested += (_, _) => SafeClose();
        _viewModel.SuggestionsRefreshed += (_, _) => { SyncListFromViewModel(); RefreshHome(); };
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        Closed += (_, _) => { StopPresentationMaintenance(); _viewModel.ClosePanel(); _viewModel.PropertyChanged -= ViewModel_PropertyChanged; };
        IsVisibleChanged += (_, _) => { if (!IsVisible) { ResetSearch(); ResetPresentationMotion(); _viewModel.Reset(); } };
        Deactivated += (_, _) =>
        {
            if (_searchMode != SearchMode.Assistant) SafeClose();
        };
        SourceInitialized += (_, _) => ApplyCaptureAffinity();
        SizeChanged += (_, _) => { if (IsVisible && !IsPriming && _paletteWorkArea is not null) KeepOnScreen(); };
        DpiChanged += (_, _) => QueuePalettePlacement();
        Loaded += (_, _) =>
        {
            // Handle can be created after Loaded in some layered-window paths.
            ApplyCaptureAffinity();
            RefreshHome();
            SyncListFromViewModel();
            if (!IsPriming) { QueryBox.Focus(); Keyboard.Focus(QueryBox); }
        };
    }

    // Same rules as the Island: exclude from Windows capture APIs unless the user opted the
    // Island into screenshots. Real acrylic stays off — layered (AllowsTransparency) windows
    // can't clip it to the rounded card, so the frosted wash is pure WPF (see XAML).
    private void ApplyCaptureAffinity()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;
        var affinity = _showInScreenshots?.Invoke() == true
            ? Interop.NativeMethods.WdaNone
            : Interop.NativeMethods.WdaExcludeFromCapture;
        Interop.NativeMethods.SetWindowDisplayAffinity(hwnd, affinity);
    }

    private void SafeClose()
    {
        if (IsPriming) return;
        if (!IsVisible) return;
        Dismiss();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key=Infrastructure.IslandKeys.ActionKey("Command palette",e);
        if (_searchMode is not null)
        {
            if (key == Key.Escape) { e.Handled = true; SafeClose(); }
            else if (key == Key.Enter && Keyboard.FocusedElement == SearchBox)
            { e.Handled = true; if (!e.IsRepeat) _ = SubmitSearchAsync(); }
            return;
        }
        if (_viewModel.HasPanel)
        {
            if (ToolsView.HasOpenDropdown) return;
            if (key == Key.Escape) { e.Handled = true; _viewModel.ClosePanel(); }
            else if (key == Key.Enter && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.ButtonBase)
            { e.Handled = true; _ = ExecuteAsync(); }
            return;
        }
        if (HomeKey(key,e)) return;
        if (Infrastructure.IslandKeys.Is("favorite",e))
        { e.Handled = true; _ = _viewModel.ToggleFavoriteAsync(); return; }
        switch (key)
        {
            case Key.Escape:
                e.Handled = true;
                SafeClose();
                break;
            case Key.Down:
                e.Handled = true;
                if(_commandHistory.IsBrowsing && _commandHistory.Next(out var newer)){RecallCommand(newer);break;}
                _viewModel.MoveSelection(+1);
                SyncListFromViewModel();
                break;
            case Key.Up:
                e.Handled = true;
                if((_commandHistory.IsBrowsing || string.IsNullOrWhiteSpace(_viewModel.Query)) && _commandHistory.Previous(_viewModel.Query,out var older)){RecallCommand(older);break;}
                _viewModel.MoveSelection(-1);
                SyncListFromViewModel();
                break;
            case Key.Enter:
                e.Handled = true;
                _ = ExecuteAsync();
                break;
        }
    }

    private void RecallCommand(string query)
    {
        _applyingHistory=true;
        try { _viewModel.Query=query; QueryBox.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty,query); QueryBox.CaretIndex=QueryBox.Text.Length; QueryBox.SelectionLength=0; }
        finally { _applyingHistory=false; }
    }

    private async System.Threading.Tasks.Task ExecuteAsync()
    {
        if(!_viewModel.HasPanel) _commandHistory.Remember(_viewModel.Query);
        if (!_viewModel.HasPanel && await TryOpenSearchCommandAsync()) return;
        if (_viewModel.SelectedSuggestion is { IsCalculation: true, CalculationValue: { } value })
        {
            try
            {
                System.Windows.Clipboard.SetText(value);
                RememberAnswer(value);
                if (_viewModel.Suggestions.Count>1) _viewModel.ReportCalculationCopied();
            }
            catch
            {
                _viewModel.ReportCalculationCopyFailed();
            }
            if (IsVisible)
            {
                QueryBox.Focus();
                Keyboard.Focus(QueryBox);
            }
            return;
        }

        await _viewModel.ExecuteAsync();
        if (IsVisible && !IsDismissing)
        {
            FocusActiveControl();
        }
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if(e.PropertyName==nameof(CommandPaletteViewModel.Query) && !_applyingHistory) _commandHistory.StopBrowsing();
        if (e.PropertyName == nameof(CommandPaletteViewModel.SelectedIndex)) ShowAnswer();
        if (e.PropertyName != nameof(CommandPaletteViewModel.Panel)) return;
        RefreshHome();
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsVisible) return;
            if (_searchMode != null) return;
            Width = FitPaletteWidth(_viewModel.PreferredPanelWidth);
            UpdateLayout();
            FocusActiveControl(); KeepOnScreen();
        });
    }
    private void FocusActiveControl()
    {
        if (_viewModel.IsToolPanel) { ToolsView.FocusPanel(); return; }
        System.Windows.Controls.Control target = _viewModel.IsVolumePanel ? VolumeSlider
            : _viewModel.IsSeekPanel ? SeekSlider : _viewModel.IsTimerPanel ? TimerMinutesBox : _viewModel.IsAlarmPanel ? AlarmTimeBox : QueryBox;
        target.Focus(); Keyboard.Focus(target);
        if (target is System.Windows.Controls.TextBox text) text.SelectAll();
    }
    private void KeepOnScreen()
    {
        if (_placing || IsPriming || IsDismissing) return;
        _placing = true;
        try
        {
            if (_island is { IsVisible: true, IsLoaded: true } owner)
            {
                _paletteAnchor = owner.PaletteAnchorBounds;
                _paletteWorkArea = owner.PaletteWorkArea;
            }
            if (_paletteAnchor is not { } anchor) return;
            var area = _paletteWorkArea ?? SystemParameters.WorkArea;
            var width = FitPaletteWidth(_searchMode != null ? Width : _viewModel.HasPanel ? _viewModel.PreferredPanelWidth : 640);
            if (Math.Abs(Width-width) > .5) Width = width;
            var p = PlacePanel(anchor, area, width, ActualHeight);
            if (!IsVisible || _island is not { IsVisible: true } island)
            {
                Left = p.Left;
                Top = p.Top;
                return;
            }
            // Read the real window bounds. A prewarmed palette and the Island can
            // start on displays with different DPI or a negative virtual origin.
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (!Interop.NativeMethods.GetWindowRect(hwnd, out var rect)) return;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(island);
            var position = PlacePanel(anchor,area,rect.Width/dpi.DpiScaleX,rect.Height/dpi.DpiScaleY);
            int x = (int)Math.Round(position.Left*dpi.DpiScaleX);
            int y = (int)Math.Round(position.Top*dpi.DpiScaleY);
            if (x != rect.Left || y != rect.Top)
                Interop.NativeMethods.SetWindowPos(hwnd, 0, x, y, 0, 0,
                    Interop.NativeMethods.SwpNoActivate | Interop.NativeMethods.SwpNoZOrder | Interop.NativeMethods.SwpNoSize);
        }
        finally { _placing = false; }
    }
    private void Back_Click(object sender, RoutedEventArgs e) => _viewModel.ClosePanel();
    private void VolumePreset_Click(object sender, RoutedEventArgs e)
    { if (sender is FrameworkElement { Tag: string value } && int.TryParse(value, out var percent)) _viewModel.VolumePercent = percent; }
    private void Mute_Click(object sender, RoutedEventArgs e) => _viewModel.TogglePanelMute();
    private void SeekSlider_MouseDown(object sender, MouseButtonEventArgs e) => _viewModel.BeginSeekDrag();
    private void SeekSlider_MouseUp(object sender, MouseButtonEventArgs e) => _viewModel.EndSeekDrag();
    private void SeekSlider_LostCapture(object sender, System.Windows.Input.MouseEventArgs e) => _viewModel.EndSeekDrag();
    private void SeekSkip_Click(object sender, RoutedEventArgs e)
    { if (sender is FrameworkElement { Tag: string value } && int.TryParse(value, out var seconds)) _viewModel.SkipSeek(seconds); }
    private void AdjustAlarm(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string value } || !int.TryParse(value,out var minutes)) return;
        var time = Infrastructure.CommandPalette.CommandParsers.TryParseAlarmTime(_viewModel.AlarmTime,
            out var hour, out var minute, out _, out _, out _) ? DateTime.Today.AddHours(hour).AddMinutes(minute) : DateTime.Now;
        _viewModel.AlarmTime = time.AddMinutes(minutes).ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void TimerPreset_Click(object sender, RoutedEventArgs e)
    { if (sender is FrameworkElement { Tag: string value }) _viewModel.TimerMinutes = value; }
    private async void PanelSubmit_Click(object sender, RoutedEventArgs e) => await _viewModel.SubmitPanelAsync();
    private async void PanelList_Click(object sender, RoutedEventArgs e) => await _viewModel.OpenPanelListAsync();

    private void SuggestionList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source)
        {
            for (var current = source; current is not null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
                if (current is System.Windows.Controls.Button) return;
        }
        var index = ItemIndexAt(e.GetPosition(SuggestionList));
        if (index < 0) return;
        _syncingSelection = true;
        _viewModel.SelectedIndex = index;
        _syncingSelection = false;
        _ = ExecuteAsync();
    }

    public void PrepareForShow()
    { _editingPins=false;_pinDraft=null;_swapPin=null;ResetSearch(); if (_viewModel.HasPanel || _viewModel.Query.Length != 0 || _viewModel.HasStatus) _viewModel.Reset(); Width = 640; ApplyCaptureAffinity(); RefreshSearchAvailability(); }
    public void WarmLayout()
    {
        // Measure and render the content offscreen. Measuring a hidden Window alone
        // skips its templates, list containers, and first-use text rendering work.
        if (Content is not FrameworkElement content) return;
        content.Measure(new System.Windows.Size(Width, 720));
        // A narrow set of pins can measure well below the HWND width. WPF
        // reuses this arrange slot when the hidden window is shown again.
        content.Arrange(new Rect(0, 0, Width, content.DesiredSize.Height));
        content.UpdateLayout();
        var width = Math.Max(1, (int)Math.Ceiling(content.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(content.ActualHeight));
        if (_warmBitmap is null || _warmBitmap.PixelWidth != width || _warmBitmap.PixelHeight != height)
            _warmBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        _warmBitmap.Clear(); _warmBitmap.Render(content);
    }
    public Task PrimePresentationAsync() => _primeTask ??= PrimeCoreAsync();
    private async Task PrimeCoreAsync()
    {
        if (IsVisible) return;
        // Exercise WPF's first HWND presentation with a fully transparent,
        // non-activating surface. No visible window or input target is exposed.
        IsPriming = true;
        var opacity = Opacity; var activated = ShowActivated; var topmost = Topmost;
        var hitTest = IsHitTestVisible; var left = Left; var top = Top;
        Opacity = 0; ShowActivated = false; Topmost = false; IsHitTestVisible = false;
        Left = -32000; Top = -32000;
        try
        {
            Show();
            await Dispatcher.InvokeAsync(() => UpdateLayout(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Hide();
        }
        finally
        { Hide(); Left = left; Top = top; Opacity = opacity; ShowActivated = activated; Topmost = topmost; IsHitTestVisible = hitTest; IsPriming = false; }
    }
    public void FocusQuery()
    { QueryBox.Focus(); Keyboard.Focus(QueryBox); }
    private async void Favorite_Click(object sender, RoutedEventArgs e)
    { if (sender is System.Windows.Controls.Button { DataContext: CommandPaletteSuggestion suggestion }) await _viewModel.ToggleFavoriteAsync(suggestion); e.Handled = true; }
    private int ItemIndexAt(System.Windows.Point position)
    {
        if (SuggestionList.InputHitTest(position) is not DependencyObject hit) return -1;
        var container = ItemsControl.ContainerFromElement(SuggestionList, hit) as ListBoxItem;
        if (container is null) return -1;
        return SuggestionList.ItemContainerGenerator.IndexFromContainer(container);
    }

    private void SuggestionList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_syncingSelection) return;
        if (SuggestionList.SelectedIndex < 0) return;
        _syncingSelection = true;
        _viewModel.SelectedIndex = SuggestionList.SelectedIndex;
        _syncingSelection = false;
    }

    private void SyncListFromViewModel()
    {
        _syncingSelection = true;
        var index = _viewModel.SelectedIndex;
        if (index >= 0 && index < SuggestionList.Items.Count)
        {
            SuggestionList.SelectedIndex = index;
            SuggestionList.ScrollIntoView(SuggestionList.Items[index]);
        }
        else
        {
            SuggestionList.SelectedIndex = -1;
        }
        _syncingSelection = false;
    }
}
