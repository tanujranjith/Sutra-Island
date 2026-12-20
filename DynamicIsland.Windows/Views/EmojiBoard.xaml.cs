using System.IO;
using System.Windows.Media.Imaging;
using Image = System.Windows.Controls.Image;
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
    static readonly Lazy<string[]> Groups=new(()=>Items.Value.Select(x=>x.Group).Distinct().Prepend("Recent").ToArray());
    static readonly Lazy<Dictionary<string,Entry>> ByGlyph=new(()=>Items.Value.DistinctBy(x=>x.Glyph).ToDictionary(x=>x.Glyph));
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,BitmapImage> cache=new();
    static readonly Queue<string> order=new();
    static readonly object archiveLock=new();

    // ZipArchive has a shared stream. Only workers take this lock, never the dispatcher.
    static void Decode(string glyph)
    {
        lock(archiveLock)
        {
            if(cache.ContainsKey(glyph))return;
            var key=string.Join("-",glyph.EnumerateRunes().Select(c=>c.Value.ToString("x")));
            var file=Pictures.Value.GetEntry(key+".png") ?? Pictures.Value.GetEntry(key.Replace("-fe0f","")+".png");
            if(file==null)return;
            using var source=file.Open();
            using var data=new MemoryStream();
            source.CopyTo(data);data.Position=0;
            var bitmap=new BitmapImage();
            bitmap.BeginInit();bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.StreamSource=data;bitmap.EndInit();bitmap.Freeze();

            if(order.Count>=600)cache.TryRemove(order.Dequeue(),out _);
            cache[glyph]=bitmap;
            order.Enqueue(glyph);
        }
    }

    static void Picture(ContentControl owner,string glyph,int size)
    {
        if(!cache.TryGetValue(glyph,out var bitmap)){owner.Content=glyph;return;}
        if(owner.Content is not Image image)
        {
            image=new Image{Width=size,Height=size};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            owner.Content=image;
        }
        image.Source=bitmap;
    }

    int batch;
    async void LoadVisible()
    {
        int ticket=Interlocked.Increment(ref batch);
        var missing=slots.Concat(Tabs.Children.OfType<Button>())
            .Where(b=>b.Visibility==Visibility.Visible && b.Content is string && b.Tag!=null).ToArray();
        if(missing.Length==0)return;
        var glyphs=missing.Select(b=>(string)b.Content).Distinct().ToArray();
        await Task.Run(()=>{
            foreach(var glyph in glyphs)
            {
                if(ticket!=Volatile.Read(ref batch))return;
                try { Decode(glyph); }
                catch(Exception e) when(e is IOException or InvalidDataException or NotSupportedException or System.IO.FileFormatException) { /* Keep system glyph. */ }
            }
        });
        if(ticket!=batch)return;
        foreach(var b in missing)
            if(b.Content is string glyph) Picture(b,glyph,b.Tag is int?28:b==Tabs.Children[Tabs.Children.Count-1]?20:18);
        if(cells.Count>0)Picture(Sample,cells[index].Glyph,23);
    }
    static readonly string[] Icons=["\uE823","\uE899"];
    static readonly string[] Tones=["","🏻","🏼","🏽","🏾","🏿"];
    const int Columns=9, RowHeight=43;
    readonly List<Entry> cells=[];
    readonly List<int> tops=[];
    readonly List<Button> slots=[];
    readonly List<TextBlock> headings=[];
    int extent;
    readonly List<string> recent=[];
    readonly string path=Path.Combine(AppDataPaths.Root,"recent-emoji.txt");
    readonly System.Windows.Media.Brush accent=new SolidColorBrush(System.Windows.Media.Color.FromRgb(196,173,255));
    int group=1,tone,index;
    bool pinned,refreshing;
    internal event Action<string?,bool>? Chosen;
    public EmojiBoard()
    {
        InitializeComponent();
        Scroll.ScrollChanged+=(_,_)=>RenderRows();
        try { recent.AddRange(File.ReadLines(path).Take(36)); } catch(IOException){} catch(UnauthorizedAccessException){}
    }
    internal void Open()
    {
        ActionHint.Text="Enter   Insert"; group=1; refreshing=true; Query.Clear(); refreshing=false;
        Draw();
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
        var groups=Groups.Value;
        var query=Query.Text.Trim().ToLowerInvariant();
        Hint.Visibility=Query.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        foreach(var heading in headings)Results.Children.Remove(heading);
        headings.Clear(); cells.Clear(); tops.Clear(); extent=index=0;
        if(Tabs.Children.Count==0)
        {
            string[] symbols=["🧑","🐶","🍎","🚗","⚽","💡","❤️","🏁"];
            for(int i=0;i<=groups.Length;i++)
            {
                int at=i;
                var skin=i==groups.Length;
                var b=new Button { FontFamily=new FontFamily(i>=2?"Segoe UI Emoji":"Segoe Fluent Icons"),
                    FontSize=17,ToolTip=skin?"Cycle skin tone":groups[i], Margin=new Thickness(1) };
                if(i<2)b.Content=Icons[i];
                else { b.Tag="symbol"; if(!skin)Picture(b,symbols[i-2],18); }
                System.Windows.Automation.AutomationProperties.SetName(b,b.ToolTip.ToString());
                b.Click+=(_,_)=>{
                    if(skin) tone=(tone+1)%Tones.Length;
                    else { group=at; refreshing=true; Query.Clear(); refreshing=false; }
                    Draw(); Query.Focus();
                };
                Tabs.Children.Add(b);
            }
        }
        Picture((Button)Tabs.Children[groups.Length],"👋"+Tones[tone],20);
        for(int i=0;i<groups.Length;i++)
        {
            var b=(Button)Tabs.Children[i];
            if(i==group && query.Length==0) { b.Background=accent; b.Foreground=Brushes.Black; }
            else { b.ClearValue(BackgroundProperty); b.ClearValue(ForegroundProperty); }
        }
        var saved=recent.Select(g=>ByGlyph.Value.GetValueOrDefault(g)).OfType<Entry>().ToArray();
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
        if(cells.Count==0) Heading(group==0 && query==""?"Your recent emojis will appear here.":"No matches. Try another word.");
        Results.Height=extent;
        Scroll.ScrollToTop(); RenderRows(); Select(0,false);
    }

    void Heading(string title)
    {
        var label=new TextBlock{Text=title,Foreground=Brushes.Silver,FontSize=13};
        headings.Add(label); Results.Children.Add(label);
        Canvas.SetLeft(label,4); Canvas.SetTop(label,extent+7);
        extent+=30;
    }

    void Section(string title,IEnumerable<Entry> entries)
    {
        Heading(title);
        int count=0;
        foreach(var entry in entries)
        {
            cells.Add(entry);
            tops.Add(extent+count++/Columns*RowHeight);
        }
        extent+=((count+Columns-1)/Columns)*RowHeight;
    }

    // Keep one spare row above and below the viewport. Recycle by row so a
    // one-row scroll only replaces the glyphs entering the viewport.
    void RenderRows()
    {
        double width=Scroll.ViewportWidth/Columns;
        if(width<=0)return;
        int rows=(int)Math.Ceiling(Scroll.ViewportHeight/RowHeight)+3;
        int first=tops.FindIndex(y=>y+2*RowHeight>Scroll.VerticalOffset);
        var used=new HashSet<Button>();
        for(int i=first;i>=0 && i<cells.Count && tops[i]<Scroll.VerticalOffset+Scroll.ViewportHeight+RowHeight;i++)
        {
            int col=0;
            while(col<Columns-1 && i>col && tops[i-col-1]==tops[i])col++;
            int slot=(tops[i]/RowHeight%rows)*Columns+col;
            while(slots.Count<=slot)
            {
                var button=new Button{FontFamily=new FontFamily("Segoe UI Emoji"),FontSize=25,Height=RowHeight,Visibility=Visibility.Collapsed};
                button.MouseMove+=(_,_)=>{if(button.Tag is int n && index!=n)Select(n,false);};
                button.Click+=(_,_)=>{if(button.Tag is int n)Choose(cells[n]);};
                slots.Add(button); Results.Children.Add(button);
            }
            var b=slots[slot];
            used.Add(b);
            b.Visibility=Visibility.Visible; b.Width=width; b.Tag=i;
            Canvas.SetTop(b,tops[i]); Canvas.SetLeft(b,width*col);
            var entry=cells[i];
            if(!ReferenceEquals(b.DataContext,entry))
            {
                b.DataContext=entry; b.ToolTip=entry.Name;
                System.Windows.Automation.AutomationProperties.SetName(b,entry.Name);
                Picture(b,entry.Glyph,28);
            }
            b.BorderBrush=i==index?accent:Brushes.Transparent;
        }
        foreach(var b in slots)if(!used.Contains(b)){b.Visibility=Visibility.Collapsed;b.Tag=null;}
        LoadVisible();
    }

    void Select(int i,bool scroll)
    {
        if(cells.Count==0){Sample.Content=null;NameLabel.Text="";return;}
        index=Math.Clamp(i,0,cells.Count-1);
        foreach(var b in slots)b.BorderBrush=Equals(b.Tag,index)?accent:Brushes.Transparent;
        var entry=cells[index];
        NameLabel.Text=entry.Name; Picture(Sample,entry.Glyph,23);
        if(!scroll)return;
        int top=tops[index];
        if(top<Scroll.VerticalOffset)Scroll.ScrollToVerticalOffset(top);
        else if(top+RowHeight>Scroll.VerticalOffset+Scroll.ViewportHeight)
            Scroll.ScrollToVerticalOffset(top+RowHeight-Scroll.ViewportHeight);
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
            case Key.Enter:if(!e.IsRepeat && cells.Count>0) Choose(cells[index]);break;
            case Key.Up:Select(index-9,true);break;
            case Key.Down:Select(index+9,true);break;
            case Key.Left when Query.CaretIndex==0 || index>0:Select(index-1,true);break;
            case Key.Right when Query.CaretIndex==Query.Text.Length:Select(index+1,true);break;
            default:return;
        }
        e.Handled=true;
    }
}
