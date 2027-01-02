using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Views;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyWorkspaceAsync(IslandWindow island, SettingsService settings, Action<bool, string> check, string output)
    {
        var path = Path.Combine(output, "sample.txt");
        await File.WriteAllTextAsync(path, "Sutra transfer fixture");
        var files = new DataObject(DataFormats.FileDrop, new[] { path });
        var link = new DataObject(DataFormats.UnicodeText, "https://example.com/download");
        check(IslandWindow.SupportsWorkspaceDrop(files) && await island.AddWorkspaceDropAsync(files) == 1, "The tray accepts a dropped file");
        check(await island.AddWorkspaceDropAsync(files) == 0 && await island.AddWorkspaceDropAsync(link) == 1, "The tray deduplicates files and accepts web links");
        island.UpdateLayout();
        var shell = island.GlassShell;
        var root = (System.Windows.FrameworkElement)island.Content;
        var frame = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96,
            System.Windows.Media.PixelFormats.Pbgra32);
        frame.Render(root);
        var origin = shell.TranslatePoint(new System.Windows.Point(), root);
        var image = new System.Windows.Media.Imaging.CroppedBitmap(frame, new System.Windows.Int32Rect(
            (int)origin.X, (int)origin.Y, (int)shell.ActualWidth, (int)shell.ActualHeight));
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        check(pixels.Where((_, i) => i % 4 != 3).Any(channel => channel > 100),
            "The test screenshot contains visible Island content");
        image.Freeze();
        check(await island.AddWorkspaceDropAsync(new DataObject(DataFormats.Bitmap, image)) == 1 &&
            File.Exists(island.WorkspaceTray[0].Value), "The tray keeps a dropped screenshot as a PNG");
        await island.SaveWorkspaceNoteAsync("Pick up the microphone.");
        await island.SetWorkspacePinAsync(IslandGlance.Stopwatch);
        var loaded = await settings.LoadAsync();
        check(loaded.DropTrayItems.Count == 3 && loaded.CapturedNotes.Single().Text == "Pick up the microphone." &&
            loaded.PinnedGlance == IslandGlance.Stopwatch, "Tray items, notes and the compact pin survive a settings reload");
        var glance = (System.Windows.Controls.TextBlock)island.FindName("WorkspaceGlanceLabel");
        await WaitForSutraAsync(() => glance.IsVisible && glance.Text.StartsWith("Stopwatch", StringComparison.Ordinal));
        check(glance.IsVisible && glance.Text.StartsWith("Stopwatch", StringComparison.Ordinal), "The pinned stopwatch appears on the compact island");

        island.ShowWorkspace(WorkspaceTab.Capture);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var panel = island.OwnedWindows.OfType<WorkspaceWindow>().Single();
        var tabs = (System.Windows.Controls.TabControl)panel.FindName("Tabs");
        check(panel.IsVisible && tabs.SelectedIndex == (int)WorkspaceTab.Capture &&
            ((System.Windows.Controls.ListBox)panel.FindName("NotesList")).Items.Count == 1, "Quick Capture opens with saved notes");
        island.ShowWorkspace(WorkspaceTab.Pinned);
        check(tabs.SelectedIndex == (int)WorkspaceTab.Pinned && (IslandGlance)((System.Windows.Controls.ComboBox)panel.FindName("PinChoice")).SelectedValue == IslandGlance.Stopwatch,
            "The Pinned tab reflects the saved compact choice");
        island.ShowWorkspace(WorkspaceTab.Transfers);
        var copiedPath = Path.Combine(output, "sample-copy.txt");
        var copy = island.StartWorkspaceCopyAsync(path, copiedPath);
        check(island.WorkspaceTransfers[0].IsBusy, "A running copy exposes progress");
        panel.Close();
        await copy;
        check(island.WorkspaceTransfers[0].CanOpenFolder && File.ReadAllText(copiedPath) == File.ReadAllText(path),
            "A copy completes after the panel closes and offers its destination folder");

        // The verification host uses reduced motion. Exercise the same selection,
        // focus and persistence paths as the animated menu, without frame delays.
        var integrated = island.WorkspacePanel;
        async Task OpenTool(WorkspaceTab tab)
        {
            check(island.OpenWorkspaceMenu(keyboard: true) && island.WorkspaceBubbles.IsVisible,
                $"The Island opens its four workspace actions for {tab}");
            if(tab==WorkspaceTab.Tray) await CaptureSutraAsync(island,output,"workspace-menu");
            island.SelectWorkspaceTool(tab);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (tab == WorkspaceTab.Tray)
            {
                await WaitForSutraAsync(() => integrated.TrayPreview.Source != null);
                check(integrated.TrayPreview.IsVisible && integrated.TrayPreview.Source.Width > 1,
                    "The dropped Island screenshot renders inside the tray");
            }
            await CaptureSutraAsync(island,output,"workspace-"+tab);
            check(island.WorkspaceMenuOpen && integrated.IsVisible && !island.WorkspaceBubbles.IsVisible,
                $"The {tab} panel replaces the bubbles inside the Island");
        }
        await OpenTool(WorkspaceTab.Tray);
        check(integrated.TrayList.IsVisible && integrated.TrayList.Items.Count == 3, "The embedded tray shares the saved workspace");
        var file = island.WorkspaceTray.Single(i => i.Value == path);
        integrated.TrayList.SelectedItem = file;
        await WaitForSutraAsync(()=>integrated.PreviewKind.Text.Contains("Sutra transfer"));
        await CaptureSutraAsync(island,output,"tray-text");
        check(island.OpenTrayActions(file, keyboard: true) && island.WorkspaceBubbles.IsVisible &&
              island.WorkspacePanelHost.IsVisible && island.WorkspaceBubbles.Columns == 4 &&
              Equals(island.WorkspaceTransfersBubble.Content, "Copy path"),
              "A file has four actions under the open tray");
        await CaptureSutraAsync(island,output,"file-menu");
        island.WorkspaceCaptureBubble.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        await settings.FlushAsync();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        check(integrated.IsVisible && !island.WorkspaceBubbles.IsVisible && File.Exists(path) &&
              !island.WorkspaceTray.Contains(file) && !(await settings.LoadAsync()).DropTrayItems.Contains(file),
              "Remove returns to the tray and drops only its saved reference");
        var web = island.WorkspaceTray.Single(i => i.Kind == TrayItemKind.Link);
        integrated.TrayList.SelectedItem = web;
        check(island.OpenTrayActions(web, keyboard: true) && island.WorkspaceBubbles.Columns == 3 &&
              Equals(island.WorkspaceTransfersBubble.Content, "Copy link") && !island.WorkspaceCaptureBubble.IsVisible,
              "Links have no folder or file path action");
        island.CloseWorkspaceMenu();
        check(island.OpenWorkspaceMenu(keyboard: true) && island.WorkspaceBubbles.Columns == 4 &&
              Equals(island.WorkspaceTransfersBubble.Content, "Transfers") && island.WorkspaceCaptureBubble.IsVisible,
              "Reopening the Island restores all four workspace actions");
        island.CloseWorkspaceMenu();
        await OpenTool(WorkspaceTab.Transfers);
        check(integrated.TransferList.IsVisible && integrated.TransferList.Items.Count == 1, "The embedded transfer list shares the completed copy");
        island.CloseWorkspaceMenu();
        await OpenTool(WorkspaceTab.Pinned);
        check(integrated.Pins.IsVisible && integrated.Pins.SelectedValue is IslandGlance.Stopwatch, "The embedded picker preserves the current pin");
        island.CloseWorkspaceMenu();

        const string draft = "Keep this draft when the editor is dismissed.";
        await OpenTool(WorkspaceTab.Capture);
        integrated.NoteInput.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, draft);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        island.CloseWorkspaceMenu();
        await OpenTool(WorkspaceTab.Capture);
        check(integrated.NoteInput.Text == draft && integrated.SaveNote.IsEnabled, "Returning to Quick Capture keeps the unsaved draft");
        // Flushing the settings queue does not wait for the UI thread to acknowledge the note.
        var acknowledged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnSaved(object? sender, EventArgs e) => acknowledged.TrySetResult();
        integrated.NoteSaved += OnSaved;
        try
        {
            integrated.SaveNote.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await acknowledged.Task.WaitAsync(TimeSpan.FromSeconds(8));
        }
        finally { integrated.NoteSaved -= OnSaved; }
        check(island.WorkspaceSaved.IsVisible, "The workspace displays the save confirmation");
        check(island.WorkspaceDraft.Text.Length == 0, "Quick Capture clears the submitted draft");
        check((await settings.LoadAsync()).CapturedNotes.Count(n => n.Text == draft) == 1,
              "Quick Capture persists exactly one copy of the note");
        await Task.Delay(1400);
        check(!island.WorkspaceMenuOpen && glance.IsVisible, "After saving, the previous pin returns");
    }
}
