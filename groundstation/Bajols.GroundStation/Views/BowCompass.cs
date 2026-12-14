using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Bajols.GroundStation.Views;

/// <summary>North-up alignment preview. Bearings increase clockwise from magnetic north.</summary>
internal sealed class BowCompass : Control
{
    internal double? Heading { get; private set; }
    internal double? BeforeAlignment { get; private set; }

    internal BowCompass()
    {
        Width = Height = 220;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    internal void Update(double? before, double? heading)
    {
        if (Heading == heading && BeforeAlignment == before)
        {
            return;
        }
        Heading = heading;
        BeforeAlignment = before;
        InvalidateVisual();
    }

    internal static Point BearingPoint(Point center, double degrees, double radius)
    {
        double radians = degrees * Math.PI / 180;
        return new(center.X + radius * Math.Sin(radians), center.Y - radius * Math.Cos(radians));
    }

    public override void Render(DrawingContext context)
    {
        Point center = new(Bounds.Width / 2, Bounds.Height / 2);
        double radius = Math.Min(center.X, center.Y) - 20;
        if (radius <= 0)
        {
            return;
        }
        IBrush Brush(string key) => (IBrush)this.FindResource(ActualThemeVariant, key)!;
        var face = Brush("StationDisplay");
        var accent = Brush("StationAccent");
        var muted = Brush("StationMuted");
        var notice = Brush("StationNotice");
        var tick = new Pen(Brush("StationOutline"), 1);
        var major = new Pen(muted, 1.5);
        var font = new Typeface((FontFamily)this.FindResource(ActualThemeVariant, "StationFont")!);
        void Label(string text, Point at, double size, IBrush brush)
        {
            var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, font, size, brush);
            context.DrawText(label, new Point(at.X - label.Width / 2, at.Y - label.Height / 2));
        }

        context.DrawEllipse(face, tick, center, radius, radius);
        for (int angle = 0; angle < 360; angle += 5)
        {
            bool longTick = angle % 30 == 0;
            context.DrawLine(longTick ? major : tick, BearingPoint(center, angle, radius - (longTick ? 10 : 5)),
                BearingPoint(center, angle, radius));
        }
        for (int i = 0; i < 4; i++)
        {
            Label("NESW"[i].ToString(), BearingPoint(center, i * 90, radius + 12), 14, i == 0 ? accent : muted);
        }
        if (Heading is not double bow || BeforeAlignment is not double before)
        {
            Label("No heading", center, 12, muted);
            return;
        }

        // A top-down hull and fins turn with the staged heading. Keep the bow label upright.
        Point Hull(double forward, double right = 0) =>
            BearingPoint(BearingPoint(center, bow, forward * radius), bow + 90, right * radius);
        context.DrawLine(new Pen(muted, 4), Hull(-.47, -.15), Hull(-.47, .15));
        context.DrawLine(new Pen(accent, 5), Hull(.17, -.24), Hull(.17, .24));
        using (context.PushTransform(Matrix.CreateRotation(bow * Math.PI / 180) * Matrix.CreateTranslation(center.X, center.Y)))
        {
            context.DrawEllipse(accent, null, default, radius * .11, radius * .51);
            context.DrawEllipse(face, null, new Point(0, -radius * .1), 4, 9);
        }
        Label("BOW", Hull(.64), 11, accent);
        var pointer = new Pen(accent, 3);
        context.DrawLine(pointer, Hull(.77, -.08), Hull(.89));
        context.DrawLine(pointer, Hull(.77, .08), Hull(.89));
        context.DrawEllipse(face, new Pen(notice, 2), BearingPoint(center, before, radius), 4, 4);
    }
}
