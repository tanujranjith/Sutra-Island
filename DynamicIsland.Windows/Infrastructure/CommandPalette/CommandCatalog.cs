namespace DynamicIsland.Windows.Infrastructure.CommandPalette;

public enum PaletteCommand
{
    Pause, Play, Next, Previous, Seek, Mute, Unmute,
    Ask, Say, Compare,
    Timer, PauseTimer, ResumeTimer, CancelTimer, ShowTimers,
    Alarm, CancelAlarm, ShowAlarms,
    StartStopwatch, PauseStopwatch, ResumeStopwatch, ResetStopwatch,
    FocusOn, FocusOff, Expand, Collapse, OpenSettings,
    Help, Convert, Volume, OpenMedia, Recenter, Clipboard, NotificationHistory, NotificationsOn, NotificationsOff, RetryNotifications, DismissBanner, Chat, VoiceInput, StopAssistant, ReadReply, WakeOn, WakeOff, AskScreen, SearchSettings,
    Stopwatch, Focus, AudioOutput, Screenshot, GoogleSearch, OpenApp, OpenWindowsSettings, ListApps,
    DropTray, Transfers, PinWidget, QuickCapture, AskGpt
}

public sealed record CommandDefinition(
    PaletteCommand Id,
    string Name,
    string[] Aliases,
    string Description,
    string Example)
{
    public string Category => Id switch
    {
        PaletteCommand.Volume or PaletteCommand.OpenMedia or PaletteCommand.Play or PaletteCommand.Pause or PaletteCommand.Next or PaletteCommand.Previous or PaletteCommand.Seek or PaletteCommand.Mute or PaletteCommand.Unmute => "Audio",
        PaletteCommand.AskGpt or PaletteCommand.Ask or PaletteCommand.Say or PaletteCommand.Compare or PaletteCommand.Chat or PaletteCommand.VoiceInput or PaletteCommand.StopAssistant or PaletteCommand.ReadReply or PaletteCommand.WakeOn or PaletteCommand.WakeOff or PaletteCommand.AskScreen => "Assistant",
        PaletteCommand.NotificationsOn or PaletteCommand.NotificationsOff or PaletteCommand.RetryNotifications or PaletteCommand.DismissBanner or PaletteCommand.NotificationHistory => "Notifications",
        PaletteCommand.SearchSettings or PaletteCommand.OpenSettings or PaletteCommand.OpenWindowsSettings => "Settings",
        PaletteCommand.OpenApp or PaletteCommand.ListApps => "Apps",
        PaletteCommand.Convert or PaletteCommand.Stopwatch or PaletteCommand.Clipboard or PaletteCommand.Screenshot or PaletteCommand.GoogleSearch => "Tools",
        PaletteCommand.AudioOutput => "Audio",
        _ => "Island"
    };
}

public sealed record CommandMatch(CommandDefinition Command, string Argument);

