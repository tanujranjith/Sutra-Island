using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.ViewModels;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;

namespace DynamicIsland.Windows.Views;

public partial class SettingsWindow
{
    private SettingsPreviewMode _previewMode;
    private SettingsPreviewLayout _previewLayout;
    private bool _navigationOpen;
    private double _savedPreviewOffset;
    private bool _magnifyCompact = true;
    private bool RailVisible => _previewLayout.UsesRail && !_navigationOpen;
    private static readonly SolidColorBrush SelectedMode = BrushFrom("#39414C");
    private static readonly SolidColorBrush InactiveMode = BrushFrom("#C1C5CE");

    private void InitializePreview()
    {
        CompactPlayer.Island = ExpandedPlayer.Island = _islandWindow;
        PreviewIslandData.DataContext = _islandViewModel;
        CompactBox.SizeChanged += (_, _) => UpdateDimensions();
        CompactPlayer.NaturalSizeChanged += (_, _) => UpdateDimensions();
        ExpandedPlayer.NaturalSizeChanged += (_, _) => UpdateDimensions();
        CompactPlayer.SetExpanded(false, false);
        ExpandedPlayer.SetExpanded(true, false);
        SelectMode(SettingsPreviewMode.Compact, false);
        ShapeChoices.SizeChanged += (_, e) => ShapeChoices.Columns = e.NewSize.Width < 462 ? 2 : 4;
        PreviewMouseDown += (_, e) =>
        {
            if (_navigationOpen && !SettingsNavigation.IsMouseOver) CloseNavigation(false);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (!e.Handled && e.Key == Key.Escape && _navigationOpen)
            {
                CloseNavigation();
                e.Handled = true;
            }
        };
    }

    private void ShowNavigation()
    {
        if (!RailVisible) return;
        _navigationOpen = true;
        UpdateNavigationWidth();
    }

    private void CloseNavigation(bool focus = true)
    {
        _navigationOpen = false;
        SettingsSearchBox.Clear();
        UpdateNavigationWidth();
        if (focus) NavigationMenu.Focus();
    }

    private void NavigationMenu_Click(object sender, RoutedEventArgs e)
    {
        ShowNavigation();
        SettingsSearchBox.Focus();
    }

    private void RailSearch_Click(object sender, RoutedEventArgs e) => FocusSearch();

    private void FocusSearch()
    {
        ShowNavigation();
        SettingsSearchBox.Focus();
        SettingsSearchBox.SelectAll();
    }

    private void UpdateNavigationWidth()
    {
        var rail = RailVisible;
        var normal = rail ? Visibility.Collapsed : Visibility.Visible;
        SettingsNavigation.Width = _navigationOpen ? 232 : _previewLayout.NavigationWidth;
        NavigationLayout.Margin = rail ? new Thickness(12, 16, 10, 12) :
            (ActualHeight > 0 ? ActualHeight : Height) < 650 ? new Thickness(10) : new Thickness(13, 23, 13, 16);
        SettingsNavigationScroller.Tag = rail ? "Rail" : null;
        NavigationBrandName.Visibility = SearchField.Visibility = NavigationFooter.Visibility = normal;
        SettingsBrandLogo.Margin = rail ? new Thickness(7, 0, 0, 0) : new Thickness(0, 0, 10, 0);
        RailSearch.Visibility = NavigationMenu.Visibility = rail ? Visibility.Visible : Visibility.Collapsed;
        BehaviorNavLabel.Visibility = IslandNavLabel.Visibility = SettingsSearchBox.Text.Length == 0 ? normal : Visibility.Collapsed;
    }

