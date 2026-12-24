using SoraKami.Games;

namespace SoraKami.Performance.Tests;

public class TrialTests
{
    private static readonly Conditions Usual = new(false, "Mejor rendimiento", "26.1", 0, false, 0, new(), [], ["Mod", "Otro"], "100", []);
    /// <summary>A minute like any other, or with as much difference between them as <paramref name="uneven"/> says.</summary>
    private static Stretch Ran(double fps, double worst, double stutters, int minutes = 4, double uneven = 0) => new([.. Enumerable.Range(0, minutes).Select(i =>
    {
        double by = 1 + (i % 2 == 0 ? uneven : -uneven);
        return FrameStats.Empty with { Frames = (int)(fps * 60), Seconds = 60, AvgFps = fps * by, Low1Fps = worst * by, StuttersPerMinute = stutters * by };
    })], 60, 60, Usual);
    private static readonly Stretch Before = Ran(48, 30, 9);

    [Theory]
    [InlineData(40, 38, 0, "Va más fluido")]      // fewer frames, but all alike
    [InlineData(40, 31, 9, "Va más fluido")]
    [InlineData(48, 30, 5, "Va más fluido")]
    [InlineData(55, 31, 9, "Va más fluido")]
    [InlineData(70, 36, 9, "Va más fluido")]      // less even, but better at every moment
    [InlineData(48, 34, 9, "Va más fluido")]      // only where it was worst
    [InlineData(50, 31, 8, "No noto diferencia")]
    [InlineData(46, 29, 11, "No noto diferencia")]
    [InlineData(52, 32.5, 9, "No noto diferencia")] // less than a tenth of it
    [InlineData(48, 27.5, 9, "No noto diferencia")]
    [InlineData(43, 27.5, 9, "No ha mejorado")]
    [InlineData(48, 26, 9, "No ha mejorado")]
    [InlineData(60, 32, 14, "No ha mejorado")]    // faster, and rougher
    public void Tells_whether_it_runs_better(double fps, double worst, double stutters, string title)
    {
        var said = Trying(Goal.Smoothness).Judge(Ran(fps, worst, stutters))!;
        Assert.Equal((title, title == "Va más fluido"), (said.Title, said.Good));
    }

    [Theory]
    [InlineData(60, "Va más fluido", "Puede que vaya mejor")] // it goes from 38 to 58 in any case, depending on where the player is
    [InlineData(100, "Va más fluido", "Va más fluido")]
    [InlineData(38, "No ha mejorado", "Puede que vaya peor")]
    [InlineData(20, "No ha mejorado", "No ha mejorado")]
    [InlineData(50, "No noto diferencia", "No noto diferencia")]
    public void To_be_sure_a_difference_has_to_be_larger_than_those_between_one_minute_and_the_next(double fps, string even, string uneven)
    {
        Assert.Equal(even, Trying(Goal.Smoothness).Judge(Ran(fps, fps * .625, 9))!.Title);
        Assert.Equal(uneven, Trying(Goal.Smoothness, Ran(48, 30, 9, uneven: .2)).Judge(Ran(fps, fps * .625, 9, uneven: .2))!.Title);
    }

    [Theory]
    [InlineData(Trial.Enough)] [InlineData(10)]
    public void When_nothing_has_changed_it_hardly_ever_tells_a_difference(int minutes)
    {
        var r = new Random(1);
        double chance() => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
        // Where the player is makes it faster or slower, and the worst moments change by themselves too.
        FrameStats at(double place) => FrameStats.Empty with { AvgFps = 48 * (1 + place), Low1Fps = 33 * (1 + place + .08 * chance()), StuttersPerMinute = 4 };
        Stretch any() => Before with { Minutes = [.. Enumerable.Range(0, minutes).Select(_ => at(.06 * chance()))] };
        Assert.InRange(Enumerable.Range(0, 2000).Count(_ => Trying(Goal.Smoothness, any()).Judge(any()) is { Sure: true, Title: not "No noto diferencia" }), 0, 100); // 5 %
    }

    [Theory]
    [InlineData(Goal.Smoothness, 4, 5, true, "Puede que vaya mejor", " Juega un rato más y vuelve a abrirme.")]
    [InlineData(Goal.Smoothness, 4, 14, false, "Puede que vaya peor", " Juega un rato más y vuelve a abrirme.")]
    [InlineData(Goal.Smoothness, 10, 14, false, "Puede que vaya peor", "")] // that has already been enough
    [InlineData(Goal.Image, 4, 14, false, "Puede que vaya peor", " Juega un rato más y vuelve a abrirme.")]
    public void Says_so_when_it_may_be_chance(Goal goal, int minutes, double stutters, bool good, string title, string more)
    {
        var said = Trying(goal, Ran(48, 30, 9, uneven: .5)).Judge(Ran(48, 30, stutters, minutes, uneven: .5))!;
        Assert.Equal((good, false, title), (said.Good, said.Sure, said.Title));
        Assert.StartsWith($"De un minuto a otro cambia tanto que puede ser casualidad.{more}\nAntes: 48 FPS", said.Text);
    }

