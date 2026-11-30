using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using ComboBox = System.Windows.Controls.ComboBox;
using Control = System.Windows.Controls.Control;
using TextBox = System.Windows.Controls.TextBox;

namespace DynamicIsland.Windows.Infrastructure;

internal static class TypingAccentVerification
{
    internal static async Task VerifyPanelsAsync(IslandWindow island, IslandViewModel islandVm, SettingsViewModel settingsVm,
        CommandRunner runner, Action<bool, string> check)
    {
        TypingAccent.SetIntensity(islandVm.Settings.AnimationIntensity);
        var palette = new CommandPaletteWindow(new CommandPaletteViewModel(runner, islandVm.Settings), () => true, islandVm) { Opacity = 0 };
        var workspace = new WorkspaceWindow(island) { Opacity = 0 };
        try
        {
            palette.PrepareForShow();
            palette.PresentFromIsland(new Rect(480, 30, 240, 40), new Rect(0, 0, 1280, 800), reducedMotion: false);
            await Task.Delay(450);
            var logo = (System.Windows.Controls.Image)palette.FindName("PaletteBrandLogo");
            var stillLogo = palette.FindResource("SutraIslandLogo");
            check(logo.IsVisible && ReferenceEquals(logo.Source, stillLogo), "The quick panel displays the still logo in Expressive mode");
            palette.Hide();
            palette.PrepareForShow();
            palette.PresentFromIsland(new Rect(480, 30, 240, 40), new Rect(0, 0, 1280, 800), reducedMotion: false);
            await Task.Delay(450);
            check(logo.IsVisible && ReferenceEquals(logo.Source, stillLogo), "Reopening the quick panel keeps the still logo");
            await CheckFieldAsync(palette, "QueryBox", "Command palette");
            ClickPaletteButton("OpenAiSearch");
            await Task.Delay(250);
            await CheckFieldAsync(palette, "SearchBox", "Ask AI");
            var closeAssistant = (System.Windows.Controls.Button)palette.FindName("CloseSearchAssistant");
            check(closeAssistant.IsVisible && closeAssistant.IsEnabled, "Ask AI has a close button before sending a question");
            workspace.ShowTab(WorkspaceTab.Capture);
            await CheckFieldAsync(workspace, "NoteInput", "Quick Capture", animated: false);
            await Task.Delay(250);
            check(!palette.IsActive && palette.IsVisible && ((TextBox)palette.FindName("SearchBox")).Text == "typing sample",
                "Clicking away from Ask AI keeps the panel and draft");
            palette.Activate();
            ClickPaletteButton("SubmitSearch");
            var answer = (FrameworkElement)palette.FindName("SearchAnswer");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!answer.IsVisible && DateTime.UtcNow < deadline) await Task.Delay(50);
            check(answer.IsVisible && closeAssistant.IsVisible && closeAssistant.IsEnabled,
                "Ask AI keeps a close button above the answer");
            workspace.Activate();
            check(!palette.IsActive && palette.IsVisible, "The answered panel stays open after focus moves away");
            ClickPaletteButton("CloseSearchAssistant");
            await Task.Delay(250);
            check(!palette.IsVisible, "The close button dismisses an inactive Ask AI answer");

            palette.PrepareForShow();
            palette.PresentFromIsland(new Rect(480, 30, 240, 40), new Rect(0, 0, 1280, 800), reducedMotion: false);
            await Task.Delay(450);
            ClickPaletteButton("OpenAiSearch");
            var askPrompt = (TextBox)palette.FindName("SearchBox");
            askPrompt.Focus();
            askPrompt.RaiseEvent(new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(palette), Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            await Task.Delay(250);
            check(!palette.IsVisible, "Escape still closes Ask AI");

            island.ShowActivated = true;
            island.Show();
            island.Activate();
            islandVm.Settings.CollapseDelayMilliseconds = 100;
            await islandVm.StartChatAsync(newConversation: true);
            island.ApplySettings();
            await Task.Delay(450);
            await CheckFieldAsync(island, "QPromptBox", "Expanded Ask screen");
            workspace.Activate();
            typeof(IslandWindow).GetMethod("Pill_MouseLeave", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!.Invoke(island, [island, null]);
            await Task.Delay(250);
            check(!island.IsActive && islandVm.IsExpanded && islandVm.ShowQSurface &&
                ((TextBox)island.FindName("QPromptBox")).Text == "typing sample",
                "Clicking away from the expanded Ask screen keeps it open and preserves the draft");

            await CheckSettingsAsync();
        }
        finally
        {
            TypingAccent.SetIntensity(AnimationIntensity.Normal);
            workspace.Close();
            palette.Close();
        }

        void ClickPaletteButton(string name) =>
            ((System.Windows.Controls.Button)palette.FindName(name)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));

        async Task CheckFieldAsync(Window window, string fieldName, string label, bool animated = true)
        {
            var box = (TextBox)window.FindName(fieldName);
            box.Focus();
            Keyboard.Focus(box);
            box.SelectAll();
            TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, box, "typing sample"));
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            check(box.IsKeyboardFocused && box.Text == "typing sample", $"{label} accepts native text input");
            var accent = AdornerLayer.GetAdornerLayer(box)?.GetAdorners(box)?
                .OfType<TypingAccent.AccentAdorner>().SingleOrDefault();
            if (!animated)
            {
                check(accent is null, $"{label} has no typing accent");
                return;
            }
            check(accent is not null, $"{label} detects the user edit and attaches the accent");

