using System.Windows;
using System.Windows.Input;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using TextBox = System.Windows.Controls.TextBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyComposerKeysAsync(IslandViewModel vm, IslandWindow window, Action<bool,string> check)
    {
        await vm.StartChatAsync(newConversation: true);
        window.ApplySettings(); window.UpdateLayout();
        var box = (TextBox)window.FindName("QPromptBox");
        KeyEventArgs Enter() => new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        box.Text = "Keyboard submission fixture";
        var send = Enter(); box.RaiseEvent(send);
        check(send.Handled && box.Text.Length == 0, "Enter submits through the preview route before the multiline editor can insert a newline");
        box.Text = "Draft kept while responding";
        var busy = Enter(); box.RaiseEvent(busy);
        check(busy.Handled && box.Text == "Draft kept while responding", "Enter while responding preserves the draft and does not insert a newline or send twice");
        await WaitForSutraAsync(() => !vm.QCanStop);
        check(vm.QPromptText == "Keyboard submission fixture", "Keyboard submission reaches the assistant with the complete prompt");
        check(!IslandWindow.IsAssistantSubmitKey(Key.Enter, ModifierKeys.Shift)
            && !IslandWindow.IsAssistantSubmitKey(Key.Enter, ModifierKeys.Control | ModifierKeys.Shift), "Shift+Enter selects newline behavior even when another modifier is held");
        box.Text = "first replace last"; box.Select(6,7);
        await window.HandleAssistantEnterAsync(ModifierKeys.Shift);
        check(box.Text == "first " + Environment.NewLine + " last" && box.CaretIndex == 6 + Environment.NewLine.Length && box.SelectionLength == 0,
            "Shift+Enter inserts one real newline at the selection and leaves the caret after it");
        var draft = box.Text;
        await window.HandleAssistantEnterAsync(ModifierKeys.None, isRepeat:true);
        check(box.Text == draft, "Held Enter repeats cannot resubmit a draft");
        var edit = (System.Windows.Controls.Button)window.FindName("QEditButton");
        var retry = (System.Windows.Controls.Button)window.FindName("QRetryButton");
        check(vm.HasAssistantDraft && !edit.IsEnabled, "Edit protects an existing draft from replacement");
        retry.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        check(box.Text == draft, "Retry keeps the follow-up draft");
        await WaitForSutraAsync(() => !vm.QCanStop && retry.IsEnabled);
        var previousAutoClose = vm.Settings.QAutoCloseAfterResponse;
        var previousDelay = vm.Settings.QAutoCloseDelaySeconds;
        vm.Settings.QAutoCloseAfterResponse = true;
        vm.Settings.QAutoCloseDelaySeconds = 1;
        vm.ApplySettings();
        await Task.Delay(1200);
        check(vm.IsQActive && box.Text == draft, "Auto-close leaves an active draft alone");
        var transcript = (System.Windows.Controls.ScrollViewer)window.FindName("QTranscriptScroll");
        var actions = (FrameworkElement)window.FindName("QReplyActions");
        var mic = (FrameworkElement)window.FindName("QVoiceModeButton");
        var provider = (FrameworkElement)window.FindName("QProviderSelector");
        check(Math.Abs(mic.TranslatePoint(new System.Windows.Point(), window).Y -
            provider.TranslatePoint(new System.Windows.Point(), window).Y) < 2, "Composer voice control fits on the selector row");
        check(transcript.ViewportHeight >= 144 && actions.ActualHeight >= 29, "Small screens leave room for the answer and the response actions");
        await CaptureSutraAsync(window, Path.Combine(AppDataPaths.Root, "captures"), "assistant-draft");
        var conversation = (FrameworkElement)window.FindName("QConversationColumn");
        conversation.MinHeight = 900;
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        transcript.ScrollToTop();
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        box.Clear();
        var autoClose = (System.Windows.Threading.DispatcherTimer)typeof(IslandViewModel)
            .GetField("_qAutoCloseTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(vm)!;
        var jump = (System.Windows.Controls.Button)window.FindName("QJumpToLatestButton");
        check(!vm.FollowLatestAnswer && jump.IsVisible && !autoClose.IsEnabled,
            "Reading earlier text pauses auto-close even without a draft");
        jump.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        check(vm.FollowLatestAnswer && autoClose.IsEnabled, "Jumping to the latest reply resumes auto-close");
        conversation.ClearValue(FrameworkElement.MinHeightProperty);
        vm.Settings.QAutoCloseAfterResponse = previousAutoClose;
        vm.Settings.QAutoCloseDelaySeconds = previousDelay;
        vm.ApplySettings();
        check(!vm.HasAssistantDraft && edit.IsEnabled, "Clearing the draft enables question recall");
        var up = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, Key.Up) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        box.RaiseEvent(up);
        check(up.Handled && box.Text == "Keyboard submission fixture" && box.CaretIndex == box.Text.Length, "Up recalls the last question without sending it");
        vm.Settings.QDisclosureAccepted = false;
        vm.ApplySettings();
        await window.HandleAssistantEnterAsync(ModifierKeys.None);
        check(box.Text == "Keyboard submission fixture", "A question entered before consent stays in the composer");
        vm.Settings.QDisclosureAccepted = true;
        box.Clear(); vm.ClearQ(); window.ApplySettings();
    }
}
