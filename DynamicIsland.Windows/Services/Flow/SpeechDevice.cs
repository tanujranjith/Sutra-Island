using System.Runtime.InteropServices;
using Microsoft.Win32;
using DynamicIsland.Windows.Models;
using Whisper.net.LibraryLoader;
using System.IO.Compression;
using System.Security.Cryptography;

namespace DynamicIsland.Windows.Services.Flow;

internal static class SpeechDevice
{
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power info);
    [StructLayout(LayoutKind.Sequential)]
    struct Power { public byte Line, Flags, Charge, Saver; public int Left, Full; }
    internal static bool Battery => GetSystemPowerStatus(out var p) && (p.Line == 0 || p.Saver == 1);
    internal static bool Saver => GetSystemPowerStatus(out var p) && p.Saver == 1;
    internal static readonly long Ram = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 30;
    internal static readonly string Cpu = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "")?.ToString()?.Trim() ?? "CPU";
    internal static readonly (string Name,long Memory) Adapter = Detect();
    static (string,long) Detect()
    {
        (string Name,long Memory) best = ("No adapter reported", -1);
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var id in root?.GetSubKeyNames() ?? [])
            {
                if (!int.TryParse(id, out _)) continue;
                using var key = root!.OpenSubKey(id);
                if (key?.GetValue("DriverDesc") is not string name) continue;
                long bytes = key.GetValue("HardwareInformation.qwMemorySize") is long value ? value : 0;
                if (bytes > best.Memory) best = (name, bytes);
            }
        }
        catch (Exception) { /* Basic CPU recommendations still work. */ }
        return best;
    }
    internal static string Backend => RuntimeOptions.LoadedLibrary?.ToString() ?? "Not loaded";
    internal static string Machine(AppSettings s) => $"{Cpu}|{Adapter.Name}|{s.FlowLanguage}";
    internal static string Key(AppSettings s) => $"v2|{Machine(s)}|{s.FlowBackend}";
    internal static string Recommendation(AppSettings s)
    {
        if (s.FlowPowerAware && Battery) return Saver ? "tiny" : "base";
        if ((Backend == "Not loaded" || SpeechGuide.Device(Backend) == s.FlowBackend) && s.FlowCalibrationKey == Key(s) && s.FlowCalibrated is { Length: > 0 } && WhisperModelIntegrity.Size(FileFor(s.FlowCalibrated,s.FlowLanguage!="en"))>0)
            return s.FlowCalibrated;
        if (Ram < 6 || Environment.ProcessorCount < 4) return "tiny";
        if (Adapter.Memory >= (6L << 30) && Ram >= 12 && Backend is "Cuda" or "Vulkan") return "large-v3-turbo-q5_0";
        return Ram >= 11 && Environment.ProcessorCount >= 8 ? "small-q5_1" : "base";
    }
    internal static string Choice(AppSettings s) => s.FlowModel switch
    {
        "Automatic" => Recommendation(s),
        "Efficiency" => "base-q5_1",
        "Fast" => "tiny",
        "Accurate" => "small",
        "Accuracy" => "small-q5_1",
        "Maximum Accuracy" => "large-v3",
        "Custom" when s.FlowCustomSize is "tiny" or "base" or "small" or "medium" or "large-v3" or "large-v3-turbo" =>
            s.FlowCustomSize + (s.FlowQuantized ? s.FlowCustomSize is "tiny" or "base" or "small" ? "-q5_1" : "-q5_0" : ""),
        _ => "base"
    };
    internal static string FileFor(string variant, bool multi) =>
        "ggml-" + (multi || variant.StartsWith("large-") ? variant :
            variant.Contains("-q") ? variant.Replace("-q", ".en-q") : variant + ".en") + ".bin";
    internal static string Label(string file) => Path.GetFileNameWithoutExtension(file).Replace("ggml-", "")
        .Replace("large-v3-turbo","Large v3 Turbo").Replace("large-v3","Large v3")
        .Replace("small","Small").Replace("base","Base").Replace("tiny","Tiny").Replace("medium","Medium")
        .Replace(".en", " English").Replace("-q5_1", " · Q5").Replace("-q5_0", " · Q5").Replace('-', ' ');
}

internal static class SpeechRuntime
{
    static (string Id,string Sha, long Bytes) Package(string name) => name switch
    {
        "Vulkan" => ("whisper.net.runtime.vulkan","25FBEA771D8AAFFC4588A1D6AA1345A7BBC74912A8ADA895D1695BBACFC1135A",36867136),
        "CUDA" => ("whisper.net.runtime.cuda.windows","3B765C9690C114825AF1E9FD48E8F2E6F8B798C314D29E27E09640DA479DFCEB",142586522),
        _ => throw new ArgumentException("Unknown runtime")
    };
    static string Archive(string name) => Path.Combine(WhisperEngine.Folder, Package(name).Id + "-1.9.1.zip");
    internal static bool Installed(string name) => name is "CUDA" or "Vulkan" && File.Exists(Archive(name));
    internal static async Task InstallAsync(string name)
    {
        var (id,sha,size) = Package(name);
        Directory.CreateDirectory(WhisperEngine.Folder);
        var path = Archive(name);
        var part = path + "." + Guid.NewGuid() + ".part";
        try
        {
            using var http = new System.Net.Http.HttpClient();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            using var input = await http.GetStreamAsync($"https://api.nuget.org/v3-flatcontainer/{id}/1.9.1/{id}.1.9.1.nupkg", timeout.Token);
            await using (var output = File.Create(part))
            {
                var (count,digest) = await SpeechModelDownloads.CopyAndHashAsync(input,output,size,TimeSpan.FromSeconds(90),_=>{},timeout.Token);
                if (count != size || !WhisperModelIntegrity.Matches(digest,sha)) throw new IOException("Invalid runtime package");
            }
            File.Move(part,path,true);
        }
        finally { try { File.Delete(part); } catch (IOException) { } }
    }

    internal static void Configure(string root,string name)
    {
        RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu];
        if (!Installed(name)) return;
        try
        {
            using var file = File.OpenRead(Archive(name));
            if (!WhisperModelIntegrity.Matches(SHA256.HashData(file),Package(name).Sha)) return;
            file.Position = 0;
            using var zip = new ZipArchive(file);
            var folder = Path.Combine(root,"runtimes",name.ToLowerInvariant(),"win-x64");
            Directory.CreateDirectory(folder);
            foreach (var entry in zip.Entries.Where(x=>x.FullName=="build/win-x64/"+x.Name && x.Name.EndsWith(".dll")))
                entry.ExtractToFile(Path.Combine(folder,entry.Name),true);
            RuntimeOptions.RuntimeLibraryOrder = [name=="CUDA" ? RuntimeLibrary.Cuda : RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu];
        }
        catch (Exception) { /* Missing drivers, damaged archive or locked files leave CPU enabled. */ }
    }
}
