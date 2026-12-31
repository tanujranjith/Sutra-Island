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
    private readonly List<MediaSessionService.Choice> _upNext=[];
    private bool _switchingSource;
    internal IReadOnlyList<MediaSessionService.Choice> UpNext => _upNext;
    internal void QueueSession(MediaSessionService.Choice choice)
    {
        var index=_upNext.FindIndex(c=>ReferenceEquals(c.Session,choice.Session));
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
            _upNext.RemoveAll(c=>ReferenceEquals(c.Session,choice.Session));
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
            if (MediaChoices.Any(c=>ReferenceEquals(c.Session,next.Session)))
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
    internal void MasterLevel(int value) => _audioService.QueueMasterVolume(value);
}
