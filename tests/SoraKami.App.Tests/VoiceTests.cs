using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Reports;
using SoraKami.Voice;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

public class VoiceTests
{
    private static Stage Playing()
    {
        var s = new Stage();
        s.StartGame("Full");
        s.ShowWidget();
        return s;
    }

    private static IReadOnlyList<Report> Noted(Stage s) => s.Hub.Reports.Pending();

    // --- noting something from a game ---

    [AvaloniaFact]
    public void Y_notes_what_is_said_and_gives_the_game_back()
    {
        using var s = Playing();
        s.Press(Pad.RB, Pad.Y); // from any tab
        s.Until(() => s.Voice.Open);
        Assert.Equal("¿Qué ha fallado?", s.Voice.Title);
        s.Shot("voice-listening");
        s.Until(() => !s.Window!.IsVisible);
        Assert.False(s.Handheld.Voice.IsOpen);
        var report = Assert.Single(Noted(s));
        Assert.Equal(s.Handheld.Voice.Says, report.Text);
        Assert.StartsWith("SoraKami ", report.Facts[0]);
        Assert.Contains("Juego: Full, versión 100 de Steam", report.Facts);
        Assert.Contains(report.Facts, f => f.StartsWith("FPS: "));
        Assert.Contains(report.Facts, f => f.StartsWith("Driver de AMD demo: "));
    }

