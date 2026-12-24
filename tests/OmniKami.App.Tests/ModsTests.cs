using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using OmniKami.App.Models;
using OmniKami.Windows;

namespace OmniKami.App.Tests;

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

    [AvaloniaFact]
    public async Task Says_so_when_there_is_nothing_else()
    {
        using var s = new Stage();
        Downloads(s, ("better-1.zip", ["better.dll"]));
        var mods = Open(s);
        await mods.MoreCommand.ExecuteAsync(null);
        Assert.Equal((null, "No hay más mods en Descargas."), (mods.MoreText, s.Main.Toast));
    }

    [AvaloniaFact]
    public void Asking_for_more_is_done_with_the_gamepad()
    {
        using var s = new Stage();
        Downloads(s, ("mystery.zip", ["cool.dll"]), ("cool.zip", ["Cool.ucas"]));
        var mods = Open(s);
        for (int i = 0; i < 6 && (s.Focused as Button)?.Content as string != "Buscar otro archivo en Descargas"; i++) s.Press(i % 2 == 0 ? Pad.Down : Pad.Right);
        s.Press(Pad.A);
        s.Until(() => mods.Others.Count == 1);
        Assert.Equal("Ver también 1 que parece de otro juego", (s.Focused as Button)?.Content);
        s.Press(Pad.A);
        s.Until(() => mods.Others.Count == 2);
        Assert.Equal("Volver a mirar en Descargas", (s.Focused as Button)?.Content); // and not on one that installs something
    }
}
