using System.Windows;
using System.Windows.Media;
using DynamicIsland.Windows.Infrastructure;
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
    bool EmojiOpen { get; set; }
    int _emojiGeneration;
    Size? OverlaySize => _flowSize ?? (EmojiOpen ? new Size(574, 342) : null);

    internal async void ToggleEmoji()
    {
        if (_insertingEmoji || _flowOverlayActive || _timerPanelOpen || WorkspaceMenuOpen && !CaptureOpen || CompactAudio.IsVisible) return;
        if (EmojiOpen) { HideEmoji(); return; }
        _emojiInput ??= new FlowTextInjector(_log,Dispatcher);
        _emojiTarget = Infrastructure.AppDataPaths.IsPreview ? null : _emojiInput.CaptureTarget();
        if (CaptureOpen) _emojiTarget = null;
        else if (_emojiTarget?.AtPress.Window == new WindowInteropHelper(this).Handle) _emojiTarget=_beforeIsland;
        _beforeIsland=null;
        var board=EnsureEmojiBoard();
        board.Open();
        _collapseTimer.Stop(); _idleTimer.Stop(); SetDimmed(false);
        SetEmojiVisible(true);
        int generation=_emojiGeneration;
        if (_emojiTarget?.ElementAtPress is { } id) await Task.WhenAny(id,Task.Delay(80));
        if(!EmojiOpen || generation!=_emojiGeneration)return;
        if (!Infrastructure.AppDataPaths.IsPreview) Activate();
        board.Query.Focus();
    }

    void HideEmoji()
    {
        SetEmojiVisible(false);
        if (CaptureOpen && IsActive && !_flowOverlayActive) WorkspacePanel.NoteInput.Focus();
    }

    readonly TranslateTransform _emojiOffset = new();
    bool _emojiRetarget;
    bool EmojiOnCanvas => EmojiHost.Visibility == Visibility.Visible;

    EmojiBoard EnsureEmojiBoard()
    {
        if (_emoji != null) return _emoji;
        EmojiHost.Child = _emoji = new EmojiBoard();
        EmojiHost.RenderTransform = _emojiOffset;
        EmojiHost.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        EmojiHost.VerticalAlignment = VerticalAlignment.Top;
        _emoji.Chosen += InsertEmoji;
        Deactivated += (_,_)=> { if (EmojiOpen && !_insertingEmoji) HideEmoji(); };
        return _emoji;
    }

    void PrepareEmojiBoard()
    {
        if (!IsLoaded || _emoji != null || _expandAnimating) return;
        var board=EnsureEmojiBoard();
        board.Open();
        var size=new Size(508,464);
        board.Measure(size);
        board.Arrange(new Rect(size));
        board.UpdateLayout();
    }

    bool _emojiRestoreExpanded;
    void SetEmojiVisible(bool show)
    {
        if(EmojiOpen==show)return;
        if(show) _emojiRestoreExpanded=_viewModel.IsExpanded;
        EmojiOpen=show;
        ++_emojiGeneration;
        if(!EmojiOnCanvas)
        {
            EmojiHost.Opacity=0;
            _emojiOffset.Y=-10;
        }
        EmojiHost.Visibility=Visibility.Visible;
        EmojiHost.IsHitTestVisible=show;
        _emojiRetarget=true;
        try
        {
            var expanded=show || _emojiRestoreExpanded;
            if(_viewModel.IsExpanded!=expanded)_viewModel.IsExpanded=expanded;
            else ApplyLayout(true);
        }
        finally { _emojiRetarget=false; }
    }

    // The aperture and the content share the same render callback. Sample the
    // current values on reversal instead of starting a second fade clock.
    void RenderEmojiTransition(double progress, double fromOpacity, double fromY)
    {
        double fade = EmojiOpen ? IslandMotion.Smooth((progress-.14)/.68)
                               : IslandMotion.Smooth(progress/.54);
        EmojiHost.Opacity = fromOpacity + ((EmojiOpen ? 1 : 0)-fromOpacity)*fade;
        _emojiOffset.Y = fromY + ((EmojiOpen ? 0 : -8)-fromY)*IslandMotion.Reveal(progress);
    }

    void SettleEmoji()
    {
        EmojiHost.Opacity=EmojiOpen?1:0;
        _emojiOffset.Y=0;
        if(!EmojiOpen)EmojiHost.Visibility=Visibility.Collapsed;
    }

    async void InsertEmoji(string? glyph,bool keep)
    {
        if (_insertingEmoji || _emojiInput==null || _emoji==null) return;
        _insertingEmoji=true;
        _emoji.ActionHint.Text="Enter   Insert";
        var target=_emojiTarget;
        try
        {
            if (CaptureOpen)
            {
                var note = WorkspacePanel.NoteInput;
                if (glyph != null)
                {
                    if (note.Text.Length - note.SelectionLength + glyph.Length > note.MaxLength)
                    {
                        keep = true;
                        _emoji.ActionHint.Text = "Note is full";
                        return;
                    }
                    var caret = note.SelectionStart + glyph.Length;
                    note.SelectedText = glyph;
                    note.Select(caret, 0);
                }
                if (!keep) HideEmoji();
                return;
            }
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
                SetEmojiVisible(true);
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
