namespace DynamicIsland.Windows.Models;

// Stored numerically in settings.json and exported presets. Keep the original order.
public enum QuotePlacement { Off, Compact, Expanded, Both }
public enum QuoteRotation { Static, EveryExpand, EveryMinute, Every5Minutes, Every15Minutes, Every30Minutes, EveryHour }

public static class QuoteOptions
{
    public static int NormalizeDisplaySeconds(int seconds) => seconds <= 0 ? 0 : Math.Clamp(seconds, 5, 30);
}
