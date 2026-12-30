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
    private readonly System.Windows.Threading.DispatcherTimer _displayEdges=new()
        {Interval=TimeSpan.FromMilliseconds(60)};
    private string? _gameScreen;
    private long _mirrorEdgeAt,_mirrorUntil;
    private void PollMirrorEdge(object? sender,EventArgs e)
    {
        if (_gameScreen==null || _hiddenForCapture || !_secondary.TryGetValue(_gameScreen,out var mirror))
        {
            _displayEdges.Stop();return;
        }
        var monitor=Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==_gameScreen);
        if(monitor==null){_displayEdges.Stop();return;}
        var b=monitor.Bounds;
        var pos=Forms.Cursor.Position;
        var time=Environment.TickCount64;
        bool edge=pos.Y>=b.Top && pos.Y<b.Top+4 && Math.Abs(pos.X-b.Left-b.Width/2)<76 &&
            Forms.Cursor.Clip.Contains(b) && CanRevealAtEdge();
        if(!edge)_mirrorEdgeAt=0;
        else if(_mirrorEdgeAt==0)_mirrorEdgeAt=time;
        else if(time-_mirrorEdgeAt>=300)_mirrorUntil=time+1100;
        if(mirror.IsMouseOver)_mirrorUntil=time+450;
        if(time<_mirrorUntil && !mirror.IsVisible)mirror.Show();
        if(time>=_mirrorUntil && mirror.IsVisible)mirror.Hide();
    }

    private readonly Dictionary<string,Window> _secondary = new();
    private void CloseDisplays()
    {
        _displayEdges.Stop();
        _gameScreen=null;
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
            foreach (var stale in _secondary.Where(p=>!screens.Any(s=>s.DeviceName==p.Key)).ToArray())
            {
                stale.Value.Close();
                _secondary.Remove(stale.Key);
            }
            string? game=null;
            foreach (var screen in screens)
            {
                var b = screen.Bounds;
                var fg = NativeMethods.GetForegroundWindow();
                int displayMode=mode==1 && _position.TemporaryDisplay!=null &&
                    screen.DeviceName==_homeDisplay ? 2 : mode;
                bool fullscreen = (settings.AutoHideFullscreen && fg != 0 && !IsDesktopOrShell(fg)
                    && NativeMethods.GetWindowRect(fg,out var rect) && rect.Left<=b.Left && rect.Top<=b.Top && rect.Right>=b.Right && rect.Bottom>=b.Bottom);
                if(fullscreen) game=screen.DeviceName;
                var hide=_hiddenForCapture || fullscreen && (_gameScreen!=game || _mirrorUntil<=Environment.TickCount64);
                if (_secondary.TryGetValue(screen.DeviceName,out var existing) && !Equals(existing.Tag,displayMode))
                {existing.Close();_secondary.Remove(screen.DeviceName);}
                if (!_secondary.TryGetValue(screen.DeviceName,out var mirror))
                {
                    mirror = CreateDisplay(displayMode);
                    mirror.ContentRendered+=(_,_)=>mirror.ToolTip="Open Island on this display";
                    mirror.MouseLeftButtonUp+=(_,e)=>{
                        if(e.Handled || _dragging || WorkspaceMenuOpen || _timerPanelOpen || _flowOverlayActive || _hiddenForCapture || PlacementEditor.IsVisible) return;
                        e.Handled=true;
                        _homeDisplay ??= Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).DeviceName;
                        _position.TemporaryDisplay=screen.DeviceName;
                        FitDisplay(screen.DeviceName);
                        mirror.Hide();
                        if (_hiddenForFullscreen) RevealForGame();
                        _viewModel.IsExpanded=true;
                        ApplyLayout(false);
                        SyncDisplays();
                    };
                    _secondary.Add(screen.DeviceName, mirror);
                }
                if (hide && mirror.IsVisible) mirror.Hide();
                var handle = new WindowInteropHelper(mirror).EnsureHandle();
                NativeMethods.SetWindowDisplayAffinity(handle,settings.ShowIslandInScreenshots ? NativeMethods.WdaNone : NativeMethods.WdaExcludeFromCapture);
                mirror.Topmost = settings.AlwaysOnTop;
                var dpi = Math.Max(96u,NativeMethods.GetDpiForWindow(handle))/96d;
                NativeMethods.SetWindowPos(handle,0,b.Left+(b.Width-(int)(mirror.Width*dpi))/2,b.Top+(int)(8*dpi),0,0,0x0015);
                if (!hide && !mirror.IsVisible) mirror.Show();
            }
            if (_gameScreen!=game) { _mirrorUntil=_mirrorEdgeAt=0;_gameScreen=game; }
            if(game==null || _hiddenForCapture) _displayEdges.Stop(); else _displayEdges.Start();
        }
        catch (Exception ex) { _log.Debug($"Display layout unavailable: {ex.Message}"); }
    }

    private string? _homeDisplay;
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
        if(mode==2)
        {
            var art=new System.Windows.Controls.Image{Width=32,Height=32,Margin=new Thickness(4,0,10,0),
                Stretch=System.Windows.Media.Stretch.UniformToFill};
            art.SetBinding(System.Windows.Controls.Image.SourceProperty,new System.Windows.Data.Binding(nameof(IslandViewModel.Artwork)));
            row.Children.Add(art);
            var tracks=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            tracks.Children.Add(title);
            var subtitle=new TextBlock{FontSize=11,Foreground=System.Windows.Media.Brushes.LightGray,
                MaxWidth=172,TextTrimming=TextTrimming.CharacterEllipsis};
            subtitle.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(IslandViewModel.CompactMediaSubtitle)));
            tracks.Children.Add(subtitle);
            row.Children.Add(tracks);
        }
        else row.Children.Add(title);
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
            Width=mode==1 ? 138 : 280, Height=44, WindowStartupLocation=WindowStartupLocation.Manual, Content=new Border
            { Background=System.Windows.Media.Brushes.Black, CornerRadius=new CornerRadius(24), Child=row } };
    }
}
