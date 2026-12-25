using SoraKami.Assistant;
using SoraKami.Mods;
using SoraKami.Performance;
using SoraKami.Reports;
using SoraKami.Trophies;
using SoraKami.Updates;
using SoraKami.Voice;
using SoraKami.Windows;

namespace SoraKami.App;

/// <summary>Everything the screens need from the machine.</summary>
public interface IHandheld : IDisposable
{
    /// <summary>Private folder of the app.</summary>
    string DataFolder { get; }
    string Downloads { get; }
    /// <summary>Null when there is no AMD driver.</summary>
    DriverGuard? Driver { get; }
    /// <summary>Null when the watts of this machine cannot be changed.</summary>
    PowerGuard? Power { get; }
    SteamTrophies Steam { get; }
    NexusSearch Nexus { get; }
    NexusAccount NexusAccount { get; }
    NexusKey NexusKey { get; }
    ModReleases Releases { get; }

    IReadOnlyList<InstalledGame> SteamGames();
    /// <inheritdoc cref="SteamUnlocked.Of(int)"/>
    IReadOnlySet<string> Unlocked(int appId);
    IReadOnlyList<Program> Programs();
    /// <summary>The picture of a Steam game, or null.</summary>
    Task<byte[]?> Picture(int appId);
    /// <inheritdoc cref="GameWatcher.Look"/>
    (bool Open, Program? Front) Look(int process);
    /// <inheritdoc cref="FrameCapture.Start"/>
    IDisposable Measure(int process, Action<Frame> frame, Action<string, string?> stopped);
    Conditions Now(IReadOnlyList<string> mods, string? gameBuild);
    IReadOnlyList<string> Helpers();
    int RefreshHz();
    bool OnBattery { get; }
    Permission Permission();
    Task<bool> Grant();
    string? Resolve(string path, string? gameFolder);
    void OpenPage(string url);
    /// <inheritdoc cref="Vortex.IsHere"/>
    bool HasVortex { get; }
    /// <inheritdoc cref="StartWithWindows.Get"/>
    bool OpensWithWindows();
    /// <inheritdoc cref="StartWithWindows.Set"/>
    Task OpenWithWindows(bool on);
    /// <inheritdoc cref="StartWithWindows.ShowList"/>
    void ShowStartupList();
    /// <inheritdoc cref="PanelLink"/>
    bool OpensFromGameBar { get; set; }
    bool InXboxMode { get; }
    /// <inheritdoc cref="XboxMode.IsHere"/>
    bool HasXboxMode { get; }
    /// <summary>Opens a game with Steam, which is who has to do it with its own.</summary>
    void PlayOnSteam(int appId);
    /// <summary>Opens a game that is not of Steam.</summary>
    void Play(string exe);
    /// <inheritdoc cref="GameWatcher.Close"/>
    bool Close(int process);
    Updater Updates { get; }
    /// <summary>Has a new version take the place of this one, which must end now.</summary>
    /// <param name="fresh">What <see cref="Updater.Prepare"/> gives.</param>
    void GiveWayTo(string fresh);

    /// <summary>The file that understands speech is here.</summary>
    bool CanHear { get; }
    int SpeechMb { get; }
    /// <param name="progress">From 0 to 1, from another thread.</param>
    Task GetSpeech(Action<double> progress, CancellationToken stop);
    /// <summary>Takes a moment, and then 700 MB until it is disposed of.</summary>
    IEar OpenEar();
    IMicrophone Microphone { get; }
    /// <summary>Names of the ones it can talk with. Empty when there is none in Spanish.</summary>
    IReadOnlyList<string> Voices();
    /// <param name="voice">Null for the first one.</param>
    IMouth OpenMouth(string? voice);
    ISpeaker Speaker { get; }
    /// <inheritdoc cref="RunClaude"/>
    Task<(int Code, string Error)>? Claude(IReadOnlyList<string> arguments, Task<string> input, Action<string> line, CancellationToken stop);
    /// <inheritdoc cref="RunGitHub"/>
    Task<(int Code, string Output, string Error)>? GitHub(IReadOnlyList<string> arguments, string input);
}

