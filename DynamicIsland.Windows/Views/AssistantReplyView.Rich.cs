using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Text.RegularExpressions;
using DynamicIsland.Q.Core;
using Brushes=System.Windows.Media.Brushes;
using Button=System.Windows.Controls.Button;
using FontFamily=System.Windows.Media.FontFamily;
using Orientation=System.Windows.Controls.Orientation;

namespace DynamicIsland.Windows.Views;

public partial class AssistantReplyView
{
    static readonly Regex BlockMarker = new(@"(?m)^ *(?:#{1,6} |[-*+] |\d+\. |> |~~~|```|\|? *:?-{3,}:? *\|)|\*\*[^\n]+?\*\*",RegexOptions.None,TimeSpan.FromMilliseconds(100));
    static readonly Regex Token = new(@"\*\*(.+?)\*\*|`([^`]+)`|~~(.+?)~~|\[([^\]]+)\]\((https?://[^\s)]+)\)|\*([^*]+)\*",RegexOptions.None,TimeSpan.FromMilliseconds(100));
    static readonly System.Windows.Media.Brush edge = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(48,174,170,206));
    static readonly System.Windows.Media.Brush inset = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(70,0,0,0));
    string? _renderedBlocks;
    double _renderedFont;
    bool Structured(bool math)
    {
        if (Blocks==null) return false;
        var raw=RawText??"";
        try
        {
            if(!math && raw.Length is >0 and <100000 && BlockMarker.IsMatch(raw) &&
                (Sources?.Count is null or 0 || raw.Contains('|') || raw.Contains("```")))
            {
                if(raw!=_renderedBlocks || _renderedFont!=BodyFontSize)
                {
                    Blocks.Children.Clear();
                    BuildBlocks(raw.Replace("\r","").Split('\n'));
                    _renderedBlocks=raw; _renderedFont=BodyFontSize;
                }
                Answer.Visibility=Visibility.Collapsed;
                Blocks.Visibility=Visibility.Visible;
                return true;
            }
        }
        catch(RegexMatchTimeoutException){ }
        Blocks.Children.Clear(); _renderedBlocks=null;
        Blocks.Visibility=Visibility.Collapsed; Answer.Visibility=Visibility.Visible;
        return false;
    }
    TextBlock Paragraph(string text,bool strong=false,double? size=null)
    {
        var p=new TextBlock {TextWrapping=TextWrapping.Wrap, FontSize=size??BodyFontSize,
            LineHeight=Math.Max(BodyLineHeight,(size??BodyFontSize)*1.4),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal};
        p.SetResourceReference(ForegroundProperty,"QText");
        int start=0;
        foreach(Match m in Token.Matches(text))
        {
            if(m.Index>start)p.Inlines.Add(new Run(text[start..m.Index]));
            var g=m.Groups;
            if(g[1].Success)p.Inlines.Add(new Bold(new Run(g[1].Value)));
            else if(g[2].Success)p.Inlines.Add(new Run(g[2].Value){FontFamily=new FontFamily("Cascadia Mono, Consolas"),Background=edge});
            else if(g[3].Success)p.Inlines.Add(new Run(g[3].Value){TextDecorations=TextDecorations.Strikethrough});
            else if(g[6].Success)p.Inlines.Add(new Italic(new Run(g[6].Value)));
            else if(QWebSearch.IsWebUrl(g[5].Value) && Uri.TryCreate(g[5].Value,UriKind.Absolute,out var uri))
            {
                var link=new Hyperlink(new Run(g[4].Value)){NavigateUri=uri,ToolTip=uri.AbsoluteUri};
                link.SetResourceReference(Hyperlink.ForegroundProperty,"QAccent");
                link.RequestNavigate+=(_,e)=>{WebSearchView.OpenSource(e.Uri.AbsoluteUri);e.Handled=true;};
                p.Inlines.Add(link);
            }
            else p.Inlines.Add(new Run(m.Value));
            start=m.Index+m.Length;
        }
        if(start<text.Length)p.Inlines.Add(new Run(text[start..]));
        return p;
    }
    static string[] Cells(string line)=>Regex.Split(line.Trim().Trim('|'),@"(?<!\\)\|").Select(x=>x.Trim().Replace(@"\|","|")).ToArray();
    void BuildBlocks(string[] lines)
    {
        for(int i=0;i<lines.Length;i++)
        {
            var line=lines[i].Trim();
            if(line.Length==0)continue;
            if(line.StartsWith("```")||line.StartsWith("~~~"))
            {
                var fence=line[..3]; var start=++i;
                while(i<lines.Length && !lines[i].TrimStart().StartsWith(fence))i++;
                CodeBlock(string.Join("\n",lines[start..i]),line[3..].Trim());
                continue;
            }
            if(line.Contains('|') && i+1<lines.Length && lines[i+1].Contains('|') && Cells(lines[i+1]).All(x=>Regex.IsMatch(x,@"^:?-{3,}:?$")))
            {
                var header=Cells(line);
                if(header.Length is >=2 and <=12)
                {
                    var rows=new List<string[]>{header}; i++;
                    while(i+1<lines.Length && lines[i+1].Contains('|') && rows.Count<150)
                        rows.Add(Cells(lines[++i]));
                    TableBlock(rows);continue;
                }
            }
            if(line is "---" or "***"){Blocks.Children.Add(new Border{Height=1,Background=edge,Margin=new Thickness(0,6,0,12)});continue;}
            var heading=Regex.Match(line,@"^#{1,6}\s+(.+)");
            bool lead=heading.Success || (line.StartsWith("**") && line.EndsWith("**") && line.Length<95);
            bool quote=line.StartsWith("> ");
            bool bullet=Regex.IsMatch(line,@"^[-+*] ");
            var text=heading.Success?heading.Groups[1].Value:quote?line[2..]:bullet?"•  "+line[2..]:line;
            var p=Paragraph(text,lead,lead?Math.Max(LeadFontSize,BodyFontSize+3):BodyFontSize);
            p.Margin=new Thickness(bullet?Math.Min(48,(lines[i].Length-lines[i].TrimStart().Length)*6+4):0,lead&&i>0?6:0,0,bullet?4:9);
            if(quote)Blocks.Children.Add(new Border{BorderThickness=new Thickness(3,0,0,0),BorderBrush=Brushes.MediumPurple,Padding=new Thickness(10,0,0,0),Child=p});
            else Blocks.Children.Add(p);
        }
    }
    void TableBlock(List<string[]> rows)
    {
        var grid=new Grid();
        var width=rows.Max(r=>r.Length);
        if(width>12){foreach(var r in rows)Blocks.Children.Add(Paragraph(string.Join(" · ",r)));return;}
        for(int c=0;c<width;c++)grid.ColumnDefinitions.Add(new ColumnDefinition{MinWidth=92});
        for(int r=0;r<rows.Count;r++)
        {
            grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            for(int c=0;c<width;c++)
            {
                var cell=new Border{Background=r==0?edge:Brushes.Transparent,BorderBrush=edge,BorderThickness=new Thickness(c>0?1:0,r>0?1:0,0,0),Padding=new Thickness(10,7,10,7),
                    Child=Paragraph(rows[r].ElementAtOrDefault(c)??"",r==0,Math.Max(13,BodyFontSize-1))};
                Grid.SetRow(cell,r);Grid.SetColumn(cell,c);grid.Children.Add(cell);
            }
        }
        var host=new Grid();
        var scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=grid};
        scroll.SizeChanged+=(_,_)=>grid.Width=Math.Max(width*92,scroll.ActualWidth);
        host.Children.Add(scroll);
        Blocks.Children.Add(new Border{CornerRadius=new CornerRadius(10),BorderBrush=edge,BorderThickness=new Thickness(1),Child=host,Margin=new Thickness(0,3,0,14)});
    }
    void CodeBlock(string code,string language)
    {
        var panel=new DockPanel();
        var copy=new Button{Content="Copy",Padding=new Thickness(9,4,9,4),Foreground=Brushes.White,BorderThickness=new Thickness(0),Background=edge,ToolTip="Copy code"};
        copy.Click+=async (_,_)=>{
            try{System.Windows.Clipboard.SetText(code);copy.Content="Copied";}catch(System.Runtime.InteropServices.COMException){copy.Content="Busy";}
            await Task.Delay(1300);copy.Content="Copy";
        };
        DockPanel.SetDock(copy,Dock.Right);panel.Children.Add(copy);
        panel.Children.Add(new TextBlock{Text=language,Foreground=Brushes.Silver,VerticalAlignment=VerticalAlignment.Center});
        var stack=new StackPanel();stack.Children.Add(panel);
        stack.Children.Add(new TextBlock{Text=code,FontFamily=new FontFamily("Cascadia Mono, Consolas"),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.White,FontSize=Math.Max(13,BodyFontSize-1),Margin=new Thickness(0,6,0,0)});
        Blocks.Children.Add(new Border{CornerRadius=new CornerRadius(11),Padding=new Thickness(14,9,14,14),BorderBrush=edge,BorderThickness=new Thickness(1),Background=inset,Child=stack,Margin=new Thickness(0,2,0,12)});
    }
}