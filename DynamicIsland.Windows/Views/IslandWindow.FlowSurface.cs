using System.Windows;
using DynamicIsland.Q.Core;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Services.Flow;
using Button = System.Windows.Controls.Button;
using Size = System.Windows.Size;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private Size? _flowSize;
    private string _flowScene = "";
    private FlowController.Proposal? _shownProposal;
    private bool _flowRetarget;

    private void HookFlowSurface()
    {
        // Prevent WPF focus navigation (including scroll bar interactions) from
        // activating our HWND while the editor owns a pending selection.
        FlowOverlay.PreviewGotKeyboardFocus += (_, e) => { if (_flowOverlayActive) e.Handled = true; };
        void AddHook() => (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(FlowMouseActivation);
        if (_sourceReady) AddHook();
        else SourceInitialized += (_, _) => AddHook();
    }

    private nint FlowMouseActivation(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        // Mouse actions must leave the original caret and selection in their app.
        if (message != 0x0021 || !_flowOverlayActive) return 0; // WM_MOUSEACTIVATE
        handled = true;
        return 3; // MA_NOACTIVATE
    }

    private void FlowControl_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_flow is null || sender is not Button { Tag: string action }) return;
        if (_flow.Review != null) { _flow.ResolveReview(action); return; }
        switch (action)
        {
            case "Pause": _flow.PauseOrResume(); break;
            case "Finish": _flow.FinishRecording(); break;
            case "Cancel": _flow.CancelRecording(); break;
        }
    }

    private void PresentFlowSurface()
    {
        if (_flow is not { } flow) return;
        var state = flow.Status.State;
        var active = state != FlowState.Idle;
        var review = flow.Review;
        var mode = flow.Mode;
        var settings = _viewModel.Settings;
        var listening = state == FlowState.Listening;
        var processing = state is FlowState.Released or FlowState.Polishing;
        var controls = listening && (mode != "Hold" || settings.FlowBar || settings.FlowPartial);
        var compactHold = listening && !controls;
        var handsFree = listening && mode == "Hands-free";
        var showMode = (listening || processing) && mode is not ("Hold" or "Hands-free");
        var scene = review?.Mode + "/" + (listening ? mode : processing ? "Processing" : state.ToString());
        var changed = scene != _flowScene || review != _shownProposal;
        _flowScene = scene;
        _shownProposal = review;
        if (changed)
        {
            _collapseTimer.Stop();
            _idleTimer.Stop();
            if (active)
            {
                SetDimmed(false);
                if (_timerPanelOpen) CloseTimerPanel();
                if (_hiddenForFullscreen && !_hiddenForCapture)
                {
                    _hiddenForFullscreen = false;
                    Visibility = Visibility.Visible;
                }
            }
            FlowOverlay.IsHitTestVisible = active;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != 0)
            {
                const long noActivate = 0x08000000; // WS_EX_NOACTIVATE
                var style = Interop.NativeMethods.GetWindowLongPtr(hwnd, Interop.NativeMethods.GwlExStyle).ToInt64();
                var next = active ? style | noActivate : style & ~noActivate;
                if (next != style) Interop.NativeMethods.SetWindowLongPtr(hwnd, Interop.NativeMethods.GwlExStyle, (nint)next);
            }
            _position.ApplyWindowStyles(this, settings, !active && _viewModel.IsCompact);
        }

        Size? target = null;
        static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
        var copied = state == FlowState.Copied;
        FlowCopiedNotice.Visibility = Visible(copied);
        CopiedMessage.Text = copied ? flow.Status.Detail : "";
        CopiedMessage.MaxWidth=Math.Max(150, Math.Min(350, AvailableWorkArea.Width-100));
        // Hands-free keeps the dot matrix visible through release and polishing.
        bool finishing = processing && mode == "Hold" && review == null && (settings.FlowPartial || settings.FlowBar);
        FlowFinishing.Visibility=Visible(finishing);
        FlowListening.Visibility = Visible(review == null && !copied && !finishing);
        FlowReview.Visibility = Visible(review != null);
        if (finishing) target=new Size(238,52);
        else if (copied)
            target = new Size(Math.Min(420, Math.Max(240, AvailableWorkArea.Width - 32)), 68);
        else if (review != null)
        {
            FlowReviewTitle.Text = review.Mode switch
            {
                "Cleanup" => "Review cleanup", "Edit" => "Suggested edit", "Write" => "Draft",
                "Edit selection" => "Review selection", _ => "Confirm Island action"
            };
            FlowReviewIcon.State = review.Confirmation == "Apply" ? QRunState.Complete : QRunState.Ready;
            FlowReviewIcon.Expression = review.Confirmation == "Apply" ? SutraMascotExpression.Happy : SutraMascotExpression.Open;
            FlowOriginal.Text = review.Original ?? "";
            var compare = FlowOriginal.Text.Length > 0;
            var cleanup = review.Mode == "Cleanup";
            FlowSourcePanel.Visibility = FlowResultLabel.Visibility = Visible(compare);
            FlowSourceLabel.Text = cleanup ? "As spoken" : "Original selection";
            FlowResultLabel.Text = cleanup ? "Cleaned text" : "Suggested edit";
            FlowUseOriginal.Visibility = Visible(compare && cleanup);
            FlowDraft.Text = review.Text;
            FlowAcceptLabel.Text = review.Mode switch
            {
                "Edit" => "Replace selection", "Write" => "Insert", "Cleanup" => "Insert cleaned", _ => review.Confirmation
            };
            FlowAccept.Tag = review.Confirmation;
            AutomationProperties.SetName(FlowAccept, FlowAcceptLabel.Text);
            FlowAlternatives.Visibility = Visible(review.Confirmation == "Apply" && review.Mode != "Cleanup");
            if (changed) FlowScroll.ScrollToTop();
            var area = AvailableWorkArea;
            var sideBySide = compare && review.Mode == "Edit" && area.Width >= 760;
            var width = Math.Min(sideBySide ? 806 : 570, Math.Max(260, area.Width - 32));
            var narrow = width < 430;
            System.Windows.Controls.DockPanel.SetDock(FlowAccept,
                narrow ? System.Windows.Controls.Dock.Top : System.Windows.Controls.Dock.Right);
            FlowAccept.Margin = narrow ? new Thickness(0, 0, 0, 6) : new Thickness(0);
            FlowComparison.ColumnDefinitions[1].Width = sideBySide
                ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            System.Windows.Controls.Grid.SetColumn(FlowResultPanel, sideBySide ? 1 : 0);
            System.Windows.Controls.Grid.SetRow(FlowResultPanel, sideBySide ? 0 : 1);
            FlowSourcePanel.Margin = sideBySide ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 14);
            FlowResultPanel.Margin = sideBySide ? new Thickness(18, 0, 0, 0) : new Thickness(0);
            FlowComparison.Measure(new Size(Math.Max(160, width - 74), double.PositiveInfinity));
            var needed = 142 + FlowComparison.DesiredSize.Height + (narrow ? 40 : 0);
            target = new Size(width, Math.Clamp(needed, 192, Math.Max(192, Math.Min(430, area.Height - 64))));
        }
        else
        {
            FlowDraft.Text = FlowOriginal.Text = "";
            FlowCancel.Visibility = Visible(controls || processing && showMode);
            FlowPause.Visibility = FlowFinish.Visibility = Visible(controls);
            FlowClock.Visibility = Visible(listening);
            FlowHoldMic.Visibility = FlowShortcut.Visibility = Visible(compactHold);
            if (compactHold)
            {
                var shortcut = string.IsNullOrWhiteSpace(settings.FlowHoldKey)
                    ? settings.FlowPushKey.Replace("Right", "Right ") : settings.FlowHoldKey;
                FlowShortcutText.Text = shortcut;
                FlowShortcut.ToolTip = $"Release {shortcut} to insert";
            }
            FlowMode.Visibility = Visible(showMode || controls);
            FlowLabel.Visibility = Visible(showMode || controls);
            var withPlayer=handsFree && _viewModel.Media.HasSession && _viewModel.ShowMedia;
            FlowPlayback.Visibility=Visible(withPlayer);
            var inset = listening || showMode ? 18 : 0;
            FlowStrip.Margin = new Thickness(inset, withPlayer ? 44 : 0, inset, 0);
            FlowSymbol.State = processing ? QRunState.Thinking : flow.Paused ? QRunState.Ready : QRunState.Listening;
            FlowSymbol.Expression = !processing && flow.Paused ? SutraMascotExpression.Flat : SutraMascotExpression.Open;
            FlowLabel.Text = mode switch
            {
                "Edit" => processing ? "Editing…" : "Edit selection",
                "Write" => processing ? "Drafting…" : "Write for me",
                "Action" => "Island action",
                "Hands-free" => flow.Paused ? "Paused" : "Hands-free",
                "Hold" => flow.Paused ? "Paused" : "Listening",
                _ => "Writing"
            };
            FlowClock.Text = $"{flow.Elapsed / 60000:00}:{flow.Elapsed / 1000 % 60:00}";
            FlowPause.Content = flow.Paused ? "\uE768" : "\uE769";
            FlowPause.ToolTip = flow.Paused ? "Resume" : "Pause";
            AutomationProperties.SetName(FlowPause, (string)FlowPause.ToolTip);
            FlowDots.Opacity = listening && flow.Paused ? .32 : 1;
            var caption = "";
            if (listening)
            {
                // Keep the last recognized phrase readable while paused. The viewport
                // follows wrapped lines without slicing UTF-16 or discarding the newest words.
                if (flow.PreviewEnabled && flow.PartialText.Length > 0) caption = flow.PartialText;
                else if (flow.Paused) caption = "Resume to keep dictating";
                else if (mode == "Hands-free" && settings.FlowDoubleTap && string.IsNullOrEmpty(settings.FlowHoldKey)
                    && flow.HandsFreeCount <= 3 && flow.Elapsed < 4200)
                    caption = "Hands-free   ·   Double-tap " + settings.FlowPushKey.Replace("Right", "Right ") + " to finish";
                else if (handsFree) caption = "Select the checkmark to finish";
                else if (mode == "Hold" && settings.FlowBar) caption = "Release to insert";
            }
            if (caption != FlowCaption.Text)
            {
                FlowCaption.Text = caption;
                if (caption.Length > 0) FlowCaptionViewport.ScrollToEnd();
                if (!_viewModel.IsReducedMotion && caption.Length > 0)
                    FlowCaption.BeginAnimation(OpacityProperty, new DoubleAnimation(.72, 1, TimeSpan.FromMilliseconds(90)));
            }
            FlowCaptionViewport.Visibility = Visible(caption.Length > 0);
            if (compactHold) target = new Size(Math.Min(348, Math.Max(270, AvailableWorkArea.Width - 32)), 54);
            else if (controls || showMode)
            {
                var width = Math.Min(handsFree ? 570 : 516, Math.Max(300, AvailableWorkArea.Width - 32));
                target = new Size(width, (caption.Length > 0 ? 120 : 66)+(withPlayer?44:0));
            }
            else if (active && settings.IslandWidth < 165) target = new Size(186, 46);
            if (active && (_viewModel.IsExpanded || WorkspaceMenuOpen || MarkupHost.Child != null) && target is null) target = new Size(250, 52);
        }

        if (target != _flowSize)
        {
            _flowSize = target;
            _flowRetarget = true;
            try { ApplyLayout(animate: true); }
            finally { _flowRetarget = false; }
        }
        if (active && changed)
        {
            FrameworkElement content = copied ? FlowCopiedNotice : finishing ? FlowFinishing : review == null ? FlowListening : FlowReview;
            if (!_viewModel.IsReducedMotion)
            {
                var duration = TimeSpan.FromMilliseconds(review == null ? 125 : 180);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var lift = new System.Windows.Media.TranslateTransform();
                content.RenderTransform = lift;
                lift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                    new DoubleAnimation(review == null ? 3 : 9, 0, duration) { EasingFunction = ease });
                content.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            }
        }
    }
}
