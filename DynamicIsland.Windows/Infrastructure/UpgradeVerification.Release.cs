using System.Windows;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using Button=System.Windows.Controls.Button;

namespace DynamicIsland.Windows.Infrastructure;
internal static partial class UpgradeVerification
{
    private static async Task VerifyReleaseInteractions(IslandWindow island,IslandViewModel vm,TimerAlarmViewModel timers,string output,Action<bool,string> check)
    {
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); island.UpdateLayout(); }
        vm.Settings.AnimationIntensity=AnimationIntensity.Normal;
        vm.Settings.ExpandOnHover=false;
        vm.Settings.StackActivityBubbles=true;
        vm.IsExpanded=false;
        vm.ApplySettings();island.ApplySettings();
        await island.SetWorkspacePinAsync(IslandGlance.Clock);
        await island.SetWorkspacePinAsync(IslandGlance.None);
        timers.StopwatchPrimaryCommand.Execute(null);
        await Task.Delay(250);
        await Idle();
        check(island.StopwatchOrb.IsVisible,"A running stopwatch creates a detached orb");
        await CaptureSutraAsync(island,output,"watch-000");
        Click(island.StopwatchOrb);
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        int frame=1;
        while(elapsed.ElapsedMilliseconds<760)
        {
            await Task.Delay(24);
            await CaptureSutraAsync(island,output,$"watch-{frame++:000}");
        }
        check(island.ActivityBody.IsVisible && island.ActivityBody.IsHitTestVisible && island.TimerPeek.IsVisible,"Stopwatch joins then reveals the action shelf");
        if (island.TrayOrb.IsVisible)
            check(island.TrayOrb.TranslatePoint(new System.Windows.Point(),island).X >= island.PeekSurface.TranslatePoint(new System.Windows.Point(island.PeekSurface.ActualWidth,0),island).X,"Tray hit target clears the expanded shelf");
        Click(island.ActivitySecondary);
        check(timers.Laps.Count==1 && island.ActivityCaption.Text.Contains("Lap"),"Lap updates the visible split");
        Click(island.ActivityPrimary);
        check(!timers.IsStopwatchRunning && timers.StopwatchElapsed>TimeSpan.Zero,"Pause preserves elapsed time");
        await CaptureSutraAsync(island,output,"stopwatch");
        Click(island.ActivityPrimary);
        Click(island.OrbitClose);
        elapsed.Restart();
        while(elapsed.ElapsedMilliseconds<800)
        {
            await Task.Delay(24);
            await CaptureSutraAsync(island,output,$"return-{frame++:000}");
        }
        check(!island.TimerPeek.IsVisible && timers.IsStopwatchRunning,"Dismissal reverses the shelf without resetting the stopwatch");
        timers.StopwatchResetCommand.Execute(null);
        vm.Settings.AnimationIntensity=AnimationIntensity.Reduced;
        vm.ApplySettings(); island.ApplySettings();
        var prior=vm.FocusModeEnabled;
        var previous=new WorkspaceTransfer("Notes.txt","");previous.Finish("Complete",true);
        var failed=new WorkspaceTransfer("Storyboards.zip","");failed.Report(37);
        var success=new WorkspaceTransfer("Cover.png","");success.Report(82);
        island.WorkspaceTransfers.Insert(0,previous);
        island.WorkspaceTransfers.Insert(0,failed);
        island.WorkspaceTransfers.Insert(0,success);
        vm.StartFocusSession(TimeSpan.FromMinutes(25));
        await Idle();
        await CaptureSutraAsync(island,output,"stack");
        vm.Settings.StackActivityBubbles=false;
        vm.ApplySettings();island.ApplySettings();await Idle();
        await CaptureSutraAsync(island,output,"row");
        vm.Settings.StackActivityBubbles=true;
        vm.ApplySettings();island.ApplySettings();await Idle();
        Click(island.TransferOrb);
        await Idle();
        check(island.TransferRows.Children.Count==2,"Queue shows active batch without old transfers");
        await CaptureSutraAsync(island,output,"transfer");
        failed.Finish("Canceled");success.Finish("Complete",true);
        await WaitForSutraAsync(()=>island.ActivityCaption.Text.Contains("failed or canceled"));
        check(island.ActivityCaption.Text.StartsWith("1 completed"),"Mixed results cannot report successful completion");
        await CaptureSutraAsync(island,output,"mixed");
        Click(island.OrbitClose);
        Click(island.FocusOrb);
        await Idle();
        check(island.FocusTimeline.IsVisible && island.FocusTimeline.Children.Count==32 && island.ActivityCaption.Text.Contains("break"),"Focus opens the segmented timeline with break status");
        await CaptureSutraAsync(island,output,"focus");
        vm.Settings.FocusSessionEndsAt=DateTimeOffset.UtcNow.AddSeconds(-1);
        await WaitForSutraAsync(()=>vm.Settings.FocusOnBreak);
        check(vm.FocusModeEnabled==prior,"A scheduled break restores the previous focus setting");
        Click(island.ActivityPrimary);
        check(!vm.FocusSessionActive,"Ending a break clears the focus session");
        Click(island.OrbitClose);
        island.OpenNoteShortcut();
        await WaitForSutraAsync(()=>island.WorkspacePanel.NoteInput.IsVisible);
        await Idle();
        check(island.WorkspacePanel.NoteInput.IsVisible,"The note shortcut opens the embedded editor");
        await CaptureSutraAsync(island,output,"capture");
        island.CloseWorkspaceMenu();
        await Idle();
        vm.IsExpanded=true;
        await Idle();
        await CaptureSutraAsync(island,output,"dashboard");
        vm.IsExpanded=false;
    }
}
