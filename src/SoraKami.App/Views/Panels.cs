using Avalonia;
using Avalonia.Controls;

namespace SoraKami.App.Views;

/// <summary>As many equal columns as fit, sharing the whole width.</summary>
public sealed class Tiles : Panel
{
    /// <summary>The narrowest a column can be.</summary>
    public double Least { get; set; }
    public double Gap { get; set; }
    /// <summary>The most columns there can be. With it, those that there are take all of the width.</summary>
    public int Most { get; set; } = int.MaxValue;

    protected override Size MeasureOverride(Size available) => new(available.Width, Place(available.Width, measure: true));
    protected override Size ArrangeOverride(Size final) { Place(final.Width, measure: false); return final; }

    /// <summary>Goes through the rows, each as high as its highest child. Returns the height of them all.</summary>
    private double Place(double width, bool measure)
    {
        var shown = Children.Where(c => c.IsVisible).ToArray();
        int columns = Math.Clamp((int)((width + Gap) / (Least + Gap)), 1, Most == int.MaxValue ? Most : Math.Clamp(shown.Length, 1, Most));
        double each = (width - Gap * (columns - 1)) / columns, y = 0;
        foreach (var row in shown.Chunk(columns))
        {
            if (measure) foreach (var c in row) c.Measure(new(each, double.PositiveInfinity));
            double high = row.Max(c => c.DesiredSize.Height);
            if (!measure) for (int i = 0; i < row.Length; i++) row[i].Arrange(new(i * (each + Gap), y, each, high));
            y += high + Gap;
        }
        return Math.Max(0, y - Gap);
    }
}
