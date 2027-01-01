using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using Brushes = System.Windows.Media.Brushes;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace DynamicIsland.Windows.Views;

public partial class CommandPaletteWindow
{
    private readonly WindowsLauncher _launcher = new();
    private readonly List<(string Expression,string Value)> _answers = [];
    private List<string>? _pinDraft;
    private List<string> Pins => _pinDraft ?? _viewModel.Pins;
    private (string Expression,string Value)? _pendingAnswer;
    private bool _editingPins, _appsMode, _startingApp;
    private string? _swapPin;
    private int _generation, _appIndex, _page;
    private WindowsAppEntry[] _matches = [];
    private readonly List<Button> _appButtons = [];
    private const int PageSize = 15;
    private SolidColorBrush CommandBlue => (SolidColorBrush)FindResource("CommandAccent");
    private SolidColorBrush SelectedTile => (SolidColorBrush)FindResource("CommandSelection");

    private Button Tile(string title, Action action, string? glyph=null)
    {
        var panel = new StackPanel();
        if (glyph != null)
        {
            var icon=ActivityIcon.Create(title,glyph,36,CommandBlue.Color);
            icon.Margin=new(0,2,0,6);
            panel.Children.Add(icon);
        }
        panel.Children.Add(new TextBlock { Text=title, TextTrimming=TextTrimming.CharacterEllipsis,
            MaxWidth=glyph==null?500:92, TextAlignment=TextAlignment.Center });
        var button = new Button { Content=panel, Style=(Style)FindResource("SearchPill"), Margin=new(3),
            Padding=new(7,6,7,6), ToolTip=title };
        System.Windows.Automation.AutomationProperties.SetName(button,title);
        button.Click+=(_,_)=>action();
        return button;
    }

    private void Header(string title, string? action=null, Action? run=null)
    {
        var row = new DockPanel { Margin=new(6,4,4,2) };
        if (action!=null && run!=null)
        {
            var edit = Tile(action,run);
            edit.Background = Brushes.Transparent;
            edit.BorderThickness = new Thickness(0);
            edit.Foreground = CommandBlue;
            DockPanel.SetDock(edit,Dock.Right);
            row.Children.Add(edit);
        }
        row.Children.Add(new TextBlock {Text=title, FontWeight=FontWeights.SemiBold, Foreground=Brushes.LightGray, VerticalAlignment=VerticalAlignment.Center});
        HomeRows.Children.Add(row);
    }

    private void SelectQuery(string text)
    {
        _pinDraft=null;
        _editingPins=false;
        _swapPin=null;
        RecallCommand(text);
        QueryBox.Focus();
    }

    private string? _homeSignature;

