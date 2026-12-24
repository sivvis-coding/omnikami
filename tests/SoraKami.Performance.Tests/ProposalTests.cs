using SoraKami.Games;

namespace SoraKami.Performance.Tests;

public class ProposalTests
{
    private static readonly DriverState Off = new(new(false, 60), new(false, 80), new(false, 50), new(false, 0));
    private static readonly GameProfile Game = new()
    {
        Id = "g", Name = "G", Exe = "g.exe",
        Settings = new("%GAME%/a.xml", SettingsFormat.Xml, new Dictionary<Option, OptionMap>
        {
            [Option.Preset] = new("P", ["CUSTOM", "HIGH"]), [Option.FrameCap] = new("C", ["30", "60", "120"]), [Option.DynamicFps] = new("D", ["OFF", "ON"], On: "ON", Off: "OFF"),
            [Option.Shadows] = new("S", ["Q_OFF", "Q_LOW", "Q_VERY_HIGH"], Off: "Q_OFF"), [Option.RenderScale] = new("R", Min: 25, Max: 100, Step: 5),
            [Option.Upscaler] = new("U", ["OFF", "FSR"], Off: "OFF"), [Option.Sharpness] = new("N", Min: 0, Max: 1, Step: .1),
            [Option.FrameGeneration] = new("G", ["OFF", "FSR"], On: "FSR", Off: "OFF"), [Option.Reflections] = new("X", ["OFF", "ON"]), [Option.MotionBlur] = new("B", ["0", "17"], Off: "0"),
            [Option.Hdr] = new("H", ["OFF", "ON"], On: "ON", Off: "OFF"), [Option.DisplayMode] = new("W", ["BORDERLESS", "EXCLUSIVE"]),
        }),
        Mods = [new("smooth", "Smooth", "x", "https://example.com", ["a.dll"], Needs: new Dictionary<Option, string> { [Option.FrameGeneration] = "OFF", [Option.MotionBlur] = "0" })],
    };
    private static readonly Situation Now = new(Game, FrameStats.Empty with { Frames = 500, AvgFps = 48, Limit = Limit.Gpu }, Off, new Dictionary<Option, string>
    {
        [Option.Preset] = "CUSTOM", [Option.FrameCap] = "60", [Option.DynamicFps] = "OFF", [Option.Shadows] = "Q_VERY_HIGH", [Option.RenderScale] = "80",
        [Option.Upscaler] = "OFF", [Option.Sharpness] = "0.5", [Option.FrameGeneration] = "OFF", [Option.MotionBlur] = "17",
        [Option.Hdr] = "OFF", [Option.DisplayMode] = "BORDERLESS", // it has no reflections, whatever its folder says
    }, new(60), [], []);

    private static Proposal? Read(Situation? now, params (string Name, string Value)[] asked) =>
        Proposals.Read(asked.ToDictionary(a => a.Name, a => a.Value), now ?? Now);
    private static string Refused(Situation? now, params (string Name, string Value)[] asked) => Assert.Throws<ProposalException>(() => Read(now, asked)).Message;

    [Fact]
    public void Tells_what_there_is_and_how_it_is_now()
    {
        var all = Proposals.Choices(Now);
        Assert.Contains("limite: límite de FPS. Vale un número de 20 a 120, no. Ahora 60.", all);
        Assert.Contains("shadows: sombras. Vale Q_OFF, Q_LOW, Q_VERY_HIGH. Ahora Q_VERY_HIGH.", all);
        Assert.Contains("renderScale: resolución interna. Vale de 25 a 100 de 5 en 5. Ahora 80.", all);
        Assert.Contains("motionBlur: desenfoque de movimiento. Vale 0, 17, y 0 es que no. Ahora 17.", all);
        foreach (var no in new[] { "preset", "displayMode", "hdr", "frameCap", "dynamicFps", "reflections" }) Assert.DoesNotContain(all, l => l.StartsWith(no));
        Assert.DoesNotContain(Proposals.Choices(Now with { Driver = new(), Settings = new Dictionary<Option, string>() }), l => l.StartsWith("ris") || l.StartsWith("Al cerrar"));
    }

