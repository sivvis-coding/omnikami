using System.Globalization;
using System.Text.Json;
using SoraKami.Games;

namespace SoraKami.Performance;

/// <summary>What a change is for.</summary>
public enum Goal { Smoothness, Image, Other }

/// <summary>What goes first, as on a console: the FPS, or the image. How far each one gets depends on the game.</summary>
public enum PlayMode { Performance, Quality }

/// <summary>Changes to agree on before making them.</summary>
/// <param name="Plan">How the limit and the driver would be. They change at once.</param>
/// <param name="Set">Options of the game itself. They have to wait until it is closed.</param>
public sealed record Proposal(Goal Goal, GamePlan Plan, IReadOnlyDictionary<Option, string> Set)
{
    /// <summary>To follow our own advice, when it is something that can be done from here.</summary>
    public static Proposal? Of(Advice advice, Symptom symptom, Situation now) => advice is { Set: null, Driver: null } ? null : new(
        symptom == Symptom.Blurry ? Goal.Image : Goal.Smoothness,
        advice.Driver is { } driver ? now.Plan.And(driver) : now.Plan, advice.Set ?? new Dictionary<Option, string>());

    /// <summary>
    /// To follow all of our own advice at once, as far as it can be done from here. The first ones are the most important: what comes
    /// later and changes the same, or does not go with them, stays out.
    /// </summary>
    /// <returns>Null if there is nothing to do.</returns>
    public static Proposal? All(IEnumerable<Advice> advice, Symptom? symptom, Situation now)
    {
        var none = new Proposal(symptom switch { Symptom.Blurry => Goal.Image, Symptom.Stutter => Goal.Smoothness, _ => Goal.Other }, now.Plan, new Dictionary<Option, string>());
        var (all, driver) = (none, new DriverState());
        foreach (var a in advice.Where(a => a is { Set: not null } or { Driver: not null }))
        {
            if (a.Set?.Keys.Any(all.Set.ContainsKey) == true || a.Driver?.Only(driver) is { } again && again != new DriverState()) continue;
            var next = all with { Plan = a.Driver is { } more ? all.Plan.And(more) : all.Plan, Set = all.Set.With(a.Set) };
            if (Advisor.Against(all.On(now), next.On(now)) is null) (all, driver) = (next, driver.Or(a.Driver ?? new()));
        }
        return all == none ? null : all;
    }

    /// <summary>All that a mode changes in a game.</summary>
    /// <param name="hz">What the screen admits. The limit goes down by itself to what the game holds.</param>
    /// <param name="short">See <see cref="Advisor.For"/>.</param>
    public static Proposal For(PlayMode mode, Situation now, int hz, bool @short = false)
    {
        int fps = mode == PlayMode.Performance ? Math.Clamp(hz, Advisor.Smooth, GamePlan.HighestTarget) : Advisor.Smooth;
        var then = now with { Plan = now.Plan.At(fps) with { Auto = true } };
        return All(Advisor.For(mode, then, @short), null, then) ?? new(Goal.Other, then.Plan, new Dictionary<Option, string>());
    }

    /// <summary>The same, without what of the plan of then somebody else has changed since: only what it changes is agreed on.</summary>
    public Proposal Without(DriverState theirs, GamePlan then) => this with { Plan = Plan.Without(theirs.Where(of => of(Plan.Driver ?? new()) == of(then.Driver ?? new()))) };

    /// <summary>How things would be with it.</summary>
    internal Situation On(Situation now) => now with
    {
        Plan = Plan, Driver = Plan.Driver?.Or(now.Driver) ?? now.Driver,
        Settings = now.Settings.With(Set),
    };
}

/// <summary>An option of the game for the player to move by hand.</summary>
/// <param name="Less">What it would be one step down, or null if it is as low as it goes. The same with <paramref name="More"/>.</param>
public sealed record Knob(Option Option, string Name, string Now, string? Less, string? More);

