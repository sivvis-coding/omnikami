using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

public class AssistantTests
{
    private const string Answer = "Eso no lo entiendo. Dime «ponlo a cuarenta», «va a tirones», «se ve borroso» o «déjalo como estaba».";

    /// <summary>On its tab, beside a game.</summary>
    private static Stage There(bool game = true)
    {
        var s = new Stage();
        s.Handheld.Voice.Says = "Baja las sombras";
        if (game) s.StartGame("Full");
        s.ShowWidget();
        s.Press(Pad.LB);
        return s;
    }

    private static AssistantModel It(Stage s) => s.Widget.Assistant;
    private static bool Answered(Stage s) => !s.Widget.Hearing && It(s) is { Talking: false, Title: "«Baja las sombras»", Main.Text: "Hablar" };

    [AvaloniaFact]
    public void Is_asked_out_loud_and_answers_out_loud()
    {
        using var s = There();
        Assert.Equal(0, s.Handheld.Voice.TimesOpened); // never by itself
        s.Shot("assistant");
        s.Press(Pad.A);
        s.Until(() => It(s).Talking);
        Assert.Equal(("«Baja las sombras»", "Callar"), (It(s).Title, It(s).Main.Text));
        s.Until(() => Answered(s));
        Assert.Equal(Answer, It(s).Text);
        Assert.Equal(Answer, string.Join(" ", s.Handheld.Mouth.Said));
        Assert.False(s.Handheld.Voice.IsOpen);
        s.Shot("assistant-unknown");
    }

    [AvaloniaFact]
    public void What_it_answers_can_be_made_to_go_without_a_voice()
    {
        using var s = There();
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.Equal((null, "Cambiar de voz"), (It(s).Left?.Text, It(s).Right!.Text));
        s.Press(Pad.Down);
        foreach (var name in new[] { "Voz: Laura", "Voz: Pablo", "Voz: ninguna" })
        {
            s.Press(Pad.A);
            s.Until(() => Answered(s) && It(s).Right!.Text == name);
        }
        Assert.Equal(Answer, It(s).Text); // it can still be read
    }

    [AvaloniaFact]
    public async Task If_it_cannot_listen_it_says_why()
    {
        using var s = There();
        var it = new AssistantModel(s.Hub, (_, _, _) => throw new Voice.VoiceException("No hay micrófono."), () => null, _ => { }, a => a()) { Blink = TimeSpan.Zero };
        await it.PressCommand.ExecuteAsync(null);
        Assert.Equal(("No ha podido ser", "No hay micrófono.", "Hablar"), (it.Title, it.Text, it.Main.Text));
        it.Leave();
        Assert.Equal("¿Qué necesitas?", it.Title);
    }

    [AvaloniaFact]
    public void Without_a_game_it_says_that_it_needs_one()
    {
        using var s = There(game: false);
        Assert.StartsWith("Abre un juego", It(s).Text);
        s.Shot("assistant-no-game");
        s.Press(Pad.A);
        s.Until(() => Answered(s));
        Assert.Equal("Para cambiar algo, abre antes el juego.", It(s).Text);
        s.StartGame("Full");
        s.Settle();
        Assert.Equal("¿Qué necesitas?", It(s).Title);
    }

