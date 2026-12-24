using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

public class AssistantTests
{
    private const string Answer = "Va a tirones porque pides sesenta. Ponle el límite a cuarenta y ya verás.";

    /// <summary>On its tab, beside a game.</summary>
    private static Stage There(bool on = true, bool game = true)
    {
        var s = new Stage();
        s.Handheld.Voice.Says = "¿Por qué va a tirones?";
        s.Handheld.ClaudeWrites = _ => DemoHandheld.Answering(Answer);
        if (game) s.StartGame("Full");
        s.ShowWidget();
        s.Press(Pad.LB);
        if (on) TurnOn(s);
        return s;
    }

    private static void TurnOn(Stage s)
    {
        ToTerms(s);
        s.Press(Pad.A);
        s.Until(() => It(s).Right?.Text == "Apagar Claude");
    }
    /// <summary>Beside a game there is something to do without Claude, so they are not the first thing.</summary>
    private static void ToTerms(Stage s)
    {
        if (It(s).Main.Text == "Activar") return;
        if (s.Focused!.Name != "MainButton") s.Press(Pad.RB, Pad.LB);
        s.Press(Pad.Down, Pad.Right, Pad.A);
    }
    private static AssistantModel It(Stage s) => s.Widget.Assistant;
    private static bool Answered(Stage s) => It(s) is { Awake: false, Left.Text: "Repetir", Main.Text: not "Callar" };

    [AvaloniaFact]
    public void Does_nothing_until_the_player_says_so_knowing_what_is_sent()
    {
        using var s = There(on: false);
        ToTerms(s);
        foreach (var what in new[] { "A Anthropic le llega", "Gasta de tu plan", "lo que habláis", "gráficos, driver, mods", "ideas que ya has visto", "tu correo" }) Assert.Contains(what, It(s).Text);
        Assert.Equal((0, 0), (s.Handheld.Claudes, s.Handheld.Voice.TimesOpened));
        s.Shot("assistant-off");
        TurnOn(s);
        Assert.Equal((0, 0), (s.Handheld.Claudes, s.Handheld.Voice.TimesOpened)); // nor then, until there is a question
        s.Press(Pad.Down, Pad.Right, Pad.A);
        Assert.Equal("Preguntar a Claude", It(s).Right!.Text);
    }

    [AvaloniaFact]
    public void Whoever_agreed_to_send_less_is_asked_again()
    {
        using var s = new Stage();
        File.WriteAllText(Path.Combine(s.Handheld.DataFolder, "assistant.json"), """{"On":true,"Voice":"Laura","Apart":true}"""); // as v0.1.4 left it
        s.StartGame("Full");
        s.ShowWidget();
        s.Press(Pad.LB);
        Assert.Equal(("Voz: Laura", "Preguntar a Claude"), (It(s).Left!.Text, It(s).Right!.Text));
        ToTerms(s);
        Assert.Equal("Activar", It(s).Main.Text);
        Assert.Equal(0, s.Handheld.Claudes);
    }

    [AvaloniaFact]
    public void Is_asked_out_loud_and_answers_out_loud()
    {
        using var s = There();
        string read = "";
        s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering(Answer); };
        using var understand = new ManualResetEventSlim();
        s.Handheld.Voice.Thinking = understand.Wait;
        s.Press(Pad.A);
        s.Until(() => s.Handheld.Claudes == 1 && s.Voice.Title == "Te escucho"); // it wakes up meanwhile
        understand.Set();
        s.Until(() => It(s).Talking);
        Assert.Equal(("«¿Por qué va a tirones?»", "Callar"), (It(s).Title, It(s).Main.Text));
        s.Until(() => Answered(s));
        Assert.Equal(Answer, It(s).Text);
        Assert.Equal(["Va a tirones porque pides sesenta.", "Ponle el límite a cuarenta y ya verás."], s.Handheld.Mouth.Said);
        Assert.Contains("Juego abierto: Full", read);
        Assert.False(s.Handheld.Voice.IsOpen);

