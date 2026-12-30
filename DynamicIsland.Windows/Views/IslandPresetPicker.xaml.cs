using System.Windows;
using System.Windows.Automation;
using DynamicIsland.Windows.ViewModels;
using RadioButton = System.Windows.Controls.RadioButton;

namespace DynamicIsland.Windows.Views;

public partial class IslandPresetPicker : System.Windows.Controls.UserControl
{
    public IslandPresetPicker() => InitializeComponent();
    internal event Action? Chosen;

    internal void Populate(SettingsViewModel settings, IslandViewModel island, bool small)
    {
        Choices.Children.Clear();
        Choices.Columns = small ? 4 : 2;
        Choices.Rows = small ? 1 : 2;
        Tag = small ? null : island;
        foreach (var shape in SettingsViewModel.IslandPresets)
        {
            var button = new RadioButton
            {
                DataContext = new { shape.Name, shape.Width, shape.Height,
                    ImageSize = Math.Min(shape.Height - 12, 46), Corners = new CornerRadius(shape.Radius),
                    Dimensions = $"{shape.Width} × {shape.Height}" },
                Tag = small ? "Small" : "Gallery",
                CommandParameter = shape.Name,
                IsChecked = settings.ActiveIslandPreset == shape.Name
            };
            AutomationProperties.SetName(button, $"{shape.Name}, {shape.Width} by {shape.Height}");
            button.Click += (_, _) =>
            {
                settings.ApplyIslandPresetCommand.Execute(shape.Name);
                Chosen?.Invoke();
            };
            Choices.Children.Add(button);
        }
    }

    internal void Select(string name)
    {
        foreach (RadioButton item in Choices.Children)
            if (Equals(item.CommandParameter, name)) item.IsChecked = true;
    }

    internal void FocusChoice() =>
        Choices.Children.OfType<RadioButton>().FirstOrDefault(item => item.IsChecked == true)?.Focus();

    internal FrameworkElement? SelectedTile()
    {
        var button = Choices.Children.OfType<RadioButton>().FirstOrDefault(item => item.IsChecked == true);
        return button?.Template?.FindName("Mini", button) as FrameworkElement;
    }
}
