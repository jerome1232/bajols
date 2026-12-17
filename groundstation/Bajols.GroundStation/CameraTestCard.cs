using SkiaSharp;

namespace Bajols.GroundStation;

// Generate rotating, original underwater cartoons only for the simulated peer.
// Their JPEGs still traverse the same bounded BCP messages as a physical camera.
internal static class CameraTestCard
{
    internal static byte[] Create(byte size, uint id)
    {
        int width = 160 << size;
        int height = width * 3 / 4;
        using var pixels = new SKBitmap(width, height);
        using var canvas = new SKCanvas(pixels);
        canvas.Save();
        canvas.Scale(width / 160f, height / 120f);
        DrawSeabed(canvas);
        switch ((int)((id == 0 ? 0 : id - 1) % 3))
        {
            case 0:
                DrawReefBoss(canvas);
                DrawCaption(canvas, "REEF BOSS");
                break;
            case 1:
                DrawOctopusSign(canvas);
                DrawCaption(canvas, "OCTOPUS CROSSING");
                break;
            default:
                DrawFishingFish(canvas);
                DrawCaption(canvas, "CAUGHT A BOOT");
                break;
        }

        canvas.Restore();
        using var data = pixels.Encode(SKEncodedImageFormat.Jpeg, 82);
        return data.ToArray();
    }

