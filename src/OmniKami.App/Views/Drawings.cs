using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Styling;

namespace OmniKami.App.Views;

/// <summary>A mountain, the sun and a torii: over the sea by day, over a grid of light by night.</summary>
public sealed class Scene : Control
{
    private sealed record Paint(IBrush Sky, IBrush Sun, IBrush Mountain, IBrush Snow, IBrush Gate, IBrush Floor, IPen Line, IBrush Shade);

    private static readonly Paint Day = new(Fade(true, "#0A48AD", "#1E78D6", "#8FD3F5"), Fade(false, "#FFF6D6", "#FFD25E"), Fade(false, "#1F4FA8", "#123A86"), Brushes.White,
        Fade(false, "#E63A22", "#B81E10"), Fade(false, "#1C86DC", "#0A4FAF"), new Pen(Brush.Parse("#E6F6FF"), 2.4, lineCap: PenLineCap.Round), Shadow("#0A3E9A"));
    private static readonly Paint Night = new(Fade(false, "#140A30", "#3B1268", "#A21F74", "#FF6B5E"), Fade(false, "#FFE680", "#FF8A4F", "#F22E7C"), Fade(false, "#2B1556", "#1C0E3E"), Brush.Parse("#F3D6FF"),
        Brush.Parse("#12071F"), Fade(false, "#5A1C86", "#1A0F3A"), new Pen(Brush.Parse("#FF5FB0"), 1.8), Shadow("#140A30"));

    /// <summary>Only the sun and the gate, for the icon.</summary>
    public bool Emblem { get; init; }

    public Scene() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    internal static LinearGradientBrush Fade(bool slanted, params string[] colours)
    {
        var brush = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new(slanted ? 1 : 0, 1, RelativeUnit.Relative) };
        for (int i = 0; i < colours.Length; i++) brush.GradientStops.Add(new(Color.Parse(colours[i]), (double)i / (colours.Length - 1)));
        return brush;
    }

    /// <summary>Behind the words, on the left. It is gone before the mountain.</summary>
    private static LinearGradientBrush Shadow(string colour)
    {
        var c = Color.Parse(colour);
        Color Seen(byte a) => new(a, c.R, c.G, c.B);
        return new() { StartPoint = RelativePoint.TopLeft, EndPoint = new(1, 0, RelativeUnit.Relative), GradientStops = { new(Seen(225), 0), new(Seen(200), .5), new(Seen(0), 1) } };
    }

    public override void Render(DrawingContext c)
    {
        // Drawn on a sheet 640 wide and 210 high, against the right side; the emblem is a square of it.
        if (Emblem)
        {
            using var _ = c.PushTransform(Matrix.CreateScale(Bounds.Width / 220, Bounds.Height / 220));
            using var round = c.PushClip(new RoundedRect(new Rect(0, 0, 220, 220), 50));
            c.FillRectangle(Night.Sky, new(0, 0, 220, 220));
            Sun(c, Night.Sun, new(110, 104), 80);
            Torii(c, Night, new(110, 196), 1.75);
            return;
        }
        var paint = ActualThemeVariant == ThemeVariant.Dark ? Night : Day;
        double k = Bounds.Height / 210, left = Bounds.Width / k - 640; // how much more there is on the left
        using var clip = c.PushClip(new Rect(Bounds.Size));
        using var fit = c.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(left * k, 0));
        const double horizon = 160;
        c.FillRectangle(paint.Sky, new(-left, 0, left + 640, horizon));
        var some = new Random(7); // always the same sky
        if (paint == Night)
            for (int i = 0; i < 90; i++) { double r = .7 + some.NextDouble(); c.DrawEllipse(Brushes.White, null, new(some.Next(-1600, 640), some.Next(4, 110)), r, r); }

        Sun(c, paint.Sun, new(430, 104), 86);
        Fuji(c, paint);
        if (paint == Day) { Cloud(c, 520, 48, 1.15); Cloud(c, 256, 34, .8); }

        c.FillRectangle(paint.Floor, new(-left, horizon, left + 640, 50));
        if (paint == Night)
        {
            for (double x = -60; x <= 60; x++) c.DrawLine(paint.Line, new(430 + x * 20, horizon), new(430 + x * 78, 212));
            foreach (double y in new[] { horizon, 166, 175, 188, 206 }) c.DrawLine(paint.Line, new(-left, y), new(640, y));
        }
        else
            for (double y = 166; y < 210; y += 7)
                for (double x = -left + some.Next(60); x < 640; x += some.Next(50, 150)) c.DrawLine(paint.Line, new(x, y), new(x + (y - 150) * .55, y));
        Torii(c, paint, new(430, 199), 2);
        c.FillRectangle(paint.Shade, new(-left, 0, left + 250, 210));
    }

    internal static void Sun(DrawingContext c, IBrush fill, Point at, double r)
    {
        // Cut into strips that get thinner towards the water.
        var strips = new GeometryGroup { Children = { new RectangleGeometry(new(at.X - r, at.Y - r, 2 * r, r * 1.08)) } };
        for (int i = 0; i < 6; i++) strips.Children!.Add(new RectangleGeometry(new(at.X - r, at.Y + r * (.115 + i * .16), 2 * r, r * (.125 - i * .012))));
        using var inside = c.PushGeometryClip(strips);
        c.DrawEllipse(fill, null, at, r, r);
    }

    private static void Fuji(DrawingContext c, Paint paint)
    {
        var shape = Geometry.Parse("M 96,160 Q 232,142 282,62 L 290,66 300,61 308,66 316,62 Q 366,142 500,160 Z");
        c.DrawGeometry(paint.Mountain, null, shape);
        using var snow = c.PushGeometryClip(shape);
        Shape(c, paint.Snow, new(240, 50), new(360, 50), new(360, 112), new(340, 98), new(327, 114), new(313, 97), new(299, 118), new(286, 98), new(270, 113), new(258, 99), new(240, 112));
    }

    private static void Cloud(DrawingContext c, double x, double y, double k)
    {
        foreach (var (dx, dy, w) in new[] { (0d, 0d, 96d), (22, -10, 58), (-30, 10, 92) })
            c.DrawRectangle(Brushes.White, null, new Rect(x + dx * k, y + dy * k, w * k, 11 * k), 5.5 * k, 5.5 * k);
    }

    /// <param name="foot">Middle of the ground between the two pillars.</param>
    private static void Torii(DrawingContext c, Paint paint, Point foot, double k)
    {
        using var at = c.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(foot.X, foot.Y));
        c.DrawGeometry(paint.Gate, null, Geometry.Parse("M -45,-67 Q 0,-55 45,-67 L 41,-56 Q 0,-46 -41,-56 Z"));
        Shape(c, paint.Gate, new(-31, -41), new(31, -41), new(31, -35), new(-31, -35));
        Shape(c, paint.Gate, new(-3, -52), new(3, -52), new(3, -40), new(-3, -40));
        Shape(c, paint.Gate, new(-22, -54), new(-15.5, -54), new(-17.5, 0), new(-26, 0));
        Shape(c, paint.Gate, new(15.5, -54), new(22, -54), new(26, 0), new(17.5, 0));
    }

    private static void Shape(DrawingContext c, IBrush fill, params Point[] points) => c.DrawGeometry(fill, null, new PolylineGeometry(points, true));
}

