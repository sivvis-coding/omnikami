using OmniKami.Games;
using OmniKami.Performance;
using OmniKami.Trophies;
using OmniKami.Windows;

namespace OmniKami.App;

/// <summary>
/// A handheld that does not exist: a game that runs at the speed it is told, and a driver that obeys.
/// For the tests, the screenshots and to try the app on any computer with <c>--demo</c>. It changes
/// nothing on the machine and keeps its files in a temporary folder.
/// </summary>
public sealed class DemoHandheld : IHandheld
{
    public sealed class DemoDriver : IAmdDriver
    {
        public DriverState State { get; set; } = new(new(false, 60), new(false, 80), new(false, 50), new(false, 0));
        public string GpuName => "Demo";
        public IReadOnlyList<string> Problems => [];
        public DriverState Read() => State;
        public void Write(DriverState wanted) => State = wanted.Or(State);
        public (int Min, int Max) CapRange() => (15, 1000);
        public void Dispose() { }
    }

    public DemoDriver Amd { get; } = new();
    public List<InstalledGame> Library { get; } = [];
    public List<Program> Running { get; } = [];
    public List<string> Opened { get; } = [];
    public Permission Allowed { get; set; } = Windows.Permission.Granted;
    /// <summary>FPS that the pretend game can reach.</summary>
    public double Capable { get; set; } = 48;
    public bool InFront { get; set; } = true;

    private readonly bool _ownFolder;

    public DemoHandheld(string? folder = null, HttpMessageHandler? steam = null)
    {
        _ownFolder = folder is null;
        DataFolder = folder ?? Directory.CreateTempSubdirectory("omnikami-demo").FullName;
        Downloads = Path.Combine(DataFolder, "Downloads");
        Directory.CreateDirectory(Downloads);
        Driver = new(Amd, Path.Combine(DataFolder, "driver-undo.json"));
        Steam = new(steam is null ? new HttpClient { Timeout = TimeSpan.FromSeconds(15) } : new HttpClient(steam));
    }

    /// <summary>With a few games, one of them open.</summary>
    public static DemoHandheld Sample()
    {
        var d = new DemoHandheld();
        var pictures = new SteamPictures(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }, Path.Combine(d.DataFolder, "pictures"), null);
        d.Pictures = pictures.Find;
        var games = GameCatalog.Load(GameHub.BuiltInGames()).Games.Where(g => g.SteamAppId is not null).OrderByDescending(g => g.Mods.Count).ToArray();
        foreach (var g in games) d.Library.Add(new(g.SteamAppId!.Value, g.Name, Path.Combine(d.DataFolder, g.Id), null));
        d.Library.Add(new(1, "Otro juego", Path.Combine(d.DataFolder, "other"), null));
        if (games.Length > 0) d.Running.Add(new(1, Path.Combine(d.DataFolder, games[0].Id, games[0].Exe), 1, true, true));
        return d;
    }

    public string DataFolder { get; }
    public string Downloads { get; }
    public DriverGuard? Driver { get; }
    public SteamTrophies Steam { get; }

    public IReadOnlyList<InstalledGame> SteamGames() => Library;
    public IReadOnlyList<Program> Programs() => Running;
    public Func<int, Task<byte[]?>> Pictures { get; set; } = _ => Task.FromResult<byte[]?>(null);
    public Task<byte[]?> Picture(int appId) => Pictures(appId);
    public (bool Open, bool InFront) Look(int process) => (Running.Any(p => p.Id == process), InFront);
    public Conditions Now(IReadOnlyList<string> mods, string? gameBuild) => new(false, "Mejor rendimiento", "demo", 1, false, 8000, Amd.State, [], mods, gameBuild);
    public IReadOnlyList<string> Helpers() => [];
    public int RefreshHz() => 120;
    public Permission Permission() => Allowed;
    public Task<bool> Grant() { Allowed = Windows.Permission.NeedsSignOut; return Task.FromResult(true); }
    public string? Resolve(string path, string? gameFolder) => Path.Combine(DataFolder, "pretend", path.Replace("%", ""));
    public void OpenPage(string url) => Opened.Add(url);
    public void OpenFolder(string path) => Opened.Add(path);
    public bool StartsWithWindows { get; set; }

    /// <summary>The frames the pretend game draws in some seconds, with the limit the driver has now.</summary>
    public IEnumerable<Frame> Play(double seconds)
    {
        for (double t = 0; t < seconds;)
        {
            double work = 1000 / Capable, ms = Amd.State.Cap is { On: true } cap ? Math.Max(work, 1000.0 / cap.Value) : work;
            t += ms / 1000;
            yield return new("demo", 1, ms, work * .4, work * .98, false);
        }
    }

    public int TimesMeasured { get; private set; }
    /// <summary>Call it to pretend that measuring has failed.</summary>
    public Action<string> BreakMeasuring { get; private set; } = _ => { };
    public IDisposable Measure(int process, Action<Frame> frame, Action<string> stopped)
    {
        TimesMeasured++;
        BreakMeasuring = stopped;
        var timer = new Timer(_ => { foreach (var f in Play(1)) frame(f); }, null, 1000, 1000);
        return timer;
    }

    public void Dispose()
    {
        if (!_ownFolder) return;
        try { Directory.Delete(DataFolder, recursive: true); }
        catch (Exception e) when (Trouble.Expected(e)) { } // Windows empties that folder sooner or later
    }
}