/// <summary>All the graphics of a game at once. The numbers are where each word of the games is.</summary>
public enum Level { Low = 1, Medium = 2, High = 3, Highest = 5 }

/// <summary>
/// Lets somebody who is not trusted choose among what can be changed: tells them what there is, and takes back names and values.
/// Everything has to be on the list and follow the rules of <see cref="Advisor"/>, or nothing of it counts.
/// </summary>
public static class Proposals
{
    // They change the screen that the panel is on, or many things at once, or follow from the limit.
    private static readonly Option[] NotToChoose = [Option.Preset, Option.DisplayMode, Option.Hdr, Option.FrameCap, Option.DynamicFps];

    /// <summary>Lines that fit on the screen: the player has to see all that changes before saying yes.</summary>
    public const int AtMost = 6;

    /// <summary>What the player calls them.</summary>
    public static readonly IReadOnlyDictionary<Option, string> Names = new Dictionary<Option, string>
    {
        [Option.Preset] = "calidad general", [Option.DisplayMode] = "modo de pantalla", [Option.Hdr] = "HDR",
        [Option.FrameCap] = "límite del propio juego", [Option.DynamicFps] = "velocidad correcta a cualquier FPS",
        [Option.Vsync] = "sincronización vertical", [Option.FrameGeneration] = "generación de fotogramas del juego",
        [Option.Upscaler] = "escalador del juego", [Option.UpscalerQuality] = "calidad del escalador", [Option.Sharpness] = "nitidez del juego",
        [Option.RenderScale] = "resolución interna", [Option.DynamicResolution] = "resolución dinámica",
        [Option.RenderScaleMin] = "resolución mínima", [Option.RenderScaleMax] = "resolución máxima",
        [Option.GlobalIllumination] = "iluminación global", [Option.AmbientOcclusion] = "oclusión ambiental", [Option.Shadows] = "sombras",
        [Option.Reflections] = "reflejos", [Option.Volumetrics] = "niebla y luces", [Option.Effects] = "efectos", [Option.Textures] = "texturas",
        [Option.DrawDistance] = "distancia de dibujado", [Option.AnimationDistance] = "animación a lo lejos", [Option.Vegetation] = "vegetación",
        [Option.Terrain] = "terreno", [Option.MotionBlur] = "desenfoque de movimiento", [Option.DepthOfField] = "desenfoque de fondo",
        [Option.ChromaticAberration] = "bordes de color", [Option.FilmGrain] = "grano",
    };

    private static readonly (string Name, string Called, string What, bool Percent, Func<DriverState, Setting?> Of, Func<Setting, DriverState> With)[] Driver =
    [
        ("ris", "Nitidez del driver (RIS)", "nitidez del driver de AMD, en %", true, d => d.Ris, s => new(Ris: s)),
        ("rsr", "Escalador del driver (RSR)", "escalador del driver de AMD, para juegos a menos de 1080p", false, d => d.Rsr, s => new(Rsr: s)),
        ("afmf", "Fotogramas del driver (AFMF)", "fotogramas generados por el driver de AMD", false, d => d.Afmf, s => new(Afmf: s)),
    ];

