using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyNotificationMotionAsync(AppSettings settings, IslandViewModel vm,
        IslandWindow window, Action<bool, string> check, string output)
    {
        var host = (NotificationMorphHost)window.FindName("NotifBanner");
        var card = (Border)window.FindName("NotifCard");
        var shell = (FrameworkElement)window.FindName("GlassShell");
        void Invoke(string name, params object?[] args) => typeof(IslandViewModel)
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(vm, args);
        void Deliver(uint id) => Invoke("OnNotificationBatch", null, new NotificationInfo[]
        {
            new("Messages", $"Your file is ready {id}", "The export has finished.", id,
                DateTimeOffset.UtcNow, "motion.fixture")
        });
        void Capture(string name)
        {
            window.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth),
                (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render((Visual)window.Content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        // This scenario starts with a fresh queue, independently of command and voice fixtures.
        vm.ClearNotificationHistoryCommand.Execute(null); vm.DismissVisibleBanner();
        vm.ClearQ(); vm.KeepExpanded=false; window.CloseTimerPanel();
        settings.AutoHideFullscreen=false; window.Show();
        await System.Windows.Application.Current.Dispatcher.InvokeAsync(window.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        settings.AnimationIntensity = AnimationIntensity.Normal;
        vm.IsExpanded = false; vm.InteractionProtected = false;
        vm.ApplySettings(); window.ApplySettings();
        settings.ShowNotificationPreviews = false;
        Deliver(1001); window.UpdateLayout();
        File.WriteAllText(Path.Combine(output,"notification-seed-state.txt"), System.Text.Json.JsonSerializer.Serialize(new { host.Visibility, window.IsLoaded, window.IsVisible, vm.IsAirPodsBannerActive, vm.BannerTitle, vm.BannerBody, host.RevealProgress, CardOpacity=card.Opacity, vm.ShowNotification, vm.ShowBanner, vm.FocusModeEnabled, vm.InteractionProtected, vm.HasUrgentAlert, settings.ShowNotifications, vm.IsReducedMotion }));
        check(host.Visibility == Visibility.Visible && host.RevealProgress < 0.1 && card.Opacity == 0,
            "Notification motion: begins as a text-free seed instead of flashing the final card");
        var shellSize = shell.RenderSize;
        var contentSize = card.RenderSize;
        var seedBounds = host.CurrentSurfaceBounds;
        check(vm.BannerTitle == "New notification" && vm.BannerBody.Length == 0 && vm.UnseenCount == 1,
            "Private notification hides the content and counts a new arrival");
        check(seedBounds.Width <= shell.ActualWidth + 1 && seedBounds.Y == 0 && !host.IsHitTestVisible && shell.IsHitTestVisible,
            "Notification motion: detached seed ignores clicks while the Island stays usable");
        await WaitForSutraAsync(() => host.RevealProgress >= .4); window.UpdateLayout();
        check(host.RevealProgress > 0 && host.RevealProgress < 1
            && host.CurrentSurfaceBounds.Width >= seedBounds.Width && !host.HasConnection,
            "Notification motion: real animation renders a growing detached intermediate shape");
        check(shell.RenderSize == shellSize && card.RenderSize == contentSize && card.RenderTransform is TranslateTransform,
            "Notification motion: island stays anchored and text retains its final measured size");
        await WaitForSutraAsync(() => host.RevealProgress == 1 && !host.HasAnimatedProperties); window.UpdateLayout();
        check(host.RevealProgress == 1 && !host.HasConnection && host.IsHitTestVisible && card.Opacity == 1,
            "Notification motion: final card releases the connection and enables controls");
        var root = (UIElement)window.Content;
        var title = (FrameworkElement)window.FindName("NotifTitleText");
        var location = title.TranslatePoint(new System.Windows.Point(title.ActualWidth / 2, title.ActualHeight / 2), root);
        var hit = root.InputHitTest(location) as DependencyObject;
        check(hit != null && (hit == card || card.IsAncestorOf(hit)) && shell.IsHitTestVisible,
            "The composed window routes notification input while retaining playback input");
        var notificationTop = host.TranslatePoint(new System.Windows.Point(), root).Y;
        var islandTop = shell.TranslatePoint(new System.Windows.Point(), root).Y;
        check(notificationTop >= islandTop + shell.ActualHeight + 11
            && host.CurrentSurfaceBounds == new Rect(0, 0, host.ActualWidth, host.ActualHeight),
            "Notification motion: settles below the compact Island with a clear gap");

        // Reproducible keyframe captures use the production geometry and masks.
        foreach (var (progress, name) in new[] { (0.12, "notification-seed"), (0.50, "notification-stretch"), (1d, "notification-settled") })
        {
            host.RevealProgress = progress; Capture(name);
        }
        vm.DismissCurrentNotificationCommand.Execute(null);
        check(shell.IsHitTestVisible, "Dismissing the notification restores playback input");
        Deliver(1002); await Task.Delay(60);
        vm.DismissCurrentNotificationCommand.Execute(null);
        check(host.Visibility == Visibility.Collapsed && !host.HasAnimatedProperties,
            "Notification motion: dismissing during entry removes the animation clock");
        settings.ShowNotificationPreviews = true;
        Deliver(1003);
        await WaitForSutraAsync(() => host.RevealProgress == 1 && !host.HasAnimatedProperties);
        window.UpdateLayout();
        check(host.Visibility == Visibility.Visible && host.RevealProgress == 1 && card.Opacity == 1 &&
              host.IsHitTestVisible && vm.BannerTitle == "Your file is ready 1003",
            "Notification motion: a stale dismissed entrance cannot hide the next notification");
        vm.DismissCurrentNotificationCommand.Execute(null);
        settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.ApplySettings(); window.ApplySettings();
        // Earlier fixture interactions can leave banner delivery intentionally deferred.
        // Establish the idle precondition before testing the reduced-motion entrance.
        vm.InteractionProtected = false;
        check(!vm.DeferOrdinaryBanners, "Notification motion: reduced-motion fixture is idle");
        Deliver(1004); window.UpdateLayout();
        check(host.RevealProgress == 1 && !host.HasConnection && host.IsHitTestVisible && card.Opacity == 1,
            "Notification motion: reduced motion shows usable final content immediately");
        Deliver(1005);
        check(vm.UnseenCount == 2, "Second arrival increments the badge");
        typeof(IslandViewModel).GetField("_bannerSeconds", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, 0d);
        Invoke("PumpNotifications");
        await WaitForSutraAsync(() => window.InboxBubble.IsVisible);
        var previousNotch = settings.TopNotchMode;
        var previousHeight = settings.IslandHeight;
        foreach (var height in new[] { 52, 38 })
        {
            settings.IslandHeight = height;
            vm.ApplySettings();
            window.ApplySettings();
            await Task.Delay(110);
            window.UpdateLayout();
            window.InboxBubble.UpdateLayout();
            check(window.InboxBubble.ActualHeight == height && window.InboxBubble.ActualWidth == height &&
                window.UpdateBubble.Height == height && window.CompactTimerOrb.Height == height &&
                shell.ActualHeight >= height, $"All orb sizes follow the {height} DIP compact Island");
        }
        settings.TopNotchMode = true;
        vm.ApplySettings();
        window.ApplySettings();
        Invoke("OnAudioChanged", null, new AudioState { MasterVolumePercent = 15 });
        Invoke("OnAudioChanged", null, new AudioState { MasterVolumePercent = 16 });
        await Task.Delay(180);
        window.UpdateLayout();
        await WaitForSutraAsync(() => window.InboxBubble.IsVisible && PresentationSource.FromVisual(window.InboxBubble) is not null);
        var bellLeft = window.InboxBubble.PointToScreen(new System.Windows.Point()).X;
        var levelRight = shell.PointToScreen(new System.Windows.Point(shell.ActualWidth, 0)).X;
        check(window.GameLevel.IsVisible && window.VolumePercent.Text == "16%" && window.InboxBubble.IsVisible &&
            bellLeft > levelRight, $"Volume at 16% keeps the bell separate ({bellLeft-levelRight} px gap)");
        Capture("notch-with-bell");
        settings.IslandHeight = previousHeight;
        settings.TopNotchMode = previousNotch;
        vm.ApplySettings();
        window.ApplySettings();
        await WaitForSutraAsync(() => !window.GameLevel.IsVisible);
        var bellHandle = ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(window.InboxBubble)).Handle;
        var islandHandle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var oldTopmost = window.Topmost;
        window.Topmost = true;
        var foreground = Interop.NativeMethods.GetForegroundWindow();
        var raise = typeof(IslandWindow).GetMethod("ReassertTopmost", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (var repeat = 0; repeat < 3; repeat++) raise.Invoke(window, null);
        var order = new List<nint>();
        Interop.NativeMethods.EnumWindows((handle, _) => { order.Add(handle); return true; }, 0);
        check(order.IndexOf(bellHandle) >= 0 && order.IndexOf(bellHandle) < order.IndexOf(islandHandle)
            && Interop.NativeMethods.GetForegroundWindow() == foreground,
            "Bell remains above the Island after repeated topmost refreshes without taking focus");
        check(System.Windows.Controls.Panel.GetZIndex(window.ActivityGroup) > System.Windows.Controls.Panel.GetZIndex(shell)
            && System.Windows.Controls.Panel.GetZIndex(window.WorkspaceBubbles) > System.Windows.Controls.Panel.GetZIndex(shell)
            && System.Windows.Controls.Panel.GetZIndex(host) > System.Windows.Controls.Panel.GetZIndex(shell),
            "Activity orbs, workspace shortcuts and notification previews render above the shell");
        window.Topmost = oldTopmost;
        vm.InteractionProtected = true;
        check(window.InboxBubble.IsVisible, "Bell survives focus and mouse capture before click");
        vm.InteractionProtected = false;
        window.InboxBubble.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        await WaitForSutraAsync(() => window.InboxCard.IsVisible && vm.UnseenCount==0);
        await WaitForSutraAsync(()=>vm.UnseenCount==0);
        await CaptureSutraAsync(window,output,"joined-inbox");
        check(vm.UnseenCount == 0 && vm.NotificationHistory.Count == 2, "Opening the inbox marks arrivals seen without removing history");
        window.CloseInboxButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        await WaitForSutraAsync(()=>!window.TimerPeek.IsVisible);
        vm.ClearNotificationHistoryCommand.Execute(null);
        settings.AnimationIntensity = AnimationIntensity.Normal;
        vm.ApplySettings(); window.ApplySettings();
        vm.InteractionProtected = false;
        for (uint id = 1100; id < 1108; id++) Deliver(id);
        typeof(IslandViewModel).GetField("_bannerSeconds", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, 0d);
        Invoke("PumpNotifications");
        await WaitForSutraAsync(() => window.InboxBubble.IsVisible);
        check(vm.UnseenCount == 8, "Eight arrivals await the pointer press");
        // The native popup goes away on press. Resolve the release against the
        // new visual tree at the original screen point, as Windows does.
        window.InboxBubble.UpdateLayout();
        var bellPoint = window.InboxBubble.PointToScreen(new System.Windows.Point(
            window.InboxBubble.ActualWidth / 2, window.InboxBubble.ActualHeight / 2));
        var press = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent };
        window.InboxBubble.RaiseEvent(press);
        window.UpdateLayout();
        var releaseTarget = window.InputHitTest(window.PointFromScreen(bellPoint)) as UIElement;
        check(releaseTarget == window.PeekHit, $"Bell release hits the shared activity surface ({(releaseTarget as FrameworkElement)?.Name})");
        releaseTarget!.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        check(!vm.TimerEditorOpen && window.TimerPeek.IsVisible,
            "Releasing the bell keeps the inbox join active without opening the timer");
        releaseTarget.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        check(!vm.TimerEditorOpen && window.TimerPeek.IsVisible,
            "A second press during the inbox animation cannot edit a timer");
        await WaitForSutraAsync(() => vm.InboxOpen && window.InboxCard.IsVisible);
        await Task.Delay(900);
        check(press.Handled && window.InboxCard.IsVisible && window.JoinedService.IsHitTestVisible &&
            window.JoinedService.Opacity > .95 && window.InboxCard.ActualHeight > 100 &&
            vm.UnseenCount == 0 && vm.NotificationHistory.Count == 8,
            $"Animated inbox stays open with eight messages (handled={press.Handled}, visible={window.InboxCard.IsVisible}, hit={window.JoinedService.IsHitTestVisible}, opacity={window.JoinedService.Opacity:F2}, height={window.InboxCard.ActualHeight:F1}, unseen={vm.UnseenCount}, count={vm.NotificationHistory.Count})");
        await CaptureSutraAsync(window,output,"eight-inbox");
        var group = VisualDescendants(window.InboxGroups).OfType<System.Windows.Controls.Expander>().First();
        check(!group.IsExpanded, "Repeated notifications start in a compact group");
        var beforeGroup = window.InboxCard.ActualHeight;
        group.IsExpanded = true;
        await WaitForSutraAsync(() => window.InboxCard.ActualHeight > beforeGroup);
        check(window.InboxCard.ActualHeight > beforeGroup, "Opening the group resizes the attached inbox");
        await CaptureSutraAsync(window,output,"expanded-group");
        window.CloseInboxButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        await WaitForSutraAsync(()=>!window.TimerPeek.IsVisible && !vm.InboxOpen);
        settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.ApplySettings(); window.ApplySettings();
        window.NotificationHistoryPopup.IsOpen = false;
        settings.ShowNotificationPreviews = false;
        vm.ClearNotificationHistoryCommand.Execute(null);
    }
}
