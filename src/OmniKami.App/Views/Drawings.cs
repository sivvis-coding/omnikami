using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using OmniKami.App.Models;

namespace OmniKami.App.Views;

/// <summary>Sora, the cat that the app is named after: a silhouette, and two yellow eyes that say how things go.</summary>
internal static class Cat
{
    public static readonly IBrush Yellow = Brush.Parse("#FFC52E");

    // Half of her, on a sheet of 200 by 200. The other half is the same in a mirror; they overlap a little so that no line is seen between them.
    private static readonly Geometry Face = Geometry.Parse("M 98,62 L 100,62 C 110,62 119,60 127,57 L 155,21 Q 162,13 164,24 L 170,84 C 173,110 160,135 137,149 C 125,156 112,160 100,160 L 98,160 Z"),
        Marks = Geometry.Parse("M 135,60 L 155,34 L 160,72 C 153,65 145,61 135,60 Z M 99.500,61.500 L 106.500,61.500 C 106.500,74 104,86 99.500,95 Z M 114,61.500 L 124.500,58 C 124,71 120,82 112.500,90 C 114.500,80 115,71 114,61.500 Z M 99.500,133.500 L 107.500,133.500 Q 111,133.500 108.500,136.500 L 100,144 L 99.500,144 Z"),
        Iris = Geometry.Parse("M 113,107.500 Q 131,100.500 150,101.500 C 151.500,115 142.500,125.500 131,125 C 121,124.500 114.500,117.500 113,107.500 Z"),
        Pupil = Geometry.Parse("M 125.500,103.300 Q 132,101.700 139,101.400 C 140.500,110 138,119 132,124 C 126.500,119 124,111 125.500,103.300 Z"),
        Closed = Geometry.Parse("M 115,106 Q 131,121 148,104"), Band = Geometry.Parse("M 16,112 C 16,22 184,22 184,112");

    /// <summary>The same on both sides.</summary>
    public static void Twice(DrawingContext c, Action half)
    {
        half();
        using var mirror = c.PushTransform(new Matrix(-1, 0, 0, 1, 200, 0));
        half();
    }

    public static void Eyes(DrawingContext c, Mood mood, IBrush pupil, IBrush? lids = null) => Twice(c, () =>
    {
        switch (mood)
        {
            case Mood.Asleep: c.DrawGeometry(null, new Pen(lids ?? Yellow, 6, lineCap: PenLineCap.Round), Closed); break;
            case Mood.Startled:
                c.DrawEllipse(Yellow, null, new(131.5, 109), 19, 19);
                c.DrawEllipse(pupil, null, new(131.5, 109), 6, 13);
                c.DrawEllipse(Brushes.White, null, new(136, 102), 3, 3);
                break;
            default:
                c.DrawGeometry(Yellow, null, Iris);
                c.DrawGeometry(pupil, null, Pupil);
                c.DrawEllipse(Brushes.White, null, new(135.3, 107.5), 2.5, 2.5);
                break;
        }
    });

    /// <summary>With her headphones on.</summary>
    public static void Head(DrawingContext c, Mood mood, IBrush fur, IBrush light, IBrush phones)
    {
        c.DrawGeometry(null, new Pen(phones, 12), Band);
        Twice(c, () =>
        {
            c.DrawGeometry(fur, null, Face);
            c.DrawGeometry(light, null, Marks);
            c.DrawRectangle(phones, null, new Rect(167, 82, 30, 60), 15, 15);
        });
        Eyes(c, mood, fur);
    }
}

/// <summary>The logo: a console with the ears of Sora, and she looks at you from the screen. Dark by day and white by night.</summary>
public sealed class Logo : Control
{
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<Logo, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> ScreenProperty = AvaloniaProperty.Register<Logo, IBrush?>(nameof(Screen));
    /// <summary>The console.</summary>
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    /// <summary>Its screen and its buttons.</summary>
    public IBrush? Screen { get => GetValue(ScreenProperty); set => SetValue(ScreenProperty, value); }

    private static readonly Geometry Ear = Geometry.Parse("M 127,66 L 152,32 Q 158,25 160,35 L 166,74 Z"),
        Body = Geometry.Parse("M 38,62 L 162,62 C 181,62 190,76 192,98 L 195,131 C 196,149 183,158 171,150 L 157,140 L 43,140 L 29,150 C 17,158 4,149 5,131 L 8,98 C 10,76 19,62 38,62 Z"),
        Cross = Geometry.Parse("M 22,106 h 8 v 5 h 5 v 8 h -5 v 5 h -8 v -5 h -5 v -8 h 5 Z");
    private static readonly IBrush Stick = Brush.Parse("#3D97E8");

