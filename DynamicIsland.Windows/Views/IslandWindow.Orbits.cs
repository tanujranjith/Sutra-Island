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
    private void AssistantVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> args)
    {
        if(sender is Slider slider && (slider.IsMouseCaptureWithin || slider.IsKeyboardFocusWithin) &&
            (int)Math.Round(args.NewValue)!=_viewModel.Audio.MasterVolumePercent)
            _viewModel.MasterLevel((int)Math.Round(args.NewValue));
    }

    private readonly List<WorkspaceTransfer> _batch = [];
    private Button? _orbit;
    private bool _latched;
    private double _originX, _activityHeight;
    private int _orbitVersion;
    private Action? _afterJoin;
    private (string Title, DateTimeOffset? Start) _meetingAtOpen;
    private readonly DispatcherTimer _orbitTick = new(){ Interval=TimeSpan.FromMilliseconds(220) };
    private readonly DispatcherTimer _leaveDelay = new(){ Interval=TimeSpan.FromMilliseconds(125) };
    private const double JoinTime = 75;
    private const double GrowTime = 105;
    private bool _joinedTray;
    private bool _returningTray;
    private double ActivityWidth => _orbit==TrayOrb ? 620 : _orbit==UpdateBubble ? 354 :
        _orbit==InboxBubble ? 390 : Math.Max(_orbit==StopwatchOrb ? 460 : 412,GlassShell.VisibleSize.Width+56);

    private void AttachService(Button source)
    {
        if(source==TrayOrb)
        {
            // Use the real tray during the join. Hand it back before the interactive page opens.
            var parent=(Grid)WorkspacePanel.Parent;
            _trayHome=parent;
            parent.Children.Remove(WorkspacePanel);
            WorkspacePanel.Visibility=Visibility.Visible;
            WorkspacePanel.IsHitTestVisible=false;
            WorkspacePanel.Open(this, WorkspaceTab.Tray);
            var tray=new DockPanel { Margin=new Thickness(8,0,8,8) };
            var header=new TextBlock {Text=_viewModel.CompactMediaTitle, FontSize=15,
                FontWeight=FontWeights.SemiBold, Margin=new Thickness(20,10,20,6),
                TextTrimming=TextTrimming.CharacterEllipsis};
            DockPanel.SetDock(header,Dock.Top);
            tray.Children.Add(header);
            tray.Children.Add(WorkspacePanel);
            JoinedService.Child=tray;
            JoinedService.Visibility=Visibility.Visible;
            return;
        }
        if(source==InboxBubble)
        {
            NotificationHistoryPopup.Child=null;
            JoinedService.Child=InboxCard;
            InboxCard.MaxHeight=Math.Max(96,ActualHeight-24);
            JoinedService.Visibility=Visibility.Visible;
        }
        else if(source==UpdateBubble)
        {
            UpdateRoot.Children.Remove(UpdateProgressCard);
            JoinedService.Child=UpdateProgressCard;
            UpdateProgressCard.Visibility=Visibility.Visible;
            JoinedService.Visibility=Visibility.Visible;
        }
        else return;
        FitJoinedService();
    }

    private void FitJoinedService()
    {
        if (JoinedService.Child == null) return;
        JoinedService.Width = JoinedService.Height = double.NaN;
        JoinedService.Measure(new System.Windows.Size(ActivityWidth,Math.Max(96,ActualHeight-18)));
        _activityHeight=JoinedService.DesiredSize.Height;
    }

    private Grid? _trayHome;
    private void ReleaseService()
    {
        var child=JoinedService.Child;
        JoinedService.Clip=null;
        JoinedService.Child=null;
        JoinedService.Visibility=Visibility.Collapsed;
        if(child is DockPanel tray && _trayHome!=null)
        {
            tray.Children.Remove(WorkspacePanel);
            WorkspacePanel.ClosePanel();
            WorkspacePanel.IsHitTestVisible=true;
            WorkspacePanel.Visibility=Visibility.Collapsed;
            _trayHome.Children.Insert(0,WorkspacePanel);
            _trayHome=null;
        }
        else if(child==InboxCard)
        {
            InboxCard.MaxHeight=double.PositiveInfinity;
            NotificationHistoryPopup.Child=InboxCard;
            _viewModel.SetInboxOpen(false);
            SyncInbox();
        }
        if(child==UpdateProgressCard)
        {
            UpdateProgressCard.Visibility=Visibility.Collapsed;
            UpdateRoot.Children.Add(UpdateProgressCard);
            UpdateBubble.Visibility=Visibility.Visible;
        }
    }
    private void InitializeOrbits()
    {
        _orbitTick.Tick += (_,_)=>RefreshOrbit();
        _leaveDelay.Tick += (_,_) =>
        {
            _leaveDelay.Stop();
            if (!_latched && !TimerPeek.IsMouseOver &&
                (_orbit != null ? !_orbit.IsMouseOver : _peekId != null && !CompactTimerOrb.IsMouseOver))
                MoveTimerPeek(false);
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
        Deactivated += (_,_)=>{if (_orbit != null && !_latched && _afterJoin==null) MoveTimerPeek(false);};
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
        await Task.Delay(_bubbleLayout.Count>1 ? 65 : 40);
        if (button.IsMouseOver && button.IsVisible && _orbit==null && !button.IsMouseCaptured) OpenOrbit(button,false);
    }
    private void ActivityClick(object sender,RoutedEventArgs e) => OpenOrbit((Button)sender,true);
    private void DismissActivity(object sender,RoutedEventArgs e){_latched=false;MoveTimerPeek(false);}
    private bool JoinServiceBubble(Button source,Action complete)
    {
        if (!source.IsVisible) return false;
        OpenOrbit(source,true,complete);
        return _orbit == source;
    }

    internal void OpenOrbit(Button source,bool pinned,Action? complete=null)
    {
        if (_orbit == source) { _latched |= pinned; MoveTimerPeek(true); return; }
        if (!IsLoaded || _viewModel.IsExpanded || _viewModel.HasUrgentAlert || _hiddenForCapture ||
            WorkspaceMenuOpen || _timerPanelOpen || _flowOverlayActive || !source.IsVisible) return;
        HideTimerPeek();
        if(source==TrayOrb) complete=()=>{
            _joinedTray=true;
            if(!OpenWorkspaceMenu(false,WorkspaceTab.Tray)) _joinedTray=false;
        };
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
        _activityHeight=source==FocusOrb ? 212 : source==MeetingOrb ? 146 : source==StopwatchOrb ? 194 : 164;
        if(source==TrayOrb)_activityHeight=Metrics().cH+281;
        AttachService(source);
        ActivityBody.Visibility=complete==null ? Visibility.Visible : Visibility.Collapsed;
        ActivityPrimary.Visibility=Visibility.Visible;
        ActivitySecondary.Visibility=source==StopwatchOrb ? Visibility.Visible : Visibility.Collapsed;
        ActivityCaption.Foreground=Brushes.LightSkyBlue;
        ActivityTime.FontSize=source==StopwatchOrb ? 35 : source==FocusOrb ? 43 : 21;
        _batch.Clear();
        WatchDial.Visibility=source==StopwatchOrb?Visibility.Visible:Visibility.Collapsed;
        WatchDial.Background=OrbitBadge.Background;
        ActivitySecondary.Background=Brushes.DarkSlateGray;
        ActivityPrimary.Background=source==StopwatchOrb ? Brushes.PeachPuff : source==MeetingOrb ? Brushes.LightSkyBlue : Brushes.DimGray;
        ActivityPrimary.Foreground=source==StopwatchOrb || source==MeetingOrb ? Brushes.Black : Brushes.White;
        FocusBreak.Visibility=FocusTimeline.Visibility=source==FocusOrb ? Visibility.Visible : Visibility.Collapsed;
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
        if(_returningTray)
        {
            SetValue(PeekClockProperty,JoinTime+GrowTime);
            _peekOpening=true;
            MoveTimerPeek(false);
        }
        else
        {
            PaintTimerPeek(0);
            MoveTimerPeek(true);
        }
    }

    private bool FinishJoin()
    {
        if (_orbit==null) return false;
        if (_orbit==InboxBubble)
        {
            if (!InboxCard.IsVisible || !JoinedService.IsHitTestVisible || JoinedService.Opacity < .95)
            {
                EndActivity();
                ShowHistory();
                return true;
            }
            _viewModel.SetInboxOpen(true);
        }
        else if (_orbit==UpdateBubble)
        {
            SyncInbox();
            RepositionUpdateProgressCard();
        }
        else if (_afterJoin is { } next)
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
        WatchDial.Background=null;
        _batch.Clear();
        OrbitBadge.Background=null;
        original.Opacity=1;
        ReleaseService();
        CompactStatusLane.Opacity=StatsStatusLane.Opacity=1;
        TransferRows.Children.Clear();
        RefreshActivityLayout();
    }

    private async void ConfirmActivity(string text, bool success=true)
    {
        if (ActivityCaption.Foreground==Brushes.MediumSpringGreen || ActivityCaption.Foreground==Brushes.Orange) return;
        _orbitTick.Stop();
        var id=_orbitVersion;
        ActivityCaption.Text=text;
        ActivityCaption.Foreground=success?Brushes.MediumSpringGreen:Brushes.Orange;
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
            ActivityCaption.Text=s.FocusOnBreak ? "Taking a break" : "Focus until break";
            BreakLabel.Text=s.FocusOnBreak ? "5 min break" : "Next   ·   5 min break";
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
            foreach (var active in WorkspaceTransfers.Where(t=>t.IsBusy))
                if(!_batch.Contains(active)) _batch.Add(active);
            var count = _batch.Count(t=>t.IsBusy);
            ActivityTime.Text=_batch.Count==1 ? _batch[0].Name : $"{count} active  ·  {_batch.Count} transfers";
            ActivityCaption.Text=count==1 ? _batch.First(t=>t.IsBusy).Status : $"{_batch.Count-count} finished";
            ActivityPrimary.Visibility=Visibility.Collapsed;
            if (TransferRows.Children.Count!=_batch.Count)
            {
                TransferRows.Children.Clear();
                foreach(var file in _batch)
                {
                    var row=new DockPanel{Tag=file,Margin=new Thickness(0,3,0,3)};
                    var button=new Button{Style=(Style)FindResource("ShelfButton"),Width=34,Height=34,FontFamily=new System.Windows.Media.FontFamily("Segoe Fluent Icons")};
                    button.Click+=(_,_)=>{
                        if(file.IsBusy) file.Cancellation.Cancel();
                        else if(file.CanOpenFolder) try { Process.Start(new ProcessStartInfo(file.Folder){UseShellExecute=true}); }
                        catch {ActivityCaption.Text="Couldn’t open folder";}
                    };
                    DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);
                    var pause = new Button { Style=(Style)FindResource("ShelfButton"), MinWidth=68, Height=34, DataContext=file };
                    pause.SetBinding(Button.ContentProperty, nameof(WorkspaceTransfer.PauseLabel));
                    pause.Click += (_,_) => file.TogglePause();
                    DockPanel.SetDock(pause,Dock.Right);
                    row.Children.Add(pause);
                    var content=new StackPanel{Margin=new Thickness(0,0,10,0)};
                    content.Children.Add(new TextBlock{TextTrimming=TextTrimming.CharacterEllipsis});
                    content.Children.Add(new System.Windows.Controls.ProgressBar {Maximum=100,Height=4,Margin=new Thickness(0,5,0,0),Foreground=Brushes.DeepSkyBlue});
                    var ring=new System.Windows.Shapes.Ellipse {Width=26,Height=26,StrokeThickness=3,Margin=new Thickness(0,0,12,0),
                        RenderTransformOrigin=new System.Windows.Point(.5,.5),RenderTransform=new RotateTransform(-90)};
                    DockPanel.SetDock(ring,Dock.Left);
                    row.Children.Add(ring);
                    row.Children.Add(content);
                    TransferRows.Children.Add(row);
                }
                // Size to the actual rows, respecting the three-row scroller limit.
                TransferRows.Measure(new System.Windows.Size(Math.Max(1,ActivityWidth-44),double.PositiveInfinity));
                _activityHeight=150+Math.Min(TransferScroll.MaxHeight,TransferRows.DesiredSize.Height);
                if (TimerPeek.IsVisible) PaintTimerPeek((double)GetValue(PeekClockProperty));
            }
            foreach(DockPanel row in TransferRows.Children)
            {
                var file=(WorkspaceTransfer)row.Tag;
                var action=(Button)row.Children[0];
                action.Content=file.IsBusy?"\uE711":"\uE8B7";
                action.ToolTip=file.IsBusy?"Cancel transfer":"Open folder";
                System.Windows.Automation.AutomationProperties.SetName(action,(string)action.ToolTip+" "+file.Name);
                action.Visibility=file.IsBusy||file.CanOpenFolder ? Visibility.Visible:Visibility.Collapsed;
                row.Children[1].Visibility = file.IsBusy ? Visibility.Visible : Visibility.Collapsed;
                var ring=(System.Windows.Shapes.Ellipse)row.Children[2];
                var content=(StackPanel)row.Children[3];
                var bar=(System.Windows.Controls.ProgressBar)content.Children[1];
                bar.IsIndeterminate=file.IsBusy && file.IsIndeterminate;
                bar.Value=file.CanOpenFolder?100:file.Percent;
                bar.Foreground=file.IsBusy?Brushes.DeepSkyBlue:file.CanOpenFolder?Brushes.MediumSpringGreen:Brushes.Orange;
                ring.Stroke=bar.Foreground;
                ring.StrokeDashArray=new DoubleCollection {Math.Max(.3,Math.PI*23*bar.Value/300),30};
                ((TextBlock)content.Children[0]).Text=$"{file.Status}  ·  {file.Name}";
            }
            if (count==0)
            {
                var done=_batch.Count(t=>t.CanOpenFolder);
                var ok=done>0 && done==_batch.Count;
                ConfirmActivity(ok ? done==1?"Transfer complete":"All transfers complete" :
                    $"{done} completed  ·  {_batch.Count-done} failed or canceled",ok);
            }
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