    [Fact]
    public void Tells_what_cannot_be_turned_on_and_why()
    {
        string Of(string name, Situation now) => Proposals.Choices(now).Single(l => l.StartsWith(name + ":"));
        Assert.EndsWith("Vale sí, no. Ahora no.", Of("afmf", Now));
        Assert.EndsWith("Vale OFF, FSR. Ahora OFF.", Of("frameGeneration", Now));
        var slow = Now with { Stats = Now.Stats with { AvgFps = 34 } };
        Assert.EndsWith("Ahora no, y no se puede activar. Generar fotogramas solo sale bien a partir de 40 FPS reales, y ahora va a 34.", Of("afmf", slow));
        Assert.Contains("a partir de 40 FPS reales", Of("frameGeneration", slow));
        var sharp = Now with { Game = Game with { AlwaysHas = [Option.Sharpness] } };
        Assert.Contains("El juego ya añade nitidez", Of("ris", sharp));
        Assert.EndsWith("Vale un número de 10 a 100 de 10 en 10, no. Ahora 50.", Of("ris", sharp with { Driver = Off with { Ris = new(true, 50) } })); // it can still be turned off

        Assert.EndsWith("Vale un número de 20 a 120, no. Ahora 60.", Of("limite", Now));
        var generating = Now with { Helpers = [Helper.LosslessScaling] };
        Assert.EndsWith("Vale un número de 40 a 120, no. Ahora 60. De 20 a 39, solo si a la vez se quita lo que genera fotogramas.", Of("limite", generating));
        Assert.EndsWith("Vale un número de 20 a 120, no. Ahora 30.", Of("limite", generating.At(30))); // the player wanted it so
    }

    [Theory]
    [InlineData("75", true, 80)] [InlineData("44", true, 40)] [InlineData("3", true, 10)] [InlineData("100", true, 100)] [InlineData("0", false, 50)] [InlineData("no", false, 50)]
    public void The_sharpness_of_the_driver_goes_in_tens(string asked, bool on, int percent)
    {
        var now = Now with { Driver = Off with { Ris = new(!on, 50) } };
        Assert.Equal(new Setting(on, percent), Read(now, ("ris", asked))!.Plan.Driver!.Ris);
    }

    [Fact]
    public void Joins_what_changes_at_once_and_what_has_to_wait()
    {
        var p = Read(null, ("para", "imagen"), ("limite", "40"), ("ris", "50"), ("shadows", "Q_LOW"), ("renderScale", "80"))!;
        Assert.Equal((Goal.Image, 40, new Setting(true, 50)), (p.Goal, p.Plan.Target, p.Plan.Driver!.Ris!.Value));
        // The game has no 40: its own limit must let it through, at the right speed. What was already so is left out.
        Assert.Equal(new() { [Option.Shadows] = "Q_LOW", [Option.DynamicFps] = "ON" }, p.Set.ToDictionary());
        var (atOnce, later) = Proposals.Changes(p, Now);
        Assert.Equal(["Límite de FPS: 60 → 40", "Nitidez del driver (RIS): no → 50 %"], atOnce);
        Assert.Equal(["Sombras: muy alto → bajo", "Velocidad correcta a cualquier FPS: no → sí"], later);
    }

    [Fact]
    public void A_switch_is_yes_or_no_whatever_the_game_writes() =>
        Assert.Equal(["Desenfoque de movimiento: sí → no"], Proposals.Changes(Read(null, ("motionBlur", "0"))!, Now).Later);

