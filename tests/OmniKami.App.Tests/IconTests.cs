using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using OmniKami.App.Views;

namespace OmniKami.App.Tests;

public class IconTests
{
    /// <summary>Draws the icon again when OMNIKAMI_SHOTS is set, to make Assets/omnikami.ico from it.</summary>
    [AvaloniaFact]
    public void The_icon_is_drawn_by_the_app()
    {
        foreach (int size in new[] { 16, 32, 48, 256 })
        {
            var emblem = new Scene { Emblem = true, Width = size, Height = size };
            emblem.Measure(new(size, size));
            emblem.Arrange(new(0, 0, size, size));
            using var image = new RenderTargetBitmap(new PixelSize(size, size));
            image.Render(emblem);
            if (Environment.GetEnvironmentVariable("OMNIKAMI_SHOTS") is { Length: > 0 } folder)
                image.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, $"icon-{size}.png"), PngBitmapEncoderOptions.Default);
        }
    }
}
