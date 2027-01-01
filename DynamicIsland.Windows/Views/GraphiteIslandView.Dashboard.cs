using Brushes=System.Windows.Media.Brushes;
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
    internal bool ClockComparison => HasDrawer && _panel=="World clocks";
    internal bool ReplacesAccessories => HasDrawer && _panel is "World clocks" or "Battery" or "Weather";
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
            if (_panel == "Up next" && InlinePanel.IsVisible)
            {
                if (!InlinePanel.IsMouseCaptureWithin) RefreshQueue();
                return;
            }
            if (_panel=="Mixer" && InlinePanel.IsVisible)
            {
                if (!InlineRows.IsMouseCaptureWithin) RefreshMixer(_generation);
                return;
            }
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

    private static FrameworkElement ForecastIcon(string condition, System.Windows.Media.Brush ink)
    {
        const string cloud = "M6,16 A4,4 0 0 1 6,8 A6,6 0 0 1 17,9 A3.5,3.5 0 0 1 18,16 Z ";
        var path = condition switch
        {
            "Clear" => "M7,12 A5,5 0 1 1 17,12 A5,5 0 1 1 7,12 M12,1 V4 M12,20 V23 M1,12 H4 M20,12 H23 M4,4 L6,6 M18,18 L20,20 M20,4 L18,6 M4,20 L6,18",
            "Rain" or "Drizzle" => cloud+"M8,19 l-1,3 M13,19 l-1,3 M18,19 l-1,3",
            "Storm" => cloud+"M13,14 L10,19 H14 L11,23",
            "Snow" => cloud+"M7,19 v1 M12,21 v1 M17,19 v1",
            "Fog" => cloud+"M4,19 H19 M7,22 H16",
            "Partly cloudy" => cloud+"M12,4 A5,5 0 0 1 21,9",
            _ => cloud
        };
        var icon = new System.Windows.Shapes.Path { Data=Geometry.Parse(path), Stroke=ink, StrokeThickness=1.7,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round,
            Width=25, Height=24, Stretch=Stretch.Uniform, Margin=new Thickness(0,6,0,6), HorizontalAlignment=HorizontalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(icon, condition);
        return icon;
    }

    private TextBlock Label(string text) => new() { Text = text, Style = (Style)FindResource("Ink"), FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        TextAlignment = TextAlignment.Center, Margin = new Thickness(7,0,7,0), MaxWidth = 280 };

    private void SyncActions()
    {
        if (DataContext is not IslandViewModel vm) return;
        SyncHeart();
        bool idle = vm.ShowMedia && !vm.Media.HasSession;
        // Both panes occupy the same cell. A second Visibility binding used to
        // restore the empty player after an unrelated settings notification.
        MediaPane.Visibility = vm.ShowMedia && !idle ? Visibility.Visible : Visibility.Collapsed;
        ActionsTitle.Text = _draft == null ? "Quick actions" : "Choose a slot to replace";
        QuickPanel.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
        if (!idle) { if (_panel == "Edit") CloseDrawer(); return; }
        Actions.Children.Clear();
        var slots = _draft ?? vm.Settings.DashboardActions;
        if (slots is not {Length:4} || slots.Any(a=>!Tools.Contains(a))) slots = Tools[..4];
        foreach (var i in Enumerable.Range(0,4))
        {
            string tool = slots[i];
            var tile = ActionTile(tool, () => {
                if (_draft == null) { Run(tool); return; }
                _editSlot = i;
                EditActions();
            });
            if (_draft != null && _editSlot == i)
            {
                tile.Background = vm.AccentSoftBrush;
                ActionsTitle.Text = "Replace " + tool;
            }
            if (_draft != null)
            {
                tile.ToolTip = tool + " · Ctrl + ← / → to move";
                tile.PreviewKeyDown += (_, e) =>
                {
                    if (_draft == null || Keyboard.Modifiers != ModifierKeys.Control ||
                        e.Key is not (Key.Left or Key.Right)) return;
                    e.Handled = true;
                    int next = i + (e.Key == Key.Left ? -1 : 1);
                    if (next < 0 || next >= _draft.Length) return;
                    (_draft[next], _draft[i]) = (_draft[i], _draft[next]);
                    _editSlot = next;
                    EditActions();
                    Actions.Children[next].Focus();
                };
            }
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

    private void MasterInput(object sender,RoutedPropertyChangedEventArgs<double> args)
    {
        if (sender is Slider {IsMouseCaptureWithin:true} && DataContext is IslandViewModel vm)
            vm.MasterLevel((int)Math.Round(args.NewValue));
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
        _editPage = _editSlot = 0;
        _draft = Actions.Children.OfType<Button>().Select(b => (string)b.ToolTip).ToArray();
        EditActions();
    }
    private void EditActions()
    {
        SyncActions();
        Strip.Children.Clear();
        EditorDone.Visibility = Visibility.Visible;
        foreach(var tool in Tools.Except(_draft!))
        {
            var item = ActionTile(tool,()=>{
                if (_draft == null || _editSlot >= _draft.Length) return;
                _draft[_editSlot] = tool;
                EditActions();
            });
            item.Width = 104;
            item.Height = 64;
            item.PreviewMouseMove += (_,args) =>
            {
                if (args.LeftButton == MouseButtonState.Pressed)
                    System.Windows.DragDrop.DoDragDrop(item, new System.Windows.DataObject("Sutra.Action",tool),System.Windows.DragDropEffects.Move);
            };
            Strip.Children.Add(item);
        }
        FitEditorPage();
    }

    private int _editPage;
    private void StripSizeChanged(object sender, System.Windows.SizeChangedEventArgs args) => FitEditorPage();
    private void FitEditorPage()
    {
        if (_draft==null || Strip.Children.Count==0) return;
        StripBack.Visibility=StripForward.Visibility=Visibility.Visible;
        if(ControlStrip.ActualWidth<1) return;
        int count=Strip.Children.Count;
        int perPage=Math.Max(1,(int)(ControlStrip.ActualWidth/111));
        _editPage=Math.Clamp(_editPage,0,(count-1)/perPage);
        var first=_editPage*perPage;
        for(int i=0;i<count;i++)
        {
            var item=(Button)Strip.Children[i];
            item.Width=Math.Max(1,Math.Floor(ControlStrip.ActualWidth/perPage)-8);
            item.Visibility=i>=first && i<first+perPage?Visibility.Visible:Visibility.Collapsed;
        }
        StripBack.IsEnabled=first>0;
        StripForward.IsEnabled=first+perPage<count;
    }

    private int _editSlot;
    private async void SaveActions_Click(object sender, RoutedEventArgs e)
    {
        if (_draft is not { } draft) return;
        try { await Vm.SaveActions(draft); if (_draft == draft) CloseDrawer(); }
        catch { ActionsTitle.Text = "Couldn’t save actions"; }
    }
    private void ControlsScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource != ControlStrip || _draft!=null) return;
        var scroller = ControlStrip;
        // Check the available width before adding both buttons so a resize
        // cannot leave two inactive arrows attached to a row that now fits.
        var full = scroller.ViewportWidth + StripBack.ActualWidth + StripForward.ActualWidth;
        var arrows = scroller.ExtentWidth > full + 1;
        StripBack.Visibility = StripForward.Visibility = arrows ? Visibility.Visible : Visibility.Collapsed;
        StripBack.IsEnabled = scroller.HorizontalOffset > .5;
        StripForward.IsEnabled = scroller.HorizontalOffset < scroller.ScrollableWidth - .5;
    }
    private void ScrollActions(object sender, RoutedEventArgs e)
    {
        if (_draft!=null) { _editPage+=sender==StripForward?1:-1; FitEditorPage(); return; }
        var step = Math.Max(112, ControlStrip.ViewportWidth - 64);
        ControlStrip.ScrollToHorizontalOffset(ControlStrip.HorizontalOffset + (sender == StripForward ? step : -step));
    }
    private void ControlsWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (_draft!=null) { _editPage-=Math.Sign(e.Delta); FitEditorPage(); e.Handled=true; return; }
        if (ControlStrip.ScrollableWidth <= 0) return;
        ControlStrip.ScrollToHorizontalOffset(ControlStrip.HorizontalOffset - Math.Sign(e.Delta)*112);
        e.Handled = true;
    }

    private void OpenPanel(object sender, MouseButtonEventArgs e) { e.Handled = true; Open((string)((FrameworkElement)sender).Tag); }
    private void Panel_Click(object sender, RoutedEventArgs e) => Open((string)((FrameworkElement)sender).Tag);
    private void Close_Click(object sender, RoutedEventArgs e) => CloseDrawer();
    private Border? _compactHost;
    private Grid? _inlineHome;
    internal void OpenCompactAudio(Border host,string panel="Mixer")
    {
        CloseDrawer();
        _inlineHome=(Grid)InlinePanel.Parent;
        _inlineHome.Children.Remove(InlinePanel);
        host.Child=InlinePanel;
        _compactHost=host;
        host.Visibility=Visibility.Visible;
        Open(panel);
    }

    internal void CloseDrawer()
    {
        if (!HasDrawer && InlinePanel.Visibility!=Visibility.Visible) return;
        if(_compactHost is { } host)
        {
            host.Child=null;
            host.Visibility=Visibility.Collapsed;
            _inlineHome!.Children.Add(InlinePanel);
            _compactHost=null;
        }
        QueueTools.Visibility=Visibility.Collapsed;
        _queueSources = [];
        _queuedItems = [];
        InlinePanel.VerticalAlignment = VerticalAlignment.Stretch;
        InlineScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        InlinePanel.Visibility=Visibility.Collapsed;
        InlineRows.Children.Clear();
        MediaPane.IsHitTestVisible=QuickPanel.IsHitTestVisible=SystemPane.IsHitTestVisible=true;
        MediaPane.Opacity=QuickPanel.Opacity=SystemPane.Opacity=1;
        _master=null;
        _levels.Clear();
        ++_generation;
        _refresh.Stop();
        EditorDone.Visibility = StripBack.Visibility = StripForward.Visibility = Visibility.Collapsed;
        ControlStrip.ScrollToLeftEnd();
        Drawer.Visibility = Visibility.Collapsed;
        PlayerGrid.Visibility=Visibility.Visible;
        Strip.Children.Clear();
        _citySlider = null;
        _cities=new(){Orientation=Orientation.Horizontal};
        _offsetLabel=new(){Width=70,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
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
        PlayerGrid.Visibility=panel=="World clocks" ? Visibility.Collapsed : Visibility.Visible;
        Drawer.Height = panel switch { "World clocks"=>244, "Performance"=>144, "Weather"=>118, _=>96 };
        InlinePanel.MinHeight=_compactHost==null ? 162 : 0;
        if (panel is "Sources" or "Up next" or "Mixer" or "Outputs")
        {
            InlinePanel.SetValue(Grid.ColumnProperty,panel is "Mixer" or "Outputs" ? 1 : 0);
            InlinePanel.Visibility=Visibility.Visible;
            InlineTitle.Text=panel;
            InlineScroll.ScrollToTop();
            bool audio = panel is "Mixer" or "Outputs";
            AudioTabs.Visibility=audio ? Visibility.Visible : Visibility.Collapsed;
            InlineTitle.Visibility=audio ? Visibility.Collapsed : Visibility.Visible;
            var selected = Vm.AccentSoftBrush;
            MixerTab.Background=panel=="Mixer" ? selected : Brushes.Transparent;
            OutputTab.Background=panel=="Outputs" ? selected : Brushes.Transparent;
            // Keep the original pane measured for a stable transition. Never paint
            // it through the rounded corners of the inline surface.
            if (_compactHost==null)
            {
                SystemPane.Opacity=audio ? 0 : 1;
                MediaPane.Opacity=QuickPanel.Opacity=audio ? 1 : 0;
            }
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
                    var summary = new StackPanel { MaxWidth = 162, Margin = new Thickness(6,0,14,0) };
                    var city = Label(vm.ShowWeather ? vm.WeatherCityText : "Set up weather");
                    city.FontSize = 17;
                    city.FontWeight = FontWeights.SemiBold;
                    city.TextTrimming = TextTrimming.CharacterEllipsis;
                    summary.Children.Add(city);
                    if (vm.WeatherRange.Length > 0) summary.Children.Add(Label(vm.WeatherRange));
                    if (vm.Media.PlaybackState == Models.MediaPlaybackState.Paused && vm.Media.CanPlayPause)
                        summary.Children.Add(Tile("Continue listening", () => vm.PlayPauseCommand.Execute(null), 150));
                    Strip.Children.Add(summary);
                    for (int i = 0; i < vm.HourlyWeather.Count; i++)
                    {
                        var parts = vm.HourlyWeather[i].Split('\n', 2);
                        var split = parts[0].LastIndexOf(' ');
                        var box = new StackPanel { Width=86, ToolTip=vm.HourlyWeather[i] };
                        box.Children.Add(new TextBlock { Text=split > 0 ? parts[0][..split].Trim() : "", FontSize=13,
                            Foreground=vm.SecondaryTextBrush, TextAlignment=TextAlignment.Center });
                        box.Children.Add(ForecastIcon(parts.Length > 1 ? parts[1] : vm.WeatherDescText, vm.PrimaryTextBrush));
                        box.Children.Add(new TextBlock { Text=parts[0][(split+1)..], FontSize=17, FontWeight=FontWeights.SemiBold,
                            Foreground=vm.PrimaryTextBrush, TextAlignment=TextAlignment.Center });
                        Strip.Children.Add(box);
                    }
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
                    _citySlider = new Slider { Style=(Style)FindResource("AudioRail"), Minimum=-720, Maximum=720, TickFrequency=15, IsSnapToTickEnabled=true, Width=172, VerticalAlignment=VerticalAlignment.Center };
                    _citySlider.ValueChanged += (_,_) => RefreshCities();
                    _citySlider.Width=282;
                    _citySlider.SetValue(System.Windows.Automation.AutomationProperties.NameProperty,"Compare local times in minutes");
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
            if (revision == _generation && result.Count > 0) RefreshMixer(revision);
            if (revision == _generation && result.Count == 0) InlineRows.Children.Insert(0,Label("Session ended"));
        }
        catch { if (revision == _generation) InlineRows.Children.Insert(0,Label("Couldn’t adjust volume")); }
    }
    private Slider Level(string name,int percent,Action<int> commit,Button? mute=null)
    {
        var row=new DockPanel {Height=39, Margin=new Thickness(0,1,0,1)};
        var caption=Label(name);
        caption.Width=78;
        caption.ToolTip=name;
        caption.TextAlignment=TextAlignment.Left;
        caption.Margin=new Thickness(4,0,6,0);
        var value=Label($"{percent}%");
        value.Width=40;
        value.TextAlignment=TextAlignment.Right;
        value.Margin=new Thickness(3,0,0,0);
        var slider=new Slider { Style=(Style)FindResource("AudioRail"), Maximum=100, Value=percent,
            Height=32, Margin=new Thickness(0,0,2,0), IsMoveToPointEnabled=true };
        System.Windows.Automation.AutomationProperties.SetName(slider,name+" volume");
        int sent=percent;
        void Submit()
        {
            int target=(int)Math.Round(slider.Value);
            if (_syncingLevels || target==sent) return;
            sent=target;
            commit(target);
        }
        slider.ValueChanged += (_,_) =>
        {
            value.Text=$"{slider.Value:0}%";
            if (_syncingLevels) sent=(int)Math.Round(slider.Value);
            else if (mute==null || !slider.IsMouseCaptureWithin && Mouse.LeftButton!=MouseButtonState.Pressed) Submit();
        };
        slider.LostMouseCapture += (_,_) => Submit();
        slider.PreviewMouseLeftButtonUp += (_,_) => Submit();
        if (mute!=null)
        {
            mute.Width=30;
            mute.Height=30;
            mute.Margin=new Thickness(3,0,0,0);
            DockPanel.SetDock(mute,Dock.Right);
            row.Children.Add(mute);
        }
        DockPanel.SetDock(value,Dock.Right);
        row.Children.Add(value);
        row.Children.Add(caption);
        row.Children.Add(slider);
        InlineRows.Children.Add(row);
        return slider;
    }

    private int? _metric;
    private void Graphs()
    {
        Strip.Children.Clear();
        string[] captions = ["CPU  " + Vm.CpuText, "Memory  " + Vm.RamText, "Network  " + Vm.NetText];
        if (_metric != null)
        {
            var metrics=new StackPanel();
            for(int i=0;i<3;i++)
            {
                int metric=i;
                var pick=Tile(captions[i],()=>{_metric=metric;Graphs();},146);
                pick.Height=30;
                if(_metric==i)pick.Background=Vm.AccentSoftBrush;
                metrics.Children.Add(pick);
            }
            Strip.Children.Add(metrics);
        }
        for (int index=0; index<3; index++)
        {
            if (_metric != null && _metric != index) continue;
            int selected = index;
            double width = _metric == null ? Math.Clamp((ActualWidth-265)/3,130,245) : Math.Clamp(ActualWidth-420,245,540);
            var button = Tile(captions[index],()=> { _metric = _metric == selected ? null : selected; Graphs(); },width+24);
            var box = new StackPanel();
            var heading=new DockPanel();
            if(_metric!=null)
            {
                var end=Label("Now");DockPanel.SetDock(end,Dock.Right);
                heading.Children.Add(end);heading.Children.Add(Label("−30 s"));
            }
            var caption = Label(captions[index]);
            caption.FontSize = 15;
            caption.FontWeight = FontWeights.SemiBold;
            heading.Children.Add(caption);
            box.Children.Add(heading);
            var now = Environment.TickCount64;
            var data = Vm.Performance.Where(p=>now-p.At<=30000).Select(p=>(p.At,Value: index switch
            {
                0 => p.Stats.CpuPercent, 1 => p.Stats.RamPercent, _ => p.Stats.NetBytesPerSec
            })).ToArray();
            var peak = index == 2 ? Math.Max(1,data.Select(d=>d.Value).DefaultIfEmpty().Max()) : 100;
            box.Children.Add(new System.Windows.Shapes.Polyline { Width=width, Height=64, Stroke=Vm.AccentBrush, StrokeThickness=1.8,
                Points=new PointCollection(data.Select(d => new Point(width*(1-(now-d.At)/30000d),62-60*Math.Clamp(d.Value/peak,0,1)))) });
            button.Height=104;
            button.Content = box;
            Strip.Children.Add(button);
        }
        if (_metric!=null) Strip.Children.Add(Tile("Grid",()=>{_metric=null;Graphs();},72));
        if (_metric==null) Strip.Children.Add(Label("30 s"));
    }

    private void Charge()
    {
        Strip.Children.Clear();
        void Add(string name, int? level, bool charging)
        {
            if (level == null) return;
            var ring = new Grid { Width=64, Height=64 };
            ring.Children.Add(new System.Windows.Shapes.Ellipse { Stroke=Vm.IslandCardBrush, StrokeThickness=4 });
            ring.Children.Add(new System.Windows.Shapes.Ellipse { Stroke=Vm.AccentBrush, StrokeThickness=4,
                StrokeDashArray=new DoubleCollection { Math.PI*60/4*Math.Clamp(level.Value,0,100)/100d, 60 },
                RenderTransformOrigin=new Point(.5,.5), RenderTransform=new RotateTransform(-90) });
            var value = Label($"{level}%");
            value.FontSize = 15;
            value.FontWeight = FontWeights.SemiBold;
            ring.Children.Add(value);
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

    private StackPanel _cities=new(){Orientation=Orientation.Horizontal};
    private TextBlock _offsetLabel=new(){Width=70,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    private Slider? _citySlider;
    private readonly Dictionary<(string,int),double> _hands=new();
    private void RefreshCities()
    {
        if (_citySlider == null) return;
        if(_cities.Parent==null)
        {
            var column=new StackPanel();
            _cities.HorizontalAlignment=HorizontalAlignment.Center;
            column.Children.Add(_cities);
            var controls=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            controls.Children.Add(_citySlider);
            controls.Children.Add(_offsetLabel);
            var now=Tile("Now",()=>{if(_citySlider!=null) _citySlider.Value=0;},72);
            now.Height=34; controls.Children.Add(now);column.Children.Add(controls);
            Strip.Children.Add(column);
        }
        _cities.Children.Clear();
        int shift=(int)_citySlider.Value;
        _offsetLabel.Text=shift==0 ? "Live" : (shift<0?"−":"+")+TimeSpan.FromMinutes(Math.Abs(shift)).ToString(@"hh\:mm");
        _offsetLabel.Foreground=Vm.AccentBrush;
        foreach (var (label, time) in Vm.Cities((int)_citySlider.Value))
        {
            var clock = new Grid { Width=48, Height=48,LayoutTransform=new ScaleTransform(2.4,2.4) };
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
            var city=new StackPanel{MinWidth=186,Margin=new Thickness(0,2,0,12)};city.Children.Add(clock);
            var day=(time.Date-DateTime.Now.Date).Days;
            var offset=day switch { -1=>"Yesterday",0=>"Today",1=>"Tomorrow",_=>time.ToString("ddd") };
            var cityName = Label($"{label}\n{offset}  {time:HH:mm}");
            cityName.FontSize = 15;
            city.Children.Add(cityName);
            _cities.Children.Add(city);
        }
        if (_cities.Children.Count==0) _cities.Children.Add(Label("Add cities in Settings"));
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
        string Stamp(TimeSpan t)=>t.ToString(Vm.Media.Duration.TotalHours>=1?@"h\:mm\:ss":@"mm\:ss");
        var pointer= Math.Clamp(Mouse.GetPosition(SeekTrack).X,0,SeekTrack.ActualWidth);
        if(_fine)
        {
            var ruler=new Canvas{Width=270,Height=65,ClipToBounds=true};
            var scale=Vm.Media.Duration.TotalSeconds/Math.Max(1,5*SeekTrack.ActualWidth);
            double step=new double[]{.1,.2,.5,1,2,5,10,15,30,60,120,300,600,1800,3600}.FirstOrDefault(x=>x>=scale*17,3600);
            double center=time.TotalSeconds/step;
            for(int tick=(int)center-10; tick<=center+10; tick++)
            {
                if(tick<0 || tick*step>Vm.Media.Duration.TotalSeconds) continue;
                double x=135+(tick-center)*step/Math.Max(.000001,scale);
                ruler.Children.Add(new System.Windows.Shapes.Line{X1=x,X2=x,Y1=tick%5==0?19:25,Y2=33,Stroke=Brushes.White});
                if(tick%5!=0)continue;
                var label=Label(Stamp(TimeSpan.FromSeconds(tick*step)));label.FontSize=15;label.Width=76;label.Margin=new Thickness(0);
                Canvas.SetLeft(label,x-38);ruler.Children.Add(label);
            }
            ruler.Children.Add(new System.Windows.Shapes.Line{X1=135,X2=135,Y1=15,Y2=37,Stroke=Vm.AccentBrush,StrokeThickness=3});
            var readout=Label(Stamp(time)+"   ·   ⅕×");readout.FontSize=16;readout.FontWeight=FontWeights.SemiBold;readout.Width=270;readout.Margin=new Thickness(0);
            Canvas.SetTop(readout,39);ruler.Children.Add(readout);
            _timestamp.IsOpen=false;
            var xInPane=SeekTrack.TranslatePoint(new System.Windows.Point(pointer,0), MediaPane).X;
            FineSeek.Margin=new Thickness(Math.Clamp(xInPane-142,0,Math.Max(0,MediaPane.ActualWidth-284)),0,0,0);
            TrackDetails.Opacity=MediaArtwork.Opacity=0;
            FineSeek.Child=ruler;
            FineSeek.Visibility=Visibility.Visible;
        }
        else { _timestamp.Background=Brushes.Black;_timestamp.Foreground=Brushes.White;_timestamp.Content=Stamp(time); }
        _timestamp.HorizontalOffset=pointer-(_fine?140:25);
        _timestamp.VerticalOffset=_fine?-85:-34;
        SeekFill.SetCurrentValue(System.Windows.Controls.Primitives.RangeBase.ValueProperty,f*100);
    }
    private void SeekLost(object sender,MouseEventArgs e)
    {
        _hold.Stop();
        _fine=false;
        TrackDetails.Opacity=MediaArtwork.Opacity=1;
        FineSeek.Visibility=Visibility.Collapsed;
        FineSeek.Child=null;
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
