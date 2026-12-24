namespace OmniKami.Performance;

/// <summary>What stops the game from going faster.</summary>
public enum Limit { Unknown, Gpu, Cpu, Cap }

/// <param name="CapableFps">Estimated FPS without the cap, from how long the slowest part really works per frame.</param>
public sealed record FrameStats(
    int Frames, double Seconds, double AvgFps, double Low1Fps, double StuttersPerMinute,
    double GpuShare, double CpuShare, double CapableFps, double GeneratedShare, Limit Limit)
{
    public static readonly FrameStats Empty = new(0, 0, 0, 0, 0, 0, 0, 0, 0, Limit.Unknown);

    /// <param name="cap">Active FPS cap, or null. Needed to tell "limited on purpose" from "cannot go faster".</param>
    public static FrameStats From(IReadOnlyCollection<Frame> all, double? cap)
    {
        // Generated frames are not performance: judge the game by the frames it really rendered.
        var frames = all.Where(f => !f.Generated).ToArray();
        if (frames.Length < 2) return Empty;

        var times = frames.Select(f => f.FrameMs).Order().ToArray();
        double total = times.Sum(), median = Percentile(times, .5);
        double fps = 1000 * frames.Length / total;

        // A stutter is a frame you can feel: twice as long as usual, and at least 8 ms late.
        int stutters = times.Count(t => t > median * 2 && t > median + 8);
        double gpu = frames.Sum(f => Math.Min(f.GpuBusyMs, f.FrameMs)) / total;
        double cpu = frames.Sum(f => Math.Min(f.CpuBusyMs, f.FrameMs)) / total;

        // 75th percentile of the real work: a plan that holds only on average does not hold.
        var work = frames.Select(f => Math.Max(f.GpuBusyMs, f.CpuBusyMs)).Order().ToArray();
        double busy = Percentile(work, .75);

        // One very long frame weighs on the average and is not among the worst 1 %.
        return new(frames.Length, total / 1000, fps, Math.Min(fps, 1000 / Percentile(times, .99)), stutters / (total / 60000),
            gpu, cpu, busy > 0 ? 1000 / busy : 0, (double)(all.Count - frames.Length) / all.Count,
            Classify(fps, cap, gpu, cpu));
    }

    /// <summary>
    /// Joins windows of play. The usual window counts, not the average one: a few minutes in a heavy
    /// area should not describe the whole session.
    /// </summary>
    public static FrameStats Combine(IReadOnlyCollection<FrameStats> windows)
    {
        var w = windows.Where(s => s.Frames > 0).ToArray();
        if (w.Length == 0) return Empty;
        double seconds = w.Sum(s => s.Seconds), fps = w.Sum(s => s.Frames) / seconds;
        double Usual(Func<FrameStats, double> of) => Percentile([.. w.Select(of).Order()], .5);
        return new(w.Sum(s => s.Frames), seconds, fps, Math.Min(fps, Usual(s => s.Low1Fps)),
            w.Sum(s => s.StuttersPerMinute * s.Seconds) / seconds, Usual(s => s.GpuShare), Usual(s => s.CpuShare),
            Usual(s => s.CapableFps), w.Average(s => s.GeneratedShare),
            w.GroupBy(s => s.Limit).MaxBy(g => g.Count())!.Key);
    }

    /// <summary>
    /// What stops it from reaching the FPS that are wanted. Held at fewer than those, as when they are too many for it, nothing is at
    /// its most: then it is whatever works for longer.
    /// </summary>
    /// <param name="wanted">Null for as many as possible.</param>
    public Limit LimitFor(int? wanted) => Limit != Limit.Cap || Reaches(wanted) ? Limit : GpuShare >= CpuShare ? Limit.Gpu : Limit.Cpu;

    /// <summary>Held at 40, a game measures a little less.</summary>
    /// <param name="wanted">Null for as many as possible.</param>
    public bool Reaches(double? wanted) => Reaches(AvgFps, wanted ?? GamePlan.HighestTarget);
    private static bool Reaches(double fps, double wanted) => fps >= wanted * .95;

    private static Limit Classify(double fps, double? cap, double gpu, double cpu)
    {
        if (cap is { } c && Reaches(fps, c)) return Limit.Cap;
        if (gpu >= .90) return Limit.Gpu;
        if (cpu >= .85) return Limit.Cpu;
        return Limit.Unknown;
    }

    public static double Percentile(double[] sorted, double p)
    {
        double i = p * (sorted.Length - 1);
        int low = (int)i;
        return low + 1 < sorted.Length ? sorted[low] + (sorted[low + 1] - sorted[low]) * (i - low) : sorted[low];
    }
}
