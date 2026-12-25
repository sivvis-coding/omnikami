namespace SoraKami.Performance;

/// <param name="Differences">What changed since the good day, most likely cause first.</param>
public sealed record Verdict(string Summary, IReadOnlyList<string> Differences);

/// <summary>Explains, in one sentence, why today is worse than a day that went well.</summary>
public static class Diagnosis
{
    private const double MinMinutes = 2, WorseRatio = .88;

    public static Verdict Explain(Session today, IEnumerable<Session> history)
    {
        if (today.Stats.Frames < 200) return new("Aún no hay datos suficientes de esta partida.", []);

        // Frame generation changes what is measured, so only days in the same state are comparable.
        var good = history
            .Where(s => s.Start != today.Start && s.Minutes >= MinMinutes && s.Stats.CapableFps > 0
                        && SameFrameGeneration(s.Conditions, today.Conditions)
                        && s.Conditions.Watts is null == today.Conditions.Watts is null)
            .OrderByDescending(s => s.Stats.CapableFps)
            .ToArray();
        if (good.Length == 0)
            return new($"Va a {today.Stats.AvgFps:0} FPS. {WhatLimits(today.Stats, today.ChosenFps)} Con otra partida podré comparar.", []);

        // The median good day, not the best one: a light area would make every other day look broken.
        var usual = good[good.Length / 2];
        if (today.Stats.CapableFps >= usual.Stats.CapableFps * WorseRatio)
            return new($"Va como siempre: {today.Stats.AvgFps:0} FPS. {WhatLimits(today.Stats, today.ChosenFps)}", []);

        var changes = Changes(today.Conditions, usual.Conditions);
        string worse = $"Hoy da para unos {today.Stats.CapableFps:0} FPS y otros días para {usual.Stats.CapableFps:0}.";
        return changes.Count == 0
            ? new($"{worse} No veo nada distinto en la consola: puede ser la zona del juego.", [])
            : new($"{worse} Lo que ha cambiado: {changes[0]}", changes);
    }

    public static string WhatLimits(FrameStats s, int? wanted) => s.LimitFor(wanted) switch
    {
        Limit.Gpu => "Lo que frena es la gráfica: bajar resolución o calidad sí ayuda.",
        Limit.Cpu => "Lo que frena es el procesador: bajar la resolución no ayudará.",
        Limit.Cap => "Llega a los FPS que has pedido.",
        _ => "No veo qué lo frena: ni la gráfica ni el procesador van al máximo.",
    };

    /// <summary>What makes such a difference that nothing else can be told by comparing both, or null.</summary>
    internal static string? Apart(Conditions now, Conditions then)
    {
        return now.OnBattery != then.OnBattery ? now.OnBattery ? "Ahora juegas con batería y antes con el cargador." : "Ahora juegas con el cargador y antes con batería."
            : Another(now.PowerMode, then.PowerMode) ? $"El modo de energía es «{now.PowerMode}» y era «{then.PowerMode}»."
            : !SameFrameGeneration(now, then) ? "Ha cambiado la generación de fotogramas."
            : !same(now.GameMods, then.GameMods) || !same(now.ModsByHand, then.ModsByHand) ? "Han cambiado los mods del juego."
            : Another(now.GpuDriver, then.GpuDriver) ? "Ha cambiado el driver de la gráfica."
            : Another(now.GameBuild, then.GameBuild) ? "El juego se ha actualizado." : null;

        static bool same(IReadOnlyList<string>? a, IReadOnlyList<string>? b) => (a ?? []).Order().SequenceEqual((b ?? []).Order());
    }

    // What nobody could read may be the same.
    private static bool Another(string? a, string? b) => a != b && a is not (null or "?") && b is not (null or "?");

    private static bool SameFrameGeneration(Conditions a, Conditions b) =>
        (a.Driver.Afmf?.On ?? false) == (b.Driver.Afmf?.On ?? false)
        && a.Helpers.Contains(Helper.LosslessScaling) == b.Helpers.Contains(Helper.LosslessScaling);

    private static List<string> Changes(Conditions now, Conditions then)
    {
        var c = new List<string>();
        if (now.OnBattery && !then.OnBattery) c.Add("hoy juegas con batería y antes con cargador.");
        if (Another(now.PowerMode, then.PowerMode)) c.Add($"el modo de energía es «{now.PowerMode}» y era «{then.PowerMode}».");
        if (now.SleptSinceBoot && !then.SleptSinceBoot) c.Add("la consola ha estado suspendida desde el último arranque. Prueba a reiniciarla.");
        if (Another(now.GpuDriver, then.GpuDriver)) c.Add($"el driver de la gráfica ha cambiado ({then.GpuDriver} → {now.GpuDriver}).");
        if (Another(now.GameBuild, then.GameBuild)) c.Add("el juego se ha actualizado.");
        // Days from before anybody looked for the ones put by hand say nothing about them.
        var byHand = then.ModsByHand is { } known ? (now.ModsByHand ?? []).Except(known) : [];
        foreach (var m in now.GameMods.Except(then.GameMods).Concat(byHand)) c.Add($"hay un mod nuevo: {m}.");
        foreach (var h in now.Helpers.Except(then.Helpers)) c.Add($"está abierto {h}, y antes no.");
        if (now.FreeMemoryMb < 1500 && then.FreeMemoryMb >= 3000)
            c.Add($"queda poca memoria libre ({now.FreeMemoryMb / 1024.0:0.0} GB). Cierra otros programas.");
        return c;
    }
}

public static class Helper
{
    public const string LosslessScaling = "Lossless Scaling";
}
