using SkiaSharp;

namespace Bajols.GroundStation;

// Generate a changing test signal only on the simulated peer. Its JPEG must
// traverse the same bounded BCP messages as a physical camera.
internal static class CameraTestCard
{
    internal static byte[] Create(byte size, uint id)
    {
        int width = 160 << size;
        int height = width * 3 / 4;
        using var pixels = new SKBitmap(width, height);
        using var canvas = new SKCanvas(pixels);
        using var paint = new SKPaint();
        SKColor[] bars = [SKColors.White, SKColors.Yellow, SKColors.Cyan, SKColors.Green,
            SKColors.Magenta, SKColors.Red, SKColors.Blue, SKColors.Black];
        for (int i = 0; i < bars.Length; i++)
        {
            paint.Color = bars[i];
            canvas.DrawRect(i * width / 8, 0, width / 8, height, paint);
        }

        paint.Color = SKColors.Black;
        canvas.DrawRect(0, height * 0.65f, width, height * 0.35f, paint);
        paint.Color = SKColors.White;
        using var font = new SKFont(SKTypeface.Default, width / 14f);
        canvas.DrawText($"SIM  {id:D5}", width / 2f, height * 0.86f, SKTextAlign.Center, font, paint);
        using var data = pixels.Encode(SKEncodedImageFormat.Jpeg, 70);
        return data.ToArray();
    }
}
