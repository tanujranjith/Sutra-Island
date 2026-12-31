using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Interop;
using DynamicIsland.Windows.ViewModels;
using Point = System.Windows.Point;
using Screen = System.Windows.Forms.Screen;
using Size = System.Windows.Size;

namespace DynamicIsland.Windows.Views;

public partial class DesktopPreviewWindow : Window
{
    private readonly IslandViewModel _island;
    private bool _closing, _folded;
    private int _foldGeneration;
    private bool Reduced => _island.IsReducedMotion || !SystemParameters.ClientAreaAnimation;
    internal bool IsExpanded => Player.IsExpanded;
    internal FrameworkElement? TransitionSource { get; set; }

    internal DesktopPreviewWindow(SettingsViewModel settings, IslandViewModel island, bool expanded, IslandWindow window)
    {
        var original = settings.CaptureAppearance();
        var originalSize = (settings.IslandWidth, settings.IslandHeight, settings.ShowRamInCompact);
        _discard = () =>
        {
            settings.ApplyAppearance(original);
            (settings.IslandWidth, settings.IslandHeight, settings.ShowRamInCompact) = originalSize;
        };
        _island = island;
        InitializeComponent();
        if (island.IsTopNotch) PlayerFit.Margin = new Thickness(24, 0, 24, 18);
        Player.Island = window;
        Player.DataContext = island;
        DataContext = settings;
        PlayerFit.RenderTransformOrigin = new Point(.5, .5);
        var drawerMask = new RectangleGeometry { RadiusX = 31, RadiusY = 31 };
        DrawerShell.Clip = drawerMask;
        DrawerShell.SizeChanged += (_, args) => drawerMask.Rect = new Rect(args.NewSize);
        (expanded ? ExpandedMode : CompactMode).IsChecked = true;
        PlayerFit.SizeChanged += (_, _) => UpdateScale();
        Player.SizeChanged += (_, _) => UpdateScale();
        Player.NaturalSizeChanged += (_, _) => UpdateScale();
        SizeChanged += (_, _) => DrawerFit.MaxHeight = Math.Max(52, ActualHeight * .42);
        Loaded += Preview_Loaded;
    }

    internal bool AdvanceSetup { get; private set; }
    private bool InSetup => SetupDrawer.Visibility == Visibility.Visible;

    internal void UseSetup(SettingsViewModel settings, IslandPresetPicker gallery)
    {
        ControlDrawer.Visibility = Visibility.Collapsed;
        SetupDrawer.Visibility = Visibility.Visible;
        DrawerShell.Height = 270;
        SetupChoices.Populate(settings, _island, true);
        SetupChoices.Chosen += () =>
        {
            gallery.Select(settings.ActiveIslandPreset);
            TransitionSource = gallery.SelectedTile();
            if (IsExpanded) CompactMode.IsChecked = true;
        };
    }

    private void TryExpand_Click(object sender, RoutedEventArgs e) =>
        (IsExpanded ? CompactMode : ExpandedMode).IsChecked = true;

    private void Advance_Click(object sender, RoutedEventArgs e)
    {
        AdvanceSetup = true;
        Finish();
    }

    private async void Preview_Loaded(object sender, RoutedEventArgs e)
    {
        // Size the native surface in physical pixels on the Settings monitor. WPF
        // chooses the correct DIP-to-pixel transform for the preview inside it.
        var hwnd = new WindowInteropHelper(this).Handle;
        var bounds = Screen.FromHandle(Owner == null ? hwnd : new WindowInteropHelper(Owner).Handle).Bounds;
        NativeMethods.SetWindowPos(hwnd, nint.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpNoZOrder);
        UpdateLayout();
        UpdateScale();
        if (InSetup) SetupChoices.FocusChoice();
        else (IsExpanded ? ExpandedMode : CompactMode).Focus();
        if (!Reduced) Transition(opening: true);

        // Verification screenshots must not include a user's personal wallpaper.
        if (AppDataPaths.IsPreview) return;
        var wallpaper = await Task.Run(() => LoadWallpaper(bounds.Width));
        if (wallpaper != null && IsLoaded && !_closing) DesktopBackground.Source = wallpaper;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint size, StringBuilder value, uint flags);

    private static BitmapImage? LoadWallpaper(int screenWidth)
    {
        const uint getDesktopWallpaper = 0x0073;
        var buffer = new StringBuilder(32768);
        if (!SystemParametersInfo(getDesktopWallpaper, (uint)buffer.Capacity, buffer, 0)) return null;
        var path = buffer.ToString();
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        try
        {
            using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var result = new BitmapImage();
            result.BeginInit();
            result.CacheOption = BitmapCacheOption.OnLoad;
            result.DecodePixelWidth = Math.Min(screenWidth, 4096);
            result.StreamSource = input;
            result.EndInit();
            result.Freeze();
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or
                                    ArgumentException or InvalidOperationException or FormatException or COMException)
        {
            // Keep the packaged background for missing, locked or unsupported images.
            return null;
        }
    }

