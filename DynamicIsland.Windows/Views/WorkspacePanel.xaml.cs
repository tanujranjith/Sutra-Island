using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using Clipboard = System.Windows.Clipboard;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using ListBoxItem = System.Windows.Controls.ListBoxItem;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace DynamicIsland.Windows.Views;

public partial class WorkspacePanel : System.Windows.Controls.UserControl
{
    private IslandWindow? _island;
    private WorkspaceTab _tab;
    private int _session;
    private bool _syncingPin, _saving;
    private System.Windows.Point _origin;
    private TrayItem? _dragItem;

    public WorkspacePanel() => InitializeComponent();

    internal event EventHandler? CloseRequested;
    internal event EventHandler? NoteSaved;

    internal void Open(IslandWindow island, WorkspaceTab tab)
    {
        ClosePanel();
        _tab = tab;
        _island = island;
        (Heading.Text, PanelIcon.Text) = tab switch
        {
            WorkspaceTab.Capture => ("Quick Capture", "\uE70F"),
            WorkspaceTab.Transfers => ("Transfers", "\uE896"),
            WorkspaceTab.Pinned => ("Pinned item", "\uE718"),
            _ => ("Drop Tray", "\uE7B8")
        };
        Capture.Visibility = Tray.Visibility = Pinned.Visibility = Transfers.Visibility = Visibility.Collapsed;
        Feedback.Visibility = Visibility.Collapsed;
        switch (tab)
        {
            case WorkspaceTab.Capture:
                Capture.Visibility = Visibility.Visible;
                island.BindWorkspaceDraft(NoteInput);
                NoteHistory.Children.Clear();
                foreach (var note in island.WorkspaceNotes.Take(20))
                {
                    var label = new TextBlock {Text=note.Text.ReplaceLineEndings(" "), MaxWidth=140,
                        TextTrimming=TextTrimming.CharacterEllipsis};
                    var recent = new System.Windows.Controls.Button { Content=label, ToolTip="Insert into draft",
                        Margin=new Thickness(0,0,0,5), HorizontalContentAlignment=System.Windows.HorizontalAlignment.Left,
                        Padding=new Thickness(7,4,7,4) };
                    recent.Click+=(_,_)=>{
                        var start=NoteInput.CaretIndex;
                        var insert=note.Text;
                        if(NoteInput.Text.Length+insert.Length>NoteInput.MaxLength){ Report("This note won’t fit in the draft."); return; }
                        NoteInput.Text=NoteInput.Text.Insert(start,insert);
                        NoteInput.Focus();
                        NoteInput.CaretIndex=start+insert.Length;
                    };
                    NoteHistory.Children.Add(recent);
                }
                if(NoteHistory.Children.Count==0)NoteHistory.Children.Add(new TextBlock{Text="No saved notes yet",Opacity=.65});
                NoteRail.Visibility=island.ActualWidth>=510?Visibility.Visible:Visibility.Collapsed;
                var shortcut = IslandKeys.ById("save");
                var keys = System.Windows.Application.Current is App { ShortcutSettings: { } s } ? shortcut.Read(s) : shortcut.Default;
                KeyCaps.ItemsSource = keys.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                SaveNote.ToolTip = keys;
                RefreshDraft();
                break;
            case WorkspaceTab.Pinned:
                Pinned.Visibility = Visibility.Visible;
                Pins.ItemsSource = WorkspaceWindow.PinOptions;
                island.WorkspacePinChanged += SyncPin;
                SyncPin();
                break;
            case WorkspaceTab.Transfers:
                Transfers.Visibility = Visibility.Visible;
                TransferList.ItemsSource = island.WorkspaceTransfers;
                break;
            default:
                Tray.Visibility = Visibility.Visible;
                TrayList.ItemsSource = island.WorkspaceTray;
                if (TrayList.HasItems) TrayList.SelectedIndex = 0;
                break;
        }

        var session = _session;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (session != _session || !IsVisible) return;
            UIElement target = tab switch
            {
                WorkspaceTab.Capture => NoteInput,
                WorkspaceTab.Pinned => Pins.ItemContainerGenerator.ContainerFromItem(Pins.SelectedItem) as UIElement ?? Pins,
                WorkspaceTab.Transfers => TransferList.HasItems ? TransferList : NewTransfer,
                _ => TrayList.HasItems ? TrayList : Paste
            };
            target.Focus();
            if (tab == WorkspaceTab.Capture) NoteInput.CaretIndex = NoteInput.Text.Length;
        }));
    }

    internal void ClosePanel()
    {
        ++_session;
        if (_island != null) _island.WorkspacePinChanged -= SyncPin;
        _island = null;
        _dragItem = null;
        NoteHistory.Children.Clear();
        TrayList.ItemsSource = TransferList.ItemsSource = Pins.ItemsSource = null;
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);
    private void Full_Click(object sender, RoutedEventArgs e)
    {
        var island = _island;
        var tab = _tab;
        CloseRequested?.Invoke(this, EventArgs.Empty);
        island?.ShowWorkspace(tab);
    }

    private void Report(string text)
    {
        Feedback.Text = text;
        Feedback.Visibility = Visibility.Visible;
    }

    private async void Panel_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (_tab == WorkspaceTab.Capture && IslandKeys.Is("save", e))
        {
            e.Handled = true;
            if (!e.IsRepeat) await SaveAsync();
        }
        else if (_tab == WorkspaceTab.Tray && Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.V or Key.C)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.V) await PasteAsync();
            else CopySelected();
        }
    }

    private void DraftChanged(object sender, TextChangedEventArgs e)
    {
        if (SaveNote != null) RefreshDraft();
    }

    private void RefreshDraft(bool retry = false)
    {
        SaveNote.IsEnabled = !_saving && !string.IsNullOrWhiteSpace(NoteInput.Text);
        SaveNote.Content = _saving ? "Saving…" : retry ? "Retry" : "Save note";
        KeepEditing.Visibility = NoteError.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        KeyCaps.Visibility = retry ? Visibility.Collapsed : Visibility.Visible;
        if (retry) NoteError.Text = "Couldn’t save this note. Your draft is still here.";
    }

    private void KeepEditing_Click(object sender, RoutedEventArgs e)
    {
        RefreshDraft();
        NoteInput.Focus();
    }

    private async void Save_Click(object sender, RoutedEventArgs e) => await SaveAsync();

    private async Task SaveAsync()
    {
        if (_island is not { } island || _saving || island.WorkspaceDraft.IsSaving || string.IsNullOrWhiteSpace(NoteInput.Text)) return;
        var session = _session;
        _saving = true;
        RefreshDraft();
        bool retry = false, saved = false;
        try { saved = await island.SaveWorkspaceDraftAsync(); }
        catch (Exception) { retry = true; }
        finally
        {
            _saving = false;
            RefreshDraft(retry && session == _session);
        }
        if (session != _session) return;
        if (saved && island.WorkspaceDraft.Text.Length == 0) NoteSaved?.Invoke(this, EventArgs.Empty);
        else if (saved) Report("Note saved. Your new draft is still here.");
    }

    private void SyncPin()
    {
        if (_island == null) return;
        _syncingPin = true;
        try { Pins.SelectedValue = _island.WorkspacePin; }
        finally { _syncingPin = false; }
    }

    private async void Pin_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingPin || _island is not { } island || Pins.SelectedValue is not IslandGlance choice) return;
        var session = _session;
        try { await island.SetWorkspacePinAsync(choice); }
        catch (Exception)
        {
            if (session == _session) { SyncPin(); Report("Couldn’t save your pin. Try again."); }
        }
    }

    private void Tray_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = (e.AllowedEffects & DragDropEffects.Copy) != 0 && IslandWindow.SupportsWorkspaceDrop(e.Data)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Tray_Drop(object sender, DragEventArgs e)
    {
        Tray_DragOver(sender, e);
        if (_island is not { } island || e.Effects == DragDropEffects.None) return;
        var session = _session;
        try { ShowAdded(session, await island.AddWorkspaceDropAsync(e.Data)); }
        catch (Exception) { if (session == _session) Report("Couldn’t add that item. Try dropping it again."); }
    }

    private async void Paste_Click(object sender, RoutedEventArgs e) => await PasteAsync();

    private async Task PasteAsync()
    {
        if (_island is not { } island) return;
        var session = _session;
        try
        {
            var count = Clipboard.GetDataObject() is { } data ? await island.AddWorkspaceDropAsync(data, Clipboard.GetImage()) : 0;
            ShowAdded(session, count);
        }
        catch (Exception) { if (session == _session) Report("Couldn’t paste. Copy the item and try again."); }
    }

    private void ShowAdded(int session, int count)
    {
        if (_session != session) return;
        if (count > 0) TrayList.SelectedIndex = 0;
        Report(count == 0 ? "No new files, images or web links found." : count == 1 ? "Item added." : $"{count} items added.");
    }

    private async void SelectionChanged_Tray(object sender, SelectionChangedEventArgs e)
    {
        if (Copy == null) return;
        var item = TrayList.SelectedItem as TrayItem;
        Copy.IsEnabled = item != null;
        TrayPreview.Source = null;
        TraySize.Text = "";
        PreviewKind.Text = item?.Kind.ToString() ?? "Select an item";
        if (item==null)return;
        if (item.Kind==TrayItemKind.Link)
        {
            PreviewKind.Text=Uri.TryCreate(item.Value,UriKind.Absolute,out var url)?url.Host+"\n\n"+item.Value:item.Value;
            return;
        }
        PreviewKind.Text = "Loading preview…";
        var session = _session;
        var preview = await Task.Run(() => LoadPreview(item.Value));
        if (session != _session || !ReferenceEquals(item, TrayList.SelectedItem)) return;
        TraySize.Text = preview.Size;
        TrayPreview.Source = preview.Image;
        PreviewKind.Text = preview.Caption;
    }

    private static (BitmapSource? Image, string Size, string Caption) LoadPreview(string path)
    {
        string size = "";
        try
        {
            if(Directory.Exists(path))
            {
                var children=Directory.EnumerateFileSystemEntries(path).Take(8).Select(Path.GetFileName).ToArray();
                return (null,"Folder",children.Length==0?"Empty folder":string.Join("\n",children));
            }
            var file = new FileInfo(path);
            if (!file.Exists) return (null, "", "File unavailable");
            size = file.Length >= 1_048_576 ? $"{file.Length / 1048576d:0.#} MB" : $"{file.Length / 1024d:0.#} KB";
            var extension = file.Extension.ToLowerInvariant();
            if(extension is ".txt" or ".md" or ".csv" or ".json" or ".xml" or ".log" or ".cs" or ".py" or ".js" or ".html" or ".yaml" or ".yml")
            {
                using var reader=new StreamReader(path);
                char[] data=new char[720];
                int count=reader.ReadBlock(data,0,data.Length);
                return (null,size,count==0?"Empty document":new string(data,0,count));
            }
            if(extension==".pdf" && file.Length<=32*1024*1024)
                return (PdfPreview(path).GetAwaiter().GetResult(),size,"");
            if (extension is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif") || file.Length > 32 * 1024 * 1024)
                return (null, size, extension.Length is > 1 and < 12 ? extension[1..].ToUpperInvariant() : "File");

            using var stream = file.OpenRead();
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 512;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return (image, size, "");
        }
        catch (Exception) { return (null, size, "Preview unavailable"); }
    }

    private static async Task<BitmapSource> PdfPreview(string path)
    {
        var file=await global::Windows.Storage.StorageFile.GetFileFromPathAsync(path);
        var pdf=await global::Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file);
        using var page=pdf.GetPage(0);
        using var stream=new global::Windows.Storage.Streams.InMemoryRandomAccessStream();
        var size=page.Size;
        if(size.Width<=0 || size.Height<=0) throw new InvalidDataException();
        double scale=512/Math.Max(size.Width,size.Height);
        await page.RenderToStreamAsync(stream,new global::Windows.Data.Pdf.PdfPageRenderOptions
        {
            DestinationWidth=(uint)Math.Max(1,size.Width*scale),DestinationHeight=(uint)Math.Max(1,size.Height*scale)
        });
        stream.Seek(0);
        using var contents=stream.AsStreamForRead();
        var img=new BitmapImage();
        img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=contents;img.EndInit();img.Freeze();
        return img;
    }

    private void Tray_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_island == null) return;
        var keyboard = e.CursorLeft < 0;
        var row = e.OriginalSource is DependencyObject source
            ? ItemsControl.ContainerFromElement(TrayList, source) as ListBoxItem : null;
        if ((keyboard ? TrayList.SelectedItem : row?.Content) is not TrayItem item) return;
        e.Handled = true;
        _dragItem = null;
        TrayList.SelectedItem = item;
        _island.OpenTrayActions(item, keyboard);
    }

    internal void FocusTray()
    {
        if (TrayList.SelectedItem is { } item &&
            TrayList.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem row) row.Focus();
        else if (TrayList.HasItems) TrayList.Focus();
        else Paste.Focus();
    }

    internal async Task ExecuteTrayActionAsync(TrayItem item, TrayAction action)
    {
        if (_island is not { } island || _tab != WorkspaceTab.Tray) return;
        var session = _session;
        int index = TrayActions.IndexOfOriginal(island.WorkspaceTray, item);
        if (index < 0 || !TrayActions.For(item).Contains(action))
        {
            Report("This item is no longer available.");
            return;
        }

        try
        {
            switch (action)
            {
                case TrayAction.CopyPath:
                case TrayAction.CopyLink:
                    Clipboard.SetText(item.Value);
                    Report(action == TrayAction.CopyLink ? "Link copied." : "Path copied.");
                    break;
                case TrayAction.Open:
                    Process.Start(new ProcessStartInfo(item.Value) { UseShellExecute = true, Verb = "open" });
                    break;
                case TrayAction.ShowInFolder:
                    var explorer = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                    explorer.ArgumentList.Add("/select,");
                    explorer.ArgumentList.Add(item.Value);
                    Process.Start(explorer);
                    break;
                case TrayAction.Remove:
                    await island.RemoveFromTrayAsync(item);
                    if (session != _session) return;
                    TrayList.SelectedIndex = Math.Min(index, TrayList.Items.Count - 1);
                    FocusTray();
                    Report("Removed from the tray.");
                    break;
            }
        }
        catch (Exception)
        {
            if (session != _session) return;
            if (action == TrayAction.Remove) TrayList.SelectedItem = item;
            Report("Couldn’t complete that action. Try again.");
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e) => CopySelected();

    private void CopySelected()
    {
        if (TrayList.SelectedItem is not TrayItem item) return;
        try
        {
            if (WorkspaceWindow.DragData(item) is not { } data) { Report("The original item is unavailable."); return; }
            Clipboard.SetDataObject(data, copy: true);
            Report("Copied to clipboard.");
        }
        catch (Exception) { Report("Couldn’t copy this item. Try again."); }
    }

    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        _origin = e.GetPosition(TrayList);
        _dragItem = e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(TrayList, source) is ListBoxItem { Content: TrayItem item } ? item : null;
    }

    private void MoveDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem is not { } item) return;
        var delta = e.GetPosition(TrayList) - _origin;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragItem = null;
        try
        {
            if (WorkspaceWindow.DragData(item) is not { } data) { Report("The original item is unavailable."); return; }
            DragDrop.DoDragDrop(TrayList, data, DragDropEffects.Copy);
        }
        catch (Exception) { Report("Couldn’t drag the item. Try copying it instead."); }
    }

    private void PauseTransfer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WorkspaceTransfer transfer }) transfer.TogglePause();
    }

    private void CancelTransfer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WorkspaceTransfer { IsBusy: true } transfer })
            transfer.Cancellation.Cancel();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: WorkspaceTransfer { CanOpenFolder: true } transfer }) return;
        try { Process.Start(new ProcessStartInfo(transfer.Folder) { UseShellExecute = true }); }
        catch (Exception) { Report("Couldn’t open the transfer folder."); }
    }
}