    /// <summary>What can be chosen, a line each: its name, what it is, what it admits and how it is now. Also what cannot be turned on, and why.</summary>
    public static IReadOnlyList<string> Choices(Situation now)
    {
        bool generating = Advisor.Against(now, now.At(GamePlan.LowestTarget)) is not null;
        List<string> all = ["para: lo que mejora. Vale fluidez, imagen, otra.", "Al momento:",
            $"limite: límite de FPS. Vale un número de {(generating ? Advisor.RealFpsForGeneration : GamePlan.LowestTarget)} a {GamePlan.HighestTarget}, no. Ahora {(now.Target is { } t ? $"{t}" : "no")}."
                + (generating ? $" De {GamePlan.LowestTarget} a {Advisor.RealFpsForGeneration - 1}, solo si a la vez se quita lo que genera fotogramas." : "")];
        foreach (var d in Driver)
            if (d.Of(now.Driver) is { } s)
                Add(d.Name, d.What, d.Percent ? "un número de 10 a 100 de 10 en 10, no" : "sí, no", Say(d.Percent, s), s.On ? null : now with { Driver = d.With(s with { On = true }).Or(now.Driver) });
        if (Own(now).Any()) all.Add("Al cerrar el juego:");
        foreach (var (option, map) in Own(now))
        {
            var (current, values, holder) = (Known(map, now.Settings[option]), Values(option, map), now.Holder(option));
            if (holder is not null) Add(Name(option), Names[option], $"{holder.Needs![option]}, y con {holder.Name} ningún otro", current, null);
            else if (values is [var only] && only == current) all.Add($"{Name(option)}: {Names[option]}. Ahora {current}. Se cambia en el menú del juego, no desde aquí.");
            else Add(Name(option), Names[option], Admits(map, values), current,
                current == map.Off && values?.FirstOrDefault(v => v != map.Off) is { } on ? now with { Settings = now.Settings.With(new Dictionary<Option, string> { [option] = on }) } : null);
        }
        return all;

        void Add(string name, string what, string admits, string current, Situation? on) =>
            all.Add($"{name}: {what}. " + (on is not null && Advisor.Against(now, on) is { } why ? $"Ahora {current}, y no se puede activar. {why}" : $"Vale {admits}. Ahora {current}."));
    }

    // What the folder does not admit may be anything, even of another program.
    private static string Known(OptionMap map, string value) => (map.Values?.Contains(value) ?? double.TryParse(value, CultureInfo.InvariantCulture, out _)) ? value : "otro";

    // A switch is turned on in the way that the folder recommends: the others may be for another graphics card. Without one, nobody knows how.
    private static IReadOnlyList<string>? Values(Option option, OptionMap map) =>
        map.Off is { } off && (map.On is not null || option == Option.FrameGeneration) ? [.. new[] { off, map.On }.OfType<string>()] : map.Values;

    /// <summary>The limit that the player asks for. It is theirs to choose, so nobody argues with it.</summary>
    /// <param name="fps">Null for none.</param>
    /// <returns>Null if it is the one there is.</returns>
    public static Proposal? Limit(int? fps, Situation now) => fps == now.Target ? null : new(Goal.Other, now.At(fps).Plan, Advisor.ForLimit(now.At(fps)));

    /// <returns>Null if it changes nothing.</returns>
    /// <exception cref="ProposalException">Something in it cannot be, and why.</exception>
    public static Proposal? Read(IReadOnlyDictionary<string, string> asked, Situation now)
    {
        var (goal, after, driver, set) = (Goal.Other, now.Plan, new DriverState(), new Dictionary<Option, string>());
        foreach (var (name, value) in asked)
        {
            bool no = value is "no" or "false", yes = value is "sí" or "si" or "true";
            int? number = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
            if (name == "para") goal = value switch { "fluidez" => Goal.Smoothness, "imagen" => Goal.Image, _ => Goal.Other };
            else if (name == "limite" && (no || number is >= GamePlan.LowestTarget and <= GamePlan.HighestTarget)) after = after.At(no ? null : number);
            else if (Driver.FirstOrDefault(d => d.Name == name) is { Of: { } of } aid && of(now.Driver) is { } current && (no || (aid.Percent ? number is >= 0 and <= 100 : yes)))
                driver = aid.With(new(!no && number != 0, number is > 0 and var percent ? Math.Max((percent + 5) / 10 * 10, 10) : current.Value)).Or(driver); // the driver has no others
            else if (Own(now).FirstOrDefault(o => Name(o.Option) == name) is { Map: { } map } own && map.Allows(value)
                     && (Values(own.Option, map)?.Contains(value) != false || now.Holder(own.Option) is not null)) set[own.Option] = map.Short(value); // whoever holds it has a better reason
            else throw new ProposalException($"Pídelo de otra manera. Detalle técnico: «{(name.Length + value.Length > 60 ? $"{name}: {value}"[..60] + "…" : $"{name}: {value}")}».");
        }

        driver = driver.Where(of => of(driver) is { } to && of(now.Driver) is { } from && !to.SameEffect(from));
        set = set.Where(o => !now.Is(o.Key, o.Value)).ToDictionary();
        if (driver == new DriverState() && set.Count == 0 && after.Target == now.Target) return null;
        if (driver != new DriverState()) after = after.And(driver);

        var proposal = new Proposal(goal, after, set);
        var then = proposal.On(now);
        if (Advisor.Against(now, then) is { } why) throw new ProposalException(why);
        // A new limit may need the one of the game itself out of the way.
        if (after.Target != now.Target) proposal = proposal with { Set = set.With(Advisor.ForLimit(then)) };
        var (atOnce, later) = Changes(proposal, now);
        return atOnce.Count + later.Count <= AtMost ? proposal : throw new ProposalException("Son demasiados cambios de una vez. Pide menos.");
    }

