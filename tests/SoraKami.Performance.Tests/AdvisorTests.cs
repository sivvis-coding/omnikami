using SoraKami.Games;

namespace SoraKami.Performance.Tests;

public class AdvisorTests
{
    private static readonly DriverState Off = new(new(false, 60), new(false, 80), new(false, 50), new(false, 0));
    private static readonly GameProfile Plain = GameProfile.Generic("Any", "Any.exe", 1);
    private static readonly GameProfile Rich = new()
    {
        Id = "rich", Name = "Rich", Exe = "Rich.exe",
        Settings = new("%GAME%/a.xml", SettingsFormat.Xml, new Dictionary<Option, OptionMap>
        {
            [Option.FrameCap] = new("C", ["30", "60", "120"]), [Option.DynamicFps] = new("D", ["OFF", "ON"], On: "ON", Off: "OFF"),
            [Option.Upscaler] = new("U", ["OFF", "FSR"], Off: "OFF"), [Option.FrameGeneration] = new("G", ["OFF", "DLSS", "FSR"], On: "FSR", Off: "OFF"),
            [Option.Sharpness] = new("S", ["0.0", "0.5"]), [Option.RenderScale] = new("R", Min: 25, Max: 100),
        }),
        Recipes = new Dictionary<Symptom, IReadOnlyList<RecipeStep>>
        {
            [Symptom.Stutter] = [
                new("Baja la resolución", "x", new Dictionary<Option, string> { [Option.RenderScale] = "50" }),
                new("Mod", "x", Mod: "smooth"),
                new("Solo CPU", "x", When: new(LimitedBy.Cpu)), new("Solo GPU", "x", When: new(LimitedBy.Gpu))],
        },
        Mods = [new("smooth", "Smooth", "x", "https://example.com", ["a.dll"], Needs: new Dictionary<Option, string> { [Option.FrameGeneration] = "OFF" })],
    };
    private static readonly Dictionary<Option, string> Usual = new()
    {
        [Option.FrameCap] = "60", [Option.DynamicFps] = "OFF", [Option.Upscaler] = "FSR", [Option.FrameGeneration] = "OFF", [Option.Sharpness] = "0.5", [Option.RenderScale] = "80",
    };

    private static FrameStats Stats(double fps, Limit limit) => FrameStats.Empty with { Frames = 500, AvgFps = fps, CapableFps = fps, Limit = limit };
    private static Situation At(double fps, Limit limit, GameProfile? game = null, DriverState? driver = null, Dictionary<Option, string>? settings = null, int? target = 60, string[]? helpers = null, string[]? mods = null) =>
        new(game ?? Rich, Stats(fps, limit), driver ?? Off, settings ?? (game == Plain ? [] : Usual), new(target), helpers ?? [], mods ?? []);
    [Fact]
    public void The_driver_does_not_repeat_what_the_game_always_does()
    {
        var game = GameProfile.Generic("G", "g.exe", null) with { AlwaysHas = [Option.Upscaler, Option.Sharpness] };
        var off = new DriverState(new(false, 60), new(false, 80), new(false, 50), new(false, 0));
        Assert.DoesNotContain(Titles(At(40, Limit.Gpu, game, off), Symptom.Blurry), t => t.Contains("RSR") || t.Contains("RIS"));
        Assert.Contains("Activa RIS al 50 %", Titles(At(40, Limit.Gpu, game with { AlwaysHas = [] }, off), Symptom.Blurry));
        var on = off with { Rsr = new(true, 80), Ris = new(true, 50) };
        Assert.Equal(["Apaga RSR", "Apaga RIS"], Titles(At(40, Limit.Gpu, game, on)).Take(2));
    }

    private static string[] Titles(Situation s, Symptom? symptom = null) => [.. Advisor.Advise(s, symptom).Select(a => a.Title)];

