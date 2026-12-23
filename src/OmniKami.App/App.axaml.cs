using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using OmniKami.App.Models;
using OmniKami.App.Views;

namespace OmniKami.App;

public sealed class App : Application
{
    internal static bool Demo { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var hub = new GameHub(Demo ? DemoHandheld.Sample() : new WindowsHandheld());
            var window = new MainWindow { DataContext = new MainModel(hub, a => Dispatcher.UIThread.Post(a)) };
            window.Watch(hub);
            desktop.MainWindow = window;
            // Whatever ends the app, the driver goes back to how it was.
            desktop.Exit += (_, _) => hub.Dispose();
            AppDomain.CurrentDomain.UnhandledException += (_, e) => { Log(e.ExceptionObject); hub.Dispose(); };
        }
        base.OnFrameworkInitializationCompleted();

        static void Log(object error)
        {
            try
            {
                var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniKami", "error.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, $"{DateTime.Now:u}\n{error}");
            }
            catch (IOException) { }
        }
    }
}