/// <summary>The sun, listening: the louder the voice, the further its light gets. Asleep, there is no light around it.</summary>
public sealed class Sunrise : Control
{
    public static readonly StyledProperty<double> LevelProperty = AvaloniaProperty.Register<Sunrise, double>(nameof(Level));
    public static readonly StyledProperty<bool> AwakeProperty = AvaloniaProperty.Register<Sunrise, bool>(nameof(Awake));
    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public bool Awake { get => GetValue(AwakeProperty); set => SetValue(AwakeProperty, value); }

    private static readonly IBrush Day = Scene.Fade(false, "#F0502F", "#C4200F"), Night = Scene.Fade(false, "#FFE680", "#FF8A4F", "#F22E7C");

    static Sunrise() => AffectsRender<Sunrise>(LevelProperty, AwakeProperty);
    public Sunrise()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        Transitions = [new DoubleTransition { Property = LevelProperty, Duration = TimeSpan.FromMilliseconds(110) }];
    }

    public override void Render(DrawingContext c)
    {
        var fill = ActualThemeVariant == ThemeVariant.Dark ? Night : Day;
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double most = Math.Min(centre.X, centre.Y), r = most * .5;
        for (int ring = 3; Awake && ring > 0; ring--)
        {
            using var _ = c.PushOpacity(.36 - ring * .09);
            double far = r + (most - r) * ring / 3 * (.3 + .7 * Level);
            c.DrawEllipse(fill, null, centre, far, far);
        }
        Scene.Sun(c, fill, centre, r);
    }
}

/// <summary>What stands for the picture of a game that has none: always the same one for the same game.</summary>
public static class Cover
{
    private static readonly IBrush[] All = [Scene.Fade(true, "#E63A22", "#8C1257"), Scene.Fade(true, "#0B55C4", "#0A6E86"), Scene.Fade(true, "#7A35E0", "#2A1466"), Scene.Fade(true, "#B4470A", "#7A1238")];
    public static readonly IValueConverter Of = new FuncValueConverter<string, IBrush>(name => All[(name ?? "").Sum(c => c) % All.Length]);
}

/// <summary>The last minutes of play as the bars of a pocket game's screen. The line is what was asked for.</summary>
public sealed class Bars : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty = AvaloniaProperty.Register<Bars, IReadOnlyList<double>?>(nameof(Values));
    public static readonly StyledProperty<int?> TargetProperty = AvaloniaProperty.Register<Bars, int?>(nameof(Target));
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<Bars, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> MarkProperty = AvaloniaProperty.Register<Bars, IBrush?>(nameof(Mark));
    public IReadOnlyList<double>? Values { get => GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public int? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    static Bars() => AffectsRender<Bars>(ValuesProperty, TargetProperty, InkProperty, MarkProperty);

    public const int Count = 20;
    private const int Rows = 10;

    public override void Render(DrawingContext c)
    {
        if (Ink is not { } ink) return;
        double w = Bounds.Width / Count, h = Bounds.Height / Rows;
        var values = Values ?? [];
        double top = Math.Max(Target ?? 0, values.Count > 0 ? values.Max() : 60) * 1.1;
        c.FillRectangle(ink, new(0, Bounds.Height - 2, Bounds.Width, 2));
        for (int i = 0; i < values.Count; i++)
            for (int row = 0; row < Math.Round(values[i] / top * Rows); row++)
                c.FillRectangle(ink, new((Count - values.Count + i) * w + 1, Bounds.Height - (row + 1) * h, w - 3, h - 2.5));
        if (Target is { } t && Mark is { } mark)
        {
            double y = Bounds.Height * (1 - t / top);
            for (double x = 0; x < Bounds.Width; x += 12) c.FillRectangle(mark, new(x, y - 1.5, 7, 3));
        }
    }
}
