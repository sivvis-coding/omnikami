using System.Net;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using SkiaSharp;
using SoraKami.App.Models;
using SoraKami.Games;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>Looking through the mods of Nexus Mods, in the tab with the ones of a game.</summary>
public class NexusTests
{
    private const string Saved = "Free camera-1-1-2-1750582212.zip";

    private static GameFolder Full(string more = "\"nexusDomain\":\"full\",", string antiCheat = "none") => new("full", file =>
        file == "game.json" ? $$"""{"id":"full","name":"Full","steamAppId":1,{{more}}"exe":"Full.exe","antiCheat":"{{antiCheat}}"}""" : null);

    private static HttpResponseMessage Says(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };
    private static HttpResponseMessage List(int from, int count, int total) => Says($$$$"""{"data":{"mods":{"totalCount":{{{{total}}}},"nodes":[{{{{string.Join(",", Enumerable.Range(from, count).Select(i =>
        $$"""{"modId":{{i}},"gameId":5,"name":"Cámara libre {{i}}","summary":"Mueve la cámara a donde quieras y quita el temblor al correr.","author":"Alguien","version":"v1.{{i}}","updatedAt":"2026-12-06T12:00:00Z","endorsements":14380,"downloads":894584,"adultContent":false,"status":"published","thumbnailLargeUrl":"https://images.nexusmods.com/{{i}}.png"}"""))}}}}]}}}""");
    private static HttpResponseMessage One(int files = 2)
    {
        var about = JsonSerializer.Serialize("[b]Free camera[/b]\n<br />" + string.Concat(Enumerable.Repeat("It moves the camera wherever you want.\n<br />\n<br />", 30)) + "The end.");
        var all = string.Join(",", Enumerable.Range(1, files).Select(i => $$"""{"fileId":{{i}},"name":"File {{i}}","version":"1.{{i}}","category":"{{(i == files ? "MAIN" : "OPTIONAL")}}","date":1750582212,"sizeInBytes":"22027108","description":"What this one is for.","uri":"{{Saved}}"}"""));
        return Says($$$$"""{"data":{"mod":{"description":{{{{about}}}},"modRequirements":{"nexusRequirements":{"nodes":[{"modName":"Script loader"}]}}},"modFiles":[{{{{all}}}}]}}""");
    }
    private static HttpResponseMessage Picture()
    {
        using var drawing = new SKBitmap(622, 349);
        drawing.Erase(SKColors.SteelBlue);
        return new(HttpStatusCode.OK) { Content = new ByteArrayContent(drawing.Encode(SKEncodedImageFormat.Webp, 80).ToArray()) };
    }

    /// <summary>What Nexus answers to each question. A list has 45 if nothing else is said.</summary>
    private static Func<HttpRequestMessage, HttpResponseMessage> Nexus(Func<HttpResponseMessage>? list = null, Func<HttpResponseMessage>? page = null) => asked =>
        asked.Method == HttpMethod.Get ? Picture() : asked.Content!.ReadAsStringAsync().Result.Contains("modFiles") ? (page ?? (() => One()))() : (list ?? (() => List(1, 20, 45)))();

    private static (Stage, NexusModel) Open(GameFolder game, Func<HttpRequestMessage, HttpResponseMessage>? says = null)
    {
        var s = new Stage([game]);
        s.Handheld.NexusSays = says ?? Nexus();
        s.Show();
        s.Press(Pad.A, Pad.RB);
        return (s, s.Game.Mods.Nexus);
    }

    private static (Stage, NexusModel) Inside(Func<HttpRequestMessage, HttpResponseMessage>? says = null)
    {
        var (s, nexus) = Open(Full(), says);
        s.Press(Pad.A);
        s.Until(() => nexus.Found.Count > 0);
        return (s, nexus);
    }

    private static string? On(Stage s) => s.Focused is Button b ? b.Content as string ?? (b.DataContext as NexusCard)?.Name : s.Focused?.GetType().Name;

