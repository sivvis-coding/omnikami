using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using OmniKami.App.Models;
using OmniKami.Games;
using OmniKami.Windows;

namespace OmniKami.App.Tests;

/// <summary>Looking for mods on Nexus Mods, in the tab with the ones of a game.</summary>
public class NexusTests
{
    private const string Key = "a-key-of-the-player-0123456789";

    private static GameFolder Full(string more = "\"nexusDomain\":\"full\",", string antiCheat = "none") => new("full", file =>
        file == "game.json" ? $$"""{"id":"full","name":"Full","steamAppId":1,{{more}}"exe":"Full.exe","antiCheat":"{{antiCheat}}"}""" : null);

    private static HttpResponseMessage Page(int from, int count, int total) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$$$"""{"data":{"mods":{"totalCount":{{{{total}}}},"nodes":[{{{{string.Join(",", Enumerable.Range(from, count).Select(i =>
            $$"""{"modId":{{i}},"name":"Cámara libre {{i}}","summary":"Mueve la cámara a donde quieras y quita el temblor al correr.","author":"Alguien","version":"v1.{{i}}","updatedAt":"2026-12-06T12:00:00Z","endorsements":14380,"downloads":894584,"adultContent":false,"status":"published"}"""))}}}}]}}}"""),
    };

    private static (Stage, NexusModel) Open(GameFolder game, Func<string?>? key = null, Func<HttpRequestMessage, HttpResponseMessage>? says = null)
    {
        var s = new Stage([game]);
        s.Handheld.NexusKey = key ?? (() => Key);
        if (says is not null) s.Handheld.NexusSays = says;
        s.Show();
        s.Press(Pad.A, Pad.RB);
        return (s, s.Game.Mods.Nexus);
    }

    private static bool Seen(Stage s) => s.Window!.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "Nexus").IsEffectivelyVisible;

    [AvaloniaFact]
    public async Task Finds_them_and_opens_their_page()
    {
        var (s, nexus) = Open(Full());
        using var _ = s;
        s.Handheld.NexusSays = _ => Page(1, 3, 3);
        Assert.True(Seen(s));
        nexus.Text = "camera";
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal((3, "3 mods con «camera».", false), (nexus.Found.Count, nexus.Status, nexus.HasMore));
        Assert.StartsWith("De Alguien · versión 1.1 · actualizado el ", nexus.Found[0].Details);
        s.Settle();
        nexus.Found[1].OpenCommand.Execute(null);
        Assert.Equal(["https://www.nexusmods.com/full/mods/2?tab=files"], s.Handheld.Opened);
        // What has been downloaded meanwhile comes out by looking again, even though it is not known.
        s.Download("camera.zip", "camera.dll");
        await s.Game.Mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("camera", s.Game.Mods.Others.Single().Name);
    }

    [AvaloniaFact]
    public void It_can_be_used_with_only_the_gamepad()
    {
        var (s, nexus) = Open(Full());
        using var _ = s;
        s.Handheld.NexusSays = _ => Page(1, 20, 45);
        s.Press(Pad.Down);
        var hint = Assert.IsType<TextBox>(s.Focused).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Placeholder");
        Assert.Equal(1, hint.Opacity); // nothing faint
        s.Press(Pad.A);
        Assert.Equal("Escribe parte del nombre, en inglés.", nexus.Status);
        s.Press(Pad.Down);
        Assert.Equal("Más valorados", (s.Focused as Button)?.Content);
        s.Press(Pad.A);
        s.Until(() => nexus.Found.Count == 20);
        Assert.Equal("Los 20 más valorados, de 45.", nexus.Status);
        s.Shot("nexus");
        s.Press(Pad.Down);
        Assert.Equal("Ver en Nexus", (s.Focused as Button)?.Content);
        s.Shot("nexus-found");
        s.Press(Pad.A);
        Assert.Equal("https://www.nexusmods.com/full/mods/1?tab=files", s.Handheld.Opened.Single());
    }

    [AvaloniaFact]
    public async Task There_may_be_more()
    {
        var (s, nexus) = Open(Full());
        using var _ = s;
        s.Handheld.NexusSays = _ => Page(1, 20, 23);
        await nexus.NewestCommand.ExecuteAsync(null);
        Assert.Equal((20, true), (nexus.Found.Count, nexus.HasMore));
        s.Handheld.NexusSays = _ => Page(20, 3, 23); // a new one has pushed the rest down
        await nexus.MoreCommand.ExecuteAsync(null);
        Assert.Equal((22, "22 mods más recientes.", false), (nexus.Found.Count, nexus.Status, nexus.HasMore));
    }

    [AvaloniaFact]
    public async Task The_last_thing_that_is_asked_for_wins()
    {
        var (s, nexus) = Open(Full());
        using var _ = s;
        using var go = new ManualResetEventSlim();
        int asked = 0;
        s.Handheld.NexusSays = _ => { if (Interlocked.Increment(ref asked) > 1) return Page(9, 1, 1); go.Wait(TimeSpan.FromSeconds(20)); return Page(1, 5, 5); };
        var first = nexus.LikedCommand.ExecuteAsync(null);
        s.Until(() => Volatile.Read(ref asked) == 1);
        await nexus.NewestCommand.ExecuteAsync(null);
        go.Set();
        await first;
        Assert.Equal((9, "1 mod más recientes."), (nexus.Found.Single().Id, nexus.Status));
    }

    [AvaloniaFact]
    public async Task When_Nexus_fails_the_rest_goes_on()
    {
        var (s, nexus) = Open(Full());
        using var _ = s;
        s.Handheld.NexusSays = _ => Page(1, 3, 3);
        await nexus.LikedCommand.ExecuteAsync(null);
        s.Handheld.NexusSays = _ => throw new HttpRequestException("offline");
        nexus.Text = "camera";
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal((0, "No he podido llegar a Nexus. Mira la conexión y prueba otra vez."), (nexus.Found.Count, nexus.Status));
        s.Download("other.zip", "other.dll");
        await s.Game.Mods.MoreCommand.ExecuteAsync(null);
        Assert.Single(s.Game.Mods.Others);
        s.Handheld.NexusSays = _ => Page(1, 0, 0);
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal("No hay ninguno con «camera». Prueba con otra palabra, en inglés.", nexus.Status);
    }

    [AvaloniaFact]
    public void Those_who_ask_for_more_see_what_happens_and_go_on_from_there()
    {
        var (s, nexus) = Open(Full(), says: _ => Page(1, 20, 60));
        using var _ = s;
        Control Chosen() => (Control)s.Focused!;
        bool InSight(Control c)
        {
            var page = c.GetVisualAncestors().OfType<ScrollViewer>().Last();
            return c.TranslatePoint(new(0, 0), page) is { Y: >= 0 } top && top.Y + c.Bounds.Height <= page.Bounds.Height;
        }
        nexus.LikedCommand.Execute(null);
        s.Until(() => nexus.Found.Count == 20);
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MoreOnNexus").Focus();
        s.Settle();
        s.Handheld.NexusSays = _ => throw new HttpRequestException("offline");
        s.Press(Pad.A);
        s.Until(() => nexus.MoreStatus.StartsWith("No he podido"));
        s.Shot("nexus-more-offline");
        var said = s.Window!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == nexus.MoreStatus);
        Assert.True(said.IsEffectivelyVisible && InSight(said) && InSight(Chosen()));
        s.Handheld.NexusSays = _ => Page(21, 20, 60);
        s.Press(Pad.A);
        s.Until(() => nexus.Found.Count == 40);
        Assert.Equal(("", 21), (nexus.MoreStatus, (Chosen().DataContext as NexusCard)?.Id));
        Assert.True(InSight(Chosen()));
    }

    [AvaloniaFact]
    public async Task Opening_a_page_does_not_bring_what_is_for_other_games()
    {
        var (s, nexus) = Open(Full(), says: _ => Page(1, 1, 1));
        using var _ = s;
        await nexus.LikedCommand.ExecuteAsync(null);
        nexus.Found[0].OpenCommand.Execute(null);
        s.Download("mine.zip", "mine.dll");
        s.Download("theirs.zip", "Theirs_P.pak", "Theirs_P.ucas", "Theirs_P.utoc");
        await s.Game.Mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal(["mine"], s.Game.Mods.Others.Select(c => c.Name));
    }

    [AvaloniaFact]
    public void A_key_that_cannot_be_used_is_said_and_the_rest_goes_on()
    {
        var (s, nexus) = Open(Full(), () => throw new PlayerException("No es una clave."));
        using var _ = s;
        Assert.False(Seen(s));
        Assert.Contains("No es una clave.", s.Game.Mods.Warning);
        Assert.True(s.Game.Mods.Ready);
        Assert.Equal("Buscar otro archivo en Descargas", s.Game.Mods.MoreText);
    }

    public static TheoryData<string, GameFolder, string?> Without => new()
    {
        { "a key", Full(), null }, { "knowing what Nexus calls it", Full(""), Key }, { "being safe", Full(antiCheat: "present"), Key },
    };

    [AvaloniaTheory, MemberData(nameof(Without), DisableDiscoveryEnumeration = true)]
    public void Without_all_that_it_needs_it_is_not_there_and_asks_nothing(string what, GameFolder game, string? key)
    {
        bool asked = false;
        var (s, _) = Open(game, () => key, _ => { asked = true; return Page(1, 1, 1); });
        using var _1 = s;
        Assert.False(Seen(s) || asked, $"It is there without {what}.");
    }

    [AvaloniaFact]
    public async Task The_key_and_what_is_looked_for_stay_out_of_the_reports()
    {
        var (s, nexus) = Open(Full());
        using var _ = s;
        s.StartGame("Full");
        s.Handheld.NexusSays = _ => new(HttpStatusCode.Unauthorized);
        nexus.Text = "camera";
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal("Nexus no acepta tu clave. Copia la de tu cuenta otra vez.", nexus.Status);
        nexus.Found.Clear();
        var facts = string.Join("\n", Facts.Now(s.Hub).Concat(Facts.Of(s.Game, null)));
        Assert.DoesNotContain(Key, facts);
        Assert.DoesNotContain("camera", facts);
    }
}
