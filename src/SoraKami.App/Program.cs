using System.Diagnostics;
using Avalonia;
using SoraKami.Updates;
using SoraKami.Windows;

namespace SoraKami.App;

internal static class EntryPoint
{
    /// <summary>What the version before is told when it has to go on.</summary>
    private const string NotReplaced = "--not-replaced";

    [STAThread]
    public static int Main(string[] args)
    {
        var linked = PanelLink.Read(args);
        if (linked == Linked.Nothing) return 0;
        if (OperatingSystem.IsWindows() && Impostors.Beside(Environment.ProcessPath!, Environment.SystemDirectory) is { Count: > 0 } impostors)
        {
            Impostors.Warn(impostors);
            return 1;
        }
        if (args.Contains(Updater.Question)) { Build().SetupWithoutStarting(); return 0; }
        if (args is [Updater.Order, var program, var number]) return Replace(program, int.Parse(number));
        App.NotReplaced = args.Contains(NotReplaced);
        App.Demo = args.Contains("--demo");
        App.FromLink = linked == Linked.Panel;
        App.Background = App.FromLink || args.Contains("--background");
        App.ShowWidget = args.Contains("--widget");
        if (App.Demo || !OperatingSystem.IsWindows()) return Run(args);

        // Two copies would fight over the driver. The second one calls the first and leaves, also when that one is still called OmniKami.
        using var again = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OmniKami.Again", out bool first);
        using var panel = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SoraKami.Panel");
        if (!first)
        {
            if (App.FromLink) { FrontWindow.LetOthers(); panel.Set(); return 0; }
            // Unless it was Windows who opened it: nobody has asked to see anything.
            if (!App.Background) { FrontWindow.LetOthers(); again.Set(); }
            return 0;
        }
        (App.Again, App.AskedForPanel) = (again, panel);
        try { PanelLink.Follow(); }
        catch (Exception e) when (Trouble.Expected(e)) { } // the rest does not need it
        return Run(args);
    }

    /// <summary>This is a new version, still where it was downloaded.</summary>
    private static int Replace(string program, int process)
    {
        bool ended = true;
        try { using var before = Process.GetProcessById(process); ended = before.WaitForExit(60_000); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // it has ended already
        bool done = ended && Updater.Replace(program);
        FrontWindow.LetOthers();
        Process.Start(program, done ? [] : [NotReplaced]).Dispose();
        return done ? 0 : 1;
    }

    private static int Run(string[] args) => Build().StartWithClassicDesktopLifetime(args);

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect();
}
