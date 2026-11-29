using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using Color = System.Windows.Media.Color;
using Control = System.Windows.Controls.Control;
using Panel = System.Windows.Controls.Panel;
using Point = System.Windows.Point;
using TextBox = System.Windows.Controls.TextBox;

namespace DynamicIsland.Windows.Infrastructure;

public static class TypingAccent
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(TypingAccent), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);
    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    private static bool _initialized;
    private static AnimationIntensity _intensity = AnimationIntensity.Normal;
    private static bool ReducedMotion => _intensity == AnimationIntensity.Reduced;
    private static bool Expressive => _intensity == AnimationIntensity.Expressive;
    private static double TrailWidth => Expressive ? 24 : 19;
    private static double TrailHeight => Expressive ? 3 : 2;
    private static Control? _inputTarget;
    private static bool _textEdited;
    private static DispatcherOperation? _pending;
    private static AccentAdorner? _active;

    internal static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        // Class handlers also reach the TextBox inside an editable ComboBox template.
        foreach (var type in new[] { typeof(TextBox), typeof(PasswordBox) })
        {
            EventManager.RegisterClassHandler(type, TextCompositionManager.PreviewTextInputEvent,
                new TextCompositionEventHandler(OnTextInput), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, TextCompositionManager.PreviewTextInputStartEvent,
                new TextCompositionEventHandler(OnTextInput), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, TextCompositionManager.PreviewTextInputUpdateEvent,
                new TextCompositionEventHandler(OnTextInput), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, Keyboard.PreviewKeyDownEvent,
                new System.Windows.Input.KeyEventHandler(OnKeyDown), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, CommandManager.PreviewExecutedEvent,
                new ExecutedRoutedEventHandler(OnEditCommand), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, Keyboard.LostKeyboardFocusEvent,
                new KeyboardFocusChangedEventHandler(OnLostFocus), handledEventsToo: true);
        }
        EventManager.RegisterClassHandler(typeof(TextBox), TextBox.TextChangedEvent,
            new TextChangedEventHandler(OnTextChanged), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(PasswordBox), PasswordBox.PasswordChangedEvent,
            new RoutedEventHandler(OnPasswordChanged), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(TextBox), ScrollViewer.ScrollChangedEvent,
            new ScrollChangedEventHandler(OnScrollChanged), handledEventsToo: true);
    }

    internal static void SetIntensity(AnimationIntensity intensity)
    {
        if (_intensity == intensity) return;
        _intensity = intensity;
        CancelPending();
        ClearAccent();
    }

    private static void OnTextInput(object sender, TextCompositionEventArgs e) => Arm((Control)sender);

    private static void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Back or Key.Delete or Key.Space ||
            e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && sender is TextBox { AcceptsReturn: true })
            Arm((Control)sender);
    }

    private static void OnEditCommand(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command == ApplicationCommands.Paste || e.Command == ApplicationCommands.Cut ||
            e.Command == ApplicationCommands.Undo || e.Command == ApplicationCommands.Redo ||
            e.Command == EditingCommands.Backspace || e.Command == EditingCommands.Delete ||
            e.Command == EditingCommands.DeleteNextWord || e.Command == EditingCommands.DeletePreviousWord ||
            e.Command == EditingCommands.EnterParagraphBreak || e.Command == EditingCommands.EnterLineBreak ||
            e.Command == EditingCommands.TabForward)
            Arm((Control)sender, allowLogicalFocus: true);
    }

    private static void Arm(Control field, bool allowLogicalFocus = false)
    {
        if (ReducedMotion || !GetIsEnabled(field) || !field.IsVisible || !field.IsEnabled || field is TextBox { IsReadOnly: true } ||
            (!field.IsKeyboardFocused && !(allowLogicalFocus && field.IsFocused)))
            return;
        if (_inputTarget != field) _textEdited = false;
        _inputTarget = field;
        // Wait for the edit, caret, and text layout to settle. Multiple input events share one callback.
        _pending ??= field.Dispatcher.InvokeAsync(ShowAfterEdit, DispatcherPriority.Loaded);
    }

    private static void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _inputTarget) && ReferenceEquals(e.OriginalSource, sender) && e.Changes.Count > 0)
            _textEdited = true;
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        // The routed event is enough. The accent never inspects the key or its length.
        if (ReferenceEquals(sender, _inputTarget) && ReferenceEquals(e.OriginalSource, sender))
            _textEdited = true;
    }

    private static void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _inputTarget)) CancelPending();
        if (ReferenceEquals(sender, _active?.AdornedElement)) ClearAccent();
    }

    private static void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_active is not { } accent || !ReferenceEquals(sender, accent.AdornedElement) ||
            ReferenceEquals(sender, _inputTarget) || e.HorizontalChange == 0 && e.VerticalChange == 0)
            return;
        if (GetPlacement((Control)sender) is { } placement)
            accent.Move(placement.Position, placement.Viewport, glide: false);
        else
            ClearAccent();
    }

    private static void ShowAfterEdit()
    {
        var field = _inputTarget;
        var edited = _textEdited;
        _pending = null;
        _inputTarget = null;
        _textEdited = false;
        if (!edited || ReducedMotion || field is not { IsKeyboardFocused: true, IsVisible: true, IsEnabled: true } ||
            field is TextBox { IsReadOnly: true })
            return;
        if (AdornerLayer.GetAdornerLayer(field) is not { } layer || GetPlacement(field) is not { } placement)
        {
            ClearAccent();
            return;
        }
        if (_active?.AdornedElement != field || _active.Layer != layer)
        {
            ClearAccent();
            _active = new AccentAdorner(field, layer);
            layer.Add(_active);
            field.IsVisibleChanged += OnVisibilityChanged;
        }
        _active.Pulse(placement.Position, placement.Viewport);
    }

    private static (Point Position, Rect Viewport)? GetPlacement(Control field)
    {
        if (field.ActualWidth < TrailWidth || field.ActualHeight < TrailHeight) return null;
        var viewport = new Rect(0, 0, field.ActualWidth, field.ActualHeight);
        if (field is not TextBox box)
            return (new Point(Math.Min(8, field.ActualWidth - TrailWidth), Math.Max(0, field.ActualHeight - TrailHeight - 2)), viewport);

        if (box.Template?.FindName("PART_ContentHost", box) is FrameworkElement contentHost &&
            contentHost.IsDescendantOf(box))
        {
            var content = contentHost is ScrollViewer viewer &&
                viewer.Template?.FindName("PART_ScrollContentPresenter", viewer) is FrameworkElement presenter
                ? presenter : contentHost;
            viewport.Intersect(content.TransformToAncestor(box).TransformBounds(new Rect(content.RenderSize)));
        }
        if (viewport.IsEmpty || viewport.Width < TrailWidth || viewport.Height < TrailHeight) return null;

        var caret = box.GetRectFromCharacterIndex(box.CaretIndex);
        if (caret.IsEmpty || caret.Right < viewport.Left - 1 || caret.Left > viewport.Right + 1 ||
            caret.Bottom < viewport.Top || caret.Top > viewport.Bottom)
            return null;
        // Keep the bright tip at the caret. Leave a small visible pulse at the empty left edge.
        return (new Point(Math.Clamp(caret.Left, viewport.Left + 5, viewport.Right) - TrailWidth,
            Math.Clamp(caret.Bottom, viewport.Top, viewport.Bottom - TrailHeight)), viewport);
    }

    private static void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!(bool)e.NewValue)
        {
            if (ReferenceEquals(sender, _inputTarget)) CancelPending();
            ClearAccent();
        }
    }

    private static void CancelPending()
    {
        _pending?.Abort();
        _pending = null;
        _inputTarget = null;
        _textEdited = false;
    }

    private static void ClearAccent()
    {
        if (_active is not { } accent) return;
        _active = null;
        accent.AdornedElement.IsVisibleChanged -= OnVisibilityChanged;
        accent.Layer.Remove(accent);
        accent.BeginAnimation(UIElement.OpacityProperty, null);
    }

    internal sealed class AccentAdorner : Adorner
    {
        private readonly DrawingVisual _trail = new();
        private readonly ContainerVisual _viewport = new();
        private readonly RectangleGeometry _viewportClip = new();
        private readonly TranslateTransform _position = new();
        private int _pulse;
        internal AdornerLayer Layer { get; }

        internal AccentAdorner(Control field, AdornerLayer layer) : base(field)
        {
            Layer = layer;
            IsHitTestVisible = false;
            IsClipEnabled = true;
            Opacity = 0;
            _trail.Transform = _position;
            _viewport.Clip = _viewportClip;
            _viewport.Children.Add(_trail);
            AddVisualChild(_viewport);

            var color = TrailColor(field);
            var transparent = Color.FromArgb(0, color.R, color.G, color.B);
            var brush = new LinearGradientBrush(transparent, color, new Point(0, 0), new Point(1, 0));
            brush.Freeze();
            using var dc = _trail.RenderOpen();
            dc.DrawRoundedRectangle(brush, null, new Rect(0, 0, TrailWidth, TrailHeight), 1, 1);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => index == 0 ? _viewport : throw new ArgumentOutOfRangeException(nameof(index));

        internal void Move(Point at, Rect viewport, bool glide)
        {
            _viewportClip.Rect = viewport;
            var from = _position.X;
            var nearby = glide && Opacity > .05 && Math.Abs(_position.Y - at.Y) < 1 && Math.Abs(at.X - from) < 48;
            _position.X = at.X;
            _position.Y = at.Y;
            _position.BeginAnimation(TranslateTransform.XProperty, nearby
                ? new DoubleAnimation(from, at.X, TimeSpan.FromMilliseconds(75))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                }
                : null);
        }

        internal void Pulse(Point at, Rect viewport)
        {
            var opacity = Opacity;
            Move(at, viewport, glide: true);
            var generation = ++_pulse;
            var peak = Expressive ? .95 : .85;
            var fade = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(opacity, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(65))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Expressive ? 185 : 120))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Expressive ? 480 : 380))));
            fade.Completed += (_, _) => { if (_active == this && _pulse == generation) ClearAccent(); };
            BeginAnimation(OpacityProperty, fade);
        }

        private static Color TrailColor(Control field)
        {
            if (SystemParameters.HighContrast) return System.Windows.SystemColors.HighlightColor;
            for (DependencyObject? element = field; element is not null; element = VisualTreeHelper.GetParent(element))
            {
                var background = element switch { Control control => control.Background, Border border => border.Background, Panel panel => panel.Background, _ => null };
                if (background is not SolidColorBrush { Color: { A: >= 224 } color }) continue;
                if ((color.R * 299 + color.G * 587 + color.B * 114) / 1000 > 160)
                    return Color.FromArgb(204, 100, 67, 168);
                break;
            }
            return Color.FromArgb(204, 185, 165, 253);
        }
    }
}
