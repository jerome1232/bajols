using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Bajols.GroundStation.Views;

/// <summary>Renders a compact depth scale with crisp, block-shaped pixel-art marks.</summary>
public sealed class PixelDepthGauge : Control
{
    /// <summary>Identifies the measured depth in metres.</summary>
    public static readonly StyledProperty<double?> DepthMetresProperty =
        AvaloniaProperty.Register<PixelDepthGauge, double?>(nameof(DepthMetres));
    /// <summary>Identifies whether the depth marker is based on a fresh measurement.</summary>
    public static readonly StyledProperty<bool> HasDepthProperty =
        AvaloniaProperty.Register<PixelDepthGauge, bool>(nameof(HasDepth));
    /// <summary>Identifies the configured maximum depth in metres.</summary>
    public static readonly StyledProperty<double> MaximumDepthMetresProperty =
        AvaloniaProperty.Register<PixelDepthGauge, double>(nameof(MaximumDepthMetres), 4.5);
    /// <summary>Identifies the current depth warning brush.</summary>
    public static readonly StyledProperty<IBrush> DepthWarningBrushProperty =
        AvaloniaProperty.Register<PixelDepthGauge, IBrush>(nameof(DepthWarningBrush), Brushes.White);

    static PixelDepthGauge() =>
        AffectsRender<PixelDepthGauge>(DepthMetresProperty, HasDepthProperty,
            MaximumDepthMetresProperty, DepthWarningBrushProperty);

    /// <summary>Refreshes themed colors when the selected station palette changes.</summary>
    public PixelDepthGauge() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>Measured depth in metres, or null when no fresh measurement is available.</summary>
    public double? DepthMetres
    {
        get => GetValue(DepthMetresProperty);
        set => SetValue(DepthMetresProperty, value);
    }

    /// <summary>Whether the gauge should show a measured-depth marker.</summary>
    public bool HasDepth
    {
        get => GetValue(HasDepthProperty);
        set => SetValue(HasDepthProperty, value);
    }

    /// <summary>Configured maximum depth in metres.</summary>
    public double MaximumDepthMetres
    {
        get => GetValue(MaximumDepthMetresProperty);
        set => SetValue(MaximumDepthMetresProperty, value);
    }

    /// <summary>Current warning color for the depth marker and readout.</summary>
    public IBrush DepthWarningBrush
    {
        get => GetValue(DepthWarningBrushProperty);
        set => SetValue(DepthWarningBrushProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double width = Math.Floor(Bounds.Width);
        double height = Math.Floor(Bounds.Height);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        IBrush Color(string key) => (IBrush)this.FindResource(ActualThemeVariant, key)!;
        var accent = Color("StationAccent");
        var highlight = Color("StationHighlight");
        var muted = Color("StationMuted");
        var notice = Color("StationNotice");
        var warning = Brush.Parse("#F14959");
        void Block(IBrush brush, double x, double y, double blockWidth, double blockHeight) =>
            context.FillRectangle(brush, new Rect(x, y, blockWidth, blockHeight));
        void Label(string text, double x, double y, IBrush brush, double size = 8)
        {
            var font = new Typeface((FontFamily)this.FindResource(ActualThemeVariant, "StationFont")!);
            var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                font, size, brush);
            context.DrawText(label, new Point(x, y));
        }

        double barX = Math.Floor(width * 0.06);
        double barWidth = Math.Max(3, Math.Floor(width * 0.12));
        double trackTop = 2;
        double trackHeight = Math.Max(0, height - 4);
        double labelSize = Math.Clamp(width / 7, 5, 6);
        double currentLabelSize = Math.Clamp(width / 5.5, 6, 8);
        Block(accent, barX, trackTop, barWidth, trackHeight * 0.7);
        Block(notice, barX, trackTop + trackHeight * 0.7, barWidth, trackHeight * 0.2);
        Block(warning, barX, trackTop + trackHeight * 0.9, barWidth, trackHeight * 0.1);
        for (int tick = 0; tick <= 10; tick++)
        {
            double y = trackTop + trackHeight * tick / 10;
            double length = tick % 5 == 0 ? barWidth + 6 : barWidth + 3;
            Block(muted, barX - (length - barWidth) / 2, y, length, 1);
        }

        Label("0", barX + barWidth + 2, trackTop, muted, labelSize);
        Label($"{MaximumDepthMetres:0.#}", barX + barWidth + 2,
            Math.Max(trackTop, height - labelSize), muted, labelSize);
        if (HasDepth && double.IsFinite(MaximumDepthMetres) && MaximumDepthMetres > 0)
        {
            double y = trackTop + Math.Clamp((DepthMetres ?? 0) / MaximumDepthMetres, 0, 1) * trackHeight;
            Block(DepthWarningBrush, barX - 2, y - 1, barWidth + 4, 3);
            double labelY = Math.Clamp(y - currentLabelSize / 2,
                trackTop + labelSize, height - currentLabelSize * 2);
            Label($"{DepthMetres:0.#}m", barX + barWidth + 2, labelY,
                highlight, currentLabelSize);
        }
    }
}
