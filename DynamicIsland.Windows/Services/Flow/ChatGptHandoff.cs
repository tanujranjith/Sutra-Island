using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using DynamicIsland.Windows.Infrastructure.CommandPalette;

namespace DynamicIsland.Windows.Services.Flow;

internal sealed class ChatGptHandoff(FlowTextInjector injector, Action<string> notice)
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    private bool _busy;

    public async Task OpenAsync(string question, string? selection, bool send, CancellationToken token)
    {
        if (_busy) { notice("ChatGPT is already opening"); return; }
        token.ThrowIfCancellationRequested();
        _busy = true;
        var prompt = AskGpt.Prompt(question, selection);
        var destination = new Uri($"https://chatgpt.com/#sutra-{Guid.NewGuid():N}");
        var opened = false;
        var inserted = false;
        try
        {
            notice("Opening ChatGPT…");
            await GoogleSearch.LaunchAsync(destination).WaitAsync(TimeSpan.FromSeconds(6), token);
            opened = true;
            if (prompt.Length == 0) return;
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(220, token);
                var window = GetForegroundWindow();
                var field = await Task.Run(() => FindComposer(window, destination), token)
                    .WaitAsync(TimeSpan.FromSeconds(2), token);
                if (field == null) continue;
                if (window != GetForegroundWindow()) break;
                if (!await Task.Run(() => SetDraft(window, destination, field, prompt, token), token))
                {
                    if (await Task.Run(() => FindComposer(window, destination), token) != field) break;
                    var target = injector.CaptureTarget();
                    if (target == null || target.AtPress.Window != window) break;
                    injector.PinTarget(target);
                    if (target.ElementAtPress == null || await target.ElementAtPress.WaitAsync(TimeSpan.FromSeconds(1), token) != field) break;
                    var result = await injector.PasteAsync(prompt, target, token);
                    if (result.Outcome != FlowPasteOutcome.Pasted) break;
                }
                inserted = true;
                await Task.Delay(300, token);
                if (!await Task.Run(() => VerifyDraft(window, destination, field, prompt), token)
                    .WaitAsync(TimeSpan.FromSeconds(2), token))
                {
                    inserted = false;
                    break;
                }
                if (send && !token.IsCancellationRequested)
                {
                    var submitted = await Task.Run(() => Submit(window, destination, field, prompt, token), token);
                    if (submitted) { notice("Sent to ChatGPT"); return; }
                }
                notice("Draft in ChatGPT · Review and send");
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception) { /* Fail closed. Never log a prompt or an accessibility tree. */ }
        finally { _busy = false; }
        if (token.IsCancellationRequested) return;
        if (inserted) { notice("Check your draft in ChatGPT"); return; }
        if (prompt.Length == 0) { notice("Couldn’t open ChatGPT"); return; }
        notice(!injector.CopyForUser(prompt) ? "Couldn’t copy · Try Ask GPT again" :
            opened ? "Prompt copied · Paste in ChatGPT" : "Browser unavailable · Prompt copied");
    }

    // Match the focused edit in the newly opened document, never a title or an
    // address inferred from page text. No focus stealing, tab switching or blind Enter.
    private static AutomationElement? EmptyComposer(nint window, Uri destination)
    {
        try
        {
            var field = AutomationElement.FocusedElement;
            if (field == null || field.Current.ControlType != ControlType.Edit ||
                !AskGpt.IsComposer(field.Current.AutomationId, field.Current.Name, field.Current.ClassName) ||
                field.Current.IsPassword || !field.Current.HasKeyboardFocus || field.Current.IsOffscreen || !field.Current.IsEnabled ||
                Read(field) is not { } text || !string.IsNullOrWhiteSpace(text) ||
                Document(field, window, destination) == null) return null;
            return field;
        }
        catch (Exception) { return null; }
    }

    private static string? FindComposer(nint window, Uri destination) =>
        EmptyComposer(window, destination) is { } field ? string.Join(".", field.GetRuntimeId()) : null;

    private static bool SetDraft(nint window, Uri destination, string id, string prompt, CancellationToken token)
    {
        var field = EmptyComposer(window, destination);
        if (field == null || string.Join(".", field.GetRuntimeId()) != id ||
            !field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) ||
            pattern is not ValuePattern value || value.Current.IsReadOnly ||
            !string.IsNullOrWhiteSpace(value.Current.Value) || !field.Current.HasKeyboardFocus ||
            window != GetForegroundWindow()) return false;
        token.ThrowIfCancellationRequested();
        try { value.SetValue(prompt); return true; }
        catch (InvalidOperationException) { return false; }
    }

    private static AutomationElement? Document(AutomationElement field, nint window, Uri destination)
    {
        if (window == 0 || window != GetForegroundWindow()) return null;
        var root = AutomationElement.FromHandle(window);
        using var process = Process.GetProcessById(root.Current.ProcessId);
        if (process.ProcessName.ToLowerInvariant() is not ("chrome" or "msedge" or "brave" or "firefox" or "vivaldi")) return null;
        var walker = TreeWalker.RawViewWalker;
        AutomationElement? document = null;
        for (var node = field; node != null; node = walker.GetParent(node))
        {
            if (Automation.Compare(node, root)) return document;
            if (node.Current.ControlType != ControlType.Document) continue;
            if (document != null || !node.TryGetCurrentPattern(ValuePattern.Pattern, out var value)
                || !AskGpt.IsDestination(((ValuePattern)value).Current.Value, destination)) return null;
            document = node;
        }
        return null;
    }

    private static string? Read(AutomationElement field)
    {
        if (field.TryGetCurrentPattern(TextPattern.Pattern, out var text))
            return ((TextPattern)text).DocumentRange.GetText(32001);
        return field.TryGetCurrentPattern(ValuePattern.Pattern, out var value) ? ((ValuePattern)value).Current.Value : null;
    }

    private static bool VerifyDraft(nint window, Uri destination, string id, string prompt)
    {
        var field = AutomationElement.FocusedElement;
        return field != null && field.Current.HasKeyboardFocus && string.Join(".",field.GetRuntimeId()) == id &&
            Document(field,window,destination) != null && AskGpt.MatchesDraft(Read(field),prompt);
    }

    private static bool Submit(nint window, Uri destination, string id, string prompt, CancellationToken token)
    {
        var field = AutomationElement.FocusedElement;
        if (field == null || string.Join(".",field.GetRuntimeId()) != id ||
            Document(field,window,destination) is not { } doc) return false;
        var button = doc.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition(new PropertyCondition(AutomationElement.NameProperty, "Send"),
                new PropertyCondition(AutomationElement.NameProperty, "Send prompt"),
                new PropertyCondition(AutomationElement.NameProperty, "Send message"))));
        if (button == null || button.Current.IsOffscreen || !button.Current.IsEnabled ||
            !AskGpt.IsSendButton(button.Current.AutomationId, button.Current.Name, button.Current.ClassName) ||
            !button.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke) ||
            !VerifyDraft(window, destination, id, prompt) ||
            window != GetForegroundWindow() || token.IsCancellationRequested) return false;
        ((InvokePattern)invoke).Invoke();
        return true;
    }
}
