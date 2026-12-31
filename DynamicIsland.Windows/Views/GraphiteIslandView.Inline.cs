using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using DynamicIsland.Windows.Services;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;

namespace DynamicIsland.Windows.Views;

public partial class GraphiteIslandView
{
    private Button ActionTile(string name,Action run)
    {
        var tile=Tile(name,run,double.NaN);
        tile.Style=(Style)FindResource("QuickAction");
        tile.Margin=new Thickness(4);
        tile.Height=78;
        tile.SetBinding(BackgroundProperty,new System.Windows.Data.Binding("IslandCardBrush"));
        var glyph = name switch {
            "Timer"=>"\uE916", "Assistant"=>"\uE99A", "Settings"=>"\uE713", "Workspace"=>"\uE8B7",
            "Screenshot"=>"\uE722", "Emoji"=>"\uE899", "Mixer"=>"\uE767", "Sources"=>"\uE8D6",
            "Wi-Fi"=>"\uE701", "Battery"=>"\uE83F", "Weather"=>"\uE706", "Performance"=>"\uE9D9",
            "Focus"=>"\uE708", "Dictate"=>"\uE720", "Clipboard"=>"\uE8C8", "Capture"=>"\uE70F",
            "Calculator"=>"\uE8EF","Alarms"=>"\uE7DC", _=>"\uE909" };
        var panel=new StackPanel();
        panel.Children.Add(new TextBlock { Text=glyph, FontFamily=new("Segoe Fluent Icons"), FontSize=19,
            Foreground=Vm.AccentBrush, Margin=new(0,0,0,7), TextAlignment=TextAlignment.Center });
        panel.Children.Add(Label(name));
        tile.Content=panel;
        return tile;
    }

    private void VolumeReleased(object sender,RoutedEventArgs e) => Vm.MasterLevel((int)Math.Round(MasterTrack.Value));

    private void SyncHeart()
    {
        SaveTrack.Content=Vm.TrackSaved?"\uEB52":"\uEB51";
        SaveTrack.ToolTip=Vm.TrackSaved?"Remove from Island favorites":"Save to Island favorites";
        SaveTrack.IsEnabled=Vm.Media.HasSession;
    }

    private async void SaveTrack_Click(object sender,RoutedEventArgs e)
    {
        try { await Vm.ToggleSaved(Vm.TrackKey); SyncHeart(); }
        catch(Exception) { SaveTrack.ToolTip="Couldn't save this track"; }
    }

    private Button Row(string label,Action action)
    {
        var tile=Tile(label,action,double.NaN);
        tile.Height=38;
        tile.Margin=new Thickness(0,2,0,2);
        InlineRows.Children.Add(tile);
        return tile;
    }