    [AvaloniaFact]
    public void The_first_button_ends_it_before_the_silence()
    {
        using var s = Playing();
        s.Handheld.Voice.Speed = 5; // the silence would take a while
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid);
        s.Press(Pad.A);
        s.Until(() => !s.Handheld.Voice.IsOpen);
        s.Until(() => Noted(s).Count == 1);
    }

    [AvaloniaFact]
    public void Only_B_throws_it_away()
    {
        using var s = Playing();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid);
        s.Press(Pad.Right, Pad.Down);
        Assert.Equal("FirstButton", s.Focused!.Name); // it is not even there for the A button
        s.Press(Pad.B);
        s.Until(() => !s.Widget.Hearing);
        Assert.False(s.Handheld.Voice.IsOpen);
        Assert.Empty(Noted(s));
        Assert.True(s.Window!.IsVisible);
        s.Press(Pad.B); // and now it is the panel
        Assert.False(s.Window.IsVisible);
    }

    [AvaloniaFact]
    public void Going_back_to_the_game_closes_the_microphone_and_keeps_what_was_said()
    {
        using var s = Playing();
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid);
        s.Toggle();
        s.Until(() => !s.Handheld.Voice.IsOpen);
        s.Until(() => Noted(s).Count == 1);
        Assert.False(s.Handheld.Voice.Loaded);
        s.Toggle();
        Assert.False(s.Widget.Hearing);
        Assert.True(s.Window!.IsVisible); // what was going on does not close it again
    }

    [AvaloniaFact]
    public void Starting_again_at_once_does_not_lose_the_one_before()
    {
        using var s = Playing();
        using var understand = new ManualResetEventSlim();
        int halves = 0;
        s.Handheld.Voice.Speed = 5;
        s.Handheld.Voice.Thinking = () => { if (Interlocked.Increment(ref halves) > 1) understand.Wait(); };
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid && s.Voice.Level > .3); // in the second half
        s.Toggle();
        s.Until(() => !s.Handheld.Voice.IsOpen);
        s.Toggle();
        s.Press(Pad.Y, Pad.B); // B is about the new one
        Assert.Empty(Noted(s));
        understand.Set();
        s.Until(() => Noted(s).Count == 1 && !s.Handheld.Voice.Loaded);
        Assert.Equal(1, s.Handheld.Voice.TimesOpened); // nobody is there to talk
    }

    [AvaloniaFact]
    public void Silence_is_told_and_can_be_tried_again()
    {
        using var s = Playing();
        s.Handheld.Voice.Says = "";
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Title == "No te he oído");
        Assert.Empty(Noted(s));
        s.Handheld.Voice.Says = "Ahora sí.";
        s.Press(Pad.A);
        s.Until(() => Noted(s).Count == 1);
        Assert.Equal(2, s.Handheld.Voice.TimesOpened);
    }

    [AvaloniaFact]
    public void What_goes_wrong_is_told_wherever_the_player_is()
    {
        using var s = Playing();
        string told = "";
        s.Hub.Message += m => told = m;
        s.Handheld.Voice.Thinking = () => throw new VoiceException("Instala eso.");
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Detail == "Instala eso.");
        Assert.Equal("", told);
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.Y); // the same as the first button: again
        s.Until(() => s.Voice.Level > .3);
        s.Toggle();
        s.Until(() => told == "Instala eso.");
    }

    [AvaloniaFact]
    public void What_cannot_be_kept_is_told_wherever_the_player_is()
    {
        using var s = Playing();
        string told = "";
        s.Hub.Message += m => told = m;
        File.WriteAllText(Path.Combine(s.Handheld.DataFolder, "reports"), ""); // where the folder should be
        s.Press(Pad.Y);
        s.Until(() => s.Widget.Toast.StartsWith("No he podido apuntarlo."));
        Assert.Equal("", told);
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Level > .3);
        s.Toggle();
        s.Until(() => told.StartsWith("No he podido apuntarlo."));
    }

    // --- the file it needs ---

    [AvaloniaFact]
    public void Without_its_file_it_asks_before_anything_else()
    {
        using var s = Playing();
        s.Handheld.CanHear = false;
        s.Press(Pad.Y);
        Assert.Contains("339 MB", s.Voice.Detail);
        s.Shot("voice-missing");
        s.Press(Pad.B);
        Assert.False(s.Widget.Hearing);
        Assert.False(s.Handheld.CanHear);
        Assert.Equal(0, s.Handheld.Voice.TimesOpened);
    }

    [AvaloniaFact]
    public void The_file_goes_on_coming_while_playing_and_the_microphone_waits_to_be_asked()
    {
        using var s = Playing();
        var arrives = new TaskCompletionSource();
        (s.Handheld.CanHear, int times) = (false, 0);
        s.Handheld.Speech = (progress, stop) => { times++; progress(.43); return arrives.Task.WaitAsync(stop); };
        s.Press(Pad.Y, Pad.A);
        s.Until(() => s.Voice.Percent == 43);
        Assert.True(s.Voice.Fetching);
        s.Shot("voice-fetching");
        s.Toggle();
        s.Until(() => !s.Widget.Hearing);
        s.Toggle();
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Fetching);
        arrives.SetResult();
        s.Until(() => s.Voice.Title == "Ya puedo entenderte");
        Assert.Equal((1, 0), (times, s.Handheld.Voice.TimesOpened));
        s.Press(Pad.A);
        s.Until(() => Noted(s).Count == 1);
    }

    [AvaloniaFact]
    public void The_file_can_be_stopped_and_can_fail()
    {
        using var s = Playing();
        s.Handheld.CanHear = false;
        bool stopped = false;
        s.Handheld.Speech = async (_, stop) => { try { await Task.Delay(-1, stop); } finally { stopped = true; } };
        s.Press(Pad.Y, Pad.A);
        s.Until(() => s.Voice.Fetching);
        s.Press(Pad.B);
        s.Until(() => !s.Widget.Hearing);
        Assert.True(stopped);
        s.Handheld.Speech = (_, _) => throw new VoiceException("Sin conexión.");
        s.Press(Pad.Y, Pad.A);
        s.Until(() => s.Voice.Detail == "Sin conexión.");
        s.Handheld.Speech = (_, _) => Task.CompletedTask;
        s.Press(Pad.A);
        s.Until(() => s.Voice.Title == "Ya puedo entenderte");
    }

    // --- looking at it later ---

    private static Stage Later(params string[] noted)
    {
        var s = new Stage();
        s.StartGame("Full");
        s.Show();
        foreach (var n in noted) s.Hub.Note(n, ["SoraKami 1", "Juego: Full"]);
        s.CloseGame();
        return s;
    }

    [AvaloniaFact]
    public void What_was_noted_is_waiting_when_the_game_closes()
    {
        using var s = new Stage();
        s.Show();
        s.StartGame("Full");
        int wanted = 0;
        s.Main.Wanted += () => wanted++;
        s.CloseGame();
        Assert.IsType<GameModel>(s.Main.Screen); // nothing noted, nothing to look at
        s.StartGame("Full");
        s.Main.Shown = false;
        s.Hub.Note("Se ha cerrado solo.", []);
        s.CloseGame();
        Assert.Equal("Se ha cerrado solo", Assert.Single(s.Reports.Rows).Name);
        Assert.Equal(1, wanted);
        s.Main.Shown = true;
        s.Press(Pad.B);
        Assert.Equal("1 fallo apuntado", s.Main.Library.Waiting); // and it can be reached from there
        s.Main.Settings.OpenReportsCommand.Execute(null);
        Assert.IsType<ReportsModel>(s.Main.Screen);
    }

    [AvaloniaFact]
    public void What_was_noted_waits_while_the_game_is_only_opened_again()
    {
        using var s = new Stage().Show();
        s.StartGame("Full");
        int wanted = 0;
        s.Main.Wanted += () => wanted++;
        s.Hub.Note("Se ha cerrado solo.", []);
        s.Hub.Restart(s.Hub.Active!);
        s.CloseGame();
        Assert.Equal((0, true), (wanted, s.Main.Screen is GameModel));
        for (int i = 0; i < 5; i++) s.Hub.Tick();
        s.StartGame("Full");
        s.CloseGame(); // now it is the end
        Assert.Equal((1, true), (wanted, s.Main.Screen is ReportsModel));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void If_the_game_closes_while_it_is_told_the_list_waits_for_the_end(bool another)
    {
        using var s = new Stage();
        s.Show();
        var main = s.Main;
        using var window = new Closing(s.Window!);
        s.StartGame("Full");
        if (another) s.Hub.Note("Uno de antes.", []);
        s.ShowWidget();
        var widget = (WidgetWindow)s.Window!;
        int came = 0;
        main.Wanted += () => widget.Afterwards(() => { came++; Assert.False(widget.IsVisible); });
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Level > .3);
        s.CloseGame();
        Assert.True(s.Handheld.Voice.IsOpen);
        s.Until(() => came == 1);
        Assert.Equal(s.Handheld.Voice.Says, Noted(s)[^1].Text);
        Assert.Equal(another ? 2 : 1, ((ReportsModel)main.Screen).Rows.Count);
    }

    /// <summary>The other window, when there are two.</summary>
    private sealed class Closing(Window window) : IDisposable { public void Dispose() => window.Close(); }

    [AvaloniaFact]
    public void From_the_list_to_the_panel_nothing_is_lost()
    {
        using var s = Later("El mapa no carga.");
        using var window = new Closing(s.Window!);
        var (main, list) = (s.Main, s.Reports);
        using var understand = new ManualResetEventSlim(true);
        s.Handheld.Voice.Speed = 5;
        s.Handheld.Voice.Thinking = understand.Wait;
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid && s.Voice.Level > .3);
        understand.Reset();
        s.Press(Pad.A); // that is all
        s.Until(() => !s.Handheld.Voice.IsOpen && !s.Voice.Open);
        s.ShowWidget();
        main.Away();
        s.Press(Pad.Y);
        s.Handheld.Voice.Speed = 50;
        understand.Set();
        s.Until(() => !list.IsTalking);
        s.Handheld.Voice.Says = "Y ahora no se oye nada.";
        s.Until(() => Noted(s).Count == 2);
        Assert.StartsWith("El juego", Noted(s)[0].Text);
        Assert.Equal("Y ahora no se oye nada.", Noted(s)[1].Text);
    }

    [AvaloniaTheory, InlineData(Pad.LB), InlineData(Pad.RB)]
    public void Where_there_are_no_tabs_their_buttons_do_not_move_anything(Pad shoulder)
    {
        using var s = Later("El mapa no carga.");
        s.Handheld.GitHubSays = _ => throw new InvalidOperationException("Nobody said yes.");
        foreach (var ask in new[] { s.Reports.DeleteCommand, s.Reports.PublishCommand })
        {
            ask.Execute(null);
            s.Settle();
            s.Press(shoulder, Pad.A);
            Assert.Equal(Doing.Nothing, s.Reports.Doing);
            Assert.Single(Noted(s));
        }
        s.Press(Pad.B, Pad.B);
        Assert.IsType<LibraryModel>(s.Main.Screen);
        s.Press(Pad.Right, shoulder, Pad.A);
        Assert.Equal("Plain", s.Game.Name);
    }

    [AvaloniaFact]
    public void Pressing_twice_by_mistake_publishes_nothing()
    {
        using var s = Later("El mapa no carga. Me ha pasado dos veces.");
        var sent = new List<string>();
        s.Handheld.GitHubSays = input => { sent.Add(input); return (0, $$"""{"html_url":"https://github.com/{{GitHub.Repository}}/issues/7"}""", ""); };
        s.Settle();
        s.Shot("reports");
        s.Press(Pad.A); // from the list to the button
        s.Press(Pad.A, Pad.A);
        Assert.Equal(Doing.Nothing, s.Reports.Doing);
        Assert.Empty(sent);
        s.Press(Pad.A);
        Assert.Equal(Doing.Publishing, s.Reports.Doing);
        s.Shot("reports-asking");
        s.Press(Pad.Right, Pad.A);
        s.Until(() => s.Reports.IsPublished);
        // Exactly what was on the screen.
        using var json = System.Text.Json.JsonDocument.Parse(Assert.Single(sent));
        Assert.Equal(s.Reports.Title, json.RootElement.GetProperty("title").GetString());
        Assert.StartsWith($"{s.Reports.Text}\n\n```text\n{s.Reports.Facts}\n```", json.RootElement.GetProperty("body").GetString());
        Assert.Empty(Noted(s));
        s.Reports.OpenIssueCommand.Execute(null);
        Assert.Equal($"https://github.com/{GitHub.Repository}/issues/7", Assert.Single(s.Handheld.Opened));
    }

    [AvaloniaFact]
    public void Without_GitHub_it_stays_and_says_what_to_do()
    {
        using var s = Later("El mapa no carga.");
        void Publish()
        {
            s.Main.CloseToastCommand.Execute(null);
            s.Reports.PublishCommand.Execute(null);
            s.Reports.SayYesCommand.Execute(null);
            s.Until(() => s.Reports.Doing == Doing.Nothing);
        }
        s.Handheld.GitHubSays = null;
        Publish();
        Assert.Contains("cli.github.com", s.Main.Toast);
        Assert.Single(Noted(s));

        // If the answer does not come back, the next time asks before sending it again.
        var sent = new List<string>();
        s.Handheld.GitHubSays = input => { sent.Add(input); return (1, "", "error connecting to api.github.com"); };
        Publish();
        Publish();
        Assert.Equal((2, ""), (sent.Count, sent[1])); // it looks for it, and sends nothing
    }

    [AvaloniaFact]
    public void Leaving_the_list_while_it_is_sent_does_not_send_it_twice()
    {
        using var s = Later("El mapa no carga.");
        using var arrive = new ManualResetEventSlim();
        int sent = 0;
        s.Handheld.GitHubSays = _ => { sent++; arrive.Wait(TimeSpan.FromSeconds(20)); return (0, $$"""{"html_url":"https://github.com/{{GitHub.Repository}}/issues/7"}""", ""); };
        s.Reports.PublishCommand.Execute(null);
        s.Reports.SayYesCommand.Execute(null);
        s.Press(Pad.B); // nobody has to wait there
        Assert.Same(s.Main.Library, s.Main.Screen);
        s.Main.Settings.OpenReportsCommand.Execute(null);
        s.Settle();
        Assert.Equal((Doing.Sending, "Publicando…"), (s.Reports.Doing, s.Reports.Status));
        arrive.Set();
        s.Until(() => s.Reports.IsPublished);
        Assert.Equal(1, sent);
    }

    [AvaloniaFact]
    public void B_stops_what_is_going_on_before_it_closes_a_message()
    {
        using var s = Later("El mapa no carga.");
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Open);
        s.Hub.Tell("Otra cosa.");
        s.Press(Pad.B);
        s.Until(() => !s.Reports.IsTalking);
        Assert.Equal(("El mapa no carga.", "Otra cosa."), (s.Reports.Text, s.Main.Toast));
        s.Press(Pad.B);
        Assert.Equal("", s.Main.Toast);
        Assert.IsType<ReportsModel>(s.Main.Screen);
    }

    [AvaloniaFact]
    public void Half_a_sentence_does_not_take_the_place_of_a_whole_one()
    {
        using var s = Later("El mapa no carga dentro de una casa.");
        s.Handheld.Voice.Speed = 5;
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid);
        s.Main.Away(); // something else has come to the front
        s.Until(() => !s.Reports.IsTalking);
        Assert.False(s.Handheld.Voice.IsOpen);
        Assert.Equal("El mapa no carga dentro de una casa.", Assert.Single(Noted(s)).Text);
    }

    [AvaloniaFact]
    public void The_first_tap_after_writing_already_counts()
    {
        using var s = Later("El mapa no caga.", "Otro.");
        var all = s.Window!.GetVisualDescendants();
        var box = all.OfType<TextBox>().Single(t => t.IsEffectivelyVisible);
        box.Focus();
        box.SelectAll();
        s.Window!.KeyTextInput("El mapa no carga.");
        var button = all.OfType<Button>().Single(b => b.Name == "PublishButton");
        var at = button.TranslatePoint(new(20, 20), s.Window!)!.Value;
        var finger = s.Window!.TouchBegin(at);
        s.Settle();
        s.Window!.TouchEnd(finger, at);
        Assert.Equal((Doing.Publishing, "El mapa no carga."), (s.Reports.Doing, s.Reports.Text));
    }

    [AvaloniaFact]
    public void Can_be_corrected_by_writing_or_by_saying_it_again()
    {
        using var s = Later("El mapa no caga.");
        s.Reports.Text = "El mapa no carga.";
        Assert.Equal("El mapa no carga", s.Reports.Title);
        s.Handheld.Voice.Says = "El mapa tarda mucho en cargar.";
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Open);
        s.Shot("reports-saying");
        s.Until(() => !s.Reports.IsTalking);
        Assert.False(s.Handheld.Voice.Loaded); // the window may stay open for hours
        Assert.Equal("El mapa tarda mucho en cargar.", Assert.Single(Noted(s)).Text);
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Open);
        s.Press(Pad.B);
        s.Until(() => !s.Reports.IsTalking);
        Assert.IsType<ReportsModel>(s.Main.Screen);
        Assert.Equal("El mapa tarda mucho en cargar.", s.Reports.Text);
        s.Press(Pad.Y);
        s.Until(() => s.Voice.Open);
        s.Main.ToLibraryCommand.Execute(null);
        s.Until(() => !s.Handheld.Voice.IsOpen);
    }

    [AvaloniaFact]
    public void All_that_is_published_can_be_read_with_the_right_stick()
    {
        using var s = Later("El mapa no carga.");
        s.Hub.Note("Otro.", [.. Enumerable.Range(1, 40).Select(i => $"Dato {i}")]);
        s.Main.Settings.OpenReportsCommand.Execute(null);
        s.Reports.Selected = s.Reports.Rows[1];
        s.Settle();
        var window = s.Window!;
        var last = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text?.StartsWith("Y una marca") == true);
        double Bottom() => last.TranslatePoint(new(0, last.Bounds.Height), window)!.Value.Y;
        Assert.True(Bottom() > window.Height);
        for (int i = 0; i < 100; i++) { window.Scroll(18); s.Settle(); }
        Assert.True(Bottom() < window.Height);
    }

    [AvaloniaFact]
    public void Two_can_be_put_together_and_the_rest_deleted()
    {
        using var s = Later("Primero.", "Segundo.", "Tercero.");
        s.Reports.Selected = s.Reports.Rows[0];
        s.Reports.JoinCommand.Execute(null);
        s.Settle();
        Assert.False(s.Reports.CanSayYes); // not with itself
        s.Shot("reports-joining");
        s.Press(Pad.Down, Pad.Down, Pad.A, Pad.A);
        Assert.Equal(["Primero", "Segundo"], s.Reports.Rows.Select(r => r.Name));
        Assert.Equal("Primero.\n\nTercero.", s.Reports.Text);
        s.Reports.DeleteCommand.Execute(null);
        s.Settle();
        s.Press(Pad.Right, Pad.A, Pad.A); // twice, by mistake
        Assert.Equal(Doing.Publishing, s.Reports.Doing); // which asks. The microphone would not
        s.Press(Pad.A);
        s.Reports.DeleteCommand.Execute(null);
        s.Settle();
        s.Press(Pad.Right, Pad.A);
        Assert.Empty(Noted(s));
        s.Shot("reports-none");
        s.Press(Pad.B);
        Assert.Equal("", s.Main.Library.Waiting);
    }

    [AvaloniaFact]
    public void The_facts_tell_what_the_app_said_and_how_it_ended_the_last_time()
    {
        using var s = new Stage();
        s.Show();
        s.Hub.Tell("No puedo medir.\nMira eso.");
        File.WriteAllText(Facts.CrashPath(s.Handheld.DataFolder), "2026-12-23\nSystem.Exception: boom\n   at somewhere");
        var facts = Facts.Now(s.Hub);
        Assert.Contains("Ningún juego abierto", facts);
        Assert.Contains(facts, f => f.EndsWith("No puedo medir. Mira eso."));
        Assert.Contains(facts, f => f.Contains("boom"));
    }
}
