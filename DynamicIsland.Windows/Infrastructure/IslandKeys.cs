using System.Windows.Input;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Infrastructure;

// One source for labels, defaults, conflict checks and live bindings.
internal sealed record IslandKey(string Id,string Group,string Title,string Default, string Detail = "")
{
    internal bool Local => Group is not ("Island" or "Sutra Flow" or "Sutra Assistant");
    internal bool Alternate => Local && Group!="In the app";
    internal bool Optional => Group=="Sutra Flow" || Id=="assistantCustom";
    internal string Read(AppSettings s) => Id switch
    {
        "palette"=>s.CommandPaletteHotkey,
        "capture"=>s.ScreenshotHotkey,
        "hold"=>s.FlowHoldKey,
        "toggle"=>s.FlowAlternateToggleKey,
        "edit"=>s.FlowAlternateEditKey,
        "write"=>s.FlowAlternateWriteKey,
        "action"=>s.FlowActionKey,
        _=>s.KeyboardBindings?.GetValueOrDefault(Id) ?? Default
    };
    internal void Set(AppSettings s,string key)
    {
        switch(Id)
        {
            case "palette": s.CommandPaletteHotkey=key; break;
            case "capture": s.ScreenshotHotkey=key; break;
            case "hold": s.FlowHoldKey=key; break;
            case "toggle": s.FlowAlternateToggleKey=key; break;
            case "edit": s.FlowAlternateEditKey=key; break;
            case "write": s.FlowAlternateWriteKey=key; break;
            case "action": s.FlowActionKey=key; break;
            default:
                s.KeyboardBindings ??= new();
                if(key==Default) s.KeyboardBindings.Remove(Id);
                else s.KeyboardBindings[Id]=key;
                break;
        }
    }
}

