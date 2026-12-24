using OmniKami.Performance;

namespace OmniKami.Performance.Tests;

public class DiagnosisTests : InFolder
{
    private static readonly Conditions Good = new(false, "Rendimiento", "32.0.1", 1, false, 6000,
        new(Afmf: new(false, 0)), [], [], "100");

    private static Session Play(int day, double capable, Conditions? c = null) => new("Nioh 3",
        new DateTimeOffset(2026, 12, day, 21, 0, 0, TimeSpan.Zero), 30, 40, 40,
        FrameStats.Empty with { Frames = 5000, AvgFps = Math.Min(40, capable), CapableFps = capable, Limit = Limit.Gpu }, c ?? Good);

    private static readonly Session[] GoodDays = [Play(1, 50), Play(2, 52), Play(3, 48)];

    [Fact]
    public void Names_what_changed_most_likely_first()
    {
        var v = Diagnosis.Explain(Play(9, 30, Good with { OnBattery = true, GpuDriver = "33" }), GoodDays);
        Assert.Contains("batería", v.Summary);
        Assert.Equal(2, v.Differences.Count);
    }

    [Fact]
    public void Suggests_a_restart_after_sleep() =>
        Assert.Contains("reiniciarla", Diagnosis.Explain(Play(9, 30, Good with { SleptSinceBoot = true }), GoodDays).Summary);

    [Fact]
    public void Blames_a_mod_put_by_hand_only_if_it_was_not_there()
    {
        var bad = Play(9, 30, Good with { ModsByHand = ["OptiScaler"] });
        Assert.Empty(Diagnosis.Explain(bad, GoodDays).Differences); // nobody looked for them on those days
        Assert.Contains("OptiScaler", Assert.Single(Diagnosis.Explain(bad, [.. GoodDays.Select(d => d with { Conditions = Good with { ModsByHand = [] } })]).Differences));
    }

    [Theory, InlineData("32.0.1", "100"), InlineData("?", "100"), InlineData("32.0.1", null)] // or nobody could read it
    public void Does_not_invent_a_cause(string driver, string? build)
    {
        var read = Good with { GpuDriver = driver, GameBuild = build };
        var v = Diagnosis.Explain(Play(9, 30, read), GoodDays);
        Assert.Empty(v.Differences);
        Assert.Contains("No veo nada distinto", v.Summary);
        Assert.Empty(Diagnosis.Explain(Play(9, 30), [.. GoodDays.Select(d => d with { Conditions = read })]).Differences); // then, or now
    }

    [Fact]
    public void A_normal_day_is_not_a_problem() =>
        Assert.StartsWith("Va como siempre", Diagnosis.Explain(Play(9, 47, Good with { OnBattery = true }), GoodDays).Summary);

    [Fact]
    public void Held_at_less_than_it_was_asked_for_it_says_what_stops_it()
    {
        var held = Play(9, 47) with { ChosenFps = 60 };
        held = held with { Stats = held.Stats with { Limit = Limit.Cap, GpuShare = .9 } };
        Assert.Equal("Va como siempre: 40 FPS. Lo que frena es la gráfica: bajar resolución o calidad sí ayuda.", Diagnosis.Explain(held, GoodDays).Summary);
        Assert.Equal("Va a 40 FPS. Lo que frena es la gráfica: bajar resolución o calidad sí ayuda. Con otra partida podré comparar.", Diagnosis.Explain(held, []).Summary);
    }

    [Theory]
    [InlineData(40, 60, .8, .5, "gráfica")] [InlineData(40, 60, .5, .8, "procesador")] [InlineData(40, null, .8, .5, "gráfica")]
    [InlineData(40, 40, .8, .5, "Llega a los FPS que has pedido")] [InlineData(57.5, 60, .8, .5, "Llega a los FPS que has pedido")]
    public void A_limit_lower_than_what_is_wanted_is_not_what_stops_it(double fps, int? wanted, double gpu, double cpu, string said) =>
        Assert.Contains(said, Diagnosis.WhatLimits(FrameStats.Empty with { Frames = 500, AvgFps = fps, GpuShare = gpu, CpuShare = cpu, Limit = Limit.Cap }, wanted));

    [Fact]
    public void Never_compares_days_with_and_without_frame_generation()
    {
        var v = Diagnosis.Explain(Play(9, 30, Good with { Driver = new(Afmf: new(true, 0)) }), GoodDays);
        Assert.Contains("Con otra partida podré comparar", v.Summary);
    }

    [Fact]
    public void The_log_survives_a_line_cut_short()
    {
        var path = Path.Combine(_root, "s", "sessions.jsonl");
        var log = new SessionLog(path);
        log.Add(GoodDays[0]);
        File.AppendAllText(path, "{\"Game\":\"Nio\n");
        log.Add(GoodDays[1]);
        Assert.Equal([50, 52], log.Read("Nioh 3").Select(s => s.Stats.CapableFps));
        Assert.Empty(log.Read("otro"));
    }
}
