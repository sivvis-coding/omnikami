using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Games;
using SoraKami.Mods;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>The tab with the mods of a game.</summary>
public class ModsTests
{
    private const string Cool = "Parece de otro juego. Trae ficheros del motor Unreal, y este juego no lo usa.";

    private static ModsModel Open(Stage s)
    {
        s.Show();
        s.Press(Pad.A, Pad.RB);
        return s.Game.Mods;
    }

    /// <summary>Each one a day older than the one before.</summary>
    private static void Downloads(Stage s, params (string Name, string[] Files)[] all)
    {
        foreach (var (i, (name, files)) in all.Index())
        {
            s.Download(name, files);
            File.SetLastWriteTime(Path.Combine(s.Handheld.Downloads, name), DateTime.Today.AddDays(-i));
        }
    }

    [AvaloniaFact]
    public async Task Downloads_that_are_for_other_games_are_not_offered()
    {
        using var s = new Stage();
        Downloads(s, ("cool.zip", ["Cool_P.pak", "Cool_P.ucas", "Cool_P.utoc"]), ("suits.zip", ["SB/Content/Paks/~mods/suits.pak"]));
        var mods = Open(s);
        Assert.Equal((0, "Buscar otro archivo en Descargas"), (mods.Others.Count, mods.MoreText));
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal((0, "Ver también 2 que parecen de otros juegos", "Solo hay 2, y parecen de otros juegos."), (mods.Others.Count, mods.MoreText, s.Main.Toast));
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal([("cool", Cool), ("suits", Cool)], mods.Others.Select(c => (c.Name, c.State)));
        Assert.Equal((null, "Los últimos parecen de otros juegos. Míralos bien antes de instalarlos."), (mods.MoreText, s.Main.Toast));
        s.Shot("mods-of-others");
        await mods.Others[0].InstallCommand.ExecuteAsync(null);
        Assert.Equal(Cool + " No conozco este mod. ¿Seguro que es para Full? Pulsa otra vez para instalarlo.", s.Main.Toast);
    }

    private static GameFolder Published => new("full", f => f == "mods.json" ? Stage.Full.Read(f)!.Replace("https://example.com/better\"", "https://github.com/someone/better/releases\"") : Stage.Full.Read(f));

    /// <summary>Its author has a version of the recommended mod to download.</summary>
    private static void Publish(Stage s)
    {
        s.Download("better-2.zip", "better.dll");
        var zip = Path.Combine(s.Root, "better-2.zip");
        File.Move(Path.Combine(s.Handheld.Downloads, "better-2.zip"), zip);
        s.Handheld.AuthorSays = asked => new() { Content = asked.RequestUri!.Host == "api.github.com" ? new StringContent($$"""
            [{"tag_name":"v2","assets":[{"name":"better-2.zip","size":{{new FileInfo(zip).Length}},"browser_download_url":"https://github.com/someone/better/releases/download/v2/better-2.zip"}]}]
            """) : new ByteArrayContent(File.ReadAllBytes(zip)) };
    }