            // Compare pixels while holding the pulse at peak opacity so this check is independent of runner speed.
            accent!.BeginAnimation(UIElement.OpacityProperty, null);
            accent.Opacity = .85;
            var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            var bounds = box.TransformToAncestor(root).TransformBounds(new Rect(box.RenderSize));
            var withAccent = RenderField(root, bounds);
            accent.Opacity = 0;
            var withoutAccent = RenderField(root, bounds);
            check(withAccent.Zip(withoutAccent).Count(pair => Math.Abs(pair.First - pair.Second) > 16) >= 12,
                $"{label} displays the accent in the rendered field");
        }

        async Task CheckSettingsAsync()
        {
            var settings = new SettingsWindow(settingsVm, islandVm, island)
            {
                Owner = island, ShowInTaskbar = false, Opacity = 0
            };
            settings.IsVisibleChanged += (_, _) => island.SetSettingsWindowOpen(settings.IsVisible);
            try
            {
                settings.Show();
                settings.Activate();
                await CheckFieldAsync(settings, "SettingsSearchBox", "Settings search", animated: false);
                settings.OpenQSettings();
                var password = (PasswordBox)settings.FindName("QApiKeyBox");
                password.Focus();
                TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, password, "sample"));
                await settings.Dispatcher.InvokeAsync(settings.UpdateLayout, DispatcherPriority.ApplicationIdle);
                using var maskedValue = password.SecurePassword;
                check(password.IsKeyboardFocused && maskedValue.Length == 6 &&
                    AdornerLayer.GetAdornerLayer(password)?.GetAdorners(password)?.OfType<TypingAccent.AccentAdorner>().Any() != true,
                    "Assistant Settings accepts masked input without a typing accent");

                workspace.Activate();
                await Task.Delay(TimeSpan.FromSeconds(islandVm.Settings.WindowPollSeconds + 0.25));
                var handles = new Window[] { settings, island, workspace }
                    .Select(window => new System.Windows.Interop.WindowInteropHelper(window).Handle).ToArray();
                var order = new List<nint>();
                Interop.NativeMethods.EnumWindows((hwnd, _) =>
                {
                    if (handles.Contains(hwnd)) order.Add(hwnd);
                    return true;
                }, nint.Zero);
                check(workspace.IsActive && settings.IsVisible && island.IsVisible && order.SequenceEqual(handles),
                    "After clicking away, Settings stays above the Island and both stay above the active window");

                settings.Hide();
                check(island.IsVisible && !island.Topmost, "Hiding Settings restores the Island's always-on-top preference");
            }
            finally { settings.Close(); }
        }
    }

    private static byte[] RenderField(FrameworkElement root, Rect bounds)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        bounds.Intersect(new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
        var crop = new Int32Rect((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);
        var pixels = new byte[crop.Width * crop.Height * 4];
        bitmap.CopyPixels(crop, pixels, crop.Width * 4, 0);
        return pixels;
    }

    internal static async Task RunAsync()
    {
        Directory.CreateDirectory(AppDataPaths.Root);
        var report = Path.Combine(AppDataPaths.Root, "typing-accent-checks.txt");
        void Check(bool condition, string label)
        {
            File.AppendAllText(report, $"{(condition ? "PASS" : "FAIL")} {label}{Environment.NewLine}");
            if (!condition) throw new InvalidOperationException(label);
        }

        static Task Layout() => System.Windows.Application.Current.Dispatcher
            .InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
        static TypingAccent.AccentAdorner? Accent(Control field) => AdornerLayer.GetAdornerLayer(field)?
            .GetAdorners(field)?.OfType<TypingAccent.AccentAdorner>().SingleOrDefault();
        static DrawingVisual Trail(Control field) => (DrawingVisual)((ContainerVisual)VisualTreeHelper.GetChild(Accent(field)!, 0)).Children[0];
        static Matrix Position(Control field) => Trail(field).Transform.Value;
        static void Type(Control field, string input)
        {
            var text = new TextComposition(InputManager.Current, field, input);
            TextCompositionManager.StartComposition(text);
        }

        var single = new TextBox { MinHeight = 30, Padding = new Thickness(5) };
        var note = new TextBox
        {
            Width = 140, Height = 80, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalAlignment = System.Windows.HorizontalAlignment.Left
        };
        var combo = new ComboBox { IsEditable = true, MinHeight = 30, ItemsSource = new[] { "Model A", "Model B" } };
        var password = new PasswordBox { MinHeight = 30, Padding = new Thickness(8, 4, 8, 4) };
        var readOnly = new TextBox { IsReadOnly = true, Text = "Read only" };
        var search = new TextBox { MinHeight = 30, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent };
        var panel = new StackPanel { Margin = new Thickness(12), Width = 320 };
        TypingAccent.SetIsEnabled(panel, true);
        foreach (var field in new Control[] { single, note, combo, password, readOnly, search })
        {
            field.Margin = new Thickness(0, 3, 0, 3);
            panel.Children.Add(field);
        }
        var window = new Window
        {
            Content = new ScrollViewer { Content = panel },
            SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false, Opacity = 0
        };
        try
        {
            window.Show();
            window.Activate();
            await Layout();
            void Focus(Control field)
            {
                field.Focus();
                Keyboard.Focus(field);
                if (!field.IsKeyboardFocused) throw new InvalidOperationException("The native fixture could not focus its input.");
            }

            Focus(single);
            single.Text = "Preset text";
            await Layout();
            Check(Accent(single) is null, "Focused programmatic text changes do not animate");
            single.Select(7, 4);
            Type(single, "note");
            await Layout();
            Check(single.Text == "Preset note" && single.SelectionLength == 0 && single.CaretIndex == 11 &&
                Accent(single) is { IsHitTestVisible: false },
                "Native typing replaces the selection and adds a click-through caret accent");
            var firstAccent = Accent(single)!;
            var firstX = Position(single).OffsetX;
            // Hold the first pulse partway through so slow verification hosts can check the reentry deterministically.
            firstAccent.BeginAnimation(UIElement.OpacityProperty, null);
            firstAccent.Opacity = .65;
            Type(single, "s");
            await Layout();
            var visual = Trail(single);
            var moving = (TranslateTransform)visual.Transform;
            Check(moving.HasAnimatedProperties, "Adjacent characters use the shared glide");
            Check((double)moving.GetAnimationBaseValue(TranslateTransform.XProperty) > firstX, "The accent moves forward with the caret");

            single.SelectAll();
            EditingCommands.Backspace.Execute(null, single);
            await Layout();
            Check(single.Text.Length == 0 && Accent(single) is not null, "Backspace animates at an empty caret");
            // Supply dummy paste text through the command route without touching the desktop clipboard.
            CommandManager.AddPreviewExecutedHandler(single, (_, args) =>
            {
                if (args.Command != ApplicationCommands.Paste) return;
                single.SelectedText = "pasted";
                single.CaretIndex = single.Text.Length;
                args.Handled = true;
            });
            CommandManager.AddPreviewCanExecuteHandler(single, (_, args) =>
            {
                if (args.Command == ApplicationCommands.Paste) { args.CanExecute = true; args.Handled = true; }
            });
            ApplicationCommands.Paste.Execute(null, single);
            await Layout();
            Check(single.Text == "pasted" && Accent(single) is not null, "The paste command preserves its text and placement");

            Focus(note);
            Check(Accent(single) is null, "Changing keyboard focus immediately removes the previous accent");
            Type(note, "Short line");
            await Layout();
            var lineY = Position(note).OffsetY;
            Type(note, " with enough text to wrap onto another line");
            await Layout();
            Check(Position(note).OffsetY > lineY, "Wrapping moves the accent to the new line");
            EditingCommands.EnterParagraphBreak.Execute(null, note);
            await Layout();
            Check(note.Text.Contains('\n') && Accent(note) is not null, "A multiline edit follows the caret after scrolling");
            panel.LayoutTransform = new ScaleTransform(1.5, 1.5);
            Focus(search);
            Type(search, "zoom");
            await Layout();
            var accent = Accent(search);
            Check(accent is not null && Position(search).OffsetX >= 0 && Position(search).OffsetY + 2 <= search.ActualHeight,
                "The accent remains inside a transparent borderless field at 150 percent scale");

            combo.ApplyTemplate();
            var editor = (TextBox)combo.Template.FindName("PART_EditableTextBox", combo);
            Focus(editor);
            Type(editor, "Custom model");
            await Layout();
            Check(editor.Text == "Custom model" && Accent(editor) is not null, "Editable dropdowns inherit the accent inside their templates");

            Focus(password);
            password.Password = "fixture";
            await Layout();
            Check(Accent(password) is null, "Assigning a masked value programmatically does not animate");
            Type(password, "x");
            await Layout();
            var maskedPosition = Position(password);
            Type(password, "y");
            await Layout();
            Check(Position(password) == maskedPosition, "The masked field pulses at a fixed edge");

            TypingAccent.SetIntensity(AnimationIntensity.Reduced);
            Check(Accent(password) is null, "Reduced Motion clears an active pulse");
            Type(password, "z");
            await Layout();
            using var maskedValue = password.SecurePassword;
            Check(Accent(password) is null && maskedValue.Length == 10, "Reduced Motion preserves masked typing without an accent");
            TypingAccent.SetIntensity(AnimationIntensity.Normal);
            Focus(readOnly);
            Type(readOnly, "ignored");
            await Layout();
            Check(Accent(readOnly) is null && readOnly.Text == "Read only", "Read-only text does not animate");
            Focus(single);
            Type(single, " again");
            await Layout();
            Check(Accent(single) is not null, "Typing resumes when Reduced Motion is turned off");
            await Task.Delay(500);
            Check(Accent(single) is null, "The adorner is removed after fading");
        }
        finally
        {
            TypingAccent.SetIntensity(AnimationIntensity.Normal);
            window.Close();
        }
    }
}
