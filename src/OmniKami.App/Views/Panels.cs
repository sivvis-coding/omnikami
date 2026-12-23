using Avalonia;
using Avalonia.Controls;

namespace OmniKami.App.Views;

/// <summary>As many equal columns as fit, sharing the whole width.</summary>
public class Tiles : Panel
{
    /// <summary>The narrowest a column can be.</summary>
    public double Least { get; set; } = 220;
    public double Gap { get; set; } = 18;

    private int Columns(double width) => Math.Clamp((int)((width + Gap) / (Least + Gap)), 1, Math.Max(1, Most));
    protected virtual int Most => int.MaxValue;

    protected override Size MeasureOverride(Size available) => new(available.Width, Place(available.Width, measure: true));
    protected override Size ArrangeOverride(Size final) { Place(final.Width, measure: false); return final; }

    /// <summary>Goes through the rows, each as high as its highest child. Returns the height of them all.</summary>
    private double Place(double width, bool measure)
    {
        var shown = Children.Where(c => c.IsVisible).ToArray();
        int columns = Columns(width);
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

/// <summary>Two halves side by side, or one under the other where they do not fit.</summary>
public sealed class Halves : Tiles
{
    public Halves() => (Least, Gap) = (420, 28);
    protected override int Most => 2;
}