        // And the same button goes on with it.
        s.Press(Pad.A);
        s.Until(() => s.Voice.Open);
        s.Until(() => Answered(s) && !s.Widget.Hearing);
        Assert.Contains($"Tú: {Answer}", read);
        s.Press(Pad.Down, Pad.Right, Pad.A);
        Assert.Equal(("¿Qué necesitas?", "MainButton"), (It(s).Title, s.Focused!.Name)); // twice by mistake does not turn it off
    }

    [AvaloniaFact]
    public void B_makes_it_quiet_before_anything_else_and_the_answer_can_be_heard_again()
    {
        using var s = There();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => s.HalfSaid);
        s.Press(Pad.A); // enough
        s.Until(() => It(s).Talking);
        s.Press(Pad.B);
        s.Until(() => Answered(s));
        Assert.True(s.Window!.IsVisible);
        Assert.Equal((Answer, 0.0), (It(s).Text, It(s).Level));

        s.Handheld.Voice.Speed = 50;
        s.Handheld.Mouth.Said.Clear();
        s.Press(Pad.Down, Pad.A);
        s.Until(() => Answered(s));
        Assert.Equal(2, s.Handheld.Mouth.Said.Count);
        s.Press(Pad.B);
        Assert.False(s.Window.IsVisible);
    }

    [AvaloniaFact]
    public void B_gives_up_a_question_that_takes_too_long()
    {
        using var s = There();
        using var answer = new ManualResetEventSlim();
        s.Handheld.ClaudeWrites = _ => { answer.Wait(); return DemoHandheld.Answering(Answer); };
        s.Press(Pad.A);
        s.Until(() => It(s).Thinking);
        Assert.Equal("Pensando…", It(s).Text);
        s.Press(Pad.B);
        answer.Set();
        s.Until(() => s.Handheld.Claudes == 0);
        Assert.Equal(("Lo hemos dejado aquí.", "Hablar"), (It(s).Text, It(s).Main.Text));
        Assert.Empty(s.Handheld.Mouth.Said);
        Assert.True(s.Window!.IsVisible);
    }

    [AvaloniaTheory, InlineData("listening"), InlineData("thinking"), InlineData("talking")]
    public void Nothing_goes_on_behind_the_game(string when)
    {
        using var s = There();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => s.HalfSaid);
        if (when != "listening") { s.Press(Pad.A); s.Until(() => It(s).Thinking); }
        if (when == "talking") s.Until(() => It(s).Talking);
        s.Toggle();
        s.Until(() => s.Handheld is { Claudes: 0, Voice: { IsOpen: false, Loaded: false }, Mouth.Loaded: false });
        int said = s.Handheld.Mouth.Said.Count;
        s.Toggle();
        s.Settle();
        Assert.Equal((false, false, "Hablar"), (It(s).Awake, s.Widget.Hearing, It(s).Main.Text));
        Assert.Equal(said, s.Handheld.Mouth.Said.Count);
        if (when == "talking") Assert.StartsWith("Va a tirones", It(s).Text); // what it had said is still there
    }

    [AvaloniaFact]
    public void Says_what_is_missing_until_it_is_there()
    {
        using var s = There(on: false);
        var writes = s.Handheld.ClaudeWrites;
        s.Handheld.ClaudeWrites = null;
        ToTerms(s);
        s.Press(Pad.A);
        s.Until(() => It(s).Title == "Me falta Claude Code");
        Assert.Contains("winget install Anthropic.ClaudeCode", It(s).Text);
        s.Shot("assistant-missing");
        // Following the steps takes the player away from here, and back.
        s.Toggle();
        s.CloseGame();
        s.Toggle();
        Assert.Equal("Me falta Claude Code", It(s).Title);
        (s.Handheld.ClaudeWrites, s.Handheld.ClaudeStatus) = (writes, """{"loggedIn":false,"authMethod":"none"}""");
        s.Press(Pad.A);
        s.Until(() => It(s).Title == "Falta entrar en tu cuenta");
        s.Handheld.ClaudeStatus = """{"loggedIn":true,"authMethod":"claude.ai"}""";
        s.Press(Pad.A);
        s.Until(() => It(s).Main.Text == "Hablar");
        s.Handheld.ClaudeWrites = null; // and one day it is no longer there
        s.Press(Pad.A);
        s.Until(() => It(s).Title == "Me falta Claude Code");
        Assert.Equal(0, s.Handheld.Voice.TimesOpened);
        s.Press(Pad.Down, Pad.Right, Pad.A);
        Assert.Equal("Activar", It(s).Main.Text); // and there is no game
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void Somebody_else_does_not_pay_without_the_player_knowing(bool later)
    {
        using var s = There(on: later);
        const string plan = """{"loggedIn":true,"authMethod":"claude.ai"}""", key = """{"loggedIn":true,"authMethod":"api_key"}""";
        s.Handheld.ClaudeStatus = key;
        int asked = 0;
        s.Handheld.ClaudeWrites = _ => { asked++; return DemoHandheld.Answering(Answer); };
        void Found()
        {
            s.Press(Pad.A);
            s.Until(() => It(s).Title == "Ojo, esto no va con tu plan");
            Assert.Equal(("Mirar otra vez", "Me vale"), (It(s).Main.Text, It(s).Left!.Text)); // not by pressing twice by mistake
            Assert.Equal(0, asked);
            s.Settle();
        }
        if (!later) ToTerms(s);
        Found();
        s.Shot("assistant-apart");
        Found();
        s.Press(Pad.Down, Pad.A); // that is all right
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        s.ShowWidget(); // as if the app had been opened again
        s.Press(Pad.LB, Pad.A);
        s.Until(() => Answered(s));

        // Turned on again, it is the plan again.
        s.Press(Pad.Down, Pad.Right, Pad.A);
        s.Press(Pad.Down, Pad.Right, Pad.A);
        s.Handheld.ClaudeStatus = plan;
        TurnOn(s);
        (s.Handheld.ClaudeStatus, asked) = (key, 0);
        Found();
    }

    [AvaloniaFact]
    public void Turning_it_off_forgets_what_was_said()
    {
        using var s = There();
        string read = "";
        var writes = s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering(Answer); };
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        s.Handheld.ClaudeWrites = null;
        s.Press(Pad.A);
        s.Until(() => It(s).Title == "Me falta Claude Code");
        s.Press(Pad.Down, Pad.Right, Pad.A);
        s.Handheld.ClaudeWrites = writes;
        TurnOn(s);
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.DoesNotContain("Jugador:", read);
    }

    [AvaloniaFact]
    public void What_goes_wrong_is_told_and_can_be_tried_again()
    {
        using var s = There();
        s.Handheld.ClaudeWrites = _ => DemoHandheld.Failing("rate_limit", "You've hit your limit");
        s.Press(Pad.A);
        s.Until(() => It(s).Text.StartsWith("Has gastado lo que te da tu plan"));
        s.Shot("assistant-spent");
        Assert.False(It(s).Awake);
        s.Handheld.ClaudeWrites = _ => DemoHandheld.Answering(Answer);
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        // Without a microphone the player reads why, and the question is not asked.
        s.Handheld.Voice.Thinking = () => throw new Voice.VoiceException("Conecta un micrófono.");
        s.Press(Pad.A);
        s.Until(() => s.Voice.Detail == "Conecta un micrófono.");
        s.Press(Pad.B);
        s.Until(() => !s.Widget.Hearing && s.Handheld.Claudes == 0);
        Assert.Equal(Answer, It(s).Text);
    }

    [AvaloniaFact]
    public void Says_once_that_it_goes_on_being_paid_apart()
    {
        using var s = There();
        s.Handheld.ClaudeWrites = _ => DemoHandheld.Answering(Answer).Prepend("""{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","isUsingOverage":true}}""");
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.Contains("uso extra", s.Widget.Toast);
        s.Shot("assistant-extra");
        s.Press(Pad.A);
        s.Until(() => s.Voice.Open);
        s.Until(() => Answered(s) && !s.Widget.Hearing);
        Assert.Equal("", s.Widget.Toast);
    }

    [AvaloniaFact]
    public void The_connection_may_be_lost_while_it_talks()
    {
        using var s = There();
        // What Claude Code writes then: it begins another answer.
        s.Handheld.ClaudeWrites = _ => [.. DemoHandheld.Answering("Va a tirones porque pides sesenta y no llega. Ponle un límite.").SkipLast(1), .. DemoHandheld.Answering("Pides mucho.")];
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.Equal("Pides mucho.", It(s).Text);
        Assert.Equal(["Va a tirones porque pides sesenta y no llega.", "Pides mucho."], s.Handheld.Mouth.Said);
    }

    [AvaloniaFact]
    public void Without_a_voice_it_can_still_be_read()
    {
        using var s = There();
        s.Handheld.AllVoices = () => [];
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.Equal((Answer, "Windows no tiene ninguna voz en español."), (It(s).Text, s.Widget.Toast));
        s.Handheld.AllVoices = () => ["Helena"];
        s.Handheld.Mouth.Sounding = () => throw new Voice.VoiceException("Conecta unos altavoces.");
        s.Press(Pad.A);
        s.Until(() => s.Widget.Toast == "Conecta unos altavoces.");
        s.Until(() => Answered(s));
    }

    [AvaloniaFact]
    public void Its_voice_is_chosen_by_hearing_them()
    {
        using var s = There();
        var voices = s.Handheld.AllVoices;
        s.Handheld.AllVoices = () => throw new Voice.VoiceException("Windows no contesta.");
        s.Press(Pad.Down, Pad.A);
        s.Until(() => s.Widget.Toast == "Windows no contesta.");
        s.Press(Pad.B);
        Assert.False(s.Window!.IsVisible); // there was nothing to make quiet
        s.Handheld.AllVoices = voices;
        s.Toggle();
        s.Press(Pad.Down);
        foreach (var name in new[] { "Laura", "Pablo" })
        {
            s.Press(Pad.A);
            s.Until(() => It(s).Left?.Text == $"Voz: {name}" && s.Handheld.Mouth.Said.LastOrDefault()?.Contains(name) == true && !It(s).Awake);
            Assert.Equal(name, s.Handheld.Mouth.Name);
        }
        s.Press(Pad.A);
        s.Until(() => It(s).Left?.Text == "Voz: ninguna");
        s.Handheld.Mouth.Said.Clear();
        s.Press(Pad.Up, Pad.A);
        s.Until(() => It(s).Right?.Text == "Empezar de cero");
        Assert.Empty(s.Handheld.Mouth.Said);
        Assert.Null(It(s).Left); // nothing to hear again
        s.ShowWidget(); // as if the app had been opened again
        Assert.Equal("Voz: ninguna", It(s).Left!.Text);
    }

    [AvaloniaFact]
    public void Works_without_a_game_and_knows_only_what_is_on_the_panel()
    {
        using var s = There(game: false);
        string read = "";
        s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering(Answer); };
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.Contains("Ningún juego abierto", read);

        s.StartGame("Full");
        s.Press(Pad.RB, Pad.RB); // the trophies, on the one that shows nothing until the player wants to
        s.Until(() => s.Widget.Game!.Trophies.HasSelected);
        var trophies = s.Widget.Game!.Trophies;
        for (int i = 0; i < 3 && !trophies.Covered; i++) trophies.Move(1);
        Assert.True(trophies.Covered);
        s.Press(Pad.RB, Pad.A);
        s.Until(() => read.Contains("Juego abierto: Full"));
        s.Until(() => Answered(s));
        Assert.DoesNotContain("El final", read);
        Assert.DoesNotContain("Alguien muere", read);
        Assert.DoesNotContain(s.Root, read);
        Assert.DoesNotContain(Environment.UserName + "\\", read);
    }

    [AvaloniaFact]
    public void Noting_what_goes_wrong_makes_it_quiet()
    {
        using var s = There();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => It(s).Talking);
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Open);
        Assert.False(It(s).Talking);
        s.Handheld.Voice.Speed = 50;
        s.Until(() => !s.Window!.IsVisible);
        Assert.Single(s.Hub.Reports.Pending());
    }

    [AvaloniaTheory, InlineData("answer"), InlineData("voices"), InlineData("mouth")]
    public void What_is_on_its_way_does_not_talk_over_the_player(string late)
    {
        using var s = There();
        using var wait = new ManualResetEventSlim();
        var voices = s.Handheld.AllVoices;
        int waiting = 0;
        void Wait() { Interlocked.Increment(ref waiting); wait.Wait(); }
        if (late == "answer") s.Handheld.ClaudeWrites = _ => { Wait(); return DemoHandheld.Answering(Answer); };
        else s.Handheld.AllVoices = () => { Wait(); return voices(); };
        if (late == "voices") s.Press(Pad.Down); // to choose one of them
        s.Press(Pad.A);
        s.Until(() => waiting > 0);
        s.Handheld.Voice.Speed = 1;
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Open);
        wait.Set();
        s.Until(() => s.Handheld.Claudes == 0);
        for (int i = 0; i < 40; i++) { Thread.Sleep(5); s.Settle(); }
        Assert.True(s.Handheld.Voice.IsOpen);
        Assert.Empty(s.Handheld.Mouth.Said);
        Assert.False(It(s).Talking);
    }

    [AvaloniaFact]
    public void The_main_button_does_not_do_what_it_has_just_become()
    {
        using var s = There();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => It(s).Talking);
        It(s).Blink = TimeSpan.FromHours(1);
        s.Press(Pad.A); // it was to make it stop thinking
        Assert.True(It(s).Talking);
        s.Handheld.Voice.Speed = 50;
        s.Until(() => Answered(s));
        s.Press(Pad.A); // and this one to make it quiet
        Assert.False(s.Widget.Hearing);
        It(s).Blink = TimeSpan.FromSeconds(1);
        Thread.Sleep(1000);
        s.Press(Pad.Down, Pad.Right, Pad.A); // starts again, and leads to one that says the same as before
        s.Press(Pad.A);
        Assert.False(s.Widget.Hearing);
        It(s).Blink = TimeSpan.Zero;
        s.Press(Pad.A);
        Assert.True(s.Widget.Hearing);
    }

    [AvaloniaFact]
    public void Words_that_come_when_the_player_has_left_are_not_asked()
    {
        using var s = There();
        var words = new TaskCompletionSource<string?>();
        var it = new AssistantModel(s.Hub, (_, _, _) => words.Task, () => null, _ => { }, run => run()) { Blink = TimeSpan.Zero };
        it.PressCommand.Execute(null);
        it.Leave();
        words.SetResult("¿Por qué va a tirones?");
        s.Settle();
        s.Until(() => s.Handheld.Claudes == 0);
        Assert.Equal((false, "¿Qué necesitas?"), (it.Awake, it.Title));
    }

    [AvaloniaFact]
    public void On_another_tab_B_stops_what_can_be_heard_and_then_gives_the_game_back()
    {
        using var s = There();
        using var wait = new ManualResetEventSlim();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => It(s).Talking);
        s.Press(Pad.RB);
        Assert.True(It(s).Talking); // it can be listened to while looking at the FPS
        s.Press(Pad.B);
        Assert.Equal((true, false), (s.Window!.IsVisible, It(s).Talking));

        s.Until(() => Answered(s));
        s.Handheld.ClaudeWrites = _ => { wait.Wait(); return DemoHandheld.Answering(Answer); };
        s.Press(Pad.LB, Pad.A);
        s.Until(() => It(s).Thinking);
        s.Press(Pad.RB, Pad.B);
        Assert.False(s.Window.IsVisible);
        wait.Set();
        s.Until(() => s.Handheld.Claudes == 0);
    }

    [AvaloniaFact]
    public void The_question_and_the_answer_fit_however_long_they_are()
    {
        using var s = There();
        s.Window!.Height = 720; // the screen of the handheld
        s.Handheld.Voice.Says = "Oye, y entonces ¿qué hago para que se vea mejor sin que vaya a tirones cuando hay muchos enemigos en la pantalla a la vez?";
        s.Handheld.ClaudeWrites = _ => DemoHandheld.Answering(string.Join(" ", Enumerable.Repeat(Answer, 10)));
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        s.Shot("assistant-long");
        var last = s.Window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == It(s).Text);
        double Y(Visual v, double at) => v.TranslatePoint(new(0, at), s.Window!)!.Value.Y;
        double buttons = Y(s.Focused!, 0);
        Assert.True(Y(last, last.Bounds.Height) > buttons);
        for (int i = 0; i < 60; i++) { s.Window.Scroll(18); s.Settle(); }
        Assert.True(Y(last, last.Bounds.Height) < buttons);
    }

    private static void Call(Stage s, WidgetWindow panel, bool playing = true) { panel.Call(CallFor.Talk, s.Window!, playing, () => { }); s.Settle(); }

    [AvaloniaFact]
    public void Its_own_button_opens_the_panel_already_listening()
    {
        using var s = There();
        var panel = (WidgetWindow)s.Window!;
        panel.Leave();
        s.Settle();
        Call(s, panel);
        Assert.Equal((true, true, true), (panel.IsVisible, s.Widget.OnAssistant, s.Widget.Hearing));
        s.Until(() => s.Handheld.Voice.TimesOpened == 1);
        s.Until(() => Answered(s));
        Assert.Contains("a cuarenta", It(s).Text);
        Call(s, panel); // and again from there, without looking for anything
        s.Until(() => s.Handheld.Voice.TimesOpened == 2);
    }

    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public void The_first_time_it_says_what_is_sent_and_then_listens(bool game)
    {
        using var s = There(on: false, game);
        var panel = (WidgetWindow)s.Window!;
        panel.Leave();
        s.Settle();
        Call(s, panel, game);
        Assert.Equal(("Activar", 0), (It(s).Main.Text, s.Handheld.Voice.TimesOpened));
        s.Press(Pad.A);
        s.Until(() => s.Handheld.Voice.TimesOpened == 1);
        s.Until(() => Answered(s));
    }

    [AvaloniaFact]
    public void Whoever_does_not_want_Claude_can_still_talk_with_it()
    {
        using var s = There(on: false);
        s.Handheld.Voice.Says = "ponlo a cuarenta";
        var panel = (WidgetWindow)s.Window!;
        Call(s, panel);
        Assert.Equal("Activar", It(s).Main.Text);
        s.Press(Pad.B);
        Call(s, panel);
        s.Until(() => s.Handheld.Voice.TimesOpened == 1 && !s.Widget.Hearing);
        Assert.Equal(0, s.Handheld.Claudes);
    }
}
