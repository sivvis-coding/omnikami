using System.IO.Compression;
using System.Net;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Games;
using SoraKami.Windows;

[assembly: AvaloniaTestApplication(typeof(SoraKami.App.Tests.TestApp))]

namespace SoraKami.App.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>A pretend handheld with one game that has everything and another with nothing, and the real window.</summary>
public sealed class Stage : IDisposable
{
    public const string Trophies = """
        {"response":{"achievements":[
          {"internal_name":"A","localized_name":"Primer jefe","localized_desc":"Derrota a un jefe.","hidden":false,"player_percent_unlocked":"80.5"},
          {"internal_name":"B","localized_name":"Coleccionista","localized_desc":"Reúne diez cosas.","hidden":false,"player_percent_unlocked":"20","max_progress_int":10},
          {"internal_name":"C","localized_name":"El final","localized_desc":"Alguien muere.","hidden":true,"player_percent_unlocked":"40"}]}}
        """;

    private sealed class Steam(Stage s) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) =>
            s.Online ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(s.Reply) }) : throw new HttpRequestException("offline");
    }

    public bool Online = true;
    public string Reply = Trophies;
    public string Root { get; } = Directory.CreateTempSubdirectory("sorakami-test").FullName;
    public DemoHandheld Handheld { get; }
    public GameHub Hub { get; }
    /// <summary>The one being used: the app or the widget.</summary>
    public PadWindow? Window { get; private set; }
    public WidgetModel Widget => (WidgetModel)Window!.DataContext!;
    public MainModel Main => (MainModel)Window!.DataContext!;
    public ReportsModel Reports => (ReportsModel)Main.Screen;
    public ListenModel Voice { get; }
    public GameModel Game => (GameModel)Main.Screen;
    public string GameFolder => Path.Combine(Root, "steam", "Full");
    public string SettingsPath => Path.Combine(Root, "data", "pretend", "LOCALAPPDATA/Full/config.ini");

    public Stage(IEnumerable<GameFolder>? games = null)
    {
        Handheld = new(Path.Combine(Root, "data"), new Steam(this));
        foreach (var (id, name) in new[] { (1, "Full"), (2, "Plain") })
        {
            var folder = Path.Combine(Root, "steam", name);
            Directory.CreateDirectory(Path.Combine(folder, "bin"));
            File.WriteAllText(Path.Combine(folder, "bin", name + ".exe"), "");
            Handheld.Library.Add(new(id, name, folder, "100"));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "[Video]\nBlur=1\nScale=25\n");
        Handheld.Voice.Speed = 50;
        Hub = new(Handheld, games ?? [Full]) { MoreOptions = true };
        Voice = new(Hub, OnScreen);
        if (games is null) Assert.Empty(Hub.Errors);
    }

    public static readonly GameFolder Full = new("full", file => file switch
    {
        "game.json" => """
            {"id":"full","name":"Full","steamAppId":1,"exe":"Full.exe","antiCheat":"none",
             "settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
                "motionBlur":{"key":"Video/Blur","values":["0","1"],"on":"1","off":"0"},"renderScaleMin":{"key":"Video/Scale","min":25,"max":100}}},
             "recipes":{"blurry":[{"title":"Sube la resolución mínima","why":"Baja demasiado.","set":{"renderScaleMin":"67"},"source":"https://example.com"},
                                  {"title":"Instala el mod","why":"Mejora.","mod":"better","source":"https://example.com"}]}}
            """,
        "mods.json" => """{"mods":[{"id":"better","name":"Better","what":"Se ve mejor.","url":"https://example.com/better","files":["better.dll"],"into":"","source":"https://example.com"}]}""",
        "trophies.json" => """{"trophies":{"A":{"name":"First boss","how":"Pega fuerte.","when":"Al principio","missable":false,"source":"https://example.com"}}}""",
        _ => null,
    });

    public void Download(string name, params string[] files)
    {
        using var zip = ZipFile.Open(Path.Combine(Handheld.Downloads, name), ZipArchiveMode.Create);
        foreach (var f in files) { using var w = new StreamWriter(zip.CreateEntry(f).Open()); w.Write("mod"); }
    }

    public Stage Show((double Width, double Height)? size = null)
    {
        Window = new MainWindow { DataContext = new MainModel(Hub, Voice, OnScreen) };
        if (size is var (w, h)) (Window.Width, Window.Height) = (w, h);
        Window.Show();
        Settle();
        return this;
    }

    /// <summary>The widget and the app at the same time; <see cref="Window"/> becomes the widget.</summary>
    public Stage ShowWidget()
    {
        // Never the real windows: whoever runs the tests may be playing.
        var w = new WidgetWindow { Front = () => Front, IsPutAway = w => (!Game5 || w == 5) && (PutAway || Exclusive && Window?.IsVisible == true), GiveBack = GivenBack.Add, Fold = TimeSpan.FromMilliseconds(1) };
        w.DataContext = new WidgetModel(Hub, Voice, OnScreen, w.Leave, () => w.Afterwards(() => TimesOpened++)) { Glance = TimeSpan.FromMilliseconds(50) };
        Window = w;
        Widget.Assistant.Blink = TimeSpan.Zero;
        w.Toggle();
        Settle();
        return this;
    }

    /// <summary>The window that is in front, whether it has put itself away, and those that have been given the controls back.</summary>
    public nint Front = 1;
    public bool PutAway;
    /// <summary>The game puts itself away as soon as the panel comes.</summary>
    public bool Exclusive;
    /// <summary>The window of the game is the 5, and not the one in front.</summary>
    public bool Game5;
    public List<nint> GivenBack { get; } = [];
    /// <summary>The whole window has been asked for from the panel.</summary>
    public int TimesOpened { get; private set; }

    public void Toggle() { ((WidgetWindow)Window!).Toggle(); Settle(); }

    /// <summary>The first words of what is being said are on the screen.</summary>
    public bool HalfSaid => Voice.Detail.Length > 0 && Handheld.Voice.Says.StartsWith(Voice.Detail);

    private static void OnScreen(Action a) { if (Dispatcher.UIThread.CheckAccess()) a(); else Dispatcher.UIThread.Post(a); }

    /// <summary>For what takes its time.</summary>
    public void Until(Func<bool> done, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(done))] string? what = null)
    {
        for (var clock = System.Diagnostics.Stopwatch.StartNew(); !done(); Settle())
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(20)) Assert.Fail($"It never came to be: {what}. On the screen: {Voice.Title} / {Voice.Detail}");
            Thread.Sleep(5);
        }
    }

    public void StartGame(string name, int process = 7)
    {
        Handheld.Running.Add(new(process, Path.Combine(Root, "steam", name, "bin", name + ".exe"), 1, true, true));
        Hub.Tick();
        Settle();
    }

    public void CloseGame() { Handheld.Running.Clear(); Hub.Tick(); Settle(); }

    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        while (Window?.DataContext is MainModel { Screen: GameModel { Mods.Reading: true } })
        {
            Thread.Sleep(2);
            Dispatcher.UIThread.RunJobs();
        }
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    public void Press(params Pad[] buttons)
    {
        foreach (var b in buttons) { Window!.Press(b); Settle(); }
    }

    public InputElement? Focused => Window!.FocusManager!.GetFocusedElement() as InputElement;

    /// <summary>Set SORAKAMI_SHOTS to a folder to look at what the tests see, by day and by night.</summary>
    public void Shot(string name)
    {
        if (Environment.GetEnvironmentVariable("SORAKAMI_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, ""), (ThemeVariant.Dark, "-night") })
        {
            Application.Current!.RequestedThemeVariant = variant;
            Settle();
            Window!.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + suffix + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    public void Dispose()
    {
        Window?.Close();
        Hub.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}
