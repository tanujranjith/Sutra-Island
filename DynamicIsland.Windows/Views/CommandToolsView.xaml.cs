using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Models;
using UserControl = System.Windows.Controls.UserControl;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Control = System.Windows.Controls.Control;
using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;
using ListBox = System.Windows.Controls.ListBox;
namespace DynamicIsland.Windows.Views;
public partial class CommandToolsView : UserControl
{
    public CommandToolsView() => InitializeComponent();
    private CommandPaletteViewModel Vm => (CommandPaletteViewModel)DataContext;
    public bool HasOpenDropdown => Descendants(this).OfType<ComboBox>().Any(c => c.IsDropDownOpen);
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (var i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) { var child=VisualTreeHelper.GetChild(parent,i); yield return child; foreach(var next in Descendants(child)) yield return next; } }
    public void FocusPanel()
    {
        Control control = Vm.IsStopwatchPanel ? StopwatchPrimary : Vm.IsClipboardPanel ? ClipboardSearchBox : Vm.IsNotificationsPanel ? NotificationSearchBox : Vm.IsConvertPanel ? ConversionValueBox : Vm.IsAudioOutputPanel ? OutputSearchBox : FocusMinutesBox;
        if (!control.IsVisible) return;
        control.Focus(); Keyboard.Focus(control); if(control is TextBox text) text.SelectAll();
    }
    private void Back_Click(object sender,RoutedEventArgs e)=>Vm.ClosePanel();
    private void Close_Click(object sender,RoutedEventArgs e)=>Vm.RequestPaletteClose();
    private void FocusPreset_Click(object sender,RoutedEventArgs e) { if(sender is FrameworkElement {Tag:string value}) Vm.FocusMinutes=value; }
    private void StartFocus_Click(object sender,RoutedEventArgs e)=>Vm.StartPanelFocus();
    private void EndFocus_Click(object sender,RoutedEventArgs e)=>Vm.Island.EndFocusSession();
    private async void RefreshClips_Click(object sender,RoutedEventArgs e)=>await Vm.RefreshClipsAsync();
    private void ClipboardSettings_Click(object sender,RoutedEventArgs e)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:clipboard"){UseShellExecute=true});
    private void ClipRow_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PaletteClip clip } && e.LeftButton == MouseButtonState.Released)
        {
            ClipboardList.SelectedItem = clip;
            ShowClipPreview();
        }
    }

    private void ClipboardList_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!(bool)e.NewValue && ClipPreviewPane != null)
            ClipPreviewPane.Visibility = Visibility.Collapsed;
    }

    private void ClipboardList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ClipPreviewPane == null) return;
        ClipTextScroll.ScrollToTop();
        if (ClipboardList.SelectedItem == null)
            ClipPreviewPane.Visibility = Visibility.Collapsed;
        else if (ClipboardList.IsKeyboardFocusWithin || !string.IsNullOrWhiteSpace(ClipboardSearchBox.Text))
            ShowClipPreview();
    }

    private void ShowClipPreview()
    {
        if (!ClipboardList.IsVisible || ClipboardList.SelectedItem == null || ClipPreviewPane.Visibility == Visibility.Visible) return;
        ClipPreviewPane.Visibility = Visibility.Visible;
        if (SystemParameters.ClientAreaAnimation)
            ClipPreviewPane.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
    }

    private void CopyPreview_Click(object sender, RoutedEventArgs e) => Vm.CopyClip(ClipboardList.SelectedItem as PaletteClip);

    private void ClipboardList_Click(object sender,MouseButtonEventArgs e) { if(e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(ClipboardList,source) is ListBoxItem {DataContext:PaletteClip clip}) Vm.CopyClip(clip); }
    private async void Mirroring_Click(object sender,RoutedEventArgs e)=>await Vm.ToggleMirroringAsync();
    private void DismissBanner_Click(object sender,RoutedEventArgs e)=>Vm.DismissPanelBanner();
    private void ClearHistory_Click(object sender,RoutedEventArgs e)=>Vm.ClearPanelHistory();
    private void RemoveNotification_Click(object sender,RoutedEventArgs e) { if(sender is FrameworkElement {DataContext:NotificationHistoryItem item}) Vm.RemoveHistoryItem(item); e.Handled=true; }
    private void SwapConversion_Click(object sender,RoutedEventArgs e)=>Vm.SwapConversion();
    private void CopyConversion_Click(object sender,RoutedEventArgs e)=>Vm.CopyConversion();
    private async void RefreshOutputs_Click(object sender,RoutedEventArgs e)=>await Vm.RefreshOutputsAsync();
    private async void OutputList_Click(object sender,MouseButtonEventArgs e) { if(e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(OutputList,source) is ListBoxItem {DataContext:AudioOutputDevice device}) await Vm.SelectOutputAsync(device); }
    private void Tools_PreviewKeyDown(object sender,KeyEventArgs e)
    {
        var key=Infrastructure.IslandKeys.ActionKey("Command palette",e);
        if(key is not (Key.Up or Key.Down)) return;
        ListBox? list = ClipboardSearchBox.IsKeyboardFocusWithin ? ClipboardList : OutputSearchBox.IsKeyboardFocusWithin ? OutputList : null;
        if(list is null || list.Items.Count==0) return;
        list.SelectedIndex=Math.Clamp(list.SelectedIndex+(key==Key.Down?1:-1),0,list.Items.Count-1); if (list == ClipboardList) ShowClipPreview();
        list.ScrollIntoView(list.SelectedItem); e.Handled=true;
    }
}
