using Avalonia;
using OmniKami.Windows;

namespace OmniKami.App;

internal static class EntryPoint
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (OperatingSystem.IsWindows() && Impostors.Beside(Environment.ProcessPath!, Environment.SystemDirectory) is { Count: > 0 } impostors)
        {
            Impostors.Warn(impostors);
            return 1;
        }
        App.Demo = args.Contains("--demo");
        App.Background = args.Contains("--background");
        App.ShowWidget = args.Contains("--widget");
        if (App.Demo || !OperatingSystem.IsWindows()) return Run(args);

        // Two copies would fight over the driver. The second one calls the first and leaves.
        using var again = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OmniKami.Again", out bool first);
        if (!first) { FrontWindow.LetOthers(); again.Set(); return 0; }
        App.Again = again;
        return Run(args);
    }

    private static int Run(string[] args) => Build().StartWithClassicDesktopLifetime(args);

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect();
}
