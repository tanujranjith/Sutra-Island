using System.Reflection;
using System.Windows;
using System.Windows.Input;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using Button = System.Windows.Controls.Button;
using Point = System.Windows.Point;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyBubbleRoutingAsync(IslandWindow island, IslandViewModel vm,
        TimerAlarmService timers, TimerAlarmViewModel timerVm, Action<bool,string> check, string output)
    {
        var settings = vm.Settings;
        settings.ExpandOnHover = settings.AutoHideFullscreen = false;
        settings.ShowNextMeeting = true;
        vm.IsExpanded = vm.KeepExpanded = false;
        timers.StartTimer(TimeSpan.FromMinutes(5), "Keep running");
        var timer = timers.State.Timer.Id;
        await VerifyNotificationMotionAsync(settings, vm, island, check, output);
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void MouseEvent(UIElement target, RoutedEvent route) =>
            target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            { RoutedEvent = route });
        void Meeting(MeetingInfo? info) => typeof(IslandViewModel)
            .GetMethod("OnMeetingChanged", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(vm, [null, info]);
        foreach (var stacked in new[]{false,true})
        foreach (var motion in new[]{AnimationIntensity.Normal, AnimationIntensity.Reduced})
        {
            settings.StackActivityBubbles = stacked;
            settings.AnimationIntensity = motion;
            vm.ApplySettings();
            island.ApplySettings();
            async Task Exercise(Button bubble, Func<bool> selected, Action close)
            {
                var name = $"{bubble.Name} ({(stacked ? "stack" : "row")}, {motion})";
                await WaitForSutraAsync(() => bubble.IsVisible && island.CompactTimerOrb.IsVisible);
                check(!vm.TimerEditorOpen, name + " appears beside the running timer");
                await Task.Delay(250);
                island.UpdateLayout();
                // Use the exposed edge even when the bubbles overlap in a stack.
                var point = island.PointFromScreen(bubble.PointToScreen(
                    new Point(bubble.ActualWidth * .83, bubble.ActualHeight / 2)));
                if (bubble != island.UpdateBubble)
                {
                    var hit = island.InputHitTest(point) as DependencyObject;
                    check(hit != null && (hit == bubble || bubble.IsAncestorOf(hit)), name + " owns its visible edge");
                }
                Click(bubble);
                island.UpdateLayout();
                if (island.InputHitTest(point) is UIElement target)
                    MouseEvent(target, UIElement.MouseLeftButtonUpEvent);
                if (island.PeekHit.IsVisible)
                {
                    MouseEvent(island.PeekHit, UIElement.MouseLeftButtonDownEvent);
                    MouseEvent(island.PeekHit, UIElement.MouseLeftButtonUpEvent);
                }
                await Task.Delay(720);
                check(!vm.TimerEditorOpen && vm.ActiveTimer(timer) != null && selected(),
                    name + " keeps its own panel through release and a second press");
                close();
                await WaitForSutraAsync(() => !island.TimerPeek.IsVisible && !island.WorkspaceMenuOpen);
            }
            timerVm.StopwatchPrimaryCommand.Execute(null);
            await Exercise(island.StopwatchOrb, () => island.WatchDial.IsVisible, () => Click(island.OrbitClose));
            timerVm.StopwatchResetCommand.Execute(null);
            vm.StartFocusSession(TimeSpan.FromMinutes(25));
            await Exercise(island.FocusOrb, () => island.FocusTimeline.IsVisible, () => Click(island.OrbitClose));
            vm.EndFocusSession();
            Meeting(new MeetingInfo("Planning", DateTimeOffset.Now.AddMinutes(4), ""));
            await Exercise(island.MeetingOrb, () => island.ActivityTime.Text == "Planning" && island.ActivityBody.IsVisible, () => Click(island.OrbitClose));
            Meeting(null);
            var transfer = new WorkspaceTransfer("Notes.txt", "");
            transfer.Report(42);
            island.WorkspaceTransfers.Add(transfer);
            // StartWorkspaceTransferAsync refreshes the glance immediately after insertion.
            typeof(IslandWindow).GetMethod("RefreshWorkspaceGlance", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(island, null);
            await Exercise(island.TransferOrb, () => island.TransferScroll.IsVisible, () => Click(island.OrbitClose));
            island.WorkspaceTransfers.Remove(transfer);
            island.WorkspaceTray.Add(new TrayItem(TrayItemKind.Link, "https://example.com", "Example"));
            await Exercise(island.TrayOrb, () => island.WorkspaceMenuOpen && island.WorkspacePanelHost.IsVisible, island.CloseWorkspaceMenu);
            island.WorkspaceTray.Clear();
            island.BeginUpdateProgress(new Version(2,2,3));
            island.ReportUpdateProgress(64);
            await Exercise(island.UpdateBubble, () => island.JoinedService.IsVisible && island.UpdateProgressCard.IsVisible, island.EndUpdateProgress);
        }
        timers.CancelTimer(timer);
    }
}