    [Fact]
    public void Two_frame_generators_are_the_first_thing_to_fix()
    {
        Assert.Equal("Apaga AFMF", Titles(At(50, Limit.Gpu, driver: Off with { Afmf = new(true, 0) }, settings: new(Usual) { [Option.FrameGeneration] = "FSR" }))[0]);
        Assert.Equal("Apaga AFMF", Titles(At(50, Limit.Gpu, Plain, Off with { Afmf = new(true, 0) }, helpers: [Helper.LosslessScaling]))[0]);
        Assert.DoesNotContain("Prueba AFMF", Titles(At(50, Limit.Gpu, Plain, helpers: [Helper.LosslessScaling])));
        var numbers = Rich with { Settings = Rich.Settings! with { Options = new Dictionary<Option, OptionMap>(Rich.Settings.Options) { [Option.FrameGeneration] = new("G", Min: 0, Max: 1, Off: "0") } } };
        Assert.DoesNotContain("Apaga AFMF", Titles(At(50, Limit.Gpu, numbers, Off with { Afmf = new(true, 0) }, new(Usual) { [Option.FrameGeneration] = "0.000000" }))); // off, as the game writes it
    }

    [Fact]
    public void Scaling_and_sharpening_twice_are_noticed() =>
        Assert.Equal(["Apaga RSR", "Apaga RIS"], Titles(At(50, Limit.Gpu, driver: Off with { Rsr = new(true, 80), Ris = new(true, 50) }))[..2]);

    [Fact]
    public void A_processor_limit_never_lowers_the_resolution()
    {
        Assert.DoesNotContain("Baja la resolución", Titles(At(35, Limit.Cpu), Symptom.Stutter));
        Assert.Contains("Baja la resolución", Titles(At(35, Limit.Gpu), Symptom.Stutter));
        Assert.DoesNotContain(Titles(At(35, Limit.Cpu, Plain)), t => t.Contains("RSR"));
    }

    [Fact]
    public void Steps_appear_only_when_they_apply()
    {
        Assert.Contains("Solo CPU", Titles(At(35, Limit.Cpu), Symptom.Stutter));
        Assert.DoesNotContain("Solo GPU", Titles(At(35, Limit.Cpu), Symptom.Stutter));
        Assert.DoesNotContain("Mod", Titles(At(35, Limit.Cpu, mods: ["smooth"]), Symptom.Stutter));
    }

    [Theory]
    [InlineData(37, "Pocos")] [InlineData(39.6, "Bastantes")] [InlineData(41, "Bastantes")] [InlineData(0, null)]
    public void Steps_for_some_FPS_wait_until_they_are_measured(double fps, string? its)
    {
        var game = Rich with { Recipes = new Dictionary<Symptom, IReadOnlyList<RecipeStep>> { [Symptom.Stutter] = [new("Pocos", "x", When: new(RealFpsBelow: 40)), new("Bastantes", "x", When: new(RealFpsAtLeast: 40))] } };
        var s = At(fps, Limit.Gpu, game);
        if (fps == 0) s = s with { Stats = FrameStats.Empty };
        Assert.Equal(its is null ? [] : [its], Titles(s, Symptom.Stutter).Where(t => t is "Pocos" or "Bastantes"));
    }

    [Theory]
    [InlineData(50, 60, true)] [InlineData(59, 60, false)] [InlineData(70, null, true)]
    public void Less_resolution_is_for_whoever_does_not_get_what_they_want(double fps, int? wanted, bool offered) =>
        Assert.Equal(offered, Titles(At(fps, Limit.Gpu, Plain, target: wanted)).Any(t => t.Contains("RSR")));

    [Theory]
    [InlineData(37, 60, false)]
    [InlineData(39.6, 60, true)] // held at 40, that is what it measures
    [InlineData(41, 60, true)]
    [InlineData(41, 40, false)] // already has what was asked for
    public void Generated_frames_need_enough_real_ones(double fps, int target, bool offered)
    {
        Assert.Equal(offered, Titles(At(fps, Limit.Gpu, Plain, target: target)).Contains("Prueba AFMF"));
        Assert.Equal(offered, Titles(At(fps, Limit.Gpu, target: target)).Contains("Prueba la generación de fotogramas del juego"));
    }

    [Fact]
    public void A_mod_that_forbids_generated_frames_wins()
    {
        Assert.DoesNotContain(Titles(At(50, Limit.Gpu, mods: ["smooth"])), t => t.Contains("Prueba"));
        var fix = Advisor.Advise(At(50, Limit.Gpu, mods: ["smooth"], settings: new(Usual) { [Option.FrameGeneration] = "FSR" }), null)[0];
        Assert.Equal("OFF", fix.Set![Option.FrameGeneration]);
    }