    [AvaloniaFact]
    public void B_makes_it_quiet_before_anything_else()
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
        s.Press(Pad.B);
        Assert.False(s.Window.IsVisible);
    }

    [AvaloniaTheory, InlineData("listening"), InlineData("talking")]
    public void Nothing_goes_on_behind_the_game(string when)
    {
        using var s = There();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => s.HalfSaid);
        if (when == "talking") { s.Press(Pad.A); s.Until(() => It(s).Talking); }
        s.Toggle();
        s.Until(() => s.Handheld is { Voice: { IsOpen: false, Loaded: false }, Mouth.Loaded: false });
        int said = s.Handheld.Mouth.Said.Count;
        s.Toggle();
        s.Settle();
        Assert.Equal((false, false, "Hablar"), (It(s).Talking, s.Widget.Hearing, It(s).Main.Text));
        Assert.Equal(said, s.Handheld.Mouth.Said.Count);
        if (when == "talking") Assert.Equal(Answer, It(s).Text); // what it was saying is still there
    }

    [AvaloniaFact]
    public void Without_a_microphone_the_player_reads_why()
    {
        using var s = There();
        s.Handheld.Voice.Thinking = () => throw new Voice.VoiceException("Conecta un micrófono.");
        s.Press(Pad.A);
        s.Until(() => s.Voice.Detail == "Conecta un micrófono.");
        s.Press(Pad.B);
        s.Until(() => !s.Widget.Hearing);
        Assert.Equal("¿Qué necesitas?", It(s).Title);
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
            s.Until(() => It(s).Left?.Text == $"Voz: {name}" && s.Handheld.Mouth.Said.LastOrDefault()?.Contains(name) == true && It(s).Main.Text == "Hablar");
            Assert.Equal(name, s.Handheld.Mouth.Name);
        }
        s.Press(Pad.A);
        s.Until(() => It(s).Left?.Text == "Voz: ninguna");
        s.Handheld.Mouth.Said.Clear();
        s.Press(Pad.Up, Pad.A);
        s.Until(() => Answered(s));
        Assert.Empty(s.Handheld.Mouth.Said);
        s.ShowWidget(); // as if the app had been opened again
        Assert.Equal("Voz: ninguna", It(s).Left!.Text);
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

    [AvaloniaTheory, InlineData("voices"), InlineData("mouth")]
    public void What_is_on_its_way_does_not_talk_over_the_player(string late)
    {
        using var s = There();
        using var wait = new ManualResetEventSlim();
        var voices = s.Handheld.AllVoices;
        int waiting = 0;
        s.Handheld.AllVoices = () => { Interlocked.Increment(ref waiting); wait.Wait(); return voices(); };
        if (late == "voices") s.Press(Pad.Down); // to choose one of them
        s.Press(Pad.A);
        s.Until(() => waiting > 0);
        s.Handheld.Voice.Speed = 1;
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Open);
        wait.Set();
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
        It(s).Blink = TimeSpan.FromHours(1);
        s.Press(Pad.A); // it has just come up
        Assert.False(s.Widget.Hearing);
        It(s).Blink = TimeSpan.Zero;
        s.Press(Pad.A);
        s.Until(() => It(s).Talking);
        It(s).Blink = TimeSpan.FromHours(1);
        s.Press(Pad.A); // it was to talk
        Assert.True(It(s).Talking);
        s.Handheld.Voice.Speed = 50;
        s.Until(() => Answered(s));
        s.Press(Pad.A); // and this one to make it quiet
        Assert.False(s.Widget.Hearing);
        It(s).Blink = TimeSpan.Zero;
        s.Press(Pad.A);
        Assert.True(s.Widget.Hearing);
    }

    [AvaloniaFact]
    public void Words_that_come_when_the_player_has_left_change_nothing()
    {
        using var s = There();
        var words = new TaskCompletionSource<string?>();
        var it = new AssistantModel(s.Hub, (_, _, _) => words.Task, () => s.Widget.Game, _ => { }, run => run()) { Blink = TimeSpan.Zero };
        var limit = s.Handheld.Amd.State.Cap;
        it.PressCommand.Execute(null);
        it.Leave();
        words.SetResult("Ponlo a treinta");
        s.Settle();
        Assert.Equal((false, "¿Qué necesitas?", limit), (it.Talking, it.Title, s.Handheld.Amd.State.Cap));
    }

    [AvaloniaFact]
    public void On_another_tab_B_stops_what_can_be_heard_and_then_gives_the_game_back()
    {
        using var s = There();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.A);
        s.Until(() => It(s).Talking);
        s.Press(Pad.RB);
        Assert.True(It(s).Talking); // it can be listened to while looking at the FPS
        s.Press(Pad.B);
        Assert.Equal((true, false), (s.Window!.IsVisible, It(s).Talking));
        s.Press(Pad.B);
        Assert.False(s.Window.IsVisible);
    }

    [AvaloniaFact]
    public void The_question_and_the_answer_fit_however_long_they_are()
    {
        using var s = There();
        s.Window!.Height = 720; // the screen of the handheld
        const string question = "«Oye, y entonces ¿qué hago para que se vea mejor sin que vaya a tirones cuando hay muchos enemigos en la pantalla a la vez?»";
        _ = It(s).Tell(new(question, string.Join(" ", Enumerable.Repeat(Answer, 10)), It(s).Main));
        s.Until(() => It(s).Main.Text == "Hablar");
        s.Shot("assistant-long");
        var last = s.Window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == It(s).Text);
        double Y(Visual v, double at) => v.TranslatePoint(new(0, at), s.Window!)!.Value.Y;
        double buttons = Y(s.Focused!, 0);
        Assert.True(Y(last, last.Bounds.Height) > buttons);
        for (int i = 0; i < 60; i++) { s.Window.Scroll(18); s.Settle(); }
        Assert.True(Y(last, last.Bounds.Height) < buttons);
    }
}