/// <summary>Deterministic command catalogue: the first word (or longest alias) identifies the
/// command; everything after it is the argument. No free-text interpretation.</summary>
public static class CommandCatalog
{
    public static readonly CommandDefinition[] All =
    [
        new(PaletteCommand.Pause, "pause", [], "Pause media playback", "pause"),
        new(PaletteCommand.Play, "play", ["resume", "unpause"], "Play or resume media", "play"),
        new(PaletteCommand.Next, "next", ["next track"], "Skip to the next track", "next"),
        new(PaletteCommand.Previous, "previous", ["previous track", "prev"], "Skip to the previous track", "previous"),
        new(PaletteCommand.Seek, "seek", ["forward", "fwd", "back", "backward", "rewind"], "Scrub through the current track", "Enter to scrub · or forward 30 seconds"),
        new(PaletteCommand.Mute, "mute", [], "Mute system audio", "mute"),
        new(PaletteCommand.Unmute, "unmute", [], "Unmute system audio", "unmute"),
        new(PaletteCommand.AskGpt, "ask gpt", ["ask chatgpt", "gpt"], "Open ChatGPT with your question and selected text", "ask gpt explain this"),
        new(PaletteCommand.Ask, "ask", [], "Ask Sutra a question, or open chat", "ask: why is the sky blue"),
        new(PaletteCommand.Say, "say", [], "Suggest wording for what to say next", "say"),
        new(PaletteCommand.Compare, "compare", [], "Compare two options in Sutra", "compare train or drive"),
        new(PaletteCommand.Timer, "timer", [], "Start a timer or open timer controls", "timer 10 minutes for laundry"),
        new(PaletteCommand.PauseTimer, "pause timer", ["timer pause"], "Pause a running timer", "pause timer laundry"),
        new(PaletteCommand.ResumeTimer, "resume timer", ["timer resume"], "Resume a paused timer", "resume timer laundry"),
        new(PaletteCommand.CancelTimer, "cancel timer", ["timer cancel"], "Cancel a timer", "cancel timer laundry"),
        new(PaletteCommand.ShowTimers, "show timers", ["timers"], "Open the timer list", "show timers"),
        new(PaletteCommand.Alarm, "alarm", [], "Set an alarm or open alarm setup", "alarm 7:30 AM weekdays"),
        new(PaletteCommand.CancelAlarm, "cancel alarm", [], "Cancel an alarm", "cancel alarm 7:30 AM"),
        new(PaletteCommand.ShowAlarms, "show alarms", ["alarms"], "Open the alarm list", "show alarms"),
        new(PaletteCommand.Stopwatch, "stopwatch", ["sw"], "Elapsed time, laps, pause and reset", "Enter to open"),
        new(PaletteCommand.Focus, "focus", [], "Start a timed focus session", "Enter to focus"),
        new(PaletteCommand.AudioOutput, "audio output", ["output", "sound output"], "Choose the system output device", "Enter to choose"),
        new(PaletteCommand.StartStopwatch, "start stopwatch", [], "Start the stopwatch", "start stopwatch"),
        new(PaletteCommand.PauseStopwatch, "pause stopwatch", [], "Pause the stopwatch", "pause stopwatch"),
        new(PaletteCommand.ResumeStopwatch, "resume stopwatch", [], "Resume the stopwatch", "resume stopwatch"),
        new(PaletteCommand.ResetStopwatch, "reset stopwatch", [], "Reset the stopwatch", "reset stopwatch"),
        new(PaletteCommand.FocusOn, "focus on", [], "Turn focus mode on", "focus on"),
        new(PaletteCommand.FocusOff, "focus off", [], "Turn focus mode off", "focus off"),
        new(PaletteCommand.Expand, "expand", [], "Expand the island", "expand"),
        new(PaletteCommand.Collapse, "collapse", [], "Collapse the island", "collapse"),
        new(PaletteCommand.OpenSettings, "island settings", ["settings", "open island settings", "sutra settings", "open sutra settings"], "Open Sutra Island settings", "island settings"),
        new(PaletteCommand.OpenWindowsSettings, "windows settings", ["open windows settings", "open settings", "system settings", "open system settings"], "Open Windows Settings or a specific page", "windows settings Bluetooth"),
        new(PaletteCommand.OpenApp, "open app", ["launch app", "start app", "open", "launch", "start"], "Open an installed Windows desktop or Store app", "open Notepad"),
        new(PaletteCommand.ListApps, "apps", ["list apps", "show apps", "list installed apps"], "List installed Windows apps; optionally filter by name", "apps Microsoft"),
        new(PaletteCommand.Volume, "volume", ["vol"], "Adjust system volume with a live slider", "Enter to adjust · or volume 50"),
        new(PaletteCommand.OpenMedia, "open media", [], "Open the current media app", "open media"),
        new(PaletteCommand.Recenter, "recenter", [], "Recenter the island", "recenter"),
        new(PaletteCommand.Clipboard, "clipboard", [], "Open clipboard history", "clipboard"),
        new(PaletteCommand.DropTray, "drop tray", ["tray"], "Hold files, screenshots and links for dragging later", "drop tray"),
        new(PaletteCommand.Transfers, "transfers", ["downloads", "copy files"], "Download or copy files and see progress", "transfers"),
        new(PaletteCommand.PinWidget, "pin widget", ["pin", "pinned item"], "Choose a timer, stopwatch or system stat for the compact island", "pin widget"),
        new(PaletteCommand.QuickCapture, "quick capture", ["notes", "quick note"], "Write or reopen a local note", "quick capture"),
        new(PaletteCommand.Screenshot, "screenshot", ["capture", "snip", "screen shot"], "Capture a region, a window, or all screens locally", "Enter to open the capture overlay"),
        new(PaletteCommand.GoogleSearch, "google", ["google search", "search google", "web search", "search", "g"], "Search Google in your default browser", "google best coffee near me · Enter without a query opens Google"),
        new(PaletteCommand.NotificationHistory, "notifications", ["notification history", "history"], "Review notifications and mirroring controls", "Enter to review"),
        new(PaletteCommand.NotificationsOn, "notifications on", [], "Enable Windows notification mirroring", "notifications on"),
        new(PaletteCommand.NotificationsOff, "notifications off", [], "Disable Windows notification mirroring", "notifications off"),
        new(PaletteCommand.RetryNotifications, "retry notifications", [], "Reconnect to Windows notifications", "retry notifications"),
        new(PaletteCommand.DismissBanner, "dismiss banner", [], "Dismiss the visible banner", "dismiss banner"),
        new(PaletteCommand.Chat, "chat", ["assistant"], "Open Sutra Assistant without screen capture", "chat"),
        new(PaletteCommand.VoiceInput, "voice", ["listen"], "Ask Sutra with your microphone", "voice"),
        new(PaletteCommand.StopAssistant, "stop assistant", [], "Stop dictation, response, and speech", "stop assistant"),
        new(PaletteCommand.ReadReply, "read reply", [], "Read the last answer aloud", "read reply"),
        new(PaletteCommand.WakeOn, "wake on", [], "Listen locally for Hey Sutra", "wake on"),
        new(PaletteCommand.WakeOff, "wake off", [], "Disable wake listening and release the mic", "wake off"),
        new(PaletteCommand.AskScreen, "ask screen", [], "Use screen context from all displays by default", "ask screen explain this"),
        new(PaletteCommand.SearchSettings, "find setting", ["settings search"], "Search settings and highlight a control", "find setting compact date"),
        new(PaletteCommand.Help, "help", ["show commands", "commands"], "Show available commands", "help"),
        new(PaletteCommand.Convert, "convert", [], "Convert units; Enter copies the result", "12 in to ft"),
    ];

