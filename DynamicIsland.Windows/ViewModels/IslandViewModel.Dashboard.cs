using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;

namespace DynamicIsland.Windows.ViewModels;

public sealed partial class IslandViewModel
{
    internal Queue<(long At, SystemStats Stats)> Performance { get; } = new();
    internal IReadOnlyList<string> HourlyWeather => _weather?.Hours ?? [];
    internal IReadOnlyList<MediaSessionService.Choice> MediaChoices => _mediaService.Choices;
    internal DateTimeOffset? MeetingStart => _meeting?.Start;
    internal bool MeetingDue => ShowNextMeeting && _meeting is { } m &&
        m.Start <= DateTimeOffset.Now.AddMinutes(10) && m.End > DateTimeOffset.Now;
    internal IEnumerable<(string Label, DateTimeOffset Time)> Cities(int minutes) =>
        _worldClockZones.Select(z => (z.Label, TimeZoneInfo.ConvertTime(_now.AddMinutes(minutes), z.Zone)));
    internal Task SaveActions(string[] actions)
    {
        Settings.DashboardActions = actions;
        return PersistSettingsAsync();
    }
    internal Task SwitchSource(string id)
    {
        Settings.SelectedMediaApp = id;
        _mediaService.SetPreferredApp(id);
        return PersistSettingsAsync();
    }
    internal void MasterLevel(int value) => _audioService.SetMasterVolume(value);
}