    [Theory, InlineData(Goal.Smoothness), InlineData(Goal.Image)]
    public void Faster_but_perhaps_rougher_is_not_for_sure_more_fluid(Goal goal)
    {
        var after = Ran(60, 38, 0) with { Minutes = [.. new[] { 5, 12, 25, 14 }.Select(n => FrameStats.Empty with { AvgFps = 60, Low1Fps = 38, StuttersPerMinute = n })] };
        var said = Trying(goal).Judge(after)!;
        Assert.Equal((true, false, "Puede que vaya mejor"), (said.Good, said.Sure, said.Title)); // nor a reason to go back
        Assert.StartsWith("Unas cosas van mejor y otras quizá peor. De un minuto a otro cambia tanto", said.Text);
    }

    [Fact]
    public void Of_a_better_image_it_only_tells_the_cost()
    {
        var trial = Trying(Goal.Image);
        Assert.Equal((true, "No te cuesta fluidez"), Told(Ran(47, 30, 9)));
        Assert.Equal((true, "No te cuesta fluidez"), Told(Ran(60, 40, 9)));
        Assert.Equal((true, "No te cuesta fluidez"), Told(Ran(60, 40, 9, uneven: .5)));
        Assert.Equal((false, "Mira si te compensa"), Told(Ran(40, 24, 9)));
        (bool, string) Told(Stretch after) => trial.Judge(after) is { } o ? (o.Good, o.Title) : default;
    }

    [Fact]
    public void Gives_the_numbers_so_that_the_player_can_judge() =>
        Assert.Equal("Antes: 48 FPS, 30 en los peores momentos y 9 tirones por minuto.\nAhora: 40 FPS, 38 en los peores momentos y 1 tirón por minuto.",
            Trying(Goal.Smoothness).Judge(Ran(40, 38, 1.2))!.Text);

    [Theory]
    [InlineData(Goal.Smoothness)] [InlineData(Goal.Image)]
    public void A_limit_that_had_to_come_down_says_more_than_the_numbers(Goal goal)
    {
        var said = Trying(goal, Ran(60, 45, 9)).Judge(Ran(40, 39, 0) with { Cap = 40 })!; // all alike, but fewer
        Assert.Equal((false, "Ya no aguanta 60"), (said.Good, said.Title));
        Assert.StartsWith("He bajado el límite a 40", said.Text);
        Assert.Contains("Ahora: 40 FPS", said.Text);
    }

    [Fact]
    public void A_limit_that_could_go_up_is_told_with_the_numbers()
    {
        var said = Trying(Goal.Smoothness, Ran(40, 38, 2) with { Cap = 40 }).Judge(Ran(60, 50, 2))!;
        Assert.Equal((true, "Va más fluido"), (said.Good, said.Title));
        Assert.StartsWith("He podido subir el límite de 40 a 60.\nAntes: 40 FPS", said.Text);
    }

    [Fact]
    public void A_limit_that_was_part_of_the_change_is_judged_as_any_other() =>
        Assert.Equal("Va más fluido", Trying(Goal.Smoothness).Judge(Ran(40, 38, 0) with { Wanted = 40, Cap = 40 })!.Title);

    public static TheoryData<string, Conditions> Others => new()
    {
        { "Ahora juegas con batería y antes con el cargador.", Usual with { OnBattery = true } },
        { "El modo de energía es «Equilibrado» y era «Mejor rendimiento».", Usual with { PowerMode = "Equilibrado" } },
        { "Ha cambiado la generación de fotogramas.", Usual with { Helpers = [Helper.LosslessScaling] } },
        { "Han cambiado los mods del juego.", Usual with { GameMods = [] } },
        { "Han cambiado los mods del juego.", Usual with { ModsByHand = ["a.dll"] } },
        { "Ha cambiado el driver de la gráfica.", Usual with { GpuDriver = "26.2" } },
        { "El juego se ha actualizado.", Usual with { GameBuild = "101" } },
        { "Ha cambiado el escalador del driver (RSR).", Usual with { Driver = new(Rsr: new(true, 80)) } },
    };

    [Theory, MemberData(nameof(Others))]
    public void What_else_has_changed_counts_more_than_the_change(string why, Conditions now)
    {
        var said = Trying(Goal.Smoothness).Judge(Ran(20, 10, 30) with { Conditions = now })!;
        Assert.Equal((true, "No puedo compararlo", false), (said.Good, said.Title, said.Sure)); // nothing to take back because of this, and later it may be told
        Assert.StartsWith($"{why} Eso cuenta más que el cambio.\nAntes: 48 FPS", said.Text);
    }

    [Fact]
    public void What_makes_little_difference_or_none_does_not_get_in_the_way() => Assert.Equal("No ha mejorado",
        Trying(Goal.Smoothness).Judge(Ran(20, 10, 30) with { Conditions = Usual with { SleptSinceBoot = true, FreeMemoryMb = 900, GameMods = ["Otro", "Mod"], ModsByHand = null } })!.Title);

