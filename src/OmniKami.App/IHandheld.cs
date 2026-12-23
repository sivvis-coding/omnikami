using OmniKami.Performance;
using OmniKami.Reports;
using OmniKami.Trophies;
using OmniKami.Voice;
using OmniKami.Windows;

namespace OmniKami.App;

/// <summary>Everything the screens need from the machine.</summary>
public interface IHandheld : IDisposable
{
    /// <summary>Private folder of the app.</summary>
    string DataFolder { get; }
    string Downloads { get; }
    /// <summary>Null when there is no AMD driver.</summary>
    DriverGuard? Driver { get; }
    SteamTrophies Steam { get; }

    IReadOnlyList<InstalledGame> SteamGames();
    IReadOnlyList<Program> Programs();
    /// <summary>The picture of a Steam game, or null.</summary>
    Task<byte[]?> Picture(int appId);
    (bool Open, bool InFront) Look(int process);
    IDisposable Measure(int process, Action<Frame> frame, Action<string> stopped);
    Conditions Now(IReadOnlyList<string> mods, string? gameBuild);
    IReadOnlyList<string> Helpers();
    int RefreshHz();
    Permission Permission();
    Task<bool> Grant();
    string? Resolve(string path, string? gameFolder);
    void OpenPage(string url);
    void OpenFolder(string path);
    bool StartsWithWindows { get; set; }

    /// <summary>The file that understands speech is here.</summary>
    bool CanHear { get; }
    int SpeechMb { get; }
    /// <param name="progress">From 0 to 1, from another thread.</param>
    Task GetSpeech(Action<double> progress, CancellationToken stop);
    /// <summary>Takes a moment, and then 700 MB until it is disposed of.</summary>
    IEar OpenEar();
    IMicrophone Microphone { get; }
    /// <inheritdoc cref="RunGitHub"/>
    Task<ToolAnswer>? GitHub(IReadOnlyList<string> arguments, string input, CancellationToken stop);
}

public sealed class WindowsHandheld : IHandheld
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 20_000_000 };
    private readonly Adlx? _amd = Adlx.TryOpen(out _);
    private readonly MeasurePermission _permission;
    private readonly SteamPictures _pictures;
    private readonly SpeechModel _speech;

    public WindowsHandheld()
    {
        DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniKami");
        Driver = _amd is null ? null : new(_amd, Path.Combine(DataFolder, "driver-undo.json"));
        Steam = new(_http);
        _pictures = new(_http, Path.Combine(DataFolder, "pictures"), SteamLibrary.SteamFolder());
        _permission = new(Path.Combine(DataFolder, "permission-granted"));
        _speech = new(_http, Path.Combine(DataFolder, "voice"));
    }

    public string DataFolder { get; }
    public string Downloads => KnownFolders.Downloads();
    public DriverGuard? Driver { get; }
    public SteamTrophies Steam { get; }

    public IReadOnlyList<InstalledGame> SteamGames() => SteamLibrary.Installed();
    public IReadOnlyList<Program> Programs() => GameWatcher.Programs();
    public Task<byte[]?> Picture(int appId) => _pictures.Find(appId);
    public (bool Open, bool InFront) Look(int process) => GameWatcher.Look(process);
    public IDisposable Measure(int process, Action<Frame> frame, Action<string> stopped) =>
        FrameCapture.Start(process, Path.Combine(DataFolder, "bin"), frame, stopped);
    public Conditions Now(IReadOnlyList<string> mods, string? gameBuild) => Machine.Now(Driver?.Read() ?? new(), _amd?.GpuName ?? "", mods, gameBuild);
    public IReadOnlyList<string> Helpers() => Machine.Helpers();
    public int RefreshHz() => Machine.RefreshHz();
    public Permission Permission() => _permission.State();
    public Task<bool> Grant() => _permission.Grant();
    public string? Resolve(string path, string? gameFolder) => KnownFolders.Resolve(path, gameFolder);
    public void OpenPage(string url)
    {
        // Links come from game folders: only web pages, never something Windows would run.
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }
    public void OpenFolder(string path)
    {
        // By its whole path, or one next to the program would come first.
        if (Directory.Exists(path)) System.Diagnostics.Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), [path]).Dispose();
    }

    public bool StartsWithWindows { get => StartWithWindows.Get(); set => StartWithWindows.Set(value); }

    public bool CanHear => _speech.Ready;
    public int SpeechMb => _speech.Mb;
    public Task GetSpeech(Action<double> progress, CancellationToken stop) => _speech.Download(progress, stop);
    public IEar OpenEar() => new Ear(_speech.Path, Path.Combine(DataFolder, "voice"));
    public IMicrophone Microphone { get; } = new Microphone();

    public Task<ToolAnswer>? GitHub(IReadOnlyList<string> arguments, string input, CancellationToken stop)
    {
        return Tool.Find("gh.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI")) is { } gh ? Run() : null;
        async Task<ToolAnswer> Run()
        {
            var (code, output, error) = await Tool.Run(gh, arguments, input, TimeSpan.FromSeconds(45), stop, ("GH_PROMPT_DISABLED", "1"), ("GH_NO_UPDATE_NOTIFIER", "1"), ("GH_TELEMETRY", "false"), ("NO_COLOR", "1")).ConfigureAwait(false);
            return new(code, output, error);
        }
    }

    public void Dispose() { _amd?.Dispose(); _http.Dispose(); }
}
