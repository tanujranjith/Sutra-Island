using System.Windows;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Infrastructure;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private enum WorkspaceStage { Closed, Choices, Joining, Panel, Saved }
    private WorkspaceStage _workspaceStage;
    private WorkspaceTab _workspaceTab;
    private int _workspaceGeneration;
    private bool _workspaceRetarget;
    private WorkspaceBubble[] _workspaceButtons = [];
    internal bool WorkspaceMenuOpen => _workspaceStage != WorkspaceStage.Closed;
    private bool WorkspaceChoosing => _workspaceStage is WorkspaceStage.Choices or WorkspaceStage.Joining;

    private void InitializeWorkspaceMenu()
    {
        _workspaceButtons = [WorkspaceTrayBubble, WorkspaceTransfersBubble, WorkspacePinnedBubble, WorkspaceCaptureBubble];
        foreach (var button in _workspaceButtons)
        {
            button.Click += (_, e) =>
            {
                e.Handled = true;
                SelectWorkspaceTool((WorkspaceTab)Array.IndexOf(_workspaceButtons, button));
            };
            void Lift(object? sender, RoutedEventArgs e)
            {
                if (_workspaceStage != WorkspaceStage.Choices) return;
                button.Move(button.IsMouseOver || button.IsKeyboardFocused ? 10 : 24, _viewModel.IsReducedMotion ? 0 : 155);
            }
            button.MouseEnter += Lift;
            button.MouseLeave += Lift;
            button.GotKeyboardFocus += Lift;
            button.LostKeyboardFocus += Lift;
        }
        GlassShell.ContextMenuOpening += (_, e) =>
        {
            if (e.Handled || OwnsContextMenu(e.OriginalSource as DependencyObject)) return;
            if (WorkspaceMenuOpen)
            {
                e.Handled = true;
                CloseWorkspaceMenu();
            }
            else if (OpenWorkspaceMenu(e.CursorLeft < 0)) e.Handled = true;
        };
        PreviewKeyDown += WorkspaceMenuKeyDown;
        WorkspacePanel.CloseRequested += (_, _) => CloseWorkspaceMenu();
        WorkspacePanel.NoteSaved += WorkspaceNoteSaved;
        WorkspacePanelHost.MouseLeftButtonDown += (_, e) => e.Handled = true;
        Deactivated += (_, _) => { if (WorkspaceChoosing) CloseWorkspaceMenu(); };
        Closed += (_, _) => ResetWorkspaceMenu();
        foreach (var overlay in new FrameworkElement[] { FlowOverlay, EmojiHost, TimerPanelHost, UpdateConfirmation })
            overlay.IsVisibleChanged += (_, _) => { if (overlay.IsVisible) CloseWorkspaceMenu(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) CloseWorkspaceMenu(); };
        GlassShell.VisibleSizeChanged += (_, _) =>
        {
            if (WorkspaceMenuOpen && !_viewModel.IsExpanded && !_settledExpanded)
                CompactLane.Width = Math.Max(1, GlassShell.VisibleSize.Width - 2);
        };
    }

    private bool OwnsContextMenu(DependencyObject? source)
    {
        // Leave native editing, copy and provider menus alone.
        for (var node = source; node != null && node != GlassShell;
             node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (node is TextBoxBase or System.Windows.Controls.PasswordBox or FrameworkElement { ContextMenu: not null })
                return true;
        return false;
    }

    private bool CanOpenWorkspace => !_timerPanelOpen && !_flowOverlayActive && !EmojiOpen
        && !_viewModel.ShowQSurface && !_viewModel.IsQActive && !_viewModel.CompactVoiceVisible
        && !_viewModel.HasUrgentAlert && !_viewModel.ShowBanner && !_viewModel.QShowCompactComparison
        && !OutputDevicePopup.IsOpen && _openIslandMenus.Count == 0 && !UpdateConfirmation.IsVisible
        && !UpdateAvailablePopup.IsOpen && !_viewModel.TimerEditorOpen && !_viewModel.Settings.AlwaysExpanded
        && _flow?.HasHeldText != true;

    internal bool OpenWorkspaceMenu(bool keyboard = false)
    {
        if (!IsLoaded || !IsVisible || !CanOpenWorkspace || WorkspaceMenuOpen) return false;
        var area = AvailableWorkArea;
        if (area.Width < 420 || area.Height < 24 + 281 + Metrics(area).cH) return false;
        _workspaceStage = WorkspaceStage.Choices;
        SyncUpdateProgressCard();
        ++_workspaceGeneration;
        _collapseTimer.Stop();
        _idleTimer.Stop();
        SetDimmed(false);
        _viewModel.InteractionProtected = true;
        SyncQuoteObscured();
        RefreshWorkspaceGlance();
        _position.ApplyWindowStyles(this, _viewModel.Settings, compact: false);
        if (_viewModel.IsExpanded)
        {
            _suppressExpandedAnimation = true;
            try { _viewModel.IsExpanded = false; }
            finally { _suppressExpandedAnimation = false; }
        }
        WorkspaceBubbles.Visibility = Visibility.Visible;
        WorkspaceBubbles.IsHitTestVisible = true;
        RefreshWorkspaceMenuLayout();
        if (!IsActive && !AppDataPaths.IsPreview) Activate();
        if (keyboard) _workspaceButtons[0].Focus();
        else WorkspaceBubbles.Focus();
        for (int i = 0; i < _workspaceButtons.Length; i++)
        {
            var button = _workspaceButtons[i];
            button.Move(-55, 0);
            button.Move(keyboard && i == 0 ? 10 : 24, _viewModel.IsReducedMotion ? 0 : 380, 75 + 42 * i);
        }
        return true;
    }

    internal async void SelectWorkspaceTool(WorkspaceTab tab)
    {
        if (_workspaceStage != WorkspaceStage.Choices || !Enum.IsDefined(tab)) return;
        _workspaceStage = WorkspaceStage.Joining;
        _workspaceTab = tab;
        var generation = ++_workspaceGeneration;
        WorkspaceBubbles.IsHitTestVisible = false;
        if (!_viewModel.IsReducedMotion)
        {
            for (int i = 0; i < _workspaceButtons.Length; i++)
                _workspaceButtons[i].Move(-55, i == (int)tab ? 315 : 172, i == (int)tab ? 42 : 0);
            // The selected bubble crosses the rim before the shell starts opening.
            await Task.Delay(357);
            if (generation != _workspaceGeneration) return;
        }
        _workspaceStage = WorkspaceStage.Panel;
        WorkspaceBubbles.Visibility = Visibility.Collapsed;
        WorkspacePanelHost.Visibility = WorkspacePanel.Visibility = Visibility.Visible;
        WorkspacePanel.Open(this, tab);
        RefreshWorkspaceMenuLayout();
        RevealWorkspacePage(WorkspacePanel);
    }

    private async void WorkspaceNoteSaved(object? sender, EventArgs e)
    {
        if (_workspaceStage != WorkspaceStage.Panel || _workspaceTab != WorkspaceTab.Capture) return;
        _workspaceStage = WorkspaceStage.Saved;
        var generation = ++_workspaceGeneration;
        WorkspacePanel.ClosePanel();
        WorkspacePanel.Visibility = Visibility.Collapsed;
        WorkspaceSaved.Visibility = Visibility.Visible;
        RefreshWorkspaceMenuLayout();
        RevealWorkspacePage(WorkspaceSaved);
        await Task.Delay(1250);
        if (generation == _workspaceGeneration) CloseWorkspaceMenu();
    }

    private void RevealWorkspacePage(FrameworkElement page)
    {
        page.BeginAnimation(OpacityProperty, null);
        if (_viewModel.IsReducedMotion) return;
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(208))
            { FillBehavior = FillBehavior.Stop, EasingFunction = IslandMorphEase(false) });
    }

    private void WorkspaceMenuKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Handled) return;
        if (!WorkspaceMenuOpen)
        {
            if (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift && !OwnsContextMenu(Keyboard.FocusedElement as DependencyObject))
                e.Handled = OpenWorkspaceMenu(keyboard: true);
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseWorkspaceMenu();
            return;
        }
        if (_workspaceStage != WorkspaceStage.Choices) return;
        int index = Array.FindIndex(_workspaceButtons, b => b.IsKeyboardFocused);
        int next = e.Key switch
        {
            Key.Left or Key.Up => index <= 0 ? 3 : index - 1,
            Key.Right or Key.Down => (index + 1) % 4,
            Key.Home => 0,
            Key.End => 3,
            _ => -1
        };
        if (next >= 0)
        {
            _workspaceButtons[next].Focus();
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space)
        {
            SelectWorkspaceTool((WorkspaceTab)Math.Max(0, index));
            e.Handled = true;
        }
    }

    private void RefreshWorkspaceMenuLayout()
    {
        _workspaceRetarget = true;
        try { ApplyLayout(animate: true); }
        finally { _workspaceRetarget = false; }
    }

    internal void CloseWorkspaceMenu()
    {
        if (!WorkspaceMenuOpen) return;
        ResetWorkspaceMenu();
        if (!IsLoaded) return;
        _position.ApplyWindowStyles(this, _viewModel.Settings, !_flowOverlayActive && _viewModel.IsCompact);
        if (!IsVisible) { ApplyLayout(animate: false); return; }
        RefreshWorkspaceMenuLayout();
        if (!GlassShell.IsMouseOver) Pill_MouseLeave(this, null!);
    }

    private void ResetWorkspaceMenu()
    {
        if (!WorkspaceMenuOpen) return;
        var wasPanel = _workspaceStage == WorkspaceStage.Panel;
        _workspaceStage = WorkspaceStage.Closed;
        SyncUpdateProgressCard();
        ++_workspaceGeneration;
        if (wasPanel) WorkspacePanel.ClosePanel();
        WorkspaceBubbles.Visibility = WorkspacePanelHost.Visibility = Visibility.Collapsed;
        WorkspacePanel.Visibility = WorkspaceSaved.Visibility = Visibility.Collapsed;
        CompactLane.Width = double.NaN;
        _viewModel.InteractionProtected = _timerPanelOpen || OutputDevicePopup.IsOpen || _openIslandMenus.Count > 0 || IsKeyboardFocusWithin;
        RefreshWorkspaceGlance();
        SyncQuoteObscured();
    }

    private void LayoutWorkspaceMenu((double Width, double Height) available, double header,
        ref double width, ref double height)
    {
        width = WindowSizingPolicy.BoundedDimension(480, available.Width);
        CompactLane.Height = header - 2;
        CompactLane.VerticalAlignment = VerticalAlignment.Top;
        WorkspaceBubbles.Margin = new Thickness(0, GlassShell.Margin.Top + header - 1, 0, 0);
        WorkspaceBubbles.Width = width - 8;
        height = header;
        if (WorkspaceChoosing) return;
        var body = _workspaceStage == WorkspaceStage.Saved ? 54 : _workspaceTab == WorkspaceTab.Capture ? 196 : 281;
        WorkspacePanelHost.Margin = new Thickness(0, header - 2, 0, 0);
        WorkspacePanelHost.Height = WindowSizingPolicy.BoundedDimension(body, available.Height - header);
        height += WorkspacePanelHost.Height;
    }
}
