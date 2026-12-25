using System.Text.RegularExpressions;
using SoraKami.Games;

namespace SoraKami.Performance;

/// <summary>
/// One thing worth changing. With <see cref="Set"/> or <see cref="Driver"/> SoraKami can do it;
/// with <see cref="ModId"/> it leads to the mod; with none of them it explains what to do.
/// </summary>
public sealed record Advice(
    string Title, string Why, IReadOnlyDictionary<Option, string>? Set = null, DriverState? Driver = null,
    string? ModId = null, bool Tested = false);

/// <param name="Settings">The game's options, counting as done what waits for it to be closed. Empty if unknown.</param>
/// <param name="Plan">What the player wants, as far as it is still so.</param>
/// <param name="Helpers">Other scaling programs that are open.</param>
/// <param name="Mods">Ids of the installed mods.</param>
/// <param name="Meanwhile">The game's options until it is closed, when something waits for that.</param>
/// <param name="Exclusive">It has been seen with the screen for itself.</param>
/// <param name="Escapes">It has been seen in a window well over our limit.</param>
public sealed record Situation(
    GameProfile Game, FrameStats Stats, DriverState Driver, IReadOnlyDictionary<Option, string> Settings, GamePlan Plan,
    IReadOnlyList<string> Helpers, IReadOnlyList<string> Mods, IReadOnlyDictionary<Option, string>? Meanwhile = null,
    bool Exclusive = false, bool Escapes = false)
{
    /// <summary>FPS the player wants; null means as many as possible.</summary>
    public int? Target => Plan.Target;

    /// <summary>The same with another limit.</summary>
    public Situation At(int? fps) => this with { Plan = Plan.At(fps) };

    /// <summary>Whether the game has that option, and like that.</summary>
    internal bool Is(Option option, string value) =>
        Settings.TryGetValue(option, out var now) && (now == value || Game.Settings?.Options.GetValueOrDefault(option)?.Same(now, value) == true);

    /// <summary>The installed mod that needs that option in its own way, if there is one.</summary>
    internal ModInfo? Holder(Option option) => Game.Mods.FirstOrDefault(m => Mods.Contains(m.Id) && m.Needs?.ContainsKey(option) == true);
}

/// <summary>
/// Decides what to recommend and in which order. The general rules live here and work for any game;
/// what is specific to one comes from its folder. At most one upscaler, one sharpener and one frame
/// generator are ever recommended at once.
/// </summary>
public static class Advisor
{
    /// <summary>Below this, generated frames look and feel worse than none.</summary>
    public const int RealFpsForGeneration = 40;

    public static IReadOnlyList<Advice> Advise(Situation s, Symptom? symptom)
    {
        var all = new List<Advice>();
        all.AddRange(Clashes(s).Select(c => Alone(s, c)));
        all.AddRange(Limit(s));
        if (symptom is { } what)
        {
            all.AddRange(Recipe(s, what));
            if (what == Symptom.Blurry) all.AddRange(Sharpen(s));
        }
        all.AddRange(MoreFps(s));
        all.AddRange(Screen(s));
        return all;
    }

    // --- one button for all of it ---

    /// <summary>What a mode is made of. As in <see cref="Advise"/>, the first ones are the most important.</summary>
    /// <param name="s">With the FPS of that mode.</param>
    /// <param name="short">It has been played like this already, and it was not enough.</param>
    public static IReadOnlyList<Advice> For(PlayMode mode, Situation s, bool @short = false)
    {
        List<Advice> all = [.. Clashes(s).Select(c => Alone(s, c)), .. Limit(s)];
        if (mode == PlayMode.Performance)
        {
            // First what gives FPS for little: scaling, and frames in between if there are enough real ones.
            if (Upscaling(s) is { } scale) all.Add(Alone(s, new("Activa el escalado del juego", "", Set: scale)));
            var between = s.Stats.Reaches(Smooth) ? [] : Generation(s).Where(a => a is { Set: not null } or { Driver: not null }).Select(a => Alone(s, a)).ToArray();
            all.AddRange(between);
            all.Add(new("Baja los gráficos", "", Set: Proposals.At(@short && between.Length == 0 ? Level.Low : Level.Medium, s, atMost: true)));
        }
        else
        {
            if (IsOn(s, Option.FrameGeneration) && s.Game.Settings?.Options.GetValueOrDefault(Option.FrameGeneration)?.Off is { } off && s.Holder(Option.FrameGeneration) is null)
                all.Add(new("Quita los fotogramas generados", "", Set: new Dictionary<Option, string> { [Option.FrameGeneration] = off }));
            if (s.Driver.Afmf is { On: true }) all.Add(new("Apaga AFMF", "", Driver: new(Afmf: new(false, 0))));
            all.Add(new("Sube los gráficos", "", Set: Proposals.At(Level.High, s)));
            all.AddRange(Recipe(s, Symptom.Blurry).Where(a => a.Set is not null));
        }
        if (Dynamic(s, mode == PlayMode.Performance ? Smooth : TargetKeeper.Floor) is { } dynamic) all.Add(new("Ajusta la resolución dinámica", "", Set: dynamic));
        all.AddRange(Screen(s).Where(a => a.Set is not null));
        return all;
    }

