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
    internal IEnumerable<(string Label, DateTimeOffset Time)> Cities(int minutes)
    {
        var instant = _now.AddMinutes(minutes);
        yield return ("Local", TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.Local));
        foreach (var zone in _worldClockZones)
            if (!string.Equals(zone.Zone.Id, TimeZoneInfo.Local.Id, StringComparison.OrdinalIgnoreCase))
                yield return (zone.Label, TimeZoneInfo.ConvertTime(instant, zone.Zone));
    }
    internal DateTime ComparisonLocalDate(int minutes) =>
        TimeZoneInfo.ConvertTime(_now.AddMinutes(minutes), TimeZoneInfo.Local).Date;
    internal Task SaveActions(string[] actions)
    {
        Settings.DashboardActions = actions;
        return PersistSettingsAsync();
    }
    private readonly List<MediaSessionService.Choice> _upNext=[];
    private bool _switchingSource;
    internal IReadOnlyList<MediaSessionService.Choice> UpNext => _upNext;
    internal void QueueSession(MediaSessionService.Choice choice)
    {
        var index=_upNext.FindIndex(c=>c.SameSession(choice));
        if (index>=0) _upNext.RemoveAt(index);
        else _upNext.Add(choice);
        (NextCommand as Infrastructure.RelayCommand)?.RaiseCanExecuteChanged();
    }
    internal async Task<bool> PlaySessionAsync(MediaSessionService.Choice choice)
    {
        if (_switchingSource) return false;
        _switchingSource=true;
        try
        {
            if (!await _mediaService.ResumeSessionAsync(choice)) return false;
            _upNext.RemoveAll(c=>c.SameSession(choice));
            Settings.SelectedMediaApp=choice.Id;
            await PersistSettingsAsync();
            return true;
        }
        catch (Exception) { return false; }
        finally
        {
            _switchingSource=false;
            (NextCommand as Infrastructure.RelayCommand)?.RaiseCanExecuteChanged();
        }
    }
    private async Task PlayNextAsync()
    {
        while (_upNext.Count>0)
        {
            var next=_upNext[0];
            if (MediaChoices.Any(c=>c.SameSession(next)))
            {
                await PlaySessionAsync(next);
                return;
            }
            _upNext.RemoveAt(0);
        }
        await _mediaService.NextAsync();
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
    internal Infrastructure.SeekContext CaptureSeekContext() => _mediaService.CaptureSeekContext();
    internal void SeekFractionFor(double fraction, Infrastructure.SeekContext expected) =>
        _ = _mediaService.SeekFractionForAsync(fraction, expected);
    internal void MasterLevel(int value) => _audioService.QueueMasterVolume(value);
}
