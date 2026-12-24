using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SoraKami.App.Views;

namespace SoraKami.App.Tests;

public class IconTests
{
    /// <summary>Draws the icon again when SORAKAMI_SHOTS is set, to make those of Assets from it.</summary>
    [AvaloniaFact]
    public void The_icon_is_drawn_by_the_app()
    {
        foreach (var name in new[] { "black", "white", "sorakami" })
        foreach (int size in new[] { 16, 20, 24, 32, 48, 256 })
        {
            var (ink, screen) = (Brush.Parse("#12263F"), Brush.Parse("#FFFFFF"));
            if (name != "black") (ink, screen) = (screen, ink);
            Control emblem = new Logo { Ink = ink, Screen = screen };
            // That of the file is seen on anything, so it brings its own ground.
            if (name == "sorakami") emblem = new Border { Background = Cover.Fade("#4AA8F0", "#1660B8"), CornerRadius = new(size * .22), Padding = new(size * .06), Child = emblem };
            (emblem.Width, emblem.Height) = (size, size);
            emblem.Measure(new(size, size));
            emblem.Arrange(new(0, 0, size, size));
            using var image = new RenderTargetBitmap(new PixelSize(size, size));
            image.Render(emblem);
            if (Environment.GetEnvironmentVariable("SORAKAMI_SHOTS") is { Length: > 0 } folder)
                image.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, $"icon-{name}-{size}.png"), PngBitmapEncoderOptions.Default);
        }
    }
}
