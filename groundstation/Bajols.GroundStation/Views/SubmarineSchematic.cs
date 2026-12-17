using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Bajols.GroundStation.Views;

/// <summary>Illustrates requested motion and buoyancy, independent of measured telemetry.</summary>
public sealed class SubmarineSchematic : Control
{
    /// <summary>Identifies the throttle input.</summary>
    public static readonly StyledProperty<double> ThrottleProperty =
        AvaloniaProperty.Register<SubmarineSchematic, double>(nameof(Throttle));
    /// <summary>Identifies the buoyancy input.</summary>
    public static readonly StyledProperty<double> BuoyancyProperty =
        AvaloniaProperty.Register<SubmarineSchematic, double>(nameof(Buoyancy));
    /// <summary>Identifies the starboard-positive rudder command.</summary>
    public static readonly StyledProperty<double> RudderProperty =
        AvaloniaProperty.Register<SubmarineSchematic, double>(nameof(Rudder));
    /// <summary>Identifies the downward-positive dive-plane command.</summary>
    public static readonly StyledProperty<double> DivePlaneProperty =
        AvaloniaProperty.Register<SubmarineSchematic, double>(nameof(DivePlane));

    static SubmarineSchematic() =>
        AffectsRender<SubmarineSchematic>(ThrottleProperty, BuoyancyProperty, RudderProperty, DivePlaneProperty);

    /// <summary>Signed forward effort.</summary>
    public double Throttle
    {
        get => GetValue(ThrottleProperty);
        set => SetValue(ThrottleProperty, value);
    }

    /// <summary>Requested buoyancy from negative to positive.</summary>
    public double Buoyancy
    {
        get => GetValue(BuoyancyProperty);
        set => SetValue(BuoyancyProperty, value);
    }

    /// <summary>Signed rudder command, with positive values turning starboard.</summary>
    public double Rudder
    {
        get => GetValue(RudderProperty);
        set => SetValue(RudderProperty, value);
    }

    /// <summary>Signed dive-plane command, with positive values requesting a dive.</summary>
    public double DivePlane
    {
        get => GetValue(DivePlaneProperty);
        set => SetValue(DivePlaneProperty, value);
    }

    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private double phase;
    private double fill = 0.5;
    private int tick;
    // Negative frames count down the quiet interval between crossings.
    private int fishFrame = -80;
    private bool swimLeft;
    private int fishDepth = 65;

