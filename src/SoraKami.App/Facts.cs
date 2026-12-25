using System.Reflection;
using SoraKami.App.Models;
using SoraKami.Performance;

namespace SoraKami.App;

/// <summary>What the machine is doing, in lines ready to read. It goes with what the player says.</summary>
public static class Facts
{
    public static string Version { get; } = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0]; // without the code that goes after it

    /// <summary>For Claude: what the panel says of the game, and nothing else about the console or its player.</summary>
    /// <param name="saved">What is remembered of that game.</param>
    public static IReadOnlyList<string> Of(GameModel? game, SavedGame? saved)
    {
        if (game is null) return ["Ningún juego abierto."];
        var (how, trophy) = (game.Performance, game.Trophies);
        List<string> facts =
        [
            $"Juego abierto: {game.Name}",
            how.HasNumbers ? $"FPS: {how.Fps}, {how.CapText}. Ha pedido {(how.Wanted is { } wanted ? $"{wanted}" : "todos los que pueda")}{(how.Auto ? ", con ajuste automático" : "")}."
                : "FPS: sin medir.",
            $"Cómo va: {how.Headline}. {how.Detail}",
        ];
        facts.AddRange(Waiting(saved));
        if (trophy.Covered) facts.Add("Trofeo que mira: uno oculto que no ha querido destapar.");
        else if (trophy.HasSelected) facts.Add($"Trofeo que mira{(trophy.Done ? ", ya conseguido" : "")}: «{trophy.Title}». {trophy.Description} Guía: {trophy.How} {trophy.When} {trophy.Missable}");
        return facts;
    }

    /// <summary>For what the player says is wrong.</summary>
    public static IReadOnlyList<string> Now(GameHub hub)
    {
        List<string> facts = [$"SoraKami {Version}, {DateTime.Now:d/M/yyyy H:mm}"];
        try
        {
            if (hub is { Active: { } game, Session: { } session })
            {
                var (state, all) = (session.State, session.Snapshot());
                facts.Add($"Juego: {game.Profile.Name}{(game.Build is { } build ? $", versión {build} de Steam" : "")}");
                facts.Add($"FPS: {(state.Stats.Frames == 0 ? "sin medir" : $"{state.Stats.AvgFps:0} ahora; en la partida {all.Stats.AvgFps:0} de media y {all.Stats.Low1Fps:0} en el peor 1 %")}. "
                    + $"Límite: {(state.Cap is { } cap ? $"{cap}" : "ninguno")}. Elegido: {(state.Plan.Target is { } wanted ? $"{wanted}" : "sin límite")}{(state.Plan.Auto ? ", automático" : "")}");
                if (state.Screen != ScreenMode.Unknown) facts.Add($"Pantalla: {(state.Screen == ScreenMode.Window ? "en ventana o sin bordes" : "completa exclusiva")}");
                if (hub.Handheld.Power is { } power) facts.Add($"Vatios: {(state.Watts is { } watts ? $"{watts}{(state.Found ? ", los justos" : ", buscando")}" : "sin tocar")}. Los del modo de Armoury Crate: {(power.Most is { } most ? $"{most}" : "no los puedo leer")}");
                facts.AddRange(Waiting(hub.Saved(game.Profile.Id)));
                if (all.Conditions.GameMods.Count > 0) facts.Add($"Mods: {string.Join(", ", all.Conditions.GameMods)}");
                if (all.Conditions.ModsByHand is { Count: > 0 } byHand) facts.Add($"Mods puestos a mano: {string.Join(", ", byHand)}");
                facts.AddRange(Machine(all.Conditions));
            }
            else facts.AddRange(["Ningún juego abierto", .. Machine(hub.Handheld.Now([], null))]);
            if (hub.Told.Count > 0) facts.AddRange(["Últimos avisos:", .. hub.Told.Select(t => $"  {t}")]);
            if (LastCrash(hub.Handheld.DataFolder) is { } crash) facts.AddRange(["Última vez que se cerró sola:", .. crash.Select(l => $"  {l}")]);
        }
        catch (Exception e) when (Trouble.Expected(e)) { facts.Add($"No he podido mirar el resto. {Trouble.Text(e)}"); } // what there is is better than nothing
        return facts;
    }

    private static IEnumerable<string> Waiting(SavedGame? saved)
    {
        if (saved?.Restore == true) yield return "En cuanto cierre el juego, sus gráficos vuelven a como estaban.";
        if (saved?.Later is { } later) yield return $"Cambios ya aceptados que se harán en cuanto cierre el juego: {string.Join(", ", later.Keys.Select(o => Proposals.Names[o]))}.";
    }

    private static IEnumerable<string> Machine(Conditions now)
    {
        yield return $"Driver de AMD {now.GpuDriver}: límite {Say(now.Driver.Cap)}, RIS {Say(now.Driver.Ris)}, RSR {Say(now.Driver.Rsr)}, AFMF {(now.Driver.Afmf is { } a ? a.On ? "sí" : "no" : "no disponible")}";
        yield return $"Windows {Environment.OSVersion.Version}, {(now.OnBattery ? "con batería" : "con el cargador")}, energía «{now.PowerMode}», {now.FreeMemoryMb / 1024.0:0.0} GB de memoria libres";
        if (now.Helpers.Count > 0) yield return $"También abierto: {string.Join(", ", now.Helpers)}";
    }

    private static string Say(Setting? s) => s is { } on ? on.On ? $"{on.Value}" : "no" : "no disponible";

    /// <summary>Where <see cref="App"/> writes it down.</summary>
    public static string CrashPath(string folder) => Path.Combine(folder, "error.txt");

    // The first lines say what and where; the rest is how it got there.
    private static IEnumerable<string>? LastCrash(string folder) =>
        new FileInfo(CrashPath(folder)) is { Exists: true } file && file.LastWriteTime > DateTime.Now.AddDays(-2) ? File.ReadLines(file.FullName).Take(8).Select(l => l.Trim()).ToArray() : null;
}
