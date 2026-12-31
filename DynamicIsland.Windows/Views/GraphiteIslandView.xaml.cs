using System.Windows;
using System.Windows.Input;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

public partial class GraphiteIslandView : System.Windows.Controls.UserControl
{
    public event RoutedEventHandler? SettingsRequested, TimerRequested, AssistantRequested, RecenterRequested, OutputRequested, MenuOpened, MenuClosed;
    public GraphiteIslandView() { InitializeComponent(); InitDashboard(); }

    private int _wheelDelta;
    private long _wheelAt;
    private void VolumeTile_Wheel(object sender, MouseWheelEventArgs e)
    {
        if (DataContext is not IslandViewModel vm || !vm.Settings.ShowVolume || e.Delta == 0) return;
        var now = Environment.TickCount64;
        if (now - _wheelAt > 600 || Math.Sign(_wheelDelta) != Math.Sign(e.Delta)) _wheelDelta = 0;
        _wheelAt = now;
        _wheelDelta += e.Delta;
        var steps = _wheelDelta / Mouse.MouseWheelDeltaForOneLine;
        _wheelDelta %= Mouse.MouseWheelDeltaForOneLine;
        e.Handled = true;
        if (steps == 0) return;
        var button = steps > 0 ? GraphiteVolumeUpButton : GraphiteVolumeDownButton;
        var delta = (steps * 2).ToString();
        if (button.Command?.CanExecute(delta) == true) button.Command.Execute(delta);
    }

    private double _layoutWidth;
    internal void FitWidth(double width)
    {
        if (Math.Abs(width - _layoutWidth) < 0.5) return;
        _layoutWidth = width;
        var narrow = width < 830;
        var gutter = narrow ? 15 : 26;
        var gap = narrow ? 12 : 18;
        MediaPane.Margin = new Thickness(0, 6, gutter, 2);
        SystemPane.Padding = new Thickness(narrow ? 12 : 20, 12, narrow ? 12 : 20, 12);
        MediaArtwork.Margin = new Thickness(0, 0, gap, 0);
        // Playback spans both columns. Leave space for the title and byline beside the art.
        var mediaWidth = Math.Max(0, width - 50) * 1.65 / 2.65;
        MediaArtwork.MaxWidth = MediaArtwork.MaxHeight = Math.Clamp(mediaWidth - gutter - gap - 200, 48, narrow ? 78 : 96);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(sender, e);
    private void Screenshot_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as IslandWindow)?.RequestScreenshot();
    private void Workspace_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as IslandWindow)?.ShowWorkspace();
    private void Emoji_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as IslandWindow)?.ToggleEmoji();
    private void Timer_Click(object sender, RoutedEventArgs e) => TimerRequested?.Invoke(sender, e);
    private void Assistant_Click(object sender, RoutedEventArgs e) => AssistantRequested?.Invoke(sender, e);
    private void Placement_Click(object sender,RoutedEventArgs e) => (Window.GetWindow(this) as IslandWindow)?.AdjustPlacement();
    private void Recenter_Click(object sender, RoutedEventArgs e) => RecenterRequested?.Invoke(sender, e);
    private void Output_Click(object sender, RoutedEventArgs e) => OutputRequested?.Invoke(sender, e);
    private void Artwork_Click(object sender, MouseButtonEventArgs e) { if (DataContext is IslandViewModel vm) vm.OpenMediaAppCommand.Execute(null); }
    private void MoreMenu_Opened(object sender, RoutedEventArgs e) => MenuOpened?.Invoke(sender,e);
    private void MoreMenu_Closed(object sender, RoutedEventArgs e) => MenuClosed?.Invoke(sender,e);
    private void More_Click(object sender, RoutedEventArgs e)
    { if (sender is System.Windows.Controls.Button { ContextMenu: { } menu } button) { menu.DataContext = DataContext; menu.PlacementTarget = button; menu.IsOpen = true; } }
    private void Seek_Click(object sender, MouseButtonEventArgs e)
    { if (sender is FrameworkElement { ActualWidth: > 0 } track && DataContext is IslandViewModel { CanSeek: true } vm) vm.SeekCommand.Execute(Math.Clamp(e.GetPosition(track).X / track.ActualWidth, 0, 1)); }
}
