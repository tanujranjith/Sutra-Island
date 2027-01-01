using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.ViewModels;
using Size = System.Windows.Size;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private bool _quoteRolling, _quoteFull, _quoteLayoutPending;
    private double _quoteShelfHeight, _quoteShelfWidth, _quoteReservedWidth;
    private double ExpandedQuoteHeight => _viewModel.IsExpanded ? _quoteShelfHeight : 0;
    private bool QuoteVisible => _quoteRolling || _quoteShelfHeight > 0;

    private void SyncQuoteObscured() => _viewModel.SetQuoteObscured(WorkspaceMenuOpen ||
        FlowOverlay.IsVisible || EmojiHost.IsVisible || WorkspaceGlanceOverlay.IsVisible || UpdateConfirmation.IsVisible);

    private void InitializeQuotes()
    {
        // A transient foreground surface owns the shell until its last frame clears.
        foreach (var overlay in new FrameworkElement[] { FlowOverlay, EmojiHost, WorkspaceGlanceOverlay, UpdateConfirmation })
            overlay.IsVisibleChanged += (_, _) => SyncQuoteObscured();

        foreach (var surface in new FrameworkElement[] { QuoteRoll, QuoteShelf })
        {
            surface.MouseEnter += (_, _) => UpdateQuoteReading();
            surface.MouseLeave += (_, _) => UpdateQuoteReading();
            surface.IsKeyboardFocusWithinChanged += (_, _) => UpdateQuoteReading();
        }
        PreviewKeyDown += (_, e) =>
        {
            if (WorkspaceMenuOpen || !QuoteVisible || e.Key != Key.Escape || _openIslandMenus.Count > 0 || OutputDevicePopup.IsOpen) return;
            e.Handled = true;
            _viewModel.DismissQuote();
        };

        // Time, date and battery values can grow without a settings change.
        CompactStatusLane.SizeChanged += (_, _) => CheckQuoteFit();
        StatsStatusLane.SizeChanged += (_, _) => CheckQuoteFit();
    }

    private void CheckQuoteFit()
    {
        if (!_viewModel.ShowQuoteInCompact || _viewModel.IsHolePunchMode || _quoteFull) return;
        if (Math.Abs(StatusWidth() - _quoteReservedWidth) >= 1) ScheduleQuoteLayout();
    }

    private double StatusWidth()
    {
        // In Stats, the divider precedes the waveform, so reserve the entire lane.
        return ActiveCompactContent == StatsCompactContent
            ? StatsStatusLane.DesiredSize.Width + 21
            : CompactStatusLane.DesiredSize.Width - CompactWaveSlot.DesiredSize.Width;
    }

    private void OnQuotePropertyChanged(string? name)
    {
        if (name is nameof(IslandViewModel.ShowQuoteInCompact) or nameof(IslandViewModel.ShowQuoteInExpanded)
            or nameof(IslandViewModel.QuoteText) or nameof(IslandViewModel.QuoteAuthor)
            or nameof(IslandViewModel.QuoteTextFontSize) or nameof(IslandViewModel.QuoteAuthorFontSize)
            or nameof(IslandViewModel.IsReducedMotion) or nameof(IslandViewModel.IsStatsStyle))
            ScheduleQuoteLayout();
    }

    private void ScheduleQuoteLayout()
    {
        if (!IsLoaded || _quoteLayoutPending || (!QuoteVisible && !_viewModel.ShowQuoteInCompact && !_viewModel.ShowQuoteInExpanded)) return;
        _quoteLayoutPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            _quoteLayoutPending = false;
            if (IsLoaded) ApplyLayout(animate: true);
        }, DispatcherPriority.Loaded);
    }

    private void UpdateQuoteReading()
    {
        var reading = _quoteFull || (_quoteRolling && (QuoteRoll.IsMouseOver || QuoteRoll.IsKeyboardFocusWithin))
            || (_quoteShelfHeight > 0 && (QuoteShelf.IsMouseOver || QuoteShelf.IsKeyboardFocusWithin));
        _viewModel.SetQuoteReading(reading);
        if (reading) _collapseTimer.Stop();
    }

    private void QuoteShelf_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Only focus on an explicit click. Showing a quote must never activate the window.
        if (QuoteScroller.Focusable) QuoteScroller.Focus();
        else QuoteShelf.Focus();
        e.Handled = true;
    }

    private void QuoteToggle_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _quoteFull = !_quoteFull;
        // A pointer click focuses the button too. After Show less, moving away
        // should resume the timer. Keep focus for people using the keyboard.
        if (!_quoteFull && QuoteToggle.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is MouseDevice)
            Keyboard.ClearFocus();
        QuoteScroller.ScrollToTop();
        var oldHeight = QuoteScroller.Height;
        QuoteScroller.BeginAnimation(HeightProperty, null);
        UpdateQuoteReading();
        ApplyLayout(animate: true);
        if (!_viewModel.IsReducedMotion && _quoteShelfHeight > 0)
        {
            // Keep the byline and the toggle on the moving edge of the page.
            QuoteScroller.BeginAnimation(HeightProperty,
                new DoubleAnimation(oldHeight, QuoteScroller.Height, MainIslandMorphDuration(_viewModel.IsExpanded))
                { EasingFunction = IslandMorphEase(_viewModel.IsExpanded), FillBehavior = FillBehavior.Stop });
        }
    }

    private void LayoutQuote((double Width, double Height) available)
    {
        bool compact = _viewModel.ShowQuoteInCompact;
        bool show = (compact || _viewModel.ShowQuoteInExpanded) && !_timerPanelOpen && OverlaySize == null
            && !_viewModel.ShowQSurface && !_viewModel.CompactVoiceVisible;
        if (!show && !QuoteVisible) return;

        var oldShelf = _quoteShelfHeight > 0;
        var baseHeight = Math.Clamp(_viewModel.Settings.IslandHeight, 38d, 90d);
        var baseWidth = Math.Clamp(_viewModel.Settings.IslandWidth, 72d, 360d);
        var text = _viewModel.QuoteText;
        if (!show || QuoteProseText.Text != text)
        {
            _quoteFull = false;
            if (oldShelf)
            {
                QuoteScroller.BeginAnimation(HeightProperty, null);
                QuoteScroller.ScrollToTop();
            }
        }

        var roll = false;
        if (show && compact && !_viewModel.IsHolePunchMode && !_quoteFull)
        {
            QuoteRollText.Text = text;
            QuoteRollText.FontSize = _viewModel.QuoteTextFontSize;
            QuoteRoll.ToolTip = _viewModel.ShowQuoteAuthor ? _viewModel.QuoteAuthorDisplay : null;
            AutomationProperties.SetName(QuoteRoll, text + " " + _viewModel.QuoteAuthorDisplay);
            // Measure the same italic glyphs and status controls WPF will draw.
            var lane = ActiveCompactContent == StatsCompactContent ? StatsStatusLane : CompactStatusLane;
            var natural = new Size(double.PositiveInfinity, double.PositiveInfinity);
            lane.Measure(natural);
            QuoteRollText.Measure(natural);
            _quoteReservedWidth = StatusWidth();
            // Left inset, quote mark, gutter, right inset and a small italic overhang.
            roll = QuoteRollText.DesiredSize.Width + _quoteReservedWidth + 14 + 23 + 6 + 16 + 2 <= baseWidth
                && QuoteRollText.DesiredSize.Height + 6 <= baseHeight;
            if (roll) QuoteRoll.Visibility = Visibility.Visible;
        }
        if (show && compact)
        {
            CompactLane.Height = baseHeight - 2;
            CompactLane.VerticalAlignment = VerticalAlignment.Top;
        }
        if (roll != _quoteRolling)
        {
            _quoteRolling = roll;
            RollQuote(roll, baseHeight);
        }

        _quoteShelfHeight = 0;
        if (show && !roll)
        {
            QuoteShelf.Visibility = Visibility.Visible;
            QuoteShelf.IsHitTestVisible = true;
            _quoteShelfWidth = compact ? WindowSizingPolicy.BoundedDimension(Math.Max(_quoteFull ? 498 : 412, baseWidth), available.Width)
                : Metrics(available).eW;
            var budget = compact ? available.Height - baseHeight - 28 : (available.Height - 76) * .47;
            _quoteShelfHeight = MeasureQuoteShelf(_quoteShelfWidth, budget, text);
            QuoteShelf.Height = _quoteShelfHeight;
            if (compact) QuoteShelf.Margin = new Thickness(0, baseHeight - 2, 0, 0);
        }
        if (oldShelf != (_quoteShelfHeight > 0))
        {
            var opening = !oldShelf;
            QuoteShelf.IsHitTestVisible = opening;
            QuoteTransition(QuoteShelf, opening, 9, 0, 180);
        }
        UpdateQuoteReading();
    }

    private double MeasureQuoteShelf(double width, double budget, string text)
    {
        var font = Math.Max(10, _viewModel.QuoteTextFontSize * 1.18);
        var line = Math.Ceiling(font * 1.38);
        QuoteColumn.Width = Math.Clamp(width - 44, 1, 570);
        QuoteProseText.Text = text;
        QuoteProseText.FontSize = font;
        QuoteProseText.LineHeight = line;
        QuoteProseText.MaxHeight = double.PositiveInfinity;
        var bodyWidth = Math.Max(1, QuoteColumn.Width - 26);
        QuoteProseText.Measure(new Size(bodyWidth, double.PositiveInfinity));
        var natural = Math.Ceiling(QuoteProseText.DesiredSize.Height);
        QuoteByline.Text = _viewModel.QuoteAuthorDisplay;
        QuoteByline.ToolTip = _viewModel.ShowQuoteAuthor ? _viewModel.QuoteAuthor : null;
        QuoteByline.FontSize = Math.Max(10, _viewModel.QuoteAuthorFontSize * 1.15);
        var maxLines = Math.Max(1, Math.Floor((budget - Math.Max(60, QuoteByline.FontSize * 1.5 + 32)) / line));
        var preview = Math.Min(4, maxLines) * line;
        var more = natural > preview + .5;
        if (!more) _quoteFull = false;
        QuoteToggle.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
        QuoteToggleLabel.Text = _quoteFull ? "Show less" : "Read more";
        QuoteChevron.Text = _quoteFull ? "\uE70E" : "\uE70D";
        AutomationProperties.SetName(QuoteToggle, QuoteToggleLabel.Text);
        QuoteFooter.Visibility = more || _viewModel.ShowQuoteAuthor ? Visibility.Visible : Visibility.Collapsed;
        QuoteFooter.Measure(new Size(bodyWidth, double.PositiveInfinity));

        var body = _quoteFull ? Math.Min(natural, Math.Min(7, maxLines) * line) : Math.Min(natural, preview);
        var scroll = _quoteFull && natural > body;
        QuoteScroller.VerticalScrollBarVisibility = scroll ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        QuoteScroller.Focusable = scroll;
        QuoteScroller.ToolTip = scroll ? "Scroll or use the arrow keys to keep reading" : null;
        QuoteScroller.Height = body;
        QuoteProseText.MaxHeight = _quoteFull ? double.PositiveInfinity : body;
        QuoteProseText.TextTrimming = _quoteFull ? TextTrimming.None : TextTrimming.WordEllipsis;
        return Math.Ceiling(26 + body + QuoteFooter.DesiredSize.Height);
    }

    private void RollQuote(bool entering, double distance)
    {
        QuoteRoll.IsHitTestVisible = entering;
        QuoteTransition(QuoteRoll, entering, distance, 0, 310);
        foreach (var slot in new FrameworkElement[] { CompactArtSlot, CompactMediaSlot, CompactWaveSlot, StatsMediaSlot, StatsCompactWaveSlot })
        {
            slot.IsHitTestVisible = !entering;
            QuoteTransition(slot, !entering, -distance, 1, 310);
        }
    }

    private void QuoteTransition(FrameworkElement element, bool show, double offset, double initialOpacity, int milliseconds)
    {
        var target = show ? 1d : 0d;
        var from = element.RenderTransform is TranslateTransform ? element.Opacity : initialOpacity;
        var translate = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = translate;
        var start = from == 0 ? offset : translate.Y;
        var end = show ? 0 : offset;
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        element.BeginAnimation(OpacityProperty, null);
        translate.Y = end;
        element.Opacity = target;
        var hide = !show && (element == QuoteRoll || element == QuoteShelf);
        if (WorkspaceMenuOpen || !IsLoaded || _viewModel.IsReducedMotion || _viewModel.CompactVoiceVisible || _flowOverlayActive || EmojiOpen
            || _viewModel.HasUrgentAlert || _viewModel.IsAirPodsBannerActive || _viewModel.ShowQSurface)
        {
            if (hide) element.Visibility = Visibility.Collapsed;
            return;
        }
        var duration = TimeSpan.FromMilliseconds(milliseconds);
        var ease = IslandMorphEase(false);
        var fade = new DoubleAnimation(from, target, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        if (hide) fade.Completed += (_, _) => { if (element.Opacity == 0) element.Visibility = Visibility.Collapsed; };
        element.BeginAnimation(OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(start, end, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }
}
