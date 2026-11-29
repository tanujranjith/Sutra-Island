using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ComboBox = System.Windows.Controls.ComboBox;
using Control = System.Windows.Controls.Control;
using TextBox = System.Windows.Controls.TextBox;

namespace DynamicIsland.Windows.Infrastructure;

internal static class TypingAccentVerification
{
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

            TypingAccent.SetReducedMotion(true);
            Check(Accent(password) is null, "Reduced Motion clears an active pulse");
            Type(password, "z");
            await Layout();
            using var maskedValue = password.SecurePassword;
            Check(Accent(password) is null && maskedValue.Length == 10, "Reduced Motion preserves masked typing without an accent");
            TypingAccent.SetReducedMotion(false);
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
            TypingAccent.SetReducedMotion(false);
            window.Close();
        }
    }
}
