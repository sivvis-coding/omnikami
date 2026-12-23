using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OmniKami.App.Views;

/// <summary>The colours of the app: ink printed on warm paper. Dark on light everywhere, and nothing faint.</summary>
public static class Palette
{
    public static readonly IBrush Paper = Brush.Parse("#F7ECD4"), Card = Brush.Parse("#FFFBF0"), Ink = Brush.Parse("#1A1F38"),
        Vermilion = Brush.Parse("#BF2C17"), Mustard = Brush.Parse("#EBAA1E"), Teal = Brush.Parse("#0E625F"), Lcd = Brush.Parse("#CBD5B1"), LcdInk = Brush.Parse("#1B2416");
}

/// <summary>A striped sun, a mountain and a torii over a grid that runs to the horizon.</summary>
public sealed class Scene : Control
{
    /// <summary>Only the sun and the gate, for the icon.</summary>
    public bool Emblem { get; init; }

    public override void Render(DrawingContext c)
    {
        // Drawn on a sheet 640 wide and 210 high; the emblem is a square of it.
        if (Emblem)
        {
            using var _ = c.PushTransform(Matrix.CreateScale(Bounds.Width / 220, Bounds.Height / 220));
            c.DrawRectangle(Palette.Paper, new Pen(Palette.Ink, 10), new RoundedRect(new Rect(5, 5, 210, 210), 44));
            Sun(c, new(110, 104), 78);
            Torii(c, new(110, 186), 1.55);
            return;
        }
        double k = Bounds.Height / 210;
        using var clip = c.PushClip(new Rect(Bounds.Size));
        using var fit = c.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(Bounds.Width - 640 * k, 0));
        const double horizon = 158;

        // Three stripes that come from the left and dive behind the sun.
        var colours = new[] { Palette.Vermilion, Palette.Mustard, Palette.Teal };
        for (int i = 0; i < 3; i++)
        {
            double y = 60 + i * 15;
            var path = new StreamGeometry();
            using (var g = path.Open())
            {
                g.BeginFigure(new(-2000, y), false);
                g.LineTo(new(190 - i * 6, y));
                g.LineTo(new(290 - i * 6, y + 100));
                g.EndFigure(false);
            }
            c.DrawGeometry(null, new Pen(colours[i], 10, lineJoin: PenLineJoin.Round), path);
        }

        Sun(c, new(430, 104), 90);
        Shape(c, Palette.Teal, new(190, horizon), new(288, 74), new(310, 74), new(420, horizon));
        Shape(c, Palette.Card, new(264, 94), new(288, 74), new(310, 74), new(336, 94), new(322, 90), new(311, 101), new(299, 91), new(284, 102), new(275, 92));

        c.FillRectangle(Palette.Paper, new(-2000, horizon, 2700, 60));
        var line = new Pen(Palette.Ink, 2.5);
        for (int i = -13; i <= 14; i++) c.DrawLine(line, new(430 + i * 22, horizon), new(430 + i * 74, 212));
        foreach (double y in new[] { horizon, 165, 176, 192 }) c.DrawLine(line, new(-2000, y), new(700, y));
        Torii(c, new(430, 192), 1.9);
    }

    private static void Sun(DrawingContext c, Point at, double r)
    {
        c.DrawEllipse(Palette.Vermilion, null, at, r, r);
        using var inside = c.PushGeometryClip(new EllipseGeometry(new Rect(at.X - r - 1, at.Y - r - 1, 2 * r + 2, 2 * r + 2)));
        for (int i = 0; i < 6; i++) c.FillRectangle(Palette.Paper, new(at.X - r - 1, at.Y + r * (.02 + i * .17), 2 * r + 2, r * (.025 + i * .014)));
    }

    /// <param name="foot">Middle of the ground between the two pillars.</param>
    private static void Torii(DrawingContext c, Point foot, double k)
    {
        using var at = c.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(foot.X, foot.Y));
        Shape(c, Palette.Ink, new(-42, -62), new(-20, -57), new(20, -57), new(42, -62), new(39, -52), new(20, -48), new(-20, -48), new(-39, -52));
        Shape(c, Palette.Ink, new(-31, -39), new(31, -39), new(31, -33), new(-31, -33));
        Shape(c, Palette.Ink, new(-3, -50), new(3, -50), new(3, -37), new(-3, -37));
        Shape(c, Palette.Ink, new(-23, -50), new(-16, -50), new(-18, 0), new(-27, 0));
        Shape(c, Palette.Ink, new(16, -50), new(23, -50), new(27, 0), new(18, 0));
    }

    private static void Shape(DrawingContext c, IBrush fill, params Point[] points) => c.DrawGeometry(fill, null, new PolylineGeometry(points, true));
}

/// <summary>The last minutes of play as the bars of a pocket game's screen. The line is what was asked for.</summary>
public sealed class Bars : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty = AvaloniaProperty.Register<Bars, IReadOnlyList<double>?>(nameof(Values));
    public static readonly StyledProperty<int?> TargetProperty = AvaloniaProperty.Register<Bars, int?>(nameof(Target));
    public IReadOnlyList<double>? Values { get => GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public int? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    static Bars() => AffectsRender<Bars>(ValuesProperty, TargetProperty);

    public const int Count = 20;
    private const int Rows = 10;

    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width / Count, h = Bounds.Height / Rows;
        var values = Values ?? [];
        double top = Math.Max(Target ?? 0, values.Count > 0 ? values.Max() : 60) * 1.1;
        c.FillRectangle(Palette.LcdInk, new(0, Bounds.Height - 2, Bounds.Width, 2));
        for (int i = 0; i < values.Count; i++)
            for (int row = 0; row < Math.Round(values[i] / top * Rows); row++)
                c.FillRectangle(Palette.LcdInk, new((Count - values.Count + i) * w + 1, Bounds.Height - (row + 1) * h, w - 3, h - 2.5));
        if (Target is { } t)
        {
            double y = Bounds.Height * (1 - t / top);
            for (double x = 0; x < Bounds.Width; x += 12) c.FillRectangle(Palette.Vermilion, new(x, y - 1.5, 7, 3));
        }
    }
}
