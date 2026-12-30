using System.Windows;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private Guid? _visibleAlarmId;
    private bool _alarmReceiptActive;
    private int _alarmReceiptVersion;
    private double AlertOffset => (_visibleAlarmId != null || _alarmReceiptActive) && _viewModel.IsCompact
        ? GlassShell.Margin.Top : GlassShell.VisibleSize.Height + 12d;

    private static string AlarmTime(AlarmState alarm, DateTimeOffset local) =>
        local.ToLocalTime().ToString(alarm.Use24Hour ? "HH:mm" : "h:mm tt");

    private void SyncAlarmFace()
    {
        var alarm = _viewModel.RingingAlarm;
        if (_viewModel.HasUrgentAlert && _alarmReceiptActive)
        {
            _alarmReceiptActive = false;
            _alarmReceiptVersion++;
        }
        if (alarm?.Id != _visibleAlarmId)
        {
            _visibleAlarmId = alarm?.Id;
            AlarmFace.BeginAnimation(HeightProperty, null);
            AlarmFace.Height = 54;
            AlarmQuick.Visibility = Visibility.Visible;
            AlarmFull.Visibility = Visibility.Collapsed;
            if (alarm != null)
            {
                AlarmQuickLabel.Text = string.IsNullOrWhiteSpace(alarm.Label) ? "Alarm" : alarm.Label;
                AlarmQuickTime.Text = AlarmTime(alarm, alarm.SnoozeUntil ?? alarm.TargetAt ??
                    alarm.RingStartedAt ?? DateTimeOffset.Now);
            }
        }
        AlarmView.Visibility = alarm != null ? Visibility.Visible : Visibility.Collapsed;
        FinishedTimers.Visibility = alarm == null && _viewModel.HasUrgentAlert ? Visibility.Visible : Visibility.Collapsed;
        AlarmReceipt.Visibility = _alarmReceiptActive ? Visibility.Visible : Visibility.Collapsed;
        UrgentAlertAnchor.Y = AlertOffset;
    }

    private void AlarmExpand(object sender, System.Windows.Input.MouseEventArgs args) => ExpandAlarm();
    private void AlarmExpandClick(object sender, RoutedEventArgs args) => ExpandAlarm();

    private void ExpandAlarm()
    {
        if (_visibleAlarmId == null || AlarmFull.Visibility == Visibility.Visible) return;
        AlarmQuick.Visibility = Visibility.Collapsed;
        AlarmFull.Visibility = Visibility.Visible;
        AlarmFace.Height = 188;
        if (_viewModel.IsReducedMotion) return;
        AlarmFace.BeginAnimation(HeightProperty, new DoubleAnimation(54, 188, TimeSpan.FromMilliseconds(240))
            { EasingFunction = IslandMorphEase(true), FillBehavior = FillBehavior.Stop });
        AlarmFull.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170))
            { FillBehavior = FillBehavior.Stop });
    }

    private async void AlarmAction_Click(object sender, RoutedEventArgs args)
    {
        if (sender is not FrameworkElement { Tag: string choice } || !int.TryParse(choice, out var minutes) ||
            _viewModel.RingingAlarm is not { } alarm || _visibleAlarmId != alarm.Id ||
            !_viewModel.RespondToAlarm(alarm.Id, minutes)) return;

        // A second alarm or completed timer takes priority over the brief confirmation.
        if (_viewModel.HasUrgentAlert) { SyncUrgentAlertStrip(false); return; }
        var version = ++_alarmReceiptVersion;
        _alarmReceiptActive = true;
        AlarmReceipt.Text = minutes > 0 && alarm.SnoozeUntil is { } target
            ? $"✓   Snoozed until {AlarmTime(alarm, target)}" : "✓   Alarm stopped";
        SyncUrgentAlertStrip(false);
        await Task.Delay(1500);
        if (version != _alarmReceiptVersion || !IsLoaded) return;
        _alarmReceiptActive = false;
        SyncUrgentAlertStrip(true);
    }
}