    [AvaloniaFact]
    public async Task A_recommended_one_is_brought_from_its_author_and_installed()
    {
        using var s = new Stage([Published]);
        Publish(s);
        var mods = Open(s);
        var card = mods.Recommended.Single();
        Assert.Equal((true, true, "Lo descargo yo de la página de su autor."), (card.CanInstall, card.CanOpen, card.State));
        s.Shot("mods-to-bring");
        await card.InstallCommand.ExecuteAsync(null);
        Assert.StartsWith("He descargado Better v2, de github.com/someone/better.", s.Main.Toast);
        Assert.False(File.Exists(Path.Combine(s.GameFolder, "bin", "better.dll"))); // it has only asked
        Assert.Equal("Sí, instalar", card.InstallText);
        await card.InstallCommand.ExecuteAsync(null);
        s.Settle();
        Assert.True(File.Exists(Path.Combine(s.GameFolder, "bin", "better.dll")));
        Assert.Equal("Instalado", mods.Recommended.Single().State);
        Assert.Empty(Directory.GetFiles(Path.Combine(s.Handheld.DataFolder, "mod-downloads"), "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFiles(s.Handheld.Downloads));
    }

    [AvaloniaFact]
    public async Task Looking_again_while_it_is_brought_loses_nothing()
    {
        using var s = new Stage([Published]);
        using var go = new ManualResetEventSlim();
        s.Handheld.AuthorSays = _ => { go.Wait(TimeSpan.FromSeconds(20)); return new() { Content = new StringContent("[]") }; };
        var mods = Open(s);
        var bringing = mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        Assert.Equal(("Descargando…", "Descargando Better…"), (mods.Recommended.Single().State, s.Main.Toast));
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Descargando…", mods.Recommended.Single().State);
        await mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        Assert.Equal("Espera a que termine la descarga.", s.Main.Toast);
        go.Set();
        await bringing;
        Assert.StartsWith("No sé cuál", s.Main.Toast);
        Assert.Equal("Lo descargo yo de la página de su autor.", mods.Recommended.Single().State);
    }

    [AvaloniaFact]
    public async Task What_has_been_brought_waits_for_a_yes_after_looking_again()
    {
        using var s = new Stage([Published]);
        Publish(s);
        var mods = Open(s);
        await mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        await mods.RefreshCommand.ExecuteAsync(null);
        var card = mods.Recommended.Single();
        Assert.Equal("Sí, instalar", card.InstallText);
        Directory.Delete(Path.Combine(s.Handheld.DataFolder, "mod-downloads"), true); // somebody has cleaned
        await card.InstallCommand.ExecuteAsync(null);
        s.Settle();
        Assert.Equal("Instalado", mods.Recommended.Single().State);
    }

    [AvaloniaFact]
    public async Task Without_connection_or_with_the_game_open_nothing_is_brought()
    {
        using var s = new Stage([Published]);
        var card = Open(s).Recommended.Single();
        await card.InstallCommand.ExecuteAsync(null);
        Assert.StartsWith("No he podido descargarlo.", s.Main.Toast);
        Assert.Equal((null, "Instalar"), (card.Doing, card.InstallText));
        int asked = 0;
        s.Handheld.AuthorSays = _ => { asked++; return new(); };
        s.StartGame("Full");
        await s.Game.Mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        Assert.Equal(0, asked);
    }

    private static void Ask(Stage s, string words)
    {
        s.Handheld.Voice.Says = words;
        s.Press(Pad.Y);
        Assert.True(s.Game.Mods.Hearing);
        s.Until(() => s.Game.Mods is { Hearing: false, Busy: false });
    }

    [AvaloniaFact]
    public void A_mod_can_be_asked_for_out_loud()
    {
        using var s = new Stage([Published]);
        Publish(s);
        var mods = Open(s);
        s.Shot("mods-ask");
        Ask(s, "Oye, instálame el Beter.");
        Assert.StartsWith("He descargado Better v2", s.Main.Toast);
        Assert.Equal("Sí, instalar", (s.Focused as Button)?.Content); // and it is under the thumb
        Assert.False(File.Exists(Path.Combine(s.GameFolder, "bin", "better.dll")));
        s.Press(Pad.A);
        s.Until(() => !mods.Busy && mods.Recommended.Single().State == "Instalado");
        Ask(s, "Better");
        Assert.Equal("Better ya está en el juego.", s.Main.Toast);
    }

    [AvaloniaFact]
    public void One_that_is_not_recommended_is_looked_for_by_the_player()
    {
        using var s = new Stage([Known]);
        var mods = Open(s);
        Ask(s, "Ponme un mod de trajes.");
        Assert.Equal("«trajes» no está entre los recomendados. Pulsa «Buscar» y lo busco en Nexus.", s.Main.Toast);
        Assert.True(mods.Browsing);
        Ask(s, "No instales el Better.");
        Assert.StartsWith("He entendido «No instales el Better.».", s.Main.Toast);
        Assert.DoesNotContain(Facts.Now(s.Hub), f => f.Contains("Better.»") || f.Contains("trajes")); // what is heard is not for a public report
        Assert.Empty(s.Handheld.Opened);
        Assert.False(mods.Busy);
    }

    [AvaloniaFact]
    public void Leaving_the_page_does_not_forget_that_a_mod_is_being_put()
    {
        using var s = new Stage([Published]);
        var goes = new TaskCompletionSource();
        Publish(s);
        s.Handheld.AuthorWaits = goes.Task;
        var mods = Open(s);
        var page = s.Game;
        s.Until(() => mods.Recommended.Single().CanInstall);
        mods.Recommended.Single().InstallCommand.Execute(null);
        Assert.True(mods.Busy && s.Hub.ChangingMods);
        s.Press(Pad.B, Pad.B); // the first closes the message that it has begun
        Assert.True(s.Main.InLibrary);
        s.Main.Play(s.Main.Library.Games.First(g => g.Game.Profile.Id == page.Game.Profile.Id));
        Assert.Same(mods, s.Game.Mods);
        Assert.StartsWith("Espera a que acabe con el mod", s.Main.Toast);
        goes.SetResult();
        s.Until(() => !mods.Busy);
        Assert.False(s.Hub.ChangingMods);
        s.Main.Back(); s.Main.Back();
        s.Main.Play(s.Main.Library.Games.First(g => g.Game.Profile.Id == page.Game.Profile.Id));
        Assert.NotSame(mods, s.Game.Mods);
    }

    [AvaloniaFact]
    public void What_was_left_unpacked_is_deleted_when_it_starts()
    {
        using var s = new Stage();
        var left = Directory.CreateDirectory(Path.Combine(s.Hub.Unpacking, "x", "y"));
        File.WriteAllText(Path.Combine(left.FullName, "a.dll"), "");
        s.Hub.Tidy();
        Assert.Empty(Directory.GetDirectories(s.Hub.Unpacking));
    }

    [AvaloniaFact]
    public void Talking_alone_puts_nothing_in_the_game()
    {
        using var s = new Stage();
        s.Download("better-1.zip", "better.dll");
        var mods = Open(s);
        for (int i = 0; i < 2; i++) // saying it again is not a yes either
        {
            Ask(s, "Instálame el Better.");
            Assert.Equal(("Sí, instalar", "Descargado, listo para instalar: better-1.zip"), ((s.Focused as Button)?.Content, mods.Recommended.Single().State));
        }
        s.Press(Pad.A);
        s.Until(() => !mods.Busy && mods.Recommended.Single().State == "Instalado");
    }

    [AvaloniaFact]
    public void What_is_said_goes_to_Nexus_only_with_a_button()
    {
        using var s = new Stage([Known]);
        int asked = 0;
        s.Handheld.NexusSays = _ => { asked++; throw new HttpRequestException("offline"); };
        var mods = Open(s);
        Ask(s, "Ponme un mod de trajes.");
        Assert.Equal((0, "trajes", "Buscar"), (asked, mods.Nexus.Text, (s.Focused as Button)?.Content));
        s.Press(Pad.A);
        s.Until(() => asked == 1);
    }

    [AvaloniaFact]
    public void What_is_said_is_for_nobody_once_the_player_has_gone()
    {
        using var s = new Stage([Published]);
        int asked = 0;
        s.Handheld.AuthorSays = _ => { asked++; return new(); };
        s.Handheld.Voice.Says = "Instálame el Better";
        var mods = Open(s);
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid);
        Assert.False(s.Window!.GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == "0").IsEffectivelyEnabled); // nor with a finger
        s.Main.Away(); // another window
        Assert.False(mods.Hearing);
        s.Until(() => !s.Handheld.Voice.IsOpen);
        for (int i = 0; i < 20; i++) { Thread.Sleep(10); s.Settle(); }
        Assert.Equal((0, "", false), (asked, s.Main.Toast, mods.Busy));
    }

