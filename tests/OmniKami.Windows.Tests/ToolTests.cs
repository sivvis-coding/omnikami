using System.Diagnostics;

namespace OmniKami.Windows.Tests;

public class ToolTests
{
    private readonly string _root = Directory.CreateTempSubdirectory("ok").FullName;
    private static readonly TimeSpan Plenty = TimeSpan.FromSeconds(30);
    // Something that every machine has and does as it is told.
    private static (string Program, string[] Arguments) Shell(string windows, string others) => OperatingSystem.IsWindows()
        ? (Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", windows]) : ("/bin/sh", ["-c", others]);

    private string Put(string folder, string file)
    {
        Directory.CreateDirectory(Path.Combine(_root, folder));
        var path = Path.Combine(_root, folder, file);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void Is_found_where_the_player_has_it_and_never_in_the_current_folder()
    {
        var there = Put("also", "some-tool.exe");
        Assert.Equal(there, Tool.Find("some-tool.exe", Path.Combine(_root, "not here"), Path.Combine(_root, "also")));
        Assert.Null(Tool.Find("some-tool.exe"));

        var (path, folder) = (Environment.GetEnvironmentVariable("PATH"), Directory.GetCurrentDirectory());
        try
        {
            Put("current", "some-tool.exe");
            Directory.SetCurrentDirectory(Path.Combine(_root, "current"));
            Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, "", ".", "current", path));
            Assert.Null(Tool.Find("some-tool.exe"));
            var listed = Put("listed", "some-tool.exe");
            Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, path, $"\"{Path.Combine(_root, "listed")}\""));
            Assert.Equal(listed, Tool.Find("some-tool.exe", Path.Combine(_root, "not here")));
            Assert.Equal(there, Tool.Find("some-tool.exe", Path.Combine(_root, "also")));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            Directory.SetCurrentDirectory(folder);
        }
    }

    [Fact]
    public async Task Gets_what_is_typed_and_gives_back_what_it_writes()
    {
        var (program, arguments) = Shell("more & echo mal 1>&2 & exit /b 4", "cat; echo mal >&2; exit 4");
        var (code, output, error) = await Tool.Run(program, arguments, "¿Qué tal, Señor «Ñ»?", Plenty, default);
        Assert.Equal((4, "¿Qué tal, Señor «Ñ»?", "mal"), (code, output.Trim(), error.Trim()));
    }

    [Fact]
    public async Task One_that_ends_without_reading_still_tells_why()
    {
        var (program, arguments) = Shell("exit /b 4", "exit 4");
        Assert.Equal(4, (await Tool.Run(program, arguments, new string('x', 2_000_000), Plenty, default)).Code);
    }

    [Fact]
    public async Task One_that_hangs_is_ended()
    {
        var (program, arguments) = Shell("ping -n 60 127.0.0.1", "sleep 60");
        var answer = await Tool.Run(program, arguments, "", TimeSpan.FromSeconds(1), default);
        Assert.Equal(-1, answer.Code);
        Assert.Contains("no ha respondido", answer.Error);
        using var stop = new CancellationTokenSource(500);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Tool.Run(program, arguments, "", Plenty, stop.Token));
    }

    [Fact]
    public async Task One_that_takes_its_time_is_followed_line_by_line()
    {
        // Wakes up before it knows what it will be asked.
        var (program, arguments) = Shell("echo ya & more & echo mal 1>&2 & exit /b 4", "echo ya; cat; echo mal >&2; exit 4");
        var (typed, awake, lines) = (new TaskCompletionSource<string>(), new TaskCompletionSource(), new List<string>());
        var following = Tool.Follow(program, arguments, Path.Combine(_root, "new", "folder"), typed.Task, l => { lines.Add(l.Trim()); awake.TrySetResult(); }, default);
        await awake.Task.WaitAsync(Plenty);
        typed.SetResult("¿Qué tal?\nSeñor «Ñ»\n");
        var (code, error) = await following.WaitAsync(Plenty);
        Assert.Equal((4, "mal"), (code, error.Trim()));
        Assert.Equal(["ya", "¿Qué tal?", "Señor «Ñ»"], lines.Where(l => l.Length > 0));
    }

    [Fact]
    public async Task One_that_is_followed_ends_when_it_wants_or_when_it_is_told_to()
    {
        var never = new TaskCompletionSource<string>().Task;
        var (program, arguments) = Shell("echo mal 1>&2 & exit /b 4", "echo mal >&2; exit 4");
        Assert.Equal(4, (await Tool.Follow(program, arguments, _root, never, _ => { }, default).WaitAsync(Plenty)).Code);
        (program, arguments) = Shell("powershell -NoProfile -Command $PID; Start-Sleep 60", "echo $$; sleep 60");
        using var stop = new CancellationTokenSource();
        int who = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Tool.Follow(program, arguments, _root, never, l => { who = int.Parse(l); stop.Cancel(); }, stop.Token).WaitAsync(Plenty));
        for (var clock = Stopwatch.StartNew(); IsThere(who); await Task.Delay(20)) Assert.True(clock.Elapsed < Plenty);

        static bool IsThere(int process)
        {
            try { using var it = Process.GetProcessById(process); return !it.HasExited; }
            catch (ArgumentException) { return false; }
        }
    }

    [Fact]
    public async Task Is_told_what_it_needs_to_know()
    {
        var (program, arguments) = Shell("echo %OMNIKAMI_TEST%", "echo $OMNIKAMI_TEST");
        Assert.Equal("yes", (await Tool.Run(program, arguments, "", Plenty, default, ("OMNIKAMI_TEST", "yes"))).Output.Trim());
    }
}
