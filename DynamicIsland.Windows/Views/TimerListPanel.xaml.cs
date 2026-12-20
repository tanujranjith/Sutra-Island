namespace DynamicIsland.Windows.Views;

public partial class TimerListPanel : System.Windows.Controls.UserControl
{
    public TimerListPanel()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateLayoutMode();
        UpdateLayoutMode();
    }

    private void UpdateLayoutMode()
    {
        var stacked = ActualWidth is > 0 and < 520;
        TimerLayout.ColumnDefinitions[0].Width = stacked
            ? new System.Windows.GridLength(1, System.Windows.GridUnitType.Star)
            : new System.Windows.GridLength(Math.Clamp(ActualWidth * .4, 216, 360));
        TimerLayout.ColumnDefinitions[1].Width = stacked
            ? new System.Windows.GridLength(0)
            : new System.Windows.GridLength(1, System.Windows.GridUnitType.Star);
        System.Windows.Controls.Grid.SetColumn(OptionsPanel, stacked ? 0 : 1);
        System.Windows.Controls.Grid.SetRow(OptionsPanel, stacked ? 3 : 2);
        TimerRingPanel.Margin = stacked ? new System.Windows.Thickness(0, 0, 0, 20) : new System.Windows.Thickness(0, 0, 16, 0);
        OptionsPanel.Margin = stacked ? new System.Windows.Thickness(0) : new System.Windows.Thickness(12, 0, 0, 0);
        TimerRing.Width = Math.Clamp(Math.Min(ActualHeight - 165, ActualWidth * .4 - 24), 130, 250);
        var scale = 250 / TimerRing.Width;
        RunningTimerState.FontSize = 11 * scale;
        RunningTimerLabel.FontSize = Math.Min(20, 13 * scale);
        QuickHeading.Visibility = ActualHeight < 320 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        TimerItemsList.MaxHeight = Math.Clamp(ActualHeight - (ActualHeight < 320 ? 174 : 211), 92, 186);
    }

    private void TimerEntry_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!Infrastructure.IslandKeys.Is("start",e) && (e.Key != System.Windows.Input.Key.Enter || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None)
            || e.OriginalSource is not System.Windows.Controls.TextBox) return;
        e.Handled = true;
        if (!e.IsRepeat && StartCustomTimer.Command?.CanExecute(null) == true)
            StartCustomTimer.Command.Execute(null);
    }
}
