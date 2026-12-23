using OmniKami.Games;
using OmniKami.Performance;
using OmniKami.Reports;
using OmniKami.Trophies;
using OmniKami.Voice;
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
        d.Pictures = new SteamPictures(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }, Path.Combine(d.DataFolder, "pictures"), null).Find;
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

    /// <summary>Somebody who says <see cref="Says"/>, takes a breath in the middle and goes quiet.</summary>
    public sealed class DemoVoice : IMicrophone, IEar
    {
        private const double First = .4, Breath = .5; // seconds
        public string Says { get; set; } = "La pantalla se ha quedado en negro al abrir el mapa.";
        /// <summary>How many times faster than somebody real.</summary>
        public int Speed { get; set; } = 1;
        public bool IsOpen { get; private set; }
        public int TimesOpened { get; private set; }
        /// <summary>What understands speech is taking memory.</summary>
        public bool Loaded { get; set; }
        /// <summary>Call it to pretend that the microphone has been taken out.</summary>
        public Action<string> Break { get; private set; } = _ => { };
        /// <summary>What happens when it has to understand something.</summary>
        public Action Thinking { get; set; } = () => { };

        private double Half => Says.Length / 2 / 15.0; // at the pace of a person
        private bool At(double t) => Says.Length > 0 && t >= First && t < First + 2 * Half + Breath && !(t >= First + Half && t < First + Half + Breath);

        public IDisposable Open(Action<float[]> heard, Action<string> broke)
        {
            (IsOpen, Break) = (true, broke);
            TimesOpened++;
            int block = 0;
            var pace = new Timer(_ =>
            {
                double t = Interlocked.Increment(ref block) * .05;
                heard([.. Enumerable.Range(0, Listener.Rate / 20).Select(i => (At(t) ? .12f : .0004f) * (float)Math.Sin(i * .2 + t))]);
            }, null, 0, 50 / Speed);
            return new Closing(() => { IsOpen = false; pace.Dispose(); });
        }

        public IReadOnlyList<(double From, double To)> Talking(ReadOnlyMemory<float> sound)
        {
            var talking = new List<(double From, double To)>();
            for (int from = 0; from < sound.Length; from += Listener.Rate / 20)
            {
                if (sound.Span[from..Math.Min(sound.Length, from + Listener.Rate / 20)].IndexOfAnyExceptInRange(-.01f, .01f) < 0) continue;
                double at = (double)from / Listener.Rate;
                if (talking is [.., var (start, end)] && at - end < .01) talking[^1] = (start, at + .05);
                else talking.Add((at, at + .05));
            }
            return talking;
        }

        public Task<string> Understand(ReadOnlyMemory<float> sound)
        {
            Thinking();
            // The first half until the breath, and then everything.
            bool all = (double)sound.Length / Listener.Rate > Half + Breath;
            return Task.FromResult(all ? Says : Says[..(Says.LastIndexOf(' ', Says.Length / 2) is > 0 and var cut ? cut : Says.Length)]);
        }

        public void Dispose() => Loaded = false;
        private sealed class Closing(Action close) : IDisposable { public void Dispose() => close(); }
    }

    public DemoVoice Voice { get; } = new();
    public bool CanHear { get; set; } = true;
    public int SpeechMb => 339;
    /// <summary>What happens when that file is asked for.</summary>
    public Func<Action<double>, CancellationToken, Task> Speech { get; set; } = (_, _) => Task.CompletedTask;
    public async Task GetSpeech(Action<double> progress, CancellationToken stop) { await Speech(progress, stop); CanHear = true; }
    public IEar OpenEar() { Voice.Loaded = true; return Voice; }
    public IMicrophone Microphone => Voice;

    /// <summary>What GitHub says. Null when its program is not installed.</summary>
    public Func<string, ToolAnswer>? GitHubSays { get; set; } = _ => new(0, $$"""{"html_url":"https://github.com/{{Reports.GitHub.Repository}}/issues/1"}""", "");
    public Task<ToolAnswer>? GitHub(IReadOnlyList<string> arguments, string input, CancellationToken stop) => GitHubSays is { } says ? Task.Run(() => says(input), stop) : null;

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
