using SoraKami.Games;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.Windows.Tests;

public class SteamLibraryTests : InFolder
{
    private void Game(string library, int id, string name, string dir, bool installed = true)
    {
        Directory.CreateDirectory(Path.Combine(library, "steamapps"));
        if (installed) Directory.CreateDirectory(Path.Combine(library, "steamapps", "common", dir));
        File.WriteAllText(Path.Combine(library, "steamapps", $"appmanifest_{id}.acf"),
            $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"installdir\"\t\t\"{dir}\"\n\t\"buildid\"\t\t\"77\"\n\t\"UserConfig\"\n\t{{\n\t\t\"name\"\t\t\"other\"\n\t}}\n}}\n");
    }

    [Fact]
    public void What_the_tool_says_is_kept_whole_and_in_one_line()
    {
        Assert.Equal("warning: PresentMon requires elevated privilege in order to query processes that are short-lived.",
            FrameCapture.Short("warning: PresentMon requires elevated privilege in order to query processes that are\r\n         short-lived.\r\n"));
        Assert.Equal(301, FrameCapture.Short(new('x', 900)).Length);
    }

    [Fact]
    public void Finds_games_on_every_disk()
    {
        string steam = Path.Combine(_root, "Steam"), second = Path.Combine(_root, "Games D");
        Game(steam, 10, "Uno", "Uno");
        Game(steam, 228980, "Steamworks Common Redistributables", "Shared");
        Game(second, 993090, "Lossless Scaling", "Lossless Scaling");
        Game(steam, 11, "Desinstalado", "Gone", installed: false);
        Game(second, 20, "Dos \\\"II\\\"", "Dos");
        File.WriteAllText(Path.Combine(steam, "steamapps", "appmanifest_9.acf"), "half a fi");
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\t\"{steam.Replace("\\", "\\\\")}\"\n\t}}\n\t\"1\"\n\t{{\n\t\t\"path\"\t\t\"{second.Replace("\\", "\\\\")}\"\n\t}}\n\t\"2\"\n\t{{\n\t\t\"path\"\t\t\"Z:\\\\unplugged\"\n\t}}\n}}\n");
        var games = SteamLibrary.Installed(steam);
        Assert.Equal(["Dos \"II\"", "Uno"], games.Select(g => g.Name));
        Assert.Equal("77", games[1].Build);
    }

    [Fact]
    public void No_Steam_is_not_an_error() => Assert.Empty(SteamLibrary.Installed(Path.Combine(_root, "nothing")));
}

public class ImpostorsTests : InFolder
{
    [Fact]
    public void Only_libraries_named_like_one_of_Windows_are_impostors()
    {
        string mine = Path.Combine(_root, "Downloads"), windows = Path.Combine(_root, "System32");
        foreach (var f in new[] { "Downloads/SoraKami.exe", "Downloads/dxgi.dll", "Downloads/upscaler.dll", "Downloads/mod.zip", "System32/dxgi.dll", "System32/winmm.dll" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_root, f))!);
            File.WriteAllText(Path.Combine(_root, f), "");
        }
        Assert.Equal(["dxgi.dll"], Impostors.Beside(Path.Combine(mine, "SoraKami.exe"), windows));
        File.Delete(Path.Combine(mine, "dxgi.dll"));
        Assert.Empty(Impostors.Beside(Path.Combine(mine, "SoraKami.exe"), windows));
    }
}

public class GameWatcherTests
{
    private static readonly KnownGame Tailored = new(new GameProfile { Id = "a", Name = "A", Exe = "Game.exe" });
    private static readonly KnownGame Any = new(GameProfile.Generic("B", "", 5), @"D:\Steam\steamapps\common\B");
    private static Program P(int id, string path, long memory = 1, bool front = false) => new(id, path, memory, true, front);

    [Fact]
    public void Finds_a_known_game_by_its_program() =>
        Assert.Equal(1, GameWatcher.Find([Tailored], [P(1, @"C:\X\game.EXE"), P(2, @"C:\Windows\explorer.exe", front: true)])!.ProcessId);

    [Fact]
    public void Finds_any_other_game_by_its_folder_and_skips_its_helpers()
    {
        var g = GameWatcher.Find([Tailored, Any], [
            P(1, @"D:\Steam\steamapps\common\B\CrashReporter.exe", 900), P(2, @"D:\Steam\steamapps\common\B\bin\b.exe", 800),
            P(3, @"D:\Steam\steamapps\common\B\tool.exe", 5), P(4, @"D:\Steam\steamapps\common\Bigger\x.exe", 9999)])!;
        Assert.Equal(2, g.ProcessId);
    }

    [Fact]
    public void Prefers_what_the_player_is_looking_at() =>
        Assert.Equal("b.exe", Path.GetFileName(GameWatcher.Find([Tailored, Any],
            [P(1, "C:/X/Game.exe", 900), P(2, "D:/Steam/steamapps/common/B/b.exe", 5, front: true)])!.ExePath));

    [Fact]
    public void Nothing_open() => Assert.Null(GameWatcher.Find([Tailored, Any], [P(1, @"C:\Windows\explorer.exe")]));
}

