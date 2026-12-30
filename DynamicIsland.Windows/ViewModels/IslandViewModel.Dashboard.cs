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
    internal string WeatherRange => _weather?.Range ?? "";
    internal IReadOnlyList<string> HourGlyphs => _weather?.HourGlyphs ?? [];
    internal string TrackKey => $"{MediaTitle}  ·  {MediaArtist}";
    internal bool TrackSaved => Settings.SavedMedia?.Contains(TrackKey)==true;
    internal Task ToggleSaved(string key)
    {
        var saved=Settings.SavedMedia ??= [];
        if(!saved.Remove(key)) saved.Insert(0,key);
        if(saved.Count>200) saved.RemoveRange(200,saved.Count-200);
        return PersistSettingsAsync();
    }
    internal Task SwitchSource(MediaSessionService.Choice? choice)
    {
        Settings.SelectedMediaApp = choice?.Id ?? "Automatic";
        _mediaService.Choose(choice);
        return PersistSettingsAsync();
    }
    internal void MasterLevel(int value) => _audioService.SetMasterVolume(value);
}
