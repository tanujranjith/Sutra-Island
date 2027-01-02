namespace DynamicIsland.Windows.Models;

public sealed record WeatherInfo(string TempText, string Glyph, string Description, string City)
{
    public string Range { get; init; } = "";
    public IReadOnlyList<string> HourGlyphs { get; init; } = [];
    public IReadOnlyList<string> Hours { get; init; } = [];
}

public sealed record SystemStats(int CpuPercent, int RamPercent, string NetworkText, double NetBytesPerSec = 0,
    bool HasCpu = true, bool HasRam = true, bool HasNetwork = true)
{
    public static readonly SystemStats Empty = new(0, 0, "—", 0, false, false, false);
}