    private void UpdatePreviewPane(double width = 0, double height = 0)
    {
        if (width <= 0) width = ActualWidth > 0 ? ActualWidth : Width;
        if (height <= 0) height = ActualHeight > 0 ? ActualHeight : Height;
        var available = _currentSection is "overview" or "content" or "appearance" or "position";
        var visible = available && !_previewPaneCollapsed;
        _previewLayout = SettingsPreviewLayout.ForWindow(width, height, visible, _previewMode);
        if (!_previewLayout.UsesRail) _navigationOpen = false;
        if (_previewLayout.UsesRail && SettingsSearchBox.Text.Length > 0) _navigationOpen = true;
        UpdateNavigationWidth();
        NavigationColumn.Width = new GridLength(_previewLayout.NavigationWidth);
        PreviewColumn.Width = new GridLength(_previewLayout.SideWidth);
        TopPreviewRow.Height = new GridLength(_previewLayout.TopHeight);
        var above = _previewLayout.TopHeight > 0;
        Grid.SetColumn(PreviewPane, above ? 1 : 2);
        Grid.SetRowSpan(PreviewPane, above ? 1 : 2);
        PreviewPane.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ShowPreviewButton.Visibility = available && !visible ? Visibility.Visible : Visibility.Collapsed;
        PreviewPane.Padding = above ? new Thickness(12, 8, 12, 8) : new Thickness(20, 16, 20, 22);
        PreviewPane.BorderThickness = above ? new Thickness(0, 0, 0, 1) : new Thickness(1, 0, 0, 0);
        PreviewHeading.Margin = new Thickness(0, 0, 46, above ? 3 : 14);
        var inset = width < 850 ? 14 : _previewLayout.SideWidth > 0 ? 21 : 38;
        SettingsContentScroller.Padding = new Thickness(inset, height < 650 ? 12 : 22, inset, 30);
    }

    private void TogglePreviewPane_Click(object sender, RoutedEventArgs e)
    {
        // Resizing a long form into one column can clamp the old scroll offset.
        if (!_previewPaneCollapsed) _savedPreviewOffset = SettingsContentScroller.VerticalOffset;
        _previewPaneCollapsed = !_previewPaneCollapsed;
        UpdatePreviewPane();
        if (_previewPaneCollapsed) ShowPreviewButton.Focus();
        else
        {
            SurfaceMotion.Enter(PreviewPane, _islandViewModel.Settings.AnimationIntensity, 9, 0);
            CollapsePreviewButton.Focus();
            SettingsContentScroller.ScrollToVerticalOffset(_savedPreviewOffset);
        }
    }

    private void PreviewMode_Click(object sender, RoutedEventArgs e)
    {
        var mode = sender == ComparePreviewButton ? SettingsPreviewMode.Compare :
            sender == ExpandedPreviewButton ? SettingsPreviewMode.Expanded : SettingsPreviewMode.Compact;
        if (mode != _previewMode) SelectMode(mode, true);
    }

