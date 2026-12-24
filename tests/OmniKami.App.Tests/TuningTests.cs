using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using OmniKami.App.Models;
using OmniKami.Games;
using OmniKami.Performance;
using OmniKami.Windows;

namespace OmniKami.App.Tests;

/// <summary>Changing the open game by talking.</summary>
public class TuningTests
{
    private const string Original = "[Video]\nBlur=1\nScale=25\n";
    private const string Sharper = "Te subo la nitidez y quito el desenfoque. No te cuesta FPS.";

    /// <summary>On its tab, beside a game that has been going for a while.</summary>
    private static Stage Playing(bool claude = false, double seconds = 210, GameFolder? game = null, bool driver = true, bool auto = false)
    {
        var s = new Stage(game is null ? null : [game]);
        if (!driver) s.Handheld.Driver = null;
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Folder?.EndsWith("Full") == true), new(60, Auto: auto)); // the pretend game cannot hold them, so it would be lowered to 40
        s.StartGame("Full");
        Play(s, seconds);
        SafeFile.Write(Path.Combine(s.Handheld.DataFolder, "assistant.json"), new AssistantChoice(Agreed: claude));
        s.ShowWidget();
        s.Window!.Height = 720; // the screen of the handheld
        s.Press(Pad.LB);
        return s;
    }

    private static void Play(Stage s, double seconds) { foreach (var f in s.Handheld.Play(seconds)) s.Hub.Session!.Add(f); }
    private static AssistantModel It(Stage s) => s.Widget.Assistant;
    private static bool Quiet(Stage s) => !s.Widget.Hearing && It(s) is { Awake: false, Main.Text: not ("Callar" or "Parar") };

    /// <summary>With the main button, until there is an answer and it has been read.</summary>
    private static void Say(Stage s, string words)
    {
        s.Handheld.Voice.Says = words;
        if (It(s).Main.Text == "Aplicar") Press(s, "No");
        if (s.Focused!.Name != "MainButton") s.Press(Pad.RB, Pad.LB);
        s.Press(Pad.A);
        s.Until(() => Quiet(s) && It(s).Title != "¿Qué necesitas?");
    }

    private static void Press(Stage s, string button)
    {
        var it = It(s);
        if (s.Focused!.Name != "MainButton") s.Press(Pad.RB, Pad.LB);
        if (it.Main.Text != button) s.Press(Pad.Down);
        if (it.Right?.Text == button && it.Left is not null) s.Press(Pad.Right);
        s.Press(Pad.A);
        s.Until(() => Quiet(s));
    }

    private static string Buttons(Stage s) => string.Join(" · ", new[] { It(s).Main, It(s).Left, It(s).Right }.OfType<Choice>().Select(c => c.Text));
    private static string Listed(Stage s) => string.Join(" / ", It(s).Changes.Select(c => $"{c.When}: {c.What.Replace("\n", ", ")}"));
    private static (int Cap, int? Ris) Driver(Stage s) => (s.Handheld.Amd.State.Cap!.Value.Value, s.Handheld.Amd.State.Ris is { On: true } ris ? ris.Value : null);
    private static void Proposes(Stage s, string what, string text = Sharper) => s.Handheld.ClaudeWrites = _ => DemoHandheld.Answering($"<propuesta>{what}</propuesta>{text}");

    [AvaloniaFact]
    public void A_limit_is_put_at_once_and_without_Claude()
    {
        using var s = Playing();
        s.Shot("tuning-start");
        Say(s, "Ponlo a cuarenta.");
        Assert.Equal(("«Ponlo a cuarenta.»", "Límite a 40.", "Hablar · Deshacer"), (It(s).Title, It(s).Text, Buttons(s)));
        Assert.Equal(new Setting(true, 40), s.Handheld.Amd.State.Cap);
        Assert.Equal(["Límite a 40."], s.Handheld.Mouth.Said);
        Assert.EndsWith("Límite a 40.", s.Hub.Told.Last()); // it goes with whatever is noted as wrong after this
        s.Press(Pad.RB);
        Assert.True(s.Widget.Game!.Performance.Is40); // and the other tab knows
        s.Press(Pad.LB);
        Press(s, "Deshacer");
        Assert.Equal(("Como estaba.", "Hablar"), (It(s).Text, Buttons(s)));
        Assert.Equal(new Setting(true, 60), s.Handheld.Amd.State.Cap);
        Say(s, "Sin límite");
        Assert.False(s.Handheld.Amd.State.Cap!.Value.On);
        Assert.Equal(0, s.Handheld.TimesClaude);
    }

    [AvaloniaFact]
    public void The_player_is_obeyed_although_it_is_not_what_we_would_advise()
    {
        using var s = Playing();
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Afmf = new(true, 0) };
        Say(s, "Ponlo a treinta");
        Assert.Equal(("Límite a 30.", new Setting(true, 30)), (It(s).Text, s.Handheld.Amd.State.Cap));
    }

    [AvaloniaFact]
    public void The_same_limit_is_put_again_because_somebody_else_may_have_changed_it()
    {
        using var s = Playing();
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 90) };
        Play(s, 10);
        Say(s, "Ponlo a sesenta");
        Assert.Equal(("Límite a 60.", "Hablar"), (It(s).Text, Buttons(s)));
        Assert.Equal(new Setting(true, 60), s.Handheld.Amd.State.Cap);
    }

    [AvaloniaFact]
    public void Says_so_when_the_driver_does_not_obey()
    {
        using var s = Playing();
        s.Handheld.Amd.Changing = () => throw new DriverException("El driver de AMD no contesta.");
        Say(s, "Ponlo a cuarenta");
        Assert.Equal("El driver de AMD no contesta.", It(s).Text);
    }

    [AvaloniaFact]
    public void Says_what_the_game_needs_for_a_limit_that_it_does_not_have()
    {
        const string config = "[Video]\nLimit=60\nDynamic=0\n";
        using var s = Playing(game: new("own", file => file != "game.json" ? null : """
            {"id":"own","name":"Own","steamAppId":1,"exe":"Full.exe","antiCheat":"none","settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
              "frameCap":{"key":"Video/Limit","values":["30","60","120"]},"dynamicFps":{"key":"Video/Dynamic","values":["0","1"],"on":"1","off":"0"}}}}
            """));
        File.WriteAllText(s.SettingsPath, config);
        Say(s, "Ponlo a cuarenta");
        Assert.Contains("cámara lenta", It(s).Text);
        Assert.Equal(("Al momento: Límite de FPS: 60 → 40 / Al cerrar el juego, en config.ini: Velocidad correcta a cualquier FPS: no → sí", "Aplicar · No"), (Listed(s), Buttons(s)));
        Assert.Equal(new Setting(true, 60), s.Handheld.Amd.State.Cap); // not without knowing that
        Say(s, "Ponlo a treinta");
        Assert.Equal("El propio juego tiene otro límite, y ese no cambia hasta que lo cierres.", It(s).Text);
        Press(s, "Aplicar");
        Assert.Equal("Hecho. Lo que falta, en cuanto cierres el juego. El propio juego tiene otro límite, y ese no cambia hasta que lo cierres.", It(s).Text);
        s.CloseGame();
        s.Hub.Tick();
        Assert.Equal(config.Replace("60", "30"), File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaFact]
    public void Offers_an_idea_at_a_time_and_does_the_one_that_is_wanted()
    {
        using var s = Playing();
        Say(s, "Se ve borroso");
        Assert.Equal("Sube la resolución mínima. Baja demasiado. Está por probar en esta consola.", It(s).Text);
        Assert.Equal(("Al cerrar el juego, en config.ini: Resolución mínima: 25 % → 67 %", "Aplicar · Otra idea · No"), (Listed(s), Buttons(s)));
        s.Shot("tuning-idea");
        Press(s, "Otra idea");
        Assert.Equal("Al momento: RIS: no → 50 %", Listed(s)); // the mod is not something to do from here
        while (It(s).Left!.Text == "Otra idea") Press(s, "Otra idea");
        Assert.Equal("Aplicar · Preguntar a Claude · No", Buttons(s));
        Assert.Equal(new(new GamePlan(60, Auto: false), s.Hub.Saved("full").ExePath), s.Hub.Saved("full"));

        Say(s, "Se ve borroso");
        Press(s, "Aplicar");
        Assert.Equal(("Apuntado. Lo cambio en cuanto cierres el juego. La próxima vez que juegues te digo si ha mejorado.", "Hablar · Deshacer"), (It(s).Text, Buttons(s)));
        Assert.Equal(Original, File.ReadAllText(s.SettingsPath));
        s.CloseGame();
        s.Hub.Tick();
        Assert.Contains("Scale=67", File.ReadAllText(s.SettingsPath));
        Assert.Equal(0, s.Handheld.TimesClaude);
    }

    [AvaloniaFact]
    public void No_changes_nothing()
    {
        using var s = Playing();
        Say(s, "Se ve borroso");
        Press(s, "No");
        Assert.Equal(("¿Qué necesitas?", "MainButton"), (It(s).Title, s.Focused!.Name));
        Assert.Null(s.Hub.Saved("full").Later);
    }

    [AvaloniaFact]
    public void Everything_goes_back_when_it_is_asked_for_and_confirmed()
    {
        using var s = Playing();
        var before = s.Handheld.Amd.State;
        Say(s, "Déjalo como estaba");
        Assert.Equal(("No he cambiado nada en este juego.", "Hablar"), (It(s).Text, Buttons(s)));
        Say(s, "Ponlo a cuarenta");
        Say(s, "Se ve borroso");
        Press(s, "Aplicar");
        Say(s, "Déjalo como estaba");
        Assert.Equal("Deshacer todo · No", Buttons(s));
        Assert.Equal(40, s.Hub.Saved("full").Plan.Target);
        s.Shot("tuning-undo");
        Press(s, "Deshacer todo");
        Assert.StartsWith("Todo vuelve a estar como antes.", It(s).Text);
        Assert.Equal(before, s.Handheld.Amd.State);
        Assert.False(s.Hub.CanUndo(s.Widget.Game!.Game));
    }

    [AvaloniaFact]
    public void What_it_understands_by_itself_costs_nothing_although_Claude_is_on()
    {
        using var s = Playing(claude: true);
        bool asked = false;
        s.Handheld.ClaudeWrites = _ => { asked = true; return DemoHandheld.Answering("?"); };
        foreach (var words in new[] { "Va a tirones", "Ponlo a cuarenta", "Déjalo como estaba" })
        {
            Say(s, words);
            Assert.Equal($"«{words}»", It(s).Title);
        }
        s.Until(() => s.Handheld.Claudes == 0); // it had been woken up, just in case
        Assert.Equal((false, 3), (asked, s.Handheld.TimesClaude));
    }

    [AvaloniaFact]
    public void What_Claude_proposes_is_done_only_when_the_player_says_so()
    {
        using var s = Playing(claude: true);
        string read = "";
        s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering($$"""<propuesta>{"para":"imagen","ris":"50","motionBlur":"0"}</propuesta>{{Sharper}}"""); };
        s.Handheld.Voice.Says = "Quiero que se vea mejor aunque pierda FPS";
        s.Press(Pad.A);
        s.Until(() => It(s).Talking);
        Assert.Equal(("Al momento: RIS: no → 50 % / Al cerrar el juego, en config.ini: Desenfoque de movimiento: sí → no", "Callar"), (Listed(s), It(s).Main.Text));
        s.Until(() => Quiet(s));
        Assert.Equal((Sharper, "Aplicar · Hablar · No"), (It(s).Text, Buttons(s)));
        Assert.Equal(["Te subo la nitidez y quito el desenfoque.", "No te cuesta FPS."], s.Handheld.Mouth.Said);
        Assert.Contains("ris: nitidez del driver de AMD, en %. Vale un número de 0 a 100, no. Ahora no.", read);
        s.Shot("tuning-proposal");
        Assert.False(s.Handheld.Amd.State.Ris!.Value.On);

        Press(s, "Aplicar");
        Assert.Equal((new Setting(true, 50), Original), (s.Handheld.Amd.State.Ris!.Value, File.ReadAllText(s.SettingsPath)));
        Assert.Equal("Hecho. Lo que falta, en cuanto cierres el juego. La próxima vez que juegues te digo si ha mejorado.", It(s).Text);
        s.Shot("tuning-done");
        // The next question goes with what has been agreed on.
        s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering("Se nota al volver a abrirlo."); };
        Say(s, "¿Por qué sigue borroso?");
        foreach (var known in new[] { "Tú, proponiendo para imagen, ris 50, motionBlur 0: Te subo", "se harán en cuanto cierre el juego: desenfoque de movimiento.", "Ahora 50." }) Assert.Contains(known, read);
        s.CloseGame();
        s.Hub.Tick();
        Assert.Equal(Original.Replace("Blur=1", "Blur=0"), File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaTheory]
    [InlineData("""{"ris":"500"}""", "«ris: 500»")]
    [InlineData("""{"ris":"50","preset":"low"}""", "«preset: low»")]
    [InlineData("""{"ris":"50","renderScaleMin":"900"}""", "«renderScaleMin: 900»")]
    [InlineData("""{"limite":"40","afmf":"sí"}""", "40 FPS reales")]
    [InlineData("""{"ris":["50"]}""", "no entiendo")]
    public void Something_that_cannot_be_changes_nothing_and_not_a_word_of_it_is_said(string what, string why)
    {
        using var s = Playing(claude: true);
        s.Handheld.Capable = 30;
        s.Hub.SetPlan(s.Widget.Game!.Game, new(null, Auto: false));
        Play(s, 70);
        var (driver, saved) = (s.Handheld.Amd.State, s.Hub.Saved("full"));
        Proposes(s, what);
        Say(s, "Haz algo con esto");
        Assert.Equal(("No ha podido ser", "Hablar"), (It(s).Title, Buttons(s)));
        Assert.Contains(why, It(s).Text);
        Assert.Contains("no he tocado nada", It(s).Text);
        Assert.Empty(s.Handheld.Mouth.Said);
        Assert.Equal((driver, saved), (s.Handheld.Amd.State, s.Hub.Saved("full")));
        s.Until(() => s.Handheld.Claudes == 0);
    }

    [AvaloniaFact]
    public void What_is_already_so_or_has_no_game_is_said_and_nothing_else()
    {
        using var s = Playing(claude: true);
        Proposes(s, """{"limite":"60","ris":"no"}""", "Te lo dejo a sesenta.");
        Say(s, "Haz algo con esto");
        Assert.Equal(("Te lo dejo a sesenta.\n\nYa está todo así: no hay nada que cambiar.", "Hablar · Repetir · Empezar de cero"), (It(s).Text, Buttons(s)));
        s.CloseGame();
        Say(s, "Haz algo con esto");
        Assert.EndsWith("Para cambiar algo, abre antes el juego.", It(s).Text);
    }

    [AvaloniaTheory]
    [InlineData("""<propuesta>{"limite":"45"}</propuesta>Te lo dejo en cuarenta y cinco.""", "Al momento: Límite de FPS: 60 → 45")]
    [InlineData("Mejor no toques nada.", "")]
    public void When_it_begins_again_the_last_proposal_is_the_one_that_counts(string again, string changes)
    {
        using var s = Playing(claude: true);
        s.Handheld.ClaudeWrites = _ => [.. DemoHandheld.Answering("""<propuesta>{"limite":"40"}</propuesta>Te lo bajo a cuarenta.""").SkipLast(1), .. DemoHandheld.Answering(again)]; // the connection was lost
        Say(s, "Haz que vaya más estable");
        Assert.Equal((changes, changes.Length > 0 ? "Aplicar" : "Hablar"), (Listed(s), It(s).Main.Text));
    }

    [AvaloniaFact]
    public void What_Claude_proposes_for_how_it_was_before_is_not_done()
    {
        using var s = Playing(claude: true);
        var game = s.Widget.Game!.Game;
        s.Handheld.ClaudeWrites = _ =>
        {
            s.Hub.SetPlan(game, new(45, Auto: false)); // while it was thinking
            return DemoHandheld.Answering("""<propuesta>{"limite":"40"}</propuesta>Te lo bajo a cuarenta.""");
        };
        Say(s, "Haz que vaya más estable");
        Assert.Equal(("Te lo bajo a cuarenta.\n\nPero el juego ya no está como cuando me lo has pedido, así que no lo cambio. Pídemelo otra vez.", "Hablar · Repetir · Empezar de cero", ""),
            (It(s).Text, Buttons(s), Listed(s)));
        Assert.Equal((45, new Setting(true, 45)), (s.Hub.Saved("full").Plan.Target, s.Handheld.Amd.State.Cap!.Value));
    }

    [AvaloniaFact]
    public void Without_a_driver_it_says_so_and_does_the_rest()
    {
        using var s = Playing(claude: true, driver: false);
        Proposes(s, """{"limite":"40","motionBlur":"0"}""");
        Say(s, "Haz algo con esto");
        Press(s, "Aplicar");
        Assert.Equal("No encuentro el driver de AMD, y sin él no puedo hacerlo. Los gráficos del juego sí los cambio, en cuanto lo cierres.", It(s).Text);
        Say(s, "Ponlo a treinta");
        Assert.Equal("No encuentro el driver de AMD, y sin él no puedo hacerlo.", It(s).Text);
        s.CloseGame();
        s.Hub.Tick();
        Assert.Contains("Blur=0", File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaFact]
    public void Once_ours_run_out_Claude_can_be_asked_for_more()
    {
        using var s = Playing(claude: true);
        string read = "";
        s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering("Prueba a sentarte más lejos."); };
        Say(s, "Se ve borroso");
        while (It(s).Left!.Text == "Otra idea") Press(s, "Otra idea");
        Assert.Empty(read);
        Press(s, "Preguntar a Claude");
        s.Until(() => It(s).Text == "Prueba a sentarte más lejos." && Quiet(s));
        Assert.Contains("ya ha visto y no quiere: Sube la resolución mínima; Activa RIS al 50 %", read);
        Assert.Contains("<pregunta>\nSe ve borroso\n", read);
        Assert.Equal(1, s.Handheld.Voice.TimesOpened);
    }

    [AvaloniaFact]
    public void What_is_not_understood_is_asked_as_soon_as_Claude_is_on()
    {
        using var s = Playing();
        string read = "";
        s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering("Porque pides mucho."); };
        Say(s, "¿Por qué va a tirones?");
        Assert.Equal((0, "Hablar · Preguntar a Claude"), (s.Handheld.TimesClaude, Buttons(s)));
        s.Shot("tuning-unknown");
        Press(s, "Preguntar a Claude");
        Assert.Contains("A Anthropic le llega", It(s).Text);
        s.Shot("tuning-terms");
        s.Press(Pad.B); // thinking it over
        Assert.Equal((true, "«¿Por qué va a tirones?»"), (s.Window!.IsVisible, It(s).Title));
        Press(s, "Preguntar a Claude");
        s.Press(Pad.A);
        s.Until(() => It(s).Text == "Porque pides mucho." && Quiet(s));
        Assert.Contains("¿Por qué va a tirones?", read);
        Assert.Equal(1, s.Handheld.Voice.TimesOpened);
    }

    [AvaloniaTheory]
    [InlineData(false, 60, "Va más fluido", "Antes: 48 FPS")]
    [InlineData(false, 40, "No ha mejorado", "Antes: 48 FPS")]
    [InlineData(true, 75, "Va más fluido", "He podido subir el límite de 40 a 60.\nAntes: 40 FPS")]
    [InlineData(true, 35, "Ya no aguanta 40", "He bajado el límite a 30 para que vaya estable. Puede ser por el cambio o por la zona del juego.\nAntes: 40 FPS")]
    public void Tells_whether_it_has_helped_when_the_panel_comes_out(bool auto, double fps, string title, string text)
    {
        bool helps = fps > 48;
        using var s = Playing(auto: auto);
        Say(s, "Va a tirones");
        Assert.Equal("Al momento: RSR: no → sí", Listed(s));
        Press(s, "Aplicar");
        Assert.Equal("Hecho. RSR solo hace algo si bajas la resolución dentro del juego, a 900p o 720p en pantalla completa. Juega unos minutos, vuelve a abrirme y te digo si ha mejorado.", It(s).Text);
        s.Handheld.Mouth.Said.Clear();
        s.Press(Pad.RB); // the FPS
        s.Toggle();
        Play(s, 30);
        s.Toggle();
        Assert.True(s.Widget.OnPerformance); // too soon
        s.Toggle();
        s.Handheld.Capable = fps;
        s.Hub.Session!.Away();
        Play(s, 300);
        s.Toggle();
        Assert.Equal((true, "Lo que cambiaste: RSR: no → sí"), (s.Widget.OnAssistant, Listed(s)));
        Assert.Equal((title, helps ? "Me lo quedo · Deshacer" : "Deshacer · Me lo quedo"), (It(s).Title, Buttons(s)));
        Assert.StartsWith(text, It(s).Text);
        s.Shot($"tuning-verdict-{fps}");
        Assert.Empty(s.Handheld.Mouth.Said); // nobody has asked for it to be read

        // Whoever came for something else is not taken there again.
        s.Press(Pad.RB);
        s.Toggle();
        s.Toggle();
        Assert.True(s.Widget.OnPerformance);
        s.Press(Pad.LB, Pad.A);
        s.Until(() => Quiet(s));
        Assert.Equal(helps, s.Handheld.Amd.State.Rsr!.Value.On);
        Assert.Null(s.Hub.Saved("full").Trial);
        Assert.Equal("Hablar", Buttons(s));
    }

    [AvaloniaFact]
    public void Does_not_promise_to_tell_what_it_cannot_measure()
    {
        using var s = Playing(seconds: 170); // almost
        Say(s, "Se ve borroso");
        Press(s, "Otra idea");
        Press(s, "Aplicar");
        Assert.Equal("Hecho. No podré decirte si mejora, porque aún no sé bien cómo iba.", It(s).Text);
        s.Handheld.Allowed = Permission.Missing;
        Say(s, "Se ve borroso");
        Press(s, "Aplicar");
        Assert.EndsWith("falta el permiso para medir, que está en la pestaña FPS.", It(s).Text);
    }

    [AvaloniaFact]
    public void The_verdict_goes_with_what_has_been_measured_until_now()
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        Press(s, "Aplicar");
        s.Toggle();
        Play(s, 200);
        s.Toggle();
        Assert.Equal("No noto diferencia", It(s).Title);
        s.Toggle();
        s.Handheld.Capable = 60;
        Play(s, 600);
        s.Toggle();
        Assert.Equal("Va más fluido", It(s).Title);
        s.Handheld.OnBattery = true;
        s.Toggle();
        Play(s, 250);
        s.Toggle();
        Assert.Equal(("No puedo compararlo", "Me lo quedo · Deshacer"), (It(s).Title, Buttons(s)));
        Assert.StartsWith("Ahora juegas con batería y antes con el cargador.", It(s).Text);
        s.Shot("tuning-verdict-battery");
    }

    // --- what others do meanwhile, or the driver does not do ---

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void What_somebody_else_has_turned_off_is_turned_on_again_and_the_limit_stays(bool auto)
    {
        using var s = Playing(claude: true, auto: auto);
        int cap = auto ? 40 : 60;
        Proposes(s, """{"para":"imagen","ris":"50"}""");
        for (int i = 0; i < 2; i++)
        {
            Say(s, "Haz algo con esto");
            Assert.Equal("Al momento: RIS: no → 50 %", Listed(s));
            Press(s, "Aplicar");
            Assert.StartsWith("Hecho.", It(s).Text);
            Assert.Equal((cap, 50), Driver(s));
            if (i == 0) s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) }; // in the panel of AMD
        }
        Press(s, "Deshacer");
        Assert.Equal((cap, null), Driver(s));
    }

    [AvaloniaFact]
    public void What_somebody_else_has_turned_off_is_not_turned_on_because_of_something_else()
    {
        using var s = Playing(claude: true);
        Proposes(s, """{"para":"imagen","ris":"50"}""");
        Say(s, "Haz algo con esto");
        Press(s, "Aplicar");
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) };
        Proposes(s, """{"para":"imagen","motionBlur":"0"}""");
        Say(s, "Haz algo con esto");
        Assert.Equal("Al cerrar el juego, en config.ini: Desenfoque de movimiento: sí → no", Listed(s));
        Press(s, "No");
        foreach (var (words, cap) in new[] { ("Ponlo a sesenta", 60), ("Ponlo a cuarenta", 40), ("Ponlo a sesenta", 60) }) // the one there is, and others
        {
            Say(s, words);
            Assert.Equal((cap, null), Driver(s));
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) };
        }
        s.Press(Pad.RB);
        s.Widget.Game!.Performance.Advice.First(a => a.Advice.Driver?.Rsr is not null).ActCommand.Execute(null);
        Assert.Equal((60, null, true), (Driver(s).Cap, Driver(s).Ris, s.Handheld.Amd.State.Rsr!.Value.On));
        s.Widget.Game.Performance.PickCommand.Execute("30");
        Assert.Equal((30, null, true), (Driver(s).Cap, Driver(s).Ris, s.Handheld.Amd.State.Rsr!.Value.On));
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void Nothing_but_the_limit_moves_the_limit(bool theirs)
    {
        using var s = Playing(claude: true, auto: true);
        if (theirs)
        {
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 90) };
            Play(s, 6);
            Assert.False(s.Hub.Session!.Settled); // it has noticed
        }
        int cap = theirs ? 90 : 40;
        foreach (var what in new[] { """{"para":"imagen","ris":"50"}""", """{"para":"imagen","motionBlur":"0"}""" })
        {
            Proposes(s, what);
            Say(s, "Haz algo con esto");
            Press(s, "Aplicar");
            Assert.Equal(cap, Driver(s).Cap);
            Press(s, "Deshacer");
            Assert.Equal(("Como estaba.", cap), (It(s).Text, Driver(s).Cap));
        }
        s.Press(Pad.RB);
        s.Widget.Game!.Performance.Advice.First(a => a.Advice.Driver?.Rsr is not null).ActCommand.Execute(null);
        Assert.Equal(cap, Driver(s).Cap);
        s.Press(Pad.LB);
        Say(s, "Déjalo como estaba");
        Press(s, "Deshacer todo");
        Assert.Equal((cap, false), (Driver(s).Cap, s.Handheld.Amd.State.Rsr!.Value.On));
        Say(s, "Ponlo a sesenta");
        Assert.Equal(60, Driver(s).Cap);
    }

    [AvaloniaFact]
    public void What_the_driver_did_not_do_is_not_judged_and_can_be_tried_again()
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        s.Handheld.Amd.Changing = () => throw new DriverException("El driver de AMD no contesta.");
        Press(s, "Aplicar");
        Assert.Equal(("El driver de AMD no contesta.", false), (It(s).Text, s.Handheld.Amd.State.Rsr!.Value.On));
        s.Handheld.Amd.Changing = () => { }; // it is well again
        s.Toggle();
        Play(s, 200);
        s.Toggle();
        Assert.DoesNotContain("Lo que cambiaste", Listed(s));
        Say(s, "Va a tirones");
        Assert.Equal("Al momento: RSR: no → sí", Listed(s));
        Press(s, "Aplicar");
        Assert.Equal((true, true), (It(s).Text.StartsWith("Hecho."), s.Handheld.Amd.State.Rsr!.Value.On));
    }

    [AvaloniaTheory, InlineData(0), InlineData(1)] // nothing of it, or only a part
    public void Going_back_is_not_said_to_be_done_until_the_driver_obeys(int obeys)
    {
        using var s = Playing();
        Say(s, "Ponlo a cuarenta");
        for (int i = 0; i < 2; i++)
        {
            int left = obeys;
            s.Handheld.Amd.Changing = () => { if (left-- == 0) throw new DriverException("El driver de AMD no contesta."); };
            Press(s, "Deshacer");
            Assert.Equal(("El driver de AMD no contesta.", "Hablar · Deshacer"), (It(s).Text, Buttons(s)));
        }
        s.Handheld.Amd.Changing = () => { };
        Press(s, "Deshacer");
        Assert.Equal(("Como estaba.", new Setting(true, 60)), (It(s).Text, s.Handheld.Amd.State.Cap!.Value));
    }

    [AvaloniaFact]
    public void What_could_not_be_written_down_is_offered_again()
    {
        using var s = Playing();
        Say(s, "Ponlo a cuarenta");
        var full = Directory.CreateDirectory(Path.Combine(s.Handheld.DataFolder, "games.json.omnikami")); // as if the disk were
        Press(s, "Deshacer");
        Assert.Equal(("No ha podido ser", "Hablar · Deshacer", new Setting(true, 40)), (It(s).Title, Buttons(s), s.Handheld.Amd.State.Cap!.Value));
        full.Delete();
        Press(s, "Deshacer");
        Assert.Equal(("Como estaba.", new Setting(true, 60)), (It(s).Text, s.Handheld.Amd.State.Cap!.Value));
    }

    [AvaloniaFact]
    public void What_was_offered_for_another_moment_is_no_longer_done()
    {
        using var s = Playing();
        Say(s, "Se ve borroso");
        s.Hub.SetPlan(s.Widget.Game!.Game, new(45, Auto: false)); // from the other window
        s.Press(Pad.A);
        s.Until(() => Quiet(s));
        Assert.Equal(("Algo ha cambiado", "Hablar"), (It(s).Title, Buttons(s)));
        Assert.Equal(new(new GamePlan(45, Auto: false), s.Hub.Saved("full").ExePath), s.Hub.Saved("full"));

        Say(s, "Se ve borroso");
        s.Press(Pad.RB);
        s.Widget.Game!.Performance.PickCommand.Execute("30");
        s.Press(Pad.LB);
        Assert.Equal("¿Qué necesitas?", It(s).Title);

        // Nor can it be undone as if nothing had happened, once the game has been closed.
        Say(s, "Se ve borroso");
        Press(s, "Aplicar");
        s.Toggle();
        s.CloseGame();
        s.Hub.Tick();
        s.StartGame("Full");
        s.Toggle();
        Assert.Equal("¿Qué necesitas?", It(s).Title);
        Say(s, "Ponlo a cuarenta");
        s.CloseGame();
        Assert.Equal("Activar", It(s).Main.Text);
    }

    [AvaloniaFact]
    public void With_nothing_left_to_change_it_says_what_is_the_matter()
    {
        using var s = Playing();
        s.Hub.SetPlan(s.Widget.Game!.Game, new(40, Auto: false));
        Say(s, "Va a tirones");
        Assert.Equal(("No me queda nada que cambiar desde aquí. Lo que frena es la gráfica: bajar resolución o calidad sí ayuda.", "Hablar · Preguntar a Claude"), (It(s).Text, Buttons(s)));
    }

    [AvaloniaFact]
    public void With_nothing_left_to_change_Claude_is_asked_at_once_if_it_is_on()
    {
        using var s = Playing(claude: true);
        s.Hub.SetPlan(s.Widget.Game!.Game, new(40, Auto: false));
        s.Handheld.ClaudeWrites = _ => DemoHandheld.Answering("Baja la resolución en el juego.");
        Say(s, "Va a tirones");
        Assert.Equal("Baja la resolución en el juego.", It(s).Text);
    }

    [AvaloniaFact]
    public void Everything_that_would_change_is_seen_without_moving_anything()
    {
        // As many as there can be, with the longest names.
        using var s = Playing(claude: true, game: new("own", file => file != "game.json" ? null : """
            {"id":"own","name":"Own","steamAppId":1,"exe":"Full.exe","antiCheat":"none","settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
              "frameCap":{"key":"Video/Limit","values":["30","60","120"]},"dynamicFps":{"key":"Video/Dynamic","values":["0","1"],"on":"1","off":"0"},
              "frameGeneration":{"key":"Video/Frames","values":["0","1"],"on":"1","off":"0"},"motionBlur":{"key":"Video/Blur","values":["0","1"],"on":"1","off":"0"},
              "drawDistance":{"key":"Video/Far","values":["LOWEST","VERY_HIGH"]}}}}
            """));
        File.WriteAllText(s.SettingsPath, "[Video]\nLimit=60\nDynamic=0\nFrames=1\nBlur=1\nFar=VERY_HIGH\n");
        const string all = """ "para":"fluidez","limite":"40","rsr":"sí","frameGeneration":"0","motionBlur":"0","drawDistance":"LOWEST" """;
        Proposes(s, "{" + all + "}", "Con el límite a cuarenta irá estable, y con menos distancia la gráfica respira. A cambio se verá algo menos fino, aunque casi no lo notarás.");
        Say(s, "Quiero que vaya fluido aunque se vea un poco peor, que en este sitio no hay quien juegue y ya estoy cansado");
        s.Shot("tuning-long");
        Assert.Equal(Proposals.AtMost, It(s).Changes.Sum(c => c.What.Split('\n').Length));
        var card = s.Window!.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("card") && b.IsEffectivelyVisible);
        double Y(Visual v, double at) => v.TranslatePoint(new(0, at), s.Window!)!.Value.Y;
        Assert.True(Y(card, card.Bounds.Height) < Y(s.Focused!, 0));
        Assert.Contains("RSR solo hace algo si", It(s).Text); // which Claude may have forgotten

        Proposes(s, """{"ris":"50",""" + all + "}");
        Say(s, "Haz todo lo que puedas");
        Assert.Contains("demasiados cambios", It(s).Text);
    }
}
