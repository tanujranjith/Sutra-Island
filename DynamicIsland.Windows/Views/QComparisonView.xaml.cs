using System.Windows;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

public partial class QComparisonView : System.Windows.Controls.UserControl
{
    private bool _stacked;
    private int _leftCopyVersion;
    private int _rightCopyVersion;

    public QComparisonView()
    {
        InitializeComponent();
        ComparisonScroller.ScrollChanged += ReadingPositionChanged;
        SizeChanged += (_, _) =>
        {
            var narrow = ActualWidth < 760 || ActualHeight < 340;
            _stacked = narrow;
            // Stacked answers take their natural height under one scroll owner.
            // In two columns each side can still be read independently.
            LeftScroller.VerticalScrollBarVisibility = RightScroller.VerticalScrollBarVisibility = narrow
                ? System.Windows.Controls.ScrollBarVisibility.Disabled : System.Windows.Controls.ScrollBarVisibility.Auto;
            ComparisonScroller.VerticalScrollBarVisibility = narrow ? System.Windows.Controls.ScrollBarVisibility.Auto : System.Windows.Controls.ScrollBarVisibility.Disabled;
            ComparisonLayout.Height = narrow ? double.NaN : ActualHeight;
            System.Windows.Controls.Grid.SetColumn(RightCard, narrow ? 0 : 2);
            System.Windows.Controls.Grid.SetRow(RightCard, narrow ? 1 : 0);
            AnswerColumns.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 18);
            AnswerColumns.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            AnswerColumns.RowDefinitions[0].Height = narrow ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            AnswerColumns.RowDefinitions[1].Height = narrow ? GridLength.Auto : new GridLength(0);
            RightCard.Margin = narrow ? new Thickness(0, 14, 0, 0) : new Thickness(0);
        };
    }
    private IslandViewModel? Model => DataContext as IslandViewModel;
    private void ComparisonScroller_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (!_stacked || ComparisonScroller.ScrollableHeight <= 0) return;
        ComparisonScroller.ScrollToVerticalOffset(ComparisonScroller.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private void ReadingPositionChanged(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
    {
        if (!IsVisible || Model is not { QShowComparison: true } model) return;
        static bool AtEnd(System.Windows.Controls.ScrollViewer scroll) =>
            scroll.VerticalOffset >= scroll.ScrollableHeight - 12;
        model.FollowLatestAnswer = _stacked ? AtEnd(ComparisonScroller) : AtEnd(LeftScroller) && AtEnd(RightScroller);
    }

    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button || Model is not { } model) return;
        var right = button == RightCopy;
        if (right ? !model.QRightCanCopy : !model.QLeftCanCopy) return;
        var version = right ? ++_rightCopyVersion : ++_leftCopyVersion;
        try
        {
            model.CopyComparisonAnswer(right);
            button.Content = "Copied";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            button.Content = "Copy failed · Try again";
        }
        await Task.Delay(1500);
        if (version == (right ? _rightCopyVersion : _leftCopyVersion)) button.Content = "Copy";
    }
    private async void LeftRetry_Click(object sender, RoutedEventArgs e) { if (Model is { } vm) await vm.RetryComparisonAsync(false); }
    private async void RightRetry_Click(object sender, RoutedEventArgs e) { if (Model is { } vm) await vm.RetryComparisonAsync(true); }
}