    private void UpdateScale()
    {
        if (Player.ActualWidth <= 0 || PlayerFit.ActualWidth <= 0) return;
        var percent = Math.Min(100, 100 * PlayerFit.ActualWidth / Player.ActualWidth);
        SetupScale.Text = percent >= 99.5 ? "Actual size" : $"{percent:0}%";
        ScaleLabel.Text = $"{percent:0}%";
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        var expanded = sender == ExpandedMode;
        var animate = IsLoaded && !Reduced;
        Player.SetExpanded(expanded, animate);
        TryExpand.Content = expanded ? "Collapse" : "Try expanding";
        Move(SegmentOffset, TranslateTransform.XProperty, expanded ? 115 : 0, animate ? 190 : 0);
    }

    private void HideControls_Click(object sender, RoutedEventArgs e) => Fold(true);
    private void ShowControls_Click(object sender, RoutedEventArgs e) => Fold(false);

    private void Fold(bool folded)
    {
        if (_folded == folded || _closing) return;
        _folded = folded;
        var generation = ++_foldGeneration;
        var duration = Reduced ? 0 : 260;
        FrameworkElement incoming = folded ? ShowControlsButton : ControlDrawer;
        FrameworkElement outgoing = folded ? ControlDrawer : ShowControlsButton;
        incoming.Visibility = Visibility.Visible;
        outgoing.IsHitTestVisible = outgoing.IsEnabled = false;
        incoming.IsHitTestVisible = incoming.IsEnabled = true;
        Move(outgoing, OpacityProperty, 0, duration * .3);
        Move(incoming, OpacityProperty, 1, duration * .4, delay: duration * .55);
        Move(DrawerShell, WidthProperty, folded ? 202 : 948, duration);
        Move(DrawerShell, HeightProperty, folded ? 52 : 218, duration, completed: () =>
        {
            if (generation != _foldGeneration) return;
            outgoing.Visibility = Visibility.Collapsed;
            // Keep the settled surface exactly the size of the visible content.
            DrawerShell.BeginAnimation(WidthProperty, null);
            DrawerShell.BeginAnimation(HeightProperty, null);
            DrawerShell.Width = folded ? ShowControlsButton.Width : ControlDrawer.Width;
            DrawerShell.Height = folded ? ShowControlsButton.Height : ControlDrawer.Height;
        });
        if (folded) ShowControlsButton.Focus();
        else HideControlsButton.Focus();
    }