    [AvaloniaFact]
    public void While_it_listens_only_B_leaves_it()
    {
        using var s = new Stage([Published]);
        s.Handheld.Voice.Speed = 5;
        s.Handheld.Voice.Says = "Instálame el Better";
        var mods = Open(s);
        s.Press(Pad.Y);
        s.Until(() => s.HalfSaid);
        s.Shot("mods-hearing");
        s.Press(Pad.RB);
        Assert.Equal((1, true), (s.Game.Tab, mods.Hearing));
        s.Press(Pad.B);
        s.Until(() => !mods.Hearing);
        Assert.Equal((true, ""), (s.Main.InGame, s.Main.Toast));
        s.Press(Pad.RB, Pad.Y); // elsewhere it does nothing
        Assert.False(mods.Hearing);
        Assert.False(s.Handheld.Voice.IsOpen);
    }

    private static GameFolder Known => new("full", f => f == "game.json" ? Stage.Full.Read(f)!.Replace("\"steamAppId\":1", "\"steamAppId\":1,\"nexusDomain\":\"fullgame\"") : Stage.Full.Read(f));

    [AvaloniaFact]
    public void Asking_for_a_recommended_one_leaves_Nexus()
    {
        using var s = new Stage([Known]);
        s.Download("better-1.zip", "better.dll");
        var mods = Open(s);
        Ask(s, "Ponme un mod de trajes.");
        Assert.True(mods.Browsing);
        Ask(s, "Instálame el Better.");
        s.Until(() => mods.Recommended[0].Asked is not null);
        Assert.Equal((true, "Sí, instalar"), (mods.Listing, (s.Focused as Button)?.Content));
    }

    [AvaloniaFact]
    public void The_recommended_one_comes_out_by_itself()
    {
        using var s = new Stage();
        Downloads(s, ("mystery.zip", ["cool.dll"]), ("better-1.zip", ["better.dll"]));
        var mods = Open(s);
        Assert.Equal("Descargado, listo para instalar: better-1.zip", mods.Recommended.Single().State);
        Assert.Empty(mods.Others);
    }

