using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Windows.Services;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using Shape = System.Windows.Shapes.Path;

namespace DynamicIsland.Windows.Views;

public partial class GraphiteIslandView
{
    private bool _savedQueue;
    private IReadOnlyList<MediaSessionService.Choice> _queueSources = [];
    private MediaSessionService.Choice[] _queuedItems = [];

    private void RefreshQueue()
    {
        if (_savedQueue) return;
        var sources = Vm.MediaChoices;
        if (_queuedItems.SequenceEqual(Vm.UpNext) &&
            (QueueSkip.Visibility == Visibility.Visible) == (Vm.UpNext.Count == 0 && Vm.Media.CanNext) &&
            sources.Count == _queueSources.Count && sources.Zip(_queueSources).All(pair =>
                pair.First.SameSession(pair.Second) && pair.First.Title == pair.Second.Title &&
                pair.First.Status == pair.Second.Status)) return;
        var offset = InlineScroll.VerticalOffset;
        ShowQueue(false);
        InlineScroll.ScrollToVerticalOffset(offset);
    }

    private void ToggleSavedQueue(object sender, RoutedEventArgs e) => ShowQueue(!_savedQueue);

    private void QueueSkipClick(object sender, RoutedEventArgs e)
    {
        if (!Vm.NextCommand.CanExecute(null)) return;
        Vm.NextCommand.Execute(null);
        CloseDrawer();
    }

    private void ShowQueue(bool saved)
    {
        _savedQueue = saved;
        InlinePanel.MinHeight = 0;
        InlinePanel.VerticalAlignment = VerticalAlignment.Center;
        _queueSources = Vm.MediaChoices;
        _queuedItems = Vm.UpNext.ToArray();
        _refresh.Start();
        QueueTools.Visibility = Visibility.Visible;
        QueueSkip.Visibility = !saved && Vm.UpNext.Count == 0 && Vm.Media.CanNext ? Visibility.Visible : Visibility.Collapsed;
        QueueSaved.Visibility = saved || Vm.Settings.SavedMedia?.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        QueueTabLabel.Text = saved ? "Up next" : "Saved";
        SavedMark.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(QueueSaved, QueueTabLabel.Text);
        InlineTitle.Text = saved ? "Saved tracks" : "Up next";
        InlineTitle.ToolTip = saved ? "Saved track details" : "Queue open Windows media sessions. The playback app controls its own playlist.";
        InlineRows.Children.Clear();
        InlineScroll.ScrollToTop();
        if (saved)
        {
            foreach (var track in Vm.Settings.SavedMedia ?? [])
            {
                var parts = track.Split("  ·  ", 2);
                var controls = SessionRow(parts[0], parts.Length > 1 ? parts[1] : "Saved track", null);
                QueueAction(controls, "Copy", "Copy track details", () =>
                {
                    try { System.Windows.Clipboard.SetText(track); InlineTitle.Text = "Copied"; }
                    catch { InlineTitle.Text = "Clipboard unavailable"; }
                });
            }
            return;
        }

        var generation = _generation;
        var position = 0;
        foreach (var queued in _queuedItems)
        {
            var item = _queueSources.FirstOrDefault(q => q.SameSession(queued)) ?? queued;
            var controls = SessionRow(item.Title, $"{++position:00}   ·   {item.Status}", item);
            QueueAction(controls, "Play", "Play now", async () =>
            {
                var played = await Vm.PlaySessionAsync(item);
                if (_generation != generation) return;
                if (played) CloseDrawer();
                else InlineTitle.Text = "Session unavailable";
            });
            QueueAction(controls, "−", "Remove from queue", () =>
            {
                Vm.QueueSession(item);
                ShowQueue(false);
            });
        }
        foreach (var item in _queueSources)
        {
            if (_queuedItems.Any(q => q.SameSession(item))) continue;
            var controls = SessionRow(item.Title, item.Status, item);
            QueueAction(controls, "+  Queue", "Add to queue", () =>
            {
                Vm.QueueSession(item);
                ShowQueue(false);
            });
        }
        if (InlineRows.Children.Count == 0)
        {
            SessionRow("Queue is empty", "Open media in another app to add it here.", null);
        }
    }

    private StackPanel SessionRow(string title, string detail, MediaSessionService.Choice? item)
    {
        var name = string.IsNullOrWhiteSpace(title) ? "Untitled media" :
            string.Join(" ", title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var row = new Grid { Height = 56, Margin = new Thickness(0,0,0,4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var bg = new Border { CornerRadius = new CornerRadius(14), Background = Vm.ShellControlHoverBrush };
        Grid.SetColumnSpan(bg, 3);
        row.Children.Add(bg);
        var cover = new Grid { Width = 40, Height = 40, Clip = new RectangleGeometry(new Rect(0,0,40,40),10,10),
            Background = Vm.AccentSoftBrush };
        cover.Children.Add(new Shape { Data = Geometry.Parse("M1,8 V14 M6,4 V18 M11,1 V21 M16,6 V16 M21,9 V13"),
            Stroke = Vm.AccentBrush, StrokeThickness = 2.5, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center });
        if (item != null)
        {
            var image = new Image { Stretch = Stretch.UniformToFill };
            cover.Children.Add(image);
            _ = ShowCover(item,image);
        }
        row.Children.Add(cover);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3,0,8,0) };
        Grid.SetColumn(text,1);
        text.Children.Add(new TextBlock { Style = (Style)FindResource("Ink"), Text = name, ToolTip = name,
            TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold, FontSize = 15 });
        text.Children.Add(new TextBlock { Style = (Style)FindResource("Muted"), Text = detail,
            TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, Margin = new Thickness(0,2,0,0) });
        row.Children.Add(text);
        var controls = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,10,0) };
        Grid.SetColumn(controls,2);
        row.Children.Add(controls);
        InlineRows.Children.Add(row);
        controls.Tag = name;
        return controls;
    }

    private void QueueAction(StackPanel controls, string label, string action, Action invoke)
    {
        var small = label == "−";
        var button = new Button { Style = (Style)FindResource("Icon"), Background = Vm.AccentSoftBrush,
            Height = 32, Width = small ? 32 : label == "Play" ? 58 : 82, Margin = new Thickness(4,0,0,0),
            ToolTip = action, Content = new TextBlock { Text = label, Style = (Style)FindResource("Ink"),
                FontSize = small ? 20 : 13, FontWeight = FontWeights.SemiBold } };
        AutomationProperties.SetName(button, action + " " + controls.Tag);
        button.Click += (_,_) => invoke();
        controls.Children.Add(button);
    }
}
