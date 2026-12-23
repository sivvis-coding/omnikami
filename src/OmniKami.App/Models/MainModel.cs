using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Windows;

namespace OmniKami.App.Models;

/// <param name="picture">Gets its picture. Only called once the tile is on the screen.</param>
public sealed partial class GameTile(KnownGame game, bool open, bool installed, Func<KnownGame, Task<Bitmap?>> picture) : ObservableObject
{
    public KnownGame Game => game;
    public bool Open => open;
    public bool Installed => installed;
    public string Name => Game.Profile.Name;
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "";
    // Always the same colour for the same game.
    public Avalonia.Media.IBrush Colour => (Name.Sum(c => c) % 3) switch { 0 => Views.Palette.Vermilion, 1 => Views.Palette.Teal, _ => Views.Palette.Ink };
    /// <summary>Null until it arrives, and for games that have none: then the initial stays.</summary>
    public Bitmap? Picture
    {
        get
        {
            if (!_asked) { _asked = true; _ = Ask(); }
            return field;
        }
        private set => SetProperty(ref field, value);
    }
    private bool _asked;
    private async Task Ask() => Picture = await picture(game);

    public string State => Open ? "Abierto ahora" : !Installed ? "No instalado" : Game.Profile.Tailored ? "Con ficha propia" : "";
}

public sealed record ProgramTile(Program Program)
{
    public string Name => Path.GetFileNameWithoutExtension(GameWatcher.FileName(Program.Path));
    public string Where => Program.Path;
}

public sealed partial class LibraryModel(GameHub hub, Action<KnownGame> open) : ObservableObject
{
    [ObservableProperty] public partial IReadOnlyList<GameTile> Games { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ProgramTile> Programs { get; private set; } = [];
    [ObservableProperty] public partial bool Choosing { get; private set; }
    [ObservableProperty] public partial string Problems { get; private set; } = "";

    public void Refresh()
    {
        Games = [.. hub.Games.Select(g => new GameTile(g, hub.Active?.Profile.Id == g.Profile.Id, g.Folder is not null || hub.Saved(g.Profile.Id).ExePath is not null, Picture))
            .OrderByDescending(t => t.Open).ThenByDescending(t => t.Installed).ThenByDescending(t => t.Game.Profile.Tailored).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
        Problems = hub.Errors.Count > 0 ? $"La ficha «{hub.Errors[0].Game}» tiene un error en {hub.Errors[0].File}, así que no la uso. La orden check-game dice cómo arreglarlo." : "";
    }

    [RelayCommand] private void Open(GameTile tile) => open(tile.Game);

    // Kept because the tiles are made again each time a game opens or closes. One that did not arrive is asked for again, but not each time.
    private readonly Dictionary<int, (Bitmap? Picture, DateTime Asked)> _pictures = [];

    private async Task<Bitmap?> Picture(KnownGame game)
    {
        if (game.Profile.SteamAppId is not { } id) return null;
        if (_pictures.TryGetValue(id, out var kept) && (kept.Picture is not null || DateTime.UtcNow - kept.Asked < TimeSpan.FromMinutes(5))) return kept.Picture;
        var picture = await Task.Run(async () => await hub.Handheld.Picture(id) is { } file ? Decode(file) : null);
        _pictures[id] = (picture, DateTime.UtcNow);
        return picture;
    }

    private static Bitmap? Decode(byte[] file)
    {
        try
        {
            // A small file can hold a huge image, so its size is looked at before giving it memory.
            using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(file));
            return codec is null || (long)codec.Info.Width * codec.Info.Height > 4_000_000 ? null : Bitmap.DecodeToWidth(new MemoryStream(file), 460);
        }
        catch (Exception) { return null; } // damaged: the initial will do
    }

    [RelayCommand]
    private void Choose()
    {
        Choosing = !Choosing;
        if (Choosing)
            Programs = [.. hub.Handheld.Programs().Where(p => p.HasWindow && p.Id != Environment.ProcessId).OrderByDescending(p => p.Memory).Take(12).Select(p => new ProgramTile(p))];
    }

    [RelayCommand]
    private void Add(ProgramTile tile)
    {
        var game = hub.Add(tile.Program);
        Choosing = false;
        Refresh();
        open(game);
    }

    public string StartText => hub.Handheld.StartsWithWindows ? "Arrancar con Windows: sí" : "Arrancar con Windows: no";
    public bool Starts => hub.Handheld.StartsWithWindows;
    [RelayCommand]
    private void ToggleStart()
    {
        try { hub.Handheld.StartsWithWindows = !hub.Handheld.StartsWithWindows; }
        catch (Exception e) when (Trouble.Expected(e)) { Problems = Trouble.Text(e); }
        OnPropertyChanged(nameof(StartText));
        OnPropertyChanged(nameof(Starts));
    }

    public event Action? QuitAsked;
    [RelayCommand] private void Quit() => QuitAsked?.Invoke();

    /// <summary>True if there was something to close.</summary>
    public bool Back() { if (!Choosing) return false; Choosing = false; return true; }
}

public sealed partial class GameModel : ObservableObject
{
    public KnownGame Game { get; }
    public string Name => Game.Profile.Name;
    public PerformanceModel Performance { get; }
    public ModsModel Mods { get; }
    public TrophiesModel Trophies { get; }
    [ObservableProperty] public partial int Tab { get; set; }

