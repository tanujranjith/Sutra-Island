using System.ComponentModel;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Services.Q;
using Microsoft.Win32;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow : Window
{
    private readonly IslandViewModel _viewModel;
    private readonly WindowPositionService _position;
    private readonly SettingsService _settingsService;
    private readonly LoggingService _log;
    private readonly TimerAlarmViewModel _timerViewModel;
    private readonly ScreenContextService _qScreen;
    private readonly HashSet<System.Windows.Controls.ContextMenu> _openIslandMenus = [];
    private readonly DispatcherTimer _collapseTimer = new();
    private readonly DispatcherTimer _timerPanelLeaveTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _idleTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly DispatcherTimer _fullscreenTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _sourceReady;
    private bool _initialLayoutStabilized;
    private bool _mainExpansionPending;
    private bool _dragging;
    private bool _dimmed;
    private bool _hiddenForFullscreen;
    private bool _hiddenForCapture;
    private bool _settingsWindowOpen;
    private bool _scrubbing;
    private bool _timerPanelOpen;
    private bool _timerPanelHostShown;
    private bool _timerPanelHostAnimating;
    private bool _timerPanelClosing;
    private int _timerPanelAnimationGeneration;
    private bool _suppressExpandedAnimation;
    private bool _liveTimerVisible;
    private bool _lastIsStatsStyle;
    private bool _lastShowAirPodsCard;
    private bool _lastShowWidgetsPanel;
    private bool _urgentAlertVisible;
    private bool _qScrollPending;
    private string? _lastAnimatedQuestion;
    private bool _replyActionsReady;
    private bool _qSubmitting;
    private int _qCopyGeneration;

    private const double TimerPanelNormalCornerRadius = 28d;
    private readonly RectangleGeometry _timerPanelClip = new();

    private double TimerPanelWidth => WindowSizingPolicy.BoundedDimension(930, AvailableWorkArea.Width);
    // The timer editor contains a complete timer card plus a stopwatch card. A 520-DIP shell
    // leaves the editor viewport just short of the first card on smaller displays, making the
    // panel look like it is cut off even though its scrollbar is active. Use the available screen
    // height more effectively while retaining a small safety margin for the taskbar/edge.
    private double TimerPanelHeight => WindowSizingPolicy.BoundedDimension(619, AvailableWorkArea.Height, 24);
    private (double Width, double Height) AvailableWorkArea => _position.AvailableSize(this, _viewModel.Settings);
    private const double LiveTimerExtraHeight = 86d;

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ChatRequested;
    public event EventHandler? ScreenshotRequested;
    public void RequestScreenshot() => ScreenshotRequested?.Invoke(this,EventArgs.Empty);
    internal void SetCaptureHidden(bool hidden)
    {
        _hiddenForCapture = hidden;
        if (hidden) foreach (var mirror in _secondary.Values) mirror.Hide();
        if (hidden) HideTimerPeek();
        if (hidden) _updateConfirmationCancellation?.Cancel();
        SyncUpdateProgressCard();
    }
    private void ScreenshotButton_Click(object sender,RoutedEventArgs e)=>RequestScreenshot();
    public event EventHandler? OpenQSettingsRequested;
    public event EventHandler? OpenClipboardRequested;
    public event EventHandler? RecenterRequested;

    public FrameworkElement ExpandedPreviewVisual => GlassShell;

    public IslandWindow(IslandViewModel viewModel, TimerAlarmViewModel timerViewModel, WindowPositionService position, SettingsService settingsService, LoggingService log, ScreenContextService qScreen)
    {
        InitializeComponent();
        // NotchBorder owns the shared shell mask, including its animated shoulders.
        TimerPanelHost.Clip = _timerPanelClip;
        DataContext = _viewModel = viewModel;
        SyncNotificationBanner();
        ApplyQTheme();

        _timerViewModel = timerViewModel;
        TimerPanelContent.DataContext = timerViewModel;
        LiveTimerStrip.DataContext = timerViewModel;
        _liveTimerVisible = timerViewModel.ShowLiveTimer;
        LiveTimerStrip.Visibility = _liveTimerVisible ? Visibility.Visible : Visibility.Collapsed;
        _lastIsStatsStyle = viewModel.IsStatsStyle;
        _lastShowAirPodsCard = viewModel.ShowAirPodsCard;
        _lastShowWidgetsPanel = viewModel.ShowWidgetsPanel;
        _position = position;
        _settingsService = settingsService;
        _log = log;
        _qScreen = qScreen;
        InitializeActivityBubbles();
        InitializeOrbits();
        _displayEdges.Tick+=PollMirrorEdge;
        PreviewKeyDown += (_,key)=> {
            if(key.Key==Key.Escape && CompactAudio.IsVisible) {GraphiteDeck.CloseDrawer(); key.Handled=true;}
        };
        Deactivated+=(_,_)=>{if(CompactAudio.IsVisible) GraphiteDeck.CloseDrawer();};
        CompactAudio.IsVisibleChanged += (_,_) => { if (IsLoaded) SyncNotificationBanner(); };
        GraphiteDeck.DrawerChanged += OnDashboardDrawerChanged;
        CompactWifiFeedback.IsVisibleChanged += (_, _) => { if (CompactWifiFeedback.IsVisible) SurfaceMotion.Enter(CompactWifiFeedback, _viewModel.Settings.AnimationIntensity, 0, 3); };
        StatsWifiFeedback.IsVisibleChanged += (_, _) => { if (StatsWifiFeedback.IsVisible) SurfaceMotion.Enter(StatsWifiFeedback, _viewModel.Settings.AnimationIntensity, 0, 3); };
        CompactLockFeedback.IsVisibleChanged += (_, _) => { if (CompactLockFeedback.IsVisible) SurfaceMotion.Enter(CompactLockFeedback, _viewModel.Settings.AnimationIntensity, 0, 3); };
        StatsLockFeedback.IsVisibleChanged += (_, _) => { if (StatsLockFeedback.IsVisible) SurfaceMotion.Enter(StatsLockFeedback, _viewModel.Settings.AnimationIntensity, 0, 3); };
        InitializeWorkspace();
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            if (MarkupHost.Child==null && !WorkspaceMenuOpen && !QuoteShelf.IsKeyboardFocusWithin && !_quoteFull && !EmojiOpen && !_viewModel.ShowQSurface && !_timerPanelOpen && OutputDevicePopup?.IsOpen != true && _openIslandMenus.Count == 0 && !GlassShell.IsMouseOver && !_dragging && !_viewModel.PinExpanded
                && QMenuButton?.ContextMenu?.IsOpen != true
                && QProviderSelector?.IsDropDownOpen != true && QModelSelector?.IsDropDownOpen != true
                && QEffortSelector?.IsDropDownOpen != true
                ) _viewModel.IsExpanded = false;
        };
        _timerPanelLeaveTimer.Tick += (_, _) => TryAutoCloseTimerPanel();
        _idleTimer.Tick += (_, _) =>
        {
            _idleTimer.Stop();
            if (_viewModel.Settings.IdleDimming && !_installingUpdate && !_settingsWindowOpen && !GlassShell.IsMouseOver && !(_viewModel.IsExpanded && _viewModel.ShowQSurface)) SetDimmed(true);
        };
        _fullscreenTimer.Tick += (_, _) => { _viewModel.InteractionProtected = MarkupHost.Child!=null || WorkspaceMenuOpen || _timerPanelOpen || OutputDevicePopup.IsOpen || _openIslandMenus.Count > 0 || IsKeyboardFocusWithin || Mouse.Captured is not null; CheckFullscreen(); _viewModel.VisualizerSurfaceVisible = IsVisible && !_hiddenForFullscreen; CheckFollowScreen(); SyncDisplays(); EnsureHealthy(); _qScreen.RememberForeground(new System.Windows.Interop.WindowInteropHelper(this).Handle); };
        _fullscreenTimer.Start();
        _edgeWatch.Tick += (_, _) => WatchFullscreenEdge();
        SourceInitialized += (_, _) =>
        {
            _sourceReady = true;
            Topmost = _viewModel.Settings.AlwaysOnTop;
            _position.ApplyWindowStyles(this, _viewModel.Settings, compact: true);
            ApplyCaptureAffinity();
            ApplyLayout(animate: false);
            ApplyFrost();
        };
        Loaded += (_, _) =>
        {
            StartConnectionMonitor();
            CheckFullscreen();
            if (_fullscreenStreak == 0) _ = PlayPointMotion(true);
            ApplyLayout(animate: false);
            ApplyFrost();

            UpdateQPromptComposer();
            // Re-fit the pill whenever the expanded content's size changes (live CPU/RAM/weather/title text).
            ExpandedContent.SizeChanged += (_, _) => ScheduleAutoGrow();
            QContent.SizeChanged += (_, _) => ScheduleAutoGrow();
            StatsExpandedContent.SizeChanged += (_, _) => ScheduleAutoGrow();
            StatsOverlay.SizeChanged += (_, _) => ScheduleAutoGrow();
            GlassShell.VisibleSizeChanged += (_, _) => PositionShellAlerts();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(PrepareEmojiBoard));
            SizeChanged += (_, _) => UrgentAlertStrip.MaxWidth = Math.Max(1, Math.Min(650, ActualWidth - 24));
            TimerPanelHost.SizeChanged += (_, _) => ApplyRoundedTimerPanelClip();
            SyncUrgentAlertStrip(animate: false);
            // Let the first real render commit the compact HWND/content geometry before accepting
            // an expansion request. Without this warm-up, the first hover/click can race WPF's
            // initial measure and be applied as a layout snap instead of a visible morph.
            Dispatcher.BeginInvoke(() =>
            {
                if (!IsLoaded) return;
                ApplyLayout(animate: false);
                UpdateLayout();
                _initialLayoutStabilized = true;
                SyncNotificationBanner();
                ApplyLayout(animate: false);
                _viewModel.SetBannerPresentationReady();
                var shouldExpand = _mainExpansionPending;
                _mainExpansionPending = false;
                if (shouldExpand && !_timerPanelOpen && !_viewModel.IsExpanded && GlassShell.IsMouseOver)
                    _viewModel.IsExpanded = true;
            }, DispatcherPriority.Render);
        };
        GotKeyboardFocus += (_, _) => _viewModel.InteractionProtected = true;
        LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() => _viewModel.InteractionProtected = MarkupHost.Child!=null || WorkspaceMenuOpen || _timerPanelOpen || IsKeyboardFocusWithin || Mouse.Captured is not null);
        LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(ScheduleTimerPanelAutoClose);
        GotMouseCapture += (_, _) => _viewModel.InteractionProtected = true;
        LostMouseCapture += (_, _) => _viewModel.InteractionProtected = MarkupHost.Child!=null || WorkspaceMenuOpen || _timerPanelOpen || IsKeyboardFocusWithin;
        InputManager.Current.PreProcessInput += OnOutputPickerInput;
        ConfigureInbox();
        _viewModel.PropertyChanged += ViewModelOnPropertyChanged;
        InitializeCompactVoice();
        InitializeQuotes();
        InitializeWorkspaceMenu();
        _viewModel.NotificationGroupOpenRequested += OnNotificationGroupOpen;
        _timerViewModel.PropertyChanged += TimerViewModelOnPropertyChanged;
        _timerViewModel.ShowAlarmTabRequested += TimerViewModel_ShowAlarmTabRequested;
        SystemEvents.DisplaySettingsChanged += SystemEventsOnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged += SystemEventsOnUserPreferenceChanged;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(() => ApplyLayout(animate: false), DispatcherPriority.Loaded);
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) HideTimerPeek();
            if (!IsVisible) _updateConfirmationCancellation?.Cancel();
            SyncUpdateProgressCard();
        };
        LocationChanged += (_, _) => RepositionUpdateProgressCard();
        Activated += (_, _) => RaiseActivityPopups();
        UrgentAlertStrip.IsVisibleChanged += (_, _) => SyncUpdateProgressCard();
        SystemEvents.PowerModeChanged += SystemEventsOnPowerModeChanged;
        Closed += (_, _) =>
        {
            StopConnectionMonitor();
            InputManager.Current.PreProcessInput -= OnOutputPickerInput;
            SystemEvents.DisplaySettingsChanged -= SystemEventsOnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged -= SystemEventsOnUserPreferenceChanged;
            SystemEvents.PowerModeChanged -= SystemEventsOnPowerModeChanged;
            _viewModel.PropertyChanged -= ViewModelOnPropertyChanged;
            _viewModel.NotificationGroupOpenRequested -= OnNotificationGroupOpen;
            _timerViewModel.PropertyChanged -= TimerViewModelOnPropertyChanged;
            _timerViewModel.ShowAlarmTabRequested -= TimerViewModel_ShowAlarmTabRequested;
            _fullscreenTimer.Stop();
            CloseDisplays();
            _edgeWatch.Stop();
            _idleTimer.Stop();
            _timerPanelLeaveTimer.Stop();
            _timerPanelAnimationGeneration++;
            StopPillFrames();
            ClearUpdateAvailability();
            _updateConfirmationCancellation?.Cancel();
            _notificationAnimationGeneration++;
            NotifBanner.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
        };
    }

    internal void ApplyLayoutSettings()
    {
        _viewModel.ApplyLayoutSettings();
        ApplyLayout(animate: false);
    }

    public void ApplySettings()
    {
        _fullscreenTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_viewModel.Settings.WindowPollSeconds, 1, 10));
        Topmost = _settingsWindowOpen || _viewModel.Settings.AlwaysOnTop;
        _position.ApplyWindowStyles(this, _viewModel.Settings, !WorkspaceMenuOpen && !_flowOverlayActive && _viewModel.IsCompact);
        ApplyCaptureAffinity();
        ApplyLayout(animate: false);

        ApplyFrost();
        EnsureHealthy();
    }

    private void PositionShellAlerts()
    {
        if (UrgentAlertStrip.Visibility == Visibility.Visible)
            UrgentAlertAnchor.Y = AlertOffset;
        if (NotifBanner.Visibility == Visibility.Visible)
            PositionNotificationBanner();
        RepositionUpdateProgressCard();
    }

    private void ApplyRoundedTimerPanelClip()
    {
        var width = TimerPanelHost.ActualWidth;
        var height = TimerPanelHost.ActualHeight;
        if (width <= 0 || height <= 0) return;
        var radius = Math.Clamp(TimerPanelHost.CornerRadius.TopLeft, 0d, Math.Min(width, height) / 2d);
        UpdateRoundedClip(_timerPanelClip, width, height, radius);
    }

    private static void UpdateRoundedClip(RectangleGeometry clip, double width, double height, double radius)
    {
        // Keep one geometry attached to the compositor instead of allocating/replacing the
        // clip on every frame of a resize.
        clip.Rect = new Rect(0, 0, width, height);
        clip.RadiusX = clip.RadiusY = radius;
    }

    private static void SetSurfaceInMotion(FrameworkElement surface, bool moving)
    {
        // Pixel alignment keeps settled text sharp, but quantizes the slow tail of a morph
        // into visible steps. Permit fractional layout/translation only during the transition.
        surface.UseLayoutRounding = !moving;
        surface.SnapsToDevicePixels = !moving;
    }

    // The timer editor is a separate surface with its own cadence.
    private TimeSpan PillMorphDuration(bool expanded) => TimeSpan.FromMilliseconds(expanded
        ? (_viewModel.Settings.AnimationIntensity == AnimationIntensity.Expressive ? 260d : 210d)
        : (_viewModel.Settings.AnimationIntensity == AnimationIntensity.Expressive ? 185d : 155d));

    // A gentle, monotonic ease lets the island settle without a width overshoot or flash.
    private TimeSpan IslandMorphDuration(bool expanded) => TimeSpan.FromMilliseconds(expanded
        ? (_viewModel.Settings.AnimationIntensity == AnimationIntensity.Expressive ? 165d : 140d)
        : (_viewModel.Settings.AnimationIntensity == AnimationIntensity.Expressive ? 145d : 120d));
    internal TimeSpan MainIslandMorphDuration(bool expanded)
    {
        var duration = IslandMorphDuration(expanded);
        return expanded ? duration * (100d / _viewModel.Settings.IslandOpeningSpeedPercent) : duration;
    }
    private sealed class ShellEase(bool opening) : IEasingFunction
    {
        public double Ease(double normalizedTime) => opening
            ? IslandMotion.Reveal(normalizedTime) : IslandMotion.Smooth(normalizedTime);
    }

    private static readonly ShellEase OpenEase = new(true);
    private static readonly ShellEase CloseEase = new(false);
    internal static IEasingFunction IslandMorphEase(bool expanded) => expanded ? OpenEase : CloseEase;

    private void ApplyCaptureAffinity()
    {
        if (!_sourceReady) return;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;

        // Keep the Island visible in normal screenshots during the Q stabilization period. The
        // Q capture service still targets the remembered foreground window and never relies on
        // this affinity flag for context isolation.
        var affinity = _viewModel.Settings.ShowIslandInScreenshots
            ? Interop.NativeMethods.WdaNone
            : Interop.NativeMethods.WdaExcludeFromCapture;
        Interop.NativeMethods.SetWindowDisplayAffinity(hwnd, affinity);
        ApplyUpdateCardWindowStyle();
    }

    // Settings is owned by the Island, so Windows keeps the editor above the pinned overlay.
    public void SetSettingsWindowOpen(bool open)
    {
        _settingsWindowOpen = open;
        Topmost = open || _viewModel.Settings.AlwaysOnTop;
        SyncUpdateAvailablePopup();

        if (!open) return;
        _updateConfirmationCancellation?.Cancel();
        _idleTimer.Stop();
        if (!_hiddenForCapture) ForceShow();
    }

    /// <summary>Force the island back into view (used by the tray "Recenter").</summary>
    public void ForceShow()
    {
        _fullscreenStreak = 0;
        EndGameMode();
        Visibility = Visibility.Visible;
        GlassShell.BeginAnimation(OpacityProperty, null);
        GlassShell.Opacity = 1;
        _dimmed = false;
    }

    // Ensures no acrylic backdrop / window region is left applied. Real acrylic blur cannot be clipped
    // to the rounded pill on a layered (AllowsTransparency) window â€” it fills the whole rectangle and
    // reintroduces the square halo â€” so the frosting is done with WPF layers instead (see XAML).
    private void ApplyFrost()
    {
        if (!_sourceReady) return;
        _position.ApplyBackdropFrost(this, enable: false, _viewModel.IsDarkTheme);
    }

    private bool _lastQSurface, _lastQActive, _lastQComparison;
    private ThemePalette? _lastQPalette;
    private bool _lastQTranslucent;
    private double _lastQFrostInset;

    private void ApplyQTheme()
    {
        var palette = _viewModel.QThemePalette;
        var translucent=_viewModel.Settings.Theme == DynamicIsland.Windows.Models.ThemeMode.Graphite && _viewModel.NativeFrostActive;
        if (palette == _lastQPalette && translucent == _lastQTranslucent && _lastQFrostInset==_viewModel.NativeFrostInset) return;
        _lastQFrostInset=_viewModel.NativeFrostInset;
        _lastQTranslucent=translucent;
        _lastQPalette = palette;
        var values = new Dictionary<string, string>
        {
            ["QPopupSurface"] = palette.Control, ["QSurface"] = palette.Surface, ["QCard"] = palette.Card, ["QControl"] = palette.Control,
            ["QHover"] = palette.Hover, ["QBorder"] = palette.Border, ["QText"] = palette.Text,
            ["QMuted"] = palette.Muted, ["QAccent"] = palette.Accent, ["QSelected"] = palette.Selected,
            ["QUserBubbleBrush"] = _viewModel.Settings.Theme == DynamicIsland.Windows.Models.ThemeMode.Custom ? palette.Selected : palette.IsDark ? "#302B3D" : "#EEE9F8",
            ["QComposerBorderBrush"] = palette.IsDark ? "#4A435A" : "#C9C3D5"
        };
        foreach (var (key, hex) in values)
        {
            var color=(System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            if(translucent) color.A = key switch { "QSurface" => 255, "QCard" => 96, "QControl" => 112, _ => color.A };
            System.Windows.Media.Brush brush = new SolidColorBrush(color);

            brush.Freeze(); Resources[key] = brush;
        }
    }
    private void ViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_orbit != null && (_viewModel.IsExpanded || _viewModel.HasUrgentAlert || _viewModel.CompactVoiceVisible)) EndActivity();
        if (e.PropertyName==nameof(IslandViewModel.IsExpanded) && !_viewModel.IsExpanded && _position.TemporaryDisplay!=null)
        {
            _position.TemporaryDisplay=null;
            if(_homeDisplay!=null) FitDisplay(_homeDisplay);
            _homeDisplay=null;
            _lastFollowDevice="";
        }
        SyncGameAndTrack(e.PropertyName);
        if (e.PropertyName == nameof(IslandViewModel.IsExpanded) && _viewModel.IsExpanded && PlacementEditor.IsVisible)
            PlacementDone(this, new RoutedEventArgs());
        if (e.PropertyName == nameof(IslandViewModel.IsExpanded) && !_viewModel.IsExpanded) GraphiteDeck.CloseDrawer();
        if (e.PropertyName is nameof(IslandViewModel.MeetingTitle) or nameof(IslandViewModel.MeetingWhen)) RefreshActivityLayout();
        if (WorkspaceMenuOpen && !CaptureInterrupted && (e.PropertyName is nameof(IslandViewModel.IsExpanded)
            or nameof(IslandViewModel.ShowQSurface) or nameof(IslandViewModel.IsQActive)
            or nameof(IslandViewModel.CompactVoiceVisible) or nameof(IslandViewModel.HasUrgentAlert)
            or nameof(IslandViewModel.ShowBanner) or nameof(IslandViewModel.TimerEditorOpen))
            && ((e.PropertyName == nameof(IslandViewModel.IsExpanded) && _viewModel.IsExpanded) || !CanOpenWorkspaceFor(_workspaceTab)))
            CloseWorkspaceMenu();
        if (e.PropertyName is nameof(IslandViewModel.UnseenCount) or nameof(IslandViewModel.InteractionProtected)
            or nameof(IslandViewModel.FocusModeEnabled)) SyncInbox();
        if (e.PropertyName is nameof(IslandViewModel.FocusSessionActive) or nameof(IslandViewModel.FocusSessionRemaining))
            RefreshActivityLayout();
        if (_peekId != null && e.PropertyName is (nameof(IslandViewModel.TimerText) or nameof(IslandViewModel.ShowTimerOrb)
            or nameof(IslandViewModel.ShowBanner) or nameof(IslandViewModel.HasUrgentAlert) or nameof(IslandViewModel.IsExpanded)))
            RefreshTimerPeek();
        OnQuotePropertyChanged(e.PropertyName);
        if (e.PropertyName is nameof(IslandViewModel.QThemePalette) or nameof(IslandViewModel.IsDarkTheme)) ApplyQTheme();
        if (e.PropertyName is nameof(IslandViewModel.QCanStop) or nameof(IslandViewModel.QNeedsConsent) or nameof(IslandViewModel.QCanRetry))
            UpdateQPromptComposer();
        if (e.PropertyName == nameof(IslandViewModel.QResponse) && !_viewModel.QCanCopyResponse)
        {
            _qCopyGeneration++;
            QCopyButtonGlyph.Text = "\uE8C8";
            QCopyButtonLabel.Text = "Copy";
        }
        if (e.PropertyName == nameof(IslandViewModel.AccentBrush))
        {
            // Timer tab visuals are set in code because the active state is switched
            // imperatively. Reapply them when artwork changes so the open panel follows
            // the same adaptive accent as the island and timer orb.
            if (_timerPanelOpen)
            {
                SetTimerTabVisual(TimerTabButton, TimerTabContent.Visibility == Visibility.Visible);
                SetTimerTabVisual(AlarmTabButton, AlarmTabContent.Visibility == Visibility.Visible);
                SetTimerTabVisual(StopwatchTabButton, StopwatchTabContent.Visibility == Visibility.Visible);
            }
        }
        else if (e.PropertyName == nameof(IslandViewModel.IsExpanded))
        {
            if (!_viewModel.IsExpanded && EmojiOpen) SetEmojiVisible(false);
            if (_suppressExpandedAnimation) return;
            _position.ApplyWindowStyles(this, _viewModel.Settings, !WorkspaceMenuOpen && !_flowOverlayActive && _viewModel.IsCompact);
            // Dynamic rows (AirPods, timers, quotes) can appear while the island is compact.
            // Recompute the host HWND before expanding; animating only the inner shell leaves the
            // transparent window at its old compact-state height and clips the bottom of the pill.
            ApplyLayout(animate: true);
        }
        else if (e.PropertyName == nameof(IslandViewModel.IsStatsStyle) || e.PropertyName == nameof(IslandViewModel.IsAppleStyle))
        {
            // Hardened: only re-layout when the actual visual mode changed. Spurious
            // PropertyChanged("IsStatsStyle") from unrelated media/battery/audio updates
            // must NOT restart the pill animation (previously caused visible flicker).
            var isStats = _viewModel.IsStatsStyle;
            if (isStats == _lastIsStatsStyle) return;
            _lastIsStatsStyle = isStats;
            if (_timerPanelOpen) return;
            if (_viewModel.IsExpanded)
            {
                // Visual mode changes alter both the active content and its minimum safe height.
                // Re-run the real layout path immediately so Stats never inherits Apple dimensions.
                ApplyLayout(animate: true);
            }
            else
            {
                // Compact visual mode must update immediately without a full morph.
                ApplyVisualMode();
            }
        }
        else if (e.PropertyName == nameof(IslandViewModel.IsQActive) || e.PropertyName == nameof(IslandViewModel.ShowQSurface) || e.PropertyName == nameof(IslandViewModel.QCompareEnabled))
        {
            if (_timerPanelOpen) return;
            if (_lastQSurface == _viewModel.ShowQSurface && _lastQActive == _viewModel.IsQActive && _lastQComparison == _viewModel.QCompareEnabled) return;
            _lastQSurface = _viewModel.ShowQSurface; _lastQActive = _viewModel.IsQActive; _lastQComparison = _viewModel.QCompareEnabled;
            ApplyLayout(animate: false);
            if (_viewModel.ShowQSurface && _viewModel.IsExpanded)
            {
                _collapseTimer.Stop();
                _idleTimer.Stop();
                SetDimmed(false);
                _viewModel.FollowLatestAnswer = true;
                Dispatcher.BeginInvoke(() =>
                {
                    QTranscriptScroll.ScrollToEnd();
                    QPromptBox.Focus();
                    Keyboard.Focus(QPromptBox);
                });
            }
        }
        else if (e.PropertyName == nameof(IslandViewModel.ShowAirPodsCard))
        {
            // AirPods battery/name properties are raised for every BLE packet. Only the card's
            // visibility changes the expanded layout; content updates are handled by bindings.
            var showAirPodsCard = _viewModel.ShowAirPodsCard;
            if (showAirPodsCard == _lastShowAirPodsCard) return;
            _lastShowAirPodsCard = showAirPodsCard;
            if (_timerPanelOpen) return;
            // Keep the transparent host ready even when the card connects while compact. The next
            // expansion must not inherit the smaller host height that was calculated at startup.
            ApplyLayout(animate: _viewModel.IsExpanded);
            Dispatcher.BeginInvoke(() => UpdateLiveWidgetsOverflow(LiveWidgetsScroller), DispatcherPriority.Loaded);
        }
        else if (e.PropertyName == nameof(IslandViewModel.ShowWidgetsPanel))
        {
            var showWidgetsPanel = _viewModel.ShowWidgetsPanel;
            if (showWidgetsPanel == _lastShowWidgetsPanel) return;
            _lastShowWidgetsPanel = showWidgetsPanel;
            if (_timerPanelOpen) return;
            ApplyLayout(animate: _viewModel.IsExpanded);
            Dispatcher.BeginInvoke(() => UpdateLiveWidgetsOverflow(LiveWidgetsScroller), DispatcherPriority.Loaded);
        }
        else if (e.PropertyName == nameof(IslandViewModel.IsAirPodsBannerActive))
        {
            // Ordinary notification and volume changes also invalidate this property.
            // Only a real transition should resize the shell, through its layout owner.
            if (_airPodsBannerVisible != _viewModel.IsAirPodsBannerActive)
            {
                _airPodsBannerVisible = _viewModel.IsAirPodsBannerActive;
                if (_airPodsBannerVisible) PlayAirPodsConnectionIntro();
                if (!_viewModel.IsExpanded && !_timerPanelOpen && MarkupHost.Child == null)
                    ApplyLayout(animate: true);
            }
            SyncNotificationBanner();
        }
        else if (e.PropertyName == nameof(IslandViewModel.HasUrgentAlert))
        {
            // Timer completion notifications arrive on the same cadence as timer ticks. Defer
            // the visual transition to Render and guard the state so the entrance never restarts.
            Dispatcher.BeginInvoke(() => SyncUrgentAlertStrip(animate: true), DispatcherPriority.Render);
        }
        else if (e.PropertyName == nameof(IslandViewModel.ShowTimerOrb))
        {
            // The privacy dot must move with the timer activity orb instead of landing on top of it.
            if (!_timerPanelOpen && !_viewModel.IsExpanded)
            {
                var metrics = Metrics();
                UpdateTimerOrbLayout(metrics.cW, metrics.cH);
                UpdatePrivacyIndicatorLayout(metrics.cW, metrics.cH);
            }
        }
        else if (e.PropertyName == nameof(IslandViewModel.QState) ||
                 e.PropertyName == nameof(IslandViewModel.QShowInlineThinking) ||
                 e.PropertyName == nameof(IslandViewModel.QResponse) ||
                 e.PropertyName == nameof(IslandViewModel.QPromptText))
        {
            if (e.PropertyName == nameof(IslandViewModel.QState))
            {
                var question = _viewModel.QPromptText;
                var ready = _viewModel.QCanRetry;
                if (_viewModel.ShowQSurface && _viewModel.IsExpanded)
                {
                    if (!string.IsNullOrWhiteSpace(question) && question != _lastAnimatedQuestion)
                        SurfaceMotion.Enter(QUserBubble, _viewModel.Settings.AnimationIntensity, 0, 8);
                    if (ready && !_replyActionsReady)
                        SurfaceMotion.Enter(QReplyActions, _viewModel.Settings.AnimationIntensity, 0, 4);
                }
                _lastAnimatedQuestion = question;
                _replyActionsReady = ready;
            }
            ScheduleQTranscriptScroll();
        }
        else if (e.PropertyName == nameof(IslandViewModel.PrivacySeq))
        {
            Dispatcher.BeginInvoke(PlayPrivacyDotIntro, DispatcherPriority.Render);
        }
        else if (e.PropertyName == nameof(IslandViewModel.IsReducedMotion))
        {
            RefreshFlowMotion();
            if (_viewModel.IsReducedMotion && NotifBanner.Visibility == Visibility.Visible)
                PlayNotificationIntro();
        }
        else if (e.PropertyName == nameof(IslandViewModel.BannerSeq))
        {
            // BannerSeq increments once per new Windows notification or volume warning,
            // so the entrance plays exactly once and never restarts mid-display.
            SyncNotificationBanner();
        }
        else if (e.PropertyName == nameof(IslandViewModel.ShowBanner) || e.PropertyName == nameof(IslandViewModel.ShowCompactLockFeedback))
        {
            // Re-anchor to the current compact or expanded shell.
            SyncNotificationBanner();
        }
        else if (e.PropertyName == nameof(IslandViewModel.BannerApp) ||
                 e.PropertyName == nameof(IslandViewModel.BannerTitle) ||
                 e.PropertyName == nameof(IslandViewModel.BannerBody))
            SyncNotificationBanner();
    }

    private void TimerViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TimerAlarmViewModel.ShowLiveTimer)) return;
        var visible = _timerViewModel.ShowLiveTimer;
        if (visible == _liveTimerVisible) return;

        _liveTimerVisible = visible;
        LiveTimerStrip.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (_viewModel.IsExpanded && !_timerPanelOpen)
            ApplyLayout(animate: true);
    }

    private int _notificationAnimationGeneration;
    private int _lastAnimatedBannerSequence = -1;

    private void SyncUrgentAlertStrip(bool animate)
    {
        SyncAlarmFace();
        var shouldShow = _viewModel.HasUrgentAlert || _alarmReceiptActive;
        if (shouldShow == _urgentAlertVisible)
        {
            if (!shouldShow) UrgentAlertStrip.Visibility = Visibility.Collapsed;
            return;
        }

        _urgentAlertVisible = shouldShow;
        UrgentAlertAnchor.Y = AlertOffset;
        UrgentAlertStrip.BeginAnimation(UIElement.OpacityProperty, null);
        UrgentAlertScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        UrgentAlertScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        UrgentAlertTranslate.BeginAnimation(TranslateTransform.YProperty, null);

        if (!shouldShow)
        {
            if (!animate || _viewModel.IsReducedMotion)
            {
                UrgentAlertStrip.Opacity = 0d;
                UrgentAlertStrip.Visibility = Visibility.Collapsed;
                return;
            }

            UrgentAlertStrip.Opacity = 1d;
            var fadeOut = new DoubleAnimation(0d, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (_, _) =>
            {
                if (_viewModel.HasUrgentAlert || _alarmReceiptActive) return;
                UrgentAlertStrip.Visibility = Visibility.Collapsed;
                UrgentAlertScale.ScaleX = UrgentAlertScale.ScaleY = 1d;
                UrgentAlertTranslate.Y = 0d;
            };
            UrgentAlertStrip.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            UrgentAlertTranslate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0d, -6d, TimeSpan.FromMilliseconds(180))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            return;
        }

        UrgentAlertStrip.Visibility = Visibility.Visible;
        if (!animate || _viewModel.IsReducedMotion)
        {
            UrgentAlertStrip.Opacity = 1d;
            UrgentAlertScale.ScaleX = UrgentAlertScale.ScaleY = 1d;
            UrgentAlertTranslate.Y = 0d;
            return;
        }

        UrgentAlertStrip.Opacity = 0d;
        UrgentAlertScale.ScaleX = UrgentAlertScale.ScaleY = 0.94d;
        UrgentAlertTranslate.Y = -10d;
        UrgentAlertStrip.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0d, 1d, TimeSpan.FromMilliseconds(190))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        var reveal = TimeSpan.FromMilliseconds(260);
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        UrgentAlertScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94d, 1d, reveal) { EasingFunction = ease });
        UrgentAlertScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94d, 1d, reveal) { EasingFunction = ease });
        UrgentAlertTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-10d, 0d, reveal) { EasingFunction = ease });
    }

    private void PlayPrivacyDotIntro()
    {
        if (!_viewModel.ShowPrivacyInUse) return;

        if (_viewModel.IsExpanded)
        {
            PlayExpandedPrivacyActivityIntro();
            return;
        }

        PrivacyDotScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PrivacyDotScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        if (_viewModel.IsReducedMotion)
        {
            PrivacyDotScale.ScaleX = PrivacyDotScale.ScaleY = 1d;
            return;
        }

        var reveal = TimeSpan.FromMilliseconds(260);
        var spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };
        PrivacyDotScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.25d, 1d, reveal) { EasingFunction = spring });
        PrivacyDotScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.25d, 1d, reveal) { EasingFunction = spring });
    }

    private void PlayExpandedPrivacyActivityIntro()
    {
        ExpandedPrivacyActivity.BeginAnimation(UIElement.OpacityProperty, null);
        ExpandedPrivacyScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        ExpandedPrivacyScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        ExpandedPrivacyTranslate.BeginAnimation(TranslateTransform.XProperty, null);

        if (_viewModel.IsReducedMotion)
        {
            ExpandedPrivacyActivity.Opacity = 1d;
            ExpandedPrivacyScale.ScaleX = ExpandedPrivacyScale.ScaleY = 1d;
            ExpandedPrivacyTranslate.X = 0d;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(260);
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        ExpandedPrivacyActivity.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(0d, 1d, TimeSpan.FromMilliseconds(180)));
        ExpandedPrivacyScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.96d, 1d, duration) { EasingFunction = ease });
        ExpandedPrivacyScale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.96d, 1d, duration) { EasingFunction = ease });
        ExpandedPrivacyTranslate.BeginAnimation(
            TranslateTransform.XProperty,
            new DoubleAnimation(12d, 0d, duration) { EasingFunction = ease });
    }

    private bool _airPodsBannerVisible;
    private void PlayAirPodsConnectionIntro()
    {
        AirPodsImageScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        AirPodsImageScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        AirPodsImageTranslation.BeginAnimation(TranslateTransform.XProperty, null);
        AirPodsImageTranslation.BeginAnimation(TranslateTransform.YProperty, null);
        AirPodsCompactBanner.BeginAnimation(UIElement.OpacityProperty, null);
        AirPodsConnectionImage.BeginAnimation(UIElement.OpacityProperty, null);
        AirPodsImageScale.ScaleX = AirPodsImageScale.ScaleY = 0.82d;
        AirPodsImageTranslation.X = -6d;
        AirPodsImageTranslation.Y = 2d;
        AirPodsCompactBanner.Opacity = 0d;
        AirPodsConnectionImage.Opacity = 0d;

        if (_viewModel.IsReducedMotion || _viewModel.IsExpanded || _timerPanelOpen)
        {
            AirPodsImageScale.ScaleX = AirPodsImageScale.ScaleY = 1d;
            AirPodsImageTranslation.X = AirPodsImageTranslation.Y = 0d;
            AirPodsCompactBanner.Opacity = 1d;
            AirPodsConnectionImage.Opacity = 1d;
            return;
        }

        AirPodsCompactBanner.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0d, 1d, TimeSpan.FromMilliseconds(160)));
        AirPodsConnectionImage.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0d, 1d, TimeSpan.FromMilliseconds(180)));
        AirPodsImageScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.82d, 1d, TimeSpan.FromMilliseconds(380))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.16 }
        });
        AirPodsImageScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.82d, 1d, TimeSpan.FromMilliseconds(380))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.16 }
        });
        AirPodsImageTranslation.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-6d, 0d, TimeSpan.FromMilliseconds(380))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
        AirPodsImageTranslation.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(2d, 0d, TimeSpan.FromMilliseconds(380))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void PositionNotificationBanner()
    {
        if (_bannerRetracting) return;
        NotifBanner.IsIslandBanner = true;
        var size = GlassShell.VisibleSize;
        // Keep the Island and its activity controls available while a notification
        // arrives. Very short work areas retain the inline fallback so the card fits.
        var inline = _viewModel.ShowNotification && _viewModel.IsCompact && size.Width <= 480 &&
                     AvailableWorkArea.Height < size.Height + Math.Max(80, NotifBanner.DesiredSize.Height) + 24;
        // The inline banner owns the compact hit target until it retracts.
        var ownsSurface = inline && NotifBanner.Visibility == Visibility.Visible;
        GlassShell.IsHitTestVisible = !ownsSurface;
        ActivityGroup.IsHitTestVisible = !ownsSurface;
        ActivityGroup.Opacity = ownsSurface ? 0 : 1;
        NotifBanner.CompactOrigin = inline ? new System.Windows.Size(size.Width, size.Height) : null;
        NotifBanner.IsDetachedBanner = !inline;
        NotificationAnchor.Y = GlassShell.Margin.Top + (inline ? 0 : size.Height + 12d);
        NotifCard.MinHeight = inline ? Math.Max(58, size.Height) : 0;
        if (inline) NotifCard.MinWidth = Math.Max(300, size.Width);
    }

    private bool _bannerRetracting;
    private void ClearBannerMotion()
    {
        ++_notificationAnimationGeneration;
        _bannerRetracting = false;
        NotifBanner.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
        NotifBanner.BeginAnimation(OpacityProperty, null);
        NotifBanner.Width = NotifBanner.Height = double.NaN;
    }

    private void RetractBanner()
    {
        _bannerRetracting = true;
        var generation = ++_notificationAnimationGeneration;
        NotifBanner.Width = NotifBanner.ActualWidth;
        NotifBanner.Height = NotifBanner.ActualHeight;
        GlassShell.IsHitTestVisible = ActivityGroup.IsHitTestVisible = true;
        ActivityGroup.Opacity = 1;
        NotifBanner.IsHitTestVisible = false;
        var close = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(225));
        close.Completed += (_, _) =>
        {
            if (generation != _notificationAnimationGeneration) return;
            NotifBanner.Visibility = Visibility.Collapsed;
            ClearBannerMotion();
            NotifBanner.RevealProgress = 0;
            NotifAppText.Text = NotifTitleText.Text = NotifBodyText.Text = string.Empty;
            PositionNotificationBanner();
            PositionShellAlerts();
            ApplyLayout(false);
        };
        NotifBanner.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(105))
            { BeginTime = TimeSpan.FromMilliseconds(120) });
        NotifBanner.BeginAnimation(NotificationMorphHost.RevealProgressProperty, close);
    }

    private void SyncNotificationBanner()
    {
        var app = _viewModel.BannerApp;
        var title = _viewModel.BannerTitle;
        var body = _viewModel.BannerBody;
        var visible = _viewModel.ShowBanner && !_viewModel.ShowCompactLockFeedback && !CompactAudio.IsVisible && MarkupHost.Child==null && !_viewModel.IsAirPodsBannerActive &&
                      (NotificationContent.HasVisibleText(title) || NotificationContent.HasVisibleText(body));
        var resume = 0d;
        if (_bannerRetracting)
        {
            if (!visible && !_viewModel.IsReducedMotion && MarkupHost.Child == null && !CompactAudio.IsVisible) return;
            // A replacement arriving before the first exit frame must still own
            // an entrance clock. At .82 the inline outline is within a pixel of full size.
            resume = Math.Min(.82, NotifBanner.RevealProgress);
            ClearBannerMotion();
            NotifBanner.Visibility = Visibility.Collapsed;
        }
        else if (!visible && NotifBanner.IsVisible && NotifBanner.RevealProgress >= 1 &&
            NotifBanner.ActualWidth > 0 && NotifBanner.ActualHeight > 0 && !_viewModel.IsReducedMotion &&
            MarkupHost.Child == null && !CompactAudio.IsVisible && !_viewModel.IsAirPodsBannerActive)
        {
            RetractBanner();
            return;
        }
        // Set the actual text before exposing the card. A WPF binding refresh can otherwise
        // show a 60px card containing only the dismiss control for a frame or longer.
        NotifCard.MinWidth = _viewModel.IsLockBannerActive ? 180 : 300;
        NotifCard.MaxWidth = _viewModel.IsLockBannerActive ? 260 : 480;
        NotifContent.Margin = _viewModel.IsLockBannerActive ? new Thickness(0) : new Thickness(0, 0, 30, 0);
        NotifAppText.Visibility = _viewModel.IsLockBannerActive ? Visibility.Collapsed : Visibility.Visible;
        NotifBodyText.Visibility = string.IsNullOrWhiteSpace(body) ? Visibility.Collapsed : Visibility.Visible;
        NotifAppText.Text = visible ? app : string.Empty;
        NotifTitleText.Text = visible ? title : string.Empty;
        NotifBodyText.Text = visible ? body : string.Empty;
        var visibilityChanged = visible != (NotifBanner.Visibility == Visibility.Visible);
        var becomingVisible = visible && visibilityChanged;
        if (!visible || becomingVisible)
        {
            _notificationAnimationGeneration++;
            NotifBanner.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
            NotifBanner.RevealProgress = 0d;
        }
        NotifBanner.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PositionNotificationBanner();
        if (visibilityChanged)
        {
            PositionShellAlerts();
            ApplyLayout(animate: false);
        }
        if (visible && _initialLayoutStabilized && (becomingVisible || _lastAnimatedBannerSequence != _viewModel.BannerSeq))
            PlayNotificationIntro(becomingVisible ? resume : NotifBanner.RevealProgress);
    }

    // BannerSeq owns the entrance, so text refreshes never restart the animation.
    private void PlayNotificationIntro(double start = 0)
    {
        if (!_initialLayoutStabilized) return;
        PositionNotificationBanner();
        _log.Debug($"Banner entrance: seq={_viewModel.BannerSeq}, acceptedToRenderMs={_viewModel.BannerLatencyMilliseconds:0}.");
        _lastAnimatedBannerSequence = _viewModel.BannerSeq;
        var generation = ++_notificationAnimationGeneration;
        NotifBanner.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
        if (_viewModel.IsReducedMotion || start >= 1)
        {
            NotifBanner.RevealProgress = 1d;
            return;
        }
        NotifBanner.RevealProgress = start;
        var duration = _viewModel.Settings.AnimationIntensity == AnimationIntensity.Expressive ? 365 : 315;
        var reveal = new DoubleAnimation(start, 1d, IslandMotion.Retarget(TimeSpan.FromMilliseconds(duration), 1-start, 1));
        Timeline.SetDesiredFrameRate(reveal, 60);
        reveal.Completed += (_, _) =>
        {
            if (generation != _notificationAnimationGeneration) return;
            NotifBanner.RevealProgress = 1d;
            NotifBanner.BeginAnimation(NotificationMorphHost.RevealProgressProperty, null);
        };
        NotifBanner.BeginAnimation(NotificationMorphHost.RevealProgressProperty, reveal);
    }

    // The window is a large, transparent, click-through canvas; only the centred pill is hit-testable
    // and animates. A generous fixed canvas lets the pill auto-grow to fit big text without resizing the
    // HWND (and the area around the pill stays click-through). (pillCompact, pillExpanded, window)
    // Quotes add a footer only when enabled. Keep the original canvas otherwise, because a transparent
    // WPF window has to redraw its whole canvas while the island animates.
    private const double CanvasW = 1200d, BaseCanvasH = 330d;
    private const double QSurfaceExtraHeight = 220d;
    // The Stats dashboard is taller than the Apple activity deck (album art plus three
    // stacked tiles instead of one compact row). Reserve this space even when the user
    // turns auto-grow off so the bottom of the dashboard can never be clipped.
    private const double StatsDashboardExtraHeight = 64d;
    internal (double cW, double cH, double eW, double eH, double winW, double winH) Metrics(
        (double Width, double Height)? workArea = null)
    {
        var available = workArea ?? AvailableWorkArea;
        var quoteSpace = ExpandedQuoteHeight;
        var timerSpace = _liveTimerVisible ? LiveTimerExtraHeight : 0d;
        var statsSpace = _viewModel.IsStatsStyle ? StatsDashboardExtraHeight : 0d;
        var qSpace = _viewModel.ShowQSurface ? QSurfaceExtraHeight : 0d;
        // AirPods and widgets now share one 64-DIP accessory lane.
        var accessorySpace = (_viewModel.ShowGraphiteAccessories && !GraphiteDeck.ReplacesAccessories ? 76d : 0d) + (GraphiteDeck.HasDrawer ? GraphiteDeck.Drawer.Height+14 : 0d);
        // Compact dimensions are user-controlled and deliberately independent from the expanded
        // canvas.  Previously this method ignored IslandWidth/IslandHeight and used a preset for
        // both states, so adjusting the mini island could distort the expanded layout.
        var compactWidth = Math.Clamp(_viewModel.Settings.IslandWidth, 72d, 360d);
        var compactHeight = Math.Clamp(_viewModel.Settings.IslandHeight, 38d, 90d);
        if (_viewModel.ShowPrivacyInUse && _viewModel.InlineSensors) compactWidth=Math.Max(compactWidth,232);
        if (GameLevel.Visibility == Visibility.Visible && !_levelLeaving)
        {
            compactWidth = Math.Min(available.Width - 16, Math.Max(_viewModel.IsTopNotch ? 346 : 326, compactWidth));
            compactHeight = Math.Max(52, compactHeight);
        }
        else if (ClockOnly && !PlacementEditor.IsVisible && !_edgeWatch.IsEnabled && !_settingsWindowOpen)
            compactWidth=Math.Min(compactWidth,Math.Max(136,compactHeight*2.8));
        // Compact voice orb: the island widens (and grows taller for an answer) without expanding.
        if (_viewModel.CompactVoiceWide)
            (compactWidth, compactHeight) = Infrastructure.CompactVoicePolicy.Size(compactWidth, compactHeight, _viewModel.CompactVoiceTall);
        if (_viewModel.QShowCompactComparison)
        {
            compactWidth = Math.Min(Math.Max(compactWidth, 480), Math.Max(72, available.Width - 24));
            compactHeight = Math.Max(compactHeight, 68);
        }
        var (expandedWidth, expandedHeight) = _viewModel.Settings.IslandSize switch
        {
            // The media header, transport controls, and the live-activity cards need 260px+
            // after their outer margins.  The smaller values clipped the entire bottom row,
            // making RAM/network/battery appear to have disappeared.
            IslandSize.Compact => (760d, 244d + quoteSpace + timerSpace + accessorySpace),
            IslandSize.Large => (1040d, 280d + quoteSpace + timerSpace + accessorySpace),
            _ => (880d, 254d + quoteSpace + timerSpace + accessorySpace)
        };
        if (_viewModel.ShowQSurface) { expandedWidth = 810; expandedHeight = 570; }
        if (_viewModel.QShowCompactComparison) { expandedWidth = Math.Max(expandedWidth, 1100); expandedHeight = Math.Max(expandedHeight, 700); }
        // The transparent HWND must be at least as tall as the pill, otherwise WPF clips
        // a correctly measured Stats dashboard at the canvas boundary.
        var windowHeight = Math.Max(BaseCanvasH + quoteSpace + timerSpace, expandedHeight + 104d);
        expandedWidth = WindowSizingPolicy.BoundedDimension(expandedWidth, available.Width);
        expandedHeight = WindowSizingPolicy.BoundedDimension(expandedHeight, available.Height, 76);
        return (compactWidth, compactHeight, expandedWidth, expandedHeight, Math.Min(CanvasW, available.Width), Math.Min(available.Height, Math.Max(windowHeight, expandedHeight + 64)));
    }

    // When auto-grow is on, size the expanded pill to its content so nothing clips.
    private (double W, double H) ExpandedPillSize(
        (double cW, double cH, double eW, double eH, double winW, double winH) m,
        (double Width, double Height) available)
    {
        // Q has a fixed interaction frame. Letting the answer text determine the whole pill height
        // pushes the composer and footer below the shell after a long response. The response card
        // owns a ScrollViewer, so keep the prompt/actions/footer pinned in the reserved Q height.
        if (_viewModel.ShowQSurface) return (m.eW, m.eH);
        try
        {
            // Measure the content unconstrained so trimmed/async text reports its true natural size.
            // StatsOverlay lives inside ExpandedContent, so this measures the exact surface the
            // user sees in either visual style.  The old detached Stats grid is intentionally no
            // longer part of sizing or visibility decisions.
            var content = ExpandedContent;
            if (!content.IsMeasureValid || content.DesiredSize.Height <= 0 ||
                content.DesiredSize.Height >= ExpandedViewport.Height - .5)
                content.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            var d = content.DesiredSize;
            // Auto-grow off keeps the configured width, but it must never suppress mandatory
            // vertical growth. Dynamic rows (AirPods, timer, quotes) can otherwise be arranged
            // below the fixed shell and get cut in half even though the host window is tall enough.
            var w = _viewModel.Settings.AutoGrowPill
                ? Math.Clamp(d.Width + 2, m.eW, Math.Max(m.eW, Math.Min(CanvasW - 24, available.Width - 24)))
                : m.eW;
            var h = WindowSizingPolicy.AntiClippingDimension(m.eH, d.Height + 2 + ExpandedQuoteHeight, m.winH - 12);
            return (WindowSizingPolicy.BoundedDimension(w, available.Width), WindowSizingPolicy.BoundedDimension(h, available.Height, 76));
        }
        catch { return (m.eW, m.eH); }
    }

    // Snap the expanded pill to fit its current content (called as content text changes size).
    private bool _inAutoGrow;
    private bool _expandAnimating;
    private int _pillAnimationGeneration;
    private bool _loggedAnimationStart;
    private bool _loggedAnimationCompletion;
    private bool _autoGrowPending;

    private void ScheduleAutoGrow()
    {
        if (_autoGrowPending || _expandAnimating || !_viewModel.IsExpanded || !_viewModel.Settings.AutoGrowPill) return;
        _autoGrowPending = true;
        _ = Dispatcher.BeginInvoke(() =>
        {
            _autoGrowPending = false;
            if (IsLoaded) UpdateAutoGrow();
        }, DispatcherPriority.Background);
    }

    private void UpdateAutoGrow()
    {
        if (MarkupHost.Child != null || WorkspaceMenuOpen || OverlaySize != null || _timerPanelOpen || _flowOverlayActive ||
            _inAutoGrow || _expandAnimating || !_viewModel.IsExpanded || !_viewModel.Settings.AutoGrowPill) return;
        _inAutoGrow = true;
        try
        {
            var available = AvailableWorkArea;
            var (w, h) = ExpandedPillSize(Metrics(available), available);
            if (Math.Abs(GlassShell.Width - w) > 0.5 || Math.Abs(GlassShell.Height - h) > 0.5)
            {
                // Let the shell and the native window agree on a single destination.
                ApplyLayout(animate: true);
            }
        }
        finally { _inAutoGrow = false; }
    }

    private bool _markupLarge;
    internal void ShowMarkup(FrameworkElement? surface,bool expanded=false)
    {
        if (surface != null && MarkupHost.Child == null)
        {
            if (EmojiOpen) HideEmoji();
            if (CompactAudio.IsVisible) GraphiteDeck.CloseDrawer();
            HideTimerPeek();
        }
        _markupLarge=expanded;
        MarkupHost.Child=surface;
        SyncNotificationBanner();
        ActivityGroup.Visibility=surface==null ? Visibility.Visible : Visibility.Collapsed;
        SyncUpdateProgressCard();
        SyncPanelVisibility();
        _position.ApplyWindowStyles(this,_viewModel.Settings,surface==null && _viewModel.IsCompact);
        if (surface!=null) { _collapseTimer.Stop(); _idleTimer.Stop(); SetDimmed(false); }
        ApplyLayout(true);
    }

    // Keep interrupted editors mounted so annotations, selection and undo survive.
    private bool CaptureOpen => _workspaceStage == WorkspaceStage.Panel && _workspaceTab == WorkspaceTab.Capture;
    private bool CaptureInterrupted => CaptureOpen && (EmojiOpen || _flowOverlayActive);
    private bool MarkupInFront => MarkupHost.Child != null && !WorkspaceMenuOpen && !EmojiOpen && !_flowOverlayActive;

    private void SyncPanelVisibility()
    {
        MarkupHost.Visibility = MarkupInFront ? Visibility.Visible : Visibility.Collapsed;
        if (!CaptureOpen) return;
        // Keep keyboard focus available for dictation into the active note.
        WorkspacePanelHost.Opacity = CaptureInterrupted ? 0 : 1;
        WorkspacePanelHost.IsHitTestVisible = !CaptureInterrupted;
    }

    private void CountdownWidget_Click(object sender, MouseButtonEventArgs e)
    {
        GraphiteDeck.Open("Countdown");
        e.Handled = true;
    }

    private void StockWidget_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StockQuote quote })
        {
            GraphiteDeck.OpenStock(quote.Symbol);
            e.Handled = true;
        }
    }

    private void OnDashboardDrawerChanged()
    {
        AccessoryLane.Visibility = GraphiteDeck.ReplacesAccessories ? Visibility.Collapsed : Visibility.Visible;
        if (!_viewModel.IsExpanded || !IsLoaded) return;

        // Drawer visibility changes invalidate its parent first. The outer grid can
        // still report the previous drawer height until WPF's next measure pass.
        // Refresh just this path before computing the new animation target, even
        // when auto-grow is off and there won't be a later size correction.
        for (DependencyObject? node = GraphiteDeck.Drawer; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement element) element.InvalidateMeasure();
            if (node == ExpandedContent) break;
        }
        ApplyLayout(animate: true);
    }

    private void ApplyLayout(bool animate)
    {
        if (_updateConfirmationCancellation is not null && !CanShowUpdateConfirmation())
            _updateConfirmationCancellation.Cancel();
        var expanded = _viewModel.IsExpanded;
        var available = AvailableWorkArea;
        SyncPanelVisibility();
        LayoutQuote(available);
        var m = Metrics(available);
        ConfigureExpandedContent(m.eW, m.eH);
        if (!expanded && double.IsNaN(ExpandedViewport.Width))
            SizeExpandedViewport(m.eW, m.eH);

        var (targetPillWidth, targetPillHeight) = expanded ? ExpandedPillSize(m, available) : (m.cW, m.cH);
        if (!expanded && _viewModel.IsAirPodsBannerActive && !_timerPanelOpen)
        {
            targetPillWidth = Math.Min(available.Width - 16, Math.Clamp(m.cW + 92, 300, 360));
            targetPillHeight = Math.Max(targetPillHeight, 52);
        }
        if (!expanded && _quoteShelfHeight > 0)
        {
            targetPillWidth = _quoteShelfWidth;
            targetPillHeight += _quoteShelfHeight;
        }
        if (WorkspaceMenuOpen)
            LayoutWorkspaceMenu(available, m.cH, ref targetPillWidth, ref targetPillHeight);
        if (OverlaySize is { } flowSize)
        {
            targetPillWidth = Math.Min(flowSize.Width, Math.Max(100, available.Width - 24));
            targetPillHeight = Math.Min(flowSize.Height, Math.Max(80, available.Height - 24));
            if (EmojiOpen)
            {
                // The dashboard can be wider than the picker. Lay the grid out
                // at its final dimensions before the first frame of the reveal.
                EmojiHost.Width = targetPillWidth - GlassShell.BorderThickness.Left - GlassShell.BorderThickness.Right;
                EmojiHost.Height = targetPillHeight - GlassShell.BorderThickness.Top - GlassShell.BorderThickness.Bottom;
            }
        }
        if (MarkupInFront)
        {
            targetPillWidth=Math.Min(_markupLarge?available.Width-24:580,available.Width-16);
            var markup = MarkupHost.Child;
            markup.Measure(new System.Windows.Size(targetPillWidth, double.PositiveInfinity));
            var contentHeight = Math.Ceiling(markup.DesiredSize.Height);
            targetPillHeight=Math.Min(_markupLarge?available.Height-32:contentHeight,available.Height-24);
        }
        var headerHeight = WorkspaceMenuOpen || (!expanded && _quoteShelfHeight > 0) ? m.cH : targetPillHeight;
        UpdateTimerOrbLayout(WorkspaceMenuOpen || (!expanded && _quoteShelfHeight > 0) ? targetPillWidth : m.cW, m.cH);
        UpdatePrivacyIndicatorLayout(targetPillWidth, headerHeight);
        // The timer panel carries no drop shadow; keep just enough edge room for its 8px
        // top offset so the panel never clips at the HWND boundary.
        const double timerEdgePadding = 12d;
        var desiredWindowHeight = _timerPanelOpen ? Math.Max(m.winH, TimerPanelHeight + timerEdgePadding) : m.winH;
        var desiredWindowWidth = _timerPanelOpen ? Math.Max(m.winW, TimerPanelWidth + timerEdgePadding) : m.winW;
        if (MarkupInFront)
        {
            desiredWindowWidth=Math.Max(desiredWindowWidth,targetPillWidth+12);
            desiredWindowHeight=Math.Max(desiredWindowHeight,targetPillHeight+18);
        }
        if (WorkspaceMenuOpen || OverlaySize != null || _quoteShelfHeight > 0)
            desiredWindowHeight = Math.Max(desiredWindowHeight, targetPillHeight + 20);
        if (WorkspaceMenuOpen)
        {
            desiredWindowWidth = Math.Max(desiredWindowWidth, targetPillWidth + 20);
            if (WorkspaceChoosing)
                desiredWindowHeight = Math.Max(desiredWindowHeight, targetPillHeight + WorkspaceBubbles.Height + 20);
        }
        // Keep the outgoing picker inside the native window until the mask closes.
        if (EmojiOnCanvas && !EmojiOpen)
            desiredWindowHeight = Math.Max(desiredWindowHeight, ActualHeight);
        if (NotifBanner.Visibility == Visibility.Visible && !_timerPanelOpen)
        {
            // Reserve room for banners that extend below the shell
            // so the card never clips at the HWND edge (ShowBanner changes re-run ApplyLayout).
            var shellH = Math.Max(GlassShell.VisibleSize.Height, targetPillHeight);
            const double bannerReserve = 170d;
            desiredWindowHeight = Math.Max(desiredWindowHeight, GlassShell.Margin.Top + shellH + bannerReserve);
        }
        if (Math.Abs(Width - desiredWindowWidth) > 0.5 || Math.Abs(Height - desiredWindowHeight) > 0.5)
        {
            Width = desiredWindowWidth;
            Height = desiredWindowHeight;
        }
        // The transparent HWND stays anchored to the user's main-island position even while the
        // timer host is open. The timer surface is a sibling overlay; using its width here moves
        // the main island for TopLeft/TopRight layouts and makes the overlay look like its owner.
        _position.PositionInitial(this, _viewModel.Settings,
            _timerPanelOpen ? Math.Max(targetPillWidth, TimerPanelWidth) : targetPillWidth,
            _timerPanelOpen ? Math.Max(targetPillHeight, TimerPanelHeight)
                : targetPillHeight + (WorkspaceChoosing ? WorkspaceBubbles.Height : 0));
        // The timer host may be opening or closing while the main shell is changing state. Its
        // overlay owns that transition, so the main shell must settle synchronously and never
        // inherit the timer orb's geometry.
        AnimatePill(animate && !_timerPanelOpen, targetPillWidth, targetPillHeight,
            WorkspaceMenuOpen ? targetPillWidth : m.cW, m.cH);
        if (_timerPanelOpen || _timerPanelHostShown) ApplyTimerPanelHostLayout(animate);
        SyncUpdateProgressCard();
    }

    private void UpdateTimerOrbLayout(double compactWidth, double compactHeight)
    {
        var size = Math.Clamp(compactHeight, 38d, 62d);
        // The two native popup buttons must follow the same diameter as the
        // in-window activities. Keep the resting diameter during a volume change.
        var restingSize = Math.Min(size, Math.Clamp(_viewModel.Settings.IslandHeight, 38d, 62d));
        InboxBubble.Width = InboxBubble.Height = restingSize;
        UpdateBubble.Width = UpdateBubble.Height = restingSize;
        size = restingSize;
        CompactTimerOrb.Width = size;
        CompactTimerOrb.Height = size;
        CompactTimerOrb.Margin = new Thickness(0, 8d + (compactHeight - size) / 2d, 0, 0);
        var airPodsGap = _viewModel.IsAirPodsBannerActive ? 26d : 0d;
        TimerOrbTranslate.X = compactWidth / 2d + 12d + size / 2d + airPodsGap;
        UpdateActivityBubbles();
    }

    private void UpdatePrivacyIndicatorLayout(double activeWidth, double activeHeight)
    {
        // Follow the shell's trailing edge. Expanded mode keeps the orb near the top controls.
        var targetX = activeWidth / 2d + 12d;
        if (!_viewModel.IsExpanded && !_timerPanelOpen && _bubbleLayout.Count > 0)
        {
            var timerOrbSize = Math.Clamp(activeHeight, 38d, 62d);
            var timerOrbRight = TimerOrbTranslate.X + _bubbleLayout.Span - timerOrbSize / 2d;
            // Place privacy to the right of the timer orb with a small optical gap.
            targetX = timerOrbRight + 6d + 9d;
        }
        var targetY = _viewModel.IsExpanded
            ? 12d
            : Math.Max(0d, (activeHeight - 18d) / 2d);

        PrivacyDotTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        PrivacyDotTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        // Position changes are committed immediately. PrivacySeq owns the dot's entrance motion;
        // animating its location during every layout pass caused the visible far-right flicker.
        PrivacyDotTranslate.X = targetX;
        PrivacyDotTranslate.Y = targetY;
    }

    private void ConfigureExpandedContent(double expandedWidth, double expandedHeight)
    {
        var q = _viewModel.ShowQSurface;
        ExpandedContent.Margin = new Thickness(0);
        GraphiteDeck.Visibility = q ? Visibility.Collapsed : Visibility.Visible;
        // Give Q its own bounded layout viewport. Without an explicit height, the parent Grid can
        // arrange the response card at its natural text height and clip the prompt/footer below it.
        var qHeight = q ? expandedHeight : double.NaN;
        var side = q && expandedWidth>=590 && expandedHeight>=395 && _viewModel.Media.HasSession && _viewModel.ShowMedia;
        QPlayer.Visibility=side?Visibility.Visible:Visibility.Collapsed;
        QShell.Margin = new Thickness(0,side ? QPlayer.Height : 0,0,0);
        QShell.CornerRadius = side ? new CornerRadius(0,0,23,23) : new CornerRadius(23);
        QShell.BorderThickness = side ? new Thickness(0) : new Thickness(1);
        if (q) FitAssistantComposer(expandedWidth, expandedHeight-QShell.Margin.Top);
        QContent.Height = qHeight;
        QContent.MaxHeight = q ? qHeight : double.PositiveInfinity;
        QContent.VerticalAlignment = q ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        // Fit the measured shell. A wider, hidden scroll extent used to strand the
        // dashboard's right-hand controls on small or high-DPI displays.
        ExpandedContent.Width = expandedWidth;
        if (!q) GraphiteDeck.FitWidth(expandedWidth);
        ExpandedContent.Height = qHeight;
        SetModeContent(QContent, q);
    }

    // Keep a short answer, its actions and the draft visible together on smaller work areas.
    private void FitAssistantComposer(double width, double height)
    {
        var narrow = width < 825;
        var shortPanel = height < 500;
        QProviderSelector.Width = 108;
        UseScreenCheckBox.Content=width<610 ? "Screen" : "Use screen";
        QModelSelector.Width = narrow ? 125 : 184;
        QEffortSelector.Width = narrow ? 76 : 100;
        QVoiceLabel.Visibility = QVoiceSeparator.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        if (width < 660) QModelSelector.Width = 110;
        QCanvas.Margin = new Thickness(20, 0, 20, shortPanel ? 12 : 22);
        QTranscriptFrame.Margin = shortPanel ? new Thickness(12, 10, 12, 10) : new Thickness(24, 22, 24, 14);
        QUserTurn.Margin = new Thickness(52, 0, 0, shortPanel ? 11 : 24);
        QUserBubble.Padding = new Thickness(14, shortPanel ? 6 : 10, 14, shortPanel ? 6 : 10);
        QAssistantTurn.Margin = new Thickness(0, 0, 0, shortPanel ? 3 : 8);
        QReplyActions.Margin = QQuickActions.Margin = new Thickness(0, shortPanel ? 4 : 14, 0, 0);
        QPromptBox.MaxHeight = shortPanel ? 65 : 120;
        QComposer.Padding = shortPanel ? new Thickness(14, 5, 10, 5) : new Thickness(18, 12, 12, 10);
    }

    private void ApplyVisualMode()
    {
        var expanded = _viewModel.IsExpanded;
        var active = ActiveCompactContent;
        SetModeContent(CompactContent, !expanded && active == CompactContent);
        SetModeContent(StatsCompactContent, !expanded && active == StatsCompactContent);
        // Keep the expanded panel laid out while compact so current widget sizes are ready
        // before the opening animation. Hidden content stays out of rendering and hit testing.
        ExpandedViewport.Visibility = expanded && !EmojiOpen ? Visibility.Visible : Visibility.Hidden;
        SetModeContent(ExpandedContent, expanded && !EmojiOpen, Visibility.Hidden);
        SetModeContent(QContent, expanded && _viewModel.ShowQSurface);
        SetModeContent(StatsExpandedContent, false);
        SetModeContent(StatsOverlay, false);
    }

    // Switching visual modes while the shell is expanded previously changed Visibility only. If an
    // in-flight transition had left the new content at opacity 0, the result was a large blank pill.
    // Reset the full presentation state together so either layout is always immediately usable.
    private static void SetModeContent(UIElement content, bool visible, Visibility inactiveVisibility = Visibility.Collapsed)
    {
        content.BeginAnimation(UIElement.OpacityProperty, null);
        content.Visibility = visible ? Visibility.Visible : inactiveVisibility;
        content.Opacity = visible ? 1d : 0d;
        content.IsHitTestVisible = visible;
    }

    private Grid ActiveCompactContent =>
        _viewModel.IsAppleStyle || _viewModel.IsEdgePill ||
        _viewModel.IsHolePunchMode || _viewModel.QShowCompactComparison ? CompactContent : StatsCompactContent;

    // Lay out the expanded subtree once at its destination size. The shell's rounded clip
    // reveals it during the morph without resizing a ScrollViewer and all its children per frame.
    // Hidden scrollbars retain wheel/keyboard scrolling when a small monitor constrains the shell.
    private void SizeExpandedViewport(double width, double height)
    {
        ExpandedViewport.Width = width;
        ExpandedViewport.Height = Math.Max(1, height - ExpandedQuoteHeight);
        if (ExpandedQuoteHeight > 0)
            QuoteShelf.Margin = new Thickness(0, Math.Max(0, ExpandedViewport.Height - 2), 0, 0);
    }

    // A WPF effect on the layered shell composites the whole changing subtree. Keep
    // the shadow on the settled shell and render the content directly during motion.
    private System.Windows.Media.Effects.Effect? _settledShellEffect;
    private void SuspendPillShadow()
    {
        if (GlassShell.Effect is not { } effect) return;
        _settledShellEffect = effect;
        GlassShell.Effect = null;
    }

    private void RestorePillShadow()
    {
        if (_settledShellEffect is not { } effect) return;
        GlassShell.Effect = effect;
        _settledShellEffect = null;
    }

    private (bool Expanded, bool Q, Grid Compact, double Width, double Height)? _pillTarget;
    private bool _settledExpanded;
    private bool _refreshPillAfterMotion;
    private EventHandler? _pillRender;
    private readonly DispatcherTimer _pillWatchdog = new(DispatcherPriority.Render)
        { Interval = TimeSpan.FromMilliseconds(40) };

    private void AnimatePill(bool animate, double targetW, double targetH, double compactW, double compactH)
    {
        var expanded = _viewModel.IsExpanded;
        var compactContent = ActiveCompactContent;
        var q = _viewModel.ShowQSurface;
        var target = (expanded, q, compactContent, targetW, targetH);
        var canAnimate = !_viewModel.IsReducedMotion && SystemParameters.ClientAreaAnimation && !_timerPanelOpen;
        if (!_workspaceRetarget && !_emojiRetarget && !_flowRetarget && _expandAnimating && canAnimate && _pillTarget is { } running &&
            (!GameLevel.IsVisible || (running.Width == targetW && running.Height == targetH)) &&
            running.Expanded == expanded && running.Q == q && running.Compact == compactContent)
        {
            // Keep the arranged viewport stable while the outline is moving. A widget,
            // notification, or pending binding can report a different extent mid-frame.
            _refreshPillAfterMotion = Math.Abs(running.Width - targetW) > 0.1 ||
                Math.Abs(running.Height - targetH) > 0.1;
            return;
        }
        _refreshPillAfterMotion = false;

        var current = GlassShell.VisibleSize;
        if (expanded && OverlaySize == null) SizeExpandedViewport(targetW, targetH);

        // A layout refresh can retarget an active morph or leave it running. It must not
        // start a new content fade for an idle, already-open panel.
        var generation = ++_pillAnimationGeneration;
        var to = new System.Windows.Size(targetW, targetH);
        var keepVoiceMorph = !expanded && IsCompactVoiceMorphTo(targetW, targetH);
        if (!keepVoiceMorph) _compactVoiceMorphing = false;
        if (!canAnimate || (!animate && !_expandAnimating) || current.IsEmpty ||
            current.Width <= 0 || current.Height <= 0 || current == to || keepVoiceMorph)
        {
            FinishPillMorph(generation, to, keepVoiceMorph);
            return;
        }

        var reversing = _expandAnimating;
        var emojiMotion = EmojiOnCanvas;
        var emojiOpacity = EmojiHost.Opacity;
        var emojiY = _emojiOffset.Y;
        var crossFade = emojiMotion || reversing || _settledExpanded != expanded;
        var compactOpacity = compactContent.Visibility == Visibility.Visible ? compactContent.Opacity : 0d;
        var expandedOpacity = ExpandedContent.Visibility == Visibility.Visible ? ExpandedContent.Opacity : 0d;
        _expandAnimating = true;
        _pillTarget = target;

        GlassShell.BeginAnimation(WidthProperty, null);
        GlassShell.BeginAnimation(HeightProperty, null);
        // Reversing an incomplete opening must not recenter the full-size dashboard
        // inside a smaller layout. Keep its canvas fixed and reverse just the mask.
        var preserveCanvas = reversing && !expanded;
        GlassShell.Width = Math.Max(preserveCanvas ? GlassShell.Width : current.Width, targetW);
        GlassShell.Height = Math.Max(preserveCanvas ? GlassShell.Height : current.Height, targetH);
        SetSurfaceInMotion(GlassShell, moving: true);
        SuspendPillShadow();

        var duration = _workspaceRetarget
            ? TimeSpan.FromMilliseconds(targetH > current.Height ? 275 : 195)
            : _flowRetarget
            ? TimeSpan.FromMilliseconds(targetH > current.Height ? 230 : 180)
            : MainIslandMorphDuration(expanded);
        var dashboardMotion = crossFade && !emojiMotion && !_flowRetarget && !_workspaceRetarget &&
            OverlaySize == null && !q;
        if (dashboardMotion)
        {
            var expressive = _viewModel.Settings.AnimationIntensity == AnimationIntensity.Expressive;
            var speed = _viewModel.Settings.IslandOpeningSpeedPercent / 100d;
            duration = TimeSpan.FromMilliseconds(expanded
                ? (expressive ? 370 : 320) / Math.Sqrt(speed)
                : (expressive ? 235 : 205));
        }
        var resizeMotion = !crossFade && !_workspaceRetarget && !_flowRetarget;
        var growing = targetW * targetH > current.Width * current.Height;
        if (resizeMotion)
            duration = TimeSpan.FromMilliseconds(growing ? 255 : 200);
        if (emojiMotion)
        {
            duration = TimeSpan.FromMilliseconds(EmojiOpen ? 285 : 205);
            if (reversing)
                duration = IslandMotion.Retarget(duration,
                    Math.Max(Math.Abs(current.Height-targetH),Math.Abs(current.Width-targetW)),
                    Math.Max(1, EmojiHost.Height-compactH));
        }
        else if (reversing && !_flowRetarget && !_workspaceRetarget)
            duration = IslandMotion.Retarget(duration,
                Math.Max(Math.Abs(current.Width - targetW), Math.Abs(current.Height - targetH)),
                Math.Max(Math.Abs(ExpandedViewport.ActualWidth - compactW), Math.Abs(ExpandedViewport.ActualHeight - compactH)));
        if (crossFade)
        {
            ExpandedViewport.Visibility = Visibility.Visible;
            var compactMargin = compactContent.Margin;
            compactContent.Width = Math.Max(1, compactW - compactMargin.Left - compactMargin.Right - 2d);
            compactContent.Height = Math.Max(1, compactH - 2d);
            compactContent.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            compactContent.VerticalAlignment = VerticalAlignment.Top;
            if (compactContent != CompactContent) SetModeContent(CompactContent, false);
            if (compactContent != StatsCompactContent) SetModeContent(StatsCompactContent, false);
            ExpandedContent.Visibility = compactContent.Visibility = Visibility.Visible;
            ExpandedContent.IsHitTestVisible = expanded && !emojiMotion;
            compactContent.IsHitTestVisible = !expanded;
            ExpandedContent.Opacity = expandedOpacity;
            compactContent.Opacity = compactOpacity;
        }
        else
        {
            ApplyVisualMode();
        }

        StopPillFrames();
        GlassShell.BeginReveal(current, to);
        // Layered windows can stop receiving render callbacks even while the
        // dispatcher is responsive. Fall back only when the render clock stalls.
        var started = Stopwatch.GetTimestamp();
        var lastSample = TimeSpan.Zero;
        var nextFrameMs = 0d;
        TimeSpan? lastFrame = null;
        _pillRender = (sender, args) =>
        {
            var elapsed = Stopwatch.GetElapsedTime(started);
            var gap = elapsed - lastSample;
            if (args is RenderingEventArgs render)
            {
                if (render.RenderingTime == lastFrame) return;
                lastFrame = render.RenderingTime;
            }
            else if (gap < _pillWatchdog.Interval && elapsed < duration) return;

            if (generation != _pillAnimationGeneration) return;
            // Pace against a 60 Hz timeline rather than the previous callback.
            // A slightly early 60 Hz callback should not halve the effective rate,
            // and a late frame must not create a backlog of work.
            const double frameMs = 1000d / 60;
            const double jitterMs = .5;
            var elapsedMs = elapsed.TotalMilliseconds;
            if (elapsedMs + jitterMs < nextFrameMs && elapsed < duration) return;
            nextFrameMs = Math.Max(nextFrameMs + frameMs, (Math.Floor((elapsedMs + jitterMs) / frameMs) + 1) * frameMs);
            lastSample = elapsed;
            var progress = IslandMotion.Progress(elapsed, duration);
            GlassShell.SetRevealProgress(dashboardMotion ? IslandMotion.Dashboard(progress, expanded)
                : resizeMotion ? IslandMotion.Dashboard(progress, growing)
                : emojiMotion && EmojiOpen ? IslandMotion.Reveal(progress)
                : expanded && OverlaySize == null ? IslandMotion.Expand(progress) : IslandMotion.Smooth(progress));
            if (emojiMotion)
            {
                RenderEmojiTransition(progress, emojiOpacity, emojiY);
                ExpandedContent.Opacity = expandedOpacity * (1 - IslandMotion.Smooth(progress/.32));
                var fade = EmojiOpen ? IslandMotion.Smooth(progress/.30) : IslandMotion.Smooth((progress-.55)/.45);
                compactContent.Opacity = compactOpacity + ((EmojiOpen ? 0 : 1)-compactOpacity)*fade;
            }
            else if (dashboardMotion)
            {
                // Clear the previous face before bringing in the next one. Sample
                // from the displayed opacity so a reversal never flashes either face.
                var leave = 1 - IslandMotion.Smooth(progress / (expanded ? .30 : .38));
                var enter = IslandMotion.Smooth((progress - (expanded ? .24 : .36)) / .55);
                ExpandedContent.Opacity = expanded ? expandedOpacity + (1 - expandedOpacity) * enter : expandedOpacity * leave;
                compactContent.Opacity = expanded ? compactOpacity * leave : compactOpacity + (1 - compactOpacity) * enter;
            }
            else if (crossFade)
            {
                // Keep text on a fixed baseline while the shell moves around it.
                ExpandedContent.Opacity = IslandMotion.ContentOpacity(expandedOpacity, expanded, progress);
                compactContent.Opacity = IslandMotion.ContentOpacity(compactOpacity, !expanded, progress);
            }
            if (progress >= 1) FinishPillMorph(generation, to, keepVoiceMorph: false);
        };
        CompositionTarget.Rendering += _pillRender;
        _pillWatchdog.Tick += _pillRender;
        _pillWatchdog.Start();
        if (!_loggedAnimationStart)
        {
            _loggedAnimationStart = true;
            _log.Info($"Island morph started: expanded={expanded}, from={current.Width:0.#}x{current.Height:0.#}, target={targetW:0.#}x{targetH:0.#}, duration={duration.TotalMilliseconds:0}ms");
        }
    }

    private void StopPillFrames()
    {
        if (_pillRender is null) return;
        _pillWatchdog.Stop();
        _pillWatchdog.Tick -= _pillRender;
        CompositionTarget.Rendering -= _pillRender;
        _pillRender = null;
    }

    private void FinishPillMorph(int generation, System.Windows.Size target, bool keepVoiceMorph)
    {
        if (generation != _pillAnimationGeneration) return;
        StopPillFrames();
        var wasAnimating = _expandAnimating;
        var refreshLayout = _refreshPillAfterMotion;
        _refreshPillAfterMotion = false;
        if (!keepVoiceMorph)
        {
            GlassShell.BeginAnimation(WidthProperty, null);
            GlassShell.BeginAnimation(HeightProperty, null);
            GlassShell.Width = target.Width;
            GlassShell.Height = target.Height;
            GlassShell.EndReveal(target);
            SetSurfaceInMotion(GlassShell, moving: false);
        }
        if (wasAnimating)
        {
            foreach (var compact in new[] { CompactContent, StatsCompactContent })
            {
                compact.Width = double.NaN;
                compact.Height = double.NaN;
                compact.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
                compact.VerticalAlignment = VerticalAlignment.Stretch;
            }
        }

        CompactLane.Width = double.NaN;
        if (!WorkspaceMenuOpen && (!QuoteVisible || _viewModel.IsExpanded))
        {
            CompactLane.Height = double.NaN;
            CompactLane.VerticalAlignment = VerticalAlignment.Stretch;
        }
        var closedEmoji = EmojiOnCanvas && !EmojiOpen;
        if (EmojiOnCanvas) SettleEmoji();
        ApplyVisualMode();
        _settledExpanded = _viewModel.IsExpanded;
        _expandAnimating = false;
        _pillTarget = null;
        SyncUpdateProgressCard();
        if (!keepVoiceMorph) RestorePillShadow();
        if (closedEmoji)
        {
            ApplyLayout(false);
            return;
        }
        if (wasAnimating)
        {
            if (!_loggedAnimationCompletion)
            {
                _loggedAnimationCompletion = true;
                _log.Info($"Island morph completed: expanded={_settledExpanded}, target={target.Width:0.#}x{target.Height:0.#}");
            }
            if (refreshLayout)
                ApplyLayout(animate: false);
            else if (_settledExpanded && !_timerPanelOpen)
                ScheduleAutoGrow();
            LogAirPodsLayoutSnapshot();
        }
    }

    private void ApplyTimerPanelHostLayout(bool animate)
    {
        var width = TimerPanelWidth;
        var height = TimerPanelHeight;
        if (!_timerPanelHostAnimating)
        {
            TimerPanelHost.Width = width;
            TimerPanelHost.Height = height;
        }
        TimerPanelContent.Width = width;
        TimerPanelContent.Height = height;
        TimerPanelContent.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        TimerPanelContent.VerticalAlignment = VerticalAlignment.Top;
        TimerTabContent.Height = AlarmTabContent.Height = StopwatchTabContent.Height = double.NaN;

        if (_timerPanelOpen)
        {
            if (!_timerPanelHostShown)
                BeginTimerPanelHostOpen(animate);
            else if (!_timerPanelHostAnimating && !_timerPanelClosing)
                SetTimerPanelHostSettled();
            return;
        }

        if (!_timerPanelHostShown)
            SetTimerPanelHostHidden();
    }

    private (double Width, double Height, double OffsetX) TimerPanelMorphAnchor()
    {
        if (_viewModel.DisplayTimer is not null)
        {
            var orbSize = Math.Clamp(CompactTimerOrb.Width, 38d, 62d);
            return (orbSize, orbSize, TimerOrbTranslate.X);
        }

        // With no timer activity there is no orb to receive the morph. Land on the visible
        // compact island instead, so the panel never closes into an empty spot beside it.
        return (Math.Max(1d, GlassShell.Width), Math.Max(1d, GlassShell.Height), 0d);
    }

    private void BeginTimerPanelHostOpen(bool animate)
    {
        var generation = ++_timerPanelAnimationGeneration;
        var reversing = _timerPanelClosing && _timerPanelHostShown;
        var currentWidth = TimerPanelHost.Width;
        var currentHeight = TimerPanelHost.Height;
        var currentTranslateX = TimerPanelTranslate.X;
        var currentContentOpacity = TimerPanelContent.Opacity;
        var currentHostOpacity = TimerPanelHost.Opacity;
        var currentCornerRadius = TimerPanelHost.CornerRadius;
        var (anchorWidth, anchorHeight, anchorOffsetX) = TimerPanelMorphAnchor();
        var targetWidth = Math.Max(1d, TimerPanelWidth);
        var targetHeight = Math.Max(1d, TimerPanelHeight);

        StopTimerPanelHostAnimations(preserveCurrent: reversing);
        _timerPanelClosing = false;
        _timerPanelHostShown = true;
        _timerPanelHostAnimating = true;
        TimerPanelHost.Visibility = Visibility.Visible;
        TimerPanelContent.Visibility = Visibility.Visible;
        TimerPanelContent.BeginAnimation(UIElement.OpacityProperty, null);
        TimerPanelContent.Opacity = reversing ? currentContentOpacity : 0d;
        if (!reversing && animate && !_viewModel.IsReducedMotion)
        {
            // Prepare the editor at its fixed destination size before starting any clocks.
            // Otherwise the first hover spends the opening frames creating/measuring controls
            // and the first visible shell can already be most of the way to full size.
            TimerPanelHost.Opacity = 0d;
            TimerPanelHost.Width = targetWidth;
            TimerPanelHost.Height = targetHeight;
            TimerPanelHost.UpdateLayout();
        }
        // Keep the shell present from the first orb-sized frame, just like the main island.
        // Fading the entire host hid the beginning of the growth and exposed it already wide.
        TimerPanelHost.Opacity = reversing ? currentHostOpacity : 1d;
        TimerPanelHost.Width = reversing ? currentWidth : anchorWidth;
        TimerPanelHost.Height = reversing ? currentHeight : anchorHeight;
        TimerPanelHost.CornerRadius = reversing
            ? currentCornerRadius
            : new CornerRadius(Math.Min(anchorWidth, anchorHeight) / 2d);
        TimerPanelHost.IsHitTestVisible = false;
        TimerPanelContent.IsHitTestVisible = false;

        var startWidth = reversing ? currentWidth : anchorWidth;
        var startHeight = reversing ? currentHeight : anchorHeight;
        var startTranslateX = reversing ? currentTranslateX : anchorOffsetX;

        if (!animate || _viewModel.IsReducedMotion)
        {
            SetTimerPanelHostSettled();
            return;
        }

        // Cache the fixed destination content, not the shell whose bitmap changes every frame.
        SetSurfaceInMotion(TimerPanelHost, moving: true);
        TimerPanelContent.CacheMode = new BitmapCache { SnapsToDevicePixels = false };
        TimerPanelTranslate.X = startTranslateX;
        var duration = PillMorphDuration(expanded: true);
        if (reversing) duration = IslandMotion.Retarget(duration, targetWidth - startWidth, targetWidth - anchorWidth);
        var ease = IslandMorphEase(expanded: true);
        TimerPanelHost.BeginAnimation(WidthProperty,
            new DoubleAnimation(startWidth, targetWidth, duration) { EasingFunction = ease });
        TimerPanelTranslate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(startTranslateX, 0d, duration) { EasingFunction = ease });
        var openAnimation = new DoubleAnimation(startHeight, targetHeight, duration) { EasingFunction = ease };
        openAnimation.Completed += (_, _) => FinishTimerPanelHostOpen(generation);
        TimerPanelHost.BeginAnimation(HeightProperty, openAnimation);
        TimerPanelHost.BeginAnimation(Border.CornerRadiusProperty,
            new CornerRadiusAnimation(
                TimerPanelHost.CornerRadius,
                new CornerRadius(TimerPanelNormalCornerRadius),
                duration) { EasingFunction = ease });
        TimerPanelContent.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(TimerPanelContent.Opacity, 1d, TimeSpan.FromMilliseconds(duration.TotalMilliseconds * 0.56d))
            {
                BeginTime = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * 0.12d),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void FinishTimerPanelHostOpen(int generation)
    {
        if (generation != _timerPanelAnimationGeneration || !_timerPanelOpen || _timerPanelClosing) return;
        SetTimerPanelHostSettled();
        RefreshTimerPanelHoverAfterOpen();
        _log.Info("Timer panel orb morph opened");
    }

    private void RefreshTimerPanelHoverAfterOpen()
    {
        if (!_timerPanelOpen || _timerPanelClosing) return;

        if (IsPointerOverTimerPanelHost())
        {
            _timerPanelLeaveTimer.Stop();
        }
        else
        {
            ScheduleTimerPanelAutoClose();
        }
    }

    private void BeginTimerPanelHostClose()
    {
        if (!_timerPanelHostShown) return;

        var generation = ++_timerPanelAnimationGeneration;
        var currentWidth = TimerPanelHost.Width;
        var currentHeight = TimerPanelHost.Height;
        var currentTranslateX = TimerPanelTranslate.X;
        var currentContentOpacity = TimerPanelContent.Opacity;
        var currentHostOpacity = TimerPanelHost.Opacity;
        var currentCornerRadius = TimerPanelHost.CornerRadius;
        var (targetWidth, targetHeight, targetOffsetX) = TimerPanelMorphAnchor();
        StopTimerPanelHostAnimations(preserveCurrent: true);
        _timerPanelClosing = true;
        _timerPanelHostAnimating = true;
        TimerPanelHost.Visibility = Visibility.Visible;
        TimerPanelContent.Visibility = Visibility.Visible;
        TimerPanelHost.IsHitTestVisible = false;
        TimerPanelContent.IsHitTestVisible = false;
        TimerPanelContent.BeginAnimation(UIElement.OpacityProperty, null);
        TimerPanelContent.Opacity = currentContentOpacity;
        TimerPanelHost.Opacity = currentHostOpacity;
        var duration = PillMorphDuration(expanded: false);
        if (_viewModel.IsReducedMotion)
        {
            FinishTimerPanelHostClose(generation);
            return;
        }

        SetSurfaceInMotion(TimerPanelHost, moving: true);
        TimerPanelContent.CacheMode = new BitmapCache { SnapsToDevicePixels = false };
        TimerPanelTranslate.X = currentTranslateX;
        duration = IslandMotion.Retarget(duration, currentWidth - targetWidth, TimerPanelWidth - targetWidth);
        var ease = IslandMorphEase(expanded: false);
        TimerPanelHost.BeginAnimation(WidthProperty,
            new DoubleAnimation(currentWidth, targetWidth, duration) { EasingFunction = ease });
        var closeAnimation = new DoubleAnimation(currentHeight, targetHeight, duration) { EasingFunction = ease };
        closeAnimation.Completed += (_, _) => FinishTimerPanelHostClose(generation);
        TimerPanelHost.BeginAnimation(HeightProperty, closeAnimation);
        TimerPanelTranslate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(currentTranslateX, targetOffsetX, duration) { EasingFunction = ease });
        TimerPanelHost.BeginAnimation(Border.CornerRadiusProperty,
            new CornerRadiusAnimation(
                currentCornerRadius,
                new CornerRadius(Math.Min(targetWidth, targetHeight) / 2d),
                duration) { EasingFunction = ease });
        TimerPanelContent.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(currentContentOpacity, 0d, TimeSpan.FromMilliseconds(duration.TotalMilliseconds * 0.42))
            {
                BeginTime = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * 0.14d),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            });
        // Keep the shell opaque until it reaches the orb. The bound orb replaces it in the
        // completion callback, avoiding a blank gap followed by a suddenly reappearing circle.
    }

    private void FinishTimerPanelHostClose(int generation)
    {
        if (generation != _timerPanelAnimationGeneration || !_timerPanelClosing) return;
        SetTimerPanelHostHidden();
        _timerPanelOpen = false;
        _timerPanelClosing = false;
        _viewModel.TimerEditorOpen = false;
        _viewModel.InteractionProtected = IsKeyboardFocusWithin;
        _position.ApplyWindowStyles(this, _viewModel.Settings, compact: true);
        ApplyLayout(animate: false);
        _log.Info("Timer panel orb morph closed");
    }

    private void SetTimerPanelHostSettled()
    {
        StopTimerPanelHostAnimations(preserveCurrent: false);
        SetSurfaceInMotion(TimerPanelHost, moving: false);
        TimerPanelHost.Visibility = Visibility.Visible;
        TimerPanelContent.Visibility = Visibility.Visible;
        TimerPanelContent.BeginAnimation(UIElement.OpacityProperty, null);
        TimerPanelContent.Opacity = 1d;
        TimerPanelHost.Opacity = 1d;
        TimerPanelHost.CacheMode = null;
        TimerPanelContent.CacheMode = null;
        TimerPanelHost.Width = TimerPanelWidth;
        TimerPanelHost.Height = TimerPanelHeight;
        TimerPanelTranslate.X = TimerPanelTranslate.Y = 0d;
        TimerPanelHost.IsHitTestVisible = true;
        TimerPanelContent.IsHitTestVisible = true;
        _timerPanelHostShown = true;
        _timerPanelHostAnimating = false;
    }

    private void SetTimerPanelHostHidden()
    {
        StopTimerPanelHostAnimations(preserveCurrent: false);
        SetSurfaceInMotion(TimerPanelHost, moving: false);
        TimerPanelHost.Visibility = Visibility.Collapsed;
        TimerPanelHost.Opacity = 0d;
        TimerPanelHost.CacheMode = null;
        TimerPanelContent.CacheMode = null;
        TimerPanelHost.IsHitTestVisible = false;
        TimerPanelContent.Visibility = Visibility.Collapsed;
        TimerPanelContent.IsHitTestVisible = false;
        TimerPanelContent.BeginAnimation(UIElement.OpacityProperty, null);
        TimerPanelContent.Opacity = 0d;
        TimerPanelHost.Width = TimerPanelWidth;
        TimerPanelHost.Height = TimerPanelHeight;
        TimerPanelTranslate.X = TimerPanelTranslate.Y = 0d;
        _timerPanelHostShown = false;
        _timerPanelHostAnimating = false;
    }

    private void StopTimerPanelHostAnimations(bool preserveCurrent)
    {
        var width = TimerPanelHost.Width;
        var height = TimerPanelHost.Height;
        var translateX = TimerPanelTranslate.X;
        var translateY = TimerPanelTranslate.Y;
        var contentOpacity = TimerPanelContent.Opacity;
        var hostOpacity = TimerPanelHost.Opacity;
        var cornerRadius = TimerPanelHost.CornerRadius;
        TimerPanelHost.BeginAnimation(UIElement.OpacityProperty, null);
        TimerPanelContent.BeginAnimation(UIElement.OpacityProperty, null);
        TimerPanelHost.BeginAnimation(WidthProperty, null);
        TimerPanelHost.BeginAnimation(HeightProperty, null);
        TimerPanelHost.BeginAnimation(Border.CornerRadiusProperty, null);
        TimerPanelTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        TimerPanelTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        if (preserveCurrent)
        {
            TimerPanelHost.Opacity = hostOpacity;
            TimerPanelHost.Width = width;
            TimerPanelHost.Height = height;
            TimerPanelTranslate.X = translateX;
            TimerPanelTranslate.Y = translateY;
            TimerPanelContent.Opacity = contentOpacity;
            TimerPanelHost.CornerRadius = cornerRadius;
        }
        else
        {
            TimerPanelHost.Opacity = 0d;
            TimerPanelHost.Width = TimerPanelWidth;
            TimerPanelHost.Height = TimerPanelHeight;
            TimerPanelTranslate.X = TimerPanelTranslate.Y = 0d;
            TimerPanelContent.Opacity = 0d;
            TimerPanelHost.CornerRadius = new CornerRadius(TimerPanelNormalCornerRadius);
        }
    }

    private sealed class CornerRadiusAnimation : AnimationTimeline
    {
        public CornerRadiusAnimation() { }

        public CornerRadiusAnimation(CornerRadius from, CornerRadius to, TimeSpan duration)
        {
            From = from;
            To = to;
            Duration = new Duration(duration);
        }

        public CornerRadius From { get; set; }
        public CornerRadius To { get; set; }
        public IEasingFunction? EasingFunction { get; set; }

        public override Type TargetPropertyType => typeof(CornerRadius);

        protected override Freezable CreateInstanceCore() => new CornerRadiusAnimation
        {
            From = From,
            To = To,
            Duration = Duration,
            EasingFunction = EasingFunction
        };

        public override object GetCurrentValue(
            object defaultOriginValue,
            object defaultDestinationValue,
            AnimationClock animationClock)
        {
            var progress = animationClock.CurrentProgress ?? 1d;
            progress = EasingFunction?.Ease(progress) ?? progress;
            return new CornerRadius(
                Lerp(From.TopLeft, To.TopLeft, progress),
                Lerp(From.TopRight, To.TopRight, progress),
                Lerp(From.BottomRight, To.BottomRight, progress),
                Lerp(From.BottomLeft, To.BottomLeft, progress));
        }

        private static double Lerp(double from, double to, double progress) => from + ((to - from) * progress);
    }

    private void LogAirPodsLayoutSnapshot()
    {
        if (!_viewModel.IsExpanded || !_viewModel.ShowAirPodsCard) return;

        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var cardOrigin = AirPodsCard.TranslatePoint(new System.Windows.Point(0, 0), GlassShell);
                var cardBottom = cardOrigin.Y + AirPodsCard.ActualHeight;
                _log.Info(
                    $"AirPods layout: window={ActualWidth:0.#}x{ActualHeight:0.#}, " +
                    $"shell={GlassShell.ActualWidth:0.#}x{GlassShell.ActualHeight:0.#}, " +
                    $"contentDesired={ExpandedContent.DesiredSize.Width:0.#}x{ExpandedContent.DesiredSize.Height:0.#}, " +
                    $"contentActual={ExpandedContent.ActualWidth:0.#}x{ExpandedContent.ActualHeight:0.#}, " +
                    $"cardY={cardOrigin.Y:0.#}, cardHeight={AirPodsCard.ActualHeight:0.#}, cardBottom={cardBottom:0.#}");
            }
            catch (InvalidOperationException)
            {
                // The visual may be detached if the user collapses the island during this render pass.
            }
        }, DispatcherPriority.Render);
    }

    private void Pill_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _collapseTimer.Stop();
        _idleTimer.Stop();
        SetDimmed(false);
        if (CompactAudio.IsVisible || MarkupHost.Child!=null || GameLevel.IsVisible || WorkspaceMenuOpen || _flowOverlayActive || EmojiOpen) return;
        if (QuoteShelf.IsMouseOver || QuoteRoll.IsMouseOver) return;
        RememberEmojiField();
        // Hovering the compact voice orb pins it open; it never expands the island into the panel.
        if (_viewModel.CompactVoiceVisible) { _viewModel.SetCompactVoiceHovered(true); return; }
        if (_orbit == null && _peekId == null && !_timerPanelOpen && !_edgeWatch.IsEnabled && _viewModel.Settings.ExpandOnHover && !_viewModel.Settings.ClickThroughWhenCompact)
            RequestMainExpansion();
    }

    private void Pill_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (CompactAudio.IsVisible || MarkupHost.Child!=null || GameLevel.IsVisible || WorkspaceMenuOpen || _flowOverlayActive || EmojiOpen) return;
        _viewModel.SetCompactVoiceHovered(false);
        if (_viewModel.CompactVoiceVisible) return; // the orb manages its own hold; never dim it
        if (_viewModel.IsExpanded && _viewModel.ShowQSurface) return;
        if (_timerPanelOpen || OutputDevicePopup.IsOpen || _openIslandMenus.Count > 0) return;
        _collapseTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(100, _viewModel.Settings.CollapseDelayMilliseconds));
        _collapseTimer.Start();
        // Don't dim when click-through is on — the pill can't receive the hover that un-dims it.
        if (_viewModel.Settings.IdleDimming && !_settingsWindowOpen && !_viewModel.Settings.ClickThroughWhenCompact) _idleTimer.Start();
    }

    // Safety net: the island must never get stuck invisible/off-screen. Runs every second.
    private void EnsureHealthy()
    {
        if (_hiddenForCapture) return;
        try
        {
            var legitimatelyHidden = _viewModel.Settings.AutoHideFullscreen && _hiddenForFullscreen;
            if (!legitimatelyHidden && Visibility != Visibility.Visible) Visibility = Visibility.Visible;
            if (!_dimmed && GlassShell.Opacity < 0.99)
            {
                GlassShell.BeginAnimation(OpacityProperty, null);
                GlassShell.Opacity = 1;
            }
            // Re-assert top-most z-order. Windows silently drops a layered tool-window's top-most position
            // after a full-screen app, an explorer.exe restart, RDP/secure-desktop, or a display/GPU change
            // — the window stays "Visible" to WPF but renders behind everything (the "island vanished until
            // I hit Recenter" case). This heartbeat puts it back on top; SWP_NOMOVE/NOSIZE/NOACTIVATE keep
            // it cheap and non-disruptive (no reposition, no focus steal).
            // Raising the owner behind an open Settings window can flash both layered surfaces.
            if (!legitimatelyHidden && Topmost && !_settingsWindowOpen) ReassertTopmost();
            EnsureOnScreen();
        }
        catch { }
    }

    private void ReassertTopmost()
    {
        if (!_sourceReady) return;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero) return;
        Interop.NativeMethods.SetWindowPos(hwnd, Interop.NativeMethods.HwndTopmost, 0, 0, 0, 0,
            Interop.NativeMethods.SwpNoMove | Interop.NativeMethods.SwpNoSize | Interop.NativeMethods.SwpNoActivate);
        RaiseActivityPopups();
    }

    private void EnsureOnScreen()
    {
        if (!_sourceReady) return;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero || !Interop.NativeMethods.GetWindowRect(hwnd, out var r)) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return;
        var minL = screens.Min(s => s.Bounds.Left); var maxR = screens.Max(s => s.Bounds.Right);
        var minT = screens.Min(s => s.Bounds.Top); var maxB = screens.Max(s => s.Bounds.Bottom);
        // Only act if the window has drifted completely off every monitor (e.g. a VDI resolution change).
        if (r.Right <= minL || r.Left >= maxR || r.Bottom <= minT || r.Top >= maxB)
            _position.PositionInitial(this, _viewModel.Settings);
    }

    // Idle dimming: fade the pill when it's been left alone, restore on hover.
    private void SetDimmed(bool dim)
    {
        var target = dim ? Math.Clamp(_viewModel.Settings.IdleOpacityPercent / 100.0, 0.2, 1.0) : 1.0;
        // Dimming the translucent shell also fades its protective material; keep it readable.
        if (_viewModel.Settings.Theme is DynamicIsland.Windows.Models.ThemeMode.Graphite or DynamicIsland.Windows.Models.ThemeMode.OLED) target = 1;
        if (_dimmed == dim && Math.Abs(GlassShell.Opacity - target) < 0.01) return;
        _dimmed = dim;
        if (_viewModel.IsReducedMotion)
        {
            GlassShell.BeginAnimation(OpacityProperty, null);
            GlassShell.Opacity = target;
            return;
        }
        GlassShell.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(280))
        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // Auto-hide while a fullscreen app/game owns the foreground monitor.
    private int _fullscreenStreak;
    private long _updateRestartVisibleSince;

    internal void KeepUpdateRestartVisible()
    {
        _updateRestartVisibleSince = Stopwatch.GetTimestamp();
        ForceShow();
    }

    private void CheckFullscreen()
    {
        if (_hiddenForCapture || _settingsWindowOpen || _flowOverlayActive) return;
        if (_updateRestartVisibleSince != 0 &&
            Stopwatch.GetElapsedTime(_updateRestartVisibleSince) < TimeSpan.FromSeconds(6)) return;
        _updateRestartVisibleSince = 0;
        if (!_viewModel.Settings.AutoHideFullscreen)
        {
            _fullscreenStreak = 0;
            if(_edgeWatch.IsEnabled || _hiddenForFullscreen) EndGameMode();
            return;
        }
        bool fullscreen = false;
        try
        {
            var fg = Interop.NativeMethods.GetForegroundWindow();
            var self = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (fg != nint.Zero && fg != self && fg != Interop.NativeMethods.GetShellWindow() && !IsDesktopOrShell(fg))
            {
                // Never hide for one of our own windows, such as Settings.
                Interop.NativeMethods.GetWindowThreadProcessId(fg, out var pid);
                if (pid != (uint)Environment.ProcessId && Interop.NativeMethods.GetWindowRect(fg, out var r))
                {
                    var screen = System.Windows.Forms.Screen.FromHandle(fg).Bounds;
                    fullscreen = System.Windows.Forms.Screen.FromHandle(self).Bounds == screen && r.Left <= screen.Left && r.Top <= screen.Top
                              && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
                }
            }
        }
        catch { }

        // Debounce: require two consecutive detections before hiding (avoids transient misfires);
        // restore immediately the moment it's no longer fullscreen.
        _fullscreenStreak = fullscreen ? _fullscreenStreak + 1 : 0;
        var hide = _fullscreenStreak >= 2;
        if (!hide) { if (_edgeWatch.IsEnabled) EndGameMode(); return; }
        if (!_edgeWatch.IsEnabled)
        {
            _edgeWatch.Start();
            WatchFullscreenEdge();
        }
    }

    // The desktop ("Progman"/"WorkerW") and the taskbar fill the screen but must not count as fullscreen.
    private static bool IsDesktopOrShell(nint hwnd)
    {
        var sb = new System.Text.StringBuilder(64);
        Interop.NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
        var cls = sb.ToString();
        return cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    // Follow the monitor that owns the foreground window.
    private string _lastFollowDevice = "";
    private bool _switchingScreen;
    private string? _sizedDisplay;
    private void FitDisplay(string device)
    {
        if(_sizedDisplay==device || PlacementEditor.IsVisible)return;
        _sizedDisplay=device;
        RestoreDisplaySize(device);
    }

    private async void CheckFollowScreen()
    {
        var s = _viewModel.Settings;
        var follow = s.OtherDisplays == 0 && (s.FollowActiveScreen || s.PreferredMonitor.StartsWith("Active", StringComparison.OrdinalIgnoreCase));
        if(_switchingScreen || _position.TemporaryDisplay!=null || _dragging || PlacementEditor.IsVisible)return;
        if (!follow)
        {
            _position.FollowDevice=null;
            _lastFollowDevice="";
            var chosen=_position.DisplayDevice(s);
            if(_sizedDisplay!=chosen){FitDisplay(chosen); ApplyLayout(false);}
            return;
        }
        try
        {
            var fg = Interop.NativeMethods.GetForegroundWindow();
            if (fg == nint.Zero) return;
            var dev = System.Windows.Forms.Screen.FromHandle(fg).DeviceName;
            if (dev == _lastFollowDevice || _viewModel.IsExpanded || _viewModel.InteractionProtected ||
                GlassShell.IsMouseOver || _dragging || _orbit!=null || _peekId!=null || PlacementEditor.IsVisible) return;
            var moving=_lastFollowDevice.Length>0;
            _switchingScreen=true;
            if(moving && IsVisible && !_hiddenForFullscreen)
            {
                await PlayPointMotion(false);
                if(!IsLoaded || _viewModel.IsExpanded || _dragging || PlacementEditor.IsVisible || _position.TemporaryDisplay!=null)return;
                if(s.OtherDisplays != 0 || (!s.FollowActiveScreen && !s.PreferredMonitor.StartsWith("Active",StringComparison.OrdinalIgnoreCase)))return;
                dev=System.Windows.Forms.Screen.FromHandle(Interop.NativeMethods.GetForegroundWindow()).DeviceName;
            }
            _position.FollowDevice=dev;
            _lastFollowDevice = dev;
            FitDisplay(dev);
            ApplyLayout(animate: false);
            if (moving && IsVisible && !_hiddenForFullscreen) _=PlayPointMotion(true);
        }
        catch (Exception ex) { _log.Debug($"Could not change display: {ex.Message}"); }
        finally { _switchingScreen=false; }
    }

    // Drag-to-scrub playback, with the same direct click behaviour as before.
    private void ProgressBar_SeekStart(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.ActualWidth <= 0 || !_viewModel.CanSeek) return;
        _scrubbing = true;
        fe.CaptureMouse();
        SeekToPointer(fe, e.GetPosition(fe).X);
        e.Handled = true;
    }

    private void ProgressBar_SeekMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_scrubbing || sender is not FrameworkElement fe || fe.ActualWidth <= 0) return;
        SeekToPointer(fe, e.GetPosition(fe).X);
        e.Handled = true;
    }

    private void ProgressBar_SeekEnd(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && _scrubbing && fe.ActualWidth > 0)
            SeekToPointer(fe, e.GetPosition(fe).X);
        EndScrub(sender as FrameworkElement);
        e.Handled = true;
    }

    private void ProgressBar_SeekCancel(object sender, System.Windows.Input.MouseEventArgs e) => EndScrub(sender as FrameworkElement);

    private void SeekToPointer(FrameworkElement track, double x)
    {
        var fraction = Math.Clamp(x / track.ActualWidth, 0, 1);
        if (_viewModel.SeekCommand.CanExecute(fraction)) _viewModel.SeekCommand.Execute(fraction);
    }

    private void EndScrub(FrameworkElement? track)
    {
        _scrubbing = false;
        if (track?.IsMouseCaptured == true) track.ReleaseMouseCapture();
    }

    // Click album art to open the source app.
    private void AlbumArt_Click(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.Settings.ClickArtOpensApp && _viewModel.Media.HasSession)
        {
            _viewModel.OpenMediaAppCommand.Execute(null);
            e.Handled = true;
        }
    }

    // Output-device row: opens an in-island picker listing active output endpoints; click one to switch default.
    private void OnOutputPickerInput(object sender, PreProcessInputEventArgs e)
    {
        if (!OutputDevicePopup.IsOpen || e.StagingItem.Input is not MouseButtonEventArgs mouse
            || mouse.RoutedEvent != Mouse.PreviewMouseDownEvent || mouse.ChangedButton != MouseButton.Left
            || mouse.ButtonState != MouseButtonState.Pressed
            || OutputDevicePopup.PlacementTarget is not FrameworkElement anchor || !anchor.IsVisible
            || !Interop.NativeMethods.GetCursorPos(out var cursor)) return;
        var point = anchor.PointFromScreen(new System.Windows.Point(cursor.X, cursor.Y));
        if (point.X < 0 || point.Y < 0 || point.X >= anchor.ActualWidth || point.Y >= anchor.ActualHeight) return;
        OutputDevicePopup.IsOpen = false;
        mouse.Handled = true;
    }

    private void ToggleOutputDevicePopup(FrameworkElement? anchor)
    {
        if (OutputDevicePopup.IsOpen) { OutputDevicePopup.IsOpen = false; return; }
        _viewModel.RefreshOutputDevices();
        if (anchor is not null) OutputDevicePopup.PlacementTarget = anchor;
        OutputDevicePopup.IsOpen = true;
    }
    private void OutputDevice_Click(object sender, RoutedEventArgs e)
    {
        ToggleOutputDevicePopup(sender as FrameworkElement);
        e.Handled = true;
    }

    private void OutputDevicePopup_Opened(object? sender, EventArgs e)
    {
        _collapseTimer.Stop(); _idleTimer.Stop(); SetDimmed(false);
        _viewModel.InteractionProtected = true;
    }
    private void OutputDevicePopup_Closed(object? sender, EventArgs e)
    {
        _viewModel.InteractionProtected = MarkupHost.Child!=null || WorkspaceMenuOpen || _timerPanelOpen || IsKeyboardFocusWithin || Mouse.Captured is not null;
        if (!GlassShell.IsMouseOver && !_timerPanelOpen) Pill_MouseLeave(this, null!);
    }

    private void OutputDeviceItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string id })
            _viewModel.SelectOutputDeviceCommand.Execute(id);
        OutputDevicePopup.IsOpen = false;
    }

    private void CollapseButton_Click(object sender, RoutedEventArgs e) => _viewModel.IsExpanded = false;

    // The More button owns its menu placement. Keeping this independent from drag handling prevents WPF
    // from treating the last pointer position as the popup anchor and detaching the menu from the island.
    private void IslandContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.ContextMenu menu) _openIslandMenus.Add(menu);
        _collapseTimer.Stop(); _idleTimer.Stop(); SetDimmed(false);
        _viewModel.InteractionProtected=true;
    }
    private void IslandContextMenu_Closed(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.ContextMenu menu) _openIslandMenus.Remove(menu);
        _viewModel.InteractionProtected=WorkspaceMenuOpen || _timerPanelOpen || OutputDevicePopup.IsOpen || _openIslandMenus.Count > 0 || IsKeyboardFocusWithin || Mouse.Captured is not null;
        if (_openIslandMenus.Count == 0 && !GlassShell.IsMouseOver) Pill_MouseLeave(this,null!);
    }

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && b.ContextMenu is not null)
        {
            b.ContextMenu.PlacementTarget = b;
            b.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            b.ContextMenu.IsOpen = true;
        }
    }

    private void RecenterMenu_Click(object sender, RoutedEventArgs e) => RecenterRequested?.Invoke(this, EventArgs.Empty);
    private void ClipboardMenu_Click(object sender, RoutedEventArgs e) => OpenClipboardRequested?.Invoke(this, EventArgs.Empty);
    private void OnNotificationGroupOpen(object? sender, EventArgs e) => NotificationHistoryPopup.IsOpen = true;
    private void NotificationHistoryMenu_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.OpenNotificationHistoryCommand.Execute(null);
        NotificationHistoryPopup.IsOpen = true;
        e.Handled = true;
    }
    private void CollapseMenu_Click(object sender, RoutedEventArgs e) => _viewModel.IsExpanded = false;

    private void OpenNotification_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            (ReferenceEquals(source, NotifDismissButton) || NotifDismissButton.IsAncestorOf(source)))
        {
            _log.Info("Notification X pressed; dismissing the current banner.");
            _viewModel.DismissCurrentNotificationCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (!_viewModel.ShowNotification) return;
        if (_viewModel.Settings.NotificationHistoryEnabled) ShowHistory();
        else _viewModel.OpenCurrentNotificationCommand.Execute(null);
        e.Handled = true;
    }

    private void DismissNotification_Click(object sender, RoutedEventArgs e)
    {
        _log.Info("Notification X activated; dismissing the current banner.");
        _viewModel.DismissCurrentNotificationCommand.Execute(null);
        e.Handled = true;
    }

    private void OpenHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: NotificationHistoryItem item })
        {
            NotificationHistoryPopup.IsOpen = false;
            _viewModel.OpenNotificationCommand.Execute(item);
        }
        e.Handled = true;
    }

    private void DismissHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: NotificationHistoryItem item })
        {
            if (!_viewModel.IsReducedMotion && sender is FrameworkElement { Parent: Grid { Parent: Border row } })
            {
                row.IsEnabled = false;
                var shrink = new DoubleAnimation(row.ActualHeight, 0, TimeSpan.FromMilliseconds(180))
                    { EasingFunction = IslandMorphEase(true) };
                shrink.Completed += (_, _) => _viewModel.DismissHistoryItemCommand.Execute(item);
                row.ClipToBounds = true;
                row.BeginAnimation(HeightProperty, shrink);
            }
            else _viewModel.DismissHistoryItemCommand.Execute(item);
        }
        e.Handled = true;
    }

    private void Pill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (CompactAudio.IsVisible || MarkupHost.Child!=null || GameLevel.IsVisible) return;
        if (WorkspaceMenuOpen && !CaptureInterrupted) { CloseWorkspaceMenu(); e.Handled = true; return; }
        if (_flowOverlayActive || _viewModel.CompactVoiceVisible) { e.Handled = true; return; }
        if (!_timerPanelOpen && _viewModel.IsCompact)
        {
            RequestMainExpansion();
            e.Handled = true;
        }
    }

    private void RequestMainExpansion()
    {
        if (WorkspaceMenuOpen || _timerPanelOpen || !_viewModel.IsCompact) return;
        if (!_initialLayoutStabilized)
        {
            _mainExpansionPending = true;
            return;
        }
        _viewModel.IsExpanded = true;
    }

    internal void AdjustPlacement()
    {
        _viewModel.IsExpanded=false;
        PlacementEditor.Visibility=Visibility.Visible;
        ApplyLayout(false);
        UpdatePlacement();
    }
    private void UpdatePlacement()
    {
        var s=_viewModel.Settings;
        PlacementLock.Content=s.LockPosition ? "Unlock" : "Lock";
        PlacementEditor.Width=s.IslandWidth;
        PlacementEditor.Height=s.IslandHeight;
        PlacementSize.Text=$"{s.IslandWidth} × {s.IslandHeight}" + (s.LockPosition || s.TopNotchMode ? " · Fixed" : "");
        PlacementEditor.ToolTip=s.LockPosition || s.TopNotchMode ? "Unlock position and disable notch mode in Settings to move." : "Drag to move";
    }
    private void ResizePlacement(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        var s=_viewModel.Settings;
        if (s.LockPosition || s.TopNotchMode) return;
        var handle=(string)((FrameworkElement)sender).Tag;
        if (handle=="Height") s.IslandHeight=Math.Clamp(s.IslandHeight+(int)Math.Round(e.VerticalChange),38,90);
        else s.IslandWidth=Math.Clamp(s.IslandWidth+(int)Math.Round(e.HorizontalChange)*(handle=="Left" ? -2 : 2),72,360);
        UpdatePlacement();
        ApplyLayout(animate:false);
    }
    private void TogglePlacementLock(object sender,RoutedEventArgs e)
    {
        _viewModel.Settings.LockPosition=!_viewModel.Settings.LockPosition;
        UpdatePlacement();
        e.Handled=true;
    }
    internal void PlacementDone(object sender, RoutedEventArgs e)
    {
        var s=_viewModel.Settings;
        var id=_position.DisplayDevice(s);
        s.DisplayPlacements ??= new();
        _sizedDisplay=id;
        var saved=s.DisplayPlacements.GetValueOrDefault(id);
        var manual=s.DefaultPosition==PositionMode.Manual && s.ManualMonitorDeviceName==id;
        s.DisplayPlacements[id]=new(s.IslandWidth,s.IslandHeight,manual?s.ManualLeftPixels:saved?.Left,manual?s.ManualTopPixels:saved?.Top,s.LockPosition);
        PlacementEditor.Visibility=Visibility.Collapsed;
        ApplyLayoutSettings();
        _ = _settingsService.SaveAsync(_viewModel.Settings);
    }
    private void DragGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.Settings.LockPosition || _viewModel.IsTopNotch) return;
        _dragging = true;
        try { DragMove(); }
        catch { }
        finally
        {
            _dragging = false;
            _position.CaptureManualPosition(this, _viewModel.Settings);
            ApplyLayout(animate: false);
            if (!PlacementEditor.IsVisible) _ = _settingsService.SaveAsync(_viewModel.Settings);
        }
        e.Handled = true;
    }

    private void ClipboardButton_Click(object sender, RoutedEventArgs e) => OpenClipboardRequested?.Invoke(this, EventArgs.Empty);
    private void JoinMeeting_Click(object sender, RoutedEventArgs e) { _viewModel.OpenMeetingCommand.Execute(null); e.Handled = true; }
    private void HorizontalScroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer scroller || scroller.ScrollableWidth <= 0d) return;
        scroller.ScrollToHorizontalOffset(
            Math.Clamp(scroller.HorizontalOffset - e.Delta, 0d, scroller.ScrollableWidth));
        e.Handled = true;
    }

    private void LiveWidgetsScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer scroller) return;
        UpdateLiveWidgetsOverflow(scroller);
    }

    private void AccessoryLane_SizeChanged(object sender, SizeChangedEventArgs e) => _viewModel.SetAccessoryLaneWidth(e.NewSize.Width);
    private void LiveWidgetsPreviousButton_Click(object sender, RoutedEventArgs e) { LiveWidgetsScroller.ScrollToHorizontalOffset(Math.Max(0, LiveWidgetsScroller.HorizontalOffset - 160)); e.Handled = true; }
    private void LiveWidgetsScroller_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key=Infrastructure.IslandKeys.ActionKey("Settings and widgets",e);
        if (key is not (Key.Left or Key.Right or Key.Home or Key.End)) return;
        var target = key switch { Key.Home => 0, Key.End => LiveWidgetsScroller.ScrollableWidth, Key.Left => LiveWidgetsScroller.HorizontalOffset - 160, _ => LiveWidgetsScroller.HorizontalOffset + 160 };
        LiveWidgetsScroller.ScrollToHorizontalOffset(Math.Clamp(target, 0, LiveWidgetsScroller.ScrollableWidth)); e.Handled = true;
    }
    private void LiveWidgetsScroller_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) { if (e.NewFocus is FrameworkElement element) element.BringIntoView(); }
    private void LiveWidgetsMoreButton_Click(object sender, RoutedEventArgs e)
    {
        LiveWidgetsScroller.ScrollToHorizontalOffset(
            Math.Clamp(LiveWidgetsScroller.HorizontalOffset + 160d, 0d, LiveWidgetsScroller.ScrollableWidth));
        e.Handled = true;
    }

    private void UpdateLiveWidgetsOverflow(ScrollViewer scroller)
    {
        // Show the fade + chevron only while widget content is clipped on the right.
        var canScrollRight = scroller.ScrollableWidth > 0d &&
            scroller.HorizontalOffset < scroller.ScrollableWidth - 1d;
        LiveWidgetsPreviousButton.Visibility = scroller.HorizontalOffset > 1 ? Visibility.Visible : Visibility.Collapsed;
        var visibility = canScrollRight ? Visibility.Visible : Visibility.Collapsed;
        if (LiveWidgetsFade.Visibility != visibility) LiveWidgetsFade.Visibility = visibility;
        if (LiveWidgetsMoreButton.Visibility != visibility) LiveWidgetsMoreButton.Visibility = visibility;
    }

    private void TimerButton_Click(object sender, RoutedEventArgs e)
    {
        ShowTimerPanel();
        e.Handled = true;
    }

    private void TimerOrb_Press(object sender, MouseButtonEventArgs e)
    {
        // A service popup disappears on press. Its release can land on PeekHit,
        // which spans every activity during the join. Only accept a timer press.
        e.Handled = true;
        if (sender == CompactTimerOrb ? !_viewModel.ShowTimerOrb : _peekId == null || _orbit != null)
            return;
        ShowTimerPanel();
    }

    private void TimerOrb_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        // The orb is a live activity affordance: hovering it should reveal the full
        // timer surface just like Apple's Dynamic Island, without requiring a click.
        if (_viewModel.Settings.StackActivityBubbles && _bubbleLayout.Count > 1)
            _timerHoverDelay.Start();
        else BeginTimerPeek();
    }

    private void TimerPanel_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        ScheduleTimerPanelAutoClose();
    }

    private void TimerPanel_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_timerPanelOpen || _timerPanelClosing) return;
        _timerPanelLeaveTimer.Stop();
    }

    private void TimerOrb_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _timerHoverDelay.Stop();
        // The orb sits above the shell: hovering it opens the panel without the pointer
        // ever entering TimerPanelContent, so its leave must also arm the auto-close.
        ScheduleTimerPanelAutoClose();
    }

    private void ScheduleTimerPanelAutoClose()
    {
        if (!_timerPanelOpen || _timerPanelClosing)
        {
            _timerPanelLeaveTimer.Stop();
            return;
        }

        _timerPanelLeaveTimer.Stop();
        _timerPanelLeaveTimer.Start();
    }

    private void TryAutoCloseTimerPanel()
    {
        if (!_timerPanelOpen || _timerPanelClosing)
        {
            _timerPanelLeaveTimer.Stop();
            return;
        }

        // The panel is deliberately non-hit-testable during its morph. Never close it
        // based on the stale hover target that existed before the new surface settled.
        if (_timerPanelHostAnimating)
        {
            ScheduleTimerPanelAutoClose();
            return;
        }

        if (IsPointerOverTimerPanelHost())
        {
            _timerPanelLeaveTimer.Stop();
            return;
        }

        // During a click-open, the cursor can still be over the compact island that
        // launched this morph even when WPF has not delivered MouseEnter for the new
        // host yet. Treat that launch surface as hover and keep checking until it exits.
        if (CompactTimerOrb.IsMouseOver || IsPointerOverGlassShell())
        {
            ScheduleTimerPanelAutoClose();
            return;
        }

        if (Mouse.Captured is not null)
        {
            ScheduleTimerPanelAutoClose();
            return;
        }

        _timerPanelLeaveTimer.Stop();
        System.Windows.Input.Keyboard.ClearFocus();
        CloseTimerPanel();
    }

    private bool IsPointerOverTimerPanelHost()
    {
        if (!TimerPanelHost.IsVisible || TimerPanelHost.ActualWidth <= 0 || TimerPanelHost.ActualHeight <= 0 ||
            PresentationSource.FromVisual(TimerPanelHost) is null)
            return false;
        if (!Interop.NativeMethods.GetCursorPos(out var cursor)) return true;

        var point = TimerPanelHost.PointFromScreen(new System.Windows.Point(cursor.X, cursor.Y));
        return point.X >= 0 && point.Y >= 0
            && point.X <= TimerPanelHost.ActualWidth
            && point.Y <= TimerPanelHost.ActualHeight;
    }

    private bool IsPointerOverGlassShell()
    {
        if (GlassShell.ActualWidth <= 0 || GlassShell.ActualHeight <= 0 ||
            PresentationSource.FromVisual(GlassShell) is null) return true;
        if (!Interop.NativeMethods.GetCursorPos(out var cursor)) return true;

        var point = GlassShell.PointFromScreen(new System.Windows.Point(cursor.X, cursor.Y));
        return point.X >= 0 && point.Y >= 0
            && point.X <= GlassShell.ActualWidth
            && point.Y <= GlassShell.ActualHeight;
    }

    public void ShowTimerPanel()
    {
        HideTimerPeek();
        if (_timerPanelClosing)
        {
            _timerPanelLeaveTimer.Stop();
            BeginTimerPanelHostOpen(animate: true);
            _timerPanelLeaveTimer.Start();
            return;
        }
        if (_timerPanelOpen)
        {
            RefreshTimerPanelHoverAfterOpen();
            return;
        }

        _collapseTimer.Stop();
        _timerPanelLeaveTimer.Stop();
        _idleTimer.Stop();
        SetDimmed(false);
        if (_viewModel.IsExpanded)
        {
            _suppressExpandedAnimation = true;
            _viewModel.IsExpanded = false;
            _suppressExpandedAnimation = false;
        }
        _viewModel.TimerEditorOpen = true;
        _viewModel.InteractionProtected = true;
        ShowTimerTab();
        // These view-model changes can synchronously raise ShowBanner and refresh layout.
        // Commit the open state afterwards so that refresh cannot settle the hidden timer
        // host at full size before the explicit animated layout below gets to open it.
        _timerPanelOpen = true;
        ForceShow();
        _position.ApplyWindowStyles(this, _viewModel.Settings, compact: false);
        ApplyLayout(animate: true);
        _timerPanelLeaveTimer.Start();
        _log.Info("In-island timer panel opened");
    }

    public void ToggleTimerPanel()
    {
        if (_timerPanelOpen) CloseTimerPanel();
        else ShowTimerPanel();
    }

    public void CloseTimerPanel()
    {
        _timerPanelLeaveTimer.Stop();
        if (!_timerPanelOpen || _timerPanelClosing) return;
        // Keep TimerEditorOpen true until the host has finished shrinking. This keeps the compact orb
        // hidden underneath the panel and lets the separate host land exactly on its orb geometry.
        BeginTimerPanelHostClose();
        _log.Info("In-island timer panel closed");
    }

    private void CloseTimerPanel_Click(object sender, RoutedEventArgs e)
    {
        CloseTimerPanel();
        e.Handled = true;
    }

    private void TimerTab_Click(object sender, RoutedEventArgs e)
    {
        ShowTimerTab();
        e.Handled = true;
    }

    private void AlarmTab_Click(object sender, RoutedEventArgs e)
    {
        ShowAlarmTab();
        e.Handled = true;
    }

    private void StopwatchTab_Click(object sender, RoutedEventArgs e)
    {
        ShowStopwatchTab();
        e.Handled = true;
    }

    private void TimerViewModel_ShowAlarmTabRequested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(ShowAlarmTab);
    }

    private void AnimateTimerTab(Grid next)
    {
        if (!_timerPanelOpen || _timerPanelHostAnimating || next.Visibility == Visibility.Visible) return;
        int Index(Grid tab) => tab == TimerTabContent ? 0 : tab == AlarmTabContent ? 1 : 2;
        var current = TimerTabContent.IsVisible ? TimerTabContent : AlarmTabContent.IsVisible ? AlarmTabContent : StopwatchTabContent;
        SurfaceMotion.Enter(next, _viewModel.Settings.AnimationIntensity, Index(next) > Index(current) ? 10 : -10, 0);
    }

    public void ShowAlarmTab()
    {
        AnimateTimerTab(AlarmTabContent);
        TimerTabContent.Visibility = Visibility.Collapsed;
        AlarmTabContent.Visibility = Visibility.Visible;
        StopwatchTabContent.Visibility = Visibility.Collapsed;
        SetTimerTabVisual(TimerTabButton, false);
        SetTimerTabVisual(AlarmTabButton, true);
        SetTimerTabVisual(StopwatchTabButton, false);
        TimerHeaderIcon.Text = "\uE7B7";
        TimerFooterBorder.Visibility = Visibility.Visible;
        TimerHeaderTitle.Text = "Alarm";
        TimerHeaderSubtitle.Text = "Wake up. Do more.";
        TimerFooterText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TimerAlarmViewModel.AlarmStateText)));
    }

    public void ShowTimerTab()
    {
        AnimateTimerTab(TimerTabContent);
        TimerTabContent.Visibility = Visibility.Visible;
        AlarmTabContent.Visibility = Visibility.Collapsed;
        StopwatchTabContent.Visibility = Visibility.Collapsed;
        SetTimerTabVisual(TimerTabButton, true);
        SetTimerTabVisual(AlarmTabButton, false);
        SetTimerTabVisual(StopwatchTabButton, false);
        TimerHeaderIcon.Text = "\uE916";
        TimerFooterBorder.Visibility = Visibility.Collapsed;
        TimerHeaderTitle.Text = "Timer";
        TimerHeaderSubtitle.Text = "Set a duration. Stay focused.";
        TimerFooterText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TimerAlarmViewModel.TimerFooterText)));
    }

    public void ShowStopwatchTab()
    {
        AnimateTimerTab(StopwatchTabContent);
        TimerTabContent.Visibility = Visibility.Collapsed;
        AlarmTabContent.Visibility = Visibility.Collapsed;
        StopwatchTabContent.Visibility = Visibility.Visible;
        SetTimerTabVisual(TimerTabButton, false);
        SetTimerTabVisual(AlarmTabButton, false);
        SetTimerTabVisual(StopwatchTabButton, true);
        TimerHeaderIcon.Text = "\uE916";
        TimerFooterBorder.Visibility = Visibility.Visible;
        TimerHeaderTitle.Text = "Stopwatch";
        TimerHeaderSubtitle.Text = "Focus. Create. Get things done.";
        TimerFooterText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TimerAlarmViewModel.StopwatchText)));
    }

    private void SetTimerTabVisual(System.Windows.Controls.Button button, bool active)
    {
        button.Background = active
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC1,0xAD,0xFF))
            : System.Windows.Media.Brushes.Transparent;
        button.BorderBrush = active
            ? _viewModel.IslandDividerBrush
            : System.Windows.Media.Brushes.Transparent;
        button.Foreground = active
            ? System.Windows.Media.Brushes.Black
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9C, 0xB0, 0xCE));
    }
    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    private void GraphiteOutputRequested(object sender, RoutedEventArgs e)
    {
        GraphiteDeck.Open("Outputs");
    }

    // ---- Command palette integration ----

    /// <summary>Distance from the window top to the bottom of the glass shell (DIP), used to
    /// place the palette just below the island.</summary>
    public double ShellBottomDips => GlassShell.Margin.Top + GlassShell.ActualHeight;
    public Rect PaletteAnchorBounds
    {
        get
        {
            var source = PresentationSource.FromVisual(this);
            var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            // During a collapse WPF retains the full expanded canvas. The clip
            // shrinks around its midpoint, so follow the painted capsule.
            var size = GlassShell.VisibleSize;
            if (size.Width <= 0 || size.Height <= 0) size = GlassShell.RenderSize;
            var point = GlassShell.PointToScreen(new System.Windows.Point(
                (GlassShell.ActualWidth - size.Width) * .5, 0));
            return new Rect(transform.Transform(point), size);
        }
    }
    public Rect PaletteWorkArea
    {
        get
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var area = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
            var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            return Rect.Transform(new Rect(area.X, area.Y, area.Width, area.Height), transform);
        }
    }

    public void FocusTimerPanel()
    {
        if (TimerPanelHost.Visibility != Visibility.Visible) return;
        TimerTabButton.Focus();
        Keyboard.Focus(TimerTabButton);
    }

    /// <summary>Fills the Q prompt without submitting, then hands focus to it.</summary>
    public void FocusAssistantComposer() => Dispatcher.BeginInvoke(() =>
    { QPromptBox.Focus(); Keyboard.Focus(QPromptBox); }, DispatcherPriority.Background);
    public void PrefillQPrompt(string? text)
    {
        QPromptBox.Text = text ?? string.Empty;
        UpdateQPromptComposer();
        Dispatcher.BeginInvoke(() =>
        {
            QPromptBox.Focus();
            Keyboard.Focus(QPromptBox);
        }, DispatcherPriority.Background);
    }

    private void QSettingsButton_Click(object sender, RoutedEventArgs e) => OpenQSettingsRequested?.Invoke(this, EventArgs.Empty);
    private void RecenterButton_Click(object sender, RoutedEventArgs e) => RecenterRequested?.Invoke(this, EventArgs.Empty);

    private void QButton_Click(object sender, RoutedEventArgs e)
    {
        if (ChatRequested != null) ChatRequested.Invoke(this, EventArgs.Empty);
        else _ = _viewModel.StartChatAsync();
        e.Handled = true;
    }

    private void QAsk_Click(object sender, RoutedEventArgs e) => _viewModel.SetQMode(DynamicIsland.Q.Core.QMode.Ask);
    private void QSay_Click(object sender, RoutedEventArgs e) => _viewModel.SetQMode(DynamicIsland.Q.Core.QMode.Say);
    private void QAllow_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.AcceptQDisclosure();
        QPromptBox.Focus();
    }
    private async void QCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.QCanCopyResponse) return;
        var generation = ++_qCopyGeneration;
        try
        {
            _viewModel.CopyQResponse();
            QCopyButtonGlyph.Text = "\uE73E";
            QCopyButtonLabel.Text = "Copied";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            QCopyButtonGlyph.Text = "\uE7BA";
            QCopyButtonLabel.Text = "Copy failed · Try again";
        }
        await Task.Delay(1500);
        if (generation != _qCopyGeneration) return;
        QCopyButtonGlyph.Text = "\uE8C8";
        QCopyButtonLabel.Text = "Copy";
    }
    private void QStop_Click(object sender, RoutedEventArgs e) => _viewModel.StopAssistant();
    private async void QQuickAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string prompt } || string.IsNullOrWhiteSpace(prompt)) return;
        if (_qSubmitting || _viewModel.QCanStop || _viewModel.QNeedsConsent) return;
        _viewModel.SetQMode(DynamicIsland.Q.Core.QMode.Ask);
        await SendQuestionAsync(prompt);
    }

    private void ScheduleQTranscriptScroll()
    {
        if (!_sourceReady || _viewModel.QShowComparison || _qScrollPending || !_viewModel.FollowLatestAnswer || !_viewModel.ShowQSurface) return;
        _qScrollPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            _qScrollPending = false;
            if (!_viewModel.FollowLatestAnswer || !_viewModel.ShowQSurface) return;
            QTranscriptScroll.ScrollToEnd();
            QJumpToLatestButton.Visibility = Visibility.Collapsed;
        }, DispatcherPriority.Background);
    }

    private void QTranscriptScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!_sourceReady || _viewModel.QShowComparison || sender is not ScrollViewer viewer || !ReferenceEquals(e.OriginalSource, viewer)) return;
        var atLatest = viewer.ScrollableHeight <= 1 || viewer.VerticalOffset >= viewer.ScrollableHeight - 12;
        if (e.VerticalChange != 0 && e.ExtentHeightChange == 0) _viewModel.FollowLatestAnswer = atLatest;
        if (atLatest && e.ExtentHeightChange < 0) _viewModel.FollowLatestAnswer = true;
        if (e.ExtentHeightChange > 0) ScheduleQTranscriptScroll();
        QJumpToLatestButton.Visibility = viewer.ScrollableHeight > 8 && !_viewModel.FollowLatestAnswer
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void QJumpToLatest_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.FollowLatestAnswer = true;
        QTranscriptScroll.ScrollToEnd();
        QJumpToLatestButton.Visibility = Visibility.Collapsed;
    }

    private async void QRetry_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.QCanRetry) await SendQuestionAsync(_viewModel.QPromptText);
    }

    private void QEdit_Click(object sender, RoutedEventArgs e) => RecallQuestion();

    private bool RecallQuestion()
    {
        if (!_viewModel.QCanRetry || _qSubmitting || _viewModel.QCanStop || QPromptBox.Text.Length != 0) return false;
        QPromptBox.Text = _viewModel.QPromptText;
        QPromptBox.CaretIndex = QPromptBox.Text.Length;
        QPromptBox.Focus();
        return true;
    }

    private void QNew_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.FollowLatestAnswer = true;
        QPromptBox.Clear();
        UpdateQPromptComposer();
        _viewModel.ClearQ();
        _ = _viewModel.StartChatAsync(newConversation: true);
    }
    private void QClose_Click(object sender, RoutedEventArgs e) => _viewModel.ClearQ();
    private async void QMic_Click(object sender, RoutedEventArgs e)
    {
        await _viewModel.StartVoiceAsync();
        QPromptBox.Focus();
    }
    private void QUseScreen_Click(object sender, RoutedEventArgs e) => _viewModel.QUseScreenNext = !_viewModel.QUseScreenNext;
    private async void QRead_Click(object sender, RoutedEventArgs e) => await _viewModel.ReadReplyAsync();
    public void ShowHistory()
    { _viewModel.OpenNotificationHistoryCommand.Execute(null); NotificationHistoryPopup.IsOpen = true; }
    private async void QSend_Click(object sender, RoutedEventArgs e) => await SubmitQPromptAsync();
    internal static bool IsAssistantSubmitKey(Key key, ModifierKeys modifiers) =>
        key == Key.Enter && (modifiers & ModifierKeys.Shift) == 0;

    private async void QPromptBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (Infrastructure.IslandKeys.Is("send",e) || Infrastructure.IslandKeys.Is("newline",e))
        {
            e.Handled=true;
            await HandleAssistantEnterAsync(Infrastructure.IslandKeys.Is("newline",e) ? ModifierKeys.Shift : ModifierKeys.None,e.IsRepeat);
            return;
        }
        if ((e.Key == Key.Up && Keyboard.Modifiers == ModifierKeys.None || Infrastructure.IslandKeys.Is("recall",e)) && !e.IsRepeat && RecallQuestion())
        {
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await HandleAssistantEnterAsync(Keyboard.Modifiers, e.IsRepeat);
    }

    internal async Task HandleAssistantEnterAsync(ModifierKeys modifiers, bool isRepeat = false)
    {
        if (!IsAssistantSubmitKey(Key.Enter, modifiers))
        {
            if (QPromptBox.IsReadOnly) return;
            var insertion = QPromptBox.SelectionStart;
            QPromptBox.SelectedText = Environment.NewLine;
            QPromptBox.CaretIndex = insertion + Environment.NewLine.Length;
            QPromptBox.SelectionLength = 0;
            return;
        }
        if (!isRepeat) await SubmitQPromptAsync();
    }

    private void QPromptBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _viewModel.SetAssistantDraftPresent(!string.IsNullOrWhiteSpace(QPromptBox.Text));
        UpdateQPromptComposer();
    }

    private void UpdateQPromptComposer()
    {
        if (QPromptBox is null || QPromptPlaceholder is null || QSendButton is null) return;
        var hasPrompt = !string.IsNullOrWhiteSpace(QPromptBox.Text);
        QPromptPlaceholder.Visibility = QPromptBox.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        var ready = !_qSubmitting && !_viewModel.QCanStop;
        QSendButton.IsEnabled = hasPrompt && ready && !_viewModel.QNeedsConsent;
        QEditButton.IsEnabled = ready && QPromptBox.Text.Length == 0;
        QEditButton.ToolTip = QPromptBox.Text.Length == 0 ? "Edit the last question (Up)" : "Clear your draft to edit the last question";
        QRetryButton.IsEnabled = ready && !_viewModel.QNeedsConsent;
    }

    private async Task SubmitQPromptAsync()
    {
        var prompt = QPromptBox.Text.Trim();
        if (prompt.Length == 0 || _qSubmitting || _viewModel.QCanStop) return;
        if (_viewModel.QNeedsConsent)
        {
            QTranscriptScroll.ScrollToTop();
            QAllowButton.Focus();
            return;
        }
        QPromptBox.Clear();
        await SendQuestionAsync(prompt);
    }

    private async Task SendQuestionAsync(string prompt)
    {
        if (_qSubmitting || _viewModel.QCanStop || _viewModel.QNeedsConsent) return;
        _qSubmitting = true;
        _viewModel.FollowLatestAnswer = true;
        UpdateQPromptComposer();
        QPromptBox.Focus();
        try { await _viewModel.SubmitQAsync(prompt); }
        finally
        {
            _qSubmitting = false;
            UpdateQPromptComposer();
        }
    }

    private void SystemEventsOnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
        ApplyLayout(animate: false));

    private void SystemEventsOnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => ApplyLayout(animate: false));

    private void SystemEventsOnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
            Dispatcher.BeginInvoke(() =>
            {
                _position.ApplyWindowStyles(this, _viewModel.Settings, !WorkspaceMenuOpen && !_flowOverlayActive && _viewModel.IsCompact);
                _position.PositionInitial(this, _viewModel.Settings);
            });
    }
}
