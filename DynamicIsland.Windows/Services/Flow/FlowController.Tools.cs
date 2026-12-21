using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Services.Flow;

public sealed partial class FlowController
{
    private sealed class FlowShortcuts : IDisposable
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hwnd,int id);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        readonly HwndSource source=new(new HwndSourceParameters("Sutra Flow shortcuts"){ParentWindow=new IntPtr(-3),WindowStyle=0});
        readonly DispatcherTimer release=new(){Interval=TimeSpan.FromMilliseconds(25)};
        readonly FlowController owner;
        int held;
        public string Warning="";
        public FlowShortcuts(FlowController controller)
        {
            owner=controller;
            source.AddHook(Message);
            release.Tick+=(_,_)=>{
                if(GetAsyncKeyState(held)<0) return;
                release.Stop();
                owner._hook.Queue(owner.HoldEnd);
            };
        }
        public void Clear(){ for(int i=1;i<=5;i++) UnregisterHotKey(source.Handle,i); }
        public void Configure(AppSettings s)
        {
            Clear();
            Warning="";
            if(!s.FlowEnabled) return;
            int id=0;
            foreach(var chord in new[]{s.FlowAlternateToggleKey,s.FlowAlternateEditKey,s.FlowAlternateWriteKey,s.FlowHoldKey,s.FlowActionKey})
            {
                id++;
                if(string.IsNullOrWhiteSpace(chord)) continue;
                if(!HotkeyParser.TryParse(chord,out var mod,out var key,out _,out _) ||
                    !RegisterHotKey(source.Handle,id,mod|0x4000,key)) Warning+="Unavailable shortcut: "+chord+"  ";
            }
        }
        nint Message(nint hwnd,int msg,nint w,nint l,ref bool handled)
        {
            if(msg!=0x312) return 0;
            handled=true;
            var target=owner._injector.CaptureTarget();
            if(w==4){
                held=(int)((long)l>>16)&65535;
                release.Start();
                owner._hook.Queue(()=>owner.HoldStart(target));
            } else owner._hook.Queue(()=>{
                if(owner._pipeline.IsRecording) owner.EndTake();
                else owner.BeginTake(target,w==5?"Action":w==2?"Edit":w==3?"Write":"Hands-free");
            });
            return 0;
        }
        public void Dispose(){release.Stop();Clear();source.Dispose();}
    }

    readonly FlowShortcuts _keys;
    public void SuspendShortcuts(bool suspend)
    {
        if(suspend) { _keys.Clear(); _hook.Configure(false); }
        else ApplySettings();
    }
    public string ShortcutWarning=>_keys.Warning;
    readonly DispatcherTimer _tick=new(){Interval=TimeSpan.FromMilliseconds(100)};
    readonly DispatcherTimer _expiry=new(){Interval=TimeSpan.FromSeconds(5)};
    private bool _writingHold;
    CancellationTokenSource? _partial;
    long _started,_released,_lastSound,_speechStart,_speechMs,_cleanMs,_pasteMs,_totalMs,_micMs;
    volatile string _mode="Hold";
    string _profile="General",_result="Ready";
    bool _safeField;
    FlowTarget? _destination;
    Task<string?>? _selection;
    public string Diagnostics=>$"{_result}   ·   {_profile}\nMicrophone {_micMs} ms    Model load {Engine.LoadMs} ms    {_signal}\nTranscription {_speechMs} ms    Cleanup / review {_cleanMs} ms    Paste {_pasteMs} ms\nRelease to paste {_totalMs} ms";
    public sealed record Entry(DateTime When,string App,string Text)
    {
        public override string ToString()=>$"{When.ToLocalTime():t}   {App}   {Text}";
    }
    public ObservableCollection<Entry> History {get;}=new();
    void Purge()
    {
        var cutoff=DateTime.UtcNow.AddMinutes(-Math.Clamp(_settings.FlowRetention,1,1440));
        foreach(var item in History.Where(x=>x.When<=cutoff || FlowWriting.Excluded(_settings,x.App)).ToArray()) History.Remove(item);
        if(History.Count==0) _expiry.Stop();
    }
    void Remember(string text,string app)
    {
        if(!_settings.FlowHistory || FlowWriting.Excluded(_settings,app)) return;
        History.Insert(0,new(DateTime.UtcNow,app,text));
        while(History.Count>100) History.RemoveAt(100);
        _expiry.Start();
    }
    public bool CopyEntry(Entry entry)=>History.Contains(entry) && _injector.CopyForUser(entry.Text);
    public async Task<bool> Reinsert(Entry entry)
    {
        await Task.Delay(3000);
        if(!History.Contains(entry) || _pipeline.IsBusy) return false;
        var target=_injector.CaptureTarget();
        if(target==null || await FlowTextInjector.ReadSelectionAsync(target,true)==null) return false;
        GetWindowThreadProcessId(target.AtPress.Window,out var pid);
        using var process=System.Diagnostics.Process.GetProcessById((int)pid);
        _injector.PinTarget(target);
        var text=FlowWriting.Terminal(process.ProcessName)?FlowTyping.Typable(entry.Text):entry.Text;
        return (await _injector.PasteAsync(text,target,CancellationToken.None)).Outcome==FlowPasteOutcome.Pasted;
    }
    async Task PrepareModelAsync()
    {
        try{
            if(!AppDataPaths.IsPreview && _settings.FlowEnabled && !Economy && _settings.FlowWarm && Engine.IsModelInstalled && !_pipeline.IsBusy)
                await Task.Run(()=>Engine.WarmUpAsync(CancellationToken.None));
        } catch(Exception){_log.Debug("Flow warm-up unavailable.");}
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint hwnd,System.Text.StringBuilder text,int count);
    void HoldStart(FlowTarget? target)
    {
        if (!_pipeline.IsBusy) BeginTake(target, "Hold");
    }

    void ToggleHandsFree()
    {
        if (!_pipeline.IsRecording) return;
        if (_mode == "Hands-free") EndTake();
        else if (_mode == "Hold") _mode = "Hands-free";
    }

    void SwitchToWriting()
    {
        if (_mode != "Hold" || !_pipeline.IsRecording) return;
        _writingHold = true;
        _mode = "Writing";
        _selection = _destination is { } target ? FlowTextInjector.ReadSelectionAsync(target, captureRange:true)
            : Task.FromResult<string?>(null);
        _ui.BeginInvoke(() =>
        {
            if (!_pipeline.IsRecording) return;
            StartPreview();
            UpdateBar();
        });
    }

    void HoldEnd()
    {
        if ((_mode == "Hold" || _writingHold) && _pipeline.IsRecording) EndTake();
    }
    private sealed record Prefix(int Offset, string Text);
    private volatile Prefix _committed = new(0,"");
    private Task<string?>? _nearby;
    private string _signal = "No audio measured";
    internal bool Economy => _settings.FlowPowerAware && SpeechDevice.Battery;
    internal bool Busy => _pipeline.IsBusy;
    private static string? ContextTail(string text) => text.Length == 0 ? null : text[Math.Max(0,text.Length-160)..];

    void BeginTake(FlowTarget? target,string mode)
    {
        if(_pipeline.IsBusy || !_settings.FlowEnabled) return;
        _started=_lastSound=Environment.TickCount64;
        _mode=mode;
        _writingHold=false;
        _destination=target;
        _committed=new(0,"");
        _safeField=false;
        _recorder.Paused=false;
        _speechMs=_cleanMs=_pasteMs=_totalMs=0;
        CaptureTargetApp(target);
        var title=new System.Text.StringBuilder(512);
        GetWindowText(target?.AtPress.Window??0,title,512);
        _profile=FlowWriting.Profile(_settings,_targetApp,title.ToString());
        _nearby=_settings.FlowContext && target!=null && mode is ("Hands-free" or "Hold") &&
            !FlowWriting.Excluded(_settings,_targetApp) && _profile!="Terminal"
            ? FlowTextInjector.ReadSelectionAsync(target, nearby:true) : null;
        _selection=target!=null && (mode=="Edit" || mode=="Write" || _settings.FlowHistory || _settings.FlowCompare) ?
            FlowTextInjector.ReadSelectionAsync(target,mode!="Edit",captureRange:mode=="Edit") : null;
        DuckOnPress();
        _pipeline.PressCaptured(target);
        _micMs=Environment.TickCount64-_started;
    }
    void CancelTake(){_partial?.Cancel();_pipeline.Disable();}
    void EndTake()
    {
        _partial?.Cancel();
        _released=Environment.TickCount64;
        _=_pipeline.Release();
    }
    void PresentTake(FlowStatus status)
    {
        if(status.State!=FlowState.Idle) _result=status.State==FlowState.Error ? status.Detail : status.State.ToString();
        if(status.State==FlowState.Listening)
        {
            _tick.Start();
            PartialText = "";
            Elapsed = 0;
            if (_mode == "Hands-free") HandsFreeCount++;
            StartPreview();
        }else{
            if(!_pipeline.IsBusy && status.State is (FlowState.Idle or FlowState.Error or FlowState.Pasted or FlowState.Copied)) { _nearby=null; _committed=new(0,""); _selection=null; _destination=null; _lastPasted=null; }
            _tick.Stop();
            _partial?.Cancel();
            PartialText = "";
        }
    }
    private void StartPreview()
    {
        if (_partial is { IsCancellationRequested: false }) return;
        bool writing = _mode is "Edit" or "Write" or "Writing";
        if (SpeechDevice.Saver && Economy || Economy && !(writing ? _settings.FlowWritingPreview : _settings.FlowPartial)) return;
        _partial = new();
        _ = PreviewLoop(_partial.Token);
    }

    void UpdateBar()
    {
        if(!_pipeline.IsRecording) return;
        var now=Environment.TickCount64;
        if(Level>.06 || _recorder.Paused) _lastSound=now;
        var elapsed=now-_started;
        if(elapsed>=Math.Clamp(_settings.FlowLimit,5,180)*1000-150 ||
            (_settings.FlowSilence>=2 && now-_lastSound>=_settings.FlowSilence*1000L)){
            _tick.Stop();
            _hook.Queue(EndTake);
        }
        Elapsed = elapsed;
        PresentationChanged?.Invoke();
    }
    async Task PreviewLoop(CancellationToken token)
    {
        try{
            while(!token.IsCancellationRequested){
                // One decode at a time. Leave headroom on battery and cancel immediately on release.
                bool show = _mode is "Edit" or "Write" or "Writing" ? _settings.FlowWritingPreview : _settings.FlowPartial;
                await Task.Delay(!show ? 3000 : Economy ? 1100 : 480, token);
                if(_recorder.Paused || !Engine.IsModelInstalled || (Economy && SpeechDevice.Saver)) continue;
                if (!Economy)
                {
                    var prior=_committed;
                    var pending=_recorder.PendingAudio(prior.Offset);
                    int cut=SpeechSignal.Boundary(pending);
                    if (cut>0)
                    {
                        var clip=pending[..cut];
                        SpeechSignal.Prepare(clip,_settings.FlowDenoise);
                        var words=await Task.Run(()=>Engine.TranscribeAsync(clip,Vocabulary(),token,_settings.FlowExpressive,
                            hint:ContextTail(prior.Text),maxThreads:4),token);
                        if (words.Length>0 && !FlowTextCleaner.IsLikelyHallucination(words,new FlowRecording(clip,0).VoicedSeconds) && !SpeechSignal.Loop(words) && !token.IsCancellationRequested)
                        {
                            var next = new Prefix(prior.Offset+cut,SpeechSignal.Join(prior.Text,words));
                            Interlocked.CompareExchange(ref _committed,next,prior);
                            if (show && PartialText.Length == 0) PartialText = words;
                        }
                        continue;
                    }
                }
                if (!show) continue;
                var audio=_recorder.RecentAudio();
                if(audio.Length < 12000 || new FlowRecording(audio,0).VoicedSeconds < .18) continue;
                var preview=await Task.Run(()=>Engine.TranscribeAsync(audio,Vocabulary(),token,maxThreads:2),token);
                if(!token.IsCancellationRequested && !_recorder.Paused && preview.Length > 0 &&
                    !SpeechSignal.Loop(preview) && !FlowTextCleaner.IsLikelyHallucination(preview,new FlowRecording(audio,0).VoicedSeconds))
                {
                    PartialText = preview;
                    PresentationChanged?.Invoke();
                }
            }
        }catch(Exception){ /* Final transcription runs independently. */ }
    }

    internal Func<string,CancellationToken,Task>? IslandAction;
    internal async Task<string> ReviewWritingAsync(string raw,FlowTarget target,string selection,Func<Task<bool>> verify,CancellationToken token)
    {
        if(_mode=="Edit"){
            target.RequiredSelection=selection;
        }
        if(_mode=="Edit" && _settings.FlowAskBeforeEdit){
            var consent=await _ui.InvokeAsync(()=>ReviewAsync(
                $"Send your spoken instruction and {selection.Length} selected characters to {_ai.ProviderId}?\n\n{selection}", "Edit selection",token)).Task.Unwrap();
            if(consent!="Send") throw new OperationCanceledException();
        }
        while(true){
            token.ThrowIfCancellationRequested();
            if (!await verify())
                throw new FlowException("The original field or selection changed. Select the text again.");
            token.ThrowIfCancellationRequested();
            var draft=await _ai.DraftAsync(raw,target.RequiredSelection,_profile,token);
            if(_profile=="Terminal") draft=FlowTyping.Typable(draft);
            var choice=await _ui.InvokeAsync(()=>ReviewAsync(draft,_mode,token,target.RequiredSelection)).Task.Unwrap();
            token.ThrowIfCancellationRequested();
            if(choice=="Retry") continue;
            if(choice=="Apply") return draft;
            if(choice=="Copy" && !await _ui.InvokeAsync(()=>_injector.CopyForUser(draft))) throw new FlowException("Clipboard unavailable.");
            throw new OperationCanceledException();
        }
    }

    internal Task<string?> ReadGptSelectionAsync()
    {
        var target = _injector.CaptureTarget();
        if (target == null) return Task.FromResult<string?>(null);
        try
        {
            GetWindowThreadProcessId(target.AtPress.Window, out var pid);
            using var app = System.Diagnostics.Process.GetProcessById((int)pid);
            if (pid == Environment.ProcessId || FlowWriting.Excluded(_settings, app.ProcessName))
                return Task.FromResult<string?>(null);
            return FlowTextInjector.ReadSelectionAsync(target);
        }
        catch { return Task.FromResult<string?>(null); }
    }

    internal Func<string,string?,CancellationToken,Task>? OpenGpt { get; set; }

    async Task<string> ComposeAsync(string raw,CancellationToken token)
    {
        if (_settings.FlowAskGpt && _mode is ("Hold" or "Hands-free" or "Action") &&
            OpenGpt is { } open && Infrastructure.CommandPalette.AskGpt.TryParse(raw,true,out var question))
        {
            var highlight = _destination is { } source && !FlowWriting.Excluded(_settings,_targetApp)
                ? await FlowTextInjector.ReadSelectionAsync(source) : null;
            token.ThrowIfCancellationRequested();
            await _ui.InvokeAsync(() => open(question,highlight,token)).Task.Unwrap();
            throw new OperationCanceledException();
        }
        if(_mode=="Action"){
            if(IslandAction==null) throw new FlowException("Island controls unavailable.");
            await _ui.InvokeAsync(()=>IslandAction(raw,token)).Task.Unwrap();
            throw new OperationCanceledException();
        }
        string? selection=_selection==null?null:await _selection.ConfigureAwait(false);
        _safeField=selection!=null;
        if (_mode == "Writing")
        {
            // Only send a writing request after verifying the original field.
            if (selection is null) throw new FlowException("Can't verify the selection. Use a dedicated writing shortcut in Controls.");
            _mode = selection.Length == 0 ? "Write" : "Edit";
            if (_destination != null) _destination.RequiredSelection = selection;
        }
        if(_mode is "Edit" or "Write")
        {
            var target=_destination;
            if(target==null || selection==null || _mode=="Edit" && string.IsNullOrWhiteSpace(selection))
                throw new FlowException("Choose an accessible text field or selection first.");
            return await ReviewWritingAsync(raw,target,selection,()=>_injector.StillFocusedAsync(target),token);
        }
        if (_settings.FlowCleanup==FlowCleanupMode.Off) return _profile=="Terminal" ? FlowTyping.Typable(raw) : raw;
        var snippet=FlowWriting.Pairs(_settings.FlowSnippets).FirstOrDefault(p=>p.Key.Equals(raw.Trim().TrimEnd('.','!','?'),StringComparison.OrdinalIgnoreCase)).Value;
        if(_profile=="Terminal") return FlowTyping.Typable(snippet??raw);
        if(snippet!=null) return snippet;
        if(_settings.FlowCleanup!=FlowCleanupMode.Off && _settings.FlowSmartFormatting) raw=FlowWriting.Correct(raw);
        if(raw.Length==0) throw new OperationCanceledException();
        return FlowWriting.Finish(_settings,await DictationTextAsync(raw,token),_profile);
    }
}
