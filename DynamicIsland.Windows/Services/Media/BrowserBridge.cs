using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using Microsoft.Win32;
using DynamicIsland.Windows.Infrastructure;

namespace DynamicIsland.Windows.Services;

internal static partial class BrowserBridge
{
    const string Name="com.sutra.island.media";
    public const string Origin="chrome-extension://lfjfgpkjomaeccljcmgmabjfclkablgd/";
    static readonly string Pipe=Name+"."+System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
    static readonly string Folder=Path.Combine(AppDataPaths.Root,"BrowserMedia");
    static readonly string Manifest=Path.Combine(Folder,Name+".json");
    static CancellationTokenSource? stop;
    record Tab(string browser,string host,int id);
    record Source(Tab Tab,Stream Stream);
    static readonly Dictionary<string,Source> Sites=new();
    static readonly object Gate=new();

    public static string Install(bool enable)
    {
        if(enable){
            Directory.CreateDirectory(Folder);
            foreach(var file in new[]{"manifest.json","worker.js","choose.html","choose.js"}){
                using var input=typeof(BrowserBridge).Assembly.GetManifestResourceStream("Browser."+file)!;
                using var output=File.Create(Path.Combine(Folder,file));
                input.CopyTo(output);
            }
            File.WriteAllText(Manifest,JsonSerializer.Serialize(new{name=Name,description="Sutra Island media",path=Environment.ProcessPath,type="stdio",allowed_origins=new[]{Origin}}));
        }
        foreach(var browser in new[]{@"Google\Chrome",@"Microsoft\Edge"}){
            var key=@"Software\"+browser+@"\NativeMessagingHosts\"+Name;
            if(enable){using var entry=Registry.CurrentUser.CreateSubKey(key);entry.SetValue("",Manifest);}
            else Registry.CurrentUser.DeleteSubKey(key,false);
        }
        if(!enable){
            File.Delete(Manifest);
            stop?.Cancel();
            stop=null;
            lock(Gate)Sites.Clear();
            return "Disconnected. You can remove the extension from your browser.";
        }
        Start();
        Process.Start(new ProcessStartInfo(Folder){UseShellExecute=true});
        return "Load unpacked from "+Folder;
    }
    public static void Start()
    {
        if(stop!=null || !File.Exists(Manifest) || AppDataPaths.IsPreview) return;
        stop=new();
        _=Listen(stop.Token);
    }
    static async Task Listen(CancellationToken token)
    {
        while(!token.IsCancellationRequested){
            NamedPipeServerStream? server=null;
            try{
                server=new(Pipe,PipeDirection.InOut,8,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                _=Receive(server,token);
            }catch{server?.Dispose();return;}
        }
    }
    static async Task Receive(Stream stream,CancellationToken token)
    {
        using(stream){
            try{
                var size=new byte[4];
                while(!token.IsCancellationRequested){
                    await stream.ReadExactlyAsync(size,token).ConfigureAwait(false);
                    int length=BitConverter.ToInt32(size);
                    if(length<=0||length>2048)break;
                    var data=new byte[length];
                    await stream.ReadExactlyAsync(data,token).ConfigureAwait(false);
                    var tab=JsonSerializer.Deserialize<Tab>(data);
                    if(tab==null || tab.browser is not ("chrome" or "edge") || tab.host.Length>253)break;
                    lock(Gate){
                        if(token.IsCancellationRequested) break;
                        if(tab.id>0 && Uri.CheckHostName(tab.host)!=UriHostNameType.Unknown) Sites[tab.browser]=new(tab,stream);
                        else if(Sites.GetValueOrDefault(tab.browser)?.Stream==stream) Sites.Remove(tab.browser);
                    }
                }
            }catch(Exception){ }
            finally{lock(Gate)foreach(var key in Sites.Where(p=>p.Value.Stream==stream).Select(p=>p.Key).ToArray())Sites.Remove(key);}
        }
    }
    // Browser-launched process. Forward native messaging frames without storing them.
    public static async Task Host()
    {
        try{
            using var client=new NamedPipeClientStream(".",Pipe,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            await client.ConnectAsync(1200);
            await Task.WhenAny(Console.OpenStandardInput().CopyToAsync(client),client.CopyToAsync(Console.OpenStandardOutput()));
        }catch(Exception){ }
    }
    static Source? Get(string app)
    {
        var key=app.Contains("edge",StringComparison.OrdinalIgnoreCase)?"edge":app.Contains("chrome",StringComparison.OrdinalIgnoreCase)?"chrome":"";
        lock(Gate)return Sites.GetValueOrDefault(key);
    }
    public static (string App,string Site)? Audible()
    {
        lock(Gate){
            if(Sites.Values.LastOrDefault() is not {} source)return null;
            return (source.Tab.browser=="edge"?"msedge.exe":"chrome.exe",Label(source.Tab.host));
        }
    }
    public static bool Focus(string app,string label)
    {
        if(Get(app) is not {} source || Label(source.Tab.host)!=label)return false;
        var data=JsonSerializer.SerializeToUtf8Bytes(new{focus=source.Tab.id});
        _=Send(source.Stream,[..BitConverter.GetBytes(data.Length),..data]);
        return true;
    }
    static async Task Send(Stream stream,byte[] bytes)
    {
        try{await stream.WriteAsync(bytes);}catch(Exception){}
    }
    public static string Resolve(string app,string fallback,bool playing,params string?[] fields)
    {
        if(playing && Get(app) is {} source)return Label(source.Tab.host);
        if(fallback is "Chrome" or "Microsoft Edge" or "Firefox" or "Brave")
            foreach(var field in fields)
                foreach(var (domain,label) in Brands)
                    if(field!=null && (field.Equals(label,StringComparison.OrdinalIgnoreCase)||field.EndsWith(" - "+label,StringComparison.OrdinalIgnoreCase)
                        ||field.EndsWith(" | "+label,StringComparison.OrdinalIgnoreCase)||field.Equals(domain,StringComparison.OrdinalIgnoreCase)))return label;
        return fallback;
    }
}
