using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using OmniKami.App.Views;
using SkiaSharp;

namespace OmniKami.App.Tests;

/// <summary>By day and by night, everything has to be easy to read.</summary>
public class ColourTests
{
    private static readonly (string Ink, string Paper, double Least)[] Pairs =
    [
        ("Text", "Ground", 7), ("Text", "Card", 7), ("Text", "Key", 7), ("Text", "Picked", 7), ("Soft", "Ground", 4.5), ("Soft", "Card", 4.5),
        ("OnChosen", "Chosen", 4.5), ("OnMain", "Main", 4.5), ("OnSky", "Sky", 4.5), ("LcdInk", "Lcd", 7), ("LcdMark", "Lcd", 3), ("Star", "Card", 3), ("Star", "Picked", 3),
        ("Line", "Card", 2), ("Chosen", "Card", 3), ("Main", "Card", 3),
    ];

    [AvaloniaFact]
    public void Day_and_night_have_the_same_colours()
    {
        var all = (ResourceDictionary)AvaloniaXamlLoader.Load(new Uri("avares://OmniKami/Colours.axaml"));
        string[] Names(ThemeVariant v) => [.. ((ResourceDictionary)all.ThemeDictionaries[v]).Keys.Select(k => (string)k).Order()];
        Assert.Equal(Names(ThemeVariant.Light), Names(ThemeVariant.Dark));
    }

    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public void Words_stand_out_from_what_is_under_them(bool night)
    {
        var variant = night ? ThemeVariant.Dark : ThemeVariant.Light;
        foreach (var (ink, paper, least) in Pairs)
            foreach (var i in Of(ink, variant))
                foreach (var p in Of(paper, variant))
                    Assert.True(Contrast(i, p) >= least, $"{ink} on {paper} ({variant}): {Contrast(i, p):0.0}, needs {least}");
    }

    /// <param name="width">The window at its smallest and at its largest, and the widget.</param>
    [AvaloniaTheory]
    [InlineData(860, 146, 450, 90, 110, 4.5), InlineData(1920, 146, 450, 90, 110, 4.5), InlineData(470, 96, 272, 18, 72, 3)]
    public void The_landscape_leaves_room_for_the_words(int width, int height, int right, int top, int bottom, double least)
    {
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var scene = new ThemeVariantScope { RequestedThemeVariant = variant, Child = new Scene(), Width = width, Height = height };
            scene.Measure(new(width, height));
            scene.Arrange(new(0, 0, width, height));
            using var image = new RenderTargetBitmap(new PixelSize(width, height));
            image.Render(scene);
            using var file = new MemoryStream();
            image.Save(file, PngBitmapEncoderOptions.Default);
            file.Position = 0;
            using var pixels = SKBitmap.Decode(file);
            int hard = 0;
            for (int y = top; y < bottom; y++)
                for (int x = 22; x < right; x++)
                {
                    var under = pixels.GetPixel(x, y);
                    if (Contrast(Colors.White, Color.FromRgb(under.Red, under.Green, under.Blue)) < least) hard++;
                }
            Assert.True(hard < (bottom - top) * (right - 22) / 100, $"{variant}, {width} wide: {hard} points below {least}"); // a star here and there does no harm
        }
    }

    private static Color[] Of(string name, ThemeVariant variant)
    {
        Assert.True(Application.Current!.TryGetResource(name, variant, out var found), name);
        return found switch { ISolidColorBrush s => [s.Color], IGradientBrush g => [.. g.GradientStops.Select(s => s.Color)], _ => throw new InvalidOperationException(name) };
    }

    /// <summary>As the accessibility guidelines measure it: from 1 to 21.</summary>
    private static double Contrast(Color a, Color b)
    {
        static double Light(Color c)
        {
            static double Part(byte v) => v / 255.0 is var x && x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
            return .2126 * Part(c.R) + .7152 * Part(c.G) + .0722 * Part(c.B);
        }
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
