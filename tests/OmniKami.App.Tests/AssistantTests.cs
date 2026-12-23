using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using OmniKami.App.Models;
using OmniKami.App.Views;
using OmniKami.Windows;

namespace OmniKami.App.Tests;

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

    private static void TurnOn(Stage s) { s.Press(Pad.A); s.Until(() => It(s).Title == "¿Qué quieres saber?"); }
    private static AssistantModel It(Stage s) => s.Widget.Assistant;
    private static bool Answered(Stage s) => It(s) is { Awake: false, Left.Text: "Repetir" };
    private static void Toggle(Stage s) { ((WidgetWindow)s.Window!).Toggle(); s.Settle(); }

    [AvaloniaFact]
    public void Does_nothing_until_the_player_says_so_knowing_what_is_sent()
    {
        using var s = There(on: false);
        Assert.Contains("Se envía a Anthropic", It(s).Text);
        Assert.Contains("Gasta de tu plan", It(s).Text);
        Assert.Equal((0, 0), (s.Handheld.Claudes, s.Handheld.Voice.TimesOpened));
        s.Shot("assistant-off");
        TurnOn(s);
        Assert.Equal((0, 0), (s.Handheld.Claudes, s.Handheld.Voice.TimesOpened)); // nor then, until there is a question
        s.Press(Pad.Down, Pad.Right, Pad.A);
        Assert.Contains("Se envía a Anthropic", It(s).Text);
    }

    [AvaloniaFact]
    public void Is_asked_out_loud_and_answers_out_loud()
    {
        using var s = There();
        string read = "";
        s.Handheld.ClaudeWrites = asked => { read = asked; return DemoHandheld.Answering(Answer); };
        s.Press(Pad.A);
        s.Until(() => s.Voice.Open);
        Assert.Equal(("Te escucho", 1), (s.Voice.Title, s.Handheld.Claudes)); // it wakes up meanwhile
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
        Assert.Contains("Ponle el l", read);
        s.Press(Pad.Down, Pad.Right, Pad.A);
        Assert.Equal(("¿Qué quieres saber?", "MainButton"), (It(s).Title, s.Focused!.Name)); // twice by mistake does not turn it off
    }

    [AvaloniaFact]
    public void B_makes_it_quiet_before_anything_else_and_the_answer_can_be_heard_again()
    {
        using var s = There();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => s.Voice.Detail.StartsWith("¿Por"));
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
        s.Until(() => s.Voice.Detail.StartsWith("¿Por"));
        if (when != "listening") { s.Press(Pad.A); s.Until(() => It(s).Thinking); }
        if (when == "talking") s.Until(() => It(s).Talking);
        Toggle(s);
        s.Until(() => s.Handheld is { Claudes: 0, Voice: { IsOpen: false, Loaded: false }, Mouth.Loaded: false });
        int said = s.Handheld.Mouth.Said.Count;
        Toggle(s);
        s.Settle();
        Assert.Equal((false, false, "Hablar"), (It(s).Awake, s.Widget.Hearing, It(s).Main.Text));
        Assert.Equal(said, s.Handheld.Mouth.Said.Count);
        if (when == "talking") Assert.StartsWith("Va a tirones", It(s).Text); // what it had said is still there
    }

    [AvaloniaFact]
    public void Says_what_is_missing()
    {
        using var s = There(on: false);
        var writes = s.Handheld.ClaudeWrites;
        s.Handheld.ClaudeWrites = null;
        s.Press(Pad.A);
        s.Until(() => It(s).Text.Contains("winget install Anthropic.ClaudeCode"));
        s.Shot("assistant-missing");
        (s.Handheld.ClaudeWrites, s.Handheld.ClaudeStatus) = (writes, """{"loggedIn":false,"authMethod":"none"}""");
        s.Press(Pad.A);
        s.Until(() => It(s).Title == "Falta entrar en tu cuenta");
        s.Handheld.ClaudeStatus = """{"loggedIn":true,"authMethod":"api_key"}""";
        s.Press(Pad.A);
        s.Until(() => It(s).Text.Contains("ANTHROPIC_API_KEY"));
        Assert.Equal("Me vale", It(s).Main.Text); // it may be what the player wants, but not without knowing it
        s.Press(Pad.A);
        Assert.Equal("Hablar", It(s).Main.Text);
        s.Handheld.ClaudeWrites = null; // and one day it is no longer there
        s.Press(Pad.A);
        s.Until(() => It(s).Text.StartsWith("No encuentro Claude Code"));
        Assert.Equal(0, s.Handheld.Voice.TimesOpened);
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
    public void Without_a_voice_it_can_still_be_read()
    {
        using var s = There();
        s.Handheld.AllVoices.Clear();
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.Equal((Answer, "Windows no tiene ninguna voz en español."), (It(s).Text, s.Widget.Toast));
        s.Handheld.AllVoices.Add("Helena");
        s.Handheld.Mouth.Sounding = () => throw new Voice.VoiceException("Conecta unos altavoces.");
        s.Press(Pad.A);
        s.Until(() => s.Widget.Toast == "Conecta unos altavoces.");
        s.Until(() => Answered(s));
    }

    [AvaloniaFact]
    public void Its_voice_is_chosen_by_hearing_them()
    {
        using var s = There();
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
        Assert.Contains("Ning\\u00FAn juego abierto", read);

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

    [AvaloniaFact]
    public void The_question_and_the_answer_fit_however_long_they_are()
    {
        using var s = There();
        s.Window!.Height = 720; // the screen of the handheld
        s.Handheld.Voice.Says = "Oye, y entonces ¿qué hago para que se vea mejor sin que vaya a tirones cuando hay muchos enemigos en la pantalla a la vez?";
        s.Handheld.ClaudeWrites = _ => DemoHandheld.Answering(string.Join(" ", Enumerable.Repeat(Answer, 6)));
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
}
