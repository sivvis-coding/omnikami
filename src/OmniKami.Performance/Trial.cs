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
    public static bool CanTell(Proposal proposal, Situation now) => proposal.Goal != Goal.Other && Generating(now) == Generating(proposal.On(now));
    private static (bool, bool) Generating(Situation s) => (Advisor.Generates(s), s.Driver.Afmf is { On: true }); // there may be two at once

    /// <summary>Null if there would be no telling whether it has helped, or there was not enough play before.</summary>
    /// <param name="measured">With the plan there is now.</param>
    /// <param name="earlier">A change that nobody has judged yet. From now on they are judged together.</param>
    public static Trial? Of(Proposal proposal, Situation now, Stretch? measured, Trial? earlier = null)
    {
        if ((earlier?.Before ?? measured) is not { } before || before.Minutes.Count < Enough || !CanTell(proposal, now)) return null;
        var (atOnce, later) = Proposals.Changes(proposal, now);
        var set = proposal.Set.Keys.Where(now.Settings.ContainsKey).ToDictionary(o => o, o => now.Settings[o]);
        // With the driver as it is going to be: if it is in another way when this is judged, that is not because of the change.
        var conditions = before.Conditions with { Driver = (proposal.Plan.Driver ?? new()).Or(before.Conditions.Driver) };
        return new(proposal.Goal, before with { Minutes = [.. before.Minutes.TakeLast(AtMost)], Conditions = conditions }, [.. earlier?.What ?? [], .. atOnce, .. later], earlier?.OldPlan ?? now.Plan, set.With(earlier?.OldSet));
    }

    /// <returns>Null while there is not enough to tell.</returns>
    public Outcome? Judge(Stretch after)
    {
        if (after.Minutes.Count < Enough) return null;
        bool sameWish = Before.Wanted == after.Wanted;
        var numbers = $"Antes: {Say(Before)}.\nAhora: {Say(after)}.";
        if ((Diagnosis.Apart(after.Conditions, Before.Conditions) ?? (after.Conditions.Driver.Scales != Before.Conditions.Driver.Scales ? "Ha cambiado el escalador del driver (RSR)." : null)) is { } apart)
            return new(true, "No puedo compararlo", $"{apart} Eso cuenta más que el cambio.\n{numbers}", Sure: false);
        if (sameWish && after.Cap < Before.Cap)
            return new(false, $"Ya no aguanta {Before.Cap}", $"He bajado el límite a {after.Cap} para que vaya estable. Puede ser por el cambio o por la zona del juego.\n{numbers}");
        if (sameWish && after.Cap > Before.Cap) numbers = $"He podido subir el límite de {Before.Cap} a {after.Cap}.\n{numbers}";

        bool smoother = Goal == Goal.Smoothness; // how it looks is not for us to say, only what it costs
        var ((better, worse), perhaps) = (Compare(after, sure: true), Compare(after, sure: false));
        if (worse) return new(false, smoother ? "No ha mejorado" : "Mira si te compensa", numbers);
        if (better && smoother && !perhaps.Worse) return new(true, "Va más fluido", numbers); // faster, but perhaps with more stutters, is not
        bool good = better || !perhaps.Worse;
        if (perhaps.Worse || perhaps.Better && smoother)
            return new(good, $"Puede que vaya {(good ? "mejor" : "peor")}",
                $"{(better ? "Unas cosas van mejor y otras quizá peor. " : "")}De un minuto a otro cambia tanto que puede ser casualidad.{(after.Minutes.Count < AtMost ? " Juega un rato más y vuelve a abrirme." : "")}\n{numbers}", Sure: false);
        return smoother ? new(false, "No noto diferencia", numbers) : new(true, "No te cuesta fluidez", numbers);
    }

    /// <param name="sure">Only what cannot be chance.</param>
    private (bool Better, bool Worse) Compare(Stretch after, bool sure)
    {
        var (speed, worst, stutters) = (Change(s => s.AvgFps, .1), Change(s => s.Low1Fps, .1), Change(s => s.StuttersPerMinute, 1 / 3d));
        // Fewer frames, but all alike, are smoother.
        bool better = speed > 0 || worst > 0 || stutters < 0 || Change(s => 100 * s.Low1Fps / s.AvgFps, 0, least: 10) > 0;
        return (better, stutters > 0 || worst < 0 || !better && speed < 0);

        // More (1), less (-1) or as much as before (0). A game never runs twice the same, if only because the player goes from one place to
        // another, so what counts is a difference that is worth it and, to be sure, larger than those from one minute to the next.
        int Change(Func<FrameStats, double> of, double share, double least = 2)
        {
            var (a, b) = (Before.Minutes.Select(of).ToArray(), after.Minutes.Select(of).ToArray());
            // In a few minutes there is no telling how much one differs from the next, so more is asked for.
            double by = b.Average() - a.Average(), chance = (2.5 + 6d / (a.Length + b.Length - 2)) * Math.Sqrt(Spread(a) + Spread(b));
            return Math.Abs(by) >= Math.Max(sure ? chance : 0, Math.Max(least, a.Average() * share)) ? Math.Sign(by) : 0;
        }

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
/// <param name="Sure">False if later it could be told better: it may be chance, or it runs now on another machine.</param>
public sealed record Outcome(bool Good, string Title, string Text, bool Sure = true);
