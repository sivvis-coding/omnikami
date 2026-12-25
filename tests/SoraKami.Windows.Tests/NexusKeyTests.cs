using System.Security.Cryptography;
using System.Text;
using SoraKami.Games;

namespace SoraKami.Windows.Tests;

public sealed class NexusKeyTests : IDisposable
{
    private const string Key = "abcDEF0123456789+/==--xyz";
    private readonly string _root = Directory.CreateTempSubdirectory("sorakami-test").FullName;
    private string Kept => Path.Combine(_root, "nexus-account.bin");
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static byte[] Turned(byte[] b) => [.. b.Select(x => (byte)~x)];
    private NexusKey Keys => new(_root, Turned, Turned);

    [Fact]
    public void It_is_kept_out_of_sight_until_it_is_taken_out()
    {
        Assert.Equal((false, null), (Keys.IsHere, Keys.Read()));
        Keys.Keep(Key);
        Assert.Equal((true, Key), (Keys.IsHere, Keys.Read()));
        Assert.DoesNotContain(Key, File.ReadAllText(Kept, Encoding.Latin1));
        Keys.Forget();
        Assert.Empty(Directory.GetFiles(_root));
        Assert.Null(Keys.Read());
    }

    [Theory]
    [InlineData(Key, true)]
    [InlineData("short", false)]
    [InlineData("my key is abcDEF0123456789", false)]
    [InlineData("abcDEF0123456789\nabcDEF0123456789", false)]
    [InlineData("abcDEF0123456789ñññññññ", false)]
    [InlineData("https://www.nexusmods.com/users/myaccount", false)]
    public void What_has_been_copied_may_be_something_else(string text, bool looks) => Assert.Equal(looks, NexusKey.Looks(text));

    [Fact]
    public void One_that_Windows_cannot_open_is_said()
    {
        Keys.Keep(Key);
        var e = Assert.Throws<PlayerException>(new NexusKey(_root, Turned, _ => throw new CryptographicException("no")).Read);
        Assert.Equal("Windows no me deja usar la clave de Nexus guardada. Quita la cuenta en Ajustes y conéctala otra vez.", e.Message);
    }

    [Fact]
    public void Windows_keeps_it_for_this_user()
    {
        if (!OperatingSystem.IsWindows()) return;
        new NexusKey(_root).Keep(Key);
        Assert.Equal(Key, new NexusKey(_root).Read());
        Assert.DoesNotContain(Key, File.ReadAllText(Kept, Encoding.Latin1));
        File.WriteAllText(Kept, "damaged");
        Assert.Throws<PlayerException>(new NexusKey(_root).Read);
    }
}