    /// <summary>What a game has to reach for the player to call it smooth.</summary>
    public const int Smooth = 60;

    // In its middle, as nobody has said what each value of a game looks like, or with the one for this graphics card.
    private static Dictionary<Option, string>? Upscaling(Situation s)
    {
        if (IsOn(s, Option.Upscaler) || s.Holder(Option.Upscaler) is not null || !s.Settings.ContainsKey(Option.Upscaler)
            || s.Game.Settings?.Options.GetValueOrDefault(Option.Upscaler) is not { Values: { } values, Off: { } off } map) return null;
        var on = values.Where(v => v != off && !v.Contains("DLSS", StringComparison.OrdinalIgnoreCase)).ToArray();
        return (map.On ?? on.FirstOrDefault(v => v.Contains("FSR", StringComparison.OrdinalIgnoreCase)) ?? on.ElementAtOrDefault((on.Length - 1) / 2)) is { } best ? new() { [Option.Upscaler] = best } : null;
    }

    // The game itself lowers the resolution, but only as much as it takes to reach those FPS.
    private static Dictionary<Option, string>? Dynamic(Situation s, int fps)
    {
        if (!s.Settings.ContainsKey(Option.DynamicResolution) || s.Holder(Option.DynamicResolution) is not null
            || s.Game.Settings?.Options.GetValueOrDefault(Option.DynamicResolution) is not { Values: { } values } map) return null;
        return values.FirstOrDefault(v => v != map.Off && FpsOf(v) == fps) is { } best && !s.Is(Option.DynamicResolution, best) ? new() { [Option.DynamicResolution] = best } : null;
    }

    // --- without borders or in exclusive full screen ---

    // The panel needs the first, and the limit of AMD the second. With another limit, or without any, the panel wins.
    private static IEnumerable<Advice> Screen(Situation s)
    {
        if (ShouldLeaveExclusive(s))
            yield return new("Pon el juego sin bordes", "Ahora está en pantalla completa exclusiva, y ahí no puedo salir encima: al llamarme, el juego se minimiza."
                + (s.Target is null ? "" : " A cambio, sin bordes el límite de FPS de AMD puede no cumplirse: si lo ves, usa el del propio juego.")
                + (Mode(s)?.On is null ? " Cámbialo en sus opciones de pantalla." : ""), Set: To(Mode(s)?.On));
        else if (s.Escapes && NeedsAmd(s) && !IsExclusive(s))
            yield return new("Pon el juego en pantalla completa exclusiva", "En ventana o sin bordes se salta el límite de FPS de AMD, y no le conozco uno propio. Si lo tiene en sus opciones, úsalo y déjalo como está. A cambio, en exclusiva se minimiza al llamarme."
                + (Mode(s)?.Off is null ? " Cámbialo en sus opciones de pantalla." : ""), Set: To(Mode(s)?.Off));

        static Dictionary<Option, string>? To(string? value) => value is null ? null : new() { [Option.DisplayMode] = value };
    }

    /// <summary>In exclusive full screen nothing can be over the game, so it is better out of it, unless only there it has a limit.</summary>
    internal static bool ShouldLeaveExclusive(Situation s) => IsExclusive(s) && !NeedsAmd(s);

    /// <summary>What its file says is how it will be, and goes before what has been seen. False if nobody knows.</summary>
    private static bool IsExclusive(Situation s) => Mode(s) is { Off: { } exclusive } ? s.Is(Option.DisplayMode, exclusive) : s.Exclusive;

    /// <summary>The player wants a limit, and as far as we know the game has none of its own.</summary>
    private static bool NeedsAmd(Situation s) => s.Target is not null && !s.Settings.ContainsKey(Option.FrameCap);