    static Logo() => AffectsRender<Logo>(InkProperty, ScreenProperty);

    public override void Render(DrawingContext c)
    {
        double k = Math.Min(Bounds.Width, Bounds.Height) / 200;
        using var fit = c.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation((Bounds.Width - 200 * k) / 2, (Bounds.Height - 200 * k) / 2));
        Cat.Twice(c, () => c.DrawGeometry(Ink, new Pen(Ink, 4, lineJoin: PenLineJoin.Round), Ear));
        c.DrawGeometry(Ink, null, Body);
        c.DrawRectangle(Screen, null, new Rect(43, 73, 114, 57), 9, 9);
        // In the smallest icons nothing but the screen would be seen of them.
        if (Bounds.Width >= 24)
        {
            c.DrawEllipse(Stick, null, new(25, 91), 8.5, 8.5);
            c.DrawEllipse(Stick, null, new(175, 111), 8.5, 8.5);
            c.DrawGeometry(Screen, null, Cross);
            foreach (var (x, y) in new[] { (175, 82), (182.5, 89.5), (175, 97), (167.5, 89.5) }) c.DrawEllipse(Screen, null, new(x, y), 3.6, 3.6);
        }
        using var eyes = c.PushTransform(Matrix.CreateTranslation(-100, -112) * Matrix.CreateScale(.98, .98) * Matrix.CreateTranslation(100, 101));
        Cat.Eyes(c, Mood.Calm, Brush.Parse("#12263F"));
    }
}

/// <summary>Sora with her headphones on. The louder the voice, the wider the rings around her; when nobody has to be heard she sleeps.</summary>
public sealed class Listening : Control
{
    public static readonly StyledProperty<double> LevelProperty = AvaloniaProperty.Register<Listening, double>(nameof(Level));
    public static readonly StyledProperty<bool> AwakeProperty = AvaloniaProperty.Register<Listening, bool>(nameof(Awake));
    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public bool Awake { get => GetValue(AwakeProperty); set => SetValue(AwakeProperty, value); }

    private static readonly IBrush Sky = Cover.Fade("#4AA8F0", "#1660B8"), Fur = Brush.Parse("#12263F"), Phones = Brush.Parse("#D9EEFF");

    static Listening() => AffectsRender<Listening>(LevelProperty, AwakeProperty);
    public Listening() => Transitions = [new DoubleTransition { Property = LevelProperty, Duration = TimeSpan.FromMilliseconds(110) }];

    public override void Render(DrawingContext c)
    {
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double most = Math.Min(centre.X, centre.Y), r = most * .66;
        for (int ring = 3; Awake && ring > 0; ring--)
        {
            using var _ = c.PushOpacity(.40 - ring * .10);
            double far = r + (most - r) * ring / 3 * (.3 + .7 * Level);
            c.DrawEllipse(Sky, null, centre, far, far);
        }
        c.DrawEllipse(Sky, null, centre, r, r);
        using var place = c.PushTransform(Matrix.CreateTranslation(-100, -96) * Matrix.CreateScale(r / 135, r / 135) * Matrix.CreateTranslation(centre.X, centre.Y));
        Cat.Head(c, Awake ? Mood.Calm : Mood.Asleep, Fur, Brushes.White, Phones);
    }
}

/// <summary>What stands for the picture of a game that has none: always the same one for the same game.</summary>
public static class Cover
{
    private static readonly IBrush[] All = [Fade("#1F74C9", "#12407A"), Fade("#0F7B83", "#0B4552"), Fade("#6B54C6", "#352770"), Fade("#B4470A", "#6B2408")];
    internal static LinearGradientBrush Fade(string from, string to) =>
        new() { StartPoint = RelativePoint.TopLeft, EndPoint = RelativePoint.BottomRight, GradientStops = { new(Color.Parse(from), 0), new(Color.Parse(to), 1) } };
    public static readonly IValueConverter Of = new FuncValueConverter<string, IBrush>(name => All[(name ?? "").Sum(c => c) % All.Length]);
}

