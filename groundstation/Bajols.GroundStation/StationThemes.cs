using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Bajols.GroundStation;

internal static class StationThemes
{
    public static readonly ThemeVariant Green = new("Green CRT", ThemeVariant.Dark);
    public static readonly ThemeVariant Amber = new("Amber CRT", ThemeVariant.Dark);

    public static readonly ThemeVariant Blue = new("Blue CRT", ThemeVariant.Dark);
    public static readonly ThemeVariant DeepSea = new("Deep Sea", ThemeVariant.Dark);
    public static readonly ThemeVariant Dusk = new("Dusk", ThemeVariant.Dark);

    public static readonly FontFamily Monospace = new("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, Courier New, monospace");

    // Columns follow the order of the palettes in Register.
    private static readonly (string Key, string[] Values)[] Colors =
    [
        ("StationBackground", ["#101820", "#09130E", "#171006", "#070E1D", "#082026", "#191521"]),
        ("StationPanel", ["#1B2833", "#102219", "#291C0C", "#111F36", "#10333C", "#2C2238"]),
        ("StationMuted", ["#A9BAC8", "#A3C8A9", "#D5B78D", "#A8BEDF", "#A6C8CA", "#C9B7D1"]),
        ("StationNotice", ["#F2C879", "#F2D883", "#FFD99C", "#F3D38B", "#FFD58D", "#FFCB9B"]),
        ("StationNoticeBackground", ["#342D20", "#2F2A15", "#3B2A12", "#302A1C", "#392C20", "#402B28"]),
        ("StationOutline", ["#4B6C7D", "#527C5A", "#896336", "#5478AA", "#51818A", "#80668F"]),
        ("StationAccent", ["#69CCC4", "#83F49C", "#FFC36A", "#7CC6FF", "#51E1CF", "#E4ACF7"]),
        ("StationDisplay", ["#101C27", "#08150D", "#1A1106", "#081428", "#091F2B", "#201829"]),
        ("StationOverlay", ["#CC101C27", "#E608150D", "#E61A1106", "#E6081428", "#E6091F2B", "#E6201829"]),
        ("StationHighlight", ["#D4E7EC", "#D0FAD6", "#FFE2B9", "#DEEFFF", "#DEF8F5", "#F7E9FF"]),
        ("StationInnerGrid", ["#243B4B", "#25442D", "#513819", "#213B5B", "#20434C", "#42324F"]),
        ("StationCrosshair", ["#365162", "#395D41", "#684B24", "#34587E", "#35626C", "#604A70"]),
        ("StationMarker", ["#F2F6FA", "#E4FFE7", "#FFF0D4", "#EDF7FF", "#E8FFFC", "#FFF2FF"])
    ];

    public static void Register(IResourceDictionary resources)
    {
        var palettes = new[] { ThemeVariant.Dark, Green, Amber, Blue, DeepSea, Dusk };
        for (int index = 0; index < palettes.Length; index++)
        {
            var variant = palettes[index];
            resources.ThemeDictionaries.Add(variant, CreatePalette(index, variant == Green || variant == Amber || variant == Blue));
        }
    }

    private static ResourceDictionary CreatePalette(int paletteIndex, bool retro)
    {
        var resources = new ResourceDictionary();
        foreach (var (key, values) in Colors)
        {
            resources[key] = Brush.Parse(values[paletteIndex]);
        }

        resources["StationFont"] = retro ? Monospace : FontFamily.Default;
        resources["StationPanelRadius"] = new CornerRadius(retro ? 0 : 8);
        resources["StationInsetRadius"] = new CornerRadius(retro ? 0 : 6);
        resources["StationPhosphor"] = retro ? resources["StationAccent"] : Brushes.Transparent;
        if (retro)
        {
            resources["ControlCornerRadius"] = new CornerRadius(0);
            resources["OverlayCornerRadius"] = new CornerRadius(0);
        }

        if (paletteIndex != 0)
        {
            resources["SystemControlForegroundBaseHighBrush"] = resources["StationHighlight"];
            resources["SystemControlBackgroundBaseLowBrush"] = resources["StationOutline"];
            resources["SystemAccentColor"] = ((ISolidColorBrush)resources["StationAccent"]!).Color;
        }

        return resources;
    }
}