    /// <summary>Animates only while attached and shown.</summary>
    public SubmarineSchematic()
    {
        timer.Tick += (_, _) =>
        {
            phase = (phase + Throttle * 0.62) % Math.Tau;
            double target = (1 - Buoyancy) / 2;
            fill += Math.Clamp(target - fill, -0.035, 0.035);
            tick = (tick + 1) % 240;
            if (++fishFrame >= 160)
            {
                fishFrame = -Random.Shared.Next(300, 601);
                swimLeft = Random.Shared.Next(2) == 0;
                fishDepth = Random.Shared.Next(2) == 0 ? 13 : 65;
            }
            InvalidateVisual();
        };
        AttachedToVisualTree += (_, _) => timer.IsEnabled = IsVisible;
        DetachedFromVisualTree += (_, _) => timer.Stop();
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty)
            {
                timer.IsEnabled = IsVisible && VisualRoot is not null;
            }
        };
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double scale = Math.Min(Bounds.Width / 144, Bounds.Height / 80);
        if (scale <= 0)
        {
            return;
        }

        using var viewport = context.PushClip(new Rect(0, 0, Bounds.Width, Bounds.Height));
        using var transform = context.PushTransform(new Matrix(scale, 0, 0, scale,
            Bounds.Width - 144 * scale, (Bounds.Height - 80 * scale) / 2));

        IBrush Color(string key) => (IBrush)this.FindResource(ActualThemeVariant, key)!;
        var line = Color("StationOutline");
        var hull = Color("StationDisplay");
        var light = Color("StationMuted");
        var water = Color("StationAccent");
        var lamp = Color("StationNotice");
        void Block(IBrush brush, double x, double y, double w, double h) =>
            context.FillRectangle(brush, new Rect(x, y, w, h));

        if (fishFrame >= 0)
        {
            double x = swimLeft ? 160 - fishFrame : fishFrame;
            double y = fishDepth + Math.Round(1.5 * Math.Sin(fishFrame * 0.13));
            using var clip = context.PushClip(new Rect(8, 8, 144, 64));
            using var fish = context.PushTransform(new Matrix(swimLeft ? -1 : 1, 0, 0, 1, x, y));
            int tail = fishFrame % 10 < 5 ? 3 : 1;
            Block(line, -4 - tail, -2, tail, 4);
            Block(line, -4, -1, 2, 2);
            Block(water, -2, -1, 8, 2);
            Block(water, -1, -2, 5, 4);
            Block(line, 0, -3, 2, 1);
            Block(hull, 3, -1, 1, 1);
        }

        // Sail, periscope and tail fins.
        Block(line, 89, 17, 2, 10);
        Block(light, 89, 16, 6, 2);
        Block(lamp, 94, 16, 2, 2);
        Block(line, 77, 25, 21, 9);
        Block(hull, 78, 26, 19, 7);
        Block(line, 73, 29, 29, 5);
        for (int x = 81; x <= 93; x += 4)
        {
            Block(water, x, 27, 2, 1);
        }

        double rudder = double.IsFinite(Rudder) ? Math.Clamp(Rudder, -1, 1) : 0;
        double rudderForeshortening = 1 - 0.7 * Math.Abs(rudder);
        using (context.PushTransform(new Matrix(rudderForeshortening, 0, 0, 1,
                   33 * (1 - rudderForeshortening), 0)))
        {
            Block(line, 28, 30, 5, 30);
            Block(line, 33, 34, 5, 22);
        }

        Block(light, 20, 44, 14, 2);

        // Stepped hull silhouette, with a narrow highlight along the upper edge.
        void Shell(IBrush brush, int inset)
        {
            Block(brush, 28 + inset, 41 + inset, 116 - 2 * inset, 8 - 2 * inset);
            Block(brush, 38 + inset, 37 + inset, 103 - 2 * inset, 16 - 2 * inset);
            Block(brush, 46 + inset, 34 + inset, 91 - 2 * inset, 22 - 2 * inset);
            Block(brush, 56 + inset, 32 + inset, 74 - 2 * inset, 26 - 2 * inset);
        }
        Shell(line, 0);
        Shell(hull, 1);
        Block(light, 56, 32, 74, 1);
        Block(line, 48, 52, 87, 1);
        Block(lamp, 141, 43, 2, 3);
        for (int x = 112; x <= 128; x += 8)
        {
            Block(line, x, 41, 5, 5);
            Block(water, x + 1, 42, 3, 3);
        }

        double divePlane = double.IsFinite(DivePlane) ? Math.Clamp(DivePlane, -1, 1) : 0;
        using (context.PushTransform(Matrix.CreateRotation(-divePlane * 0.45) * Matrix.CreateTranslation(35, 45)))
        {
            Block(line, -7, -1, 8, 3);
            Block(water, -6, 0, 6, 1);
        }

        // The two cutaways show the commanded ballast state.
        int level = (int)Math.Round(fill * 10);
        foreach (int x in new[] { 56, 82 })
        {
            Block(line, x, 37, 23, 14);
            Block(hull, x + 1, 38, 21, 12);
            if (level > 0)
            {
                Block(water, x + 2, 49 - level, 19, level);
            }

            for (int y = 40; y <= 48; y += 3)
            {
                Block(line, x + 1, y, 3, 1);
            }
        }

        // Project three rotating blades onto the side elevation.
        for (int i = 0; i < 3; i++)
        {
            double angle = phase + i * Math.Tau / 3;
            for (int r = 2; r <= 10; r++)
            {
                Block(Math.Sin(angle) >= 0 ? light : line,
                    19 + Math.Round(r * Math.Sin(angle) * 0.24),
                    44 + Math.Round(r * Math.Cos(angle)), 2, 2);
            }
        }
        Block(water, 18, 43, 5, 4);

        using var bubbles = context.PushOpacity(0.62);
        for (int i = 0; i < 6; i++)
        {
            double rise = ((tick + i * 19) % 120) / 120.0;
            double x = 13 + i % 3 * 3 + Math.Round(2 * Math.Sin(rise * 7 + i));
            double y = 39 - Math.Round(28 * rise);
            Block(line, x, y, i % 2 + 1, i % 2 + 1);
        }
    }
}
