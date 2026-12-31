namespace DynamicIsland.Windows.Infrastructure;

internal enum SettingsPreviewMode { Compact, Expanded, Compare }

internal readonly record struct SettingsPreviewLayout(double NavigationWidth, double SideWidth, double TopHeight)
{
    public bool UsesRail => NavigationWidth == 76;

    public static SettingsPreviewLayout ForWindow(double width, double height, bool visible, SettingsPreviewMode mode)
    {
        // Leave enough space for the settings editor and its scrollbar at every display scale.
        const double navigation = 232;
        if (!visible) return new(navigation, 0, 0);
        if (width < 1220)
        {
            var compare = mode == SettingsPreviewMode.Compare;
            var target = compare ? Math.Clamp(height * .48, 256, 420) : Math.Clamp(height * .35, 172, 310);
            return new(navigation, 0, Math.Min(target, Math.Max(0, height - 156)));
        }
        return new(navigation, Math.Round(Math.Min(width - navigation - 536, width * .44)), 0);
    }
}