/// <summary>A ring with the ears of Sora that closes when the game reaches what was asked for. Without a limit, 60 closes it.</summary>
public sealed class Dial : Control
{
    /// <summary>Null while nothing is measured.</summary>
    public static readonly StyledProperty<double?> ValueProperty = AvaloniaProperty.Register<Dial, double?>(nameof(Value));
    public static readonly StyledProperty<int?> TargetProperty = AvaloniaProperty.Register<Dial, int?>(nameof(Target));
    public static readonly StyledProperty<Mood> MoodProperty = AvaloniaProperty.Register<Dial, Mood>(nameof(Mood));
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<Dial, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<Dial, IBrush?>(nameof(Track));
    public static readonly StyledProperty<IBrush?> FurProperty = AvaloniaProperty.Register<Dial, IBrush?>(nameof(Fur));
    public static readonly StyledProperty<IBrush?> InsideProperty = AvaloniaProperty.Register<Dial, IBrush?>(nameof(Inside));
    public double? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    public Mood Mood { get => GetValue(MoodProperty); set => SetValue(MoodProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public IBrush? Fur { get => GetValue(FurProperty); set => SetValue(FurProperty, value); }
    public IBrush? Inside { get => GetValue(InsideProperty); set => SetValue(InsideProperty, value); }

    static Dial() => AffectsRender<Dial>(ValueProperty, TargetProperty, MoodProperty, InkProperty, TrackProperty, FurProperty, InsideProperty);

    private static readonly Geometry Ear = Geometry.Parse("M 112,46 L 153,8 Q 161,2 162,12 L 170,72 Z");

    public override void Render(DrawingContext c)
    {
        using var fit = c.PushTransform(Matrix.CreateScale(Bounds.Width / 200, Bounds.Height / 200));
        const double r = 77;
        var centre = new Point(100, 114);
        Cat.Twice(c, () => c.DrawGeometry(Fur, new Pen(Fur, 3, lineJoin: PenLineJoin.Round), Ear));
        c.DrawEllipse(Track, null, centre, r + 8, r + 8);
        c.DrawEllipse(Inside, null, centre, r - 8, r - 8);
        double part = Math.Clamp((Value ?? 0) / (Target ?? 60), 0, 1);
        var ink = new Pen(Ink, 16, lineCap: PenLineCap.Round);
        // An arc that ends where it begins is nothing at all.
        if (part > .985) c.DrawEllipse(null, ink, centre, r, r);
        else if (part > 0)
        {
            var arc = new StreamGeometry();
            using (var draw = arc.Open())
            {
                draw.BeginFigure(centre - new Point(0, r), false);
                draw.ArcTo(centre + new Point(r * Math.Sin(part * Math.Tau), -r * Math.Cos(part * Math.Tau)), new(r, r), 0, part > .5, SweepDirection.Clockwise);
                draw.EndFigure(false);
            }
            c.DrawGeometry(null, ink, arc);
        }
        // The number goes under the eyes; without it, they are in the middle.
        using var eyes = c.PushTransform(Matrix.CreateTranslation(-100, -112) * Matrix.CreateScale(.86, .86) * Matrix.CreateTranslation(100, Value is null ? 114 : 80));
        Cat.Eyes(c, Mood, Brush.Parse("#12263F"), Fur);
    }
}

/// <summary>The last minutes of play. The broken line is what was asked for.</summary>
public sealed class Graph : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty = AvaloniaProperty.Register<Graph, IReadOnlyList<double>?>(nameof(Values));
    public static readonly StyledProperty<int?> TargetProperty = AvaloniaProperty.Register<Graph, int?>(nameof(Target));
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<Graph, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> MarkProperty = AvaloniaProperty.Register<Graph, IBrush?>(nameof(Mark));
    public IReadOnlyList<double>? Values { get => GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public int? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    static Graph() => AffectsRender<Graph>(ValuesProperty, TargetProperty, InkProperty, MarkProperty);

    public const int Count = 20;

    public override void Render(DrawingContext c)
    {
        var values = Values ?? [];
        double top = Math.Max(Target ?? 0, values.Count > 0 ? values.Max() : 60) * 1.15, step = Bounds.Width / (Count - 1);
        Point At(int i) => new(Bounds.Width - (values.Count - 1 - i) * step, Bounds.Height * (1 - values[i] / top));
        if (values.Count > 1)
        {
            Point[] line = [.. Enumerable.Range(0, values.Count).Select(At)];
            using (c.PushOpacity(.2)) c.DrawGeometry(Ink, null, new PolylineGeometry([new(line[0].X, Bounds.Height), .. line, new(Bounds.Width, Bounds.Height)], true));
            c.DrawGeometry(null, new Pen(Ink, 2.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), new PolylineGeometry(line, false));
        }
        if (Target is { } t) c.DrawLine(new Pen(Mark, 1.5, new DashStyle([4, 4], 0)), new(0, Bounds.Height * (1 - t / top)), new(Bounds.Width, Bounds.Height * (1 - t / top)));
    }
}
