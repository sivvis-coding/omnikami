using System.Collections.Concurrent;
using System.Text.Json;
using SoraKami.Assistant;
using SoraKami.Games;
using SoraKami.Mods;
using SoraKami.Performance;
using SoraKami.Reports;
using SoraKami.Trophies;
using SoraKami.Updates;
using SoraKami.Voice;
using SoraKami.Windows;

namespace SoraKami.App;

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
        /// <summary>What happens when it has to change something.</summary>
        public Action Changing { get; set; } = () => { };
        public DriverState Read() => State;
        public void Write(DriverState wanted)
        {
            Changing();
            if (wanted.Ris is { On: true, Value: < 10 or > 100 } || wanted.Ris?.Value % 10 > 0) throw new DriverException("La nitidez va de 10 a 100, de 10 en 10."); // as the real one
            State = wanted.Or(State);
        }
        public (int Min, int Max) CapRange() => (15, 1000);
        public void Dispose() { }
    }

    public DemoDriver Amd { get; } = new();

    /// <summary>In performance mode, with its 17 watts.</summary>
    public sealed class DemoPower : IPower
    {
        public int? Picked { get; set; } = 0;
        public int Watts { get; private set; } = 17;
        public bool Refuses { get; set; }
        /// <summary>With fewer the pretend game slows down.</summary>
        public int Needs { get; set; } = 12;
        public int? Mode() => Picked;
        public int? WattsOf(int mode) => mode switch { 0 => 17, 1 => 25, 2 => 13, _ => null };
        public int Least => 7;
        public void Write(int watts) => Watts = Refuses ? throw new PowerException("La consola no me deja cambiar los vatios. Los dejo como estaban.") : watts;
        public void Back(int mode) => Watts = WattsOf(mode)!.Value;
    }
    public DemoPower Asus { get; } = new();
    public List<InstalledGame> Library { get; } = [];
    public List<Program> Running { get; } = [];
    public List<string> Opened { get; } = [];
    public Permission Allowed { get; set; } = Windows.Permission.Granted;
    /// <summary>FPS that the pretend game can reach.</summary>
    public double Capable { get; set; } = 48;
    /// <summary>The pretend game does not do as the limit of the driver says.</summary>
    public bool Deaf { get; set; }
    public ScreenMode Screen { get; set; }
    /// <summary>It plays by itself, a second each second. If not, only what <see cref="Play"/> gives counts, however slow the machine is.</summary>
    public bool ByItself { get; init; }
    public bool OnBattery { get; set; }

    private readonly bool _ownFolder;

    public DemoHandheld(string? folder = null, HttpMessageHandler? steam = null)
    {
        _ownFolder = folder is null;
        DataFolder = folder ?? Directory.CreateTempSubdirectory("sorakami-demo").FullName;
        Downloads = Path.Combine(DataFolder, "Downloads");
        Directory.CreateDirectory(Downloads);
        Driver = new(Amd, Path.Combine(DataFolder, "driver-undo.json"));
        Steam = new(steam is null ? new HttpClient { Timeout = TimeSpan.FromSeconds(15) } : new HttpClient(steam));
        HttpClient nexus = new(new Page(asked => NexusSays(asked), () => Task.CompletedTask));
        Nexus = new(nexus, Facts.Version);
        NexusAccount = new(nexus, nexus, Facts.Version);
        NexusKey = new(DataFolder, b => b, b => b);
        Releases = new(new(new Page(asked => AuthorSays(asked), () => AuthorWaits)), Path.Combine(DataFolder, "mod-downloads"));
    }

    /// <summary>With a few games, one of them open.</summary>
    public static DemoHandheld Sample()
    {
        var d = new DemoHandheld { ByItself = true };
        d.WithWatts();
        d.Pictures = new SteamPictures(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }, Path.Combine(d.DataFolder, "pictures"), null).Find;
        var games = GameCatalog.Load(GameHub.BuiltInGames()).Games.Where(g => g.SteamAppId is not null).OrderByDescending(g => g.Mods.Count).ToArray();
        foreach (var g in games) d.Library.Add(new(g.SteamAppId!.Value, g.Name, Path.Combine(d.DataFolder, g.Id), null));
        d.Library.Add(new(1, "Otro juego", Path.Combine(d.DataFolder, "other"), null));
        if (games.Length > 0) d.Running.Add(new(1, Path.Combine(d.DataFolder, games[0].Id, games[0].Exe), 1, true, true));
        d.Voice.Says = "Haz que vaya más estable.";
        d.ClaudeWrites = _ => Answering("""<propuesta>{"para":"fluidez","limite":"40"}</propuesta>Te pongo el límite en cuarenta. Pierdes unos pocos FPS, pero va igual de fino todo el rato.""");
        return d;
    }

    public string DataFolder { get; }
    public string Downloads { get; }
    public DriverGuard? Driver { get; set; }
    public PowerGuard? Power { get; set; }
    public void WithWatts() => Power = new(Asus, Path.Combine(DataFolder, "power-undo.json"));
    public SteamTrophies Steam { get; }

    public NexusSearch Nexus { get; }
    public NexusAccount NexusAccount { get; }
    public NexusKey NexusKey { get; }
    /// <summary>What Nexus Mods answers. It never goes out to ask the real one.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> NexusSays { get; set; } = _ => throw new HttpRequestException("offline");
    public ModReleases Releases { get; }
    /// <summary>What the pages of the authors of the mods answer.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> AuthorSays { get; set; } = _ => throw new HttpRequestException("offline");
    public Task AuthorWaits { get; set; } = Task.CompletedTask;
    private sealed class Page(Func<HttpRequestMessage, HttpResponseMessage> says, Func<Task> waits) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage asked, CancellationToken stop) { await waits(); return says(asked); }
    }

    public IReadOnlyList<InstalledGame> SteamGames() => Library;
    public HashSet<string> Has { get; } = [];
    public IReadOnlySet<string> Unlocked(int appId) => Has.ToHashSet();
    public IReadOnlyList<Program> Programs() => Running;
    public Func<int, Task<byte[]?>> Pictures { get; set; } = _ => Task.FromResult<byte[]?>(null);
    public Task<byte[]?> Picture(int appId) => Pictures(appId);
    public (bool Open, Program? Front) Look(int process) => (Running.Any(p => p.Id == process), Running.LastOrDefault(p => p.InFront));
    public Conditions Now(IReadOnlyList<string> mods, string? gameBuild) => new(OnBattery, "Mejor rendimiento", "demo", 1, false, 8000, Amd.State, [], mods, gameBuild);
    public IReadOnlyList<string> Helpers() => [];
    public int RefreshHz() => 120;
    public Permission Permission() => Allowed;
    public Task<bool> Grant() { Allowed = Windows.Permission.NeedsSignOut; return Task.FromResult(true); }
    public string? Resolve(string path, string? gameFolder) => Path.Combine(DataFolder, "pretend", path.Replace("%", ""));
    public void OpenPage(string url) => Opened.Add(url);
    public bool HasVortex { get; set; }
    public void PlayOnSteam(int appId) => Opened.Add($"steam {appId}");
    public Action<string> Plays { get; set; } = _ => { };
    public void Play(string exe) { Plays(exe); Opened.Add(exe); }
    /// <summary>What a game does when it is asked to close. By itself, it does.</summary>
    public Func<int, bool>? Closes { get; set; }
    public bool Close(int process) => Closes?.Invoke(process) ?? Running.RemoveAll(p => p.Id == process) > 0;
    /// <summary>Windows does not let it be turned off.</summary>
    public bool Stuck { get; set; }
    private bool _starts;
    public bool OpensWithWindows() => _starts;
    public Task OpenWithWindows(bool on) { _starts = on || Stuck; return Task.CompletedTask; }
    public void ShowStartupList() => Opened.Add("startup list");
    public bool OpensFromGameBar { get; set; }
    public bool InXboxMode { get; set; }
    public bool HasXboxMode { get; set; }
    /// <summary>Nothing newer, and nothing to change.</summary>
    public Updater Updates { get; set; } = new(new(), "0.0.0", null, "", _ => Task.FromResult(false));
    public Action<string> GaveWay { get; set; } = _ => { };
    public void GiveWayTo(string fresh) => GaveWay(fresh);

    /// <summary>The frames the pretend game draws in some seconds, with the limit the driver has now.</summary>
    public IEnumerable<Frame> Play(double seconds)
    {
        for (double t = 0; t < seconds;)
        {
            double work = 1000 / Capable * (Power is null || Asus.Watts >= Asus.Needs ? 1 : 2.5), ms = !Deaf && Amd.State.Cap is { On: true } cap ? Math.Max(work, 1000.0 / cap.Value) : work;
            t += ms / 1000;
            yield return new("demo", 1, ms, work * .4, work * .98, false, Screen);
        }
    }

    /// <summary>Somebody who says <see cref="Says"/>, takes a breath in the middle and goes quiet.</summary>
    public sealed class DemoVoice : IMicrophone, IEar
    {
        private const double First = .4, Breath = .5; // seconds
        public string Says { get; set; } = "El juego va a tirones cada vez que abro el mapa.";
        /// <summary>How many times faster than somebody real.</summary>
        public int Speed { get; set; } = 1;
        public bool IsOpen { get; private set; }
        public int TimesOpened { get; private set; }
        /// <summary>What understands speech is taking memory.</summary>
        public bool Loaded { get; set; }
        /// <summary>What happens when it has to understand something.</summary>
        public Action Thinking { get; set; } = () => { };

        private double Half => Says.Length / 2 / 15.0; // at the pace of a person
        private bool At(double t) => Says.Length > 0 && t >= First && t < First + 2 * Half + Breath && !(t >= First + Half && t < First + Half + Breath);

        public IDisposable Open(Action<float[]> heard, Action<string> broke)
        {
            IsOpen = true;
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

    /// <summary>A voice that nobody hears, as fast as <see cref="DemoVoice"/>.</summary>
    public sealed class DemoMouth(DemoVoice pace) : IMouth, ISpeaker
    {
        /// <summary>Everything it has been given to say.</summary>
        public ConcurrentQueue<string> Said { get; } = [];
        public string? Name { get; set; }
        /// <summary>It is taking memory.</summary>
        public bool Loaded { get; set; }
        /// <summary>What happens when it has to make a sound.</summary>
        public Action Sounding { get; set; } = () => { };

        public Sound Read(string sentence)
        {
            Said.Enqueue(sentence);
            return new(new short[sentence.Length * (Listener.Rate / 15)], Listener.Rate); // at the pace of a person
        }

        public async Task Play(IAsyncEnumerable<Sound> sounds, Action<double> level, CancellationToken stop)
        {
            await foreach (var sound in sounds.WithCancellation(stop))
                for (double t = 0; t < (double)sound.Samples.Length / sound.Rate; t += .05)
                {
                    Sounding();
                    level(.5 + .4 * Math.Sin(t * 9));
                    await Task.Delay(50 / pace.Speed, stop);
                }
        }

        public void Dispose() => Loaded = false;
    }

    public DemoMouth Mouth => LazyInitializer.EnsureInitialized(ref field, () => new(Voice)); // two may ask for it at once
    public Func<IReadOnlyList<string>> AllVoices { get; set; } = () => ["Helena", "Laura", "Pablo"];
    public IReadOnlyList<string> Voices() => AllVoices();
    public IMouth OpenMouth(string? voice)
    {
        if (Voices().Count == 0) throw new VoiceException("Windows no tiene ninguna voz en español.");
        (Mouth.Name, Mouth.Loaded) = (voice, true);
        return Mouth;
    }
    public ISpeaker Speaker => Mouth;

    /// <summary>What Claude Code writes, given what it reads. Null when it is not installed.</summary>
    public Func<string, IEnumerable<string>>? ClaudeWrites { get; set; } = _ => Answering("Va a tirones porque la gráfica no llega a los sesenta que le pides. Ponle el límite a cuarenta en la pestaña FPS y verás que se queda estable.");
    public string ClaudeStatus { get; set; } = """{"loggedIn":true,"authMethod":"claude.ai"}""";
    private int _claudes;
    /// <summary>How many are running.</summary>
    public int Claudes => Volatile.Read(ref _claudes);
    public int TimesClaude { get; private set; }

    /// <summary>The lines of an answer, that comes word by word.</summary>
    public static IEnumerable<string> Answering(string text) =>
    [
        """{"type":"system","subtype":"init"}""",
        """{"type":"stream_event","event":{"type":"message_start"}}""",
        .. text.Split(' ').Select((word, i) => JsonSerializer.Serialize(new { type = "stream_event", @event = new { delta = new { type = "text_delta", text = i == 0 ? word : " " + word } } })),
        JsonSerializer.Serialize(new { type = "result", is_error = false, result = text }),
    ];
    public static IEnumerable<string> Failing(string error, string said) =>
        [JsonSerializer.Serialize(new { type = "assistant", error }), JsonSerializer.Serialize(new { type = "result", is_error = true, result = said })];

    public Task<(int Code, string Error)>? Claude(IReadOnlyList<string> arguments, Task<string> input, Action<string> line, CancellationToken stop)
    {
        return ClaudeWrites is { } writes ? Task.Run(Run) : null;
        async Task<(int, string)> Run()
        {
            if (arguments[0] == "auth")
            {
                line(ClaudeStatus);
                return (ClaudeStatus.Contains("true") ? 0 : 1, "");
            }
            Interlocked.Increment(ref _claudes);
            TimesClaude++;
            try
            {
                using var asked = JsonDocument.Parse(await input.WaitAsync(stop));
                foreach (var l in writes(asked.RootElement.GetProperty("message").GetProperty("content").GetString()!)) { await Task.Delay(60 / Voice.Speed, stop); line(l); }
                return (0, "");
            }
            finally { Interlocked.Decrement(ref _claudes); }
        }
    }

    /// <summary>What GitHub says. Null when its program is not installed.</summary>
    public Func<string, (int Code, string Output, string Error)>? GitHubSays { get; set; } = _ => (0, $$"""{"html_url":"https://github.com/{{Reports.GitHub.Repository}}/issues/1"}""", "");
    public Task<(int Code, string Output, string Error)>? GitHub(IReadOnlyList<string> arguments, string input) => GitHubSays is { } says ? Task.Run(() => says(input)) : null;

    public int TimesMeasured { get; private set; }
    /// <summary>The program that was measured last.</summary>
    public int Measured { get; private set; }
    /// <summary>Call it to pretend that measuring has failed.</summary>
    public Action<string, string?> BreakMeasuring { get; private set; } = (_, _) => { };
    /// <summary>Call it to pretend that the game has drawn something.</summary>
    public Action<Frame> Draw { get; private set; } = _ => { };
    public IDisposable Measure(int process, Action<Frame> frame, Action<string, string?> stopped)
    {
        TimesMeasured++;
        (Measured, BreakMeasuring, Draw) = (process, stopped, frame);
        return new Timer(_ => { foreach (var f in Play(1)) frame(f); }, null, ByItself ? 1000 : Timeout.Infinite, 1000);
    }

    public void Dispose()
    {
        if (!_ownFolder) return;
        try { Directory.Delete(DataFolder, recursive: true); }
        catch (Exception e) when (Trouble.Expected(e)) { } // Windows empties that folder sooner or later
    }
}