    private void SelectMode(SettingsPreviewMode mode, bool animate)
    {
        _previewMode = mode;
        animate &= IsVisible && PreviewPane.IsVisible && !_islandViewModel.IsReducedMotion;
        double Center(FrameworkElement box) =>
            box.TranslatePoint(new System.Windows.Point(0, box.ActualHeight * .5), PreviewPane).Y;
        var compactY = animate && CompactBox.IsVisible ? Center(CompactBox) : double.NaN;
        var expandedY = animate && ExpandedBox.IsVisible ? Center(ExpandedBox) : double.NaN;
        void Mark(Button button, SettingsPreviewMode choice)
        {
            var selected = mode == choice;
            button.Background = selected ? SelectedMode : Brushes.Transparent;
            button.Foreground = selected ? Brushes.White : InactiveMode;
            AutomationProperties.SetItemStatus(button, selected ? "Selected" : "");
        }
        Mark(CompactPreviewButton, SettingsPreviewMode.Compact);
        Mark(ExpandedPreviewButton, SettingsPreviewMode.Expanded);
        Mark(ComparePreviewButton, SettingsPreviewMode.Compare);
        CompactZoom.Visibility = mode == SettingsPreviewMode.Compact ? Visibility.Visible : Visibility.Collapsed;
        CompactSurface.Visibility = mode == SettingsPreviewMode.Expanded ? Visibility.Collapsed : Visibility.Visible;
        ExpandedSurface.Visibility = mode == SettingsPreviewMode.Compact ? Visibility.Collapsed : Visibility.Visible;
        CompactPreviewRow.Height = new GridLength(mode == SettingsPreviewMode.Expanded ? 0 : 2, GridUnitType.Star);
        ExpandedPreviewRow.Height = new GridLength(mode == SettingsPreviewMode.Compact ? 0 : 3, GridUnitType.Star);
        UpdatePreviewPane();
        UpdateDimensions();
        SurfaceMotion.Settle(CompactSurface);
        SurfaceMotion.Settle(ExpandedSurface);
        if (!animate) return;

        // The player that remains visible moves from its previous center.
        PreviewPane.UpdateLayout();
        void PresentSurface(FrameworkElement surface, FrameworkElement box, double previousY, double entry)
        {
            if (!surface.IsVisible) return;
            if (double.IsNaN(previousY))
            {
                SurfaceMotion.Enter(surface, _islandViewModel.Settings.AnimationIntensity, 0, entry);
                return;
            }
            var translate = new TranslateTransform();
            surface.RenderTransform = translate;
            translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(previousY - Center(box), 0, _islandWindow.MainIslandMorphDuration(mode == SettingsPreviewMode.Compare))
                {
                    FillBehavior = FillBehavior.Stop, EasingFunction = IslandWindow.IslandMorphEase(true)
                });
        }
        PresentSurface(CompactSurface, CompactBox, compactY, -14);
        PresentSurface(ExpandedSurface, ExpandedBox, expandedY, 16);
    }

    private void CompactZoom_Click(object sender, RoutedEventArgs e)
    {
        _magnifyCompact = !_magnifyCompact;
        CompactPlayer.LayoutTransform = _magnifyCompact ? new ScaleTransform(1.44, 1.44) : Transform.Identity;
        UpdateDimensions();
    }

    private void UpdateDimensions()
    {
        static string Dimensions(PreviewPlayer player) =>
            $"{player.NaturalSize.Width:0} × {player.NaturalSize.Height:0} px";
        CompactDimensions.Text = Dimensions(CompactPlayer);
        if (CompactBox.ActualWidth > 0 && CompactPlayer.NaturalSize.Width > 0)
            CompactZoom.Content = $"{CompactBox.ActualWidth / CompactPlayer.NaturalSize.Width:P0}";
        ExpandedDimensions.Text = Dimensions(ExpandedPlayer);
    }

    private void DesktopPreview_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings) return;
        var expanded = sender == DesktopExpandedButton;
        var preview = new DesktopPreviewWindow(settings, _islandViewModel, expanded, _islandWindow)
        {
            Owner = this, TransitionSource = expanded ? ExpandedBox : CompactBox
        };
        preview.ShowDialog();
        FinishTheme(preview.Accepted);
        if (!IsVisible) return;
        UpdateDimensions();
        ((Button)sender).Focus();
    }

    private void SettlePresentation()
    {
        SurfaceMotion.Settle(SectionSurface);
        SurfaceMotion.Settle(PreviewPane);
        SurfaceMotion.Settle(CompactSurface);
        SurfaceMotion.Settle(ExpandedSurface);
    }

    private void IslandPreviewOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IslandViewModel.PrimaryTextBrush)) Resources["SettingsTextBrush"] = _islandViewModel.PrimaryTextBrush;
        if (e.PropertyName == nameof(IslandViewModel.SecondaryTextBrush)) Resources["Muted"] = _islandViewModel.SecondaryTextBrush;
        if (e.PropertyName == nameof(IslandViewModel.IsReducedMotion) && _islandViewModel.IsReducedMotion)
            SettlePresentation();
    }
}