    // Retarget from the painted value so quick reversals never replay an old completion.
    private static void Move(UIElement target, DependencyProperty property, double to, double duration,
        double delay = 0, Action? completed = null)
    {
        var from = (double)target.GetValue(property);
        target.BeginAnimation(property, null);
        target.SetValue(property, to);
        if (duration <= 0 || from == to) { completed?.Invoke(); return; }
        var motion = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(duration))
        {
            EasingFunction = IslandWindow.IslandMorphEase(false),
            FillBehavior = FillBehavior.Stop
        };
        if (completed != null) motion.Completed += (_, _) => completed();
        if (delay > 0)
        {
            target.SetValue(property, from);
            motion.BeginTime = TimeSpan.FromMilliseconds(delay);
            motion.FillBehavior = FillBehavior.HoldEnd;
        }
        target.BeginAnimation(property, motion);
    }

    private static void Move(TranslateTransform offset, DependencyProperty property, double to, double duration)
    {
        var from = (double)offset.GetValue(property);
        offset.BeginAnimation(property, null);
        offset.SetValue(property, to);
        if (duration > 0)
            offset.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(duration))
                { EasingFunction = IslandWindow.IslandMorphEase(false), FillBehavior = FillBehavior.Stop });
    }

    private Rect SourceBounds(Rect screen)
    {
        // Compare can return to a different live player from the one that opened the dialog.
        var target = _closing && Owner?.FindName(IsExpanded ? "ExpandedBox" : "CompactBox")
            is FrameworkElement { IsVisible: true } destination ? destination : TransitionSource;
        if (target is { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 } view &&
            PresentationSource.FromVisual(view) != null)
        {
            var origin = PointFromScreen(view.PointToScreen(new Point()));
            var corner = PointFromScreen(view.PointToScreen(new Point(view.ActualWidth, view.ActualHeight)));
            var visible = Rect.Intersect(screen, new Rect(origin, corner));
            if (visible.Width > 1 && visible.Height > 1) return visible;
        }
        return new Rect(screen.Width * .2, screen.Height * .33, screen.Width * .6, screen.Height * .34);
    }

    private void Transition(bool opening)
    {
        var screen = new Rect(new Size(ActualWidth, ActualHeight));
        var source = SourceBounds(screen);
        var duration = TimeSpan.FromMilliseconds(InSetup ? 480 : opening ? 320 : 235);
        var ease = IslandWindow.IslandMorphEase(false);
        var windowBounds = source;
        if (InSetup && Owner is { } guide)
        {
            var start = PointFromScreen(guide.PointToScreen(new Point()));
            var end = PointFromScreen(guide.PointToScreen(new Point(guide.ActualWidth, guide.ActualHeight)));
            windowBounds = new Rect(start, end);
        }
        var clip = new RectangleGeometry(opening ? screen : windowBounds, 0, 0);
        var from = Scene.Clip is RectangleGeometry prior ? prior.Rect : opening ? windowBounds : screen;
        Scene.Clip = clip;
        var reveal = new RectAnimation(from, clip.Rect, duration) { EasingFunction = ease };
        reveal.Completed += (_, _) =>
        {
            if (!ReferenceEquals(Scene.Clip, clip)) return;
            SetupMorph.Visibility = Visibility.Collapsed;
            if (opening) Scene.Clip = null;
            else if (IsLoaded) Close();
        };
        clip.BeginAnimation(RectangleGeometry.RectProperty, reveal);
        var angle = new DoubleAnimation(opening ? 18 : 0, opening ? 0 : 18, duration) { EasingFunction = ease };
        clip.BeginAnimation(RectangleGeometry.RadiusXProperty, angle);
        clip.BeginAnimation(RectangleGeometry.RadiusYProperty, angle);

        var playerOrigin = PlayerFit.TranslatePoint(new Point(PlayerFit.ActualWidth / 2, PlayerFit.ActualHeight / 2), Scene);
        var x = source.Left + source.Width / 2 - playerOrigin.X;
        var y = source.Top + source.Height / 2 - playerOrigin.Y;
        var scale = Math.Min(1, Math.Min(source.Width / Math.Max(1, PlayerFit.ActualWidth),
            source.Height / Math.Max(1, PlayerFit.ActualHeight)));
        DoubleAnimation Travel(double start, double end) => new(opening ? start : end, opening ? end : start, duration)
            { EasingFunction = ease, FillBehavior = opening ? FillBehavior.Stop : FillBehavior.HoldEnd };
        PlayerOffset.BeginAnimation(TranslateTransform.XProperty, Travel(x, 0));
        PlayerOffset.BeginAnimation(TranslateTransform.YProperty, Travel(y, 0));
        PlayerZoom.BeginAnimation(ScaleTransform.ScaleXProperty, Travel(scale, 1));
        PlayerZoom.BeginAnimation(ScaleTransform.ScaleYProperty, Travel(scale, 1));
        if (InSetup)
        {
            // Keep the selected player moving independently while the window folds into the drawer.
            var target = DrawerFit.TranslatePoint(new Point(), Scene);
            SetupMorph.Visibility = Visibility.Visible;
            var shift = new TranslateTransform();
            SetupMorph.RenderTransform = shift;
            shift.BeginAnimation(TranslateTransform.XProperty, Travel(windowBounds.X, target.X));
            shift.BeginAnimation(TranslateTransform.YProperty, Travel(windowBounds.Y, target.Y));
            SetupMorph.Width = DrawerFit.ActualWidth;
            SetupMorph.Height = DrawerFit.ActualHeight;
            SetupMorph.BeginAnimation(WidthProperty, Travel(windowBounds.Width, DrawerFit.ActualWidth));
            SetupMorph.BeginAnimation(HeightProperty, Travel(windowBounds.Height, DrawerFit.ActualHeight));
            DrawerFit.BeginAnimation(OpacityProperty, Travel(0, 1));
        }
        else DrawerOffset.BeginAnimation(TranslateTransform.YProperty, Travel(DrawerFit.ActualHeight + 34, 0));
        Shade.BeginAnimation(OpacityProperty, Travel(0, 1));
    }

    private readonly Action _discard;

    private void Preview_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.Handled) return;
        e.Handled = true;
        if (ThemeSelector.IsDropDownOpen) ThemeSelector.IsDropDownOpen = false;
        else { if (!AdvanceSetup) _discard(); Finish(); }
    }

    internal bool Accepted { get; private set; }
    private void Done_Click(object sender, RoutedEventArgs e) { Accepted=true; Finish(); }

    private void Finish()
    {
        if (_closing) return;
        _closing = true;
        if (Reduced) { Close(); return; }
        DrawerFit.IsHitTestVisible = false;
        Transition(opening: false);
    }
}