    public GameModel(GameHub hub, KnownGame game, Action<string> say)
    {
        Game = game;
        Performance = new(hub, game, say, () => Tab = 1);
        Mods = new(hub, game, say, Performance.Refresh);
        Trophies = new(hub, game, say);
    }

    partial void OnTabChanged(int value)
    {
        if (value == 0) Performance.Refresh();
        if (value == 1) _ = Mods.Refresh();
        if (value == 2) _ = Trophies.Load();
    }

    public void MoveTab(int by) => Tab = (Tab + by + 3) % 3;
}

public sealed partial class MainModel : ObservableObject
{
    private readonly GameHub _hub;

    public LibraryModel Library { get; }
    [ObservableProperty] public partial ObservableObject Screen { get; private set; }
    [ObservableProperty] public partial string Toast { get; private set; } = "";

    /// <param name="onScreen">Runs something on the thread of the screen: the hub speaks from others.</param>
    public MainModel(GameHub hub, Action<Action> onScreen)
    {
        _hub = hub;
        Library = new(hub, Open);
        Library.Refresh();
        Screen = Library;
        hub.ActiveChanged += () => onScreen(ActiveChanged);
        hub.Live += s => onScreen(() => { if (Shown && Screen is GameModel g && g.Game.Profile.Id == _hub.Active?.Profile.Id) g.Performance.Show(s); });
        hub.Marked += id => onScreen(() => { if (Screen is GameModel g && g.Game.Profile.Id == id) g.Trophies.CatchUp(); });
        hub.Message += m => onScreen(() => Say(m));
    }

    /// <summary>Hidden by the clock it does nothing: a game that is starting needs the machine for itself.</summary>
    public bool Shown
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (value) ActiveChanged();
        }
    } = true;

    public void Say(string message) => Toast = message;
    [RelayCommand] private void CloseToast() => Toast = "";

    private void Open(KnownGame game) => Screen = new GameModel(_hub, game, Say);

    private void ActiveChanged()
    {
        if (!Shown) return;
        Library.Refresh();
        // Opening a game takes you to it; closing it leaves you there, to read how it went.
        if (_hub.Active is { } active && (Screen as GameModel)?.Game.Profile.Id != active.Profile.Id) Open(active);
        else if (Screen is GameModel g) g.Performance.Refresh();
    }

    /// <summary>B: closes the message, then goes back. False if there is nowhere to go back to.</summary>
    public bool Back()
    {
        if (Toast.Length > 0) { Toast = ""; return true; }
        if (Screen is GameModel) { Library.Refresh(); Screen = Library; return true; }
        return Library.Back();
    }

    public void MoveTab(int by) => (Screen as GameModel)?.MoveTab(by);
}
