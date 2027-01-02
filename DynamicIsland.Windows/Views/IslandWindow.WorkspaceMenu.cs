using System.Windows;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private enum WorkspaceStage { Closed, Choices, Joining, Panel, Saved }
    private WorkspaceStage _workspaceStage;
    private WorkspaceTab _workspaceTab;
    private int _workspaceGeneration;
    private bool _workspaceRetarget;
    private WorkspaceBubble[] _workspaceButtons = [];
    private TrayItem? _actionItem;
    private IReadOnlyList<TrayAction> _trayActions = [];
    private int ChoiceCount => _actionItem == null ? _workspaceButtons.Length : _trayActions.Count;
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
                SelectWorkspaceChoice(Array.IndexOf(_workspaceButtons, button));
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
            // The compact context menu stays anchored to the island. Keyboard
            // access to the animated Workspace remains available separately.
            else if (GlassShell.ContextMenu is { } menu)
            {
                menu.PlacementTarget = GlassShell;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
                menu.CustomPopupPlacementCallback = (popup, target, offset) =>
                [
                    new System.Windows.Controls.Primitives.CustomPopupPlacement(
                        new System.Windows.Point((target.Width - popup.Width) / 2, target.Height + 8),
                        System.Windows.Controls.Primitives.PopupPrimaryAxis.Vertical),
                    new System.Windows.Controls.Primitives.CustomPopupPlacement(
                        new System.Windows.Point((target.Width - popup.Width) / 2, -popup.Height - 8),
                        System.Windows.Controls.Primitives.PopupPrimaryAxis.Vertical)
                ];
            }
        };
        PreviewKeyDown += WorkspaceMenuKeyDown;
        WorkspacePanel.CloseRequested += (_, _) => CloseWorkspaceMenu();
        WorkspacePanel.NoteSaved += WorkspaceNoteSaved;
        WorkspacePanelHost.MouseLeftButtonDown += (_, e) => e.Handled = true;
        Deactivated += (_, _) => { if (WorkspaceChoosing) CloseWorkspaceMenu(); };
        Closed += (_, _) => ResetWorkspaceMenu();
        foreach (var overlay in new FrameworkElement[] { FlowOverlay, EmojiHost, TimerPanelHost, UpdateConfirmation })
            overlay.IsVisibleChanged += (_, _) =>
            {
                if (CaptureOpen && (overlay == FlowOverlay || overlay == EmojiHost)) return;
                if (overlay.IsVisible) CloseWorkspaceMenu();
            };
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

    private bool CanOpenWorkspaceFor(WorkspaceTab? direct) => !_timerPanelOpen && !_flowOverlayActive && !EmojiOpen &&
        (MarkupHost.Child == null || direct == WorkspaceTab.Capture) && !CompactAudio.IsVisible
        && !_viewModel.ShowQSurface && !_viewModel.IsQActive && !_viewModel.CompactVoiceVisible
        && !_viewModel.HasUrgentAlert && !_viewModel.ShowBanner && !_viewModel.QShowCompactComparison
        && !OutputDevicePopup.IsOpen && _openIslandMenus.Count == 0 && !UpdateConfirmation.IsVisible
        && !UpdateAvailablePopup.IsOpen && !_viewModel.TimerEditorOpen
        && _flow?.HasHeldText != true;

    internal bool OpenWorkspaceMenu(bool keyboard = false, WorkspaceTab? direct = null)
    {
        if (!IsLoaded || !IsVisible || !CanOpenWorkspaceFor(direct) || WorkspaceMenuOpen) return false;
        HideTimerPeek();
        var area = AvailableWorkArea;
        if (direct!=WorkspaceTab.Capture && (area.Width < 420 || area.Height < 24 + 281 + Metrics(area).cH)) return false;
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
        if (direct is { } page) PresentWorkspace(page);
        else ShowWorkspaceChoices(keyboard);
        return true;
    }

    internal bool OpenTrayActions(TrayItem item, bool keyboard)
    {
        if (_workspaceStage != WorkspaceStage.Panel || _workspaceTab != WorkspaceTab.Tray ||
            TrayActions.IndexOfOriginal(WorkspaceTray, item) < 0) return false;
        _trayActions = TrayActions.For(item);
        _actionItem = item;
        _workspaceStage = WorkspaceStage.Choices;
        ++_workspaceGeneration;
        WorkspacePanel.IsHitTestVisible = false;
        ShowWorkspaceChoices(keyboard);
        return true;
    }

    private void ShowWorkspaceChoices(bool keyboard)
    {
        WorkspaceBubbles.Columns = ChoiceCount;
        for (int i = 0; i < _workspaceButtons.Length; i++)
        {
            var button = _workspaceButtons[i];
            button.Visibility = i < ChoiceCount ? Visibility.Visible : Visibility.Collapsed;
            if (i >= ChoiceCount) continue;
            var (caption, glyph, color) = _actionItem == null ? i switch
            {
                0 => ("Drop Tray", "\uE7B8", "#99D6FF"),
                1 => ("Transfers", "\uE896", "#62EDBA"),
                2 => ("Pinned item", "\uE718", "#C6AFFF"),
                _ => ("Quick Capture", "\uE70F", "#FFB452")
            } : _trayActions[i] switch
            {
                TrayAction.Open => ("Open", "\uE8A7", "#99D6FF"),
                TrayAction.CopyPath => ("Copy path", "\uE71B", "#62EDBA"),
                TrayAction.CopyLink => ("Copy link", "\uE71B", "#62EDBA"),
                TrayAction.ShowInFolder => ("Show in folder", "\uE838", "#FFB452"),
                _ => ("Remove", "\uE738", "#FF726E")
            };
            button.Content = caption;
            button.Tag = glyph;
            button.Foreground = (System.Windows.Media.Brush)new BrushConverter().ConvertFromString(color)!;
            button.ToolTip = caption == "Remove" ? "Remove from tray only" : caption;
        }
        WorkspaceBubbles.Visibility = Visibility.Visible;
        WorkspaceBubbles.IsHitTestVisible = true;
        RefreshWorkspaceMenuLayout();
        if (!IsActive && !AppDataPaths.IsPreview) Activate();
        if (keyboard) _workspaceButtons[0].Focus();
        else WorkspaceBubbles.Focus();
        for (int i = 0; i < ChoiceCount; i++)
        {
            var button = _workspaceButtons[i];
            button.Move(-55, 0);
            button.Move(keyboard && i == 0 ? 10 : 24, _viewModel.IsReducedMotion ? 0 : 175, 14 * i);
        }
    }

    internal void SelectWorkspaceTool(WorkspaceTab tab)
    {
        if (_actionItem == null && Enum.IsDefined(tab)) SelectWorkspaceChoice((int)tab);
    }

    private void ReturnToTray()
    {
        ++_workspaceGeneration;
        _workspaceStage = WorkspaceStage.Panel;
        WorkspaceBubbles.Visibility = Visibility.Collapsed;
        _actionItem = null;
        _trayActions = [];
        WorkspacePanel.IsHitTestVisible = true;
        RefreshWorkspaceMenuLayout();
        WorkspacePanel.FocusTray();
    }

    private async void SelectWorkspaceChoice(int index)
    {
        if (_workspaceStage != WorkspaceStage.Choices || index < 0 || index >= ChoiceCount) return;
        _workspaceStage = WorkspaceStage.Joining;
        var generation = ++_workspaceGeneration;
        WorkspaceBubbles.IsHitTestVisible = false;
        if (!_viewModel.IsReducedMotion)
        {
            for (int i = 0; i < ChoiceCount; i++)
                if (i != index) _workspaceButtons[i].Move(-55, 95);
            if (!await _workspaceButtons[index].MoveAsync(-55, 130) || generation != _workspaceGeneration) return;
        }
        if (_actionItem is { } item)
        {
            var action = _trayActions[index];
            ReturnToTray();
            await WorkspacePanel.ExecuteTrayActionAsync(item, action);
            return;
        }
        PresentWorkspace((WorkspaceTab)index);
    }

    private bool _returnToDashboard;
    internal void OpenNoteShortcut()
    {
        EndActivity();
        if (WorkspaceMenuOpen) CloseWorkspaceMenu();
        _returnToDashboard = _viewModel.IsExpanded;
        if (!OpenWorkspaceMenu(true, WorkspaceTab.Capture))
        {
            _returnToDashboard = false;
            // A shortcut must never launch a separate notes window over another transient surface.
            _=RetryCaptureAsync();
        }
    }

    private int _captureRequest;
    private async Task RetryCaptureAsync()
    {
        int request=++_captureRequest;
        for(int i=0;i<25 && IsLoaded && !WorkspaceMenuOpen;i++)
        {
            await Task.Delay(150);
            if(request!=_captureRequest || WorkspaceMenuOpen || !IsLoaded)return;
            if(!CanOpenWorkspaceFor(WorkspaceTab.Capture))continue;
            _returnToDashboard=_viewModel.IsExpanded;
            if(OpenWorkspaceMenu(true,WorkspaceTab.Capture))return;
        }
        if(IsLoaded && !WorkspaceMenuOpen) ShowWorkspaceMessage("Finish the current action, then open Quick Capture.");
    }

    private void PresentWorkspace(WorkspaceTab tab)
    {
        _workspaceTab = tab;
        _workspaceStage = WorkspaceStage.Panel;
        WorkspaceBubbles.Visibility = Visibility.Collapsed;
        WorkspacePanelHost.Visibility = WorkspacePanel.Visibility = Visibility.Visible;
        WorkspacePanel.Open(this, _workspaceTab);
        RefreshWorkspaceMenuLayout();
        if (!_joinedTray) RevealWorkspacePage(WorkspacePanel);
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
        SurfaceMotion.Enter(page, _viewModel.Settings.AnimationIntensity, 0, 6);
    }

    private void WorkspaceMenuKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Handled || CaptureInterrupted) return;
        if (!WorkspaceMenuOpen)
        {
            if (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift && !OwnsContextMenu(Keyboard.FocusedElement as DependencyObject))
                e.Handled = OpenWorkspaceMenu(keyboard: true);
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_actionItem != null) ReturnToTray();
            else CloseWorkspaceMenu();
            return;
        }
        if (_workspaceStage == WorkspaceStage.Panel && _workspaceTab == WorkspaceTab.Tray &&
            (e.Key == Key.Apps || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)) &&
            WorkspacePanel.TrayList.IsKeyboardFocusWithin && WorkspacePanel.TrayList.SelectedItem is TrayItem selected)
        {
            e.Handled = OpenTrayActions(selected, true);
            return;
        }
        if (_workspaceStage != WorkspaceStage.Choices) return;
        int index = Array.FindIndex(_workspaceButtons, b => b.IsKeyboardFocused);
        int next = e.Key switch
        {
            Key.Left or Key.Up => index <= 0 ? ChoiceCount - 1 : index - 1,
            Key.Right or Key.Down => (index + 1) % ChoiceCount,
            Key.Home => 0,
            Key.End => ChoiceCount - 1,
            Key.Tab => (index + (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? ChoiceCount - 1 : 1)) % ChoiceCount,
            _ => -1
        };
        if (next >= 0)
        {
            _workspaceButtons[next].Focus();
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space)
        {
            SelectWorkspaceChoice(Math.Max(0, index));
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
        var restore = _returnToDashboard;
        var reverse=_joinedTray;
        _joinedTray=false;
        ResetWorkspaceMenu();
        _returnToDashboard = false;
        if (restore && IsVisible && !_flowOverlayActive && !_viewModel.IsExpanded)
        {
            _viewModel.IsExpanded = true;
            return;
        }
        if (!IsLoaded) return;
        _position.ApplyWindowStyles(this, _viewModel.Settings, !_flowOverlayActive && _viewModel.IsCompact);
        if (!IsVisible) { ApplyLayout(animate: false); return; }
        RefreshWorkspaceMenuLayout();
        if(reverse && !restore && !_viewModel.IsReducedMotion && WorkspaceTray.Count>0)
        {
            RefreshActivityLayout();
            _returningTray=true;
            try { OpenOrbit(TrayOrb,true); } finally { _returningTray=false; }
        }
        if (!GlassShell.IsMouseOver) Pill_MouseLeave(this, null!);
    }

    private void ResetWorkspaceMenu()
    {
        if (!WorkspaceMenuOpen) return;
        var wasPanel = _workspaceStage == WorkspaceStage.Panel || _actionItem != null;
        _actionItem = null;
        _trayActions = [];
        WorkspacePanel.IsHitTestVisible = true;
        WorkspacePanelHost.Opacity = 1;
        WorkspacePanelHost.IsHitTestVisible = true;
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
        var trayVisible = _workspaceTab == WorkspaceTab.Tray && (!WorkspaceChoosing || _actionItem != null);
        width = WindowSizingPolicy.BoundedDimension(trayVisible || (!WorkspaceChoosing && _workspaceTab==WorkspaceTab.Capture) ? 620 : 480, available.Width);
        CompactLane.Height = header - 2;
        CompactLane.VerticalAlignment = VerticalAlignment.Top;
        WorkspaceBubbles.Margin = new Thickness(0, GlassShell.Margin.Top + header - 1, 0, 0);
        WorkspaceBubbles.Width = width - 8;
        height = header;
        if (WorkspaceChoosing && _actionItem == null) return;
        var body = _workspaceStage == WorkspaceStage.Saved ? 54 : _workspaceTab == WorkspaceTab.Capture ? 196 : 281;
        WorkspacePanelHost.Margin = new Thickness(0, header - 2, 0, 0);
        WorkspacePanelHost.Height = WindowSizingPolicy.BoundedDimension(body, available.Height - header - (_actionItem == null ? 0 : WorkspaceBubbles.Height));
        height += WorkspacePanelHost.Height;
        if (_actionItem != null)
            WorkspaceBubbles.Margin = new Thickness(0, GlassShell.Margin.Top + height - 1, 0, 0);
    }
}
