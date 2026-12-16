using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Bajols.GroundStation.Views;

/// <summary>Decorative recessed plates beside the vehicle controls in the pixel art theme.</summary>
public sealed class PixelConsole : Control
{
    private static readonly IBrush Seam = Brush.Parse("#142331");
    private static readonly IBrush Rim = Brush.Parse("#486177");
    private static readonly IBrush Plate = Brush.Parse("#223346");
    private static readonly IBrush Stripe = Brush.Parse("#B08C54");

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        // The central gamepad diagram occupies 538 DIPs. Keep the art clear
        // of it and let each side expand with the window.
        double width = Math.Floor((Bounds.Width - 600) / 2);
        double height = Math.Floor(Bounds.Height);
        if (width < 150 || height < 160)
        {
            return;
        }

        DrawPlate(context, width, height);
        using (context.PushTransform(new Matrix(-1, 0, 0, 1, Bounds.Width, 0)))
        {
            DrawPlate(context, width, height);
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
            Block(Seam, 24, Math.Floor(h / 2) - 36 + 13 * i, 66, 7);
            Block(Rim, 24, Math.Floor(h / 2) - 29 + 13 * i, 66, 2);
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
