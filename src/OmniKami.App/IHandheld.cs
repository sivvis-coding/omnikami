using OmniKami.Performance;
using OmniKami.Trophies;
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
    (bool Open, bool InFront) Look(int process);
    IDisposable Measure(int process, Action<Frame> frame, Action<string> stopped);
    Conditions Now(IReadOnlyList<string> mods, string? gameBuild);
    IReadOnlyList<string> Helpers();
    int RefreshHz();
    Permission Permission();
    Task<bool> Grant();
    string? Resolve(string path, string? gameFolder);
    void OpenPage(string url);
    bool StartsWithWindows { get; set; }
}

public sealed class WindowsHandheld : IHandheld
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly Adlx? _amd = Adlx.TryOpen(out _);
    private readonly MeasurePermission _permission;

    public WindowsHandheld()
    {
        DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniKami");
        Driver = _amd is null ? null : new(_amd, Path.Combine(DataFolder, "driver-undo.json"));
        Steam = new(_http);
        _permission = new(Path.Combine(DataFolder, "permission-granted"));
    }

    public string DataFolder { get; }
    public string Downloads => KnownFolders.Downloads();
    public DriverGuard? Driver { get; }
    public SteamTrophies Steam { get; }

    public IReadOnlyList<InstalledGame> SteamGames() => SteamLibrary.Installed();
    public IReadOnlyList<Program> Programs() => GameWatcher.Programs();
    public (bool Open, bool InFront) Look(int process) => GameWatcher.Look(process);
    public IDisposable Measure(int process, Action<Frame> frame, Action<string> stopped)
    {
        var c = FrameCapture.Start(process, Path.Combine(DataFolder, "bin"));
        c.Frame += frame;
        c.Stopped += stopped;
        return c;
    }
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

    public bool StartsWithWindows { get => StartWithWindows.Get(); set => StartWithWindows.Set(value); }

    public void Dispose() { _amd?.Dispose(); _http.Dispose(); }
}
