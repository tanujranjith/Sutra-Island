using System.Diagnostics;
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

    private void SelectionChanged_Tray(object sender, SelectionChangedEventArgs e)
    {
        if (Copy != null) Copy.IsEnabled = TrayList.SelectedItem is TrayItem;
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