    [Theory, InlineData("80", true), InlineData("50", false), InlineData("50.000000", false)]
    public void What_is_already_so_is_not_advised_however_the_game_writes_it(string now, bool advised)
    {
        var game = Rich with { Mods = [Rich.Mods[0] with { Needs = new Dictionary<Option, string> { [Option.RenderScale] = "50" } }] };
        Situation with(params string[] mods) => At(50, Limit.Gpu, game, settings: new(Usual) { [Option.RenderScale] = now }, mods: mods);
        Assert.Equal(advised, Titles(with(), Symptom.Stutter).Contains("Baja la resolución"));
        Assert.Equal(advised, Titles(with("smooth")).Contains("Ajusta el juego para Smooth"));
    }

    [Fact]
    public void What_the_game_is_going_to_do_by_itself_the_driver_stops_doing()
    {
        var recipe = new Dictionary<Symptom, IReadOnlyList<RecipeStep>> { [Symptom.Blurry] = [new("Pon FSR", "Escala mejor.", new Dictionary<Option, string> { [Option.Upscaler] = "FSR" })] };
        var s = At(50, Limit.Gpu, Rich with { Recipes = recipe }, Off with { Rsr = new(true, 80), Ris = new(true, 50) }, new(Usual) { [Option.Upscaler] = "OFF" });
        var advice = Advisor.Advise(s, Symptom.Blurry).Single(a => a.Title == "Pon FSR");
        Assert.Equal(new DriverState(Rsr: new(false, 80), Ris: new(false, 50)), advice.Driver);
        Assert.Contains("Escala mejor. Y apaga RSR: el juego ya escala la imagen", advice.Why);
        Assert.Null(Advisor.Advise(s with { Driver = Off }, Symptom.Blurry).Single(a => a.Title == "Pon FSR").Driver);
        // What it was doing already is told once, and by itself.
        recipe[Symptom.Blurry] = [new("Más resolución", "Se ve mejor.", new Dictionary<Option, string> { [Option.RenderScale] = "100" })];
        var twice = Advisor.Advise(s with { Settings = Usual }, Symptom.Blurry);
        Assert.Equal(["Apaga RSR", "Apaga RIS"], twice.Take(2).Select(a => a.Title));
        Assert.Equal(("Se ve mejor.", null), (twice.Single(a => a.Title == "Más resolución").Why, twice.Single(a => a.Title == "Más resolución").Driver));

        // The same if it is a mod that needs it.
        var opti = Rich with { Mods = [new("opti", "Opti", "x", "https://example.com", ["b.dll"], Needs: new Dictionary<Option, string> { [Option.Upscaler] = "FSR" })] };
        var fix = Advisor.Advise(s with { Game = opti, Mods = ["opti"] }, null)[0];
        Assert.Equal(("FSR", false), (fix.Set![Option.Upscaler], fix.Driver!.Rsr!.Value.On));
    }

    [Fact]
    public void A_recipe_does_not_break_the_rules_either()
    {
        Situation with(string value, Option option, double fps = 50, string[]? helpers = null, params (Option Option, string Value)[] more) => At(fps, Limit.Gpu, helpers: helpers, game: Rich with
        {
            Recipes = new Dictionary<Symptom, IReadOnlyList<RecipeStep>> { [Symptom.Stutter] = [new("Receta", "x", more.Append((option, value)).ToDictionary())] },
        });
        Assert.Contains("Receta", Titles(with("FSR", Option.FrameGeneration), Symptom.Stutter));
        Assert.DoesNotContain("Receta", Titles(with("FSR", Option.FrameGeneration, fps: 30), Symptom.Stutter));
        Assert.DoesNotContain("Receta", Titles(with("FSR", Option.FrameGeneration, helpers: [Helper.LosslessScaling]), Symptom.Stutter));

        // Of a step with several things, what a mod needs in another way is left out, and so is what the driver does already.
        var several = with("50", Option.RenderScale, more: [(Option.FrameGeneration, "FSR"), (Option.Sharpness, "0.5")]);
        several = several with { Settings = several.Settings.With(new Dictionary<Option, string> { [Option.Sharpness] = "0.0" }) };
        Assert.Equal(3, Advisor.Advise(several, Symptom.Stutter).Single(a => a.Title == "Receta").Set!.Count);
        var left = Advisor.Advise(several with { Mods = ["smooth"], Driver = Off with { Ris = new(true, 50) } }, Symptom.Stutter).Single(a => a.Title == "Receta");
        Assert.Equal([Option.RenderScale], left.Set!.Keys);
        Assert.Null(left.Driver);
    }

