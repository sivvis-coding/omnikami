namespace OmniKami.Games.Tests;

public sealed class SafeFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("omnikami-files-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Waits_a_moment_for_whoever_is_looking_at_the_file()
    {
        var path = Path.Combine(_folder, "one.json");
        SafeFile.Write(path, new[] { 1 });
        Task writing;
        using (File.OpenRead(path)) // Windows does not let it be replaced meanwhile
        {
            writing = Task.Factory.StartNew(() => SafeFile.Write(path, new[] { 2 }), TaskCreationOptions.LongRunning);
            Assert.True(SpinWait.SpinUntil(() => writing.IsCompleted || File.Exists(path + ".omnikami"), 20_000));
            Thread.Sleep(60); // here and not awaited: on a busy machine that would let go of it much later
        }
        await writing;
        Assert.Equal([2], SafeFile.Read<int[]>(path)!);
        Assert.Single(Directory.GetFiles(_folder));
    }
}
