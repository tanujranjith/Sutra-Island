using System.Runtime.InteropServices;

namespace DynamicIsland.Windows.Services.Flow;

public sealed partial class FlowController
{
    internal sealed record Proposal(string Text, string Mode, string? Original)
    {
        public string Confirmation => Mode switch { "Edit selection" => "Send", "Island action" => "Run", _ => "Apply" };
    }

    internal event Action? PresentationChanged;
    internal long Elapsed { get; private set; }
    internal int HandsFreeCount { get; private set; }
    internal string PartialText { get; private set; } = "";
    internal bool Paused => _recorder.Paused;
    internal string Mode => _mode == "Writing" && _selection is { IsCompletedSuccessfully: true } result
        ? result.Result switch { null => "Writing", "" => "Write", _ => "Edit" } : _mode;
    internal Proposal? Review { get; private set; }
    private TaskCompletionSource<string>? _decision;

    internal void PauseOrResume()
    {
        if (!_pipeline.IsRecording) return;
        _recorder.Paused = !_recorder.Paused;
        _lastSound = Environment.TickCount64;
        UpdateBar();
    }

    internal void FinishRecording() => _hook.Queue(EndTake);
    internal void CancelRecording() => _hook.Queue(CancelTake);
    internal void ResolveReview(string action) => _decision?.TrySetResult(action);

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    internal async Task<string> ReviewAsync(string text, string mode, CancellationToken token, string? original = null)
    {
        _ui.VerifyAccess();
        token.ThrowIfCancellationRequested();
        var proposal = new Proposal(text, mode, original);
        var decision = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _decision = decision;
        Review = proposal;
        using var registration = token.Register(() => decision.TrySetResult("Cancel"));
        try
        {
            PresentationChanged?.Invoke();
            _hook.AcceptReview = () => decision.TrySetResult(proposal.Confirmation);
            var result = await decision.Task;
            // Never type into the destination while a physical confirm chord is down.
            if (result is "Apply" or "Original")
            {
                for (var i = 0; i < 100 && (GetAsyncKeyState(0x11) < 0 || GetAsyncKeyState(0x0D) < 0); i++)
                    await Task.Delay(20, token);
                if (GetAsyncKeyState(0x11) < 0 || GetAsyncKeyState(0x0D) < 0) return "Cancel";
            }
            return result;
        }
        finally
        {
            _hook.AcceptReview = null;
            Review = null;
            _decision = null;
            PresentationChanged?.Invoke();
        }
    }
}