    private static void DrawSeabed(SKCanvas canvas)
    {
        canvas.Clear(new SKColor(5, 37, 57));
        using var water = new SKPaint { Color = new SKColor(12, 72, 91), IsAntialias = true };
        canvas.DrawRect(0, 0, 160, 92, water);
        using var sand = new SKPaint { Color = new SKColor(124, 101, 63), IsAntialias = true };
        using var floor = new SKPath();
        floor.MoveTo(0, 96);
        floor.LineTo(35, 91);
        floor.LineTo(69, 98);
        floor.LineTo(112, 90);
        floor.LineTo(160, 96);
        floor.LineTo(160, 120);
        floor.LineTo(0, 120);
        floor.Close();
        canvas.DrawPath(floor, sand);

        using var bubble = new SKPaint
        {
            Color = new SKColor(157, 224, 232, 175),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true
        };
        foreach (var (x, y, radius) in new[] { (20f, 35f, 3f), (29f, 23f, 2f), (139f, 37f, 3f), (132f, 23f, 2f) })
        {
            canvas.DrawCircle(x, y, radius, bubble);
        }

        using var seaweed = new SKPaint
        {
            Color = new SKColor(46, 139, 102),
            StrokeWidth = 3,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        canvas.DrawLine(14, 105, 18, 87, seaweed);
        canvas.DrawLine(18, 94, 10, 89, seaweed);
        canvas.DrawLine(148, 105, 144, 86, seaweed);
        canvas.DrawLine(145, 95, 152, 90, seaweed);
    }

    private static void DrawReefBoss(SKCanvas canvas)
    {
        DrawFish(canvas, 75, 62, 1.35f, new SKColor(250, 162, 65));
        using var crown = new SKPath();
        crown.MoveTo(82, 43);
        crown.LineTo(80, 31);
        crown.LineTo(88, 37);
        crown.LineTo(94, 28);
        crown.LineTo(100, 37);
        crown.LineTo(108, 31);
        crown.LineTo(106, 44);
        crown.Close();
        using var gold = new SKPaint { Color = new SKColor(255, 211, 76), IsAntialias = true };
        canvas.DrawPath(crown, gold);
        using var trim = new SKPaint { Color = new SKColor(255, 241, 161), StrokeWidth = 2, IsAntialias = true };
        canvas.DrawLine(83, 43, 105, 43, trim);
    }

    private static void DrawOctopusSign(SKCanvas canvas)
    {
        using var tentacles = new SKPaint
        {
            Color = new SKColor(194, 110, 190),
            StrokeWidth = 6,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        foreach (int i in Enumerable.Range(0, 5))
        {
            float startX = 66 + i * 7;
            float endX = 52 + i * 13;
            using var path = new SKPath();
            path.MoveTo(startX, 66);
            path.CubicTo(startX - 6, 79, endX + 8, 78, endX, 91);
            canvas.DrawPath(path, tentacles);
        }

        using var head = new SKPaint { Color = new SKColor(223, 133, 206), IsAntialias = true };
        canvas.DrawOval(new SKRect(62, 37, 105, 75), head);
        using var eyeWhite = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var pupil = new SKPaint { Color = new SKColor(22, 38, 53), IsAntialias = true };
        canvas.DrawCircle(76, 55, 5, eyeWhite);
        canvas.DrawCircle(93, 55, 5, eyeWhite);
        canvas.DrawCircle(77, 56, 2, pupil);
        canvas.DrawCircle(92, 56, 2, pupil);

        using var sign = new SKPaint { Color = new SKColor(239, 218, 164), IsAntialias = true };
        using var outline = new SKPaint { Color = new SKColor(68, 51, 56), Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
        var signRect = new SKRect(112, 42, 156, 65);
        canvas.DrawRect(signRect, sign);
        canvas.DrawRect(signRect, outline);
        DrawText(canvas, "NO WAKE", 134, 56, 7, new SKColor(42, 51, 55));
    }

    private static void DrawFishingFish(SKCanvas canvas)
    {
        using var rod = new SKPaint
        {
            Color = new SKColor(225, 214, 174),
            StrokeWidth = 1.5f,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        canvas.DrawLine(75, 58, 103, 26, rod);
        canvas.DrawLine(103, 26, 123, 51, rod);
        DrawFish(canvas, 58, 65, 1.15f, new SKColor(82, 194, 196));

        using var boot = new SKPath();
        boot.MoveTo(118, 52);
        boot.LineTo(128, 52);
        boot.LineTo(128, 63);
        boot.LineTo(139, 63);
        boot.LineTo(139, 70);
        boot.LineTo(117, 70);
        boot.Close();
        using var leather = new SKPaint { Color = new SKColor(181, 111, 58), IsAntialias = true };
        canvas.DrawPath(boot, leather);
        using var sole = new SKPaint { Color = new SKColor(48, 47, 42), StrokeWidth = 2, IsAntialias = true };
        canvas.DrawLine(117, 70, 139, 70, sole);
    }

    private static void DrawFish(SKCanvas canvas, float x, float y, float scale, SKColor color)
    {
        canvas.Save();
        canvas.Translate(x, y);
        canvas.Scale(scale);
        using var dark = new SKPaint { Color = new SKColor(26, 57, 68), IsAntialias = true };
        using var body = new SKPaint { Color = color, IsAntialias = true };
        using var fin = new SKPaint { Color = new SKColor(255, 218, 130), IsAntialias = true };
        using var tail = new SKPath();
        tail.MoveTo(-22, 0);
        tail.LineTo(-36, -12);
        tail.LineTo(-36, 12);
        tail.Close();
        canvas.DrawPath(tail, body);
        using var dorsal = new SKPath();
        dorsal.MoveTo(-5, -10);
        dorsal.LineTo(3, -20);
        dorsal.LineTo(12, -10);
        dorsal.Close();
        canvas.DrawPath(dorsal, fin);
        canvas.DrawOval(new SKRect(-27, -13, 25, 13), body);
        using var pectoral = new SKPath();
        pectoral.MoveTo(-4, 1);
        pectoral.LineTo(8, 4);
        pectoral.LineTo(1, 10);
        pectoral.Close();
        canvas.DrawPath(pectoral, fin);
        using var eye = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var pupil = new SKPaint { Color = new SKColor(24, 39, 48), IsAntialias = true };
        canvas.DrawCircle(15, -4, 3.5f, eye);
        canvas.DrawCircle(16, -4, 1.5f, pupil);
        using var mouth = new SKPaint
        {
            Color = dark.Color,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.3f,
            IsAntialias = true
        };
        canvas.DrawArc(new SKRect(17, 0, 24, 6), 15, 145, false, mouth);
        canvas.Restore();
    }

    private static void DrawCaption(SKCanvas canvas, string caption)
    {
        using var backing = new SKPaint { Color = new SKColor(5, 26, 39, 230) };
        canvas.DrawRect(0, 101, 160, 19, backing);
        using var edge = new SKPaint { Color = new SKColor(92, 205, 194), StrokeWidth = 1 };
        canvas.DrawLine(0, 101, 160, 101, edge);
        DrawText(canvas, caption, 80, 115, 10, new SKColor(234, 245, 240));
    }

    private static void DrawText(SKCanvas canvas, string text, float x, float y, float size, SKColor color)
    {
        using var font = new SKFont(SKTypeface.Default, size);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawText(text, x, y, SKTextAlign.Center, font, paint);
    }
}
