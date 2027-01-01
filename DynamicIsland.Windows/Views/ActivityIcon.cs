using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Color=System.Windows.Media.Color;
using Border=System.Windows.Controls.Border;
using TextBlock=System.Windows.Controls.TextBlock;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

namespace DynamicIsland.Windows.Views;

// Shared visual vocabulary for dashboard shortcuts and palette pins.
// Paths are in a 24-unit square so the common actions don't depend on a
// particular Windows icon font or its private-use glyph mappings.
internal static class ActivityIcon
{
    internal static Border Create(string title,string glyph,double size, Color? accent = null)
    {
        (string hue,string? path)=title.ToLowerInvariant() switch
        {
            "play" or "resume timer" => ("#84CEFF","M7,4 L20,12 7,20 Z"),
            "pause" or "pause timer" => ("#84CEFF","M8,5 V19 M16,5 V19"),
            "next" => ("#84CEFF","M5,5 L16,12 5,19 Z M19,5 V19"),
            "previous" => ("#84CEFF","M19,5 L8,12 19,19 Z M5,5 V19"),
            "seek" => ("#84CEFF","M3,12 H9 M15,12 H21 M9,12 A3,3 0 1 0 15,12 A3,3 0 1 0 9,12"),
            "mute" => ("#84CEFF","M3,9 H7 L12,5 V19 L7,15 H3 Z M16,9 L22,15 M22,9 L16,15"),
            "volume" or "unmute" or "mixer" or "say" => ("#84CEFF","M3,9 H7 L12,5 V19 L7,15 H3 Z M16,9 Q19,12 16,15 M19,6 Q25,12 19,18"),
            "timer" or "stopwatch" => ("#FFB451","M9,2 H15 M12,2 V5 M19,5 L21,7 M12,9 V14 L15,16 M12,5 A8.5,8.5 0 1 0 12.01,5 Z"),
            "clipboard" => ("#75D6FF","M8,5 H6 Q4,5 4,7 V20 Q4,22 6,22 H18 Q20,22 20,20 V7 Q20,5 18,5 H16 M8,3 H16 V7 H8 Z M8,12 H16 M8,16 H14"),
            "focus" => ("#C4A0FF","M19,17 A9,9 0 0 1 8,4 A9.6,9.6 0 1 0 20,16 Z"),
            "convert" => ("#63E6B7","M3,8 H20 L16,4 M21,16 H4 L8,20"),
            "apps" => ("#8FC4FF","M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z"),
            "workspace" => ("#84CEFF","M2,7 V19 Q2,21 4,21 H20 Q22,21 22,19 V8 Q22,6 20,6 H11 L9,3 H4 Q2,3 2,5 Z M2,10 H22"),
            "assistant" or "ask" or "chat" => ("#BEA4FF","M10,4 Q11,13 19,14 Q11,15 10,23 Q9,15 1,14 Q9,13 10,4 Z M19,2 V8 M16,5 H22"),
            "screenshot" => ("#62E3BB","M2,8 V18 Q2,20 4,20 H20 Q22,20 22,18 V8 Q22,6 20,6 H16 L14,3 H10 L8,6 H4 Q2,6 2,8 Z M12,9 A4,4 0 1 0 12.01,9 Z"),
            "dictate" => ("#FF837D","M9,5 A3,3 0 1 1 15,5 V11 A3,3 0 1 1 9,11 Z M5,10 A7,7 0 0 0 19,10 M12,17 V22"),
            "capture" or "note" => ("#FFC16D","M4,3 H15 L20,8 V21 H4 Z M15,3 V8 H20"),
            _ => ("#8CCFFF",null)
        };
        var color=accent ?? (Color)System.Windows.Media.ColorConverter.ConvertFromString(hue);
        var ink=new SolidColorBrush(color);
        var face=new Border {Width=size,Height=size,CornerRadius=new CornerRadius(size/2),
            Background=new SolidColorBrush(Color.FromArgb(36,color.R,color.G,color.B)),
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        if(path!=null)
        {
            var canvas=new Canvas {Width=24,Height=24};
            canvas.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse(path),Stroke=ink,StrokeThickness=1.8,
                StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            face.Child=new Viewbox {Width=size*.54,Height=size*.54,Child=canvas};
        }
        else face.Child=new TextBlock {Text=glyph,FontFamily=new("Segoe Fluent Icons"),FontSize=size*.48,
            Foreground=ink,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        return face;
    }
}
