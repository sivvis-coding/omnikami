using Avalonia.Headless.XUnit;
using SoraKami.Games;
using SoraKami.Performance;
using SoraKami.Windows;
using Xunit;

namespace SoraKami.App.Tests;

/// <summary>Which game is being played, among everything that is open.</summary>
public class WatchTests
{
    /// <summary>Has Steam install something.</summary>
    /// <returns>Its program.</returns>
    private static string Install(Stage s, int id, string name)
    {
        var apps = Path.Combine(s.Root, "Steam", "steamapps");
        Directory.CreateDirectory(Path.Combine(apps, "common", name));
        File.WriteAllText(Path.Combine(apps, $"appmanifest_{id}.acf"), $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"installdir\"\t\t\"{name}\"\n}}\n");
        return Path.Combine(apps, "common", name, name + ".exe");
    }

    [AvaloniaFact]
    public void Lossless_Scaling_is_not_a_game_and_does_not_hide_the_one_that_is()
    {
        using var s = new Stage();
        string tool = Install(s, 993090, "Lossless Scaling"), game = Install(s, 10, "Some Game");
        s.Handheld.Library.AddRange(SteamLibrary.Installed(Path.Combine(s.Root, "Steam")));
        s.Hub.Reload();
        var driver = s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 1000) };
        s.Handheld.Running.Add(new(3, tool, 900, true, true));
        s.Hub.Tick();
        Assert.Null(s.Hub.Active);
        Assert.Equal(driver, s.Handheld.Amd.State);
        Assert.False(s.Handheld.Driver!.Changed);

        s.Handheld.Running.Add(new(4, game, 100, true, false)); // it opens behind
        s.Hub.Tick();
        Assert.Equal("Some Game", s.Hub.Active!.Profile.Name);
        Assert.Equal(4, s.Handheld.Measured);
    }

    [AvaloniaFact]
    public void The_game_in_front_is_the_one_that_is_played_though_another_is_still_open()
    {
        using var s = new Stage();
        foreach (var (g, fps) in s.Hub.Games.Zip([40, 30])) s.Hub.SetPlan(g, new(fps)); // Full and Plain
        var before = s.Handheld.Amd.State;
        int changes = 0;
        s.Hub.ActiveChanged += () => changes++;
        s.StartGame("Plain", 5);
        s.StartGame("Full", 6);
        Assert.Equal(("Full", 6, 2), (s.Hub.Active!.Profile.Name, s.Handheld.Measured, changes));
        Assert.Equal(new Setting(true, 40), s.Handheld.Amd.State.Cap);

        foreach (var f in s.Handheld.Play(3)) s.Hub.Session!.Add(f);
        s.Handheld.Running.Add(new(7, "/windows/explorer.exe", 1, true, true)); // neither of them
        s.Hub.Tick();
        Assert.Equal(("Full", 6, 2), (s.Hub.Active!.Profile.Name, s.Handheld.Measured, changes));
        foreach (var f in s.Handheld.Play(3)) s.Hub.Session!.Add(f);
        Assert.Equal(0, s.Hub.Session!.Overall.Frames); // three seconds before and three after are not six of playing

        s.Handheld.Running.RemoveAll(p => p.Id != 5); // back to the first one, which has been there all along
        s.Hub.Tick();
        Assert.Equal(("Plain", 5, 3), (s.Hub.Active!.Profile.Name, s.Handheld.Measured, changes));
        Assert.Equal(new Setting(true, 30), s.Handheld.Amd.State.Cap);
        s.CloseGame();
        Assert.Null(s.Hub.Active);
        Assert.Equal(before, s.Handheld.Amd.State);
    }

    [AvaloniaFact]
    public void Opening_a_game_again_writes_nothing()
    {
        using var s = new Stage();
        var saved = Path.Combine(s.Handheld.DataFolder, "games.json");
        s.StartGame("Full");
        s.CloseGame();
        File.Delete(saved);
        s.StartGame("Full");
        Assert.False(File.Exists(saved));
    }

    [AvaloniaFact]
    public void A_launcher_gives_way_to_the_game_that_it_opens()
    {
        using var s = new Stage();
        s.StartGame("Plain", 5);
        s.Handheld.Running.Add(new(6, Path.Combine(s.Root, "steam", "Plain", "real.exe"), 1, true, true));
        s.Hub.Tick();
        Assert.Equal(("Plain", 6), (s.Hub.Active!.Profile.Name, s.Handheld.Measured));
    }

    [AvaloniaFact]
    public void The_program_of_a_game_with_a_folder_is_known_at_once()
    {
        using var s = new Stage();
        s.StartGame("Full");
        Assert.EndsWith("Full.exe", s.Hub.Saved("full").ExePath); // its settings may be in another place for another program
    }

    [AvaloniaFact]
    public void The_time_in_front_is_counted_for_each_program()
    {
        using var s = new Stage();
        var real = Path.Combine(s.Root, "steam", "Plain", "real.exe");
        string Known() => Path.GetFileName(s.Hub.Saved(s.Hub.Games.First(g => g.Profile.Name == "Plain").Profile.Id).ExePath!);
        void Look(int times) { for (int i = 0; i < times; i++) s.Hub.Tick(); }
        s.StartGame("Plain", 5);
        Look(20);
        File.WriteAllText(real, "");
        s.Handheld.Running.Add(new(6, real, 1, true, true));
        Look(15);
        Assert.Equal("Plain.exe", Known()); // a minute between the two is a minute of neither
        var (plain, before) = (s.Hub.Active!, s.Hub.Saved(s.Hub.Active!.Profile.Id));
        Look(20);
        Assert.Equal("real.exe", Known());
        Assert.True(s.Hub.Stands(plain, before)); // nothing that the player could have agreed on has changed
        s.Hub.Return(plain, before);
        Assert.Equal("real.exe", Known());
    }

    [AvaloniaFact]
    public void Mods_go_beside_the_program_that_is_played_and_come_out_of_where_they_went_in()
    {
        using var s = new Stage();
        var plain = s.Hub.Games.First(g => g.Profile.Name == "Plain");
        string top = Path.Combine(s.Root, "steam", "Plain"), mod = Path.Combine(s.Root, "mod");
        void Add(int id, string program)
        {
            File.WriteAllText(Path.Combine(top, program), "");
            s.Handheld.Running.Add(new(id, Path.Combine(top, program), 1, true, true));
            s.Hub.Tick();
        }
        void Install(string name)
        {
            Directory.CreateDirectory(mod);
            File.WriteAllText(Path.Combine(mod, name), "mod");
            s.Hub.ModsOf(plain)!.Install(name, mod);
            Directory.Delete(mod, recursive: true);
        }
        s.StartGame("Plain", 5); // from its folder "bin"
        s.CloseGame();
        Install("first.dll");
        s.StartGame("Plain", 5);
        Add(6, "real.exe");
        for (int i = 0; i < 30; i++) s.Hub.Tick();
        s.Handheld.Running.RemoveAll(p => p.Id == 6); // back to the first one, that nobody plays
        for (int i = 0; i < 20; i++) s.Hub.Tick();
        s.Handheld.Running.Add(new(9, "/browser", 1, true, true)); // it stays behind for long
        for (int i = 0; i < 40; i++) s.Hub.Tick();
        s.CloseGame();
        Install("second.dll");
        Assert.Equal((true, true), (File.Exists(Path.Combine(top, "bin", "first.dll")), File.Exists(Path.Combine(top, "second.dll"))));
        Assert.Empty(s.Hub.ModsOf(plain)!.Found([]));

        foreach (var m in s.Hub.ModsOf(plain)!.Installed()) Assert.Empty(s.Hub.ModsOf(plain)!.Uninstall(m.Id));
        Assert.Empty(Directory.EnumerateFiles(top, "*.dll", SearchOption.AllDirectories));
    }

    [AvaloniaFact]
    public void What_cannot_be_seen_is_not_being_played_but_its_files_are_not_touched()
    {
        using var s = new Stage();
        var plain = s.Hub.Games.First(g => g.Profile.Name == "Plain");
        var program = new Program(5, Path.Combine(s.Root, "steam", "Plain", "bin", "Plain.exe"), 900, HasWindow: false, InFront: false);
        s.Handheld.Running.Add(program);
        s.Hub.Tick();
        Assert.Null(s.Hub.Active);
        Assert.True(s.Hub.IsOpen(plain));
        s.Handheld.Running[0] = program with { HasWindow = true };
        s.Hub.Tick();
        Assert.Equal("Plain", s.Hub.Active!.Profile.Name);
    }

    [AvaloniaFact]
    public void What_was_kept_of_something_that_is_not_a_game_is_forgotten()
    {
        using var s = new Stage();
        var saved = Path.Combine(s.Handheld.DataFolder, "games.json");
        s.Hub.SetPlan(new(GameProfile.Generic("Lossless Scaling", "", 993090)), new(60));
        s.Hub.SetPlan(s.Hub.Games[0], new(40));
        Assert.Contains("993090", File.ReadAllText(saved));
        using var again = new GameHub(s.Handheld, [Stage.Full]);
        again.SetPlan(again.Games[1], new(30));
        Assert.DoesNotContain("993090", File.ReadAllText(saved));
        Assert.Equal([40, 30], again.Games.Select(g => again.Saved(g.Profile.Id).Plan.Target));
    }

    [AvaloniaFact]
    public void Losing_the_limit_is_told_once_and_waits_in_the_window()
    {
        using var s = new Stage().Show();
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Profile.Id == "full"), new(40));
        s.StartGame("Full");
        foreach (var f in s.Handheld.Play(11)) s.Hub.Session!.Add(f);
        Assert.Equal("", s.Main.Toast);
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 1000) };
        foreach (var f in s.Handheld.Play(16)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.StartsWith("Otro programa ha cambiado el límite de FPS", s.Main.Toast);
        Assert.Single(s.Hub.Told);
    }
}