    /// <summary>Why it should not be done, or null.</summary>
    public static string? Against(Proposal proposal, Situation now) => Advisor.Against(now, proposal.On(now));

    /// <summary>Why something that could be done when it was proposed can no longer be, or null.</summary>
    public static string? Late(Proposal proposal, Situation then, Situation now) =>
        Advisor.Against(then, proposal.On(then)) is null ? Advisor.Against(now, proposal.On(now)) : null;

    /// <summary>What would change, for the player: at once, and when the game is closed. In our words, whoever has proposed it.</summary>
    public static (IReadOnlyList<string> AtOnce, IReadOnlyList<string> Later) Changes(Proposal proposal, Situation now)
    {
        List<string> at = [], later = [];
        if (proposal.Plan.Target != now.Target) at.Add($"Límite de FPS: {Fps(now.Target)} → {Fps(proposal.Plan.Target)}");
        foreach (var d in Driver)
            if (d.Of(now.Driver) is { } from && d.Of(proposal.Plan.Driver ?? new()) is { } to && !to.SameEffect(from)) at.Add($"{d.Called}: {Say(d.Percent, from, " %")} → {Say(d.Percent, to, " %")}");
        var along = proposal.Set.Count == 0 ? null : now.Game.Settings!.WithEveryChange?.Where(w => !proposal.Set.ContainsKey(w.Key) && now.Settings.ContainsKey(w.Key) && !now.Is(w.Key, w.Value));
        foreach (var (option, value) in proposal.Set.Concat(along ?? []))
            later.Add($"{char.ToUpperInvariant(Names[option][0])}{Names[option][1..]}: {Say(option, now.Settings.GetValueOrDefault(option), now)} → {Say(option, value, now)}");
        return (at, later);

        static string Fps(int? target) => target is { } t ? $"{t}" : "sin límite";
    }

    /// <summary>What else the player has to know, before and after. Empty if nothing.</summary>
    public static string Mind(Proposal proposal, Situation now)
    {
        List<string> all = [];
        if (proposal.Set.ContainsKey(Option.DynamicFps)) all.Add("El juego no trae ese límite: hasta que lo cierres puede ir a cámara lenta.");
        else if (proposal.Set.ContainsKey(Option.FrameCap)) all.Add("El propio juego tiene otro límite, y ese no cambia hasta que lo cierres.");
        // The driver changes at once, and the game not yet.
        var (then, meanwhile) = (proposal.On(now), now with { Settings = now.Meanwhile ?? now.Settings });
        if (Advisor.Against(now, then) is null && Advisor.Against(meanwhile, then with { Settings = meanwhile.Settings }) is { } clash) all.Add($"Hasta que cierres el juego puede ir peor. {clash}");
        if (now.Driver.Rsr is { On: false } && proposal.Plan.Driver?.Rsr is { On: true }) all.Add("RSR solo hace algo si bajas la resolución dentro del juego, a 900p o 720p. Vale en pantalla completa sin bordes, y así puedo seguir saliendo encima.");
        else if (Advisor.ShouldLeaveExclusive(then)) all.Add("Y ponlo sin bordes, en sus opciones de pantalla o con mi consejo de Rendimiento: en pantalla completa exclusiva se minimiza al llamarme.");
        return string.Join(' ', all);
    }

