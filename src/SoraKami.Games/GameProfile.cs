namespace SoraKami.Games;

/// <summary>
/// The common vocabulary: what a graphics option does, whatever each game calls it.
/// Advice is written against these names, so it works for every game that maps them.
/// </summary>
public enum Option
{
    Preset, DisplayMode, Vsync, Hdr,
    FrameCap, DynamicFps, FrameGeneration,
    Upscaler, UpscalerQuality, Sharpness,
    RenderScale, DynamicResolution, RenderScaleMin, RenderScaleMax,
    GlobalIllumination, AmbientOcclusion, Shadows, Reflections, Volumetrics, Effects,
    Textures, DrawDistance, AnimationDistance, Vegetation, Terrain,
    MotionBlur, DepthOfField, ChromaticAberration, FilmGrain,
}

public enum Symptom { Blurry, Stutter }
public enum SettingsFormat { Xml, Ini, Json }
public enum AntiCheat { Unknown, None, Present }
public enum LimitedBy { Gpu, Cpu }

/// <summary>What SoraKami knows about one game. Games without a folder get <see cref="Generic"/>.</summary>
public sealed record GameProfile
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>File name of the running game, such as "Game.exe".</summary>
    public required string Exe { get; init; }
    public int? SteamAppId { get; init; }
    /// <summary>What Nexus Mods calls it in its addresses.</summary>
    public string? NexusDomain { get; init; }
    public AntiCheat AntiCheat { get; init; }
    public SettingsFile? Settings { get; init; }
    /// <summary>The same game from other stores, when the program or the settings file is another one.</summary>
    public IReadOnlyList<OtherVersion> OtherVersions { get; init; } = [];
    /// <summary>What the game always does, with no way to turn it off or to know. Keeps the driver from doing it twice.</summary>
    public IReadOnlyList<Option> AlwaysHas { get; init; } = [];
    public IReadOnlyDictionary<Symptom, IReadOnlyList<RecipeStep>> Recipes { get; init; } = new Dictionary<Symptom, IReadOnlyList<RecipeStep>>();
    public IReadOnlyList<ModInfo> Mods { get; init; } = [];
    public IReadOnlyDictionary<string, TrophyGuide> Trophies { get; init; } = new Dictionary<string, TrophyGuide>();
    /// <summary>False when there is no folder for this game.</summary>
    public bool Tailored { get; init; } = true;

    /// <summary>File names its program can have, the main one first.</summary>
    public IEnumerable<string> Exes => Exe.Length == 0 ? [] : OtherVersions.Select(v => v.Exe).Prepend(Exe);

    /// <summary>Where the settings file can be, best guess first.</summary>
    /// <param name="exe">Program that was seen running, if any.</param>
    public IEnumerable<string> SettingsPaths(string? exe)
    {
        if (Settings is null) return [];
        bool Seen(OtherVersion v) => v.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase);
        var others = OtherVersions.Where(v => v.SettingsPath is not null).OrderByDescending(Seen).ToArray();
        var paths = others.Select(v => v.SettingsPath!);
        // The main one goes first unless another version was seen running.
        return others.Any(Seen) ? [.. paths, Settings.Path] : [Settings.Path, .. paths];
    }

    public static GameProfile Generic(string name, string exe, int? steamAppId) => new()
    {
        Id = steamAppId is { } id ? $"steam-{id}" : Slug(Path.GetFileNameWithoutExtension(exe)),
        Name = name, Exe = exe, SteamAppId = steamAppId, Tailored = false,
    };

    public static string Slug(string text)
    {
        var slug = new string([.. text.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')]).Trim('-');
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Length > 0 ? slug : "game";
    }
}

/// <param name="SettingsPath">Null when it is the same file.</param>
public sealed record OtherVersion(string Exe, string? SettingsPath = null);

/// <param name="Path">Starts with %LOCALAPPDATA%, %APPDATA%, %DOCUMENTS% or %GAME% (the folder of the executable).</param>
/// <param name="WithEveryChange">The preset that means "custom", if the game has to be told whenever anything else changes.</param>
public sealed record SettingsFile(
    string Path, SettingsFormat Format, IReadOnlyDictionary<Option, OptionMap> Options,
    IReadOnlyDictionary<Option, string>? WithEveryChange = null);

/// <summary>Where an option lives in the settings file and what it accepts: a list of values, or a range.</summary>
/// <param name="Key">XML: element name or path. INI: "Section/Key". JSON: "a/b/c".</param>
/// <param name="On">Value that turns it on. With several, the one to recommend.</param>
/// <param name="Off">Value that means "off".</param>
public sealed record OptionMap(
    string Key, IReadOnlyList<string>? Values = null, double? Min = null, double? Max = null, double? Step = null,
    string? On = null, string? Off = null)
{
    /// <summary>Values are written into the settings as they are, so nothing in them may mean something else there.</summary>
    internal static bool IsPlain(string value) => value.Length is > 0 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '+' or '-' or ' ');

    public bool Allows(string value)
    {
        if (!IsPlain(value)) return false;
        if (Values is not null) return Values.Contains(value);
        return double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            && v >= Min && v <= Max
            && (Step is not { } s || Math.Abs((v - Min.Value) / s - Math.Round((v - Min.Value) / s)) < 1e-6);
    }

    /// <summary>Numbers can be written in many ways: the game may leave our 0.5 as 0.500000.</summary>
    public bool Same(string a, string b) => Short(a) == Short(b);
    public string Short(string value) => Values is null && double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var v)
        ? v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) : value;
}

/// <summary>One change that helps with a symptom. It either sets options, points to a mod, or explains what to do.</summary>
/// <param name="Tested">True only if somebody confirmed it on the handheld.</param>
public sealed record RecipeStep(
    string Title, string Why, IReadOnlyDictionary<Option, string>? Set = null, string? Mod = null,
    When? When = null, string? Source = null, bool Tested = false);

/// <summary>Conditions are a closed list on purpose: game folders hold data, not code.</summary>
public sealed record When(LimitedBy? LimitedBy = null, double? RealFpsAtLeast = null, double? RealFpsBelow = null);

/// <param name="Files">Files it puts in the game folder. Used to tell apart downloads and to spot clashes.</param>
/// <param name="Rename">Files that must change name when installed: from the name in the download to the name in the game.</param>
/// <param name="Into">Folder inside the one of the program where all of it goes. Without it, next to the program or where the folders that it brings say.</param>
/// <param name="Needs">Options that must have a given value for the mod to work.</param>
public sealed record ModInfo(
    string Id, string Name, string What, string Url, IReadOnlyList<string> Files,
    IReadOnlyDictionary<string, string>? Rename = null, string? Into = null,
    string? TestedWith = null, string? Risk = null, string? AfterInstall = null,
    IReadOnlyDictionary<Option, string>? Needs = null, IReadOnlyList<string>? ConflictsWith = null, string? Source = null);

/// <param name="Name">Official English name, only to make the file readable.</param>
/// <param name="Missable">Null when nobody has confirmed it.</param>
public sealed record TrophyGuide(
    string? Name = null, string? How = null, string? When = null, bool? Missable = null, string? Source = null);
