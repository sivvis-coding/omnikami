using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Games;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>Changing the open game by talking.</summary>
public class TuningTests
{
    private const string Original = "[Video]\nBlur=1\nScale=25\n";

    private const string At60 = "[Video]\nLimit=60\nDynamic=0\n";
    private static readonly GameFolder Without40 = new("own", file => file != "game.json" ? null : """
        {"id":"own","name":"Own","steamAppId":1,"exe":"Full.exe","antiCheat":"none","settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
          "frameCap":{"key":"Video/Limit","values":["30","60","120"]},"dynamicFps":{"key":"Video/Dynamic","values":["0","1"],"on":"1","off":"0"}}}}
        """);

    /// <summary>On its tab, beside a game that has been going for a while.</summary>
    private static Stage Playing(double seconds = 210, GameFolder? game = null, bool driver = true, bool auto = false)
    {
        var s = new Stage(game is null ? null : [game]);
        if (!driver) s.Handheld.Driver = null;
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Folder?.EndsWith("Full") == true), new(60, Auto: auto)); // the pretend game cannot hold them, so it would be lowered to 40
        s.StartGame("Full");
        Play(s, seconds);
        s.ShowWidget();
        s.Window!.Height = 720; // the screen of the handheld
        s.Press(Pad.LB);
        return s;
    }

    private static void Play(Stage s, double seconds) { foreach (var f in s.Handheld.Play(seconds)) s.Hub.Session!.Add(f); }
    private static AssistantModel It(Stage s) => s.Widget.Assistant;
    private static bool Quiet(Stage s) => !s.Widget.Hearing && It(s) is { Talking: false, Main.Text: not "Callar" };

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

    /// <summary>What there is to choose. The voice, which is with every answer, aside.</summary>
    private static string Buttons(Stage s) => string.Join(" · ", new[] { It(s).Main, It(s).Left, It(s).Right }.OfType<Choice>().Select(c => c.Text).Where(t => t != "Cambiar de voz"));
    private static string Listed(Stage s) => string.Join(" / ", It(s).Changes.Select(c => $"{c.When}: {c.What.Replace("\n", ", ")}"));
    private static (int Cap, int? Ris) Driver(Stage s) => (s.Handheld.Amd.State.Cap!.Value.Value, s.Handheld.Amd.State.Ris is { On: true } ris ? ris.Value : null);
    /// <summary>A change that somebody has thought of, for the player to say yes or no. Not all of them can be asked for in a few words.</summary>
    private static void Offer(Stage s, string what)
    {
        var (it, game) = (It(s), s.Widget.Game!.Game);
        var now = s.Hub.SituationOf(game, _ => { });
        _ = it.Tell(it.Tuning.Agree(game, "«Haz algo con esto»", "Te lo dejo mejor.", Proposals.Read(JsonSerializer.Deserialize<Dictionary<string, string>>(what)!, now)!, now));
        s.Until(() => Quiet(s));
    }

    [AvaloniaFact]
    public void A_limit_is_put_at_once()
    {
        using var s = Playing();
        s.Shot("tuning-start");
        Say(s, "Ponlo a cuarenta.");
        Assert.Equal(("«Ponlo a cuarenta.»", "Límite a 40.", "Hablar · Deshacer"), (It(s).Title, It(s).Text, Buttons(s)));
        Assert.Equal(new Setting(true, 40), s.Handheld.Amd.State.Cap);
        Assert.Equal(["Límite a 40."], s.Handheld.Mouth.Said);
        Assert.EndsWith("Límite a 40.", s.Hub.Told.Last()); // it goes with whatever is noted as wrong after this
        s.Press(Pad.RB);
        Assert.Equal("40", s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("chosen") && b.Content is "30" or "40" or "60" && b.IsEffectivelyVisible).Content); // and the other tab shows it
        s.Press(Pad.LB);
        Press(s, "Deshacer");
        Assert.Equal(("Vuelve a estar como antes.", "Hablar"), (It(s).Text, Buttons(s)));
        Assert.Equal(new Setting(true, 60), s.Handheld.Amd.State.Cap);
        Say(s, "Sin límite");
        Assert.False(s.Handheld.Amd.State.Cap!.Value.On);
    }

    [AvaloniaFact]
    public void Understands_all_that_it_suggests()
    {
        using var s = Playing();
        var suggested = It(s).Text;
        Say(s, "Baja las sombras");
        var phrases = Regex.Matches(suggested + It(s).Text, "«(.+?)»").Select(p => p.Groups[1].Value).ToArray();
        Assert.Equal(8, phrases.Length);
        Assert.All(phrases, p => Assert.NotNull(Orders.Understand(p)));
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
        foreach (var words in new[] { "Ponlo a cuarenta", "Límite a cuarenta" }) // the second time it is the one that there should be already
        {
            Say(s, words);
            Assert.Equal(($"«{words}»", "El driver de AMD no contesta."), (It(s).Title, It(s).Text));
        }
    }

    [AvaloniaFact]
    public void Says_what_the_game_needs_for_a_limit_that_it_does_not_have()
    {
        using var s = Playing(game: Without40);
        File.WriteAllText(s.SettingsPath, At60);
        Say(s, "Ponlo a cuarenta");
        Assert.Contains("cámara lenta", It(s).Text);
        Assert.Equal(("Al momento: Límite de FPS: 60 → 40 / Al cerrar el juego, en Full/config.ini: Velocidad correcta a cualquier FPS: no → sí", "Aplicar · No"), (Listed(s), Buttons(s)));
        Assert.Equal(new Setting(true, 60), s.Handheld.Amd.State.Cap); // not without knowing that
        Say(s, "Sin límite");
        Assert.Equal("¿Sin límite de FPS? El propio juego tiene otro límite, y ese no cambia hasta que lo cierres.", It(s).Text);
        Say(s, "Ponlo a treinta");
        Assert.Equal("¿Límite a 30? El propio juego tiene otro límite, y ese no cambia hasta que lo cierres.", It(s).Text);
        Press(s, "Aplicar");
        Assert.Equal("Hecho. Lo que falta, en cuanto cierres el juego. El propio juego tiene otro límite, y ese no cambia hasta que lo cierres.", It(s).Text);
        s.CloseGame();
        s.Hub.Tick();
        Assert.Equal(At60.Replace("60", "30"), File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaFact]
    public void Offers_an_idea_at_a_time_and_does_the_one_that_is_wanted()
    {
        using var s = Playing();
        Say(s, "Se ve borroso");
        Assert.Equal("Sube la resolución mínima. Baja demasiado. Está por probar en esta consola.", It(s).Text);
        Assert.Equal(("Al cerrar el juego, en Full/config.ini: Resolución mínima: 25 % → 67 %", "Aplicar · Otra idea · No"), (Listed(s), Buttons(s)));
        s.Shot("tuning-idea");
        Press(s, "Otra idea");
        Assert.Equal("Al momento: Nitidez del driver (RIS): no → 50 %", Listed(s)); // the mod is not something to do from here
        while (It(s).Left?.Text == "Otra idea") Press(s, "Otra idea");
        Assert.Equal("Aplicar · No", Buttons(s));
        Assert.Equal(new(new GamePlan(60, Auto: false), s.Hub.Saved("full").ExePath), s.Hub.Saved("full"));

        Say(s, "Se ve borroso");
        Press(s, "Aplicar");
        Assert.Equal(("Vale. Lo cambio en cuanto cierres el juego. La próxima vez que juegues, ábreme a los pocos minutos y te enseño el antes y el después.", "Hablar · Deshacer"), (It(s).Text, Buttons(s)));
        Assert.Equal(Original, File.ReadAllText(s.SettingsPath));
        s.CloseGame();
        s.Hub.Tick();
        Assert.Contains("Scale=67", File.ReadAllText(s.SettingsPath));
    }

    [AvaloniaFact]
    public void Pressing_no_changes_nothing()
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
    public void Without_a_driver_it_says_so_and_does_the_rest()
    {
        using var s = Playing(driver: false);
        Offer(s, """{"limite":"40","motionBlur":"0"}""");
        Press(s, "Aplicar");
        Assert.Equal("No encuentro el driver de AMD, y sin él no puedo hacerlo. Si tu gráfica es de AMD, reinstálalo. Los gráficos del juego sí los cambio, en cuanto lo cierres.", It(s).Text);
        Say(s, "Ponlo a treinta");
        Assert.Equal("No encuentro el driver de AMD, y sin él no puedo hacerlo. Si tu gráfica es de AMD, reinstálalo.", It(s).Text);
        s.CloseGame();
        s.Hub.Tick();
        Assert.Contains("Blur=0", File.ReadAllText(s.SettingsPath));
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
        Assert.Equal("Al momento: Escalador del driver (RSR): no → sí", Listed(s));
        Press(s, "Aplicar");
        Assert.Equal("Hecho. RSR solo hace algo si bajas la resolución dentro del juego, a 900p o 720p en pantalla completa. Juega unos minutos, vuelve a abrirme y te enseño el antes y el después.", It(s).Text);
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
        Assert.Equal((true, "Lo que he cambiado: Escalador del driver (RSR): no → sí"), (s.Widget.OnAssistant, Listed(s)));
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
        Assert.Equal(helps ? "Vale, se queda así." : "Vuelve a estar como antes de ese cambio.", It(s).Text);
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
        Assert.Equal("Hecho. Aún no sé bien cómo iba, así que no podré compararlo: juega un rato y, si no te convence, dime «déjalo como estaba».", It(s).Text);
        s.Handheld.Allowed = Permission.Missing;
        Say(s, "Se ve borroso");
        Press(s, "Aplicar");
        Assert.EndsWith("No podré decirte si mejora. Me falta el permiso de Windows para medir. Me lo das en la ventana entera, en Rendimiento.", It(s).Text);
    }

    [AvaloniaTheory]
    [InlineData(210, false, "La próxima vez que juegues, ábreme a los pocos minutos y te enseño el antes y el después.")] // both together
    [InlineData(0, false, "No podré decirte si mejora: hay otro cambio esperando y no sabría cuál de los dos ha sido.")]
    [InlineData(0, true, "No podré decirte si mejora: hay otro cambio esperando y no sabría cuál de los dos ha sido.")]
    public void With_something_else_waiting_it_says_when_it_will_tell_or_that_it_cannot(double measured, bool goingBack, string promise)
    {
        using var s = Playing(seconds: measured);
        Offer(s, """{"para":"imagen","motionBlur":"0"}""");
        Press(s, "Aplicar");
        if (goingBack)
        {
            s.CloseGame();
            s.Hub.Tick();
            s.StartGame("Full");
            s.Hub.Undo(s.Hub.Active!);
        }
        Play(s, 210);
        Offer(s, goingBack ? """{"para":"fluidez","renderScaleMin":"50"}""" : """{"para":"fluidez","ris":"50"}""");
        Press(s, "Aplicar");
        Assert.EndsWith(promise, It(s).Text);
    }

    [AvaloniaFact]
    public void Generated_frames_are_for_the_player_to_judge()
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        Press(s, "Otra idea");
        Assert.Equal("Al momento: Fotogramas del driver (AFMF): no → sí", Listed(s));
        Press(s, "Aplicar");
        Assert.Equal("Hecho. Esto no lo sé medir: juega un rato y, si no te convence, dime «déjalo como estaba».", It(s).Text);
    }

    [AvaloniaTheory]
    [InlineData(Permission.Granted, "Midiendo…", "Aún no he medido cómo va: juega un minuto y pídemelo otra vez.")]
    [InlineData(Permission.Missing, "Sin medir", "Me falta el permiso de Windows para medir. Me lo das en la ventana entera, en Rendimiento.")]
    [InlineData(Permission.NeedsSignOut, "Sin medir", "Permiso concedido. Cierra la sesión de Windows y vuelve a entrar para empezar a medir.")]
    public void Whoever_wants_help_is_told_why_nothing_has_been_measured(Permission allowed, string headline, string why)
    {
        using var s = Playing(seconds: 0);
        s.Handheld.Allowed = allowed;
        s.Press(Pad.RB);
        s.Toggle();
        s.Toggle();
        var how = s.Widget.Game!.Performance;
        Assert.Equal((headline, allowed == Permission.Granted ? "Vuelve al juego y dame unos segundos de partida." : why), (how.Headline, how.Detail));
        s.Shot($"tuning-{allowed}");
        s.Press(Pad.LB);
        Say(s, "Va a tirones");
        Assert.Equal($"No me queda nada que cambiar desde aquí. {why}", It(s).Text);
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

    [AvaloniaFact]
    public void What_was_measured_without_the_change_says_nothing_about_it()
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        Press(s, "Aplicar");
        s.Toggle();
        foreach (var (on, minutes) in new[] { (true, 4), (false, 10), (true, 2) }) // to see the difference, in the panel of AMD
        {
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Rsr = new(on, 80) };
            s.Handheld.Capable = on ? 60 : 48;
            Play(s, minutes * 60);
        }
        s.Toggle();
        Assert.Equal("Va más fluido", It(s).Title);
    }

    [AvaloniaFact]
    public void What_may_be_chance_is_told_again_once_it_is_sure()
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        Press(s, "Aplicar");
        s.Toggle();
        Play(s, 100);
        s.Handheld.Capable = 60; // from here on
        Play(s, 100);
        s.Toggle();
        Assert.Equal((true, "Puede que vaya mejor", "Me lo quedo · Deshacer"), (s.Widget.OnAssistant, It(s).Title, Buttons(s)));
        Assert.StartsWith("De un minuto a otro cambia tanto que puede ser casualidad. Juega un rato más y vuelve a abrirme.\nAntes: 48 FPS", It(s).Text);
        s.Shot("tuning-verdict-perhaps");
        foreach (var (seconds, title) in new[] { (30, "Puede que vaya mejor"), (600, "Va más fluido"), (30, "Va más fluido") })
        {
            if (seconds == 600) // with something else to read in between
            {
                s.CloseGame();
                s.Hub.Tick();
                s.Press(Pad.LB);
                Say(s, "¿Qué es el RIS?");
                s.StartGame("Full");
            }
            s.Press(Pad.RB); // the FPS
            s.Toggle();
            Play(s, seconds);
            s.Toggle();
            Assert.Equal((title, seconds == 600), (It(s).Title, s.Widget.OnAssistant)); // there only to hear something new
        }
    }

    [AvaloniaFact]
    public void What_the_player_already_knows_does_not_bring_them_back_to_this_tab()
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        Press(s, "Aplicar");
        var seen = new List<(string Title, bool There)>();
        foreach (var (seconds, fps) in new[] { (200, 60d), (60, 30d), (1500, 60d) })
        {
            s.Toggle();
            s.Handheld.Capable = fps;
            Play(s, seconds);
            s.Toggle();
            seen.Add((It(s).Title, s.Widget.OnAssistant));
            s.Press(Pad.RB); // back to the FPS
        }
        Assert.Equal([("Va más fluido", true), ("Puede que vaya mejor", false), ("Va más fluido", false)], seen);
    }

    [AvaloniaFact]
    public void What_could_not_be_compared_is_told_as_soon_as_it_can()
    {
        using var s = Playing();
        s.Handheld.Capable = 60;
        Say(s, "Va a tirones");
        Press(s, "Aplicar"); // "Juega unos minutos, vuelve a abrirme y te enseño el antes y el después."
        var seen = new List<(string Title, bool There)>();
        foreach (bool battery in new[] { true, false })
        {
            s.Toggle();
            s.Handheld.OnBattery = battery;
            Play(s, 250);
            s.Toggle();
            seen.Add((It(s).Title, s.Widget.OnAssistant));
            s.Press(Pad.RB); // back to the FPS
        }
        Assert.Equal([("No puedo compararlo", true), ("Va más fluido", true)], seen);
    }

    [AvaloniaFact]
    public void That_it_can_no_longer_be_compared_is_no_news()
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        Press(s, "Aplicar");
        s.Toggle();
        Play(s, 100);
        s.Handheld.Capable = 60;
        Play(s, 100);
        s.Toggle();
        Assert.Equal(("Puede que vaya mejor", true), (It(s).Title, s.Widget.OnAssistant));
        s.Press(Pad.RB); // back to the FPS
        s.Toggle();
        s.Handheld.OnBattery = true;
        Play(s, 250);
        s.Toggle();
        Assert.Equal(("No puedo compararlo", false), (It(s).Title, s.Widget.OnAssistant));
    }

    [AvaloniaFact]
    public void Each_change_is_told_about()
    {
        using var s = Playing();
        foreach (var (ris, fps) in new[] { (50, 54), (60, 60) })
        {
            Offer(s, $$"""{"para":"fluidez","ris":"{{ris}}"}""");
            Press(s, "Aplicar");
            s.Press(Pad.RB); // the FPS
            s.Toggle();
            s.Handheld.Capable = fps;
            Play(s, 300);
            s.Toggle();
            Assert.Equal((true, "Va más fluido"), (s.Widget.OnAssistant, It(s).Title));
            Press(s, "Me lo quedo");
        }
    }

    [AvaloniaFact]
    public void The_verdict_waits_for_the_player()
    {
        using var s = Playing();
        void Later(Action meanwhile)
        {
            s.Toggle();
            s.CloseGame();
            s.Hub.Tick();
            s.Toggle();
            Assert.Equal("¿Qué necesitas?", It(s).Title); // without the game there is nothing to decide
            meanwhile();
            s.Toggle();
            s.StartGame("Full");
            Play(s, 200);
            s.Toggle();
        }
        Say(s, "Va a tirones");
        Press(s, "Aplicar");
        for (int i = 0; i < 2; i++)
        {
            Later(() => { });
            Assert.Equal(("No noto diferencia", "Deshacer · Me lo quedo"), (It(s).Title, Buttons(s)));
        }
        Later(() => { Say(s, "Ponlo a cuarenta"); Assert.Equal("Para cambiar algo, abre antes el juego.", It(s).Text); });
        Assert.Equal("No noto diferencia", It(s).Title); // the game is there now
        s.CloseGame();
        s.Hub.Tick();
        s.StartGame("Full"); // with the panel out, so it has not told again
        Play(s, 200);
        Say(s, "Baja las sombras");
        s.Toggle();
        s.Toggle();
        Assert.Equal("«Baja las sombras»", It(s).Title); // they are reading something else
    }

    [AvaloniaFact]
    public void What_the_game_has_changed_goes_back_once_it_is_closed_again()
    {
        using var s = Playing();
        Offer(s, """{"para":"fluidez","motionBlur":"0"}""");
        Press(s, "Aplicar");
        s.Toggle();
        s.CloseGame();
        s.Hub.Tick();
        Assert.Contains("Blur=0", File.ReadAllText(s.SettingsPath));
        s.StartGame("Full");
        Play(s, 200);
        s.Toggle();
        Assert.Equal(("No noto diferencia", "Lo que he cambiado: Desenfoque de movimiento: sí → no"), (It(s).Title, Listed(s)));
        Press(s, "Deshacer");
        Assert.Equal("Vuelve a estar como antes de ese cambio. Los gráficos del juego, en cuanto lo cierres.", It(s).Text);
        s.CloseGame();
        s.Hub.Tick();
        Assert.Equal(Original, File.ReadAllText(s.SettingsPath));
    }

    // --- what others do meanwhile, or the driver does not do ---

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void What_somebody_else_has_turned_off_is_turned_on_again_and_the_limit_stays(bool auto)
    {
        using var s = Playing(auto: auto);
        int cap = auto ? 40 : 60;
        for (int i = 0; i < 2; i++)
        {
            Offer(s, """{"para":"imagen","ris":"50"}""");
            Assert.Equal("Al momento: Nitidez del driver (RIS): no → 50 %", Listed(s));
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
        using var s = Playing();
        Offer(s, """{"para":"imagen","ris":"50"}""");
        Press(s, "Aplicar");
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) };
        Offer(s, """{"para":"imagen","motionBlur":"0"}""");
        Assert.Equal("Al cerrar el juego, en Full/config.ini: Desenfoque de movimiento: sí → no", Listed(s));
        Press(s, "No");
        foreach (var (words, cap) in new[] { ("Ponlo a sesenta", 60), ("Ponlo a cuarenta", 40), ("Ponlo a sesenta", 60) }) // the one there is, and others
        {
            Say(s, words);
            Assert.Equal((cap, null), Driver(s));
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) };
        }
    }

    [AvaloniaFact]
    public void What_is_turned_off_with_the_question_on_the_screen_is_not_turned_on_by_saying_yes()
    {
        using var s = Playing();
        Offer(s, """{"para":"imagen","ris":"50"}""");
        Press(s, "Aplicar");
        Offer(s, """{"para":"fluidez","limite":"40"}""");
        Assert.Equal("Al momento: Límite de FPS: 60 → 40", Listed(s));
        s.Toggle();
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) }; // in the panel of AMD
        s.Toggle();
        Press(s, "Aplicar");
        Assert.Equal((new Setting(true, 40), new Setting(false, 50)), (s.Handheld.Amd.State.Cap!.Value, s.Handheld.Amd.State.Ris!.Value));
        s.CloseGame();
        s.Hub.Tick();
        s.StartGame("Full");
        Assert.False(s.Handheld.Amd.State.Ris!.Value.On); // nor the next time
    }

    [AvaloniaFact]
    public void What_was_a_good_idea_is_not_done_if_it_no_longer_is()
    {
        using var s = Playing(game: new("own", file => file != "game.json" ? null : """
            {"id":"own","name":"Own","steamAppId":1,"exe":"Full.exe","antiCheat":"none","settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
              "upscaler":{"key":"Video/Up","values":["0","1"],"on":"1","off":"0"}}}}
            """));
        File.WriteAllText(s.SettingsPath, "[Video]\nUp=0\n");
        Offer(s, """{"upscaler":"1"}""");
        Assert.Equal("Al cerrar el juego, en Full/config.ini: Escalador del juego: no → sí", Listed(s));
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Rsr = new(true, 80) }; // in the panel of AMD, with this on the screen
        Press(s, "Aplicar");
        Assert.Equal(("Algo ha cambiado", "Ya no es buena idea, así que no he tocado nada. El juego ya escala la imagen, y lo hace mejor. Escalarla dos veces la emborrona.", "Hablar"),
            (It(s).Title, It(s).Text, Buttons(s)));
        Assert.Null(s.Hub.Saved("own").Later);
    }

    [AvaloniaFact]
    public void What_somebody_else_has_turned_off_is_not_turned_on_by_what_is_picked_on_the_FPS_tab()
    {
        using var s = Playing();
        foreach (int cap in new[] { 60, 30 })
        {
            Offer(s, """{"para":"imagen","ris":"50"}""");
            Press(s, "Aplicar");
            Assert.Equal((60, 50), Driver(s));
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Ris = new(false, 50) };
            s.Press(Pad.RB);
            var how = s.Widget.Game!.Performance;
            if (cap == 60) how.Advice.First(a => a.Advice.Driver?.Rsr is not null).ActCommand.Execute(null); else how.PickCommand.Execute("30");
            Assert.Equal((cap, null, true), (Driver(s).Cap, Driver(s).Ris, s.Handheld.Amd.State.Rsr!.Value.On));
            s.Press(Pad.LB);
        }
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void Nothing_but_the_limit_moves_the_limit(bool theirs)
    {
        using var s = Playing(auto: true);
        if (theirs)
        {
            s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 90) };
            Play(s, 6);
            Assert.False(s.Hub.Session!.Limits); // it has noticed
        }
        int cap = theirs ? 90 : 40;
        foreach (var what in new[] { """{"para":"imagen","ris":"50"}""", """{"para":"imagen","motionBlur":"0"}""" })
        {
            Offer(s, what);
            Press(s, "Aplicar");
            Assert.Equal(cap, Driver(s).Cap);
            Assert.EndsWith(theirs ? "Mientras el límite de FPS no lo lleve yo, no puedo saber si algo mejora. Elige los FPS otra vez." : "te enseño el antes y el después.", It(s).Text);
            Press(s, "Deshacer");
            Assert.Equal(("Vuelve a estar como antes.", cap), (It(s).Text, Driver(s).Cap));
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
        Assert.DoesNotContain("Lo que he cambiado", Listed(s));
        Say(s, "Va a tirones");
        Assert.Equal("Al momento: Escalador del driver (RSR): no → sí", Listed(s));
        Press(s, "Aplicar");
        Assert.Equal((true, true), (It(s).Text.StartsWith("Hecho."), s.Handheld.Amd.State.Rsr!.Value.On));
        s.Toggle();
        Play(s, 200);
        s.Toggle();
        Assert.DoesNotContain("Lo que he cambiado", Listed(s)); // the first time it was not done, and since then nothing had been measured with our limit
    }

    [AvaloniaFact]
    public void What_needs_no_driver_is_promised_although_the_driver_has_failed()
    {
        using var s = Playing();
        s.Handheld.Amd.Changing = () => throw new DriverException("El driver de AMD no contesta.");
        Say(s, "Ponlo a cuarenta");
        Assert.Equal("El driver de AMD no contesta.", It(s).Text);
        Offer(s, """{"para":"imagen","motionBlur":"0"}""");
        Press(s, "Aplicar");
        Assert.StartsWith("Vale. Lo cambio en cuanto cierres el juego.", It(s).Text);
    }

    [AvaloniaFact]
    public void And_that_is_heard_although_the_technical_detail_is_not()
    {
        using var s = Playing();
        s.Handheld.Amd.Changing = () => throw new DriverException("El driver de AMD no contesta. Reinicia la consola. Detalle técnico: ADLX 5.");
        Offer(s, """{"para":"imagen","ris":"50","motionBlur":"0"}""");
        s.Handheld.Mouth.Said.Clear();
        Press(s, "Aplicar");
        Assert.Contains("Los gráficos del juego sí los cambio, en cuanto lo cierres.", It(s).Text);
        Assert.Contains(s.Handheld.Mouth.Said, t => t.Contains("en cuanto lo cierres"));
        Assert.DoesNotContain(s.Handheld.Mouth.Said, t => t.Contains("ADLX"));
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
        Assert.Equal(("Vuelve a estar como antes.", new Setting(true, 60)), (It(s).Text, s.Handheld.Amd.State.Cap!.Value));
    }

    [AvaloniaFact]
    public void What_could_not_be_written_down_is_offered_again()
    {
        using var s = Playing();
        Say(s, "Ponlo a cuarenta");
        var full = Directory.CreateDirectory(Path.Combine(s.Handheld.DataFolder, "games.json.omnikami")); // as if the disk were
        s.Handheld.Mouth.Said.Clear();
        Press(s, "Deshacer");
        Assert.Equal(("No ha podido ser", "Hablar · Deshacer", new Setting(true, 40)), (It(s).Title, Buttons(s), s.Handheld.Amd.State.Cap!.Value));
        Assert.Contains("Detalle técnico: ", It(s).Text);
        Assert.Equal("Windows no me deja hacerlo.", Assert.Single(s.Handheld.Mouth.Said));
        full.Delete();
        Press(s, "Deshacer");
        Assert.Equal(("Vuelve a estar como antes.", new Setting(true, 60)), (It(s).Text, s.Handheld.Amd.State.Cap!.Value));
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
        Assert.Equal(("¿Qué necesitas?", "Hablar"), (It(s).Title, It(s).Main.Text));
    }

    [AvaloniaTheory, InlineData("Déjalo como estaba", "Deshacer todo · No"), InlineData(null, "Deshacer · Me lo quedo")]
    public void A_page_about_how_the_game_was_goes_away_when_that_changes(string? asked, string offered)
    {
        using var s = Playing();
        Say(s, "Va a tirones");
        Press(s, "Aplicar");
        if (asked is not null) Say(s, asked); else { s.Toggle(); Play(s, 210); s.Toggle(); } // and it has not helped
        Assert.Equal(offered, Buttons(s));
        s.Hub.SetPlan(s.Widget.Game!.Game, new(45, Auto: false)); // from the other window
        s.Press(Pad.RB, Pad.LB);
        Assert.Equal("¿Qué necesitas?", It(s).Title);
    }

    [AvaloniaFact]
    public void With_nothing_left_to_change_it_says_what_is_the_matter()
    {
        using var s = Playing();
        s.Hub.SetPlan(s.Widget.Game!.Game, new(40, Auto: false));
        Say(s, "Va a tirones");
        Assert.Equal(("No me queda nada que cambiar desde aquí. Lo que frena es la gráfica: bajar resolución o calidad sí ayuda.", "Hablar"), (It(s).Text, Buttons(s)));
        for (Say(s, "Se ve borroso"); It(s).Main.Text == "Aplicar"; Say(s, "Se ve borroso")) Press(s, "Aplicar");
        Assert.EndsWith(" En la pestaña FPS, pulsa «Se ve borroso» y verás más ideas.", It(s).Text); // there is a mod
    }

    [AvaloniaFact]
    public void Everything_that_would_change_is_seen_without_moving_anything()
    {
        // As many as there can be, with the longest names.
        using var s = Playing(game: new("own", file => file != "game.json" ? null : """
            {"id":"own","name":"Own","steamAppId":1,"exe":"Full.exe","antiCheat":"none","settings":{"path":"%LOCALAPPDATA%/Full/config.ini","format":"ini","options":{
              "frameCap":{"key":"Video/Limit","values":["30","60","120"]},"dynamicFps":{"key":"Video/Dynamic","values":["0","1"],"on":"1","off":"0"},
              "frameGeneration":{"key":"Video/Frames","values":["0","1"],"on":"1","off":"0"},"motionBlur":{"key":"Video/Blur","values":["0","1"],"on":"1","off":"0"},
              "drawDistance":{"key":"Video/Far","values":["LOWEST","VERY_HIGH"]}}}}
            """));
        File.WriteAllText(s.SettingsPath, "[Video]\nLimit=60\nDynamic=0\nFrames=1\nBlur=1\nFar=VERY_HIGH\n");
        const string all = """ "para":"fluidez","limite":"40","rsr":"sí","frameGeneration":"0","motionBlur":"0","drawDistance":"LOWEST" """;
        Offer(s, "{" + all + "}");
        s.Shot("tuning-long");
        Assert.Equal(Proposals.AtMost, It(s).Changes.Sum(c => c.What.Split('\n').Length));
        var card = s.Window!.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("card") && b.IsEffectivelyVisible);
        Assert.True(On(s, card, card.Bounds.Height) < On(s, s.Focused!));
    }

    [AvaloniaFact]
    public void What_may_go_wrong_is_seen_before_saying_yes()
    {
        using var s = Playing(game: Without40);
        File.WriteAllText(s.SettingsPath, At60);
        Say(s, "Ponlo a cuarenta");
        s.Shot("tuning-mind");
        Assert.True(Below(s, "cámara lenta") < On(s, s.Focused!));
    }

    /// <summary>How far down on the screen it is, or a point of it.</summary>
    private static double On(Stage s, Visual it, double at = 0) => it.TranslatePoint(new(0, at), s.Window!)!.Value.Y;

    /// <summary>Where the text ends on the screen, or some words of it.</summary>
    private static double Below(Stage s, string? words = null)
    {
        var text = s.Window!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == It(s).Text);
        return On(s, text, words is null ? text.Bounds.Height : text.TextLayout.HitTestTextPosition(It(s).Text.IndexOf(words)).Bottom);
    }
}