    private static IEnumerable<(Option Option, OptionMap Map)> Own(Situation now) =>
        (now.Game.Settings?.Options ?? new Dictionary<Option, OptionMap>()).Where(o => !NotToChoose.Contains(o.Key) && now.Settings.ContainsKey(o.Key)).Select(o => (o.Key, o.Value));

    // --- by hand ---

    // Those that make the picture better or worse. The rest are of taste, or have to do with the FPS or the screen.
    private static readonly Option[] Quality = [Option.GlobalIllumination, Option.AmbientOcclusion, Option.Shadows, Option.Reflections, Option.Volumetrics, Option.Effects,
        Option.Textures, Option.DrawDistance, Option.AnimationDistance, Option.Vegetation, Option.Terrain];

    /// <summary>What the player can move, with the screen mode, which is theirs to choose. The limit is chosen with the FPS. What a mod needs in its own way stays out.</summary>
    public static IReadOnlyList<Knob> Knobs(Situation now)
    {
        List<Knob> all = [];
        foreach (var (option, map) in (now.Game.Settings?.Options ?? new Dictionary<Option, OptionMap>()).Where(o => o.Key == Option.DisplayMode || !NotToChoose.Contains(o.Key)).OrderBy(o => o.Key))
        {
            if (!now.Settings.TryGetValue(option, out var value) || now.Holder(option) is not null) continue;
            var (less, more) = Around(option, map, value);
            if (less is not null || more is not null) all.Add(new(option, $"{char.ToUpperInvariant(Names[option][0])}{Names[option][1..]}", Say(option, value, now), less, more));
        }
        return all;
    }

    // One of an unknown value goes to the first there is: from there on it is known.
    private static (string? Less, string? More) Around(Option option, OptionMap map, string value)
    {
        if (Values(option, map)?.Where(v => !v.Contains("DLSS", StringComparison.OrdinalIgnoreCase)).ToArray() is { } values) // that one is only for the cards of NVIDIA
        {
            int here = Array.FindIndex(values, v => map.Same(v, value));
            return here < 0 ? (null, values.FirstOrDefault()) : (values.ElementAtOrDefault(here - 1), values.ElementAtOrDefault(here + 1));
        }
        if (map is not { Min: { } min, Max: { } max } || !double.TryParse(value, CultureInfo.InvariantCulture, out var number)) return (null, null);
        // It may be between two steps, and the game only takes whole ones.
        double step = map.Step ?? (max - min) / 10, at = (number - min) / step;
        string? To(double steps) => min + steps * step is var there && there >= min - 1e-6 && there <= max + 1e-6 ? there.ToString("0.######", CultureInfo.InvariantCulture) : null;
        return (To(Math.Ceiling(at - 1e-6) - 1), To(Math.Floor(at + 1e-6) + 1));
    }

    /// <summary>What has to change for all of the quality to be at that level, or at the closest that each option has. What is only a number stays.</summary>
    /// <param name="atMost">What is lower stays: the player had a reason.</param>
    public static IReadOnlyDictionary<Option, string> At(Level level, Situation now, bool atMost = false)
    {
        var set = new Dictionary<Option, string>();
        foreach (var (option, map) in Own(now).Where(o => Quality.Contains(o.Option) && now.Holder(o.Option) is null))
            if (map.Values?.Select(v => (Value: v, Rank: RankOf(map, v))).Where(v => v.Rank is not null).OrderBy(v => Math.Abs(v.Rank!.Value - (int)level)).ThenBy(v => v.Rank).FirstOrDefault().Value is { } best && !now.Is(option, best)
                && !(atMost && (now.Is(option, map.Off ?? "") || RankOf(map, now.Settings[option]) < RankOf(map, best))))
                set[option] = best;
        return set;
    }

