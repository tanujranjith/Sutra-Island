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
            FlowOriginal.Visibility = Visible(FlowOriginal.Text.Length > 0);
            FlowDraft.Text = review.Text;
            FlowAcceptLabel.Text = review.Mode switch
            {
                "Edit" => "Replace selection", "Write" => "Insert", _ => review.Confirmation
            };
            FlowAccept.Tag = review.Confirmation;
            AutomationProperties.SetName(FlowAccept, FlowAcceptLabel.Text);
            FlowAlternatives.Visibility = Visible(review.Confirmation == "Apply" && review.Mode != "Cleanup");
            if (changed) FlowScroll.ScrollToTop();
            var area = AvailableWorkArea;
            var width = Math.Min(570, Math.Max(260, area.Width - 32));
            var textWidth = Math.Max(160, width - 74);
            FlowDraft.Measure(new Size(textWidth, double.PositiveInfinity));
            FlowOriginal.Measure(new Size(textWidth, double.PositiveInfinity));
            var needed = 142 + FlowDraft.DesiredSize.Height + FlowOriginal.DesiredSize.Height;
            target = new Size(width, Math.Clamp(needed, 192, Math.Max(192, Math.Min(430, area.Height - 64))));
        }
        else
        {
            FlowDraft.Text = FlowOriginal.Text = "";
            FlowCancel.Visibility = Visible(controls || processing && showMode);
            FlowPause.Visibility = FlowFinish.Visibility = FlowClock.Visibility = Visible(controls);
            FlowMode.Visibility = Visible(showMode || controls);
            FlowLabel.Visibility = Visible(showMode || controls);
            FlowStrip.Margin = new Thickness(controls || showMode ? 18 : 0, 0, controls || showMode ? 18 : 0, 0);
            FlowSymbol.State = processing ? QRunState.Thinking : flow.Paused ? QRunState.Ready : QRunState.Listening;
            FlowSymbol.Expression = !processing && flow.Paused ? SutraMascotExpression.Flat : SutraMascotExpression.Open;
            FlowLabel.Text = mode switch
            {
                "Edit" => processing ? "Editing…" : "Edit selection",
                "Write" => processing ? "Drafting…" : "Write for me",
                "Action" => "Island action", "Hold" or "Hands-free" => flow.Paused ? "Paused" : "Listening", _ => "Writing"
            };
            FlowClock.Text = $"{flow.Elapsed / 60000}:{flow.Elapsed / 1000 % 60:00}";
            FlowPause.Content = flow.Paused ? "\uE768" : "\uE769";
            FlowPause.ToolTip = flow.Paused ? "Resume" : "Pause";
            AutomationProperties.SetName(FlowPause, (string)FlowPause.ToolTip);
            FlowDots.Opacity = listening && flow.Paused ? .32 : 1;
            var caption = "";
            if (listening)
            {
                if (flow.Paused) caption = "Paused";
                else if (flow.PartialText.Length > 0)
                    caption = flow.PartialText.Length > 65 ? "…" + flow.PartialText[^64..] : flow.PartialText;
                else if (mode == "Hands-free" && settings.FlowDoubleTap && string.IsNullOrEmpty(settings.FlowHoldKey)
                    && flow.HandsFreeCount <= 3 && flow.Elapsed < 4200)
                    caption = "Hands-free   ·   Double-tap " + settings.FlowPushKey.Replace("Right", "Right ") + " to finish";
                else if (mode == "Hands-free") caption = "Hands-free";
                else if (mode == "Hold" && settings.FlowBar) caption = "Release to insert";
            }
            if (caption != FlowCaption.Text)
            {
                FlowCaption.Text = caption;
                if (!_viewModel.IsReducedMotion && caption.Length > 0)
                    FlowCaption.BeginAnimation(OpacityProperty, new DoubleAnimation(.72, 1, TimeSpan.FromMilliseconds(90)));
            }
            FlowCaption.Visibility = Visible(caption.Length > 0);
            if (controls || showMode)
                target = new Size(showMode ? 496 : 430, caption.Length > 0 ? 86 : 60);
            else if (active && settings.IslandWidth < 165) target = new Size(186, 46);
            if (active && _viewModel.IsExpanded && target is null) target = new Size(250, 52);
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