    /// <summary>Null if it is not known which value is which, or how it is now.</summary>
    private static OptionMap? Mode(Situation s) =>
        s.Settings.ContainsKey(Option.DisplayMode) && s.Game.Settings?.Options.GetValueOrDefault(Option.DisplayMode) is { On: not null, Off: not null } map ? map : null;

    /// <summary>The same rules, for any change. What was already wrong is no reason against it, unless it is what changes.</summary>
    /// <returns>Why it should not be made, or null.</returns>
    public static string? Against(Situation now, Situation then)
    {
        bool on(Func<Situation, bool> what) => what(then) && !what(now);
        bool touched(Advice clash) => clash switch
        {
            { Set: { } needs } => needs.Keys.Any(o => then.Settings[o] != now.Settings.GetValueOrDefault(o)),
            { Driver.Rsr: not null } => on(s => s.Driver.Rsr is { On: true }) || on(s => IsOn(s, Option.Upscaler)),
            { Driver.Ris: not null } => on(s => s.Driver.Ris is { On: true }) || on(GameSharpens),
            _ => on(s => s.Driver.Afmf is { On: true }) || on(s => IsOn(s, Option.FrameGeneration)),
        };
        if (Clashes(then).FirstOrDefault(touched) is { } clash) return clash.Why;
        var enough = $"Generar fotogramas solo sale bien a partir de {RealFpsForGeneration} FPS reales";
        if (starved(then) && !starved(now)) return $"{enough}, y con un límite de {then.Target} no llega.";
        if (Generates(then) && !Generates(now))
        {
            if (now.Stats.Frames == 0) return "Para generar fotogramas tengo que saber a cuántos FPS va de verdad, y aún no lo he medido. Juega un minuto y pídemelo otra vez.";
            if (!now.Stats.Reaches(RealFpsForGeneration)) return $"{enough}, y ahora va a {now.Stats.AvgFps:0}.";
        }
        static bool starved(Situation s) => Generates(s) && s.Target < RealFpsForGeneration;
        if (on(s => Number(s, Option.RenderScaleMin) > Number(s, Option.RenderScaleMax))) return "La resolución mínima no puede pasar de la máxima.";
        bool less = then.Settings.Any(o => LowersResolution(o.Key, o.Value, now)) || on(s => s.Driver.Rsr is { On: true });
        return less && Slowest(now) == Performance.Limit.Cpu ? "Lo que frena es el procesador, así que bajar la resolución solo haría que se viera peor." : null;
    }

    /// <summary>What the game itself needs to let the chosen limit through.</summary>
    public static IReadOnlyDictionary<Option, string> ForLimit(Situation s) => Limit(s).FirstOrDefault()?.Set ?? new Dictionary<Option, string>();

    // --- things that fight each other: always first ---

    private static IEnumerable<Advice> Clashes(Situation s)
    {
        bool lossless = s.Helpers.Contains(Helper.LosslessScaling), afmf = s.Driver.Afmf is { On: true }, own = IsOn(s, Option.FrameGeneration);
        if (afmf && (own || lossless))
            yield return new("Apaga AFMF", $"Ya genera fotogramas {(own ? "el propio juego" : "Lossless Scaling")}. Dos a la vez añaden retraso y fallos en la imagen.", Driver: new(Afmf: new(false, 0)));
        else if (own && lossless)
            yield return new("Cierra Lossless Scaling", "El juego ya genera fotogramas. Dos a la vez añaden retraso y fallos en la imagen.");
        if (s.Driver.Rsr is { On: true } rsr && IsOn(s, Option.Upscaler))
            yield return new("Apaga RSR", "El juego ya escala la imagen, y lo hace mejor. Escalarla dos veces la emborrona.", Driver: new(Rsr: rsr with { On = false }));
        if (s.Driver.Ris is { On: true } ris && GameSharpens(s))
            yield return new("Apaga RIS", "El juego ya añade nitidez. Con las dos aparecen bordes y grano.", Driver: new(Ris: ris with { On = false }));

        foreach (var mod in s.Game.Mods.Where(m => s.Mods.Contains(m.Id) && m.Needs is not null))
        {
            var wrong = mod.Needs!.Where(n => s.Settings.ContainsKey(n.Key) && !s.Is(n.Key, n.Value)).ToDictionary();
            if (wrong.Count > 0) yield return new($"Ajusta el juego para {mod.Name}", $"{mod.Name} solo funciona bien con unos ajustes concretos.", Set: wrong);
            if (afmf && mod.Needs!.ContainsKey(Option.FrameGeneration)) yield return new("Apaga AFMF", $"{mod.Name} no funciona con fotogramas generados.", Driver: new(Afmf: new(false, 0)));
        }
    }

