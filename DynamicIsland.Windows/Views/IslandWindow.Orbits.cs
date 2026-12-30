using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Windows.ViewModels;
using Button=System.Windows.Controls.Button;
using Brushes=System.Windows.Media.Brushes;
using Orientation=System.Windows.Controls.Orientation;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private Button? _orbit;
    private bool _latched;
    private double _originX, _activityHeight;
    private int _orbitVersion;
    private Action? _afterJoin;
    private (string Title, DateTimeOffset? Start) _meetingAtOpen;
    private readonly DispatcherTimer _orbitTick = new(){ Interval=TimeSpan.FromMilliseconds(220) };
    private readonly DispatcherTimer _leaveDelay = new(){ Interval=TimeSpan.FromMilliseconds(185) };
    private double JoinTime => _orbit == StopwatchOrb ? 240 : JoinMs;
    private double GrowTime => _afterJoin != null ? 0 : _orbit != null ? 320 : ExpandMs;
    private void InitializeOrbits()
    {
        _orbitTick.Tick += (_,_)=>RefreshOrbit();
        _leaveDelay.Tick += (_,_) =>
        {
            _leaveDelay.Stop();
            if (!_latched && _orbit != null && !TimerPeek.IsMouseOver && !_orbit.IsMouseOver) MoveTimerPeek(false);
        };
        _timerViewModel.PropertyChanged += (_,e)=>
        {
            if (e.PropertyName == nameof(TimerAlarmViewModel.IsStopwatchRunning)) RefreshActivityLayout();
            if (e.PropertyName != nameof(TimerAlarmViewModel.StopwatchText)) return;
            var elapsed=_timerViewModel.StopwatchElapsed;
            if (!_viewModel.IsReducedMotion)
            {
                SecondHand.Angle=elapsed.TotalSeconds*6%360;
                MinuteHand.Angle=elapsed.TotalMinutes*6%360;
            }
            if (_orbit == StopwatchOrb) ActivityTime.Text=_timerViewModel.StopwatchText;
        };
        WorkspaceTray.CollectionChanged += (_,_) => RefreshActivityLayout();
        Closed += (_,_)=>{_orbitTick.Stop(); _leaveDelay.Stop();};
        Deactivated += (_,_)=>{if (_orbit != null && _afterJoin==null) MoveTimerPeek(false);};
        PreviewKeyDown += (_,args)=>
        {
            if (_orbit != null && args.Key==System.Windows.Input.Key.Escape)
            { _latched=false; MoveTimerPeek(false); args.Handled=true; }
        };
    }

    private async void ActivityEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var button=(Button)sender;
        if (button==TrayOrb && WorkspaceTray.Count==0) return;
        await Task.Delay(_bubbleLayout.Count>1 ? 185 : 95);
        if (button.IsMouseOver && button.IsVisible && _orbit==null && !button.IsMouseCaptured) OpenOrbit(button,false);
    }
    private void ActivityClick(object sender,RoutedEventArgs e) => OpenOrbit((Button)sender,true);
    private void DismissActivity(object sender,RoutedEventArgs e){_latched=false;MoveTimerPeek(false);}
    private bool JoinServiceBubble(Button source,Action complete)
    {
        if (_viewModel.IsReducedMotion || !source.IsVisible) return false;
        OpenOrbit(source,true,complete);
        return _orbit == source;
    }

    internal void OpenOrbit(Button source,bool pinned,Action? complete=null)
    {
        if (_orbit == source) { _latched |= pinned; MoveTimerPeek(true); return; }
        if (!IsLoaded || _viewModel.IsExpanded || _viewModel.HasUrgentAlert || _hiddenForCapture ||
            WorkspaceMenuOpen || _timerPanelOpen || _flowOverlayActive || !source.IsVisible) return;
        HideTimerPeek();
        if (source==TrayOrb) complete=()=>OpenWorkspaceMenu(false,WorkspaceTab.Tray);
        _afterJoin=complete;
        _orbit=source;
        _latched=pinned;
        _meetingAtOpen=(_viewModel.MeetingTitle,_viewModel.MeetingStart);
        _originX=((source.RenderTransform as TranslateTransform)?.X ?? TimerOrbTranslate.X);
        if (source==UpdateBubble || source==InboxBubble)
        {
            var pt=PointFromScreen(source.PointToScreen(new System.Windows.Point(source.ActualWidth/2,0)));
            _originX=Math.Max(TimerOrbTranslate.X,pt.X-ActualWidth/2);
        }
        var badge=new RenderTargetBitmap(96,96,96,96,PixelFormats.Pbgra32);
        var surface=new DrawingVisual();
        using(var dc=surface.RenderOpen())dc.DrawRectangle(new VisualBrush(source),null,new Rect(0,0,96,96));
        badge.Render(surface); badge.Freeze();
        OrbitBadge.Background=new ImageBrush(badge);
        source.Opacity=0;
        _idleTimer.Stop();_collapseTimer.Stop();SetDimmed(false);
        PeekDial.Visibility=PeekControls.Visibility=Visibility.Collapsed;
        OrbitBadge.Visibility=TimerPeek.Visibility=Visibility.Visible;
        _activityHeight=source==TransferOrb ? 295 : 172;
        ActivityBody.Visibility=complete==null ? Visibility.Visible : Visibility.Collapsed;
        ActivityPrimary.Visibility=Visibility.Visible;
        ActivitySecondary.Visibility=source==StopwatchOrb ? Visibility.Visible : Visibility.Collapsed;
        ActivityCaption.Foreground=Brushes.LightSkyBlue;
        ActivityTime.FontSize=source==StopwatchOrb ? 27 : 20;
        FocusTimeline.Visibility=source==FocusOrb ? Visibility.Visible : Visibility.Collapsed;
        TransferScroll.Visibility=source==TransferOrb ? Visibility.Visible : Visibility.Collapsed;
        if (source==FocusOrb && FocusTimeline.Children.Count==0)
            for(int i=0;i<32;i++) FocusTimeline.Children.Add(new Border {Margin=new Thickness(1,0,1,0),CornerRadius=new CornerRadius(3)});
        TransferRows.Children.Clear();
        if (complete==null)
        {
            RefreshOrbit();
            _orbitTick.Start();
        }
        RefreshActivityLayout();
        PaintTimerPeek(0);
        MoveTimerPeek(true);
    }

    private bool FinishJoin()
    {
        if (_orbit==null) return false;
        if (_afterJoin is { } next)
        {
            EndActivity();
            next();
        }
        else if (!_latched && !TimerPeek.IsMouseOver) _leaveDelay.Start();
        return true;
    }

    private void EndActivity()
    {
        if (_orbit is not { } original) return;
        ++_orbitVersion;
        _orbitTick.Stop(); _leaveDelay.Stop();
        _orbit=null; _afterJoin=null; _latched=false; _peekOpening=false;
        BeginAnimation(PeekClockProperty,null);
        SetValue(PeekClockProperty,0d);
        TimerPeek.Visibility=OrbitBadge.Visibility=ActivityBody.Visibility=Visibility.Collapsed;
        PeekDial.Visibility=PeekControls.Visibility=Visibility.Visible;
        OrbitBadge.Background=null;
        original.Opacity=1;
        CompactStatusLane.Opacity=StatsStatusLane.Opacity=1;
        TransferRows.Children.Clear();
        RefreshActivityLayout();
    }

    private async void ConfirmActivity(string text)
    {
        if (!_orbitTick.IsEnabled && ActivityCaption.Foreground==Brushes.MediumSpringGreen) return;
        _orbitTick.Stop();
        var id=_orbitVersion;
        ActivityCaption.Text=text;
        ActivityCaption.Foreground=Brushes.MediumSpringGreen;
        ActivityPrimary.Visibility=ActivitySecondary.Visibility=Visibility.Collapsed;
        await Task.Delay(1450);
        if (id==_orbitVersion && _orbit!=null) { _latched=false; MoveTimerPeek(false); }
    }

    private void RefreshOrbit()
    {
        if (_orbit==StopwatchOrb)
        {
            ActivityTime.Text=_timerViewModel.StopwatchText;
            ActivityCaption.Text=_timerViewModel.Laps.FirstOrDefault() ?? "Stopwatch";
            ActivityPrimary.Content=_timerViewModel.IsStopwatchRunning ? "Pause" : "Resume";
            ActivitySecondary.Content=_timerViewModel.IsStopwatchRunning ? "Lap" : "Reset";
        }
        else if (_orbit==FocusOrb)
        {
            if (!_viewModel.FocusSessionActive) { ConfirmActivity("Session ended");return; }
            var s=_viewModel.Settings;
            ActivityTime.Text=_viewModel.FocusSessionRemaining;
            ActivityPrimary.Content=s.FocusOnBreak ? "Skip break" : "End session";
            ActivityCaption.Text=s.FocusOnBreak ? "Break  ·  5 minutes" : "Focus    /    Next break  ·  5 min";
            var f=1-(s.FocusSessionEndsAt!.Value-DateTimeOffset.UtcNow).TotalSeconds/Math.Max(1,s.FocusSessionDurationSeconds);
            for(int i=0;i<32;i++) ((Border)FocusTimeline.Children[i]).Background=i<f*32? Brushes.Plum : Brushes.DarkSlateBlue;
        }
        else if (_orbit==MeetingOrb)
        {
            if (!_viewModel.MeetingDue || _meetingAtOpen!=(_viewModel.MeetingTitle,_viewModel.MeetingStart))
            { EndActivity(); return; }
            ActivityTime.Text=_viewModel.MeetingTitle;
            ActivityCaption.Text=_viewModel.MeetingWhen;
            ActivityPrimary.Content="Join";
            ActivityPrimary.Visibility=_viewModel.HasMeetingJoin ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (_orbit==TransferOrb)
        {
            var count=WorkspaceTransfers.Count(t=>t.IsBusy);
            ActivityTime.Text=count==1 ? "1 transfer" : $"{count} transfers";
            ActivityCaption.Text=WorkspaceTransfers.FirstOrDefault(t=>t.IsBusy)?.Status ?? "";
            ActivityPrimary.Visibility=Visibility.Collapsed;
            if (TransferRows.Children.Count!=WorkspaceTransfers.Count ||
                TransferRows.Children.OfType<DockPanel>().Where((row,i)=>row.Tag!=WorkspaceTransfers[i]).Any())
            {
                TransferRows.Children.Clear();
                foreach(var file in WorkspaceTransfers)
                {
                    var row=new DockPanel{Tag=file,Margin=new Thickness(0,3,0,3)};
                    var button=new Button{Style=(Style)FindResource("ShelfButton")};
                    button.Click+=(_,_)=>{
                        if(file.IsBusy) file.Cancellation.Cancel();
                        else if(file.CanOpenFolder) try { Process.Start(new ProcessStartInfo(file.Folder){UseShellExecute=true}); }
                        catch {ActivityCaption.Text="Couldn’t open folder";}
                    };
                    DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);
                    row.Children.Add(new TextBlock { VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis });
                    TransferRows.Children.Add(row);
                }
            }
            foreach(DockPanel row in TransferRows.Children)
            {
                var file=(WorkspaceTransfer)row.Tag;
                var action=(Button)row.Children[0];
                action.Content=file.IsBusy?"Cancel":"Folder";
                action.Visibility=file.IsBusy||file.CanOpenFolder ? Visibility.Visible:Visibility.Collapsed;
                ((TextBlock)row.Children[1]).Text=$"{file.Status}  ·  {file.Name}";
            }
            if (count==0) ConfirmActivity(WorkspaceTransfers.FirstOrDefault()?.CanOpenFolder==true?"Transfer complete":"Transfers stopped");
        }
    }

    private void ActivityPrimaryClick(object sender,RoutedEventArgs e)
    {
        if (_orbit==StopwatchOrb) _timerViewModel.StopwatchPrimaryCommand.Execute(null);
        else if (_orbit==FocusOrb) _viewModel.EndFocusSession();
        else if (_orbit==MeetingOrb && _viewModel.MeetingStart==_meetingAtOpen.Start && _viewModel.MeetingTitle==_meetingAtOpen.Title && _viewModel.MeetingDue)
            _viewModel.OpenMeetingCommand.Execute(null);
        RefreshOrbit();
    }
    private void ActivitySecondaryClick(object sender,RoutedEventArgs e)
    {
        if (_orbit!=StopwatchOrb)return;
        if (_timerViewModel.IsStopwatchRunning) _timerViewModel.StopwatchLapCommand.Execute(null);
        else { _timerViewModel.StopwatchResetCommand.Execute(null); ConfirmActivity("Stopwatch reset");return; }
        RefreshOrbit();
    }
}
