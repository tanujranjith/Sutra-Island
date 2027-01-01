namespace DynamicIsland.Windows.Models;

public sealed record SpeechTest(string Machine, string Sample, string Device, string File,
    long Milliseconds, double Error, double Seconds);

internal static class SpeechGuide
{
    internal static string? Device(string loaded) => loaded.ToLowerInvariant() switch
    {
        "cuda" => "CUDA", "vulkan" => "Vulkan", "cpu" or "cpunoavx" => "CPU", _ => null
    };

    internal static string Name(string device) => device switch
    {
        "CUDA" => "NVIDIA GPU (CUDA)", "Vulkan" => "GPU (Vulkan)", "CPU" => "Processor (CPU)", _ => "Unknown"
    };

    internal static string Advice(string adapter) =>
        adapter.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || adapter.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
        ? $"Try NVIDIA GPU (CUDA) first for larger models on your {adapter}. The CPU may be just as quick for short phrases."
        : adapter.Contains("AMD", StringComparison.OrdinalIgnoreCase) || adapter.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
          adapter.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
        ? $"Try GPU (Vulkan) for larger models on your {adapter}. The CPU is a good starting point for short phrases."
        : "Start with the CPU. A compatible graphics card can speed up larger models. Try CUDA for NVIDIA or Vulkan for AMD and Intel.";

    internal static string Purpose(string file) => file switch
    {
        _ when file.Contains("tiny") => "Fastest option for quick notes. May miss names and words in noise.",
        _ when file.Contains("base") => "Good for everyday dictation on the CPU. Try Small if you notice mistakes.",
        _ when file.Contains("small") => "Usually more accurate than Base. A good balance for everyday dictation.",
        _ when file.Contains("medium") => "For harder speech. Usually more accurate than Small, but slower on the CPU.",
        _ when file.Contains("turbo") => "Faster than Large v3 in most cases. A good choice for a powerful graphics card.",
        _ => "Prioritizes accuracy over speed. Uses the most memory and can be slow on the CPU."
    };

    internal static string Compare(IEnumerable<SpeechTest> tests, string machine, string file)
    {
        var runs = tests.Where(t => t is { Milliseconds: > 0, Seconds: > 0, Sample.Length: > 0 } &&
            t.Machine == machine && t.File == file && Device(t.Device ?? "") != null).ToArray();
        if (runs.Length == 0) return "";
        var latest = runs[^1];
        var matches = runs.Where(t => t.Sample == latest.Sample).DistinctBy(t => t.Device)
            .OrderBy(t => t.Milliseconds).ToArray();
        var heading = matches.Length == 1 ? "One device tested" :
            matches[1].Milliseconds == matches[0].Milliseconds ? "Tied for fastest" : $"{Name(matches[0].Device)} was fastest";
        return $"{heading} on a {latest.Seconds:0.0} s English sample\n" +
            string.Join("\n", matches.Select(t =>
                $"{Name(t.Device)}   ·   {t.Milliseconds / 1000d:0.000} s   ·   {(t.Error == 0 ? "Exact match" : $"{t.Error:P1} word error rate")}"));
    }
}
