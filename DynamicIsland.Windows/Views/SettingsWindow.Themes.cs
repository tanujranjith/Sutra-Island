using System.Windows;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

public partial class SettingsWindow
{
    private IslandAppearance? _galleryOriginal, _lastAppearance;
    private bool _finishingTheme;
    private void BeginTheme(SettingsViewModel editor)
    {
        if (_finishingTheme || _galleryOriginal!=null) return;
        _galleryOriginal=_lastAppearance ?? editor.CaptureAppearance();
        editor.SetAppearancePreview(_galleryOriginal);
        ThemeDraftBar.Visibility=Visibility.Visible;
    }
    private void FinishTheme(bool keep)
    {
        if(_galleryOriginal==null || DataContext is not SettingsViewModel editor) return;
        _finishingTheme=true;
        editor.SetAppearancePreview(null);
        try { if(!keep) editor.ApplyAppearance(_galleryOriginal); }
        finally { _finishingTheme=false; }
        _lastAppearance=editor.CaptureAppearance();
        _galleryOriginal=null;
        ThemeDraftBar.Visibility=Visibility.Collapsed;
        _=editor.SaveAsync(false);
        ThemeFeedback.Text=keep ? "Appearance applied" : "Previous appearance restored";
        UpdatePreviewPane();
    }
    private void FinishTheme_Click(object sender,RoutedEventArgs e) => FinishTheme(sender is FrameworkElement {Tag:"keep"});

    private void ThemeTile_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel editor || sender is not FrameworkElement button) return;
        BeginTheme(editor);
        if (button.DataContext is IslandAppearance profile)
            editor.ApplyAppearance(profile);
        else if (button.Tag is string id && Enum.TryParse<Models.ThemeMode>(id, out var mode))
            editor.ApplyAppearance(editor.CaptureAppearance() with
            {
                Theme = mode, Surface = mode == Models.ThemeMode.Custom ? "#281B42" : editor.CustomThemeColorHex,
                CustomColors = false, Adaptive = true, Text = ""
            });
        else return;
        _previewPaneCollapsed = false;
        SelectMode(SettingsPreviewMode.Compare, true);
        UpdatePreviewPane();
    }

    private async void SaveTheme_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel editor || !ThemeLibrary.IsEnabled) return;
        ThemeLibrary.IsEnabled = false;
        try
        {
            if (sender is FrameworkElement { DataContext: IslandAppearance theme })
            {
                await editor.DeleteAppearanceAsync(theme);
                ThemeFeedback.Text = $"Removed {theme.Name}";
            }
            else
            {
                await editor.SaveAppearanceAsync(ThemeName.Text);
                ThemeFeedback.Text = $"Saved {ThemeName.Text.Trim()}";
                ThemeName.Clear();
            }
        }
        catch (ArgumentException error) { ThemeFeedback.Text = error.Message; }
        catch (Exception) { ThemeFeedback.Text = "Couldn’t save the theme. Try again."; }
        finally { ThemeLibrary.IsEnabled = true; }
    }
}
