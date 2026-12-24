using OmniKami.Games;

namespace OmniKami.Performance.Tests;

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
        }),
        Mods = [new("smooth", "Smooth", "x", "https://example.com", ["a.dll"], Needs: new Dictionary<Option, string> { [Option.FrameGeneration] = "OFF", [Option.MotionBlur] = "0" })],
    };
    private static readonly GamePlan Plan = new(60);
    private static readonly Situation Now = new(Game, FrameStats.Empty with { Frames = 500, AvgFps = 48, Limit = Limit.Gpu }, Off, new Dictionary<Option, string>
    {
        [Option.Preset] = "CUSTOM", [Option.FrameCap] = "60", [Option.DynamicFps] = "OFF", [Option.Shadows] = "Q_VERY_HIGH", [Option.RenderScale] = "80",
        [Option.Upscaler] = "OFF", [Option.Sharpness] = "0.5", [Option.FrameGeneration] = "OFF", [Option.MotionBlur] = "17", // it has no reflections, whatever its folder says
    }, 60, [], []);

    private static Proposal? Read(Situation? now, params (string Name, string Value)[] asked) =>
        Proposals.Read(asked.ToDictionary(a => a.Name, a => a.Value), now ?? Now, Plan with { Target = (now ?? Now).Target });
    private static string Refused(Situation? now, params (string Name, string Value)[] asked) => Assert.Throws<ProposalException>(() => Read(now, asked)).Message;

    [Fact]
    public void Tells_what_there_is_and_how_it_is_now()
    {
        var all = Proposals.Choices(Now);
        Assert.Contains("limite: límite de FPS. Vale un número de 20 a 120, no. Ahora 60.", all);
        Assert.Contains("shadows: sombras. Vale Q_OFF, Q_LOW, Q_VERY_HIGH. Ahora Q_VERY_HIGH.", all);
        Assert.Contains("renderScale: resolución interna. Vale de 25 a 100 de 5 en 5. Ahora 80.", all);
        Assert.Contains("motionBlur: desenfoque de movimiento. Vale 0, 17, y 0 es que no. Ahora 17.", all);
        Assert.DoesNotContain(all, l => l.StartsWith("preset") || l.StartsWith("frameCap") || l.StartsWith("reflections"));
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
        Assert.EndsWith("Vale un número de 0 a 100, no. Ahora 50.", Of("ris", sharp with { Driver = Off with { Ris = new(true, 50) } })); // it can still be turned off

        Assert.EndsWith("Vale un número de 20 a 120, no. Ahora 60.", Of("limite", Now));
        var generating = Now with { Helpers = [Helper.LosslessScaling] };
        Assert.EndsWith("Vale un número de 40 a 120, no. Ahora 60. De 20 a 39, solo si a la vez se quita lo que genera fotogramas.", Of("limite", generating));
        Assert.EndsWith("Vale un número de 20 a 120, no. Ahora 30.", Of("limite", generating with { Target = 30 })); // the player wanted it so
    }

    [Fact]
    public void Joins_what_changes_at_once_and_what_has_to_wait()
    {
        var p = Read(null, ("para", "imagen"), ("limite", "40"), ("ris", "50"), ("shadows", "Q_LOW"), ("renderScale", "80"))!;
        Assert.Equal((Goal.Image, 40, new Setting(true, 50)), (p.Goal, p.Plan.Target, p.Plan.Driver!.Ris!.Value));
        // The game has no 40: its own limit must let it through, at the right speed. What was already so is left out.
        Assert.Equal(new() { [Option.Shadows] = "Q_LOW", [Option.DynamicFps] = "ON" }, p.Set.ToDictionary());
        var (atOnce, later) = Proposals.Changes(p, Now);
        Assert.Equal(["Límite de FPS: 60 → 40", "RIS: no → 50 %"], atOnce);
        Assert.Equal(["Sombras: muy alto → bajo", "Velocidad correcta a cualquier FPS: no → sí"], later);
    }

    [Fact]
    public void A_switch_is_yes_or_no_whatever_the_game_writes() =>
        Assert.Equal(["Desenfoque de movimiento: sí → no"], Proposals.Changes(Read(null, ("motionBlur", "0"))!, Now).Later);

    [Fact]
    public void Our_own_advice_is_proposed_in_the_same_way()
    {
        var plan = Plan with { Driver = new(Ris: new(true, 30)) };
        var driver = Proposal.Of(new("Prueba AFMF", "", Driver: new(Afmf: new(true, 0))), Symptom.Stutter, plan)!;
        Assert.Equal((Goal.Smoothness, new DriverState(Ris: new(true, 30), Afmf: new(true, 0)), 0), (driver.Goal, driver.Plan.Driver, driver.Set.Count));
        var set = new Dictionary<Option, string> { [Option.Shadows] = "Q_LOW" };
        Assert.Equal(new(Goal.Image, plan, set), Proposal.Of(new("Baja las sombras", "", Set: set), Symptom.Blurry, plan));
        Assert.Null(Proposal.Of(new("Cierra Lossless Scaling", ""), Symptom.Stutter, plan)); // that is for the player to do
    }

    [Fact]
    public void Keeps_what_the_player_already_had()
    {
        var plan = Plan with { Auto = false, Driver = new(Ris: new(true, 30)) };
        var p = Proposals.Read(new Dictionary<string, string> { ["afmf"] = "sí" }, Now, plan)!;
        Assert.Equal(plan with { Driver = new(Ris: new(true, 30), Afmf: new(true, 0)) }, p.Plan);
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
        // Real frames first.
        Assert.Contains("ahora va a 37", Refused(Now with { Stats = Now.Stats with { AvgFps = 37 } }, ("afmf", "sí")));
        Assert.Contains("aún no lo he medido", Refused(Now with { Stats = FrameStats.Empty }, ("frameGeneration", "FSR")));
        // Less resolution is no help to the processor.
        var cpu = Now with { Stats = Now.Stats with { Limit = Limit.Cpu } };
        Assert.Contains("El procesador", Refused(cpu, ("renderScale", "50")));
        Assert.Contains("El procesador", Refused(cpu, ("rsr", "sí")));
        Assert.NotNull(Read(cpu, ("renderScale", "100")));
        // What a mod needs is not to be touched.
        Assert.Contains("Smooth", Refused(Now with { Mods = ["smooth"] }, ("frameGeneration", "FSR"))); // although it was already missing something else
        Assert.Contains("Smooth", Refused(Now with { Mods = ["smooth"] }, ("afmf", "sí")));
    }

    [Fact]
    public void Frames_are_not_generated_from_too_few_real_ones_whatever_was_measured_before()
    {
        Assert.Contains("con un límite de 30 no llega", Refused(null, ("limite", "30"), ("afmf", "sí")));
        Assert.Contains("con un límite de 39 no llega", Refused(null, ("frameGeneration", "FSR"), ("limite", "39")));
        Assert.Contains("con un límite de 30 no llega", Refused(Now with { Target = 30 }, ("afmf", "sí"))); // it has just been put, and 48 was before
        Assert.Contains("con un límite de 30 no llega", Proposals.Choices(Now with { Target = 30 }).Single(l => l.StartsWith("afmf:")));
        var generating = Now with { Driver = Off with { Afmf = new(true, 0) } };
        Assert.Contains("con un límite de 30 no llega", Refused(generating, ("limite", "30")));

        Assert.NotNull(Read(null, ("limite", "40"), ("afmf", "sí")));
        Assert.NotNull(Read(Now with { Target = 40, Stats = Now.Stats with { AvgFps = 39.6 } }, ("afmf", "sí")));
        Assert.NotNull(Read(generating, ("limite", "no")));
        Assert.NotNull(Read(generating with { Target = 30 }, ("shadows", "Q_LOW"))); // it was so already
    }

    [Fact]
    public void Nobody_argues_with_the_limit_that_the_player_asks_for()
    {
        var generating = Now with { Driver = Off with { Afmf = new(true, 0) } };
        Assert.Equal((30, "30"), (Proposals.Limit(30, generating, Plan)!.Plan.Target, Proposals.Limit(30, generating, Plan)!.Set[Option.FrameCap]));
        Assert.Equal([Option.DynamicFps], Proposals.Limit(40, Now, Plan)!.Set.Keys);
        Assert.Equal((null, "120"), (Proposals.Limit(null, Now, Plan)!.Plan.Target, Proposals.Limit(null, Now, Plan)!.Set[Option.FrameCap]));
        Assert.Null(Proposals.Limit(60, Now, Plan));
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
    public void Every_option_has_a_name_that_the_player_understands() =>
        Assert.Equal(Enum.GetValues<Option>().Except([Option.Preset, Option.DisplayMode, Option.Hdr]).Order(), Proposals.Names.Keys.Order());
}
