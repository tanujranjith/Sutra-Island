using System.Windows;
using System.Windows.Controls;
using TextBox=System.Windows.Controls.TextBox;
using Button=System.Windows.Controls.Button;
using KeyEventArgs=System.Windows.Input.KeyEventArgs;
using MessageBox=System.Windows.MessageBox;
using System.Windows.Input;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Flow;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

public partial class SettingsWindow
{
    FlowSettingsViewModel? FlowOptions=>FlowPage.DataContext as FlowSettingsViewModel;
    void RecordFlowKey(object sender,KeyboardFocusChangedEventArgs e)=>FlowOptions?.Tools.SuspendShortcuts(true);
    void EndFlowKey(object sender,KeyboardFocusChangedEventArgs e)=>FlowOptions?.Tools.SuspendShortcuts(false);
    void ReadFlowKey(object sender,KeyEventArgs e)
    {
        if(sender is not TextBox {Tag:string property} field || FlowOptions is not {} vm) return;
        if(e.Key==Key.Tab) return;
        e.Handled=true;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        if(key!=Key.Escape){
            var chord=key==Key.Back?"":HotkeyParser.Format(key,Keyboard.Modifiers);
            if(chord==null) return;
            if(chord!="" && !HotkeyParser.TryParse(chord,out _,out _,out _,out _)) return;
            var id=property switch { "FlowToggleKey"=>"toggle","FlowEditKey"=>"edit","FlowWriteKey"=>"write","FlowActionKey"=>"action",_=>"hold" };
            if (IslandKeys.Conflict(Preferences,IslandKeys.ById(id),chord) is string issue)
            {
                MessageBox.Show(this,issue,"Keyboard shortcuts");
                return;
            }
            typeof(FlowSettingsViewModel).GetProperty(property)?.SetValue(vm,chord);
        }
        field.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }
    void FilterRecent(object sender,TextChangedEventArgs e)
    {
        if(RecentItems==null) return;
        RecentItems.Items.Filter=x=>x.ToString()?.Contains(RecentSearch.Text,StringComparison.OrdinalIgnoreCase)==true;
    }
    async void FlowAction(object sender,RoutedEventArgs e)
    {
        if(sender is not Button {Tag:string action}) return;
        try{
            if(action is "Bridge" or "Disconnect"){
                BridgeNote.Text=BrowserBridge.Install(action=="Bridge");
                return;
            }
            if(FlowOptions is not {} vm) return;
            var entry=RecentItems.SelectedItem as FlowController.Entry;
            RecentNotice.Tag="";
            switch(action){
                case "Import":
                    var open=new Microsoft.Win32.OpenFileDialog{Filter="Snippets (*.txt)|*.txt"};
                    if(open.ShowDialog(this)==true && new System.IO.FileInfo(open.FileName).Length<=262144)
                        vm.FlowSnippets=(vm.FlowSnippets+"\n"+System.IO.File.ReadAllText(open.FileName)).Trim();
                    break;
                case "Export":
                    var save=new Microsoft.Win32.SaveFileDialog{Filter="Snippets (*.txt)|*.txt",FileName="Sutra snippets.txt"};
                    if(save.ShowDialog(this)==true) System.IO.File.WriteAllText(save.FileName,vm.FlowSnippets);
                    break;
                case "Clear all": vm.Tools.History.Clear(); break;
                case "Delete" when entry!=null: vm.Tools.History.Remove(entry); break;
                case "Copy" when entry!=null: RecentNotice.Tag=vm.Tools.CopyEntry(entry)?"Copied":"Clipboard unavailable"; break;
                case "Insert in 3s" when entry!=null:
                    RecentNotice.Tag="Focus the destination field now.";
                    RecentNotice.Tag=await vm.Tools.Reinsert(entry)?"Inserted":"Could not verify the destination.";
                    break;
                default: RecentNotice.Tag="Select a transcript first."; break;
            }
        }catch(Exception){MessageBox.Show(this,"Could not complete this action. Check permissions and try again.","Sutra Island");}
    }
}