    private static readonly Dictionary<PaletteCommand, CommandDefinition> CommandsById = All.ToDictionary(command => command.Id);
    private static readonly SearchEntry[] SearchEntries = All.Select(command => new SearchEntry(
        command, [command.Name, .. command.Aliases], $"{command.Description} {command.Category}", command.Id.ToString())).ToArray();
    private static readonly (CommandDefinition Command, string Token)[] MatchTokens = SearchEntries
        .SelectMany(entry => entry.Tokens.Select(token => (entry.Command, Token: token)))
        .OrderByDescending(entry => entry.Token.Length).ToArray();

    private sealed record SearchEntry(CommandDefinition Command, string[] Tokens, string DescriptionAndCategory, string Id);

    // Shown when the input is empty — the most useful entry points first.
    public static readonly CommandDefinition[] DefaultSuggestions =
    [
        ById(PaletteCommand.Help),
        ById(PaletteCommand.Convert),
        ById(PaletteCommand.GoogleSearch),
        ById(PaletteCommand.OpenApp),
        ById(PaletteCommand.OpenWindowsSettings),
        ById(PaletteCommand.ListApps),
        ById(PaletteCommand.Chat),
        ById(PaletteCommand.VoiceInput),
        ById(PaletteCommand.Volume),
        ById(PaletteCommand.Stopwatch),
        ById(PaletteCommand.Focus),
        ById(PaletteCommand.Clipboard),
        ById(PaletteCommand.DropTray),
        ById(PaletteCommand.Transfers),
        ById(PaletteCommand.PinWidget),
        ById(PaletteCommand.QuickCapture),
        ById(PaletteCommand.Screenshot),
        ById(PaletteCommand.AudioOutput),
        ById(PaletteCommand.NotificationHistory),
        ById(PaletteCommand.Timer),
        ById(PaletteCommand.Alarm),
        ById(PaletteCommand.Pause),
        ById(PaletteCommand.OpenSettings),
        ById(PaletteCommand.Expand),
        ById(PaletteCommand.Collapse),
        ById(PaletteCommand.FocusOn),
        ById(PaletteCommand.FocusOff),
        ById(PaletteCommand.ShowTimers),
        ById(PaletteCommand.ShowAlarms),
    ];

