using Avalonia;

namespace OmniKami.App;

internal static class EntryPoint
{
    [STAThread]
    public static int Main(string[] args)
    {
        App.Demo = args.Contains("--demo");
        App.Background = args.Contains("--background");
        App.ShowWidget = args.Contains("--widget");
        // Two copies would fight over the driver.
        using var only = new Mutex(true, @"Local\OmniKami", out bool first);
        if (!first && !App.Demo) return 1;
        return Build().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect();
}