    private void RefreshHome()
    {
        var generation = ++_generation;
        var query = _viewModel.Query.Trim();
        _appsMode = !_viewModel.HasPanel && (query.Equals("apps",StringComparison.OrdinalIgnoreCase) ||
            query.StartsWith("apps ",StringComparison.OrdinalIgnoreCase));
        var home = query.Length==0 && !_viewModel.HasPanel;
        if (!home) { _pinDraft=null; _editingPins=false; _swapPin=null; }
        // The model resets on hide and again on show. Reuse the already measured
        // tiles when those resets do not change any visible home content.
        var signature = home && !_editingPins && _pendingAnswer == null && _answers.Count == 0
            ? string.Join("\u001f", Pins) + "\n" + string.Join("\u001f", _viewModel.Recents)
                + "\n" + _viewModel.ShowPaletteFooter + CommandBlue.Color
            : null;
        if (signature != null && signature == _homeSignature && HomeRows.Children.Count > 0)
        {
            HomeScroll.ScrollToTop();
            return;
        }
        _homeSignature = signature;
        InlineLaunch.Visibility=Visibility.Collapsed;
        if (_pendingAnswer is { } old && !query.StartsWith(old.Expression,StringComparison.Ordinal))
        {
            AddAnswer(old.Expression,old.Value);
            _pendingAnswer=null;
        }
        _matches=[];
        _appButtons.Clear();
        _page=_appIndex=0;
        HomeRows.Children.Clear();
        HomeScroll.ScrollToTop();
        var answer = _viewModel.SelectedSuggestion?.IsCalculation==true && !_viewModel.HasPanel;
        var single=answer && _viewModel.Suggestions.Count==1;
        var arithmetic=single && !query.Contains('=') && query.Any(c=>"+-*/^×÷%".Contains(c));
        var history = (home && !_editingPins || arithmetic) && _answers.Count>0;
        PaletteKeys.Visibility=PaletteLine.Visibility=single || !_viewModel.ShowPaletteFooter ? Visibility.Collapsed : Visibility.Visible;
        NavigationHint.Visibility=single ? Visibility.Collapsed : Visibility.Visible;
        HomeScroll.Visibility=home || _appsMode || history || arithmetic ? Visibility.Visible : Visibility.Collapsed;
        SuggestionHost.Visibility=home || _appsMode || answer && _viewModel.Suggestions.Count==1 ? Visibility.Collapsed : Visibility.Visible;
        ShowAnswer();
        if (arithmetic)
        {
            InlineAnswer.Visibility=Visibility.Collapsed;
            var result=Tile("Copy result",()=>_=ExecuteAsync());
            var details=new DockPanel();
            var action=new TextBlock {Text="Copy", FontSize=14, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(12,0,8,0)};
            DockPanel.SetDock(action,Dock.Right);
            details.Children.Add(action);
            details.Children.Add(new TextBlock {Text=_viewModel.SelectedSuggestion!.CalculationValue,FontWeight=FontWeights.SemiBold,
                Margin=new Thickness(8,0,0,0),TextTrimming=TextTrimming.CharacterEllipsis});
            result.Content=details;
            result.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            result.Background=SelectedTile;
            result.MinHeight=52;
            result.FontSize=19;
            HomeRows.Children.Add(result);
        }
        if (_appsMode) { _=LoadAppsAsync(query[4..].Trim(),generation); return; }
        if (home)
        {
            Header(_editingPins ? (_swapPin==null?"Drag to reorder or select a pin to replace":"Choose a replacement below") : "Pinned",
                _editingPins?"Done":"Edit",async ()=>{
                    if(_editingPins)
                    {
                        var original=_viewModel.Pins.ToList();
                        _viewModel.Pins.Clear(); _viewModel.Pins.AddRange(Pins);
                        try { await _viewModel.SavePinsAsync(); }
                        catch(Exception)
                        {
                            _viewModel.Pins.Clear(); _viewModel.Pins.AddRange(original);
                            Header("Couldn’t save pins. Try again."); return;
                        }
                        _pinDraft=null;
                    }
                    else _pinDraft=[.._viewModel.Pins];
                    _editingPins=!_editingPins; _swapPin=null; RefreshHome(); QueryBox.Focus();
                });
            var pins=new UniformGrid {Columns=5};
            HomeRows.Children.Add(pins);
            foreach(var id in Pins.Distinct())
            {
                var cmd=CommandCatalog.All.FirstOrDefault(c=>c.Id.ToString()==id);
                if(cmd==null) continue;
                var tile=Tile(char.ToUpperInvariant(cmd.Name[0])+cmd.Name[1..],()=>{
                    if (_editingPins) { _swapPin=_swapPin==id?null:id; RefreshHome(); return; }
                    SelectQuery(cmd.Name);
                    if(cmd.Id!=PaletteCommand.ListApps) _=ExecuteAsync();
                    else RecallCommand("apps ");
                },new CommandPaletteSuggestion(cmd).Glyph);
                tile.MinHeight = 82;
                tile.FontSize=14; tile.FontWeight=FontWeights.SemiBold;
                tile.BorderThickness=new Thickness(0);
                tile.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22,22,25));
                if (!_editingPins) {pins.Children.Add(tile); continue;}
                WirePin(tile,id);
                var holder=new Grid();
                holder.Children.Add(tile);
                var minus=Tile("−",()=>{Pins.Remove(id); RefreshPins();});
                minus.Width=minus.Height=30; minus.Padding=new Thickness(0);
                minus.HorizontalAlignment=HorizontalAlignment.Right;
                minus.VerticalAlignment=VerticalAlignment.Top;
                minus.ToolTip="Unpin "+cmd.Name;
                System.Windows.Automation.AutomationProperties.SetName(minus,"Unpin "+cmd.Name);
                holder.Children.Add(minus);
                pins.Children.Add(holder);
            }
            if (_editingPins)
            {
                Header(_swapPin==null?"Available commands":"Replace "+_swapPin+" with");
                var options=new UniformGrid { Columns=4 };
                foreach(var cmd in CommandCatalog.All.Where(c=>!Pins.Contains(c.Id.ToString())))
                {
                    var option=Tile(cmd.Name,()=>{
                        var slot=_swapPin==null?-1:Pins.IndexOf(_swapPin);
                        if(slot<0) Pins.Add(cmd.Id.ToString());
                        else Pins[slot]=cmd.Id.ToString();
                        RefreshPins();
                    }, new CommandPaletteSuggestion(cmd).Glyph);
                    option.MinHeight=72;
                    option.ToolTip=cmd.Name;
                    option.HorizontalContentAlignment=HorizontalAlignment.Center;
                    options.Children.Add(option);
                }
                HomeRows.Children.Add(options);
                return;
            }
            Header(_viewModel.Recents.Any()?"Recent commands":"Try a command", "All commands", ()=>{ SelectQuery("help"); _=ExecuteAsync(); });
            var recent=new StackPanel();
            foreach(var q in _viewModel.Recents.DefaultIfEmpty("timer 10 minutes"))
            {
                var item=Tile(q,()=>SelectQuery(q));
                item.Background=Brushes.Transparent;
                item.BorderThickness=new Thickness(0);
                item.Padding=new Thickness(6,4,8,4);
                item.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var row=new DockPanel();
                var recentIcon=ActivityIcon.Create(q.Split(' ')[0],"\uE81C",30,CommandBlue.Color);
                DockPanel.SetDock(recentIcon,Dock.Left);
                row.Children.Add(recentIcon);
                row.Children.Add(new TextBlock {Text=q,FontSize=14,Margin=new(12,0,0,0),
                    VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
                item.Content=row;
                recent.Children.Add(item);
            }
            HomeRows.Children.Add(recent);
        }
        if (history)
        {
            Header("Calculations this session", "Clear", ()=>{_answers.Clear(); RefreshHome();});
            foreach(var entry in _answers.Take(3))
                HomeRows.Children.Add(Tile(entry.Expression+"    =    "+entry.Value,()=>SelectQuery(entry.Expression)));
        }
    }