public class CaptureTests
{
    private const string Header = "Application,ProcessID,MsBetweenPresents,MsCPUBusy,MsGPUBusy";

    [Fact]
    public void Keeps_only_the_game_and_survives_broken_lines()
    {
        var r = new FrameReader(7);
        Assert.Null(r.Line("7,too early"));
        Assert.Null(r.Line(Header));
        Assert.Null(r.Line("dwm.exe,3,16,1,1"));
        Assert.Null(r.Line("<unknown>,7,16"));
        Assert.Equal(16, r.Line("<unknown>,7,16,1,1")!.Value.FrameMs); // the name is hidden for elevated games
    }

    [Fact]
    public void The_embedded_tool_is_there()
    {
        using var s = typeof(FrameCapture).Assembly.GetManifestResourceStream("PresentMon.exe")!;
        Assert.Equal("809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)));
    }

    [Theory]
    [InlineData("%LOCALAPPDATA%/X/a.xml", true)]
    [InlineData("%GAME%/a.ini", false)]
    [InlineData("C:/a.ini", false)]
    [InlineData("%LOCALAPPDATA%///host/share/a.ini", false)]
    [InlineData("%LOCALAPPDATA%//ProgramData/a.ini", false)]
    [InlineData("%LOCALAPPDATA%/\\\\host\\share\\a.ini", false)]
    [InlineData("%LOCALAPPDATA%/../a.ini", false)]
    public void Resolves_the_folders_games_may_use(string path, bool works) =>
        Assert.Equal(works, KnownFolders.Resolve(path, null) is not null);

    [Theory]
    [InlineData(@"""C:\Program Files\Black Tree Gaming Ltd\Vortex\Uninstall Vortex.exe"" /allusers", @"C:\Program Files\Black Tree Gaming Ltd\Vortex")]
    [InlineData(@"D:\Vortex\Uninstall Vortex.exe /currentuser", @"D:\Vortex")]
    [InlineData("", null)] [InlineData(null, null)] [InlineData("nothing", null)]
    public void Knows_where_a_program_is_by_how_it_is_uninstalled(string? command, string? folder) => Assert.Equal(folder, Vortex.FolderOf(command));

    [Fact]
    public void Can_look_for_Vortex()
    {
        if (OperatingSystem.IsWindows()) Vortex.IsHere(); // whatever it says
    }
}

public class FrameCaptureTests : InFolder
{
    [Fact]
    public void The_tool_that_comes_inside_can_be_started_and_stopped()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var c = FrameCapture.Start(Environment.ProcessId, _root, _ => { }, (_, _) => { });
        Thread.Sleep(500);
    }

    [Fact]
    public async Task What_Windows_was_noting_down_ends_with_the_measuring()
    {
        if (!OperatingSystem.IsWindows()) return;
        const string Name = "SoraKamiTest";
        Assert.NotEqual(0u, FrameCapture.EndSession(Name)); // there is none
        using var start = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("logman", ["start", Name, "-p", "Microsoft-Windows-DXGI", "-rt", "-ets"]) { CreateNoWindow = true })!;
        await start.WaitForExitAsync();
        if (start.ExitCode != 0) return; // it takes a permission that this user may not have
        Assert.Equal(0u, FrameCapture.EndSession(Name));
        Assert.NotEqual(0u, FrameCapture.EndSession(Name));
    }
}

/// <summary>With a window of our own that nobody sees and that never takes the front from whoever is using the machine.</summary>
public class FrontWindowTests
{
    [Fact]
    public void Only_what_has_been_put_away_is_brought_back_and_to_where_it_was()
    {
        const uint Popup = 0x80000000, Visible = 0x10000000, NeverActive = 0x08000000, NotListed = 0x80;
        const int Fold = 7, Remove = 1; // minimised without giving the front to anybody
        nint window = CreateWindowExW(NeverActive | NotListed, "Static", "SoraKami test", Popup | Visible, -3000, -3000, 320, 200, 0, 0, 0, 0);
        Assert.NotEqual(0, window);
        try
        {
            var there = FrontWindow.Middle(window);
            Assert.False(FrontWindow.IsPutAway(window));
            FrontWindow.Unfold(window);
            Attend();
            Assert.Equal((false, there), (FrontWindow.IsPutAway(window), FrontWindow.Middle(window)));

            ShowWindow(window, Fold);
            Assert.True(FrontWindow.IsPutAway(window));
            FrontWindow.Unfold(window);
            for (int i = 0; i < 100 && FrontWindow.IsPutAway(window); i++) { Attend(); Thread.Sleep(5); }
            Assert.Equal((false, there), (FrontWindow.IsPutAway(window), FrontWindow.Middle(window)));
        }
        finally { DestroyWindow(window); }
        Assert.False(FrontWindow.IsPutAway(0));
        FrontWindow.GiveBack(0); // called from nowhere

        static void Attend() => PeekMessageW(new byte[64], 0, 0, 0, Remove);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint more, string kind, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint with);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int how);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PeekMessageW(byte[] message, nint window, uint from, uint to, int remove);
}
