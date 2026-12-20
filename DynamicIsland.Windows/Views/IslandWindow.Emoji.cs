using System.Windows;
using Size = System.Windows.Size;
using System.Windows.Interop;
using DynamicIsland.Windows.Interop;
using DynamicIsland.Windows.Services.Flow;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    EmojiBoard? _emoji;
    FlowTarget? _emojiTarget, _beforeIsland;
    void RememberEmojiField()
    {
        if(Infrastructure.AppDataPaths.IsPreview || IsActive || !IsLoaded) return;
        _emojiInput ??= new FlowTextInjector(_log,Dispatcher);
        _beforeIsland=_emojiInput.CaptureTarget();
    }
    FlowTextInjector? _emojiInput;
    bool _insertingEmoji;
    bool EmojiOpen => EmojiHost.Visibility == Visibility.Visible;
    Size? OverlaySize => _flowSize ?? (EmojiOpen ? new Size(510, 466) : null);

    internal async void ToggleEmoji()
    {
        if (_insertingEmoji || _flowOverlayActive || _timerPanelOpen) return;
        if (EmojiOpen) { HideEmoji(); return; }
        _emojiInput ??= new FlowTextInjector(_log,Dispatcher);
        _emojiTarget = Infrastructure.AppDataPaths.IsPreview ? null : _emojiInput.CaptureTarget();
        if (_emojiTarget?.AtPress.Window == new WindowInteropHelper(this).Handle) _emojiTarget=_beforeIsland;
        _beforeIsland=null;
        if (_emoji==null)
        {
            EmojiHost.Child = _emoji = new EmojiBoard();
            _emoji.Chosen += InsertEmoji;
            Deactivated += (_,_)=> { if (EmojiOpen && !_insertingEmoji) HideEmoji(); };
        }
        _collapseTimer.Stop(); _idleTimer.Stop(); SetDimmed(false);
        EmojiHost.Visibility=Visibility.Visible;
        _viewModel.IsExpanded=true;
        ApplyLayout(true);
        if (_emojiTarget?.ElementAtPress is { } id) await Task.WhenAny(id,Task.Delay(80));
        if(!EmojiOpen)return;
        if (!Infrastructure.AppDataPaths.IsPreview) Activate();
        _emoji.Open();
    }

    void HideEmoji()
    {
        EmojiHost.Visibility=Visibility.Collapsed;
        _viewModel.IsExpanded=false;
        ApplyLayout(true);
    }

    async void InsertEmoji(string? glyph,bool keep)
    {
        if (_insertingEmoji || _emojiInput==null || _emoji==null) return;
        _insertingEmoji=true;
        _emoji.ActionHint.Text="Enter   Insert";
        var target=_emojiTarget;
        try
        {
            if(!keep)HideEmoji();
            if (target!=null && NativeMethods.SetForegroundWindow(target.AtPress.Window))
            {
                await Task.Delay(45);
                if(glyph==null)return;
                _emojiInput.PinTarget(target);
                if(await _emojiInput.StillFocusedAsync(target) && _emojiInput.TypeText(glyph).Outcome==FlowPasteOutcome.Pasted)
                {
                    if(keep)
                    {
                        await Task.Delay(55);
                        var next=_emojiInput.CaptureTarget();
                        _emojiTarget=next?.AtPress.Window==target.AtPress.Window && next.ElementAtPress!=null &&
                            await Task.WhenAny(next.ElementAtPress,Task.Delay(200))==next.ElementAtPress &&
                            next.ElementAtPress.Result==target.ElementAtPress?.Result ? next : null;
                    }
                    return;
                }
            }
            if(glyph!=null)
            {
                keep=true;
                EmojiHost.Visibility=Visibility.Visible; _viewModel.IsExpanded=true; ApplyLayout(true);
                _emoji.ActionHint.Text=_emojiInput.CopyForUser(glyph)?"Copied · Ctrl+V":"Clipboard busy";
            }
        }
        finally
        {
            if(keep && EmojiOpen){Activate(); _emoji.Query.Focus();}
            _insertingEmoji=false;
        }
    }
}