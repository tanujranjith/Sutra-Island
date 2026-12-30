using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using DynamicIsland.Windows.Interop;
using DynamicIsland.Windows.ViewModels;
using Forms = System.Windows.Forms;
using Button = System.Windows.Controls.Button;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private readonly Dictionary<string,Window> _secondary = new();
    private void CloseDisplays()
    {
        foreach(var window in _secondary.Values) window.Close();
        _secondary.Clear();
    }

    private void SyncDisplays()
    {
        var settings = _viewModel.Settings;
        var mode = settings.OtherDisplays;
        if (mode is not (1 or 2) || !_sourceReady) { CloseDisplays(); return; }
        try
        {
            var own = Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).DeviceName;
            var screens = Forms.Screen.AllScreens.Where(s=>s.DeviceName != own).ToArray();
            foreach (var stale in _secondary.Where(p=>!screens.Any(s=>s.DeviceName==p.Key) || !Equals(p.Value.Tag, mode)).ToArray())
            {
                stale.Value.Close();
                _secondary.Remove(stale.Key);
            }
            foreach (var screen in screens)
            {
                var b = screen.Bounds;
                var fg = NativeMethods.GetForegroundWindow();
                bool hide = _hiddenForCapture || (settings.AutoHideFullscreen && fg != 0 && !IsDesktopOrShell(fg)
                    && NativeMethods.GetWindowRect(fg,out var rect) && rect.Left<=b.Left && rect.Top<=b.Top && rect.Right>=b.Right && rect.Bottom>=b.Bottom);
                if (!_secondary.TryGetValue(screen.DeviceName,out var mirror))
                {
                    if (hide) continue;
                    mirror = CreateDisplay(mode);
                    mirror.ContentRendered+=(_,_)=>mirror.ToolTip="Open Island on this display";
                    mirror.MouseLeftButtonUp+=(_,e)=>{
                        if(e.Handled || _dragging || WorkspaceMenuOpen || _timerPanelOpen || _flowOverlayActive || _hiddenForCapture || PlacementEditor.IsVisible) return;
                        e.Handled=true;
                        _position.TemporaryDisplay=screen.DeviceName;
                        mirror.Hide();
                        if (_hiddenForFullscreen) RevealForGame();
                        _viewModel.IsExpanded=true;
                        ApplyLayout(false);
                        SyncDisplays();
                    };
                    _secondary.Add(screen.DeviceName, mirror);
                }
                if (hide) { mirror.Hide(); continue; }
                var handle = new WindowInteropHelper(mirror).EnsureHandle();
                NativeMethods.SetWindowDisplayAffinity(handle,settings.ShowIslandInScreenshots ? NativeMethods.WdaNone : NativeMethods.WdaExcludeFromCapture);
                mirror.Topmost = settings.AlwaysOnTop;
                var dpi = Math.Max(96u,NativeMethods.GetDpiForWindow(handle))/96d;
                NativeMethods.SetWindowPos(handle,0,b.Left+(b.Width-(int)(mirror.Width*dpi))/2,b.Top+(int)(8*dpi),0,0,0x0015);
                if (!mirror.IsVisible) mirror.Show();
            }
        }
        catch (Exception ex) { _log.Debug($"Display layout unavailable: {ex.Message}"); }
    }

    private void RestoreDisplaySize(string device)
    {
        var settings=_viewModel.Settings;
        if (settings.DisplayPlacements?.TryGetValue(device,out var placement)!=true || placement==null) return;
        settings.IslandWidth=Math.Clamp(placement.Width,72,360);
        settings.IslandHeight=Math.Clamp(placement.Height,38,90);
        settings.LockPosition=placement.Locked;
        _viewModel.ApplyLayoutSettings();
    }

    private Window CreateDisplay(int mode)
    {
        var row = new StackPanel { Orientation=System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment=System.Windows.HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center };
        var title = new TextBlock { Foreground=System.Windows.Media.Brushes.White, FontWeight=FontWeights.SemiBold,
            TextTrimming=TextTrimming.CharacterEllipsis, MaxWidth=172, FontSize=14, VerticalAlignment=VerticalAlignment.Center };
        title.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(mode==1 ? nameof(IslandViewModel.ClockText) : nameof(IslandViewModel.CompactMediaTitle)));
        row.Children.Add(title);
        if (mode==2)
        {
            var play = new Button { Command=_viewModel.PlayPauseCommand, FontFamily=new System.Windows.Media.FontFamily("Segoe Fluent Icons"),
                Width=32, Height=32, ToolTip="Play or pause", Foreground=System.Windows.Media.Brushes.White, Background=System.Windows.Media.Brushes.Transparent,
                BorderThickness=new Thickness(0), Margin=new Thickness(8,0,0,0) };
            play.SetBinding(ContentControl.ContentProperty,new System.Windows.Data.Binding(nameof(IslandViewModel.PlayPauseGlyph)));
            row.Children.Add(play);
        }
        return new Window { WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize, AllowsTransparency=true,
            Background=System.Windows.Media.Brushes.Transparent, Tag=mode, DataContext=_viewModel, ShowActivated=false, ShowInTaskbar=false,
            Width=mode==1 ? 138 : 248, Height=44, WindowStartupLocation=WindowStartupLocation.Manual, Content=new Border
            { Background=System.Windows.Media.Brushes.Black, CornerRadius=new CornerRadius(24), Child=row } };
    }
}
