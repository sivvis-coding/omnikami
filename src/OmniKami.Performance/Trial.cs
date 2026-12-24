using OmniKami.Games;

namespace OmniKami.Performance;

/// <summary>How a game has been running for as long as nothing has changed.</summary>
/// <param name="Minutes">Each of them by itself, oldest first.</param>
/// <param name="Wanted">The limit that the player had asked for,</param>
/// <param name="Cap">and the one in force, which is lower if the game could not hold it.</param>
public sealed record Stretch(IReadOnlyList<FrameStats> Minutes, int? Wanted, int? Cap, Conditions Conditions);

/// <summary>A change that has been made to see if it helps, or several that nobody has judged in between.</summary>
/// <param name="Before">How it ran until then.</param>
/// <param name="What">What has changed, for the player.</param>
/// <param name="OldPlan">To take it back: how the limit and the driver were,</param>
/// <param name="OldSet">and the options of the game that have changed.</param>
public sealed record Trial(Goal Goal, Stretch Before, IReadOnlyList<string> What, GamePlan OldPlan, IReadOnlyDictionary<Option, string> OldSet)
{
    /// <summary>Minutes of play that it takes to tell, before and after.</summary>
    public const int Enough = 3;
    private const int AtMost = 10; // the last ones are the most alike

    /// <summary>Whether measuring says anything about it. Generated frames look smoother while the game itself runs a little worse.</summary>
    public static bool CanTell(Proposal proposal, Situation now) => proposal.Goal != Goal.Other && Advisor.Generates(now) == Advisor.Generates(proposal.On(now));

    /// <summary>Null if there would be no telling whether it has helped, or there was not enough play before.</summary>
    /// <param name="measured">With the plan there is now.</param>
    /// <param name="earlier">A change that nobody has judged yet. From now on they are judged together.</param>
    public static Trial? Of(Proposal proposal, Situation now, Stretch? measured, Trial? earlier = null)
    {
        if ((earlier?.Before ?? measured) is not { } before || before.Minutes.Count < Enough || !CanTell(proposal, now)) return null;
        var (atOnce, later) = Proposals.Changes(proposal, now);
        var set = proposal.Set.Keys.Where(now.Settings.ContainsKey).ToDictionary(o => o, o => now.Settings[o]);
        return new(proposal.Goal, before with { Minutes = [.. before.Minutes.TakeLast(AtMost)] }, [.. earlier?.What ?? [], .. atOnce, .. later], earlier?.OldPlan ?? now.Plan, set.With(earlier?.OldSet));
    }

    /// <returns>Null while there is not enough to tell.</returns>
    public Outcome? Judge(Stretch after)
    {
        if (after.Minutes.Count < Enough) return null;
        bool sameWish = Before.Wanted == after.Wanted;
        var numbers = $"Antes: {Say(Before)}.\nAhora: {Say(after)}.";
        if (Diagnosis.Apart(after.Conditions, Before.Conditions) is { } apart) return new(true, "No puedo compararlo", $"{apart} Eso cuenta más que el cambio.\n{numbers}");
        if (sameWish && after.Cap < Before.Cap)
            return new(false, $"Ya no aguanta {Before.Cap}", $"He bajado el límite a {after.Cap} para que vaya estable. Puede ser por el cambio o por la zona del juego.\n{numbers}");
        if (sameWish && after.Cap > Before.Cap) numbers = $"He podido subir el límite de {Before.Cap} a {after.Cap}.\n{numbers}";

        var (speed, worst, stutters) = (Change(after, s => s.AvgFps, .1), Change(after, s => s.Low1Fps, .1), Change(after, s => s.StuttersPerMinute, 1 / 3d));
        // Fewer frames, but all alike, are smoother.
        int evenness = Change(after, s => 100 * s.Low1Fps / s.AvgFps, 0, least: 10);
        bool better = speed > 0 || worst > 0 || stutters < 0 || evenness > 0;
        bool worse = stutters > 0 || worst < 0 || !better && speed < 0;
        if (Goal == Goal.Smoothness) return worse ? new(false, "No ha mejorado", numbers) : better ? new(true, "Va más fluido", numbers) : new(false, "No noto diferencia", numbers);
        // How it looks is not for us to say, only what it costs.
        return worse ? new(false, "Mira si te compensa", numbers) : new(true, "No te cuesta fluidez", numbers);
    }

    /// <summary>
    /// More (1), less (-1) or as much as before (0). A game never runs twice the same, if only because the player goes from one place to
    /// another, so what counts is a difference that is worth it and that is larger than those from one minute to the next.
    /// </summary>
    private int Change(Stretch after, Func<FrameStats, double> of, double share, double least = 2)
    {
        var (a, b) = (Before.Minutes.Select(of).ToArray(), after.Minutes.Select(of).ToArray());
        double by = b.Average() - a.Average(), chance = 2.5 * Math.Sqrt(Spread(a) + Spread(b));
        return Math.Abs(by) >= Math.Max(chance, Math.Max(least, a.Average() * share)) ? Math.Sign(by) : 0;

        static double Spread(double[] all) { double mean = all.Average(); return all.Sum(x => (x - mean) * (x - mean)) / (all.Length - 1) / all.Length; }
    }

    private static string Say(Stretch s)
    {
        double of(Func<FrameStats, double> what) => s.Minutes.Average(what);
        var stutters = $"{of(m => m.StuttersPerMinute):0}";
        return $"{of(m => m.AvgFps):0} FPS, {of(m => m.Low1Fps):0} en los peores momentos y {stutters} {(stutters == "1" ? "tirón" : "tirones")} por minuto";
    }
}

/// <param name="Good">There is no reason to go back.</param>
public sealed record Outcome(bool Good, string Title, string Text);