    [Theory, InlineData("?", "100"), InlineData("26.1", null)]
    public void What_nobody_could_read_has_not_changed(string driver, string? build) => Assert.Equal("No ha mejorado",
        Trying(Goal.Smoothness).Judge(Ran(20, 10, 30) with { Conditions = Usual with { GpuDriver = driver, GameBuild = build } })!.Title);

    [Fact]
    public void Plugged_in_again_is_also_another_machine() =>
        Assert.StartsWith("Ahora juegas con el cargador y antes con batería.",
            Trying(Goal.Smoothness, Before with { Conditions = Usual with { OnBattery = true } }).Judge(Ran(60, 50, 0))!.Text);

    [Fact]
    public void A_moment_of_play_says_nothing()
    {
        Assert.Null(Trying(Goal.Smoothness).Judge(Ran(60, 55, 0, Trial.Enough - 1)));
        Assert.NotNull(Trying(Goal.Smoothness).Judge(Ran(60, 55, 0, Trial.Enough)));
        Assert.Null(Trial.Of(Change(new(40)), Now, Ran(48, 30, 9, Trial.Enough - 1)));
        Assert.Null(Trial.Of(Change(new(40)), Now, null));
    }

    [Fact]
    public void Of_a_long_time_only_the_end_is_like_what_comes_after()
    {
        var hour = Ran(48, 30, 9) with { Minutes = [.. Enumerable.Range(1, 60).Select(i => FrameStats.Empty with { AvgFps = i })] };
        Assert.Equal(Enumerable.Range(51, 10).Select(i => (double)i), Trial.Of(Change(new(40)), Now, hour)!.Before.Minutes.Select(m => m.AvgFps));
    }

    [Fact]
    public void Generated_frames_cannot_be_judged_by_the_real_ones()
    {
        Assert.Null(Trial.Of(Change(new(60, Driver: new(Afmf: new(true, 0)))), Now, Before));
        Assert.Null(Trial.Of(Change(new(60, Driver: new(Afmf: new(false, 0)))), Now with { Driver = new(Afmf: new(true, 0)) }, Before));
        var both = Now with { Driver = new(Afmf: new(true, 0)), Helpers = [Helper.LosslessScaling] };
        Assert.False(Trial.CanTell(Change(new(60, Driver: new(Afmf: new(false, 0)))), both)); // nor with one of two
    }

    [Fact]
    public void What_was_not_to_go_better_is_not_judged() => Assert.Null(Trial.Of(Change(new(40)) with { Goal = Goal.Other }, Now, Before));

    [Fact]
    public void Knows_what_has_changed_and_how_it_was()
    {
        var one = Trial.Of(Change(new(40), (Option.MotionBlur, "0")), Now, Before)!;
        Assert.Equal((Goal.Smoothness, Now.Plan), (one.Goal, one.OldPlan));
        Assert.Equal(Before.Minutes, one.Before.Minutes);
        Assert.Equal(["Límite de FPS: 60 → 40", "Desenfoque de movimiento: sí → no"], one.What);
        Assert.Equal("1", Assert.Single(one.OldSet).Value);

        // Another one before anybody has judged it: they go back together, to how it was at the beginning.
        var later = Now.At(40) with { Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.MotionBlur] = "0" }) };
        var both = Trial.Of(Change(new(30), (Option.MotionBlur, "1"), (Option.RenderScaleMin, "50")), later, Ran(40, 38, 0), one)!;
        Assert.Equal(Now.Plan, both.OldPlan);
        Assert.Equal(Before.Minutes, both.Before.Minutes);
        Assert.Equal(4 + 1, both.What.Count);
        Assert.Equal([(Option.MotionBlur, "1"), (Option.RenderScaleMin, "25")], both.OldSet.OrderBy(o => o.Value).Select(o => (o.Key, o.Value)));
    }

    private static readonly GameProfile Game = GameProfile.Generic("G", "g.exe", null) with
    {
        Settings = new("%LOCALAPPDATA%/g.ini", SettingsFormat.Ini, new Dictionary<Option, OptionMap>
        {
            [Option.MotionBlur] = new("b", ["0", "1"], On: "1", Off: "0"), [Option.RenderScaleMin] = new("s", Min: 25, Max: 100),
        }),
    };
    private static readonly Situation Now = new(Game, FrameStats.Empty, new(Afmf: new(false, 0)), new Dictionary<Option, string> { [Option.MotionBlur] = "1", [Option.RenderScaleMin] = "25" }, new(60), [], []);
    private static Proposal Change(GamePlan plan, params (Option Option, string Value)[] set) => new(Goal.Smoothness, plan, set.ToDictionary(s => s.Option, s => s.Value));
    private static Trial Trying(Goal goal, Stretch? before = null) => new(goal, before ?? Before, [], new(60), new Dictionary<Option, string>());
}