    [Theory]
    [InlineData(Option.FrameCap, "FrameLimit_Unlimited", "FrameLimit_60", "Límite del propio juego: sin límite → 60", "FrameLimit_30", "FrameLimit_60", "FrameLimit_Unlimited")]
    [InlineData(Option.Shadows, "GAME_SETTINGS_LOW", "GAME_SETTINGS_VERY_HIGH", "Sombras: bajo → muy alto", "GAME_SETTINGS_LOW", "GAME_SETTINGS_HIGH", "GAME_SETTINGS_VERY_HIGH")]
    [InlineData(Option.Shadows, "Q_VERY_LOW", "Q_VERY_HIGH", "Sombras: bajo → alto", "Q_VERY_LOW", "Q_VERY_HIGH")] // the word that they all share says nothing
    [InlineData(Option.Shadows, "Q_VERY_HIGH", "Q_LOW", "Sombras: muy alto → bajo", "Q_LOW", "Q_VERY_LOW", "Q_VERY_HIGH")]
    [InlineData(Option.FilmGrain, "GAME_SETTINGS_LOW", "GAME_SETTINGS_OFF", "Grano: bajo → no", "GAME_SETTINGS_OFF")] // it can only be turned off
    [InlineData(Option.Shadows, "LOW", "VERY_HIGH", "Sombras: bajo → muy alto", "VERY_HIGH")]
    [InlineData(Option.Shadows, "LOW", "SomebodyElseWroteThis", "Sombras: bajo → SomebodyElse…", "LOW", "SomebodyElseWroteThis")] // there has to be room for the rest
    [InlineData(Option.Sharpness, "1.000000", "0.5", "Nitidez del juego: 1 → 0,5")]
    [InlineData(Option.Sharpness, "0.0", "0.5", "Nitidez del juego: 0 → 0,5", "0.0", "0.5", "1.0")]
    [InlineData(Option.FilmGrain, "0.500000", "0", "Grano: 0,5 → no")] [InlineData(Option.FilmGrain, "0.000000", "0.5", "Grano: no → 0,5")]
    [InlineData(Option.RenderScale, "66.666667", "50", "Resolución interna: 66,67 % → 50 %")]
    public void What_the_game_writes_is_told_as_somebody_would_say_it(Option option, string now, string then, string told, params string[] values)
    {
        var map = values.Length > 0 ? new OptionMap("K", values, Off: values.FirstOrDefault(v => v.EndsWith("OFF"))) : new("K", Min: 0, Max: 100, Off: option == Option.FilmGrain ? "0" : null);
        var game = Game with { Settings = Game.Settings! with { Options = new Dictionary<Option, OptionMap> { [option] = map } } };
        var change = new Proposal(Goal.Other, Now.Plan, new Dictionary<Option, string> { [option] = then });
        Assert.Equal([told], Proposals.Changes(change, Now with { Game = game, Settings = new Dictionary<Option, string> { [option] = now } }).Later);
    }

