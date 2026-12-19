using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Flow;
using TextBox = System.Windows.Controls.TextBox;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    // A real UIA selection, an in-process provider fixture and no microphone or paste.
    private static async Task VerifyEditTargetAsync(FlowController flow,AppSettings settings,LoggingService log,Action<bool,string> check)
    {
        var field = new TextBox { Text="First example. Second example.", Margin=new Thickness(8) };
        var host = new Window { Content=field, Title="Sutra Flow selection check", Width=360, Height=104, ShowInTaskbar=false };
        try
        {
            host.Show();
            host.Activate();
            field.Focus();
            field.Select(6,7);
            await Task.Delay(350);
            var injector = new FlowTextInjector(log,host.Dispatcher);
            var hwnd=new WindowInteropHelper(host).Handle;
            bool foreground=Interop.NativeMethods.GetForegroundWindow()==hwnd;
            var target=foreground ? injector.CaptureTarget()! : new FlowTarget { AtPress=new FlowFocus(hwnd,hwnd,0,0,0) };
            Task<string?> DirectRead(bool capture) => Task.Run(() =>
            {
                var root=System.Windows.Automation.AutomationElement.FromHandle(hwnd);
                var editor=root.FindFirst(System.Windows.Automation.TreeScope.Descendants,
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,
                        System.Windows.Automation.ControlType.Edit));
                var provider=(System.Windows.Automation.TextPattern)editor.GetCurrentPattern(System.Windows.Automation.TextPattern.Pattern);
                return FlowTextInjector.ReadRange(target,provider,provider.GetSelection().Single(),capture);
            });
            var selected=foreground ? await FlowTextInjector.ReadSelectionAsync(target,captureRange:true) : await DirectRead(true);
            check(selected=="example",foreground ? "Captured foreground edit selection" : "Captured UIA range directly in inactive test editor");
            if (foreground) injector.PinTarget(target);
            async Task<bool> Verify() => foreground ? await injector.StillFocusedAsync(target) : await DirectRead(false)==selected;
            settings.FlowAiProvider="ollama"; // registry contains only in-process fixtures
            const BindingFlags flags=BindingFlags.NonPublic | BindingFlags.Instance;
            void Bind(string name,object value)=>typeof(FlowController).GetField(name,flags)!.SetValue(flow,value);
            Bind("_destination",target);
            Bind("_selection",Task.FromResult(selected));
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            Task<string> Compose()=> !foreground ? flow.ReviewWritingAsync("clarify",target,selected!,Verify,deadline.Token) : (Task<string>)typeof(FlowController).GetMethod("ComposeAsync",flags)!.Invoke(flow,["clarify",deadline.Token])!;
            async Task WaitForReview(Task<string> request)
            {
                while(flow.Review==null && !request.IsCompleted) await Task.Delay(20,deadline.Token);
                if(request.IsCompleted) await request;
            }
            Bind("_mode",foreground ? "Writing" : "Edit");
            var first=Compose();
            await WaitForReview(first);
            check(flow.Review is { Mode:"Edit",Original:"example" } && !settings.FlowAskBeforeEdit,
                "The edit goes directly to review using a local fixture");
            flow.ResolveReview("Apply");
            check((await first).Contains("fixture") && await Verify(),"Apply preserves the verified selection");
            settings.FlowAskBeforeEdit=true;
            var second=Compose();
            await WaitForReview(second);
            check(flow.Review?.Mode=="Edit selection","Optional Send confirmation precedes editing");
            flow.ResolveReview("Send");
            await Task.Delay(80);
            await WaitForReview(second);
            check(flow.Review?.Mode=="Edit","Opt-in Send opens edit review");
            flow.ResolveReview("Apply");
            await second;
            field.Select(22,7);
            check(field.SelectedText==selected && !await Verify(),"Identical words elsewhere are a different selection");
            field.Select(6,7);
            field.SelectedText="changed";
            field.Select(6,7);
            check(!await Verify(),"Changed text cannot be replaced");
        }
        finally { host.Close(); }
    }
}