    [Theory]
    [InlineData(40, "60", true)]    // between steps: the driver limits, the game must cope
    [InlineData(60, "60", false)]
    [InlineData(null, "120", false)]
    public void Prepares_the_game_for_the_chosen_rate(int? target, string cap, bool dynamic)
    {
        var set = Advisor.Advise(At(50, Limit.Gpu, settings: new(Usual) { [Option.FrameCap] = "30" }, target: target), null)
            .First(a => a.Set?.ContainsKey(Option.FrameCap) == true).Set!;
        Assert.Equal(cap, set[Option.FrameCap]);
        Assert.Equal(dynamic, set.ContainsKey(Option.DynamicFps));
    }

    [Theory]
    [InlineData(40, "Limit_45")]
    [InlineData(60, "Limit_60")]
    [InlineData(null, "Limit_Off")]
    public void Understands_the_limit_however_the_game_writes_it(int? target, string cap)
    {
        var map = new Dictionary<Option, OptionMap> { [Option.FrameCap] = new("C", ["Limit_30", "Limit_45", "Limit_60", "Limit_Off"]) };
        var game = GameProfile.Generic("G", "g.exe", null) with { Settings = new("%GAME%/a.ini", SettingsFormat.Ini, map) };
        var advice = Advisor.Advise(At(50, Limit.Gpu, game, settings: new() { [Option.FrameCap] = "Limit_30" }, target: target), null);
        Assert.Equal(cap, advice.First(a => a.Set?.ContainsKey(Option.FrameCap) == true).Set![Option.FrameCap]);
    }

    [Fact]
    public void The_frame_generation_of_the_game_comes_before_the_one_of_the_driver()
    {
        var map = new Dictionary<Option, OptionMap> { [Option.FrameGeneration] = new("G", ["No", "Yes"], On: "Yes", Off: "No") };
        var game = GameProfile.Generic("G", "g.exe", null) with { Settings = new("%GAME%/a.ini", SettingsFormat.Ini, map) };
        var advice = Advisor.Advise(At(50, Limit.Gpu, game, settings: new() { [Option.FrameGeneration] = "No" }), null);
        Assert.Contains(advice, a => a.Set?.GetValueOrDefault(Option.FrameGeneration) == "Yes");
        Assert.DoesNotContain(advice, a => a.Title == "Prueba AFMF");
    }

    [Fact]
    public void Without_a_game_folder_only_the_driver_is_touched() =>
        Assert.All(Advisor.Advise(At(45, Limit.Gpu, Plain), Symptom.Blurry), a => Assert.True(a.Set is null && a.ModId is null));

    [Theory]
    [InlineData(.7, .4, "Solo GPU", "Solo CPU")] [InlineData(.4, .7, "Solo CPU", "Solo GPU")]
    public void Held_at_fewer_FPS_than_wanted_what_works_the_most_is_what_stops_it(double gpu, double cpu, string its, string other)
    {
        var held = At(39.7, Limit.Cap) with { Stats = Stats(39.7, Limit.Cap) with { GpuShare = gpu, CpuShare = cpu } };
        Assert.Contains(its, Titles(held, Symptom.Stutter));
        Assert.DoesNotContain(other, Titles(held, Symptom.Stutter));
        Assert.DoesNotContain(Titles(held.At(40), Symptom.Stutter), t => t.StartsWith("Solo")); // it has what was asked for
    }

    [Fact]
    public void Nothing_measured_yet_means_no_guesses_about_speed() =>
        Assert.Empty(Advisor.Advise(new(Plain, FrameStats.Empty, Off, new Dictionary<Option, string>(), new(60), [], []), null));