public sealed class WindowsHandheld : IHandheld
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 20_000_000 };
    private readonly HttpClient _nexus = NexusSearch.Connect();
    private readonly Adlx? _amd = Adlx.TryOpen(out _);
    private readonly AsusPower? _asus = AsusPower.TryOpen();
    private readonly MeasurePermission _permission;
    private readonly SteamPictures _pictures;
    private readonly SpeechModel _speech;

    public WindowsHandheld()
    {
        DataFolder = Home(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Driver = _amd is null ? null : new(_amd, Path.Combine(DataFolder, "driver-undo.json"));
        Power = _asus is null ? null : new(_asus, Path.Combine(DataFolder, "power-undo.json"));
        Steam = new(_http);
        Nexus = new(_nexus, Facts.Version);
        NexusAccount = new(_nexus, _http, Facts.Version);
        NexusKey = new(DataFolder);
        Releases = new(_http, Path.Combine(DataFolder, "mod-downloads"));
        _pictures = new(_http, Path.Combine(DataFolder, "pictures"), SteamLibrary.SteamFolder());
        _permission = new(Path.Combine(DataFolder, "permission-granted"));
        _speech = new(_http, Path.Combine(DataFolder, "voice"));
        // With its library beside it, it has just been built here: it is not the one that is downloaded.
        var me = File.Exists(Path.Combine(AppContext.BaseDirectory, "SoraKami.dll")) ? null : Environment.ProcessPath;
        Updates = new(_http, Facts.Version, me, Path.Combine(DataFolder, "update"), Starts);
    }

    /// <summary>It was called OmniKami. What was kept then comes along, and while Windows does not let go of it, it is used where it is.</summary>
    internal static string Home(string place)
    {
        string home = Path.Combine(place, "SoraKami"), before = Path.Combine(place, "OmniKami");
        if (!Directory.Exists(before) || File.Exists(Path.Combine(home, "games.json"))) return home;
        try
        {
            // The player may have put something there already. The old one is always whole: if this stops half way, it is the one used.
            if (Directory.Exists(home))
            {
                foreach (var put in Directory.GetFileSystemEntries(home)) Directory.Move(put, Path.Combine(before, Path.GetFileName(put)));
                Directory.Delete(home);
            }
            Directory.Move(before, home);
            return home;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return before; }
    }

    public string DataFolder { get; }
    public string Downloads => KnownFolders.Downloads();
    public DriverGuard? Driver { get; }
    public PowerGuard? Power { get; }
    public SteamTrophies Steam { get; }
    public NexusSearch Nexus { get; }
    public NexusAccount NexusAccount { get; }
    public NexusKey NexusKey { get; }
    public ModReleases Releases { get; }

    public IReadOnlyList<InstalledGame> SteamGames() => SteamLibrary.Installed();
    public IReadOnlySet<string> Unlocked(int appId) => SteamUnlocked.Of(appId);
    public IReadOnlyList<Program> Programs() => GameWatcher.Programs();
    public Task<byte[]?> Picture(int appId) => _pictures.Find(appId);
    public (bool Open, Program? Front) Look(int process) => GameWatcher.Look(process);
    public IDisposable Measure(int process, Action<Frame> frame, Action<string, string?> stopped) =>
        FrameCapture.Start(process, Path.Combine(DataFolder, "bin"), frame, stopped);
    public Conditions Now(IReadOnlyList<string> mods, string? gameBuild) => Machine.Now(Driver?.Read() ?? new(), _amd?.GpuName ?? "", mods, gameBuild);
    public IReadOnlyList<string> Helpers() => Machine.Helpers();
    public int RefreshHz() => Machine.RefreshHz();
    public bool OnBattery => Machine.OnBattery;
    public Permission Permission() => _permission.State();
    public Task<bool> Grant() => _permission.Grant();
    public string? Resolve(string path, string? gameFolder) => KnownFolders.Resolve(path, gameFolder);
    public void OpenPage(string url)
    {
        // Links come from game folders: only web pages, never something Windows would run.
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
            Open(u.AbsoluteUri);
    }
    public bool HasVortex => Vortex.IsHere();

    public void PlayOnSteam(int appId) => Open($"steam://rungameid/{appId}");
    // Many games look for their files in the folder that they are opened from.
    public void Play(string exe) => Open(exe, Path.GetDirectoryName(exe));
    public bool Close(int process) => GameWatcher.Close(process);
    private static void Open(string what, string? from = null) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(what) { UseShellExecute = true, WorkingDirectory = from ?? "" })?.Dispose();

    public bool OpensWithWindows() => StartWithWindows.Get();
    public void ShowStartupList() => StartWithWindows.ShowList();
    public Task OpenWithWindows(bool on) => StartWithWindows.Set(on);
    public bool OpensFromGameBar { get => PanelLink.Get(); set => PanelLink.Set(value); }
    public bool InXboxMode => XboxMode.IsOn();
    public bool HasXboxMode => XboxMode.IsHere();
    public Updater Updates { get; }
    private static async Task<bool> Starts(string program)
    {
        try { return (await Tool.Run(program, [Updater.Question], "", TimeSpan.FromMinutes(1), CancellationToken.None)).Code == 0; }
        catch (System.ComponentModel.Win32Exception) { return false; } // Windows does not want it here
    }
    public void GiveWayTo(string fresh)
    {
        FrontWindow.LetOthers();
        System.Diagnostics.Process.Start(fresh, [Updater.Order, Environment.ProcessPath!, $"{Environment.ProcessId}"]).Dispose();
    }

    public bool CanHear => _speech.Ready;
    public int SpeechMb => _speech.Mb;
    public Task GetSpeech(Action<double> progress, CancellationToken stop) => _speech.Download(progress, stop);
    public IEar OpenEar() => new Ear(_speech.Path, Path.Combine(DataFolder, "voice"));
    public IMicrophone Microphone { get; } = new Microphone();
    public IReadOnlyList<string> Voices() => WindowsMouth.Voices();
    public IMouth OpenMouth(string? voice) => new WindowsMouth(voice);
    public ISpeaker Speaker { get; } = new Speaker();

    public Task<(int Code, string Error)>? Claude(IReadOnlyList<string> arguments, Task<string> input, Action<string> line, CancellationToken stop)
    {
        // It may not be in the PATH: the installer of its maker leaves it in one place, and winget in another.
        string Under(Environment.SpecialFolder folder, string path) => Path.Combine(Environment.GetFolderPath(folder), path);
        var packages = Under(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\WinGet\Packages");
        IEnumerable<string> winget = Directory.Exists(packages) ? Directory.EnumerateDirectories(packages, "Anthropic.ClaudeCode_*") : [];
        if (Tool.Find("claude.exe", [Under(Environment.SpecialFolder.UserProfile, @".local\bin"), .. winget]) is not { } claude) return null;
        // In a folder with nothing in it, so there is nothing around for it to read. Away from the screen, because Windows may want to
        // look at the program before starting it.
        return Task.Run(() => Tool.Follow(claude, arguments, Path.Combine(DataFolder, "claude"), input, line, stop, Assistant.Claude.Quietly), stop);
    }

    public Task<(int Code, string Output, string Error)>? GitHub(IReadOnlyList<string> arguments, string input) =>
        Tool.Find("gh.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI")) is { } gh
            ? Tool.Run(gh, arguments, input, TimeSpan.FromSeconds(45), default, Reports.GitHub.Quietly) : null;

    public void Dispose() { _amd?.Dispose(); _asus?.Dispose(); _http.Dispose(); _nexus.Dispose(); }
}
