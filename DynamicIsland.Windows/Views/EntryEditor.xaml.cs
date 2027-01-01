using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using DynamicIsland.Windows.ViewModels;
using UserControl = System.Windows.Controls.UserControl;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace DynamicIsland.Windows.Views;

// The persisted strings remain compatible with older installations and the Assistant.
public enum EntryKind { Quote, Symbol, Zone, Notification, Vocabulary, AppTerms, Profile, Snippet, Spelling, Exclusion }

public partial class EntryEditor : UserControl
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(string),
        typeof(EntryEditor), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (owner, _) => ((EntryEditor)owner).Refresh()));
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty,value); }
    public EntryKind Kind { get; set; }
    private sealed record Row(int Index, string Title, string Subtitle, bool Editable)
    {
        public Visibility EditVisibility => Editable ? Visibility.Visible : Visibility.Collapsed;
        public Visibility SubtitleVisibility => Subtitle.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        public string RemoveLabel => "Remove " + Title;
        public string EditLabel => "Edit " + Title;
    }
    private int _editing = -1;
    private string _addLabel = "Add";
    private bool Paired => Kind is EntryKind.Quote or EntryKind.AppTerms or EntryKind.Profile or EntryKind.Snippet or EntryKind.Spelling;
    private string[] Lines()
    {
        char[] separators = Kind switch
        {
            EntryKind.Symbol => [',',' ','\n','\t'],
            EntryKind.Exclusion or EntryKind.Vocabulary => [',',';','\n'],
            _ => Paired ? ['\n'] : [',']
        };
        return (Value ?? "").Split(separators,StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public EntryEditor()
    {
        InitializeComponent();
        Loaded += (_,_) => Configure();
        Zones.DropDownOpened += LoadZones;
    }

    private void Configure()
    {
        var (label, second, add) = Kind switch
        {
            EntryKind.Quote => ("Quote","Author (optional)","Add quote"),
            EntryKind.Symbol => ("Ticker symbol","", "Add symbol"),
            EntryKind.Zone => ("Time zone","", "Add zone"),
            EntryKind.Notification => ("App name","", "Add app"),
            EntryKind.Vocabulary => ("Word or phrase","", "Add term"),
            EntryKind.AppTerms => ("App name","Word or phrase","Add term"),
            EntryKind.Profile => ("App name","Writing style","Add rule"),
            EntryKind.Snippet => ("When I say","Insert this text","Add snippet"),
            EntryKind.Spelling => ("Heard as","Write as","Add spelling"),
            _ => ("App name","","Add app")
        };
        if (Kind is EntryKind.AppTerms or EntryKind.Profile or EntryKind.Exclusion)
            BrowseApp.Visibility = Visibility.Visible;
        FirstLabel.Text=label;
        SecondLabel.Text=second;
        AutomationProperties.SetName(First,label);
        AutomationProperties.SetName(Second,second);
        _addLabel=add;
        SaveButton.Content=_editing<0 ? add : "Save";
        if (Paired)
        {
            Extra.Width=new GridLength(Kind==EntryKind.Quote ? .53 : 1,GridUnitType.Star);
            SecondGroup.Visibility=Visibility.Visible;
        }
        if (Kind==EntryKind.Zone)
        {
            First.Visibility=Visibility.Collapsed;
            Zones.Visibility=Visibility.Visible;

        }
        if (Kind==EntryKind.Profile)
        {
            Second.Visibility=Visibility.Collapsed;
            Profiles.Visibility=Visibility.Visible;
            Profiles.ItemsSource=new[]{"Automatic","Messages","Email","Documents","Notes","Prompts","General","Terminal","Code"};
        }
        if (Kind==EntryKind.Snippet)
        {
            Second.AcceptsReturn=true;
            Second.TextWrapping=TextWrapping.Wrap;
            Second.Height=84;
            Second.VerticalContentAlignment = VerticalAlignment.Top;
            Second.Padding = new Thickness(10,8,10,8);
            Second.VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto;
        }
        Refresh();
    }

    private void LoadZones(object? sender,EventArgs e)
    {
        if (Zones.ItemsSource==null) Zones.ItemsSource=TimeZoneInfo.GetSystemTimeZones();
    }

    private Row Read(string line,int index)
    {
        if (Kind==EntryKind.Quote)
        {
            var quote=QuoteItem.Parse(line);
            return new(index,quote.Text,quote.Author,true);
        }
        if (Paired)
        {
            var parts=line.Split('=',2,StringSplitOptions.TrimEntries);
            return new(index,parts[0],parts.Length>1 ? parts[1].Replace("\\n","\n") : "",true);
        }
        if (Kind==EntryKind.Zone)
        {
            try { return new(index,TimeZoneInfo.FindSystemTimeZoneById(line).DisplayName,"",false); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return new(index,line,"",Kind != EntryKind.Zone);
    }

    private void Refresh()
    {
        if (Entries==null) return;
        Entries.ItemsSource=Lines().Select(Read).ToArray();
    }

    private void ChooseApp(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose an application",
            Filter = "Applications (*.exe)|*.exe"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        First.Text = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
        Error.Visibility = Visibility.Collapsed;
        if (Kind == EntryKind.Profile) Profiles.Focus();
        else if (Kind == EntryKind.AppTerms) Second.Focus();
        else SaveButton.Focus();
    }

    private void Edit(object sender,RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Row row }) return;
        _editing=row.Index;
        First.Text=row.Title;
        Second.Text=row.Subtitle;
        Profiles.SelectedItem = Profiles.Items.OfType<string>()
            .FirstOrDefault(style => style.Equals(row.Subtitle, StringComparison.OrdinalIgnoreCase));
        SaveButton.Content="Save";
        CancelButton.Visibility=Visibility.Visible;
        Error.Visibility=Visibility.Collapsed;
        First.Focus();
    }

    private void Remove(object sender,RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Row row }) return;
        var items=Lines().ToList();
        items.RemoveAt(row.Index);
        if (_editing==row.Index) Reset();
        else if (_editing>row.Index) _editing--;
        Commit(items);
    }

    private void Cancel(object sender,RoutedEventArgs e) => Reset();
    private void Reset()
    {
        _editing=-1;
        First.Clear();
        Second.Clear();
        Profiles.SelectedIndex=Zones.SelectedIndex=-1;
        SaveButton.Content=_addLabel;
        CancelButton.Visibility=Error.Visibility=Visibility.Collapsed;
    }

    private void Commit(List<string> items) =>
        SetCurrentValue(ValueProperty,string.Join(Paired ? "\n" : ", ",items));

    private void SubmitKey(object sender,KeyEventArgs e)
    {
        if (e.Key!=Key.Enter || (sender==Second && Second.AcceptsReturn)) return;
        e.Handled=true;
        if (sender==First && Paired)
        {
            if (Kind==EntryKind.Profile) Profiles.Focus(); else Second.Focus();
        }
        else Save(sender,e);
    }

    private void Fail(string message)
    {
        Error.Text=message;
        Error.Visibility=Visibility.Visible;
    }

    private void Save(object sender,RoutedEventArgs e)
    {
        var first=Kind==EntryKind.Zone ? Zones.SelectedValue as string ?? "" : First.Text.Trim();
        var second=Kind==EntryKind.Profile ? Profiles.SelectedItem as string ?? "" : Second.Text.Trim();
        if (first.Length==0) { Fail("Enter or select a " + FirstLabel.Text.ToLowerInvariant() + "."); return; }
        if (Paired && Kind!=EntryKind.Quote && second.Length==0) { Fail("Complete both fields to save."); return; }
        if (Kind==EntryKind.Quote) first=first.ReplaceLineEndings(" ");
        if (Paired && Kind!=EntryKind.Quote && first.Contains('=')) { Fail("Remove the equals sign from the first field."); return; }
        var items=Lines().ToList();
        if (Kind==EntryKind.Symbol)
        {
            var symbols = first.ToUpperInvariant().Split([',',';',' ','\t','\r','\n'], StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (symbols.Length == 0) { Fail("Enter a ticker symbol."); return; }
            if (_editing >= items.Count) { Fail("The list changed. Select the symbol again."); return; }
            var position = _editing < 0 ? items.Count : _editing;
            if (_editing >= 0) items.RemoveAt(_editing);
            var additions = symbols.Except(items, StringComparer.OrdinalIgnoreCase).ToList();
            if (additions.Count == 0) { Fail("Already in your watchlist."); return; }
            if (items.Count + additions.Count > 6) { Fail("Your watchlist holds up to six symbols."); return; }
            items.InsertRange(position, additions);
            Commit(items);
            Reset();
            First.Focus();
            return;
        }

        if (!Paired && (first.Contains(',') || (Kind==EntryKind.Symbol && first.Any(char.IsWhiteSpace))
            || (Kind is EntryKind.Exclusion or EntryKind.Vocabulary && first.Contains(';'))))
        { Fail("Add one item at a time."); return; }
        if (_editing < 0 && Kind==EntryKind.Vocabulary && items.Count>=300)
        { Fail("Remove an item before adding another."); return; }
        var entry=Kind==EntryKind.Quote ? new QuoteItem(first,second).Serialize()
            : Paired ? first+"="+second.ReplaceLineEndings("\\n") : first;
        if (items.Where((_,i)=>i!=_editing).Any(item=>string.Equals(item,entry,StringComparison.OrdinalIgnoreCase)
            || (Kind is EntryKind.Profile or EntryKind.Spelling or EntryKind.Snippet &&
                item.Split('=',2)[0].Trim().Equals(first,StringComparison.OrdinalIgnoreCase))))
        { Fail("Already added. Edit or remove the existing entry first."); return; }
        if (_editing<0) items.Add(entry);
        else if (_editing<items.Count) items[_editing]=entry;
        else { Fail("The list changed. Cancel and select the entry again."); return; }
        Commit(items);
        Reset();
        First.Focus();
    }
}