    private static IReadOnlyList<GameProfile> Games()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "SoraKami.slnx"))) root = root.Parent;
        return GameCatalog.Load(GameFolder.InDirectory(Path.Combine(root.FullName, "games"))).Games;
    }

    /// <summary>Whatever game folders say, these must hold in every situation.</summary>
    [Fact]
    public void No_game_folder_can_break_the_basic_rules()
    {
        var games = Games().Append(Rich).Append(Plain);

        foreach (var game in games)
        foreach (var fps in new[] { 25.0, 37, 45, 70 })
        foreach (var limit in Enum.GetValues<Limit>())
        foreach (var symptom in new Symptom?[] { null, Symptom.Blurry, Symptom.Stutter })
        foreach (var target in new int?[] { 30, 40, 60, null })
        foreach (var afmf in new[] { false, true })
        foreach (var mods in game.Mods.Select(m => new[] { m.Id }).Append([]))
        {
            var advice = Advisor.Advise(new(game, Stats(fps, limit), Off with { Afmf = new(afmf, 0) }, new Dictionary<Option, string>(), new(target), [], mods), symptom);
            var generators = advice.Where(a => a.Driver?.Afmf is { On: true } || a.Set?.TryGetValue(Option.FrameGeneration, out var v) == true && v != game.Settings!.Options[Option.FrameGeneration].Off).ToArray();
            Assert.True(generators.Length <= (fps < 38 || afmf ? 0 : 1), $"{game.Name}: frame generation at {fps}");
            Assert.True(limit != Limit.Cpu || advice.All(a => a.Driver?.Rsr is not { On: true }), $"{game.Name}: scaling when the CPU is the limit");
            Assert.True(advice.Count(a => a.Driver?.Rsr is { On: true } || a.Set?.ContainsKey(Option.Upscaler) == true) <= 1, $"{game.Name}: two upscalers");
            Assert.All(advice.Where(a => a.Set is not null), a => Assert.All(a.Set!, c => Assert.True(game.Settings!.Options[c.Key].Allows(c.Value))));
        }
    }

    private static readonly GameProfile Screened = GameProfile.Generic("Screened", "S.exe", 3) with
    {
        Settings = new("%GAME%/a.ini", SettingsFormat.Ini, new Dictionary<Option, OptionMap> { [Option.DisplayMode] = new("V/Mode", ["0", "1", "2"], On: "1", Off: "0"), [Option.Shadows] = new("V/Shadows", ["LOW", "HIGH"]), [Option.FrameCap] = new("V/Cap", ["60", "120"]) }),
    };
    private static Situation On(string? mode, GameProfile? game = null) =>
        At(60, Limit.Cap, game ?? Screened, settings: mode is null ? [] : new() { [Option.DisplayMode] = mode, [Option.Shadows] = "HIGH", [Option.FrameCap] = "60" });

    [Fact]
    public void The_panel_needs_the_game_out_of_exclusive_full_screen()
    {
        var advice = Assert.Single(Advisor.Advise(On("0"), null), a => a.Set?.ContainsKey(Option.DisplayMode) == true);
        Assert.Equal(("Pon el juego sin bordes", "1"), (advice.Title, advice.Set![Option.DisplayMode]));
        Assert.Contains("usa el del propio juego", advice.Why); // the limit of AMD is only for exclusive full screen
        foreach (var fine in new[] { "1", "2", null }) Assert.DoesNotContain(Advisor.Advise(On(fine), null), a => a.Set is not null);
        // Without knowing which is which there is nothing to propose.
        var unknown = Screened with { Settings = Screened.Settings! with { Options = new Dictionary<Option, OptionMap> { [Option.DisplayMode] = new("V/Mode", ["0", "1"]) } } };
        Assert.DoesNotContain(Advisor.Advise(On("0", unknown), null), a => a.Set is not null);
    }

    [Fact]
    public void Whoever_changes_something_is_reminded_of_it_unless_it_is_what_changes()
    {
        var now = On("0");
        Proposal Change(Option option, string to) => new(Goal.Other, now.Plan, new Dictionary<Option, string> { [option] = to });
        Assert.StartsWith("Y ponlo sin bordes", Proposals.Mind(Change(Option.Shadows, "LOW"), now));
        Assert.Empty(Proposals.Mind(Change(Option.DisplayMode, "1"), now));
        Assert.Empty(Proposals.Mind(Change(Option.Shadows, "LOW"), On("1")));
        Assert.Equal(["Modo de pantalla: pantalla completa exclusiva → sin bordes"], Proposals.Changes(Change(Option.DisplayMode, "1"), now).Later);
    }

    [Fact]
    public void RSR_and_the_panel_do_not_ask_for_opposite_things()
    {
        var rsr = Assert.Single(Advisor.Advise(At(40, Limit.Gpu, Screened, settings: new() { [Option.DisplayMode] = "0" }), null), a => a.Driver?.Rsr is { On: true });
        Assert.Contains("sin bordes", rsr.Why);
    }

    // What is recommended about the screen, and the value that does it.
    private static (string, string?)? Screen(Situation s) =>
        Advisor.Advise(s, null).SingleOrDefault(a => a.Title.StartsWith("Pon el juego ")) is { } a ? (a.Title["Pon el juego ".Length..], a.Set?[Option.DisplayMode]) : null;

    [Fact]
    public void Which_screen_is_better_depends_on_whether_the_game_has_a_limit_of_its_own()
    {
        Situation Without(Situation s) => s with { Settings = s.Settings.Where(o => o.Key != Option.FrameCap).ToDictionary() };
        const string Window = "sin bordes", Exclusive = "en pantalla completa exclusiva";
        // It has one: the panel can be over it, and nothing is lost.
        Assert.Equal((Window, "1"), Screen(On("0")));
        Assert.Null(Screen(On("1") with { Escapes = true }));
        // It has none: only in exclusive is there one, but not before it is seen to be needed.
        Assert.Null(Screen(Without(On("0"))));
        Assert.Null(Screen(Without(On("1"))));
        Assert.Equal((Exclusive, "0"), Screen(Without(On("1")) with { Escapes = true }));
        Assert.Null(Screen(Without(On("0")) with { Escapes = true })); // it has been agreed on already
        // No limit is wanted, so there is none to lose.
        Assert.Equal((Window, "1"), Screen(Without(On("0")).At(null)));
        // Of a game that nobody has described, only what is seen, and it is changed by hand.
        var plain = At(60, Limit.Cap, Plain);
        Assert.Null(Screen(plain));
        Assert.Equal((Exclusive, null), Screen(plain with { Escapes = true }));
        Assert.Null(Screen(plain with { Exclusive = true }));
        Assert.Equal((Window, null), Screen(plain.At(null) with { Exclusive = true }));
    }

    [Fact]
    public void All_the_advice_at_once_keeps_the_first_of_those_that_do_not_go_together()
    {
        var now = On("0") with { Driver = Off };
        Advice Of(Option option, string to) => new("", "", Set: new Dictionary<Option, string> { [option] = to });
        Advice Rsr(bool on, int value = 80) => new("", "", Driver: new(Rsr: new(on, value)));
        var all = Proposal.All([Of(Option.Shadows, "LOW"), new("", "Only words."), new("", "", ModId: "mod"), Rsr(true), Of(Option.DisplayMode, "1"), Of(Option.Shadows, "HIGH"), Rsr(false)], Symptom.Stutter, now)!;
        Assert.Equal((Goal.Smoothness, new Setting(true, 80)), (all.Goal, all.Plan.Driver!.Rsr!.Value));
        Assert.Equal([(Option.Shadows, "LOW"), (Option.DisplayMode, "1")], all.Set.Select(o => (o.Key, o.Value)));
        Assert.Null(Proposal.All([new("", "Only words.")], null, now));
        // Two that scale the image spoil it.
        var both = Proposal.All([Rsr(true), new("", "", Set: new Dictionary<Option, string> { [Option.Upscaler] = "FSR" })], null, At(40, Limit.Gpu, driver: Off, settings: new(Usual) { [Option.Upscaler] = "OFF" }))!;
        Assert.Empty(both.Set);
    }

    /// <summary>By hand, from the lowest to the highest and with all of them at once, nothing is written that the game does not admit.</summary>
    [Fact]
    public void Moving_the_graphics_never_leaves_what_the_game_admits()
    {
        var games = Games().Where(g => g.Settings is { Options.Count: > 1 }).ToArray();
        Assert.NotEmpty(games);
        foreach (var game in games)
        {
            var options = game.Settings!.Options;
            var all = options.ToDictionary(o => o.Key, o => o.Value.Values?[0] ?? $"{o.Value.Min}");
            Situation With(IReadOnlyDictionary<Option, string> settings) => At(60, Limit.Cap, game, settings: new(settings));
            foreach (var option in Proposals.Knobs(With(all)).Select(k => k.Option))
            {
                var (value, steps) = (all[option], 0);
                while (Proposals.Knobs(With(all.With(new Dictionary<Option, string> { [option] = value }))).Single(k => k.Option == option).More is { } more)
                {
                    Assert.True(options[option].Allows(more) && ++steps < 50, $"{game.Name}: {option} {more}");
                    value = more;
                }
                Assert.True(steps > 0, $"{game.Name}: {option} does not move");
            }
            foreach (var level in Enum.GetValues<Level>())
            {
                var set = Proposals.At(level, With(all));
                Assert.All(set, o => Assert.True(options[o.Key].Allows(o.Value) && o.Value != options[o.Key].Off, $"{game.Name}: {o}"));
                Assert.Equal((0, true), (Proposals.At(level, With(all.With(set))).Count, Proposals.HasLevels(With(all.With(set)))));
            }
        }
    }

    [Fact]
    public void Each_level_takes_the_word_of_the_game_that_is_closest()
    {
        var game = GameProfile.Generic("G", "g.exe", null) with
        {
            Settings = new("%GAME%/a.ini", SettingsFormat.Ini, new Dictionary<Option, OptionMap>
            {
                [Option.Shadows] = new("a", ["OFF", "LIGHTEST", "LIGHT", "STANDARD", "HIGH", "VERY_HIGH", "HIGHEST"], Off: "OFF"), [Option.Textures] = new("b", ["LONG_NAME_LOW", "LONG_NAME_MEDIUM", "LONG_NAME_HIGH", "LONG_NAME_STRANGE"]),
                [Option.Effects] = new("c", ["LIMITED", "NORMAL"]), [Option.DrawDistance] = new("d", Min: 0, Max: 1), [Option.MotionBlur] = new("e", ["OFF", "HIGH"], Off: "OFF"),
            }),
        };
        var now = At(60, Limit.Cap, game, settings: new() { [Option.Shadows] = "OFF", [Option.Textures] = "LONG_NAME_STRANGE", [Option.Effects] = "?", [Option.DrawDistance] = "0.5", [Option.MotionBlur] = "OFF" });
        string Of(Level level) => string.Join(' ', Proposals.At(level, now).OrderBy(o => o.Key).Select(o => o.Value));
        Assert.Equal("LIGHT LIMITED LONG_NAME_LOW", Of(Level.Low));
        Assert.Equal("STANDARD NORMAL LONG_NAME_MEDIUM", Of(Level.Medium));
        Assert.Equal("HIGH NORMAL LONG_NAME_HIGH", Of(Level.High));
        Assert.Equal("HIGHEST NORMAL LONG_NAME_HIGH", Of(Level.Highest));
        Assert.DoesNotContain(Option.Shadows, Proposals.At(Level.Medium, now, atMost: true)); // they were off
    }

    private static Situation Real(string id, int fps, Limit limit, Dictionary<Option, string>? but = null, string[]? mods = null)
    {
        var game = Games().Single(g => g.Id == id);
        var options = game.Settings!.Options.ToDictionary(o => o.Key, o => o.Value.Off ?? o.Value.Values?[^1] ?? $"{o.Value.Min}");
        return At(fps, limit, game, mods: mods, settings: new(options.With(but)));
    }

    [Theory]
    [InlineData("nioh-3", "FSR", "FSR")]
    [InlineData("stellar-blade", "SB_GAMEUSERSETTINGS_MEDIUM", "SB_GAMEUSERSETTINGS_LOW")]
    public void For_the_FPS_the_scaling_and_the_frames_of_the_game_go_before_worse_graphics(string id, string scaling, string frames)
    {
        var now = Real(id, 45, Limit.Gpu);
        var what = Proposal.For(PlayMode.Performance, now, hz: 120, @short: true);
        Assert.Equal((120, true, scaling, frames), (what.Plan.Target, what.Plan.Auto, what.Set[Option.Upscaler], what.Set[Option.FrameGeneration]));
        Assert.Equal(Proposals.At(Level.Medium, now)[Option.Shadows], what.Set[Option.Shadows]); // not the lowest yet

        // With too few real frames there is nothing to put in between, so the graphics pay for it.
        what = Proposal.For(PlayMode.Performance, now = Real(id, 28, Limit.Gpu), hz: 120, @short: true);
        Assert.Equal((false, Proposals.At(Level.Low, now)[Option.Shadows]), (what.Set.ContainsKey(Option.FrameGeneration), what.Set[Option.Shadows]));
        Assert.False(Proposal.For(PlayMode.Performance, Real(id, 70, Limit.Gpu), hz: 120).Set.ContainsKey(Option.FrameGeneration)); // it does not need them
    }

    [Theory]
    [InlineData("nioh-3")]
    [InlineData("stellar-blade")]
    public void For_the_image_no_frame_is_made_up_and_the_limit_is_60(string id)
    {
        var on = Games().Single(g => g.Id == id).Settings!.Options[Option.FrameGeneration].On!;
        var now = Real(id, 80, Limit.Gpu, new() { [Option.FrameGeneration] = on, [Option.Shadows] = Real(id, 80, Limit.Gpu).Game.Settings!.Options[Option.Shadows].Values![0] });
        var what = Proposal.For(PlayMode.Quality, now, hz: 120);
        Assert.Equal((60, now.Game.Settings!.Options[Option.FrameGeneration].Off, Proposals.At(Level.High, now)[Option.Shadows]), (what.Plan.Target, what.Set[Option.FrameGeneration], what.Set[Option.Shadows]));
    }

    [Fact]
    public void The_resolution_only_goes_down_as_much_as_each_mode_needs()
    {
        Assert.Equal("60FPS", Proposal.For(PlayMode.Performance, Real("nioh-3", 45, Limit.Gpu), 120).Set[Option.DynamicResolution]);
        var quality = Proposal.For(PlayMode.Quality, Real("nioh-3", 45, Limit.Gpu), 120).Set;
        Assert.Equal(("30FPS", "60"), (quality[Option.DynamicResolution], quality[Option.RenderScaleMin]));
    }

    [Fact]
    public void What_an_installed_mod_needs_goes_before_any_mode()
    {
        var set = Proposal.For(PlayMode.Performance, Real("nioh-3", 45, Limit.Gpu, mods: ["optiscaler", "nioh3fps"]), 120).Set;
        Assert.Equal(("XESS", false), (set[Option.Upscaler], set.ContainsKey(Option.FrameGeneration)));
    }

    /// <summary>Whatever game folders say, a mode never writes what the game does not admit, nor what our own rules forbid.</summary>
    [Fact]
    public void No_game_folder_can_break_a_mode()
    {
        foreach (var game in Games().Append(Rich).Append(Plain))
        foreach (var mode in Enum.GetValues<PlayMode>())
        foreach (var fps in new[] { 0, 25, 45, 70, 118 })
        foreach (var limit in Enum.GetValues<Limit>())
        foreach (var afmf in new[] { false, true })
        foreach (var @short in new[] { false, true })
        {
            var options = game.Settings?.Options.ToDictionary(o => o.Key, o => o.Value.Values?[^1] ?? $"{o.Value.Max}") ?? [];
            var now = At(fps, limit, game, settings: options) with { Driver = Off with { Afmf = new(afmf, 0) } };
            if (fps == 0) now = now with { Stats = FrameStats.Empty };
            var what = Proposal.For(mode, now, 120, @short);
            Assert.All(what.Set, o => Assert.True(game.Settings!.Options[o.Key].Allows(o.Value), $"{game.Name}: {o}"));
            Assert.Null(Proposals.Against(what, now));
            Assert.Equal(mode == PlayMode.Performance ? 120 : 60, what.Plan.Target);
        }
    }
}