    /// <summary>Whether its quality can be changed from here.</summary>
    public static bool HasLevels(Situation now) => Enum.GetValues<Level>().Any(l => At(l, now).Count > 0);

    private static readonly string[] Ranks = ["mínimo", "bajo", "medio", "alto", "muy alto", "máximo"];
    private static int? RankOf(OptionMap map, string value) => Array.IndexOf(Ranks, Word(map, value)) is >= 0 and var rank ? rank : null;

    private static string Name(Option option) => JsonNamingPolicy.CamelCase.ConvertName($"{option}"); // as in the game folders
    private static string Say(bool percent, Setting s, string unit = "") => !s.On ? "no" : percent ? $"{s.Value}{unit}" : "sí";
    private static string Admits(OptionMap map, IReadOnlyList<string>? values) => values is not null ? string.Join(", ", values) + (int.TryParse(map.Off, out _) ? $", y {map.Off} es que no" : "")
        : string.Create(CultureInfo.InvariantCulture, $"de {map.Min} a {map.Max}{(map.Step is { } step ? $" de {step} en {step}" : "")}");

    // --- the values of a game, as somebody would say them ---

    private static string Say(Option option, string? value, Situation now)
    {
        if (value is null) return "?";
        var map = now.Game.Settings!.Options[option];
        if (option == Option.DisplayMode && (value == map.On || value == map.Off)) return value == map.On ? "sin bordes" : "pantalla completa exclusiva";
        if (map.Off is { } off && map.Same(value, off)) return "no";
        if (map is { Off: not null, Values.Count: 2 }) return "sí";
        if (option == Option.FrameCap) return Advisor.FpsOf(value) is < int.MaxValue and var fps ? $"{fps}" : "sin límite";
        if (double.TryParse(value, CultureInfo.InvariantCulture, out var number))
            return number.ToString("0.##", CultureInfo.GetCultureInfo("es-ES")) + (option is Option.RenderScale or Option.RenderScaleMin or Option.RenderScaleMax ? " %" : "");
        return Word(map, value);
    }

    private static string Word(OptionMap map, string value)
    {
        // Some games put the same long word before all of them.
        int common = map.Values?.Where(v => v != value).Select(v => v.Zip(value).TakeWhile(c => c.First == c.Second).Count()).DefaultIfEmpty(0).Min() ?? 0;
        var word = value[(value.LastIndexOf('_', Math.Max(0, common - 1)) + 1)..];
        return word.Replace("_", "").ToUpperInvariant() switch
        {
            "LOWEST" or "LIGHTEST" => "mínimo", "LOW" or "LIGHT" or "FEW" or "LIMITED" => "bajo", "MEDIUM" or "STANDARD" or "NORMAL" => "medio",
            "HIGH" or "MANY" => "alto", "VERYHIGH" => "muy alto", "HIGHEST" or "ULTRA" => "máximo", "OFF" => "no", "ON" => "sí",
            "CUSTOM" or "CUSTOMIZED" => "a medida",
            _ => word.Length > 12 ? $"{word[..12]}…" : word, // there has to be room for all of it
        };
    }
}

public static class Changing
{
    /// <summary>The same options with some of them changed.</summary>
    public static Dictionary<Option, string> With(this IReadOnlyDictionary<Option, string>? all, IReadOnlyDictionary<Option, string>? changes)
    {
        var result = new Dictionary<Option, string>(all ?? new Dictionary<Option, string>());
        foreach (var (option, value) in changes ?? new Dictionary<Option, string>()) result[option] = value;
        return result;
    }
}

/// <summary>With words for the player.</summary>
public sealed class ProposalException(string message) : PlayerException(message);