    // --- the game's own limit must let the chosen one through ---

    private static IEnumerable<Advice> Limit(Situation s)
    {
        if (s.Game.Settings?.Options.GetValueOrDefault(Option.FrameCap) is not { Values: { } values } || !s.Settings.TryGetValue(Option.FrameCap, out var now)) yield break;
        var steps = values.Select(v => (Text: v, Fps: FpsOf(v))).OrderBy(v => v.Fps).ToArray();
        var wanted = s.Target is { } t && steps.Any(v => v.Fps >= t) ? steps.First(v => v.Fps >= t) : steps[^1];
        var set = new Dictionary<Option, string>();
        if (now != wanted.Text) set[Option.FrameCap] = wanted.Text;

        // The driver will hold it below the game's own steps, and some games then run in slow motion.
        bool between = s.Target is { } x && x != wanted.Fps;
        if (between && s.Game.Settings.Options.GetValueOrDefault(Option.DynamicFps)?.On is { } on && s.Settings.TryGetValue(Option.DynamicFps, out var dyn) && dyn != on)
            set[Option.DynamicFps] = on;
        if (set.Count == 0) yield break;
        yield return new(s.Target is { } f ? $"Prepara el juego para {f} FPS" : "Quita el límite del juego",
            set.ContainsKey(Option.DynamicFps)
                ? "El juego no ofrece ese número. Con su ajuste dinámico activado mantiene la velocidad correcta mientras el driver pone el límite."
                : "El límite del propio juego no coincide con lo que has elegido.", Set: set);
    }

    /// <summary>"60", "60.0" and "FrameLimit_60" are 60. Without a number, or with 0, the game has no limit.</summary>
    internal static int FpsOf(string value) => int.TryParse(Regex.Match(value, "[0-9]+").Value, out var fps) && fps > 0 ? fps : int.MaxValue;

    // --- the game's own recipe ---

    private static IEnumerable<Advice> Recipe(Situation s, Symptom symptom)
    {
        foreach (var step in s.Game.Recipes.GetValueOrDefault(symptom) ?? [])
        {
            if (!Applies(step.When, s)) continue;
            if (step.Mod is { } mod)
            {
                if (s.Mods.Contains(mod)) continue;
                yield return new(step.Title, step.Why, ModId: mod, Tested: step.Tested);
                continue;
            }
            if (step.Set is null) { yield return new(step.Title, step.Why, Tested: step.Tested); continue; }

            // Leave out what a mod needs and what is already so. If the options are unknown, show the whole step.
            var set = step.Set.Where(c => s.Holder(c.Key) is null && !s.Is(c.Key, c.Value)).ToDictionary();
            if (s.Driver.Ris is { On: true }) set.Remove(Option.Sharpness);
            var advice = Alone(s, new(step.Title, step.Why, Set: set, Tested: step.Tested));
            if (set.Count > 0 && Against(s, s with { Settings = s.Settings.With(set), Driver = advice.Driver?.Or(s.Driver) ?? s.Driver }) is null) yield return advice;
        }
    }

    /// <summary>What the game is going to do by itself, the driver has to stop doing.</summary>
    private static Advice Alone(Situation s, Advice advice)
    {
        var already = Clashes(s).Select(c => c.Title).ToHashSet();
        foreach (var clash in Clashes(s with { Settings = s.Settings.With(advice.Set) }).Where(c => c.Driver is not null && !already.Contains(c.Title)))
            advice = advice with { Driver = clash.Driver!.Or(advice.Driver ?? new()), Why = $"{advice.Why} Y {Small(clash.Title)}: {Small(clash.Why)}" };
        return advice;

        static string Small(string text) => char.ToLowerInvariant(text[0]) + text[1..];
    }

    private static bool Applies(When? w, Situation s) => w is null
        || (w.LimitedBy is not { } by || Slowest(s) == (by == LimitedBy.Gpu ? Performance.Limit.Gpu : Performance.Limit.Cpu))
        && (w.RealFpsAtLeast is not { } min || s.Stats.Reaches(min))
        && (w.RealFpsBelow is not { } max || s.Stats.Frames > 0 && !s.Stats.Reaches(max));

