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
    public static readonly ThemeVariant PixelArt = new("Pixel Art", ThemeVariant.Dark);

    public static readonly FontFamily Monospace = new("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, Courier New, monospace");

    // Columns follow the order of the palettes in Register.
    private static readonly (string Key, string[] Values)[] Colors =
    [
        ("StationBackground", ["#101820", "#09130E", "#171006", "#070E1D", "#082026", "#191521", "#101824"]),
        ("StationPanel", ["#1B2833", "#102219", "#291C0C", "#111F36", "#10333C", "#2C2238", "#27394C"]),
        ("StationMuted", ["#A9BAC8", "#A3C8A9", "#D5B78D", "#A8BEDF", "#A6C8CA", "#C9B7D1", "#B6D3E0"]),
        ("StationNotice", ["#F2C879", "#F2D883", "#FFD99C", "#F3D38B", "#FFD58D", "#FFCB9B", "#FFD379"]),
        ("StationNoticeBackground", ["#342D20", "#2F2A15", "#3B2A12", "#302A1C", "#392C20", "#402B28", "#3B3027"]),
        ("StationOutline", ["#4B6C7D", "#527C5A", "#896336", "#5478AA", "#51818A", "#80668F", "#718DA1"]),
        ("StationAccent", ["#69CCC4", "#83F49C", "#FFC36A", "#7CC6FF", "#51E1CF", "#E4ACF7", "#7DEAB1"]),
        ("StationDisplay", ["#101C27", "#08150D", "#1A1106", "#081428", "#091F2B", "#201829", "#0B1521"]),
        ("StationOverlay", ["#CC101C27", "#E608150D", "#E61A1106", "#E6081428", "#E6091F2B", "#E6201829", "#EF152634"]),
        ("StationHighlight", ["#D4E7EC", "#D0FAD6", "#FFE2B9", "#DEEFFF", "#DEF8F5", "#F7E9FF", "#EAF5E9"]),
        ("StationInnerGrid", ["#243B4B", "#25442D", "#513819", "#213B5B", "#20434C", "#42324F", "#20384B"]),
        ("StationCrosshair", ["#365162", "#395D41", "#684B24", "#34587E", "#35626C", "#604A70", "#46718A"]),
        ("StationMarker", ["#F2F6FA", "#E4FFE7", "#FFF0D4", "#EDF7FF", "#E8FFFC", "#FFF2FF", "#FFF1CF"])
    ];

    public static void Register(IResourceDictionary resources)
    {
        var palettes = new[] { ThemeVariant.Dark, Green, Amber, Blue, DeepSea, Dusk, PixelArt };
        for (int index = 0; index < palettes.Length; index++)
        {
            var variant = palettes[index];
            resources.ThemeDictionaries.Add(variant, CreatePalette(index, variant));
        }
    }

    private static ResourceDictionary CreatePalette(int paletteIndex, ThemeVariant variant)
    {
        bool retro = variant == Green || variant == Amber || variant == Blue;
        bool pixelArt = variant == PixelArt;
        var resources = new ResourceDictionary();
        foreach (var (key, values) in Colors)
        {
            resources[key] = Brush.Parse(values[paletteIndex]);
        }

        resources["StationIconImage"] = StationIcons.Create(variant,
            (IBrush)resources["StationAccent"]!, (IBrush)resources["StationBackground"]!);
        bool square = retro || pixelArt;
        resources["StationPixelArt"] = pixelArt;
        resources["StationControlPanelStyle"] = pixelArt ? "pixel" :
            retro ? "crt" : variant == DeepSea ? "deep-sea" :
            variant == Dusk ? "dusk" : "standard";
        resources["StationInstrumentWell"] = pixelArt ? resources["StationDisplay"] : null;
        resources["StationSectionTitle"] = resources[pixelArt ? "StationAccent" : "StationMuted"];
        resources["StationFrame"] = new Thickness(pixelArt ? 2 : 0);
        resources["StationPanelPadding"] = new Thickness(pixelArt ? 14 : 16);
        resources["StationFont"] = square ? Monospace : FontFamily.Default;
        resources["StationPanelRadius"] = new CornerRadius(square ? 0 : 8);
        resources["StationInsetRadius"] = new CornerRadius(square ? 0 : 6);
        resources["StationPhosphor"] = retro ? resources["StationAccent"] : Brushes.Transparent;
        if (square)
        {
            resources["ControlCornerRadius"] = new CornerRadius(0);
            resources["OverlayCornerRadius"] = new CornerRadius(0);
        }

        if (pixelArt)
        {
            resources["ButtonBackground"] = Brush.Parse("#314B60");
            resources["ButtonBorderBrush"] = resources["StationOutline"];
            resources["ButtonForeground"] = resources["StationHighlight"];
            resources["ButtonBackgroundPointerOver"] = Brush.Parse("#406477");
            resources["ButtonBorderBrushPointerOver"] = resources["StationAccent"];
            resources["ButtonBackgroundPressed"] = Brush.Parse("#16594E");
            resources["ButtonBorderBrushPressed"] = resources["StationAccent"];
            resources["SliderThumbBackground"] = resources["StationAccent"];
            resources["SliderTrackFill"] = resources["StationOutline"];
            resources["ComboBoxBackground"] = resources["StationDisplay"];
            resources["ComboBoxBorderBrush"] = resources["StationOutline"];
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