    public static CommandDefinition ById(PaletteCommand id) =>
        CommandsById.TryGetValue(id, out var command) ? command : throw new InvalidOperationException($"Unknown command {id}.");

    /// <summary>Longest name/alias that is the whole input or is followed by a space wins; Ask
    /// also accepts a colon separator, so "ask: question" resolves with the question as argument.</summary>
    public static CommandMatch? Match(string input)
    {
        var text = input.Trim();
        if (text.Length == 0) return null;
        if (WindowsLaunchCatalog.TrySettingsRequest(text, out var settingsQuery))
            return new(ById(PaletteCommand.OpenWindowsSettings), settingsQuery);
        // The stable sort preserves catalog order for aliases of the same length.
        foreach (var (command, token) in MatchTokens)
        {
            if (!text.StartsWith(token, StringComparison.OrdinalIgnoreCase)) continue;
            var argumentStart = token.Length;
            if (argumentStart < text.Length)
            {
                if (command.Id == PaletteCommand.Ask && text[argumentStart] == ':') argumentStart++;
                else if (!char.IsWhiteSpace(text[argumentStart])) continue;
            }
            var argument = text[argumentStart..].Trim();
            if (command.Id == PaletteCommand.OpenApp) argument = WindowsLaunchCatalog.AppQuery(argument);
            if (command.Id == PaletteCommand.Seek && !token.Equals(command.Name, StringComparison.OrdinalIgnoreCase))
                argument = token + (argument.Length == 0 ? "" : " " + argument);
            return new CommandMatch(command, argument);
        }
        return null;
    }

    /// <summary>Filter for the suggestion list. Rank: full-input prefix beats first-word matches,
    /// exact beats prefix beats contains — so typing "pause ti" puts "pause timer" first.</summary>
    public static IReadOnlyList<CommandDefinition> Filter(string query, IReadOnlyList<string>? favorites = null, IReadOnlyList<string>? recents = null)
    {
        var text = query.Trim();
        if (text.Length == 0) return (favorites ?? []).Concat(recents ?? [])
            .Select(id => Enum.TryParse<PaletteCommand>(id, out var parsed) ? CommandsById.GetValueOrDefault(parsed) : null)
            .OfType<CommandDefinition>().Concat(DefaultSuggestions).DistinctBy(c => c.Id).ToArray();
        var space = text.IndexOf(' ');
        var head = text.AsSpan(0, space < 0 ? text.Length : space);
        var parsed = Match(text);
        var results = new List<(int Rank, int Favorite, int Recent, CommandDefinition Command)>();
        foreach (var entry in SearchEntries)
        {
            var rank = int.MaxValue;
            foreach (var token in entry.Tokens)
            {
                if (token.Equals(text, StringComparison.OrdinalIgnoreCase)) rank = Math.Min(rank, -1);
                else if (token.StartsWith(text, StringComparison.OrdinalIgnoreCase)) rank = Math.Min(rank, 0);
                else if (token.AsSpan().Equals(head, StringComparison.OrdinalIgnoreCase)) rank = Math.Min(rank, 1);
                else if (token.AsSpan().StartsWith(head, StringComparison.OrdinalIgnoreCase)) rank = Math.Min(rank, 2);
                else if (head.Length >= 2 && token.AsSpan().Contains(head, StringComparison.OrdinalIgnoreCase)) rank = Math.Min(rank, 3);
            }
            if (parsed?.Command.Id == entry.Command.Id) rank = -2;
            if (rank == int.MaxValue && entry.DescriptionAndCategory.Contains(text, StringComparison.OrdinalIgnoreCase)) rank = 4;
            if (rank == int.MaxValue) continue;
            var recent = int.MaxValue;
            if (recents is not null)
                for (var i = 0; i < recents.Count; i++)
                    if (recents[i] == entry.Id) { recent = i; break; }
            results.Add((rank, favorites?.Contains(entry.Id) == true ? 0 : 1, recent, entry.Command));
        }
        return results
            .OrderBy(r => r.Rank)
            .ThenBy(r => r.Favorite)
            .ThenBy(r => r.Recent)
            .ThenBy(r => r.Command.Name, StringComparer.OrdinalIgnoreCase)
            .Select(r => r.Command)
            .ToArray();
    }
}