    [AvaloniaFact]
    public void All_of_it_can_be_done_with_only_the_gamepad()
    {
        var (s, nexus) = Open(Full());
        using var _ = s;
        s.Game.Mods.Patience = TimeSpan.FromMilliseconds(20);
        Assert.Equal("Ver mods en Nexus", On(s));
        s.Press(Pad.A);
        Assert.Equal("Más valorados", On(s));
        s.Until(() => nexus.Found.Count == 20);
        Assert.Equal("Los 20 más valorados, de 45.", nexus.Status);
        s.Until(() => nexus.Found.All(c => c.Picture.Result is not null));
        s.Shot("nexus");
        s.Press(Pad.Down);
        var from = On(s);
        Assert.StartsWith("Cámara libre ", from);
        s.Press(Pad.Down, Pad.Up, Pad.A);
        s.Until(() => nexus.Files.Count == 2);
        Assert.Equal((from, "También necesita: Script loader.", "Instalar"), (nexus.Mod?.Name, nexus.Needs, On(s)));
        Assert.Equal("File 2", (s.Focused!.DataContext as NexusFileCard)?.Name); // the main one goes first
        s.Shot("nexus-mod");
        // The end of what the author says can be read too.
        var page = s.Window!.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.Name == "OnePage");
        for (int i = 0; i < 200; i++) s.Window!.Scroll(18);
        s.Settle();
        Assert.True(page.Offset.Y > 0 && page.Offset.Y + page.Viewport.Height >= page.Extent.Height - 1);
        s.Press(Pad.A);
        s.Until(() => s.Handheld.Opened.Count > 0);
        Assert.Equal("https://www.nexusmods.com/full/mods/1?tab=files&file_id=2".Replace("mods/1", $"mods/{nexus.Mod!.Mod.Id}"), s.Handheld.Opened.Single());
        Assert.StartsWith("Pulsa «Slow download» en la página.", s.Main.Toast);
        s.Press(Pad.B); // the message
        s.Press(Pad.B);
        Assert.Equal((true, from), (nexus.InList, On(s)));
        s.Press(Pad.B);
        Assert.Equal((false, "Ver mods en Nexus"), (nexus.IsOpen, On(s)));
        s.Press(Pad.B);
        Assert.IsType<LibraryModel>(s.Main.Screen);
    }

    [AvaloniaFact]
    public void Those_for_adults_come_out_only_after_saying_so_in_the_settings()
    {
        var asked = new List<string>();
        var (s, nexus) = Inside(r =>
        {
            if (r.Method == HttpMethod.Get) return Picture();
            var question = r.Content!.ReadAsStringAsync().Result;
            asked.Add(question);
            return question.Contains("adultContent\":[") ? List(1, 1, 1)
                : Says("""{"data":{"mods":{"totalCount":1,"nodes":[{"modId":9,"gameId":5,"name":"Uno de esos","endorsements":14380,"adultContent":true,"status":"published"}]}}}""");
        });
        using var _ = s;
        Assert.Equal("Cámara libre 1", nexus.Found.Single().Name);
        var settings = s.Main.Settings;
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        void Reach(string what) { for (int i = 0; i < 12 && On(s) != what; i++) s.Press(Pad.Down); Assert.Equal(what, On(s)); }
        Reach("Enseñar mods para adultos: no");
        s.Press(Pad.A);
        Assert.Equal((true, "Ahora no"), (settings.AsksAge, On(s))); // pressing twice changes nothing
        s.Shot("settings-adults");
        s.Press(Pad.A);
        Assert.Equal((false, false, "Enseñar mods para adultos: no"), (settings.AsksAge, s.Hub.AdultMods, On(s)));
        s.Press(Pad.A, Pad.B);
        Assert.Equal((false, true), (settings.AsksAge, s.Main.Screen == settings)); // B only leaves the question
        s.Press(Pad.A, Pad.Right, Pad.A);
        Assert.Equal((true, "Enseñar mods para adultos: sí"), (s.Hub.AdultMods, On(s)));

        // The list that was open before is of no use now.
        nexus.Back();
        nexus.OpenCommand.Execute(null);
        s.Until(() => nexus.Found is [{ Name: "Uno de esos" }]);
        Assert.Equal("14.380 apoyos · Para adultos", nexus.Found[0].Likes);
        s.Hub.AdultMods = false;
        nexus.ComeBack();
        Assert.False(nexus.IsOpen); // nobody finds them there when they come back
        s.Hub.AdultMods = true;
        nexus.OpenCommand.Execute(null);
        s.Until(() => nexus.Found is [{ Name: "Uno de esos" }]);
        int before = asked.Count;
        settings.ToggleAdultCommand.Execute(null);
        Assert.False(s.Hub.AdultMods);
        nexus.Back();
        nexus.OpenCommand.Execute(null);
        s.Until(() => nexus.Found is [{ Name: "Cámara libre 1" }]);
        Assert.Equal(before, asked.Count); // that one had just been seen
    }

    /// <summary>In the list, on the page of the first one.</summary>
    private static async Task<NexusFileCard> Read(NexusModel nexus)
    {
        await nexus.Found[0].EnterCommand.ExecuteAsync(null);
        return nexus.Files[0];
    }

    [AvaloniaFact]
    public async Task What_they_go_to_download_is_ready_as_soon_as_it_arrives()
    {
        var (s, nexus) = Inside();
        using var _ = s;
        var mods = s.Game.Mods;
        mods.Patience = TimeSpan.FromMilliseconds(20);
        int shown = 0;
        s.Main.Wanted += () => shown++;
        var file = await Read(nexus);
        var fetch = file.FetchCommand.ExecuteAsync(null);
        s.Until(() => s.Handheld.Opened.Count == 1);
        s.Download("other-9-1-1750582212.zip", "other.dll");
        Assert.True(nexus.IsOpen);
        s.Download(Saved, "camera.dll");
        s.Until(() => fetch.IsCompleted);
        Assert.Equal((false, 1, "Trae código, no solo datos (camera.dll): instálalo solo si te fías de quien lo hizo. Pulsa otra vez para instalarlo.", "Sí, instalar"), (nexus.IsOpen, shown, s.Main.Toast, On(s)));
        Assert.Equal(("Free camera", "De la página de este juego en Nexus, listo para instalar."), s.Focused!.DataContext is ModCard card ? (card.Name, card.State) : default);
        s.Shot("nexus-arrived");
        // Asked for again, there is no need to go anywhere.
        await nexus.OpenCommand.ExecuteAsync(null);
        await (await Read(nexus)).FetchCommand.ExecuteAsync(null);
        Assert.Equal((1, false), (s.Handheld.Opened.Count, nexus.IsOpen));
    }

    [AvaloniaFact]
    public async Task What_arrives_in_the_middle_of_a_game_takes_nobody_out_of_it()
    {
        var (s, nexus) = Inside();
        using var _ = s;
        s.StartGame("Full");
        s.Main.Wanted += () => Assert.Fail("It has come out.");
        s.Download(Saved, "camera.dll");
        await (await Read(nexus)).FetchCommand.ExecuteAsync(null);
        Assert.Equal("Ya ha llegado File 2. Pulsa «Instalar» en «Mods» para ponerlo.", s.Main.Toast);
        Assert.DoesNotContain(s.Game.Mods.Others, c => c.Installed is not null);
    }

    private const string Key = "abcDEF0123456789+/==--xyz";
    private static byte[] Zip(string inside)
    {
        using var all = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(all, System.IO.Compression.ZipArchiveMode.Create)) using (var w = new StreamWriter(zip.CreateEntry(inside).Open())) w.Write("mod");
        return all.ToArray();
    }
    /// <summary>The same as always, and what it says to an account.</summary>
    private static Func<HttpRequestMessage, HttpResponseMessage> WithAccount(byte[] file, Func<HttpResponseMessage>? link = null, bool premium = true, List<string>? asked = null) => r =>
    {
        var where = r.RequestUri!.AbsoluteUri;
        if (where.Contains("/v1/") || where.Contains("cdn")) asked?.Add(where);
        return where.EndsWith("validate.json") ? Says($$"""{"is_premium":{{(premium ? "true" : "false")}},"name":"x"}""")
            : where.Contains("download_link") ? (link ?? (() => Says("""[{"name":"CDN","URI":"https://files.nexus-cdn.com/5/1/file.zip?md5=x"}]""")))()
            : where.Contains("cdn") ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(file) }
            : Nexus(page: () => Says(One().Content.ReadAsStringAsync().Result.Replace("22027108", $"{file.Length}")))(r);
    };

    [AvaloniaFact]
    public async Task With_a_Premium_account_one_press_is_all()
    {
        var asked = new List<string>();
        var (s, nexus) = Inside(WithAccount(Zip("Hair_P.pak"), asked: asked));
        using var _ = s;
        var paks = ModsTests.Unreal(s);
        s.Handheld.NexusKey.Keep(Key);
        var file = await Read(nexus);
        await file.FetchCommand.ExecuteAsync(null);
        Assert.Empty(s.Handheld.Opened);
        Assert.Equal(["https://api.nexusmods.com/v1/games/full/mods/1/files/2/download_link.json", "https://files.nexus-cdn.com/5/1/file.zip?md5=x"], asked);
        Assert.Equal(("Free camera instalado.", "Instalar"), (s.Main.Toast, file.Button));
        Assert.True(File.Exists(Path.Combine(paks, "~mods", "Hair_P.pak")));
    }

    [AvaloniaFact]
    public async Task With_a_Premium_account_code_is_still_asked_about()
    {
        var (s, nexus) = Inside(WithAccount(Zip("camera.dll")));
        using var _ = s;
        s.Handheld.NexusKey.Keep(Key);
        await (await Read(nexus)).FetchCommand.ExecuteAsync(null);
        Assert.StartsWith("Trae código", s.Main.Toast);
        Assert.DoesNotContain(s.Game.Mods.Others, c => c.Installed is not null);
    }

    [AvaloniaFact]
    public async Task One_that_passes_for_a_recommended_one_does_not_go_in_by_itself()
    {
        var game = new GameFolder("full", file => file switch
        {
            "game.json" => """{"id":"full","name":"Full","steamAppId":1,"nexusDomain":"full","exe":"Full.exe","antiCheat":"none"}""",
            "mods.json" => """{"mods":[{"id":"better","name":"Better","what":"Se ve mejor.","url":"https://example.com/better","files":["better.dll"],"into":"","source":"https://example.com"}]}""",
            _ => null,
        });
        var (s, nexus) = Open(game, WithAccount(Zip("better.dll")));
        using var _ = s;
        Assert.Single(s.Game.Mods.Recommended);
        await nexus.OpenCommand.ExecuteAsync(null);
        s.Handheld.NexusKey.Keep(Key);
        await (await Read(nexus)).FetchCommand.ExecuteAsync(null);
        Assert.StartsWith("Trae código, no solo datos (better.dll)", s.Main.Toast);
        Assert.Null(s.Game.Mods.Recommended.Single().Installed);
    }

    [AvaloniaFact]
    public async Task It_waits_for_the_one_that_is_going_in()
    {
        var (s, nexus) = Inside(WithAccount(Zip("Hair_P.pak")));
        using var _ = s;
        ModsTests.Unreal(s);
        s.Handheld.NexusKey.Keep(Key);
        s.Download("Suit.zip", "Suit_P.pak");
        await s.Game.Mods.MoreCommand.ExecuteAsync(null);
        var file = await Read(nexus);
        var suit = s.Game.Mods.Others.Single(c => c.Name == "Suit").InstallCommand;
        await suit.ExecuteAsync(null);
        var first = suit.ExecuteAsync(null);
        Assert.True(s.Game.Mods.Busy);
        await Task.WhenAll(first, file.FetchCommand.ExecuteAsync(null));
        Assert.Equal("Free camera instalado.", s.Main.Toast);
        Assert.Equal(["Free camera", "Suit"], s.Game.Mods.Others.Where(c => c.Installed is not null).Select(c => c.Name).Order());
    }

    [AvaloniaFact]
    public async Task Those_who_leave_meanwhile_know_how_it_has_ended()
    {
        using var go = new ManualResetEventSlim();
        int asked = 0;
        var (s, nexus) = Inside(WithAccount(Zip("Hair_P.pak"), () => { asked++; go.Wait(TimeSpan.FromSeconds(20)); return Says("""[{"URI":"https://files.nexus-cdn.com/a.zip"}]"""); }));
        using var _ = s;
        ModsTests.Unreal(s);
        s.Handheld.NexusKey.Keep(Key);
        var (page, file) = (s.Game, await Read(nexus));
        var fetch = file.FetchCommand.ExecuteAsync(null);
        await file.FetchCommand.ExecuteAsync(null);
        Assert.Equal("Espera a que termine la descarga.", s.Main.Toast);
        s.Main.ToLibraryCommand.Execute(null);
        s.Settle();
        s.Press(Pad.A);
        Assert.Same(page, s.Game); // another would download it again
        s.Main.ToLibraryCommand.Execute(null);
        go.Set();
        await fetch;
        Assert.Equal((1, "Full: File 2 ya está en Descargas. Pulsa otra vez «Instalar» para ponerlo."), (asked, s.Main.Toast));
        s.Settle();
        s.Press(Pad.A);
        await s.Game.Mods.Nexus.OpenCommand.ExecuteAsync(null);
        await (await Read(s.Game.Mods.Nexus)).FetchCommand.ExecuteAsync(null);
        Assert.Equal((1, "Free camera instalado."), (asked, s.Main.Toast));
    }

    [AvaloniaFact]
    public async Task What_Nexus_does_not_give_is_said_and_can_be_asked_for_again()
    {
        bool premium = false;
        var (s, nexus) = Inside(WithAccount(Zip("Hair_P.pak"), () => premium ? Says("""[{"URI":"https://files.nexus-cdn.com/a.zip"}]""") : new(HttpStatusCode.Forbidden)));
        using var _ = s;
        ModsTests.Unreal(s);
        s.Handheld.NexusKey.Keep(Key);
        var file = await Read(nexus);
        await file.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("Nexus no me deja descargarlo con tu cuenta. Si ya no es Premium, desconéctala en Ajustes y lo descargarás en su página.", "Instalar", true), (s.Main.Toast, file.Button, nexus.IsOpen));
        premium = true;
        await file.FetchCommand.ExecuteAsync(null);
        Assert.Equal("Free camera instalado.", s.Main.Toast);
    }

    [AvaloniaFact]
    public async Task The_account_is_connected_and_taken_out_with_the_gamepad()
    {
        bool premium = false;
        using var s = new Stage();
        s.Handheld.NexusSays = r => WithAccount([], premium: premium)(r);
        s.Show();
        var settings = s.Main.Settings;
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        for (int i = 0; i < 12 && On(s) != "Conectar mi cuenta Premium"; i++) s.Press(Pad.Down);
        s.Press(Pad.A);
        Assert.Equal(["https://www.nexusmods.com/users/myaccount?tab=api"], s.Handheld.Opened);
        s.Press(Pad.Right);
        Assert.Equal("Pegar la clave", On(s));
        s.Shot("settings-nexus");
        async Task Paste(string text, string said)
        {
            await s.Window!.Clipboard!.SetTextAsync(text);
            await settings.PasteKeyCommand.ExecuteAsync(null);
            Assert.StartsWith(said, settings.Problems);
        }
        await Paste("https://www.nexusmods.com/users/myaccount", "Lo último que has copiado no es una clave");
        await Paste(Key, "Esa cuenta no es Premium");
        Assert.False(s.Handheld.NexusKey.IsHere);
        premium = true;
        await Paste($" {Key}\r\n", "Conectada.");
        Assert.Equal((Key, false), (s.Handheld.NexusKey.Read(), settings.AsksKey));
        s.Settle();
        Assert.Equal("Desconectar mi cuenta de Nexus", On(s));
        s.Press(Pad.A);
        Assert.Equal((false, "Conectar mi cuenta Premium"), (s.Handheld.NexusKey.IsHere, On(s)));
    }

    [AvaloniaFact]
    public async Task One_that_is_only_data_goes_into_the_game_with_no_other_press()
    {
        var (s, nexus) = Inside();
        using var _ = s;
        var paks = ModsTests.Unreal(s);
        s.Game.Mods.Patience = TimeSpan.FromMilliseconds(20);
        var fetch = (await Read(nexus)).FetchCommand.ExecuteAsync(null);
        s.Until(() => s.Handheld.Opened.Count == 1);
        Assert.EndsWith("En cuanto llegue lo instalo yo.", s.Main.Toast);
        s.Download(Saved, "Hair_P.pak");
        s.Until(() => fetch.IsCompleted);
        Assert.Equal(("Free camera instalado.", "Instalado"), (s.Main.Toast, s.Game.Mods.Others.Single().State));
        Assert.True(File.Exists(Path.Combine(paks, "~mods", "Hair_P.pak")));
    }

    [AvaloniaTheory]
    [InlineData(false, "readme.txt", "Ya ha llegado File 2, pero dentro no veo nada que sepa instalar.")]
    [InlineData(true, "one/dxgi.dll", "Ya ha llegado File 2. Trae 2 versiones: elige una en «Mods».")]
    public async Task What_comes_inside_is_said(bool two, string inside, string said)
    {
        var (s, nexus) = Inside();
        using var _ = s;
        s.Download(Saved, two ? [inside, "two/dxgi.dll"] : [inside]);
        await (await Read(nexus)).FetchCommand.ExecuteAsync(null);
        Assert.Equal(said, s.Main.Toast);
    }

    [AvaloniaFact]
    public async Task Nobody_waits_for_it_once_the_player_has_gone()
    {
        var (s, nexus) = Inside();
        using var _ = s;
        s.Game.Mods.Patience = TimeSpan.FromMilliseconds(20);
        var file = await Read(nexus);
        var first = file.FetchCommand.ExecuteAsync(null);
        s.Until(() => s.Handheld.Opened.Count == 1);
        var second = nexus.Files[1].FetchCommand.ExecuteAsync(null); // the last one is the one that counts
        s.Until(() => first.IsCompleted);
        Assert.False(second.IsCompleted);
        s.Main.ToLibraryCommand.Execute(null);
        s.Until(() => second.IsCompleted);
    }

    [AvaloniaFact]
    public async Task The_page_of_the_mod_can_be_opened_for_the_rest()
    {
        var (s, nexus) = Inside();
        using var _ = s;
        await Read(nexus);
        nexus.OpenPageCommand.Execute(null);
        Assert.Equal(["https://www.nexusmods.com/full/mods/1"], s.Handheld.Opened);
        // What has been downloaded meanwhile comes out by looking again, even though it is not known. What is for other games does not.
        s.Download("mine.zip", "mine.dll");
        s.Download("theirs.zip", "Theirs_P.pak", "Theirs_P.ucas", "Theirs_P.utoc");
        await s.Game.Mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["mine"], s.Game.Mods.Others.Select(c => c.Name));
    }

    [AvaloniaFact]
    public async Task A_page_that_does_not_come_is_said_and_can_be_asked_for_again()
    {
        bool offline = true;
        var (s, nexus) = Inside(Nexus(page: () => offline ? throw new HttpRequestException("offline") : One(files: 0)));
        using var _ = s;
        await nexus.Found[0].EnterCommand.ExecuteAsync(null);
        s.Settle();
        Assert.Equal(("No he podido llegar a Nexus. Mira la conexión y prueba otra vez.", "Ver su página en Nexus"), (nexus.PageStatus, On(s)));
        s.Press(Pad.B);
        offline = false;
        await nexus.Found[0].EnterCommand.ExecuteAsync(null);
        Assert.Equal("No tiene ningún archivo que descargar.", nexus.PageStatus);
    }

    [AvaloniaFact]
    public async Task The_page_that_comes_late_is_not_shown_in_another()
    {
        using var go = new ManualResetEventSlim();
        int asked = 0;
        var (s, nexus) = Inside(Nexus(page: () => { if (Interlocked.Increment(ref asked) > 1) return One(files: 1); go.Wait(TimeSpan.FromSeconds(20)); return One(files: 5); }));
        using var _ = s;
        var first = nexus.Found[0].EnterCommand.ExecuteAsync(null);
        s.Until(() => Volatile.Read(ref asked) == 1);
        s.Press(Pad.B);
        await nexus.Found[1].EnterCommand.ExecuteAsync(null);
        go.Set();
        await first;
        Assert.Equal((1, "Cámara libre 2"), (nexus.Files.Count, nexus.Mod?.Name));
    }

    [AvaloniaFact]
    public async Task Looks_for_what_is_written()
    {
        var (s, nexus) = Inside(Nexus(() => List(1, 3, 3)));
        using var _ = s;
        nexus.Text = "";
        var hint = s.Window!.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Placeholder");
        Assert.Equal(1, hint.Opacity); // nothing faint
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal("Escribe parte del nombre, en inglés.", nexus.Status);
        nexus.Text = "camera";
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal((3, "3 mods con «camera».", false), (nexus.Found.Count, nexus.Status, nexus.HasMore));
        Assert.StartsWith("De Alguien · versión 1.1 · actualizado el ", nexus.Found[0].Details);
        s.Handheld.NexusSays = _ => throw new HttpRequestException("offline");
        nexus.Text = "other";
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal((0, "No he podido llegar a Nexus. Mira la conexión y prueba otra vez."), (nexus.Found.Count, nexus.Status));
        s.Handheld.NexusSays = Nexus(() => List(1, 0, 0));
        await nexus.SearchCommand.ExecuteAsync(null);
        Assert.Equal("No hay ninguno con «other». Prueba con otra palabra, en inglés.", nexus.Status);
    }

    /// <summary>The keyboard that Windows puts on the screen deletes with X, and its space is Y.</summary>
    [AvaloniaFact]
    public void Writing_with_the_gamepad_neither_opens_the_game_nor_the_microphone()
    {
        var (s, _) = Inside();
        using var __ = s;
        s.Window!.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible).Focus();
        s.Press(Pad.X, Pad.Y);
        Assert.Empty(s.Handheld.Opened);
        Assert.False(s.Game.Mods.Hearing);
        s.Press(Pad.Down, Pad.Y); // now it is the button to talk
        Assert.True(s.Game.Mods.Hearing);
    }

    [AvaloniaFact]
    public async Task There_may_be_more()
    {
        var (s, nexus) = Inside(Nexus(() => List(1, 20, 23)));
        using var _ = s;
        await nexus.NewestCommand.ExecuteAsync(null);
        Assert.Equal((20, true), (nexus.Found.Count, nexus.HasMore));
        s.Handheld.NexusSays = Nexus(() => List(20, 3, 23)); // a new one has pushed the rest down
        await nexus.MoreCommand.ExecuteAsync(null);
        Assert.Equal((22, "22 mods más recientes.", false), (nexus.Found.Count, nexus.Status, nexus.HasMore));
    }

    [AvaloniaFact]
    public async Task The_last_thing_that_is_asked_for_wins()
    {
        using var go = new ManualResetEventSlim();
        int asked = 0;
        var (s, nexus) = Open(Full(), Nexus(() => { if (Interlocked.Increment(ref asked) > 1) return List(9, 1, 1); go.Wait(TimeSpan.FromSeconds(20)); return List(1, 5, 5); }));
        using var _ = s;
        var first = nexus.OpenCommand.ExecuteAsync(null);
        s.Until(() => Volatile.Read(ref asked) == 1);
        await nexus.NewestCommand.ExecuteAsync(null);
        go.Set();
        await first;
        Assert.Equal((9, "1 mod más recientes."), (nexus.Found.Single().Mod.Id, nexus.Status));
    }

    [AvaloniaFact]
    public void Those_who_ask_for_more_see_what_happens_and_go_on_from_there()
    {
        var (s, nexus) = Inside(Nexus(() => List(1, 20, 60)));
        using var _ = s;
        Control Chosen() => (Control)s.Focused!;
        bool InSight(Control c)
        {
            var page = c.GetVisualAncestors().OfType<ScrollViewer>().Last();
            return c.TranslatePoint(new(0, 0), page) is { Y: >= 0 } top && top.Y + c.Bounds.Height <= page.Bounds.Height;
        }
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MoreButton").Focus();
        s.Settle();
        s.Handheld.NexusSays = _ => throw new HttpRequestException("offline");
        s.Press(Pad.A);
        s.Until(() => nexus.MoreStatus.StartsWith("No he podido"));
        s.Shot("nexus-more-offline");
        var said = s.Window!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == nexus.MoreStatus);
        Assert.True(said.IsEffectivelyVisible && InSight(said) && InSight(Chosen()));
        s.Handheld.NexusSays = Nexus(() => List(21, 20, 60));
        s.Press(Pad.A);
        s.Until(() => nexus.Found.Count == 40);
        Assert.Equal(("", 21), (nexus.MoreStatus, (Chosen().DataContext as NexusCard)?.Mod.Id));
        Assert.True(InSight(Chosen()));
    }

    [AvaloniaFact]
    public void The_arrow_goes_back_one_step_and_the_advice_to_the_mods_of_the_game()
    {
        var (s, nexus) = Inside();
        using var _ = s;
        s.Main.LeaveCommand.Execute(null);
        Assert.Equal((false, true), (nexus.IsOpen, s.Main.Screen is GameModel));
        nexus.OpenCommand.Execute(null);
        s.Press(Pad.RB);
        Assert.True(nexus.IsOpen); // it is still there when they come back
        s.Main.LeaveCommand.Execute(null);
        Assert.IsType<LibraryModel>(s.Main.Screen);
    }

    public static TheoryData<string, GameFolder> Without => new() { { "knowing what Nexus calls it", Full("") }, { "being safe", Full(antiCheat: "present") } };

    [AvaloniaTheory, MemberData(nameof(Without), DisableDiscoveryEnumeration = true)]
    public void Without_all_that_it_needs_it_is_not_there(string what, GameFolder game)
    {
        var (s, nexus) = Open(game);
        using var _ = s;
        Assert.False(nexus.Shown || s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ToNexus").IsEffectivelyVisible, $"It is there without {what}.");
    }

    [AvaloniaFact]
    public void Nothing_is_asked_until_the_player_goes_there()
    {
        int asked = 0;
        var (s, _) = Open(Full(), _ => { asked++; return List(1, 1, 1); });
        using var _1 = s;
        Assert.Equal(0, asked);
    }

    [AvaloniaFact]
    public async Task What_is_looked_for_stays_out_of_the_reports()
    {
        var (s, nexus) = Inside();
        using var _ = s;
        s.StartGame("Full");
        nexus.Text = "camera";
        await nexus.SearchCommand.ExecuteAsync(null);
        nexus.Found.Clear();
        Assert.DoesNotContain("camera", string.Join("\n", Facts.Now(s.Hub).Concat(Facts.Of(s.Game, null))));
    }
}
