using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using OmniKami.App.Models;
using OmniKami.App.Views;
using OmniKami.Windows;

namespace OmniKami.App;

public sealed class App : Application
{
    internal static bool Demo { get; set; }
    /// <summary>Started by Windows: stay by the clock.</summary>
    internal static bool Background { get; set; }
    /// <summary>Shows the widget after a while, to look at it without a gamepad.</summary>
    internal static bool ShowWidget { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var hub = new GameHub(Demo ? DemoHandheld.Sample() : new WindowsHandheld());
            Action<Action> onScreen = a => Dispatcher.UIThread.Post(a);
            var model = new MainModel(hub, onScreen);
            var window = new MainWindow { DataContext = model };
            var widget = new WidgetWindow();
            widget.DataContext = new WidgetModel(hub, onScreen, widget.Leave, Open);
            var stop = new CancellationTokenSource();
            var summon = new Summon();
            summon.Called += () => onScreen(widget.Toggle);
            _ = Task.Run(() => hub.Watch(stop.Token));
            if (OperatingSystem.IsWindows()) summon.Start();

            // Closing the window leaves OmniKami by the clock, or there would be nobody to call from a game.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            window.Closing += (_, e) =>
            {
                if (Demo) desktop.Shutdown();
                else if (e.CloseReason == WindowCloseReason.WindowClosing) { e.Cancel = true; window.Hide(); }
            };
            model.Library.QuitAsked += () => desktop.Shutdown();
            var icon = new TrayIcon { ToolTipText = "OmniKami", Icon = window.Icon, Menu = [Item("Abrir", Open), Item("Widget", widget.Toggle), Item("Salir", () => desktop.Shutdown())] };
            icon.Clicked += (_, _) => Open();
            TrayIcon.SetIcons(this, [icon]);
            if (!Background) window.Show();
            if (ShowWidget) DispatcherTimer.RunOnce(widget.Toggle, TimeSpan.FromSeconds(12));
            desktop.Exit += (_, _) => { icon.Dispose(); stop.Cancel(); summon.Dispose(); };

            void Open() { window.Show(); window.WindowState = WindowState.Maximized; window.Activate(); }
            // Whatever ends the app, the driver goes back to how it was.
            desktop.Exit += (_, _) => hub.Dispose();
            AppDomain.CurrentDomain.UnhandledException += (_, e) => { Log(e.ExceptionObject); hub.Dispose(); };
        }
        base.OnFrameworkInitializationCompleted();

        static NativeMenuItem Item(string text, Action run)
        {
            var item = new NativeMenuItem(text);
            item.Click += (_, _) => run();
            return item;
        }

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
