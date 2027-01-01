using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Interop;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.ViewModels;
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using DockPanel = System.Windows.Controls.DockPanel;
using Orientation = System.Windows.Controls.Orientation;
using CheckBox = System.Windows.Controls.CheckBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DynamicIsland.Windows.Views;

public partial class SettingsWindow
{
    private IslandKey? _recording;
    private static App? RunningApp => System.Windows.Application.Current as App;
    private AppSettings Preferences => _islandViewModel.Settings;

    private void KeySearch_Changed(object sender,TextChangedEventArgs e)
    {
        if (KeyGroups==null) return;
        KeyHint.Visibility=KeySearch.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
        DrawKeyboard();
    }

    private void StopRecordingKey()
    {
        if (_recording==null) return;
        _recording=null;
        RunningApp?.SuspendKeys(false);
        if (KeyboardPage.IsVisible) DrawKeyboard();
    }

    private void SaveKeys(string message)
    {
        (DataContext as SettingsViewModel)?.SaveKeyboardPreferences();
        FlowOptions?.Refresh();
        _recording=null;
        RunningApp?.SuspendKeys(false);
        DrawKeyboard(message);
    }

    private void ChangeKey(IslandKey row,string key,bool reset=false)
    {
        if (IslandKeys.Conflict(Preferences,row,key) is string conflict)
        {
            StopRecordingKey();
            DrawKeyboard(conflict+" The original shortcut was kept.");
            return;
        }
        RunningApp?.SuspendKeys(true);
        if (!reset && key.Length>0 && !AppDataPaths.IsPreview && HotkeyParser.TryParse(key,out var mods,out var vk,out _,out _))
        {
            const int probe=0x5a71;
            if (!NativeMethods.RegisterHotKey(0,probe,mods,vk))
            {
                _recording=null;
                RunningApp?.SuspendKeys(false);
                DrawKeyboard(key+" is unavailable in Windows. Try another shortcut.");
                return;
            }
            NativeMethods.UnregisterHotKey(0,probe);
        }
        row.Set(Preferences,key);
        if(row.Id=="assistant" && !reset) Preferences.QActivationKeys=AssistantChoices | QActivationShortcuts.CtrlAltQ;
        SaveKeys(row.Title+(reset ? " reset." : key.Length==0 ? " cleared." : " updated."));
    }

    private void RecordShortcut(KeyEventArgs e)
    {
        var row=_recording!;
        var key=e.Key==Key.System ? e.SystemKey : e.Key;
        if (key==Key.Tab) { StopRecordingKey(); return; }
        e.Handled=true;
        if (key==Key.Escape) { StopRecordingKey(); return; }
        if (e.IsRepeat || key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift) return;
        if (row.Optional && key==Key.Back) { ChangeKey(row,""); return; }
        var chord=HotkeyParser.Format(key,Keyboard.Modifiers);
        if (chord==null || Keyboard.Modifiers.HasFlag(ModifierKeys.Windows) || !HotkeyParser.TryParse(chord,out _,out _,out _,out _))
        {
            KeyNotice.Text="Use Ctrl, Alt or Shift with a letter, digit, function key or Space. Esc cancels.";
            return;
        }
        ChangeKey(row,chord);
    }

    private QActivationShortcuts AssistantChoices => QActivationPolicy.Resolve(Preferences.QActivationKeys,Preferences.QActivationHotkey);
    private void AssistantCustom_Click(object sender, RoutedEventArgs e)
    {
        SettingsSearchBox.Clear();
        if (DataContext is SettingsViewModel settings) settings.SelectedSectionKey = "keyboard";
        ShowSection("keyboard");
        KeySearch.Text = "Custom Assistant shortcut";
        SettingsContentScroller.ScrollToTop();
    }