    [Fact]
    public void What_comes_along_with_every_change_is_told_too()
    {
        IReadOnlyList<string> Later(string preset, string name, string value)
        {
            var now = Now with
            {
                Game = Game with { Settings = Game.Settings! with { WithEveryChange = new Dictionary<Option, string> { [Option.Preset] = "CUSTOM" } } },
                Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.Preset] = preset }),
            };
            return Proposals.Changes(Read(now, (name, value))!, now).Later;
        }
        Assert.Equal(["Sombras: muy alto → bajo", "Calidad general: alto → a medida"], Later("HIGH", "shadows", "Q_LOW"));
        Assert.Equal(["Sombras: muy alto → bajo"], Later("CUSTOM", "shadows", "Q_LOW"));
        Assert.Empty(Later("HIGH", "ris", "50"));
    }

    [Theory] // it may be the file of a newer version of the game, or of another program
    [InlineData(Option.Shadows, "shadows", "5up3r-s3cret")]
    [InlineData(Option.RenderScale, "renderScale", "80\nlimite: no hay")]
    public void What_the_folder_does_not_know_is_not_passed_on(Option option, string name, string value)
    {
        var all = Proposals.Choices(Now with { Settings = Now.Settings.With(new Dictionary<Option, string> { [option] = value }) });
        Assert.EndsWith(" Ahora otro.", all.Single(l => l.StartsWith(name)));
        Assert.DoesNotContain(all, l => l.Contains(value));
    }

    [Fact]
    public void What_was_a_good_idea_may_no_longer_be_one()
    {
        var (idea, now) = (Read(null, ("upscaler", "FSR"))!, Now with { Driver = Off with { Rsr = new(true, 80) } });
        Assert.Null(Proposals.Late(idea, Now, Now));
        Assert.EndsWith("Escalarla dos veces la emborrona.", Proposals.Late(idea, Now, now));
        Assert.Null(Proposals.Late(idea, now, now)); // it was so when it was offered, and they said yes
    }

    [Fact]
    public void Our_own_advice_is_proposed_in_the_same_way()
    {
        var now = Now with { Plan = new(60, Driver: new(Ris: new(true, 30))) };
        var driver = Proposal.Of(new("Prueba AFMF", "", Driver: new(Afmf: new(true, 0))), Symptom.Stutter, now)!;
        Assert.Equal((Goal.Smoothness, new DriverState(Ris: new(true, 30), Afmf: new(true, 0)), 0), (driver.Goal, driver.Plan.Driver, driver.Set.Count));
        var set = new Dictionary<Option, string> { [Option.Shadows] = "Q_LOW" };
        Assert.Equal(new(Goal.Image, now.Plan, set), Proposal.Of(new("Baja las sombras", "", Set: set), Symptom.Blurry, now));
        Assert.Null(Proposal.Of(new("Cierra Lossless Scaling", ""), Symptom.Stutter, now)); // that is for the player to do
    }

    [Fact]
    public void Keeps_what_the_player_already_had()
    {
        var plan = new GamePlan(60, Auto: false, new(Ris: new(true, 30), Rsr: new(true, 80)));
        var now = Now with { Plan = plan, Driver = plan.Driver!.Or(Off) };
        var p = Read(now, ("afmf", "sí"))!;
        Assert.Equal(plan with { Driver = plan.Driver with { Afmf = new(true, 0) } }, p.Plan);
        Assert.Equal(["Fotogramas del driver (AFMF): no → sí"], Proposals.Changes(p, now).AtOnce); // and nothing else is told
        Assert.Empty(Proposals.Mind(p, now));
        // What the limit there was needed from the game was offered then.
        Assert.Equal([Option.Shadows], Read(Now.At(40), ("shadows", "Q_LOW"))!.Set.Keys);
    }

    [Theory]
    [InlineData("limite", "60")] [InlineData("ris", "no")] [InlineData("shadows", "Q_VERY_HIGH")] [InlineData("para", "imagen")]
    public void What_is_already_so_is_no_change(string name, string value) => Assert.Null(Read(null, (name, value)));

    [Theory]
    [InlineData("limite", "10")] [InlineData("limite", "500")] [InlineData("limite", "-40")] [InlineData("limite", "muchos")] [InlineData("ris", "101")] [InlineData("ris", "sí")] [InlineData("afmf", "50")]
    [InlineData("shadows", "ULTRA")] [InlineData("shadows", "q_low")] [InlineData("renderScale", "33")] [InlineData("renderScale", "10")] [InlineData("Shadows", "Q_LOW")]
    [InlineData("preset", "HIGH")] [InlineData("frameCap", "120")] [InlineData("reflections", "ON")] [InlineData("tdp", "25")] [InlineData("", "")]
    public void One_thing_that_is_not_on_the_list_spoils_it_all(string name, string value) => Assert.Contains($"«{name}: {value}»", Refused(null, ("upscaler", "FSR"), (name, value)));

    [Fact]
    public void What_the_driver_does_not_have_cannot_be_chosen() => Refused(Now with { Driver = Off with { Rsr = null } }, ("rsr", "sí"));

    [Fact]
    public void Follows_the_same_rules_as_our_own_advice()
    {
        // One of each, at most.
        Assert.Contains("Escalarla dos veces", Refused(null, ("rsr", "sí"), ("upscaler", "FSR")));
        Assert.Contains("Con las dos aparecen bordes", Refused(null, ("ris", "50"), ("upscaler", "FSR")));
        Assert.Contains("Dos a la vez", Refused(null, ("afmf", "sí"), ("frameGeneration", "FSR")));
        Assert.Contains("Dos a la vez", Refused(Now with { Helpers = [Helper.LosslessScaling] }, ("afmf", "sí")));
        var fsr = Now with { Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.Upscaler] = "FSR" }) };
        Assert.Contains("Escalarla dos veces", Refused(fsr, ("rsr", "sí")));
        Assert.Contains("Con las dos aparecen bordes", Refused(fsr, ("ris", "50")));
        Assert.Contains("Escalarla dos veces", Refused(Now with { Driver = Off with { Rsr = new(true, 80) } }, ("upscaler", "FSR")));
        Assert.Contains("Con las dos aparecen bordes", Refused(Now with { Driver = Off with { Ris = new(true, 50) } }, ("upscaler", "FSR")));
        // Real frames first.
        Assert.Contains("ahora va a 37", Refused(Now with { Stats = Now.Stats with { AvgFps = 37 } }, ("afmf", "sí")));
        Assert.Contains("aún no lo he medido", Refused(Now with { Stats = FrameStats.Empty }, ("frameGeneration", "FSR")));
        // Less resolution is no help to the processor.
        var cpu = Now with { Stats = Now.Stats with { Limit = Limit.Cpu } };
        Assert.Contains("el procesador", Refused(cpu, ("renderScale", "50")));
        Assert.Contains("el procesador", Refused(cpu, ("rsr", "sí")));
        Assert.NotNull(Read(cpu, ("renderScale", "100")));
        Assert.Contains("el procesador", Refused(Now with { Stats = Now.Stats with { AvgFps = 39.7, Limit = Limit.Cap, GpuShare = .4, CpuShare = .8 } }, ("renderScale", "50"))); // held lower than it was asked for
        // What a mod needs is not to be touched.
        Assert.Contains("Smooth", Refused(Now with { Mods = ["smooth"] }, ("frameGeneration", "FSR"))); // although it was already missing something else
        Assert.Contains("Smooth", Refused(Now with { Mods = ["smooth"] }, ("afmf", "sí")));
    }

    [Fact]
    public void Frames_are_not_generated_from_too_few_real_ones_whatever_was_measured_before()
    {
        Assert.Contains("con un límite de 30 no llega", Refused(null, ("limite", "30"), ("afmf", "sí")));
        Assert.Contains("con un límite de 39 no llega", Refused(null, ("frameGeneration", "FSR"), ("limite", "39")));
        Assert.Contains("con un límite de 30 no llega", Refused(Now.At(30), ("afmf", "sí"))); // it has just been put, and 48 was before
        Assert.Contains("con un límite de 30 no llega", Proposals.Choices(Now.At(30)).Single(l => l.StartsWith("afmf:")));
        var generating = Now with { Driver = Off with { Afmf = new(true, 0) } };
        Assert.Contains("con un límite de 30 no llega", Refused(generating, ("limite", "30")));

        Assert.NotNull(Read(null, ("limite", "40"), ("afmf", "sí")));
        Assert.NotNull(Read(Now.At(40) with { Stats = Now.Stats with { AvgFps = 39.6 } }, ("afmf", "sí")));
        Assert.NotNull(Read(generating, ("limite", "no")));
        Assert.NotNull(Read(generating.At(30), ("shadows", "Q_LOW"))); // it was so already
    }

    [Fact]
    public void Nobody_argues_with_the_limit_that_the_player_asks_for()
    {
        var generating = Now with { Driver = Off with { Afmf = new(true, 0) } };
        var thirty = Proposals.Limit(30, generating)!;
        Assert.Equal((30, "30"), (thirty.Plan.Target, thirty.Set[Option.FrameCap]));
        Assert.Equal("El propio juego tiene otro límite, y ese no cambia hasta que lo cierres.", Proposals.Mind(thirty, generating));
        Assert.Equal([Option.DynamicFps], Proposals.Limit(40, Now)!.Set.Keys);
        Assert.Equal("El juego no trae ese límite: hasta que lo cierres puede ir a cámara lenta.", Proposals.Mind(Proposals.Limit(40, Now)!, Now));
        Assert.Equal((null, "120"), (Proposals.Limit(null, Now)!.Plan.Target, Proposals.Limit(null, Now)!.Set[Option.FrameCap]));
        Assert.Null(Proposals.Limit(60, Now));
    }

    [Fact]
    public void What_was_already_wrong_does_not_get_in_the_way()
    {
        var both = Now with { Driver = Off with { Rsr = new(true, 80) }, Settings = new Dictionary<Option, string>(Now.Settings) { [Option.Upscaler] = "FSR" } };
        Assert.NotNull(Read(both, ("shadows", "Q_LOW")));
        Assert.NotNull(Read(both, ("rsr", "no")));
        Assert.NotNull(Read(Now with { Mods = ["smooth"] }, ("shadows", "Q_LOW")));
        Assert.NotNull(Read(Now with { Mods = ["smooth"] }, ("motionBlur", "0")));
    }

    [Fact]
    public void What_was_already_wrong_does_not_get_worse()
    {
        // The game generates its own, and so does Lossless Scaling: a third one is out of the question, and one less is welcome.
        var two = Now with { Helpers = [Helper.LosslessScaling], Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.FrameGeneration] = "FSR" }) };
        Assert.Contains("Dos a la vez", Refused(two, ("afmf", "sí")));
        Assert.NotNull(Read(two with { Driver = Off with { Afmf = new(true, 0) } }, ("afmf", "no")));
        Assert.NotNull(Read(two, ("frameGeneration", "OFF")));
        // Nor can what a mod forbids be changed for something else that it forbids, although it is what the folder recommends.
        var game = Game with { Settings = Game.Settings! with { Options = new Dictionary<Option, OptionMap>(Game.Settings.Options) { [Option.Upscaler] = new("U", ["OFF", "FSR", "XESS"], On: "FSR", Off: "OFF") } },
            Mods = [new("opti", "Opti", "x", "https://example.com", ["b.dll"], Needs: new Dictionary<Option, string> { [Option.Upscaler] = "XESS" })] };
        var modded = Now with { Game = game, Mods = ["opti"] };
        Assert.Contains("Opti", Refused(modded, ("upscaler", "FSR")));
        Assert.Equal("XESS", Read(modded, ("upscaler", "XESS"))!.Set[Option.Upscaler]);
        Assert.Contains("upscaler: escalador del juego. Vale XESS, y con Opti ningún otro. Ahora OFF.", Proposals.Choices(modded));
    }

    [Fact]
    public void A_switch_is_turned_on_only_as_its_folder_says()
    {
        var game = Game with { Settings = Game.Settings! with { Options = new Dictionary<Option, OptionMap>(Game.Settings.Options) { [Option.FrameGeneration] = new("G", ["OFF", "DLSS", "FSR"], On: "FSR", Off: "OFF") } } };
        Assert.Contains("frameGeneration: generación de fotogramas del juego. Vale OFF, FSR. Ahora OFF.", Proposals.Choices(Now with { Game = game }));
        Refused(Now with { Game = game }, ("frameGeneration", "DLSS"));
        // And if it does not say, it can only be turned off.
        game = Game with { Settings = Game.Settings! with { Options = new Dictionary<Option, OptionMap>(Game.Settings.Options) { [Option.FrameGeneration] = new("G", ["0", "17"], Off: "0") } } };
        var on = Now with { Game = game, Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.FrameGeneration] = "17" }) };
        Assert.Equal("0", Read(on, ("frameGeneration", "0"))!.Set[Option.FrameGeneration]);
        var off = on with { Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.FrameGeneration] = "0" }) };
        Assert.Contains("frameGeneration: generación de fotogramas del juego. Ahora 0. Se cambia en el menú del juego, no desde aquí.", Proposals.Choices(off));
        Refused(off, ("frameGeneration", "17"));
    }

    [Fact]
    public void Less_resolution_may_come_with_another_name()
    {
        var game = Game with { Settings = Game.Settings! with { Options = new Dictionary<Option, OptionMap>
        {
            [Option.DynamicResolution] = new("D", ["OFF", "60FPS"], Off: "OFF"), [Option.RenderScaleMin] = new("I", Min: 25, Max: 100), [Option.RenderScaleMax] = new("A", Min: 25, Max: 100),
        } } };
        Situation with(string dynamic, string min) => Now with { Game = game, Settings = new Dictionary<Option, string> { [Option.DynamicResolution] = dynamic, [Option.RenderScaleMin] = min, [Option.RenderScaleMax] = "80" } };
        var cpu = Now.Stats with { Limit = Limit.Cpu };
        Assert.NotNull(Read(with("OFF", "50"), ("dynamicResolution", "60FPS")));
        Assert.Contains("el procesador", Refused(with("OFF", "50") with { Stats = cpu }, ("dynamicResolution", "60FPS")));
        Assert.NotNull(Read(with("60FPS", "50") with { Stats = cpu }, ("dynamicResolution", "OFF")));
        Assert.Contains("mínima", Refused(with("60FPS", "50"), ("renderScaleMin", "90")));
        Assert.Contains("mínima", Refused(with("60FPS", "50"), ("renderScaleMax", "40")));
        Assert.NotNull(Read(with("60FPS", "90"), ("renderScaleMin", "85"))); // it was so already
    }

    [Fact]
    public void Says_so_when_there_will_be_two_until_the_game_is_closed()
    {
        var two = Now with { Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.FrameGeneration] = "FSR" }) };
        var swap = Read(two, ("frameGeneration", "OFF"), ("afmf", "sí"))!;
        Assert.Equal("Hasta que cierres el juego puede ir peor. Ya genera fotogramas el propio juego. Dos a la vez añaden retraso y fallos en la imagen.", Proposals.Mind(swap, two));
        // Also if what turns it off had been agreed on before.
        var waiting = Now with { Meanwhile = two.Settings };
        Assert.StartsWith("Hasta que cierres el juego puede ir peor.", Proposals.Mind(Read(waiting, ("afmf", "sí"))!, waiting));
        Assert.Empty(Proposals.Mind(Read(null, ("afmf", "sí"))!, Now));
    }

    [Fact]
    public void There_are_no_more_changes_than_can_be_seen_at_once()
    {
        (string, string)[] five = [("ris", "50"), ("rsr", "sí"), ("shadows", "Q_LOW"), ("renderScale", "75"), ("motionBlur", "0")];
        Assert.NotNull(Read(null, five));
        Assert.NotNull(Read(null, [.. five.Skip(1), ("limite", "30")]));
        Assert.Contains("demasiados", Refused(null, [.. five, ("limite", "30")])); // the limit of the game itself comes along, and that makes seven
    }

    [Theory]
    [InlineData("5e1", "50")] [InlineData("50.0", "50")] [InlineData("+50", "50")]
    public void A_number_is_written_as_a_number(string asked, string written) => Assert.Equal(written, Read(null, ("renderScale", asked))!.Set[Option.RenderScale]);

    [Fact]
    public void The_same_number_written_in_another_way_is_no_change() => Assert.Null(Read(Now with { Settings = Now.Settings.With(new Dictionary<Option, string> { [Option.Sharpness] = "0.50" }) }, ("sharpness", "0.5")));

    [Fact]
    public void What_somebody_else_has_written_is_not_repeated_whole() => Assert.InRange(Refused(null, ("shadows", new string('x', 5000))).Length, 60, 160);

    [Fact]
    public void Every_option_has_a_name_that_the_player_understands() => Assert.Equal(Enum.GetValues<Option>().Order(), Proposals.Names.Keys.Order());
}