    private void WirePin(Button tile,string id)
    {
        if(_swapPin==id) tile.Background=SelectedTile;
        System.Windows.Point? start=null;
        tile.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(this);
        tile.PreviewMouseLeftButtonUp+=(_,_)=>start=null;
        tile.PreviewMouseMove+=(_,e)=>{
            if(start is not {} origin || e.LeftButton!=MouseButtonState.Pressed || (e.GetPosition(this)-origin).Length<6) return;
            start=null;
            tile.ReleaseMouseCapture();
            DragDrop.DoDragDrop(tile,new System.Windows.DataObject("Sutra.Pin",id), System.Windows.DragDropEffects.Move);
        };
        tile.AllowDrop=true;
        tile.Drop+=(_,e)=>{
            var pins=Pins;
            if(e.Data.GetData("Sutra.Pin") is not string source || source==id || !pins.Contains(source)) return;
            var index=pins.IndexOf(id);
            pins.Remove(source);
            pins.Insert(index,source);
            RefreshPins();
            e.Handled=true;
        };
    }

    private void RefreshPins()
    {
        _swapPin=null;
        RefreshHome();
    }

    private void ShowAnswer()
    {
        var value=_viewModel.HasPanel? null : _viewModel.SelectedSuggestion?.CalculationValue;
        OpenGoogleSearch.Visibility=OpenAiSearch.Visibility=value==null?Visibility.Visible:Visibility.Collapsed;
        InlineAnswer.Visibility=value!=null?Visibility.Visible:Visibility.Collapsed;
        if(value==null) return;
        var expression=_viewModel.Query.Trim();
        if (_viewModel.Suggestions.Count==1 && expression.Length>1 && expression.Any(c=>"+-*/^=×÷".Contains(c)))
            _pendingAnswer=(expression,value);
        string next="=  "+value;
        var old=InlineAnswer.Content as string;
        InlineAnswer.Content=next;
        InlineAnswer.ToolTip=value+"   ·   Enter to copy";
        if(old!=next && SystemParameters.ClientAreaAnimation && !_viewModel.Island.IsReducedMotion)
        {
            var duration=TimeSpan.FromMilliseconds(175);
            if(old!=null)
            {
                OutgoingAnswer.Text=old;
                OutgoingAnswer.Foreground=InlineAnswer.Foreground;
                var exit=new TranslateTransform();
                OutgoingAnswer.RenderTransform=exit;
                exit.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-20,duration));
                OutgoingAnswer.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,duration));
            }
            var move=new TranslateTransform();
            InlineAnswer.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(20,0,duration));
            InlineAnswer.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,duration));
        }
    }

    private void CopyInline(object sender,RoutedEventArgs e) => _=ExecuteAsync();
    private void RememberAnswer(string value)
    {
        AddAnswer(_viewModel.SelectedSuggestion?.Description ?? _viewModel.Query,value);
        _pendingAnswer=null;
        RefreshHome();
        InlineAnswer.Content="✓   Copied   "+value;
        if(InlineAnswer.Visibility==Visibility.Collapsed && HomeRows.Children.Count>0 && HomeRows.Children[0] is Button receipt)
        {
            receipt.Background=new SolidColorBrush(System.Windows.Media.Color.FromRgb(24,73,54));
            receipt.Content=new TextBlock {Text="✓   Copied   "+value,Foreground=Brushes.PaleGreen,TextTrimming=TextTrimming.CharacterEllipsis};
        }
    }
    private void AddAnswer(string expression,string value)
    {
        _answers.RemoveAll(item=>item.Expression==expression);
        _answers.Insert(0,(expression,value));
        if(_answers.Count>12) _answers.RemoveAt(12);
    }

    private async Task LoadAppsAsync(string filter,int generation)
    {
        Header("Loading installed apps…");
        try
        {
            await Task.Delay(95);
            if(generation!=_generation) return;
            var apps=await _launcher.GetAppsAsync();
            if(generation!=_generation) return;
            _matches=apps.Where(a=>a.Name.Contains(filter,StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a=>a.Name.Equals(filter,StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(a=>a.Name.StartsWith(filter,StringComparison.OrdinalIgnoreCase))
                .ThenBy(a=>a.Name).ToArray();
            RenderApps();
        }
        catch(Exception) { if(generation==_generation) {HomeRows.Children.Clear(); Header("Couldn't load apps. Type apps to retry.");} }
    }

    private void RenderApps()
    {
        HomeRows.Children.Clear();
        _appButtons.Clear();
        var visible=_matches.Skip(_page*PageSize).Take(PageSize).ToArray();
        if (_matches.Length==1)
        {
            HomeScroll.Visibility=Visibility.Collapsed;
            OpenGoogleSearch.Visibility=OpenAiSearch.Visibility=Visibility.Collapsed;
            InlineLaunch.Content="Open   "+_matches[0].Name+"   ↵";
            InlineLaunch.ToolTip=_matches[0].Name;
            InlineLaunch.Visibility=Visibility.Visible;
            _appButtons.Add(InlineLaunch);
            return;
        }
        Header(_matches.Length==0 ? "No matching apps" : _matches.Length==1 ? "Enter to open" :
            $"Installed apps    {_page*PageSize+1}–{_page*PageSize+visible.Length} of {_matches.Length}");
        var filtered=_viewModel.Query.Trim().Length>4;
        var grid=new UniformGrid {Columns=filtered?1:5};
        HomeRows.Children.Add(grid);
        var images = new List<Image>();
        foreach(var app in visible)
        {
            var tile=Tile(app.Name,()=>_=LaunchAsync(app),"\uE71D");
            if (filtered && tile.Content is StackPanel row)
            {
                row.Orientation=System.Windows.Controls.Orientation.Horizontal;
                ((TextBlock)row.Children[1]).MaxWidth=390;
                ((TextBlock)row.Children[1]).VerticalAlignment=VerticalAlignment.Center;
            }
            var image=new Image {Width=24,Height=24,Margin=filtered?new(0,0,12,0):new(0,0,0,4)};
            images.Add(image);
            grid.Children.Add(tile);
            _appButtons.Add(tile);
        }
        SelectApp(0);
        if(_matches.Length>PageSize)
        {
            var pages=new WrapPanel();
            if(_page>0) pages.Children.Add(Tile("Previous",()=>{_page--;RenderApps();}));
            if((_page+1)*PageSize<_matches.Length) pages.Children.Add(Tile("Next",()=>{_page++;RenderApps();}));
            HomeRows.Children.Add(pages);
        }
        _=ShowIconsAsync(visible,images,_appButtons.ToArray());
    }

    private static async Task ShowIconsAsync(WindowsAppEntry[] apps,List<Image> images,Button[] buttons)
    {
        if(apps.Length==0) return;
        try
        {
            var icons=await WindowsLauncher.IconsAsync(apps.Select(a=>a.Id).ToArray());
            for(int i=0;i<icons.Length;i++)
                if(icons[i]!=null && buttons[i].Content is StackPanel panel)
                {
                    images[i].Source=icons[i];
                    panel.Children.RemoveAt(0);
                    panel.Children.Insert(0,images[i]);
                }
        }
        catch(Exception) { /* Keep the app glyph when the shell has no icons. */ }
    }

    private void SelectApp(int index)
    {
        if(_appButtons.Count==0) return;
        _appIndex=Math.Clamp(index,0,_appButtons.Count-1);
        for(int i=0;i<_appButtons.Count;i++)
            if(i==_appIndex) _appButtons[i].Background=SelectedTile;
            else _appButtons[i].ClearValue(BackgroundProperty);
    }

    private void OpenOnlyMatch(object sender,RoutedEventArgs e)
    {
        if (_appsMode && _matches.Length==1) _=LaunchAsync(_matches[0]);
    }
    private async Task LaunchAsync(WindowsAppEntry app)
    {
        if(_startingApp) return;
        _startingApp=true;
        var result=await _launcher.OpenInstalledAsync(app);
        _startingApp=false;
        if (result.Success && _appsMode && IsVisible)
        {
            HomeRows.Children.Clear();
            InlineLaunch.Visibility=Visibility.Collapsed;
            HomeScroll.Visibility=Visibility.Visible;
            Header("✓   Opened "+app.Name);
            var version=_generation;
            await Task.Delay(600);
            if (version==_generation) SafeClose();
        }
        else if (_appsMode) Header(result.Message);
    }

    private bool HomeKey(Key key,KeyEventArgs e)
    {
        if (key==Key.Escape && (_editingPins || _viewModel.Query.Length>0))
        {
            SelectQuery(""); RefreshHome();
            return e.Handled=true;
        }
        if (key==Key.Enter && string.IsNullOrWhiteSpace(_viewModel.Query) && Keyboard.FocusedElement==QueryBox)
            return e.Handled=true;
        if (Keyboard.FocusedElement is ButtonBase) return key==Key.Enter;
        if (!_appsMode) return false;
        if(key==Key.Enter && _appButtons.Count>0 && !e.IsRepeat) _=LaunchAsync(_matches[_page*PageSize+_appIndex]);
        else if(key is Key.Up or Key.Down or Key.Right or Key.Left)
            SelectApp(_appIndex+(key switch {Key.Up=>_viewModel.Query.Trim().Length>4?-1:-5,Key.Down=>_viewModel.Query.Trim().Length>4?1:5,Key.Right=>1,_=>-1}));
        else if(key==Key.PageDown && (_page+1)*PageSize<_matches.Length) { _page++; RenderApps(); }
        else if(key==Key.PageUp && _page>0) { _page--; RenderApps(); }
        else if(key!=Key.Enter) return false;
        return e.Handled=true;
    }
}
