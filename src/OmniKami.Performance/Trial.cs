using OmniKami.Games;

namespace OmniKami.Performance;

/// <summary>A change that has been made to see if it helps, or several that nobody has judged in between.</summary>
/// <param name="Before">How it ran until then.</param>
/// <param name="What">What has changed, for the player.</param>
/// <param name="Plan">To take it back: how the limit and the driver were,</param>
/// <param name="Set">and the options of the game that have changed.</param>
public sealed record Trial(Goal Goal, FrameStats Before, IReadOnlyList<string> What, GamePlan Plan, IReadOnlyDictionary<Option, string> Set)
{
    /// <summary>Seconds of play that it takes to tell, before and after.</summary>
    public const int Enough = 60;

    /// <summary>
    /// Null if measuring cannot tell: it is not to go better, there was not enough before, or it is about generated frames, which
    /// look smoother while the game itself runs a little worse.
    /// </summary>
    /// <param name="plan">The one there is now.</param>
    /// <param name="measured">With that plan.</param>
    /// <param name="earlier">A change that nobody has judged yet. From now on they are judged together.</param>
    public static Trial? Of(Proposal proposal, Situation now, GamePlan plan, FrameStats measured, Trial? earlier = null)
    {
        var before = earlier?.Before ?? measured;
        if (proposal.Goal == Goal.Other || before.Seconds < Enough || Advisor.Generates(now) != Advisor.Generates(proposal.On(now))) return null;
        var (atOnce, later) = Proposals.Changes(proposal, now);
        var set = proposal.Set.Keys.Where(now.Settings.ContainsKey).ToDictionary(o => o, o => now.Settings[o]);
        return new(proposal.Goal, before, [.. earlier?.What ?? [], .. atOnce, .. later], earlier?.Plan ?? plan, set.With(earlier?.Set));
    }

    /// <returns>Null while there is not enough to tell.</returns>
    public Outcome? Judge(FrameStats after)
    {
        if (after.Seconds < Enough) return null;
        // Two minutes of the same game are never equal: it takes a tenth of the speed, or a third of the stutters.
        bool more(FrameStats a, FrameStats b, Func<FrameStats, double> of, double share) => of(a) - of(b) >= Math.Max(2, of(Before) * share);
        bool faster(FrameStats a, FrameStats b) => more(a, b, s => s.AvgFps, .1);
        bool steadier(FrameStats a, FrameStats b) => more(a, b, s => s.Low1Fps, .1);
        bool rougher(FrameStats a, FrameStats b) => more(a, b, s => s.StuttersPerMinute, 1 / 3d);
        // Fewer frames, but all alike, are smoother.
        bool evener = after.Low1Fps / after.AvgFps - Before.Low1Fps / Before.AvgFps >= .1;

        bool better = faster(after, Before) || steadier(after, Before) || rougher(Before, after) || evener;
        bool worse = rougher(after, Before) || steadier(Before, after) || !better && faster(Before, after);
        var numbers = $"Antes: {Say(Before)}.\nAhora: {Say(after)}.";
        if (Goal == Goal.Smoothness) return worse ? new(false, "No ha mejorado", numbers) : better ? new(true, "Va más fluido", numbers) : new(false, "Va igual que antes", numbers);
        // How it looks is not for us to say, only what it costs.
        return worse ? new(false, "Mira si te compensa", numbers) : new(true, "No te cuesta fluidez", numbers);
    }

    private static string Say(FrameStats s) =>
        $"{s.AvgFps:0} FPS, {s.Low1Fps:0} en los peores momentos y {s.StuttersPerMinute:0} {($"{s.StuttersPerMinute:0}" == "1" ? "tirón" : "tirones")} por minuto";
}

/// <param name="Good">There is no reason to go back.</param>
public sealed record Outcome(bool Good, string Title, string Text);