    // --- what the driver and other programs can add to any game ---

    private static IEnumerable<Advice> Sharpen(Situation s)
    {
        bool offered = Has(s, Option.Sharpness); // the recipe takes care of it, or nothing has to
        if (!offered && s.Driver.Ris is { On: false })
            yield return new("Activa RIS al 50 %", "Añade nitidez a la imagen ya terminada y casi no cuesta FPS. Si ves bordes blancos, bájalo.", Driver: new(Ris: new(true, 50)));
    }

    private static IEnumerable<Advice> MoreFps(Situation s)
    {
        if (s.Stats.Frames == 0) yield break;
        bool lossless = s.Helpers.Contains(Helper.LosslessScaling);

        // Scaling only helps when the GPU is the problem.
        bool ownUpscaler = Has(s, Option.Upscaler);
        if (Slowest(s) == Performance.Limit.Gpu && !s.Stats.Reaches(s.Target) && !ownUpscaler)
        {
            if (s.Driver.Rsr is { On: false } rsr)
                yield return new("Prueba RSR con menos resolución", "Actívalo y pon el juego a 900p o 720p, en pantalla completa sin bordes si la tiene: la consola lo amplía a 1080p. Si el juego tiene FSR, úsalo en su lugar, que se ve mejor.",
                    Driver: new(Rsr: rsr with { On = true }));
            else if (s.Driver.Rsr is null && !lossless)
                yield return new("Prueba Lossless Scaling", "Pon el juego en ventana sin bordes a 900p y deja que lo amplíe con FSR. Es de pago, en Steam.");
        }

        foreach (var a in Generation(s)) yield return a;
    }

    private static IEnumerable<Advice> Generation(Situation s)
    {
        if (Generates(s) || s.Holder(Option.FrameGeneration) is not null || !s.Stats.Reaches(RealFpsForGeneration) || s.Target is { } t && t <= RealFpsForGeneration) yield break;
        const string feel = "Se ve más fluido, pero no responde más rápido. Va bien si ya mantienes 40 FPS reales; en juegos de reflejos, prueba si te compensa.";
        if (s.Game.Settings?.Options.GetValueOrDefault(Option.FrameGeneration)?.On is { } on && s.Settings.ContainsKey(Option.FrameGeneration))
            yield return new("Prueba la generación de fotogramas del juego", feel, Set: new Dictionary<Option, string> { [Option.FrameGeneration] = on });
        else if (s.Driver.Afmf is { On: false })
            yield return new("Prueba AFMF", feel, Driver: new(Afmf: new(true, 0)));
        else if (s.Driver.Afmf is null)
            yield return new("Prueba Lossless Scaling", feel + " Es de pago, en Steam.");
    }

    // --- helpers ---

    private static Performance.Limit Slowest(Situation s) => s.Stats.LimitFor(s.Target);

    private static bool Has(Situation s, Option option) => s.Game.AlwaysHas.Contains(option) || s.Game.Settings?.Options.ContainsKey(option) == true;

    private static bool IsOn(Situation s, Option option) => s.Game.AlwaysHas.Contains(option) ||
        s.Settings.ContainsKey(option) && s.Game.Settings?.Options.GetValueOrDefault(option)?.Off is { } off && !s.Is(option, off);

    internal static bool Generates(Situation s) => s.Driver.Afmf is { On: true } || s.Helpers.Contains(Helper.LosslessScaling) || IsOn(s, Option.FrameGeneration);

    private static bool GameSharpens(Situation s) => s.Game.AlwaysHas.Contains(Option.Sharpness) || IsOn(s, Option.Upscaler) && Number(s, Option.Sharpness) > 0;

    private static bool LowersResolution(Option option, string value, Situation s) => option switch
    {
        Option.RenderScale or Option.RenderScaleMin or Option.RenderScaleMax => Number(value) < Number(s, option),
        Option.DynamicResolution => s.Settings.ContainsKey(option) && !IsOn(s, option) && IsOn(s with { Settings = s.Settings.With(new Dictionary<Option, string> { [option] = value }) }, option),
        _ => false,
    };

    // Null compares as neither more nor less.
    private static double? Number(Situation s, Option option) => Number(s.Settings.GetValueOrDefault(option));
    private static double? Number(string? value) => double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
}