    private async Task ShowInline(string panel,int revision)
    {
        void Go(string next)
        {
            if(_compactHost is { } host) OpenCompactAudio(host,next);
            else { CloseDrawer(); Open(next); }
        }
        if (panel=="Outputs")
        {
            Row("Volume mixer",()=>Go("Mixer"));
            Vm.RefreshOutputDevices();
            foreach(var output in Vm.OutputDevices)
                Row((output.IsCurrent?"✓   ":"")+output.Name,()=>{
                    Vm.SelectOutputDeviceCommand.Execute(output.Id);
                    CloseDrawer();
                });
            if(Vm.OutputDevices.Count==0) InlineRows.Children.Add(Label("No output devices"));
            return;
        }
        if (panel=="Mixer")
        {
            _levels.Clear();
            InlineTitle.Text = "Volume mixer";
            _mixerOutput=Row("Output   ·   "+Vm.OutputDeviceText,()=>Go("Outputs"));
            _master=Vm.ShowVolume?Level("Master",Vm.Audio.MasterVolumePercent,Vm.MasterLevel):null;
            _baseRows=InlineRows.Children.Count;
            _refresh.Start();
            RefreshMixer(revision);
            return;
        }
        async Task Choose(MediaSessionService.Choice? source)
        {
            try { await Vm.SwitchSource(source); if(revision==_generation) CloseDrawer(); }
            catch { if(revision==_generation) InlineRows.Children.Add(Label("Couldn't select source")); }
        }
        if(panel=="Up next")
        {
            InlineTitle.Text="Up next   ·   Windows sessions";
            if(Vm.UpNext.Count==0)
                Row("Next track in "+Vm.Media.SourceAppName,()=>Vm.NextCommand.Execute(null)).IsEnabled=Vm.Media.CanNext;
            else
            {
                var first=Vm.UpNext[0];
                Row("Play next   ·   "+first.Title,async ()=>{
                    if (await Vm.PlaySessionAsync(first)) { if(revision==_generation) CloseDrawer(); }
                    else if(revision==_generation) InlineTitle.Text="Session unavailable";
                });
                foreach (var queued in Vm.UpNext)
                    Row("Remove   ·   "+queued.Title,()=>{Vm.QueueSession(queued);Go("Up next");});
            }
            foreach(var source in Vm.MediaChoices.Where(s=>!Vm.UpNext.Any(q=>ReferenceEquals(q.Session,s.Session))))
                Row("+   Queue   ·   "+source.Title,()=>{ Vm.QueueSession(source); Go("Up next"); });
            InlineRows.Children.Add(Label("Island favorites   ·   Select to copy"));
            foreach(var track in Vm.Settings.SavedMedia ?? [])
                Row(track,()=>{try { System.Windows.Clipboard.SetText(track); InlineTitle.Text="Copied track"; }
                    catch { InlineTitle.Text="Clipboard unavailable"; }});
            return;
        }
        Row("Automatic",()=>_=Choose(null));
        foreach(var source in Vm.MediaChoices)
        {
            var row=Row(source.Title+"\n"+source.Status,()=>_=Choose(source));
            row.Height=50;
            var block=new StackPanel {Orientation=System.Windows.Controls.Orientation.Horizontal};
            var image=new Image { Width=40, Height=40 };
            block.Children.Add(image);
            block.Children.Add(Label(source.Title+"\n"+source.Status));
            row.Content=block;
            _=ShowCover(source,image);
        }
    }

    private bool _syncingLevels, _readingMixer;
    private Slider? _master;
    private Button? _mixerOutput;
    private int _baseRows;
    private readonly Dictionary<string,(Slider Bar,Button Mute)> _levels=new();

    private async void RefreshMixer(int revision)
    {
        if (_readingMixer) return;
        _readingMixer=true;
        try
        {
            List<SessionMixer> apps;
            try { apps=await Task.Run(()=>SessionMixer.Read()); }
            catch { apps=[]; }
            if (revision!=_generation || _panel!="Mixer" || InlineRows.IsMouseCaptureWithin) return;
            _syncingLevels=true;
            if (_master!=null) _master.Value=Vm.Audio.MasterVolumePercent;
            if (_mixerOutput!=null) _mixerOutput.Content=Label("Output   ·   "+Vm.OutputDeviceText);
            if (!_levels.Keys.SequenceEqual(apps.Select(a=>a.Id)) || InlineRows.Children.Count==_baseRows)
            {
                while(InlineRows.Children.Count>_baseRows) InlineRows.Children.RemoveAt(_baseRows);
                _levels.Clear();
                foreach(var app in apps)
                {
                    var bar=Level(app.Name,app.Level,value=>SetSession(app,value,null,revision));
                    Button? mute=null;
                    mute=Row("Mute",()=>SetSession(app,null,mute!.Tag is not true,revision));
                    _levels[app.Id]=(bar,mute);
                }
                if(apps.Count==0) InlineRows.Children.Add(Label("No app audio sessions"));
            }
            foreach(var app in apps)
            {
                var (bar,mute)=_levels[app.Id];
                bar.Value=app.Level;
                mute.Tag=app.Muted;
                mute.Content=Label(app.Muted?"Unmute":"Mute");
            }
        }
        finally { _readingMixer=_syncingLevels=false; }
    }

    private static async Task ShowCover(MediaSessionService.Choice source, Image image)
    {
        try
        {
            if(await source.CoverAsync() is not { Length: >0 } bytes) return;
            using var stream=new MemoryStream(bytes);
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth=84;
            bitmap.StreamSource=stream;
            bitmap.EndInit();
            bitmap.Freeze();
            image.Source=bitmap;
        }
        catch(Exception) { image.Visibility=Visibility.Collapsed; }
    }
}
