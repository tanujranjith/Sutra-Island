using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Views;

namespace DynamicIsland.Windows;

public partial class App
{
    internal AppSettings? ShortcutSettings => _settings;
    private readonly Dictionary<string,(int Id,string Keys)> _coreKeys = new();
    private bool _recordingKey;

    private void RegisterCoreKeys()
    {
        if (_hotkeys==null || _settings==null || _recordingKey) return;
        foreach (var item in IslandKeys.Core)
        {
            var key=item.Read(_settings);
            if (_coreKeys.TryGetValue(item.Id,out var old))
            {
                if(old.Keys==key && old.Id!=0) continue;
                _hotkeys.Unregister(old.Id);
            }
            if (!HotkeyParser.TryParse(key,out var modifiers,out var vk,out _,out _)) continue;
            Action action=item.Id switch
            {
                "expand"=>()=>_islandViewModel?.ToggleExpandedCommand.Execute(null),
                "mute"=>()=>_islandViewModel?.ToggleMuteCommand.Execute(null),
                "timer"=>ToggleDefaultTimer,
                "emoji"=>()=>_islandWindow?.ToggleEmoji(),
                "focus"=>ToggleFocus,
                "note"=>()=>_islandWindow?.ShowWorkspace(WorkspaceTab.Capture),
                "settings"=>ShowSettings,
                _=>throw new InvalidOperationException()
            };
            _coreKeys[item.Id]=(_hotkeys.Register(item.Title,modifiers|0x4000,vk,action),key);
        }
    }
    internal bool KeyUnavailable(string id) => id switch
    {
        "palette"=>_paletteHotkeyId==0,
        "capture"=>_screenshotHotkeyId==0,
        _=>_coreKeys.TryGetValue(id,out var entry) && entry.Id==0
    };

    // Release our own registrations while recording so a duplicate can be explained
    // instead of toggling the Island or starting a voice recording.
    internal void SuspendKeys(bool pause)
    {
        if (AppDataPaths.IsPreview || _hotkeys==null || _recordingKey==pause) return;
        _recordingKey=pause;
        if (pause)
        {
            foreach (var entry in _coreKeys.Values) _hotkeys.Unregister(entry.Id);
            _coreKeys.Clear();
            _hotkeys.Unregister(_paletteHotkeyId);
            _hotkeys.Unregister(_screenshotHotkeyId);
            _paletteHotkeyId=_screenshotHotkeyId=0;
            _qShortcuts?.Configure(QActivationShortcuts.None);
            _flow?.SuspendShortcuts(true);
        }
        else
        {
            RegisterCoreKeys();
            RegisterQHotkey();
            RegisterCommandPaletteHotkeyIfChanged();
            RegisterScreenshotHotkey();
            _flow?.ApplySettings();
        }
    }
}