internal static class IslandKeys
{
    internal static readonly IslandKey[] Core =
    [
        new("emoji","Island","Emoji picker","Ctrl+Alt+J"),
        new("expand","Island","Expand or collapse","Ctrl+Alt+Space"),
        new("mute","Island","Mute or unmute","Ctrl+Alt+M"),
        new("timer","Island","Timer","Ctrl+Alt+T","Pause, resume or start a ten-minute timer"),
        new("focus","Island","Focus mode","Ctrl+Alt+F"),
        new("note","Island","Quick capture","Ctrl+Alt+N"),
        new("settings","Island","Open Settings","Ctrl+Alt+Shift+S")
    ];
    internal static readonly IslandKey[] All =
    [
        ..Core,
        new("palette","Island","Command palette","Ctrl+Alt+K"),
        new("capture","Island","Screenshot","Ctrl+Alt+S"),
        new("assistant","Sutra Assistant","Open Assistant","Ctrl+Alt+Q"),
        new("assistantCustom","Sutra Assistant","Custom Assistant shortcut","","Optional second shortcut. Press Backspace while recording to clear it."),
        new("hold","Sutra Flow","Custom hold to dictate","","Overrides the single-key gestures while assigned"),
        new("toggle","Sutra Flow","Hands-free shortcut",""),
        new("edit","Sutra Flow","Edit selection",""),
        new("write","Sutra Flow","Write for me",""),
        new("action","Sutra Flow","Voice controls","Ctrl+Alt+F11","Confirm before running an Island action"),
        new("find","In the app","Search Settings","Ctrl+F"),
        new("favorite","In the app","Toggle palette favorite","Ctrl+D"),
        new("save","In the app","Save workspace note","Ctrl+Enter"),
        new("send","Assistant chat","Send message","Enter"),
        new("newline","Assistant chat","New line","Shift + Enter"),
        new("recall","Assistant chat","Recall last question in an empty prompt","↑"),
        new("up","Command palette","Previous result or older command","↑"),
        new("down","Command palette","Next result or newer command","↓"),
        new("execute","Command palette","Run command or submit search","Enter"),
        new("back","Command palette","Close panel or palette","Esc"),
        new("region","Screenshot toolbar","Region","R or 1"),
        new("window","Screenshot toolbar","Window","W or 2"),
        new("screen","Screenshot toolbar","Full screen","F or 3"),
        new("toolbar","Screenshot toolbar","Focus toolbar","Tab"),
        new("confirm","Screenshot toolbar","Capture","Enter"),
        new("cancel","Screenshot toolbar","Cancel capture","Esc"),
        new("first","Settings and widgets","Open first settings result","Enter"),
        new("clear","Settings and widgets","Clear settings search","Esc"),
        new("start","Settings and widgets","Start custom timer","Enter"),
        new("left","Settings and widgets","Previous widgets","←"),
        new("right","Settings and widgets","Next widgets","→"),
        new("home","Settings and widgets","First widget","Home"),
        new("end","Settings and widgets","Last widget","End")
    ];
    internal static IslandKey ById(string id) => All.First(x=>x.Id==id);
    internal static bool Is(string id,System.Windows.Input.KeyEventArgs e)
    {
        var item=ById(id);
        var key=System.Windows.Application.Current is App { ShortcutSettings: {} settings } ? item.Read(settings) : item.Default;
        var pressed=e.Key==Key.System ? e.SystemKey : e.Key;
        if (key=="Ctrl+Enter") return pressed==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control;
        return HotkeyParser.TryParse(key,out var mods,out var vk,out _,out _) &&
            (uint)Keyboard.Modifiers==mods && KeyInterop.VirtualKeyFromKey(pressed)==vk;
    }
    // Extra in-app chords leave conventional text-entry, navigation and escape keys available.
    internal static Key ActionKey(string group, System.Windows.Input.KeyEventArgs e)
    {
        if (Keyboard.Modifiers==ModifierKeys.None || System.Windows.Application.Current is not App { ShortcutSettings: {} settings }
            || settings.KeyboardBindings is not { Count: >0 } bindings) return e.Key;
        foreach (var row in All)
        {
            if (row.Group==group && row.Alternate && bindings.ContainsKey(row.Id) && Is(row.Id,e))
                return row.Id switch
                {
                    "up" => Key.Up, "down"=> Key.Down, "back" or "cancel" or "clear"=> Key.Escape,
                    "region"=>Key.R, "window"=>Key.W, "screen"=>Key.F, "toolbar"=>Key.Tab,
                    "left"=>Key.Left,"right"=>Key.Right,"home"=>Key.Home,"end"=>Key.End,
                    _=>Key.Enter
                };
        }
        return e.Key;
    }
    internal static string? CaptureAction(System.Windows.Forms.Keys keys)
    {
        if (System.Windows.Application.Current is not App { ShortcutSettings: {} settings }
            || settings.KeyboardBindings is not { Count: >0 } bindings) return null;
        var mods=(keys.HasFlag(System.Windows.Forms.Keys.Control)?2u:0) |
            (keys.HasFlag(System.Windows.Forms.Keys.Alt)?1u:0) | (keys.HasFlag(System.Windows.Forms.Keys.Shift)?4u:0);
        foreach (var row in All)
            if (row.Group=="Screenshot toolbar" && bindings.TryGetValue(row.Id,out var value) &&
                HotkeyParser.TryParse(value,out var m,out var k,out _,out _) && m==mods && k==(uint)(keys & System.Windows.Forms.Keys.KeyCode))
                return row.Id;
        return null;
    }
    internal static string? Conflict(AppSettings s,IslandKey row,string value)
    {
        if (value.Length==0 || value=="Ctrl+Enter" || row.Alternate && value==row.Default) return null;
        if (!HotkeyParser.TryParse(value,out var mods,out var vk,out _,out var error)) return error;
        if (mods==4 && vk=='A' && QActivationPolicy.Resolve(s.QActivationKeys,s.QActivationHotkey).HasFlag(QActivationShortcuts.ShiftA))
            return "Already used by Assistant activation.";
        foreach(var other in All)
        {
            if (row.Id==other.Id || row.Local && other.Local && row.Group!=other.Group &&
                !(row.Id is "favorite" or "find" || other.Id is "favorite" or "find")) continue;
            if (HotkeyParser.TryParse(other.Read(s),out var m,out var k,out _,out _) && mods==m && vk==k)
                return "Already used by "+other.Title+".";
        }
        return null;
    }
}
