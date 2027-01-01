using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using DynamicIsland.Windows.Views;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using Button=System.Windows.Controls.Button;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    // Isolated Windows run. Capture real controls with local test data and no external actions.
    private static async Task RecordTourAsync(IslandWindow island, IslandViewModel vm, TimerAlarmService timers,
        string output, Action<bool,string> check)
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        object? Run(string name,params object[] args)=>typeof(IslandWindow).GetMethod(name,flags)!.Invoke(island,args);
        void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Shot(string name)
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await CaptureSutraAsync(island,output,name);
        }
        async Task Film(string name,int duration)
        {
            var frames = new List<(long Time, System.Windows.Media.Imaging.RenderTargetBitmap Frame)>();
            bool timerVisible=false;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            do
            {
                await Dispatcher.Yield(DispatcherPriority.Render);
                island.UpdateLayout();
                var stamp=timer.ElapsedMilliseconds;
                if (stamp >= duration && frames.Count != 0) break;
                var frame=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(island.ActualWidth),
                    (int)Math.Ceiling(island.ActualHeight),96,96,System.Windows.Media.PixelFormats.Pbgra32);
                frame.Render((System.Windows.Media.Visual)island.Content);
                frames.Add((stamp,frame));
                if(name=="countdown" && island.PeekControls.IsVisible && island.PeekControls.IsHitTestVisible &&
                   island.PeekControls.Opacity>.95 && island.PeekDial.ActualWidth>120) timerVisible=true;
                await Task.Delay(12);
            }while(timer.ElapsedMilliseconds<duration);
            // Check the actual sampled reveal. Without a physical hover the peek retracts
            // while PNGs are encoded, so visibility after encoding is not a frame assertion.
            if(name=="countdown")check(timerVisible,"Joined timer exposes a full dial and actionable controls");
            foreach(var (stamp,frame) in frames)
            {
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
                using var file=File.Create(Path.Combine(output,$"{name}-{stamp:0000}.png"));
                png.Save(file);
            }
        }
        island.VerifyClientAnimations=true;
        vm.IsExpanded=false;
        vm.Settings.AnimationIntensity=AnimationIntensity.Normal;
        vm.ApplySettings();island.ApplySettings();
        await Task.Delay(550);
        var point=island.PlayPointMotion(false);
        await Film("point-close",221);await point;
        point=island.PlayPointMotion(true);
        await Film("point-open",385);await point;
        Run("CacheTrack");
        typeof(IslandViewModel).GetMethod("OnMediaChanged",flags)!.Invoke(vm,[null,vm.Media with {
            Title="After the Rain", Artist="Sutra Studio", PlaybackState=MediaPlaybackState.Playing
        }]);
        await Film("track",425);
        vm.IsExpanded=true;
        await Film("expand",600);
        vm.IsExpanded=false;
        await Film("fold",550);
        Run("CollapseForGame");
        await Film("game-hide",290);
        Run("RevealForGame");
        Run("ShowDesktopLevel");
        await Film("game-volume",520);
        Run("HideLevel");
        if(island.TrayOrb.IsVisible)
        {
            Press(island.TrayOrb);
            await Film("tray-join",780);
            island.CloseWorkspaceMenu();
            await Task.Delay(650);
        }
        timers.StartTimer(TimeSpan.FromSeconds(133),"Tea break");
        await Shot("orb");
        Run("BeginTimerPeek");
        await Film("countdown",520);

        Run("MoveTimerPeek",false);
        await Film("detach",525);
        timers.CancelTimer();
        island.VerifyClientAnimations=false;
        vm.Settings.AnimationIntensity=AnimationIntensity.Reduced;
        vm.ApplySettings();island.ApplySettings();
        timers.SetAlarm(9,30,false,"Stand-up");
        var alarm=timers.State.Alarms.Last();
        alarm.Phase=AlarmPhase.Ringing;
        alarm.RingStartedAt=DateTimeOffset.Now;
        timers.SelectAlarm(alarm.Id);
        await Shot("ring");
        Run("ExpandAlarm");
        await Shot("snooze");
        timers.DismissAlarm(alarm.Id);
        timers.DeleteAlarm(alarm.Id);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        foreach(int mode in new[]{1,2})
        {
            var mirror=(Window)Run("CreateDisplay",mode)!;
            try {mirror.Show();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);await CaptureSutraAsync(mirror,output,$"display-{mode}");}
            finally {mirror.Close();}
        }
        island.BeginUpdateProgress(new Version(2,2,0));
        island.ReportUpdateProgress(64);
        await WaitForSutraAsync(()=>island.UpdateBubble.IsVisible);
        Press(island.UpdateBubble);
        await Shot("update-progress");
        check(island.UpdateProgressCard.IsVisible && island.JoinedService.IsVisible,"Update joins the Island in place");
        island.ShowUpdateResult(false);
        await Shot("update-retry");
        island.ShowUpdateResult(true);
        await Shot("update-ready");
        var actions = island.UpdateActions.TranslatePoint(new System.Windows.Point(0,island.UpdateActions.ActualHeight),island.JoinedService);
        check(island.UpdateActions.IsVisible && actions.Y<=island.JoinedService.ActualHeight+1,
            "Restart and Later both fit inside the joined panel");
        island.EndUpdateProgress();
        var state=(OfflineRecovery)typeof(IslandWindow).GetField("_connection",flags)!.GetValue(island)!;
        var now=Environment.TickCount64;
        state.Observe(false,now);Run("SyncUpdateProgressCard");
        await WaitForSutraAsync(()=>island.UpdateBubble.IsVisible);
        Press(island.UpdateBubble);
        await Shot("offline");
        state.Observe(true,now+2000);Run("SyncUpdateProgressCard");
        await Shot("reconnected");
        state.Observe(true,now+5000);Run("SyncUpdateProgressCard");
    }
}