    private void ResetKeys_Click(object sender,RoutedEventArgs e)
    {
        StopRecordingKey();
        if(System.Windows.MessageBox.Show(this,"Restore all default key combinations and Right Ctrl gestures? Your Assistant activation choices will stay as they are.",
            "Reset keyboard shortcuts",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK) return;
        RunningApp?.SuspendKeys(true);
        foreach(var row in IslandKeys.All) row.Set(Preferences,row.Default);
        Preferences.FlowPushKey="RightCtrl";
        Preferences.FlowDoubleTap=true;
        SaveKeys("Default bindings restored.");
    }

    private static readonly (string Group,string Label,string Keys)[] ReferenceKeys =
    [
        ("Sutra Flow","Confirm review","Ctrl + Enter"), ("Sutra Flow","Cancel recording or review","Esc"),
        ("Assistant chat","Dismiss compact voice","Esc"), ("Screenshot toolbar","Close pinned screenshot","Esc"),
        ("Settings and widgets","Cancel color picker","Esc"),
        ("Settings and widgets","Clear optional Flow shortcut","Backspace"), ("Settings and widgets","Cancel shortcut recording","Esc")
    ];

    private void DrawKeyboard(string message="")
    {
        var s=Preferences;
        var list=KeyGroups.Children;
        list.Clear();
        var groups=new Dictionary<string,StackPanel>();
        var query=KeySearch.Text.Trim().Replace(" ","");
        var issues=0;
        Style StyleFor(string name)=>(Style)KeyboardPage.FindResource(name);
        TextBlock Label(string text,string style)=>new(){Text=text,Style=StyleFor(style),TextWrapping=TextWrapping.Wrap};
        Button Control(string title,string content,Action<Button> clicked)
        {
            var button=new Button {Content=content,Style=StyleFor("Keycap"),FontSize=13};
            AutomationProperties.SetName(button,title+" "+content);
            button.Click+=(_,_)=>clicked(button);
            return button;
        }
        void Add(string group,string title,string keys,FrameworkElement? control=null,string note="",bool warning=false,IslandKey? row=null)
        {
            if(warning) issues++;
            if(!(group+title+keys+note).Replace(" ","").Contains(query,StringComparison.OrdinalIgnoreCase)) return;
            if(!groups.TryGetValue(group,out var panel))
            {
                list.Add(Label(group,"GroupLabel"));
                groups[group]=panel=new StackPanel();
                list.Add(new Border { Style=StyleFor("InsetGroup"),Child=panel });
            }
            var box=new DockPanel();
            var right=new StackPanel {Orientation=System.Windows.Controls.Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
            DockPanel.SetDock(right,Dock.Right);
            box.Children.Add(right);
            right.Children.Add(control ?? new TextBlock { Text=keys,Foreground=BrushFrom("#C5C1D4"),FontSize=13,VerticalAlignment=VerticalAlignment.Center });
            if(row!=null)
            {
                var reset=Control("Reset "+title,"↺",_=>ChangeKey(row,row.Default,true));
                reset.MinWidth=0; reset.Width=40; reset.Margin=new Thickness(6,0,0,0);
                reset.ToolTip="Restore "+(row.Default.Length>0 ? row.Default : "unassigned");
                reset.Visibility=row.Read(s)==row.Default ? Visibility.Collapsed : Visibility.Visible;
                right.Children.Add(reset);
            }
            var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            labels.Children.Add(Label(title,"RowTitle"));
            if(note.Length!=0)
            {
                var description=Label(note,"RowDescription");
                if(warning) description.Foreground=BrushFrom("#FFC192");
                labels.Children.Add(description);
            }
            box.Children.Add(labels);
            panel.Children.Add(new Border{Style=StyleFor("PreferenceRow"),Child=box});
        }
        foreach(var row in IslandKeys.All)
        {
            var value=row.Read(s);
            var shown=value.Length>0 ? HotkeyParser.Display(value.Replace(" + ","+")) : "Assign";
            var issue=IslandKeys.Conflict(s,row,value);
            if (!AppDataPaths.IsPreview && (RunningApp?.KeyUnavailable(row.Id)==true ||
                row.Group=="Sutra Flow" && value.Length>0 && FlowOptions?.ShortcutWarning.Contains(value,StringComparison.OrdinalIgnoreCase)==true ||
                (row.Id is "assistant" or "assistantCustom") && value.Length>0 && (DataContext as SettingsViewModel)?.QActivationStatus.Contains(value,StringComparison.OrdinalIgnoreCase)==true))
                issue="Unavailable in Windows. Choose another combination.";
            var button=Control("Change "+row.Title,shown,b=>
            {
                if (FlowOptions?.Tools.Busy==true) { KeyNotice.Text="Finish dictation before changing keys."; return; }
                if (Keyboard.Modifiers!=ModifierKeys.None) { KeyNotice.Text="Release modifiers before recording."; return; }
                _recording=row;
                RunningApp?.SuspendKeys(true);
                b.Content="Press keys…";
                KeyNotice.Text="Recording "+row.Title+". Esc cancels."+(row.Optional ? " Backspace clears." : "");
                b.LostKeyboardFocus+=(_,_)=> Dispatcher.BeginInvoke(()=>
                {
                    if (_recording==row && !b.IsKeyboardFocusWithin) StopRecordingKey();
                });
                b.Focus();
            });
            var detail = row.Alternate && value!=row.Default ? "Also works with "+row.Default : row.Detail;
            Add(row.Group,row.Title,value,button,issue??detail,issue!=null,row);
        }
        void Switch(string group,string name,string key,bool enabled,Action<bool> apply,string note="")
        {
            var toggle=new CheckBox { IsChecked=enabled,Style=StyleFor("ToggleSwitch") };
            AutomationProperties.SetName(toggle,name);
            toggle.Click+=(_,_)=>{RunningApp?.SuspendKeys(true); apply(toggle.IsChecked==true); SaveKeys("");};
            Add(group,name,key,toggle,note);
        }
        foreach(var (flag,label) in new[]{(QActivationShortcuts.CtrlAltQ,IslandKeys.ById("assistant").Read(s)),
            (QActivationShortcuts.ShiftA,"Shift + A")})
            Switch("Sutra Assistant","Enable "+label,label,AssistantChoices.HasFlag(flag),
                on=>s.QActivationKeys=on ? AssistantChoices|flag : AssistantChoices & ~flag,
                !s.QEnabled ? "Assistant is disabled." : flag==QActivationShortcuts.ShiftA ? "May interfere with typing a capital A." : "");
        var push=FlowOptions?.PushKey ?? "Right Ctrl";
        var selector=new System.Windows.Controls.ComboBox { Width=135,Style=StyleFor("FieldCombo"),
            ItemsSource=new[]{"Right Ctrl","Right Alt","Right Shift"},SelectedItem=push };
        AutomationProperties.SetName(selector,"Dictation key");
        selector.SelectionChanged+=(_,_)=>{
            if(selector.SelectedItem is not string choice) return;
            RunningApp?.SuspendKeys(true);
            s.FlowPushKey=choice.Replace(" ","");
            SaveKeys("Dictation key updated.");
        };
        bool single=string.IsNullOrEmpty(s.FlowHoldKey);
        Add("Sutra Flow","Hold to dictate",push,selector,single ? "Right Alt replaces AltGr when selected." : "Custom hold is active.");
        Switch("Sutra Flow","Double-tap for hands-free",push,s.FlowDoubleTap,on=>s.FlowDoubleTap=on,single ? push : "Unavailable with custom hold");
        if(single) Add("Sutra Flow","Edit or write once listening starts",push+" + Space");
        foreach(var entry in ReferenceKeys) Add(entry.Group,entry.Label,entry.Keys);
        KeyNotice.Text=list.Count==0 ? "No matching shortcuts." : message.Length>0 ? message :
            issues>0 ? $"{issues} shortcut{(issues==1?" needs":"s need")} attention. Search for “unavailable” to check Windows conflicts." :
            "Plain labels are fixed. Navigation and text-entry keys stay available when you add a shortcut.";
    }
}
