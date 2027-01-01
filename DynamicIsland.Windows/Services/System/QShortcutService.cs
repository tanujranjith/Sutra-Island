using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;

namespace DynamicIsland.Windows.Services;

/// <summary>Register only explicit Assistant key combinations.</summary>
public sealed class QShortcutService(GlobalHotkeyService hotkeys, LoggingService log,
    Action activate) : IDisposable
{
    private readonly List<int> _ids = [];
    private (QActivationShortcuts Flags, string Primary, string Custom)? _configured;
    public string Status { get; private set; } = "";

    public void Configure(QActivationShortcuts choices, string primary = "Ctrl+Alt+Q", string custom = "")
    {
        var requested = (choices, primary, custom);
        if (_configured == requested && Status.Length == 0) return;
        Dispose();
        _configured = requested;
        if (AppDataPaths.IsPreview) return;

        var failures = new List<string>();
        if (choices.HasFlag(QActivationShortcuts.CtrlAltQ)) Register(primary);
        if (choices.HasFlag(QActivationShortcuts.ShiftA)) Register("Shift+A");
        if (!string.IsNullOrWhiteSpace(custom)) Register(custom);
        if (failures.Count == 0) return;
        Status = "Unavailable: " + string.Join(", ", failures) + ". Another app may be using these shortcuts.";
        log.Info("Assistant shortcut registration failed: " + string.Join(", ", failures));

        void Register(string chord)
        {
            if (HotkeyParser.TryParse(chord, out var mods, out var key, out _, out _))
            {
                var id = hotkeys.Register("Open Sutra Assistant (" + chord + ")", mods | 0x4000, key, activate);
                if (id != 0) { _ids.Add(id); return; }
            }
            failures.Add(chord);
        }
    }

    public void Dispose()
    {
        foreach (var id in _ids) hotkeys.Unregister(id);
        _ids.Clear();
        _configured = null;
        Status = "";
    }
}
