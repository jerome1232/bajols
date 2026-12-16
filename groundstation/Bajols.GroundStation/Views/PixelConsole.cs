using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Bajols.GroundStation.Views;

/// <summary>Draws the themed frame behind one group of vehicle controls.</summary>
public sealed class PixelConsole : Control
{
    private static readonly IBrush Seam = Brush.Parse("#142331");
    private static readonly IBrush Rim = Brush.Parse("#486177");
    private static readonly IBrush Plate = Brush.Parse("#223346");
    private static readonly IBrush Stripe = Brush.Parse("#B08C54");

    /// <summary>Refreshes the decorative panels whenever the selected theme changes.</summary>
    public PixelConsole()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double width = Math.Floor(Bounds.Width);
        double height = Math.Floor(Bounds.Height);
        if (width < 150 || height < 160)
        {
            return;
        }

        bool pixelArt = (bool)(this.FindResource(ActualThemeVariant, "StationPixelArt") ?? false)!;
        if (pixelArt)
        {
            DrawPlate(context, width, height);
        }
        else
        {
            DrawThemeFrame(context, width, height);
        }
    }

    private void DrawThemeFrame(DrawingContext context, double width, double height)
    {
        IBrush panel = (IBrush)this.FindResource(ActualThemeVariant, "StationPanel")!;
        IBrush display = (IBrush)this.FindResource(ActualThemeVariant, "StationDisplay")!;
        IBrush outline = (IBrush)this.FindResource(ActualThemeVariant, "StationOutline")!;
        IBrush accent = (IBrush)this.FindResource(ActualThemeVariant, "StationAccent")!;
        string style = (string)this.FindResource(ActualThemeVariant, "StationControlPanelStyle")!;
        bool rounded = style is "deep-sea" or "dusk" or "standard";
        double radius = rounded ? 8 : 0;
        context.DrawRectangle(panel, new Pen(outline, style == "crt" ? 2 : 1),
            new Rect(0, 0, width, height), radius, radius);
        context.DrawRectangle(display, null, new Rect(5, 5, width - 10, height - 10),
            Math.Max(radius - 2, 0), Math.Max(radius - 2, 0));

        if (style == "crt")
        {
            for (int i = 0; i < 4; ++i)
            {
                context.DrawRectangle(accent, null, new Rect(14 + i * 9, 14, 5, 4));
            }
        }
        else
        {
            context.DrawRectangle(accent, null, new Rect(14, 14, 24, 3));
            context.DrawLine(new Pen(outline, 1), new Point(14, height - 18), new Point(width - 14, height - 18));
            context.DrawEllipse(null, new Pen(accent, 1), new Rect(width - 30, 12, 12, 12));
        }
    }

    private static void DrawPlate(DrawingContext context, double w, double h)
    {
        void Block(IBrush brush, double x, double y, double width, double height) =>
            context.FillRectangle(brush, new Rect(x, y, width, height));

        Block(Seam, 0, 0, w, h);
        Block(Rim, 2, 2, w - 4, h - 4);
        Block(Plate, 2, 2, w - 4, h - 6);
        Block(Seam, 2, 30, w - 4, 2);
        Block(Seam, 2, h - 32, w - 4, 2);
        for (int i = 0; i < 6; ++i)
        {
            Block(Stripe, w - 100 + 12 * i, 10, 7, 5);
            Block(Stripe, w - 103 + 12 * i, 15, 7, 5);
            Block(Seam, 32 + 12 * i, h - 23, 7, 12);
            Block(Rim, 32 + 12 * i, h - 11, 7, 2);
        }

        foreach (double x in new[] { 12, w - 20 })
        {
            foreach (double y in new[] { 11, h - 20 })
            {
                Block(Rim, x, y, 8, 8);
                Block(Seam, x, y + 3, 8, 2);
            }
        }
    }
}
