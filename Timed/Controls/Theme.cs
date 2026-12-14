using Timed.Core.Data;

namespace Timed.Controls;

/// <summary>Colours for light and dark mode.</summary>
internal static class Theme
{
    private static bool Dark => Application.IsDarkModeEnabled;

    public static Color Surface => Dark ? Hex(0x191919) : Hex(0xffffff);
    public static Color Window => Dark ? Hex(0x202020) : Hex(0xf5f5f5);
    public static Color Ink => Dark ? Hex(0xefefef) : Hex(0x191919);
    public static Color InkSecondary => Dark ? Hex(0xa8a8a8) : Hex(0x5f5f5f);
    public static Color Grid => Dark ? Hex(0x303030) : Hex(0xe7e7e7);
    public static Color Axis => Dark ? Hex(0x555555) : Hex(0xc2c2c2);
    public static Color Planned => Dark ? Hex(0x262c34) : Hex(0xedf3fb);
    public static Color Today => Dark ? Hex(0x232323) : Hex(0xfafafa);
    public static Color Break => Dark ? Hex(0x4a4a4a) : Hex(0xd0d0d0);
    public static Color Untagged => Dark ? Hex(0x333333) : Hex(0xe9e9e9);
    public static Color UntaggedHatch => Dark ? Hex(0x707070) : Hex(0xa0a0a0);
    public static Color Accent => Dark ? Hex(0x338ced) : Hex(0x257de0);
    public static Color AccentTrack => Dark ? Hex(0x16324f) : Hex(0xcce3fd);
    public static Color Error => Dark ? Hex(0xf07a7a) : Hex(0xb3261e);

    // Chosen and ordered so neighbours stay distinct with colour-blind vision, in each mode.
    private static readonly Color[] Light8 = [.. new[] { 0x257de0, 0xf47230, 0x00b894, 0xf2a600, 0xee7fac, 0x008a17, 0x6a4ce2, 0xec4647 }.Select(Hex)];
    private static readonly Color[] Dark8 = [.. new[] { 0x338ced, 0xe76624, 0x00a888, 0xd28e05, 0xe24d8b, 0x0aac23, 0x9887ef, 0xeb6263 }.Select(Hex)];

    public static Color Of(Project project) =>
        project.CountsTowardsHours ? (Dark ? Dark8 : Light8)[project.ColourSlot % 8] : Break;

    /// <summary>Black or white, whichever is easier to read on this colour.</summary>
    public static Color InkOn(Color fill)
    {
        double luminance = 0.2126 * Linear(fill.R) + 0.7152 * Linear(fill.G) + 0.0722 * Linear(fill.B);
        return luminance > 0.179 ? Hex(0x0b0b0b) : Color.White;
    }

    private static double Linear(byte channel)
    {
        double c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    public static Icon AppIcon { get; } = new(typeof(Theme).Assembly.GetManifestResourceStream("icon")!);
}
