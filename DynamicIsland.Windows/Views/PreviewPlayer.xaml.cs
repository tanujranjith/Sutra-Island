using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using Size = System.Windows.Size;

namespace DynamicIsland.Windows.Views;

/// <summary>One noninteractive preview at its natural DIP size. The host owns the outer Viewbox.</summary>
public partial class PreviewPlayer : System.Windows.Controls.UserControl
{
    private IslandViewModel? _active;
    private IslandWindow? _island;
    private bool _refreshPending;
    private bool _revealing;
    private int _generation;
    private double _compactOpacity, _expandedOpacity;
    private System.Windows.Media.Effects.Effect? _shadow;
    private static readonly DependencyProperty RevealProgressProperty = DependencyProperty.Register(
        "RevealProgress", typeof(double), typeof(PreviewPlayer),
        new PropertyMetadata(0d, (d, e) => ((PreviewPlayer)d).RenderReveal((double)e.NewValue)));

    public bool IsExpanded { get; private set; }
    public Size NaturalSize { get; private set; } = new(230, 44);
    public event EventHandler? NaturalSizeChanged;

    public IslandWindow? Island
    {
        get => _island;
        set { _island = value; Refresh(); }
    }

    public PreviewPlayer()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        DataContextChanged += (_, _) => Attach();
        IsVisibleChanged += (_, _) => Attach();
        PreviewDashboard.SizeChanged += (_, _) => ScheduleRefresh();
        PreviewGotKeyboardFocus += (_, e) => e.Handled = true;
    }

    // The real dashboard contains transport buttons. Expose it as a single image to
    // automation, so a screen reader can't execute hidden commands in a preview.
    protected override AutomationPeer OnCreateAutomationPeer() => new PlayerPeer(this);
    private sealed class PlayerPeer(PreviewPlayer owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetNameCore() => ((PreviewPlayer)Owner).IsExpanded ? "Expanded Island preview" : "Compact Island preview";
        protected override List<AutomationPeer> GetChildrenCore() => [];
    }

    public void SetExpanded(bool expanded, bool animate)
    {
        var changed = IsExpanded != expanded;
        IsExpanded = expanded;
        if (changed || !animate) Refresh(animate && changed, force: true);
    }

    private void Attach()
    {
        var model = IsLoaded && IsVisible ? DataContext as IslandViewModel : null;
        if (!ReferenceEquals(_active, model))
        {
            Detach();
            _active = model;
            if (model != null) model.PropertyChanged += OnModelChanged;
        }
        Refresh(force: true);
    }

    private void Detach()
    {
        if (_active != null) _active.PropertyChanged -= OnModelChanged;
        _active = null;
        PreviewPill.ReducedMotion = true;
        Settle();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(IslandViewModel.IsReducedMotion):
                if (_active == null) return;
                PreviewPill.ReducedMotion = _active.IsReducedMotion;
                if (_active.IsReducedMotion) Settle();
                break;
            case nameof(IslandViewModel.PreviewIslandWidth):
            case nameof(IslandViewModel.PreviewIslandHeight):
            case nameof(IslandViewModel.IsStatsStyle):
            case nameof(IslandViewModel.IsEdgePill):
            case nameof(IslandViewModel.IsHolePunchMode):
            case nameof(IslandViewModel.QShowCompactComparison):
            case null:
            case "":
                if (IsExpanded) ScheduleRefresh(); else Refresh();
                break;
            case nameof(IslandViewModel.ShowGraphiteAccessories):
                ScheduleRefresh();
                break;
        }
    }

    // Collapse a batch of widget, text and layout updates into one dashboard measure.
    private void ScheduleRefresh()
    {
        if (_refreshPending || _active == null || !IsExpanded) return;
        _refreshPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _refreshPending = false;
            if (_active != null && IsExpanded) Refresh();
        }));
    }

    private Size ExpandedSize(IslandViewModel model)
    {
        var metrics = Island?.Metrics();
        var width = metrics?.eW ?? (model.Settings.IslandSize switch
        {
            IslandSize.Compact => 760d, IslandSize.Large => 1040d, _ => 880d
        });
        var height = metrics?.eH ?? ((model.Settings.IslandSize switch { IslandSize.Compact => 244d, IslandSize.Large => 280d, _ => 254d })
            + (model.ShowGraphiteAccessories ? 76 : 0));
        if (_active == null) return new(width, height);

        var inner = Math.Max(1, width - 2);
        PreviewDashboard.Width = inner;
        PreviewDashboard.FitWidth(inner);
        PreviewDashboard.Measure(new Size(inner, double.PositiveInfinity));
        return new(width, Math.Max(height, PreviewDashboard.DesiredSize.Height + 2));
    }

    private void Refresh(bool animate = false, bool force = false)
    {
        if (DataContext is not IslandViewModel model) return;
        PreviewPill.ReducedMotion = _active == null || model.IsReducedMotion;
        var apple = model.IsAppleStyle || model.IsEdgePill || model.IsHolePunchMode || model.QShowCompactComparison;
        AppleLane.Visibility = apple ? Visibility.Visible : Visibility.Collapsed;
        StatsLane.Visibility = apple ? Visibility.Collapsed : Visibility.Visible;
        var compact = new Size(model.PreviewIslandWidth, model.PreviewIslandHeight);
        CompactPreviewContent.Width = compact.Width - 2;
        CompactPreviewContent.Height = compact.Height - 2;

        var entering = IsExpanded ? ExpandedPreviewContent : CompactPreviewContent;
        entering.DataContext = _active;
        var target = IsExpanded ? ExpandedSize(model) : compact;
        var changed = target != NaturalSize;
        if (!force && !changed) return;
        var opposite = NaturalSize;
        NaturalSize = target;
        var current = PreviewPill.VisibleSize;
        if (!animate || !changed || PreviewPill.ReducedMotion || current.Width <= 0 || current.Height <= 0 || current == target)
            Settle();
        else
            Morph(current, opposite);
        if (changed) NaturalSizeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Morph(Size current, Size opposite)
    {
        var generation = ++_generation;
        var full = Island?.MainIslandMorphDuration(IsExpanded) ?? TimeSpan.FromMilliseconds(IsExpanded ? 140 : 120);
        var duration = IslandMotion.Retarget(full, Math.Abs(current.Width - NaturalSize.Width),
            Math.Abs(opposite.Width - NaturalSize.Width));
        // As in IslandWindow, keep the dashboard arranged at full size. One animated
        // outline and two fades avoid reflowing every text run on each frame.
        _compactOpacity = CompactPreviewContent.Opacity;
        _expandedOpacity = ExpandedPreviewContent.Opacity;
        CompactPreviewContent.Visibility = ExpandedPreviewContent.Visibility = Visibility.Visible;
        PreviewPill.Width = Math.Max(PreviewPill.Width, NaturalSize.Width);
        PreviewPill.Height = Math.Max(PreviewPill.Height, NaturalSize.Height);
        _shadow ??= PreviewPill.Effect;
        PreviewPill.Effect = null;
        _revealing = true;
        PreviewPill.BeginReveal(current, NaturalSize);
        var reveal = new DoubleAnimation(0, 1, duration);
        reveal.Completed += (_, _) => { if (generation == _generation) Settle(); };
        BeginAnimation(RevealProgressProperty, reveal);
    }

    private void RenderReveal(double progress)
    {
        if (!_revealing) return;
        PreviewPill.SetRevealProgress(IsExpanded ? IslandMotion.Expand(progress) : IslandMotion.Smooth(progress));
        CompactPreviewContent.Opacity = IslandMotion.ContentOpacity(_compactOpacity, !IsExpanded, progress);
        ExpandedPreviewContent.Opacity = IslandMotion.ContentOpacity(_expandedOpacity, IsExpanded, progress);
    }

    private void Settle()
    {
        ++_generation;
        if (_revealing)
        {
            _revealing = false;
            PreviewPill.Effect = _shadow;
            _shadow = null;
            BeginAnimation(RevealProgressProperty, null);
            PreviewPill.EndReveal(NaturalSize);
        }
        PreviewPill.Width = NaturalSize.Width;
        PreviewPill.Height = NaturalSize.Height;
        SetLayer(CompactPreviewContent, !IsExpanded);
        SetLayer(ExpandedPreviewContent, IsExpanded);
    }

    private void SetLayer(FrameworkElement layer, bool shown)
    {
        layer.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        layer.Opacity = shown ? 1 : 0;
        // In particular, stop high-frequency spectrum and progress bindings while hidden.
        layer.DataContext = shown ? _active : null;
    }
}
