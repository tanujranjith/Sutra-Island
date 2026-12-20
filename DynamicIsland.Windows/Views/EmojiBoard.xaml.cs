using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Windows.Infrastructure;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace DynamicIsland.Windows.Views;

public partial class EmojiBoard : System.Windows.Controls.UserControl
{
    record Entry(string Group,string Glyph,string Name,string Terms);
    static Entry[] Load()
    {
        var asm=typeof(EmojiBoard).Assembly;
        using var reader=new StreamReader(asm.GetManifestResourceStream("Sutra.Emoji")!);
        return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries)
            .Select(line=>line.TrimEnd('\r').Split('\t')).Select(p=>new Entry(p[0],p[1],p[2],(p[2]+" "+p[3]).ToLowerInvariant())).ToArray();
    }
    static readonly Lazy<Entry[]> Items=new(Load);
    static readonly Lazy<System.IO.Compression.ZipArchive> Pictures=new(()=>
        new System.IO.Compression.ZipArchive(typeof(EmojiBoard).Assembly.GetManifestResourceStream("Sutra.Emoji.Images")!));
    static readonly Dictionary<string,System.Windows.Media.Imaging.BitmapImage> cache=new();
    static object Picture(string glyph,int size)
    {
        if(!cache.TryGetValue(glyph,out var bitmap))
        {
            var key=string.Join("-",glyph.EnumerateRunes().Select(c=>c.Value.ToString("x")));
            var file=Pictures.Value.GetEntry(key+".png") ?? Pictures.Value.GetEntry(key.Replace("-fe0f","")+".png");
            if(file==null)return glyph;
            using var source=file.Open();
            using var data=new MemoryStream();
            source.CopyTo(data);data.Position=0;
            bitmap=new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.StreamSource=data;bitmap.EndInit();bitmap.Freeze();
            if(cache.Count>=600)cache.Clear();
            cache[glyph]=bitmap;
        }
        var image=new System.Windows.Controls.Image{Source=bitmap,Width=size,Height=size};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        return image;
    }
    static readonly string[] Icons=["\uE823","\uE899"];
    static readonly string[] Tones=["","🏻","🏼","🏽","🏾","🏿"];
    readonly List<(Entry Entry,Button Button)> cells=[];
    readonly List<string> recent=[];
    readonly string path=Path.Combine(AppDataPaths.Root,"recent-emoji.txt");
    readonly System.Windows.Media.Brush accent=new SolidColorBrush(System.Windows.Media.Color.FromRgb(196,173,255));
    int group=1,tone,index;
    bool pinned,refreshing;
    internal event Action<string?,bool>? Chosen;
    public EmojiBoard()
    {
        InitializeComponent();
        try { recent.AddRange(File.ReadLines(path).Take(36)); } catch(IOException){} catch(UnauthorizedAccessException){}
    }
    internal void Open()
    {
        ActionHint.Text="Enter   Insert"; group=1; refreshing=true; Query.Clear(); refreshing=false;
        Draw(); Query.Focus(); Keyboard.Focus(Query);
    }
    void TogglePin(object sender,RoutedEventArgs e)
    {
        pinned=!pinned; Pin.BorderBrush=pinned?accent:Brushes.Transparent;
    }
    void CloseBoard(object sender,RoutedEventArgs e)=>Chosen?.Invoke(null,false);
    void Filter(object sender,TextChangedEventArgs e){ if(!refreshing && Results!=null)Draw(); }
    void Draw()
    {
        var items=Items.Value;
        var groups=items.Select(x=>x.Group).Distinct().Prepend("Recent").ToArray();
        var query=Query.Text.Trim().ToLowerInvariant();
        Hint.Visibility=Query.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        Tabs.Children.Clear(); Results.Children.Clear(); cells.Clear(); index=0;
        for(int i=0;i<=groups.Length;i++)
        {
            int at=i;
            var skin=i==groups.Length;
            var b=new Button { Content=skin?Picture("👋"+Tones[tone],20):i>=2?Picture(new[]{"🧑","🐶","🍎","🚗","⚽","💡","❤️","🏁"}[i-2],18):Icons[i],FontFamily=new FontFamily(skin?"Segoe UI Emoji":"Segoe Fluent Icons"),
                FontSize=17,ToolTip=skin?"Cycle skin tone":groups[i], Margin=new Thickness(1) };
            System.Windows.Automation.AutomationProperties.SetName(b,b.ToolTip.ToString());
            if(i==group && query.Length==0) { b.Background=accent; b.Foreground=Brushes.Black; }
            b.Click+=(_,_)=>{
                if(skin) tone=(tone+1)%Tones.Length;
                else { group=at; refreshing=true; Query.Clear(); refreshing=false; }
                Draw(); Query.Focus();
            };
            Tabs.Children.Add(b);
        }
        var saved=recent.Select(g=>items.FirstOrDefault(x=>x.Glyph==g)).OfType<Entry>().ToArray();
        if(query.Length==0 && saved.Length>0 && group is 0 or 1) Section("Recently used",saved.Take(group==0?36:9));
        var all=items.Where(x=>!x.Name.Contains("skin tone") || (tone>0 && x.Glyph.Contains(Tones[tone]) && x.Name.Split("skin tone").Length==2)
            || query.Length>0 && (query.Contains("skin tone") || query==x.Glyph));
        if(tone>0)
        {
            // Replace, rather than duplicate, the unmodified hand/person in the grid.
            var alternatives=all.Where(x=>x.Glyph.Contains(Tones[tone])).Select(x=>x.Glyph.Replace(Tones[tone],"").Replace("\uFE0F","")).ToHashSet();
            all=all.Where(x=>!alternatives.Contains(x.Glyph.Replace("\uFE0F","")));
        }
        if(query.Length>0)
        {
            var words=query.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            Section("Search results",all.Where(x=>x.Glyph==query || words.All(w=>x.Terms.Contains(w,StringComparison.Ordinal)))
                .OrderByDescending(x=>x.Glyph==query || x.Name==query).ThenByDescending(x=>x.Terms.StartsWith(query,StringComparison.Ordinal)));
        }
        else if(group!=0) Section(groups[group],all.Where(x=>x.Group==groups[group]));
        if(cells.Count==0) Results.Children.Add(new TextBlock{Text=group==0 && query==""?"Your recent emojis will appear here.":"No matches. Try another word.",Margin=new Thickness(4,18,0,0)});
        Scroll.ScrollToTop(); Select(0,false);
    }
    void Section(string title,IEnumerable<Entry> entries)
    {
        Results.Children.Add(new TextBlock{Text=title,Foreground=Brushes.Silver,Margin=new Thickness(4,7,0,5),FontSize=13});
        var grid=new System.Windows.Controls.Primitives.UniformGrid { Columns=9 };
        Results.Children.Add(grid);
        foreach(var entry in entries)
        {
            var i=cells.Count;
            var b=new Button{Content=Picture(entry.Glyph,28),FontFamily=new FontFamily("Segoe UI Emoji"),FontSize=25,Height=43,ToolTip=entry.Name};
            b.MouseEnter+=(_,_)=>Select(i,false);
            b.Click+=(_,_)=>Choose(entry);
            System.Windows.Automation.AutomationProperties.SetName(b,entry.Name);
            grid.Children.Add(b); cells.Add((entry,b));
        }
    }
    void Select(int i,bool scroll)
    {
        if(cells.Count==0){Sample.Content=null;NameLabel.Text="";return;}
        cells[index].Button.BorderBrush=Brushes.Transparent;
        index=Math.Clamp(i,0,cells.Count-1);
        var (entry,b)=cells[index]; b.BorderBrush=accent;
        NameLabel.Text=entry.Name; Sample.Content=Picture(entry.Glyph,23);
        if(scroll)b.BringIntoView();
    }
    void Choose(Entry entry)
    {
        recent.Remove(entry.Glyph); recent.Insert(0,entry.Glyph);
        if(recent.Count>36)recent.RemoveAt(36);
        try{File.WriteAllLines(path,recent);} catch(IOException){} catch(UnauthorizedAccessException){}
        Chosen?.Invoke(entry.Glyph,pinned);
    }
    void Keys(object sender,KeyEventArgs e)
    {
        switch(e.Key)
        {
            case Key.Escape:Chosen?.Invoke(null,false);break;
            case Key.Enter:if(!e.IsRepeat && cells.Count>0) Choose(cells[index].Entry);break;
            case Key.Up:Select(index-9,true);break;
            case Key.Down:Select(index+9,true);break;
            case Key.Left when Query.CaretIndex==0 || index>0:Select(index-1,true);break;
            case Key.Right when Query.CaretIndex==Query.Text.Length:Select(index+1,true);break;
            default:return;
        }
        e.Handled=true;
    }
}