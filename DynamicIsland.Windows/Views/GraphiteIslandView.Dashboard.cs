using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using Panel = System.Windows.Controls.Panel;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DynamicIsland.Windows.Views;

public partial class GraphiteIslandView
{
    private IslandViewModel Vm => (IslandViewModel)DataContext;
    private int _generation;
    private string _panel = "";
    private string[]? _draft;
    private double _origin, _lastFraction;
    private readonly DispatcherTimer _hold = new() {Interval=TimeSpan.FromMilliseconds(460)};
    private bool _fine;
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(1) };
    private static readonly string[] Tools = ["Timer","Workspace","Assistant","Screenshot","Emoji","Settings","Mixer","Sources","Wi-Fi","Battery","Weather","Performance","World clocks","Focus","Dictate","Clipboard","Capture","Calculator","Alarms"];
    internal bool HasDrawer => Drawer?.Visibility == Visibility.Visible;
    internal event Action? DrawerChanged;

    private void InitDashboard()
    {
        Loaded += (_,_) => SyncActions();
        _hold.Tick+=(_,_)=>{
            _hold.Stop();
            if (!SeekTrack.IsMouseCaptured) return;
            _fine=true;
            _origin=Mouse.GetPosition(SeekTrack).X/Math.Max(1,SeekTrack.ActualWidth);
            _fineStart=_lastFraction;
            PaintTime(_fineStart);
        };
        DataContextChanged += (_,e) =>
        {
            if (e.OldValue is IslandViewModel old) System.ComponentModel.PropertyChangedEventManager.RemoveHandler(old, Changed, "");
            if (e.NewValue is IslandViewModel vm) System.ComponentModel.PropertyChangedEventManager.AddHandler(vm, Changed, "");
            SyncActions();
        };
        _refresh.Tick += (_,_) =>
        {
            if (!IsVisible || !HasDrawer) { _refresh.Stop(); return; }
            if (_panel == "Performance") Graphs();
            if (_panel == "Battery") Charge();
            if (_panel == "Meeting" && !Vm.MeetingDue) CloseDrawer();
            if (_panel == "World clocks" && _citySlider != null && !_citySlider.IsMouseCaptureWithin) RefreshCities();
        };
        Unloaded += (_,_) => _refresh.Stop();
    }

    private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IslandViewModel.Media) or nameof(IslandViewModel.ShowMedia))
            SyncActions();
    }

    private Button Tile(string text, Action invoke, double width = 120)
    {
        var label = Label(text);
        var button = new Button { Content = label, Style = (Style)FindResource("Icon"), Width = width, Height = 60,
            Margin = new Thickness(3), Background = Vm.IslandCardBrush, ToolTip = text };
        button.Click += (_,_) => invoke();
        System.Windows.Automation.AutomationProperties.SetName(button,text);
        return button;
    }

    private TextBlock Label(string text) => new() { Text = text, Style = (Style)FindResource("Ink"), FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        TextAlignment = TextAlignment.Center, Margin = new Thickness(7,0,7,0), MaxWidth = 280 };

    private void SyncActions()
    {
        if (DataContext is not IslandViewModel vm) return;
        SyncHeart();
        bool idle = vm.ShowMedia && !vm.Media.HasSession;
        MediaPane.SetCurrentValue(VisibilityProperty, idle || !vm.ShowMedia ? Visibility.Collapsed : Visibility.Visible);
        QuickPanel.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
        if (!idle) { if (_panel == "Edit") CloseDrawer(); return; }
        Actions.Children.Clear();
        var slots = _draft ?? vm.Settings.DashboardActions;
        if (slots is not {Length:4} || slots.Any(a=>!Tools.Contains(a))) slots = Tools[..4];
        foreach (var i in Enumerable.Range(0,4))
        {
            string tool = slots[i];
            var tile = ActionTile(tool, () => Run(tool));
            tile.AllowDrop = _draft != null;
            tile.DragOver += (_,e) => { e.Effects = e.Data.GetDataPresent("Sutra.Action") ? System.Windows.DragDropEffects.Move : System.Windows.DragDropEffects.None; e.Handled=true; };
            tile.Drop += (_,e) =>
            {
                if (_draft == null || e.Data.GetData("Sutra.Action") is not string next || !Tools.Contains(next)) return;
                e.Handled=true;
                var other = Array.IndexOf(_draft,next);
                if (other >= 0) _draft[other] = tool;
                _draft[i] = next;
                EditActions();
            };
            Actions.Children.Add(tile);
        }
    }

    private void Run(string tool)
    {
        if (_draft != null) return;
        var e = new RoutedEventArgs();
        switch(tool)
        {
            case "Settings": Settings_Click(this,e); break;
            case "Timer": Timer_Click(this,e); break;
            case "Workspace": Workspace_Click(this,e); break;
            case "Assistant": Assistant_Click(this,e); break;
            case "Screenshot": Screenshot_Click(this,e); break;
            case "Emoji": Emoji_Click(this,e); break;
            case "Focus": case "Dictate": case "Clipboard": case "Capture": case "Calculator": case "Alarms":
                if (System.Windows.Application.Current is App app) _=app.DashboardToolAsync(tool);
                break;
            default: Open(tool); break;
        }
    }

    private void EditActions_Click(object sender, RoutedEventArgs e)
    {
        Open("Edit");
        if (!HasDrawer) return;
        _draft = Actions.Children.OfType<Button>().Select(b => (string)b.ToolTip).ToArray();
        EditActions();
    }
    private void EditActions()
    {
        SyncActions();
        Strip.Children.Clear();
        Strip.Children.Add(Tile("Done",async () =>
        {
            if (_draft == null) return;
            try { await Vm.SaveActions(_draft); CloseDrawer(); }
            catch { Strip.Children.Insert(0, Label("Couldn’t save")); }
        },68));
        Strip.Children.Add(Label("Drag to a slot"));
        foreach(var tool in Tools.Except(_draft!))
        {
            var item = ActionTile(tool,()=>{});
            item.Width=110;
            item.PreviewMouseMove += (_,args) =>
            {
                if (args.LeftButton == MouseButtonState.Pressed)
                    System.Windows.DragDrop.DoDragDrop(item, new System.Windows.DataObject("Sutra.Action",tool),System.Windows.DragDropEffects.Move);
            };
            Strip.Children.Add(item);
        }
    }

    private void OpenPanel(object sender, MouseButtonEventArgs e) { e.Handled = true; Open((string)((FrameworkElement)sender).Tag); }
    private void Panel_Click(object sender, RoutedEventArgs e) => Open((string)((FrameworkElement)sender).Tag);
    private void Close_Click(object sender, RoutedEventArgs e) => CloseDrawer();
    internal void CloseDrawer()
    {
        if (!HasDrawer && InlinePanel.Visibility!=Visibility.Visible) return;
        InlinePanel.Visibility=Visibility.Collapsed;
        InlineRows.Children.Clear();
        MediaPane.IsHitTestVisible=QuickPanel.IsHitTestVisible=SystemPane.IsHitTestVisible=true;
        ++_generation;
        _refresh.Stop();
        Drawer.Visibility = Visibility.Collapsed;
        Strip.Children.Clear();
        _citySlider = null;
        _metric = null;
        _panel = "";
        if (_draft != null) { _draft = null; SyncActions(); }
        DrawerChanged?.Invoke();
    }

    internal async void Open(string panel)
    {
        bool toggle = _panel == panel;
        CloseDrawer();
        if (toggle || DataContext is not IslandViewModel vm) return;
        int generation = ++_generation;
        _panel = panel;
        if (panel is "Sources" or "Up next" or "Mixer" or "Outputs")
        {
            InlinePanel.SetValue(Grid.ColumnProperty,panel is "Mixer" or "Outputs" ? 1 : 0);
            InlinePanel.Visibility=Visibility.Visible;
            InlineTitle.Text=panel;
            SystemPane.IsHitTestVisible=Grid.GetColumn(InlinePanel)==0;
            MediaPane.IsHitTestVisible=QuickPanel.IsHitTestVisible=Grid.GetColumn(InlinePanel)!=0;
            try { await ShowInline(panel,generation); }
            catch { if(generation==_generation) InlineRows.Children.Add(Label(panel+" unavailable")); }
            return;
        }
        Drawer.Visibility = Visibility.Visible;
        DrawerChanged?.Invoke();
        try
        {
            switch(panel)
            {
                case "Weather":
                    Strip.Children.Add(Label(vm.ShowWeather ? vm.WeatherCityText : "Configure weather in Settings"));
                    if (vm.WeatherRange.Length>0) Strip.Children.Add(Label(vm.WeatherRange));
                    for(int i=0;i<vm.HourlyWeather.Count;i++)
                    {
                        var box=new StackPanel();
                        if (vm.HourGlyphs.Count>i) box.Children.Add(new TextBlock { Text=vm.HourGlyphs[i], FontFamily=new("Segoe Fluent Icons"), Foreground=vm.AccentBrush, FontSize=19,TextAlignment=TextAlignment.Center });
                        box.Children.Add(Label(vm.HourlyWeather[i]));
                        Strip.Children.Add(box);
                    }
                    if (vm.Media.PlaybackState==Models.MediaPlaybackState.Paused && vm.Media.CanPlayPause)
                        Strip.Children.Insert(1,Tile("Continue listening",()=>vm.PlayPauseCommand.Execute(null),154));
                    if (vm.ShowWeather && vm.HourlyWeather.Count == 0) Strip.Children.Add(Label("Hourly forecast unavailable"));
                    break;
                case "Performance": Graphs(); _refresh.Start(); break;
                case "Battery": Charge(); _refresh.Start(); break;
                case "Meeting":
                    Strip.Children.Add(Label(vm.MeetingTitle));
                    Strip.Children.Add(Label(vm.MeetingWhen));
                    if (vm.HasMeetingJoin) Strip.Children.Add(Tile("Join meeting",()=> vm.OpenMeetingCommand.Execute(null)));
                    _refresh.Start();
                    break;
                case "World clocks":
                    _citySlider = new Slider { Minimum=-720, Maximum=720, TickFrequency=15, IsSnapToTickEnabled=true, Width=172, VerticalAlignment=VerticalAlignment.Center };
                    _citySlider.ValueChanged += (_,_) => RefreshCities();
                    Strip.Children.Add(_citySlider);
                    Strip.Children.Add(Tile("Now",()=> { if (_citySlider != null) _citySlider.Value=0; },64));
                    RefreshCities();
                    _refresh.Start();
                    break;
                case "Wi-Fi":
                    Strip.Children.Add(Tile("Wi-Fi settings",()=> { try { Process.Start(new ProcessStartInfo("ms-settings:network-wifi"){UseShellExecute=true}); } catch { } }));
                    var status = Label("Reading profiles…");
                    Strip.Children.Add(status);
                    var profiles = await Task.Run(SavedWifi.Profiles);
                    if (generation != _generation) return;
                    status.Text = profiles.Count == 0 ? "No saved networks" : "Saved networks";
                    foreach(var network in profiles)
                    {
                        var entry = Tile(network.Name + (network.Connected ? "\nConnected" : ""),async () =>
                        {
                            Strip.IsEnabled = false;
                            status.Text = "Connecting…";
                            try
                            {
                                var ok = await Task.Run(network.ConnectAsync);
                                if (generation != _generation) return;
                                if (ok) { CloseDrawer(); Open("Wi-Fi"); }
                                else status.Text = "Connection unconfirmed";
                            }
                            catch { status.Text = "Connection failed"; }
                            finally { Strip.IsEnabled = true; }
                        },145);
                        entry.IsEnabled = !network.Connected;
                        Strip.Children.Add(entry);
                    }
                    break;
            }
        }
        catch { if (generation == _generation) Strip.Children.Add(Label($"{panel} unavailable")); }
    }

    private async void SetSession(SessionMixer session, int? level, bool? mute, int revision)
    {
        try
        {
            var result = await Task.Run(()=> SessionMixer.Read(session.Id,level,mute));
            if (revision == _generation && result.Count == 0) InlineRows.Children.Insert(0,Label("Session ended"));
        }
        catch { if (revision == _generation) InlineRows.Children.Insert(0,Label("Couldn’t adjust volume")); }
    }
    private void Level(string name,int percent,Action<int> commit)
    {
        var title = Label($"{name} · {percent}%");
        var slider = new Slider { Style=(Style)FindResource("AudioRail"), Maximum=100, Value=percent, Margin=new Thickness(8,6,8,0), IsMoveToPointEnabled=true };
        var box = new StackPanel { Margin=new Thickness(7,8,7,2) };
        slider.ValueChanged += (_,_) =>
        {
            title.Text = $"{name} · {slider.Value:0}%";
            if (!slider.IsMouseCaptureWithin && Mouse.LeftButton != MouseButtonState.Pressed) commit((int)Math.Round(slider.Value));
        };
        slider.LostMouseCapture += (_,_) => commit((int)Math.Round(slider.Value));
        slider.PreviewMouseLeftButtonUp += (_,_) => { if (!slider.IsMouseCaptureWithin) commit((int)Math.Round(slider.Value)); };
        box.Children.Add(title); box.Children.Add(slider); InlineRows.Children.Add(box);
    }

    private int? _metric;
    private void Graphs()
    {
        Strip.Children.Clear();
        string[] captions = ["CPU  " + Vm.CpuText, "Memory  " + Vm.RamText, "Network  " + Vm.NetText];
        for (int index=0; index<3; index++)
        {
            if (_metric != null && _metric != index) { var other=index; Strip.Children.Add(Tile(captions[other],()=>{_metric=other;Graphs();},128));continue; }
            int selected = index;
            double width = _metric == null ? 164 : 443;
            var button = Tile(captions[index],()=> { _metric = _metric == selected ? null : selected; Graphs(); },width+24);
            var box = new StackPanel();
            box.Children.Add(Label(captions[index]));
            var now = Environment.TickCount64;
            var data = Vm.Performance.Where(p=>now-p.At<=30000).Select(p=>(p.At,Value: index switch
            {
                0 => p.Stats.CpuPercent, 1 => p.Stats.RamPercent, _ => p.Stats.NetBytesPerSec
            })).ToArray();
            var peak = index == 2 ? Math.Max(1,data.Select(d=>d.Value).DefaultIfEmpty().Max()) : 100;
            box.Children.Add(new System.Windows.Shapes.Polyline { Width=width, Height=31, Stroke=Vm.AccentBrush, StrokeThickness=1.8,
                Points=new PointCollection(data.Select(d => new Point(width*(1-(now-d.At)/30000d),29-27*Math.Clamp(d.Value/peak,0,1)))) });
            button.Content = box;
            Strip.Children.Add(button);
        }
        if (_metric!=null) Strip.Children.Add(Tile("Grid",()=>{_metric=null;Graphs();},72));
        Strip.Children.Add(Label("30 s"));
    }

    private void Charge()
    {
        Strip.Children.Clear();
        void Add(string name, int? level, bool charging)
        {
            if (level == null) return;
            var ring = new Grid { Width=56, Height=56 };
            ring.Children.Add(new System.Windows.Shapes.Ellipse { Stroke=Vm.IslandCardBrush, StrokeThickness=4 });
            ring.Children.Add(new System.Windows.Shapes.Ellipse { Stroke=Vm.AccentBrush, StrokeThickness=4,
                StrokeDashArray=new DoubleCollection { Math.PI*52/4*Math.Clamp(level.Value,0,100)/100d, 60 },
                RenderTransformOrigin=new Point(.5,.5), RenderTransform=new RotateTransform(-90) });
            ring.Children.Add(Label($"{level}%"));
            Strip.Children.Add(ring);
            Strip.Children.Add(Label(name + (charging ? "\nCharging" : "")));
        }
        if (Vm.ShowBattery) Add(!Vm.IsCharging && Vm.Battery.MinutesRemaining>0 ? "PC\n"+Vm.BatteryTimeText : "PC", Vm.Battery.Percentage, Vm.IsCharging);
        if (Vm.ShowAirPods)
        {
            Strip.Children.Add(Label(Vm.AirPodsName));
            var air = Vm.AirPods;
            Add("Left",air.LeftBatteryPercent,air.LeftCharging);
            Add("Right",air.RightBatteryPercent,air.RightCharging);
            Add("Case",air.CaseBatteryPercent,air.CaseCharging);
        }
        if (Strip.Children.Count == 0) Strip.Children.Add(Label("No battery readings available"));
    }

    private Slider? _citySlider;
    private readonly Dictionary<(string,int),double> _hands=new();
    private void RefreshCities()
    {
        if (_citySlider == null) return;
        while (Strip.Children.Count>2) Strip.Children.RemoveAt(2);
        foreach (var (label, time) in Vm.Cities((int)_citySlider.Value))
        {
            var clock = new Grid { Width=48, Height=48 };
            var night = time.Hour < 6 || time.Hour >= 18;
            clock.Children.Add(new System.Windows.Shapes.Ellipse { Fill=night ? System.Windows.Media.Brushes.MidnightBlue : System.Windows.Media.Brushes.WhiteSmoke });
            void Hand(int length, double angle)
            {
                var rotation=new RotateTransform(angle,24,24);
                if (!Vm.IsReducedMotion && _hands.TryGetValue((label,length),out var previous) && previous!=angle)
                {
                    var delta=Math.IEEERemainder(angle-previous,360);
                    rotation.BeginAnimation(RotateTransform.AngleProperty,new System.Windows.Media.Animation.DoubleAnimation(
                        angle-delta,angle,TimeSpan.FromMilliseconds(150)));
                }
                _hands[(label,length)]=angle;
                clock.Children.Add(new System.Windows.Shapes.Line
                {
                    Stroke=night? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Black,
                    StrokeThickness=2, X1=24,Y1=24,X2=24,Y2=24-length,RenderTransform=rotation
                });
            }
            Hand(12,time.Hour*30+time.Minute*.5); Hand(18,time.Minute*6);
            Strip.Children.Add(clock);
            var day=(time.Date-DateTime.Now.Date).Days;
            var offset=day switch { -1=>"Yesterday",0=>"Today",1=>"Tomorrow",_=>time.ToString("ddd") };
            Strip.Children.Add(Label($"{label}\n{offset}  {time:HH:mm}"));
        }
        if (Strip.Children.Count==2) Strip.Children.Add(Label("Add cities in Settings"));
    }

    private readonly System.Windows.Controls.ToolTip _timestamp = new() { Placement=System.Windows.Controls.Primitives.PlacementMode.Relative };
    private double _fineStart;
    private double Fraction(MouseEventArgs e)
    {
        var relative=e.GetPosition(SeekTrack).X/Math.Max(1,SeekTrack.ActualWidth);
        return Math.Clamp(_fine ? _fineStart+(relative-_origin)/5 : relative,0,1);
    }
    private void SeekStart(object sender,MouseButtonEventArgs e)
    {
        if (!Vm.CanSeek || !SeekTrack.CaptureMouse()) return;
        _fine=false;
        _hold.Start();
        _origin=Fraction(e);
        SeekFill.Height=9;
        _timestamp.PlacementTarget=SeekTrack;
        SeekMove(sender,e);
        _timestamp.IsOpen=true;
        e.Handled=true;
    }
    private void SeekMove(object sender,MouseEventArgs e)
    {
        if (!SeekTrack.IsMouseCaptured) return;
        PaintTime(Fraction(e));
        e.Handled=true;
    }
    private void PaintTime(double f)
    {
        _lastFraction=f;
        var time=Vm.Media.Duration*f;
        _timestamp.Content=(_fine ? "╷┊┊┊┃┊┊┊╷   ⅕×   " : "")+time.ToString(time.TotalHours>=1?@"h\:mm\:ss":@"mm\:ss");
        _timestamp.HorizontalOffset=f*SeekTrack.ActualWidth-20;
        _timestamp.VerticalOffset=-34;
        SeekFill.SetCurrentValue(System.Windows.Controls.Primitives.RangeBase.ValueProperty,f*100);
    }
    private void SeekLost(object sender,MouseEventArgs e)
    {
        _hold.Stop();
        _fine=false;
        _timestamp.IsOpen=false;
        SeekFill.Height=4;
        SeekFill.GetBindingExpression(System.Windows.Controls.Primitives.RangeBase.ValueProperty)?.UpdateTarget();
    }
    private void SeekEnd(object sender,MouseButtonEventArgs e)
    {
        if (!SeekTrack.IsMouseCaptured) return;
        var f=Fraction(e);
        SeekTrack.ReleaseMouseCapture();
        if (Vm.CanSeek) Vm.SeekCommand.Execute(f);
        e.Handled=true;
    }
}
