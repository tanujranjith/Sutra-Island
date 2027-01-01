using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyPrivacyAsync(IslandViewModel vm, IslandWindow window,
        PrivacySensorService sensor, Action<PrivacySensorState> update, Action<bool, string> check, string output)
    {
        vm.Settings.IslandWidth = 188; vm.Settings.IslandHeight = 38;
        vm.Settings.AnimationIntensity = AnimationIntensity.Reduced;
        vm.Settings.ShowPrivacyIndicators = true;
        vm.ApplySettings(); window.Show(); window.ApplySettings();
        sensor.ConfigurePolling(TimeSpan.FromSeconds(1)); sensor.Start();
        async Task Idle() { await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); window.UpdateLayout(); }
        var dot = (FrameworkElement)window.FindName("PrivacyIndicatorDot");
        FrameworkElement CameraIndicator() => vm.InlineSensors ? window.CameraSensor : dot;
        check(!vm.ShowPrivacyInUse && dot.Visibility == Visibility.Collapsed, "Inactive sensors do not show an indicator just because an app is open");
        update(new PrivacySensorState(["Camera"], []));
        await WaitForSutraAsync(() => vm.ShowCameraInUse); await Idle();
        check(CameraIndicator().IsVisible && vm.PrivacyCameraApps.SequenceEqual(["Camera"]), "Camera streaming displays the compact indicator and its actual app attribution");
        check(((SolidColorBrush)vm.PrivacyIndicatorBrush).Color == System.Windows.Media.Color.FromRgb(48, 209, 88), "Camera activity uses the green privacy color");
        var indicator=CameraIndicator();
        var p = indicator.TranslatePoint(new System.Windows.Point(), window);
        check(p.X >= 0 && p.Y >= 0 && p.X + indicator.ActualWidth <= window.ActualWidth && p.Y + indicator.ActualHeight <= window.ActualHeight,
            "The green indicator fits inside the compact window at the user's 188 by 38 size");
        check(vm.PrivacyDetailText.Contains("Camera"), "The privacy detail identifies which app uses the camera");
        await CaptureSutraAsync(window, output, "camera-dot-compact");
        vm.Settings.TopNotchMode = true; vm.ApplySettings(); window.ApplySettings(); await Idle();
        check(CameraIndicator().IsVisible, "The green camera indicator remains visible in top notch mode");
        vm.IsExpanded = true; window.ApplySettings(); await Idle();
        check(dot.Visibility == Visibility.Collapsed && ((FrameworkElement)((GraphiteIslandView)window.FindName("GraphiteDeck")).FindName("GraphitePrivacyActivity")).IsVisible,
            "Expansion presents the camera activity inside the expanded island");
        vm.IsExpanded = false; window.ApplySettings(); await Idle();
        check(CameraIndicator().IsVisible, "Collapsing restores the compact camera indicator");
        update(new PrivacySensorState([], ["Microphone app"]));
        await WaitForSutraAsync(() => !vm.ShowCameraInUse && vm.ShowMicInUse); await Idle();
        check(((SolidColorBrush)vm.PrivacyIndicatorBrush).Color == System.Windows.Media.Color.FromRgb(255, 159, 10), "Microphone-only activity uses the orange privacy color");
        update(new PrivacySensorState(["Camera"], ["Microphone app"]));
        await WaitForSutraAsync(() => vm.ShowCameraInUse && vm.ShowMicInUse); await Idle();
        check(!vm.InlineSensors || (window.CameraSensor.IsVisible && window.MicSensor.IsVisible && !dot.IsVisible),
            "Inline privacy shows both live sources without a duplicate external dot");
        check(vm.PrivacyCameraApps.Count == 1 && vm.PrivacyMicApps.Count == 1 && ((SolidColorBrush)vm.PrivacyIndicatorBrush).Color.G == 209,
            "Concurrent camera and microphone activity retains both sources and prioritizes green");
        vm.Settings.ShowMedia=false; vm.ApplySettings(); window.ApplySettings(); await Idle();
        check(!vm.InlineSensors && dot.IsVisible, "Compact layouts without a media lane retain the external privacy indicator");
        vm.Settings.ShowMedia=true; vm.ApplySettings(); window.ApplySettings(); await Idle();
        vm.Settings.ShowPrivacyIndicators = false; vm.ApplySettings(); await Idle();
        check(!vm.ShowPrivacyInUse && dot.Visibility == Visibility.Collapsed, "The existing privacy-indicator setting still disables the dot");
        vm.Settings.ShowPrivacyIndicators = true; vm.ApplySettings(); await Idle();
        check(vm.ShowCameraInUse && CameraIndicator().IsVisible, "Re-enabling privacy indicators restores the active camera indicator immediately");
        update(PrivacySensorState.None);
        await WaitForSutraAsync(() => !vm.ShowPrivacyInUse); await Idle();
        check(dot.Visibility == Visibility.Collapsed, "Stopping sensor use removes the privacy dot");
    }
}
