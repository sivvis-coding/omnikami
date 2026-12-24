namespace SoraKami.Games.Tests;

public sealed class SafeFileTests : InFolder
{
    [Fact]
    public async Task Waits_a_moment_for_whoever_is_looking_at_the_file()
    {
        var path = Path.Combine(_root, "one.json");
        SafeFile.Write(path, new[] { 1 });
        Task writing;
        using (File.OpenRead(path)) // Windows does not let it be replaced meanwhile
        {
            writing = Task.Factory.StartNew(() => SafeFile.Write(path, new[] { 2 }), TaskCreationOptions.LongRunning);
            Assert.True(SpinWait.SpinUntil(() => writing.IsCompleted || File.Exists(path + ".sorakami"), 20_000));
            Thread.Sleep(60); // here and not awaited: on a busy machine that would let go of it much later
        }
        await writing;
        Assert.Equal([2], SafeFile.Read<int[]>(path)!);
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public void Copies_what_is_read_only_too_and_over_it()
    {
        var (from, to) = (Path.Combine(_root, "from"), Path.Combine(_root, "sub", "to"));
        SafeFile.Write(to, "old"u8.ToArray());
        SafeFile.Write(SafeFile.Draft(to), "half"u8.ToArray()); // the machine died the last time
        File.WriteAllText(from, "new");
        foreach (var path in new[] { from, to, SafeFile.Draft(to) }) File.SetAttributes(path, FileAttributes.ReadOnly);
        SafeFile.Copy(from, to);
        Assert.Equal(("new", true), (File.ReadAllText(to), File.GetAttributes(to).HasFlag(FileAttributes.ReadOnly)));
        Assert.Equal(to, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(to)!)));
        foreach (var path in new[] { from, to }) SafeFile.Remove(path);
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_copy_that_cannot_be_finished_leaves_nothing()
    {
        var (from, to) = (Path.Combine(_root, "from"), Path.Combine(_root, "to"));
        File.WriteAllText(from, "new");
        Directory.CreateDirectory(to);
        Assert.ThrowsAny<Exception>(() => SafeFile.Copy(from, to));
        Assert.Equal(from, Assert.Single(Directory.GetFiles(_root)));
    }
}

public class SafePathTests
{
    [Theory]
    [InlineData("abc", 3, "abc")]
    [InlineData("ab😀cdefgh", 6, "ab…gh")] // one less, and not half an emoji
    [InlineData("abcdefg😀h", 6, "abc…h")]
    [InlineData("abcdefgh", 6, "abc…gh")]
    public void A_long_name_loses_the_middle(string text, int most, string shown) => Assert.Equal(shown, SafePath.Shown(text, most));
}
