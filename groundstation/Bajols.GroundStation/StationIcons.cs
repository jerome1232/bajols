using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Bajols.GroundStation;

internal static class StationIcons
{
    // One shared viewbox keeps the wordmark still while switching themes.
    public static DrawingImage Create(ThemeVariant theme, IBrush accent, IBrush background)
    {
        var drawing = new DrawingGroup();
        void Fill(IBrush brush, string path) => drawing.Children.Add(new GeometryDrawing
        {
            Brush = brush, Geometry = StreamGeometry.Parse(path)
        });
        void Line(IBrush brush, string path, double width = 1.5) => drawing.Children.Add(new GeometryDrawing
        {
            Pen = new Pen(brush, width), Geometry = StreamGeometry.Parse(path)
        });

        if (theme == StationThemes.PixelArt)
        {
            // Original 24 by 12 pixel patrol sub at triple size.
            Fill(Brush.Parse("#7DEAB1"), "M0 15h9v3H0z M6 24h9v3H6z M3 9h3v3H3z M36 3h9v3h-6v6h-3z");
            Fill(Brush.Parse("#7295AB"), "M15 9h6v6h12V9h12v6h15v3h6v3h3v6h-6v3h-6v3H27v-3h-6v-3h-6z");
            Fill(Brush.Parse("#F9BA55"), "M15 9h6v6h39v3h6v3h3v3H24v-3h-9z M33 9h12v6H33z");
            Fill(Brush.Parse("#FFF0CA"), "M24 15h33v3H24z M60 18h3v3h-3z");
            Fill(Brush.Parse("#102235"), "M30 21h6v6h-6z M42 21h6v6h-6z M54 21h6v6h-6z");
            Fill(Brush.Parse("#7DEAB1"), "M30 21h3v3h-3z M42 21h3v3h-3z M54 21h3v3h-3z");
        }
        else if (theme == StationThemes.Green)
        {
            // Sonar sweep and returning arcs.
            Fill(accent, "M4 12L14 17H24V11H31V17H39Q47 17 51 22Q47 27 39 27H17L4 32L7 22Z");
            Line(background, "M14 22H42 M20 18V26 M27 18V26 M34 18V26");
            Line(accent, "M27 11V6H33 M53 16Q59 22 53 28 M58 11Q69 22 58 33 M63 6Q75 20 66 32", 2);
        }
        else if (theme == StationThemes.Amber)
        {
            // Sectioned hull with engineering ticks.
            Line(accent, "M5 11L18 16H51L61 19L67 24L61 28L51 30H18L5 34L9 23Z M28 16V10H40L44 16 M33 10V5H40", 2);
            Line(accent, "M9 23H66 M18 16V30 M28 16V30 M40 16V30 M51 16V30 M60 19V28 M4 5H22 M4 3V8 M10 4V7 M16 4V7 M22 3V8", 1);
            Fill(accent, "M31 19H37V27H31Z M50 4H67V7H50Z");
        }
        else if (theme == StationThemes.Blue)
        {
            // Stepped trace below the pressure hull.
            Fill(accent, "M3 8L15 14H27V8H38L42 14H55L64 17L68 20L58 24H15L3 28L7 18Z");
            Line(background, "M14 18H57 M15 21H46", 1);
            Line(accent, "M31 9V4H37 M16 31H26L29 28L33 34L38 27L41 31H66", 2);
            Fill(background, "M49 16H55V21H49Z");
        }
        else if (theme == StationThemes.DeepSea)
        {
            // A compact research sub with bubbles and a curling wake.
            Fill(Brush.Parse("#238998"), "M9 30Q18 24 29 29T50 30T71 27Q62 36 47 34T26 32T9 30Z");
            Fill(accent, "M11 9L24 15H32V9H43L47 14Q63 14 68 21Q65 27 46 27H26L11 22L15 17Z");
            Line(accent, "M36 10V5H42", 2);
            Fill(background, "M45 17H51V23H45Z M55 17Q64 17 64 21Q62 24 55 24Z");
            Line(Brush.Parse("#BEFFF5"), "M2 17A3 3 0 1 0 8 17A3 3 0 1 0 2 17 M16 5A2 2 0 1 0 20 5A2 2 0 1 0 16 5");
        }
        else if (theme == StationThemes.Dusk)
        {
            // Setting sun over a surfaced submarine.
            Fill(Brush.Parse("#FFAF82"), "M34 18A16 16 0 0 1 66 18Z");
            Line(background, "M33 14H67 M36 10H64");
            Fill(accent, "M4 15L16 20H26V13H36L40 20H52Q64 20 68 25H12Z");
            Line(accent, "M29 14V7H34 M3 29H37 M43 29H64 M17 33H50", 2);
            Line(background, "M30 16H35 M48 23H56", 2);
        }
        else
        {
            // Modern uses a two-tone streamlined hull.
            Fill(accent, "M9 8L23 15H32V9H43L47 15Q65 15 71 22Q65 30 42 30H25L9 34L14 22Z");
            Fill(Brush.Parse("#328192"), "M14 23H70Q62 30 42 30H25L9 34Z");
            Line(accent, "M37 10V4H44 M1 17H8 M4 22H10 M1 27H7", 2);
            Fill(background, "M30 19H35V24H30Z M40 19H45V24H40Z M50 19H55V24H50Z");
        }

        return new DrawingImage { Drawing = drawing, Viewbox = new Rect(0, 0, 72, 36) };
    }
}
