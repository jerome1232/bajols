using System.Numerics;
using Avalonia;
using Avalonia.Media;

namespace Bajols.GroundStation.Views;

public sealed partial class SubmarineScene
{
    /// <summary>Enables the limited-palette attitude display independently of CRT tint.</summary>
    public static readonly StyledProperty<bool> PixelArtProperty =
        AvaloniaProperty.Register<SubmarineScene, bool>(nameof(PixelArt));

    /// <summary>Render the live mesh on a coarse pixel grid.</summary>
    public bool PixelArt
    {
        get => GetValue(PixelArtProperty);
        set => SetValue(PixelArtProperty, value);
    }

    private static readonly Pen ChartGrid = new(Brush.Parse("#162C3C"), 1);
    private static readonly IBrush Bracket = Brush.Parse("#7DEAB1");
    private static readonly IBrush[] HullShades =
        [Brush.Parse("#985634"), Brush.Parse("#DA803D"), Brush.Parse("#F9BA55"), Brush.Parse("#FFECB0")];
    private static readonly IBrush[] FinShades =
        [Brush.Parse("#38536D"), Brush.Parse("#5985A0"), Brush.Parse("#95C7CF"), Brush.Parse("#DAF0DE")];

    private void DrawPixelGrid(DrawingContext context)
    {
        double w = Bounds.Width;
        double h = Bounds.Height;
        for (double x = Math.Round(w / 2) % 32; x < w; x += 32)
        {
            context.DrawLine(ChartGrid, new Point(x, 0), new Point(x, h));
        }
        for (int y = 0; y < h; y += 32)
        {
            context.DrawLine(ChartGrid, new Point(0, y), new Point(w, y));
        }

        foreach (int dx in new[] { 1, -1 })
        {
            foreach (int dy in new[] { 1, -1 })
            {
                double x = dx > 0 ? 0 : w - 3;
                double y = dy > 0 ? 0 : h - 3;
                context.FillRectangle(Bracket, new Rect(dx > 0 ? x : x - 15, y, 18, 3));
                context.FillRectangle(Bracket, new Rect(x, dy > 0 ? y : y - 15, 3, 18));
            }
        }
    }

    // Use the same pose and camera as the compass and sonar. Rasterize facets
    // into horizontal runs so even diagonal edges use whole square pixels.
    private void DrawPixelHull(DrawingContext context, Quaternion rotation)
    {
        const int pixel = 3;
        var faces = new List<(double Depth, Point[] Points, IBrush Shade)>(Mesh.Length);
        foreach (var face in Mesh)
        {
            var world = face.Vertices.Select(v => Vector3.Transform(v, rotation)).ToArray();
            var normal = Vector3.Normalize(Vector3.Cross(world[1] - world[0], world[2] - world[0]));
            int level = Math.Clamp((int)Math.Round(1 + 2 * Vector3.Dot(normal, Light)), 0, 3);
            var shades = face.Color == HullColor ? HullShades : FinShades;
            faces.Add((world.Average(Depth), world.Select(Project).ToArray(), shades[level]));
        }

        // Portholes sit on the straight midship section on either side.
        // Hide the windows at grazing angles so they cannot extend past the silhouette.
        foreach (int side in new[] { -1, 1 })
        {
            if (Depth(Vector3.Transform(side * Vector3.UnitX, rotation)) > -0.65)
            {
                continue;
            }

            for (int i = 0; i < 3; ++i)
            {
                var port = Vector3.Transform(new Vector3(side * 0.47f, 0.16f, -0.42f + i * 0.62f), rotation);
                Point center = Project(port);
                double x = Math.Round(center.X / pixel) * pixel;
                double y = Math.Round(center.Y / pixel) * pixel;
                faces.Add((Depth(port), [new(x - 3, y - 3), new(x + 6, y - 3), new(x + 6, y + 6), new(x - 3, y + 6)], FinShades[0]));
                faces.Add((Depth(port) - 0.01, [new(x, y), new(x + 3, y), new(x + 3, y + 3), new(x, y + 3)], Bracket));
            }
        }

        faces.Sort((a, b) => b.Depth.CompareTo(a.Depth));
        foreach (var (_, points, shade) in faces)
        {
            int first = (int)Math.Ceiling(points.Min(p => p.Y) / pixel - 0.5);
            int last = (int)Math.Ceiling(points.Max(p => p.Y) / pixel - 0.5);
            for (int row = first; row < last; row++)
            {
                double y = (row + 0.5) * pixel;
                double left = double.MaxValue, right = double.MinValue;
                var a = points[^1];
                foreach (var b in points)
                {
                    if ((a.Y > y) != (b.Y > y))
                    {
                        double x = a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y);
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                    }
                    a = b;
                }

                double start = Math.Ceiling(left / pixel - 0.5);
                double end = Math.Ceiling(right / pixel - 0.5);
                if (end > start)
                {
                    context.FillRectangle(shade, new Rect(start * pixel, row * pixel, (end - start) * pixel, pixel));
                }
            }
        }
    }
}
