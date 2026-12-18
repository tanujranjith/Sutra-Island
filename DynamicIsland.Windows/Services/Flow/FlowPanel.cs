using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using Button=System.Windows.Controls.Button;
using Color=System.Windows.Media.Color;
using Orientation=System.Windows.Controls.Orientation;

namespace DynamicIsland.Windows.Services.Flow;

internal sealed class FlowPanel:Window
{
    [DllImport("user32.dll")] static extern int GetWindowLong(nint hwnd,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(nint hwnd,int index,int value);
    readonly StackPanel body=new(),actions=new(){Orientation=Orientation.Horizontal};
    readonly TextBlock title=new(){FontSize=15,FontWeight=FontWeights.SemiBold};
    readonly TextBlock text=new(){TextWrapping=TextWrapping.Wrap,MaxHeight=88,Margin=new(0,6,0,6)};
    readonly TextBlock wave=new(){Foreground=new SolidColorBrush(Color.FromRgb(205,169,255)),FontSize=14};
    readonly Button? pause;
    FlowPanel()
    {
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        ShowActivated=false;
        ShowInTaskbar=false;
        Topmost=true;
        AllowsTransparency=true;
        Background=System.Windows.Media.Brushes.Transparent;
        Foreground=System.Windows.Media.Brushes.White;
        Width=Math.Min(440,SystemParameters.WorkArea.Width-16);
        SizeToContent=SizeToContent.Height;
        Left=SystemParameters.WorkArea.Left+(SystemParameters.WorkArea.Width-Width)/2;
        Top=SystemParameters.WorkArea.Top+58;
        SourceInitialized+=(_,_)=>{
            var h=new WindowInteropHelper(this).Handle;
            SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000000);
        };
        Content=new Border{CornerRadius=new(18),Padding=new(18,14,14,14),Background=new SolidColorBrush(Color.FromRgb(30,29,39)),Child=body};
        body.Children.Add(title);
        body.Children.Add(wave);
        body.Children.Add(text);
        body.Children.Add(actions);
    }
    Button Add(string label,Action click)
    {
        var b=new Button{Content=label,Focusable=false,Margin=new(0,4,7,0),Padding=new(12,5,12,5),
            BorderThickness=new(0),Foreground=Foreground,Background=new SolidColorBrush(label is "Apply" or "Finish"?Color.FromRgb(108,75,158):Color.FromRgb(61,59,76))};
        b.Click+=(_,_)=>click();
        actions.Children.Add(b);
        return b;
    }
    public FlowPanel(Action toggle,Action finish,Action cancel):this()
    {
        pause=Add("Pause",toggle);
        Add("Finish",finish);
        Add("Cancel",cancel);
    }
    public void Update(string mode,long ms,float level,bool paused)
    {
        title.Text=$"{mode}    ·    {(paused?"Paused":"Mic on")}    {ms/60000:00}:{ms/1000%60:00}";
        if(pause!=null) pause.Content=paused?"Resume":"Pause";
        wave.Text=(wave.Text.Length >= 30 ? wave.Text[1..] : wave.Text)+"▁▂▃▄▅▆▇█"[paused?0:Math.Clamp((int)(level*8),0,7)];
    }
    public void Partial(string line)=>text.Text=line;
    public void Processing(){title.Text="Processing…";wave.Text=text.Text="";actions.Children[0].IsEnabled=actions.Children[1].IsEnabled=false;}
    public static async Task<string> Review(string draft,string mode,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var panel=new FlowPanel();
        panel.title.Text=mode=="Island action"?"Confirm Island action":mode=="Edit selection"?"Review selection":mode+"   ·   Review before inserting";
        panel.text.Text=draft;
        panel.text.MaxHeight=double.PositiveInfinity;
        panel.body.Children.Remove(panel.text);
        panel.body.Children.Insert(2,new ScrollViewer{Content=panel.text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Max(80,SystemParameters.WorkArea.Height-210)});
        var done=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach(var label in mode=="Edit selection"?new[]{"Send","Cancel"}:mode=="Island action"?new[]{"Run","Cancel"}:new[]{"Apply","Copy","Retry","Cancel"}) panel.Add(label,()=>done.TrySetResult(label));
        panel.Closed+=(_,_)=>done.TrySetResult("Cancel");
        using var registration=token.Register(()=>done.TrySetResult("Cancel"));
        panel.Show();
        var choice=await done.Task;
        panel.Close();
        return choice;
    }
}