    [AvaloniaFact]
    public async Task An_unknown_one_can_be_installed_by_asking_for_it()
    {
        using var s = new Stage();
        Downloads(s, ("mystery.zip", ["cool.dll"]), ("strange.zip", ["strange.dll"]), ("cool.zip", ["Cool.ucas"]));
        var mods = Open(s);
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal([("mystery", "No sé para qué juego es."), ("strange", "No sé para qué juego es.")], mods.Others.Select(c => (c.Name, c.State)));
        Assert.Equal(("He encontrado 2 archivos más.", "Ver también 1 que parece de otro juego"), (s.Main.Toast, mods.MoreText));
        s.Shot("mods-unknown");
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(2, mods.Others.Count); // still looking
        for (int i = 0; i < 2; i++) await mods.Others[0].InstallCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(s.GameFolder, "bin", "cool.dll")));
        Assert.Equal([("mystery", "Instalado")], mods.Others.Select(c => (c.Name, c.State))); // it has been found
        Assert.Equal("Buscar otro archivo en Descargas", mods.MoreText);
    }

    [AvaloniaFact]
    public async Task An_older_download_of_a_recommended_one_goes_in_as_what_it_is()
    {
        using var s = new Stage();
        Downloads(s, ("better-2.zip", ["better.dll"]), ("better-1.zip", ["better.dll"]));
        var mods = Open(s);
        Assert.Contains("better-2.zip", mods.Recommended.Single().State);
        await mods.MoreCommand.ExecuteAsync(null);
        var older = mods.Others.Single();
        Assert.Equal(("better-1", $"Es Better, descargado el {DateTime.Today.AddDays(-1):d}. Hay otro más reciente."), (older.Name, older.What));
        await older.InstallCommand.ExecuteAsync(null);
        Assert.Equal("Instalado", mods.Recommended.Single().State);
    }

    private static string Beside(Stage s, string file, string text = "mine")
    {
        var path = Path.Combine(s.GameFolder, "bin", file);
        File.WriteAllText(path, text);
        return path;
    }

    [AvaloniaFact]
    public void One_put_by_hand_comes_out_and_goes_back_with_the_gamepad()
    {
        using var s = new Stage();
        var file = Beside(s, "better.dll");
        var mods = Open(s);
        void Press(string button)
        {
            Assert.Equal(button, (s.Focused as Button)?.Content);
            s.Press(Pad.A);
            s.Until(() => !mods.Busy && !mods.Reading);
            s.Settle();
        }
        Press("Quitar");
        Assert.True(File.Exists(file)); // it only asks
        Assert.Equal("Sacaré del juego better.dll. Lo guardo, y con «Devolver» vuelve a su sitio. No sé qué había antes. Si falta algo, repara el juego desde su tienda: en Steam, «Verificar integridad de los archivos». "
            + "Pulsa otra vez para quitarlo.", s.Main.Toast);
        s.Shot("mods-taking-out");
        Press("Sí, quitar");
        Assert.False(File.Exists(file));
        Assert.Equal("Better quitado y guardado. Con «Devolver» vuelve al juego.", s.Main.Toast);
        var card = mods.Recommended.Single();
        Assert.Equal(($"Quitado el {DateTime.Today:d} y guardado.", false, true, true), (card.State, card.CanRemove, card.CanGiveBack, card.CanOpen));
        s.Shot("mods-taken-out");
        Press("Devolver");
        Assert.Equal(("mine", "Better vuelve a estar en el juego.", "Puesto a mano."), (File.ReadAllText(file), s.Main.Toast, mods.Recommended.Single().State));
    }

    [AvaloniaFact]
    public async Task What_is_kept_is_always_there_to_give_back()
    {
        using var s = new Stage();
        var (better, other) = (Beside(s, "better.dll"), Beside(s, "dxgi.dll"));
        var mods = Open(s);
        foreach (var card in mods.Recommended.Concat(mods.Others).ToArray())
            for (int i = 0; i < 2; i++) await card.RemoveCommand.ExecuteAsync(null);
        Assert.Equal((false, false), (File.Exists(better), File.Exists(other)));
        Assert.Equal(("dxgi.dll", "1 fichero", true), (mods.Others.Single().Name, mods.Others.Single().What, mods.Others.Single().CanGiveBack));

        s.Download("better-1.zip", "better.dll");
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal($"Quitado el {DateTime.Today:d} y guardado. También has descargado better-1.zip.", mods.Recommended.Single().State);
        await mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        Assert.Equal(["dxgi.dll", "Better"], mods.Others.Select(c => c.Name)); // with a new one in its place, the old one is one more
        await mods.Others[1].GiveBackCommand.ExecuteAsync(null);
        Assert.Equal("En su sitio está «Better». Quita ese primero.", s.Main.Toast);
        foreach (var card in mods.Others.ToArray().SkipLast(1)) await card.GiveBackCommand.ExecuteAsync(null);
        Assert.True(File.Exists(other));
    }

    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public async Task What_Vortex_has_put_is_for_Vortex_to_take_out(bool here)
    {
        using var s = new Stage();
        s.Handheld.HasVortex = here;
        foreach (var f in new[] { "better.dll", "dxgi.dll", "version.dll", "winmm.dll" }) Beside(s, f);
        Beside(s, "vortex.deployment.json", """
            {"files":[{"relPath":"better.dll","source":"Better-1-1700000000"},{"relPath":"dxgi.dll","source":"Colours-2-1-1700000000"},{"relPath":"version.dll","source":"Loader-3-1700000000"}]}
            """);
        s.Download("better-1.zip", "better.dll");
        var mods = Open(s);
        var card = mods.Recommended.Single();
        s.Shot($"mods-vortex-{(here ? "here" : "gone")}");
        Assert.Equal((!here, !here, false), (card.CanRemove, card.CanInstall, card.CanOpen));
        if (here)
        {
            Assert.Equal("Puesto con Vortex. Para quitarlo, abre Vortex, desactívalo y pulsa «Deploy Mods».", card.State);
            Assert.Equal([("winmm.dll", "Puesto a mano.", true), ("Puestos con Vortex", "Para quitar uno, abre Vortex, desactívalo y pulsa «Deploy Mods».", false)], mods.Others.Select(c => (c.Name, c.State, c.CanRemove)));
            Assert.Equal("Colours, Loader", mods.Others[1].What);
            return;
        }
        Assert.Equal("Lo puso Vortex, que ya no está instalado. Si instalas el que has descargado (better-1.zip), al quitarlo volverá este.", card.State);
        Assert.Equal(["Colours", "Loader", "winmm.dll"], mods.Others.Select(c => c.Name));
        for (int i = 0; i < 2; i++) await mods.Others[0].RemoveCommand.ExecuteAsync(null);
        Assert.Equal("Colours quitado y guardado. Con «Devolver» vuelve al juego.", s.Main.Toast);
        // It is installed while the player looks at the list.
        s.Handheld.HasVortex = true;
        await mods.Others[0].RemoveCommand.ExecuteAsync(null);
        Assert.Equal("Lo ha puesto Vortex. Para quitarlo, abre Vortex, desactívalo y pulsa «Deploy Mods».", s.Main.Toast);
        Assert.Equal("Puestos con Vortex", mods.Others.First(c => c.WithVortex).Name);
    }

    /// <summary>Gives the game the folders of the ones made with Unreal, and says which one its packed files are in.</summary>
    internal static string Unreal(Stage s)
    {
        string program = Path.Combine(s.GameFolder, "Proj", "Binaries", "Win64"), paks = Path.Combine(s.GameFolder, "Proj", "Content", "Paks");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        Directory.CreateDirectory(paks);
        Directory.Move(Path.Combine(s.GameFolder, "bin"), program);
        return paks;
    }

    [AvaloniaFact]
    public async Task Whatever_a_list_of_Vortex_says_the_tab_opens()
    {
        using var s = new Stage();
        Downloads(s, ("better-1.zip", ["better.dll"]));
        var mods = Open(s);
        await mods.Recommended.Single().InstallCommand.ExecuteAsync(null);
        Beside(s, "dxgi.dll");
        Beside(s, "vortex.deployment.json", """{ "files": [{ "relPath": "a\u0000.dll", "source": "x" }, { "relPath": "dxgi.dll", "source": "x" }] }""");
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(("Instalado", true, "", false), (mods.Recommended.Single().State, mods.Recommended.Single().CanRemove, mods.Warning, mods.Reading));
        Assert.Equal("x", mods.Others.Single().Name);
    }

    [AvaloniaFact]
    public async Task Says_so_when_an_older_version_put_one_where_the_game_does_not_look()
    {
        using var s = new Stage();
        var paks = Unreal(s);
        Directory.Delete(paks); // then nobody can tell, as until v0.1.5
        Downloads(s, ("Hair.zip", ["Hair_P.pak"]));
        var mods = Open(s);
        for (int i = 0; i < 2; i++) await mods.MoreCommand.ExecuteAsync(null);
        for (int i = 0; i < 2; i++) await mods.Others[0].InstallCommand.ExecuteAsync(null);
        Assert.Equal("Instalado", mods.Others.Single().State);
        Directory.CreateDirectory(paks);
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Está donde el juego no lo lee. Quítalo y vuelve a instalarlo.", mods.Others.Single().State);

        await mods.Others[0].RemoveCommand.ExecuteAsync(null);
        await mods.MoreCommand.ExecuteAsync(null);
        await mods.Others[0].InstallCommand.ExecuteAsync(null);
        Assert.Equal("No conozco este mod. ¿Seguro que es para Full? Lo pondré en su carpeta «~mods». Pulsa otra vez para instalarlo.", s.Main.Toast);
        await mods.Others[0].InstallCommand.ExecuteAsync(null);
        Assert.Equal("Instalado", mods.Others.Single().State);
        Assert.True(File.Exists(Path.Combine(paks, "~mods", "Hair_P.pak")));
    }

    [AvaloniaFact]
    public async Task A_game_added_by_hand_takes_them_too()
    {
        using var s = new Stage();
        // As the Xbox app installs one. All that is known of it is the program that was running.
        string home = Path.Combine(s.Root, "XboxGames", "Proj", "Content", "Proj"), exe = Path.Combine(home, "Binaries", "WinGDK", "Proj.exe"), paks = Path.Combine(home, "Content", "Paks"), forMods = Path.Combine(paks, "~mods");
        foreach (var f in new[] { exe, Path.Combine(paks, "game.pak"), Path.Combine(forMods, "Mine_P.pak") }) SafeFile.Write(f, []);
        Downloads(s, ("Hair.zip", ["Hair_P.pak"]));
        ModsModel mods = new(s.Hub, s.Hub.Add(new(5, exe, 1, true, true)), _ => { }, () => { });
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal([("Mine_P", "1 fichero en ~mods", "Puesto a mano.")], mods.Others.Select(c => (c.Name, c.What, c.State)));
        await mods.MoreCommand.ExecuteAsync(null);
        for (int i = 0; i < 2; i++) await mods.Others[1].InstallCommand.ExecuteAsync(null);
        Assert.Equal(["Hair_P.pak", "Mine_P.pak"], Directory.EnumerateFiles(forMods).Select(f => Path.GetFileName(f)).Order());
        foreach (var card in mods.Others.ToArray())
            for (int i = 0; i < 2; i++) await card.RemoveCommand.ExecuteAsync(null);
        Assert.False(Directory.Exists(forMods));
        await mods.Others.Single().GiveBackCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(forMods, "Mine_P.pak")));
    }

    [AvaloniaFact]
    public async Task What_v0_1_5_put_into_a_game_added_by_hand_still_comes_out()
    {
        using var s = new Stage();
        // It took the folder of the program for the one of the game, and wrote down the way from there.
        string program = Path.Combine(s.Root, "XboxGames", "Proj", "Content", "Proj", "Binaries", "WinGDK"), exe = Path.Combine(program, "Proj.exe"), dll = Path.Combine(program, "fix.dll");
        SafeFile.Write(exe, []);
        SafeFile.Write(dll, "new"u8.ToArray());
        var game = s.Hub.Add(new(5, exe, 1, true, true));
        var record = Path.Combine(s.Handheld.DataFolder, "mods", game.Profile.Id, "one");
        SafeFile.Write(Path.Combine(record, "original", "fix.dll"), "old"u8.ToArray());
        SafeFile.Write(Path.Combine(record, "mod.json"), new InstalledMod("one", "Fix", DateTimeOffset.Now, [new("fix.dll", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("new"u8)), true)], Folder: program, Way: "."));
        ModsModel mods = new(s.Hub, game, _ => { }, () => { });
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(("Fix", "Instalado"), (mods.Others.Single().Name, mods.Others.Single().State));
        await mods.Others.Single().RemoveCommand.ExecuteAsync(null);
        Assert.Equal((0, "old", false), (mods.Others.Count, File.ReadAllText(dll), Directory.Exists(record)));
    }

    [AvaloniaFact]
    public async Task What_nobody_expected_does_not_leave_it_looking_for_ever()
    {
        using var s = new Stage();
        var mods = Open(s);
        SafeFile.Write(Path.Combine(s.Handheld.DataFolder, "mods", "full", "one", "mod.json"), new InstalledMod("one", "Odd", DateTimeOffset.Now, [null!]));
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.False(mods.Reading);
        Assert.Contains("Algo ha fallado", mods.Warning);
    }

    [AvaloniaFact]
    public async Task Only_one_of_the_versions_that_a_download_brings_goes_in()
    {
        using var s = new Stage();
        var paks = Unreal(s);
        Downloads(s, ("Suit-12-1-0-1700000000.zip", ["Suit/Black/Suit_P.pak", "Suit/Black/Suit_P.utoc", "Suit/Red/Suit_P.pak", "Suit/Red/Suit_P.utoc"]), ("Hair-7-1-1700000001.zip", ["~mods/Hair_P.pak"]));
        var mods = Open(s);
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal("He encontrado 2 archivos más.", s.Main.Toast);
        Assert.Equal(["Suit · Black", "Suit · Red", "Hair"], mods.Others.Select(c => c.Name));
        Assert.EndsWith(". Trae 2 versiones: elige solo una.", mods.Others[0].What);
        Assert.DoesNotContain("versiones", mods.Others[2].What);
        s.Shot("mods-versions");

        for (int i = 0; i < 2; i++) await mods.Others[1].InstallCommand.ExecuteAsync(null);
        Assert.Equal("Suit · Red instalado.", s.Main.Toast);
        Assert.Equal(["Suit_P.pak", "Suit_P.utoc"], Directory.EnumerateFiles(Path.Combine(paks, "~mods"), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(Path.Combine(paks, "~mods"), f)).Order());
        Assert.Equal([("Suit · Red", "Instalado")], mods.Others.Select(c => (c.Name, c.State)));
        await mods.MoreCommand.ExecuteAsync(null);
        await mods.Others[1].InstallCommand.ExecuteAsync(null);
        Assert.Contains("Choca con «Suit · Red»", s.Main.Toast);
        await mods.Others[0].RemoveCommand.ExecuteAsync(null);
        Assert.False(Directory.Exists(Path.Combine(paks, "~mods")));
    }

    [AvaloniaFact]
    public async Task The_main_version_has_the_name_of_the_download()
    {
        using var s = new Stage();
        Unreal(s);
        Downloads(s, ("Suit.zip", ["Suit_P.pak", "Alt/Suit_P.pak", "1.exe", "2.bat", "3.cmd", "Engine.ini", "Game.ini"]));
        var mods = Open(s);
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal(["Suit", "Suit · Alt"], mods.Others.Select(c => c.Name));
        Assert.All(mods.Others, c => Assert.EndsWith(". Trae 2 versiones: elige solo una.", c.What));
        for (int i = 0; i < 2; i++) await mods.Others[0].InstallCommand.ExecuteAsync(null);
        Assert.Matches(@"^Suit instalado\. No he copiado [\w.]+, [\w.]+, [\w.]+ y 2 más: no pongo programas ni ajustes del motor\.$", s.Main.Toast);
    }

    [AvaloniaFact]
    public async Task Says_so_when_there_is_nothing_else()
    {
        using var s = new Stage();
        Downloads(s, ("better-1.zip", ["better.dll"]));
        var mods = Open(s);
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal((null, "No hay más mods en Descargas."), (mods.MoreText, s.Main.Toast));

        Downloads(s, ("cool.zip", ["Cool.ucas"]));
        await mods.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("Ver también 1 que parece de otro juego", mods.MoreText);
        File.Delete(Path.Combine(s.Handheld.Downloads, "cool.zip")); // the player tidies up before pressing it
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal((0, "No hay más mods en Descargas."), (mods.Others.Count, s.Main.Toast));
    }

    [AvaloniaTheory, InlineData(3), InlineData(12)]
    public void The_gamepad_stays_with_what_it_has_found(int found)
    {
        using var s = new Stage();
        Downloads(s, [.. Enumerable.Range(1, found).Select(i => ($"m{i}.zip", new[] { $"m{i}.dll" }))]);
        var mods = Open(s);
        s.Press(Pad.Down, Pad.Left);
        Assert.Equal("Buscar otro archivo en Descargas", (s.Focused as Button)?.Content);
        s.Press(Pad.A);
        s.Until(() => mods.Others.Count == found);
        Assert.Null(mods.MoreText); // that button is gone, and the closest ones on the screen are the tabs
        Assert.True(s.Focused?.DataContext is ModCard or ModsModel, $"{s.Focused?.DataContext}");
    }

    [AvaloniaFact]
    public void What_it_has_found_does_not_push_the_gamepad_out_of_sight()
    {
        using var s = new Stage();
        Downloads(s, [.. Enumerable.Range(1, 6).Select(i => ($"m{i}.zip", new[] { $"m{i}.dll" })), ("cool.zip", ["Cool.ucas"])]);
        var mods = Open(s);
        s.Press(Pad.Down, Pad.Left, Pad.A);
        s.Until(() => mods.Others.Count == 6);
        Assert.Equal("Ver también 1 que parece de otro juego", (s.Focused as Button)?.Content);
        var (here, page) = (s.Focused!, s.Focused!.GetVisualAncestors().OfType<ScrollViewer>().Last());
        Assert.InRange(here.TranslatePoint(new(0, here.Bounds.Height), page)!.Value.Y, here.Bounds.Height, page.Bounds.Height);
    }

    [AvaloniaFact]
    public void A_long_question_does_not_cover_the_button_that_answers_it()
    {
        using var s = new Stage();
        Downloads(s, [.. Enumerable.Range(1, 4).Select(i => ($"m{i}.zip", Enumerable.Range(1, 9).Select(f => $"{new string((char)('a' + f), 60)}.dll").ToArray()))]);
        s.Show((860, 430));
        s.Press(Pad.A, Pad.RB);
        s.Game.Mods.MoreCommand.Execute(null);
        s.Until(() => s.Game.Mods.Others.Count == 4);
        for (int i = 0; i < 9 && (s.Focused as Button)?.Content as string != "Instalar"; i++) s.Press(Pad.Down);
        var page = s.Focused!.GetVisualAncestors().OfType<ScrollViewer>().Last();
        page.Offset -= new Vector(0, page.Viewport.Height - 10 - s.Focused!.TranslatePoint(new(0, s.Focused!.Bounds.Height), page)!.Value.Y); // at the very bottom
        s.Settle();
        s.Press(Pad.A);
        s.Until(() => (s.Focused as Button)?.Content as string == "Sí, instalar");
        s.Shot("long-question");
        Assert.InRange(s.Focused!.TranslatePoint(new(0, s.Focused.Bounds.Height), page)!.Value.Y, s.Focused.Bounds.Height, page.Bounds.Height);
    }

    [AvaloniaFact]
    public void Two_quick_presses_take_out_only_one()
    {
        using var s = new Stage();
        var mods = Open(s);
        Install(s, "One", "one.dll");
        Install(s, "Two", "two.dll");
        s.Game.Mods.RefreshCommand.Execute(null);
        s.Until(() => mods.Others.Count == 2);
        while ((s.Focused as Button)?.Content as string != "Quitar") s.Press(Pad.Down);
        var clock = s.Window!.Clock();
        s.Window!.Clock = () => clock;
        void At(double ms, params Pad[] pressed) { clock += TimeSpan.FromMilliseconds(ms); s.Window.Tick(pressed); s.Settle(); }
        At(0, Pad.Down); // so that it is where the player has gone
        At(16, Pad.Up);
        At(16, Pad.A); // at once: it is the player who has moved
        s.Until(() => mods.Others.Count == 1 && !mods.Busy);
        At(0);
        At(150, Pad.A);
        At(200, Pad.A);
        s.Until(() => !mods.Busy);
        Assert.Single(mods.Others);
        At(500, Pad.A); // that is another decision
        s.Until(() => mods.Others.Count == 0);
    }

    [AvaloniaFact]
    public void Two_quick_presses_do_not_answer_what_has_not_been_read()
    {
        using var s = new Stage();
        File.WriteAllText(Path.Combine(s.GameFolder, "bin", "dxgi.dll"), "by hand");
        var mods = Open(s);
        s.Until(() => mods.Others.Count == 1);
        while ((s.Focused as Button)?.Content as string != "Quitar") s.Press(Pad.Down);
        var clock = s.Window!.Clock();
        s.Window!.Clock = () => clock;
        void At(double ms, params Pad[] pressed) { clock += TimeSpan.FromMilliseconds(ms); s.Window.Tick(pressed); s.Settle(); }
        At(0);
        At(1000, Pad.A);
        s.Until(() => (s.Focused as Button)?.Content as string == "Sí, quitar" && !mods.Busy);
        At(0);
        At(200, Pad.A);
        s.Until(() => !mods.Busy);
        Assert.Null(mods.Others.Single().Away);
        At(300, Pad.A);
        s.Until(() => mods.Others.Single().Away is not null);
    }

    private static void Install(Stage s, string name, string file)
    {
        var from = Path.Combine(s.Root, "from " + name);
        SafeFile.Write(Path.Combine(from, file), "mod"u8.ToArray());
        s.Hub.ModsOf(s.Hub.Games.First(g => g.Profile.Id == "full"))!.Install(name, from);
    }

    [AvaloniaFact]
    public void Asking_for_more_is_done_with_the_gamepad()
    {
        using var s = new Stage();
        Downloads(s, ("mystery.zip", ["cool.dll"]), ("cool.zip", ["Cool.ucas"]));
        var mods = Open(s);
        for (int i = 0; i < 6 && (s.Focused as Button)?.Content as string != "Buscar otro archivo en Descargas"; i++) s.Press(i % 2 == 0 ? Pad.Down : Pad.Left);
        s.Press(Pad.A);
        s.Until(() => mods.Others.Count == 1);
        Assert.Equal("Ver también 1 que parece de otro juego", (s.Focused as Button)?.Content);
        s.Press(Pad.A);
        s.Until(() => mods.Others.Count == 2);
        Assert.Equal("Pedir un mod hablando", (s.Focused as Button)?.Content); // and not on one that installs something
    }
}
