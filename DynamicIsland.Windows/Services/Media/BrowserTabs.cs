using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace DynamicIsland.Windows.Services;

// A slow accessibility provider must never hold up the media transport or UI.
internal sealed class BrowserTabs
{
    private Task<string?>? _probe;
    private string _key = "";
    private string? _previous;
    private long _started;

    internal string? Detect(string browser, string? title)
    {
        var key = browser + "\n" + title;
        var age = Environment.TickCount64 - _started;
        if (_probe is { IsCompleted: false }) return key == _key && age < 2500 ? _previous : null;
        var last = key == _key && age < 5000 && _probe is { IsCompletedSuccessfully: true }
            ? _probe.Result : null;
        if (_probe == null || key != _key || age >= 2000)
        {
            _previous = last;
            _key = key;
            _started = Environment.TickCount64;
            _probe = Task.Run(() => Scan(browser, title));
        }
        return last;
    }

    internal static string? ProcessFor(string browser) => browser switch
    {
        "Chrome" => "chrome", "Microsoft Edge" => "msedge", "Brave" => "brave",
        "Firefox" => "firefox", "Opera" => "opera", "Vivaldi" => "vivaldi", _ => null
    };

    private delegate bool WindowCallback(nint hwnd, nint param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint param);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, System.Text.StringBuilder name, int count);

    private static string? Scan(string browser, string? title)
    {
        try
        {
            var tabs = new List<string>();
            var windows = new List<nint>();
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd)) return true;
                var cls = new System.Text.StringBuilder(128);
                GetClassName(hwnd, cls, cls.Capacity);
                if (cls.ToString() is not ("Chrome_WidgetWin_1" or "MozillaWindowClass")) return true;
                try
                {
                    GetWindowThreadProcessId(hwnd, out var pid);
                    using var process = Process.GetProcessById((int)pid);
                    if (process.ProcessName.Equals(browser, StringComparison.OrdinalIgnoreCase)) windows.Add(hwnd);
                }
                catch { /* window closed */ }
                return true;
            }, 0);
            foreach (var hwnd in windows)
            {
                var window = AutomationElement.FromHandle(hwnd);
                var caption = window.Current.Name;
                if (caption.Contains("Incognito", StringComparison.OrdinalIgnoreCase) ||
                    caption.Contains("InPrivate", StringComparison.OrdinalIgnoreCase) ||
                    caption.Contains("Private Browsing", StringComparison.OrdinalIgnoreCase) ||
                    caption.Contains("Private Window", StringComparison.OrdinalIgnoreCase)) continue;
                ReadTabStrip(window, tabs);
            }
            return BrowserBridge.MatchTabs(tabs, title);
        }
        catch { return null; } // Missing UIA support or a browser window closed mid-scan.
    }

    private static void ReadTabStrip(AutomationElement root, List<string> tabs)
    {
        // Traverse browser controls only. Never descend into a web document.
        var queue = new Queue<(AutomationElement Element, int Depth)>();
        queue.Enqueue((root, 0));
        var cache = new CacheRequest { TreeScope = TreeScope.Element };
        cache.Add(AutomationElement.ControlTypeProperty);
        cache.Add(AutomationElement.ClassNameProperty);
        using var scope = cache.Activate();
        for (int i = 0; i < 120 && queue.TryDequeue(out var node); i++)
        {
            var children = node.Element.FindAll(TreeScope.Children, Condition.TrueCondition);
            foreach (AutomationElement child in children)
            {
                var type = child.Cached.ControlType;
                if (type == ControlType.TabItem)
                {
                    tabs.Add(child.Current.Name);
                    continue;
                }
                if (node.Depth >= 15 || type == ControlType.Document ||
                    child.Cached.ClassName == "Chrome_RenderWidgetHostHWND") continue;
                if (type == ControlType.Tab || type == ControlType.Pane || type == ControlType.Group ||
                    type == ControlType.ToolBar || type == ControlType.Custom || type == ControlType.TitleBar)
                    queue.Enqueue((child, node.Depth + 1));
            }
        }
    }
}
