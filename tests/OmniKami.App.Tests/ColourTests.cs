using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;

namespace OmniKami.App.Tests;

/// <summary>By day and by night, everything has to be easy to read.</summary>
public class ColourTests
{
    private static readonly (string Ink, string Paper, double Least)[] Pairs =
    [
        ("Text", "Ground", 7), ("Text", "Card", 7), ("Text", "Key", 7), ("Text", "Picked", 7), ("Soft", "Ground", 4.5), ("Soft", "Card", 4.5),
        ("OnChosen", "Chosen", 4.5), ("OnMain", "Main", 4.5), ("Text", "Chosen", 7), ("Main", "Track", 3), ("Main", "Chosen", 3), ("Star", "Card", 3), ("Star", "Picked", 3),
        ("Fur", "Card", 7), ("Fur", "Ground", 7), ("Fur", "Screen", 7), ("Line", "Card", 2), ("Main", "Card", 3),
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
