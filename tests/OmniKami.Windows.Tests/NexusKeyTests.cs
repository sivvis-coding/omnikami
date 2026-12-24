using System.Security.Cryptography;
using System.Text;
using OmniKami.Games;
using OmniKami.Windows;

namespace OmniKami.Windows.Tests;

public sealed class NexusKeyTests : IDisposable
{
    private const string Key = "abcDEF0123456789+/==--xyz";
    private readonly string _root = Directory.CreateTempSubdirectory("omnikami-test").FullName;
    private string Written => Path.Combine(_root, NexusKey.File);
    private string Kept => Path.Combine(_root, "nexus-key.bin");
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static byte[] Turned(byte[] b) => [.. b.Select(x => (byte)~x)];
    private NexusKey Keys => new(_root, Turned, Turned);

    [Fact]
    public void Without_one_there_is_none() => Assert.Null(Keys.Read());

    [Fact]
    public void The_one_that_the_player_leaves_does_not_stay_in_sight()
    {
        File.WriteAllText(Written, $"\r\n{Key} \r\n", Encoding.Unicode); // as Notepad may do it
        Assert.Equal(Key, Keys.Read());
        Assert.Equal([Kept], Directory.GetFiles(_root));
        Assert.DoesNotContain(Key, File.ReadAllText(Kept, Encoding.Latin1));
        Assert.Equal(Key, Keys.Read());
    }

    [Fact]
    public void A_new_one_takes_the_place_of_the_old_one()
    {
        File.WriteAllText(Written, Key);
        Keys.Read();
        File.WriteAllText(Written, Key + "2");
        Assert.Equal(Key + "2", Keys.Read());
        Assert.Equal(Key + "2", Keys.Read());
    }

    [Fact]
    public void An_empty_file_is_waited_for()
    {
        File.WriteAllText(Written, "");
        Assert.Null(Keys.Read());
        Assert.True(File.Exists(Written));
    }

    [Theory]
    [InlineData("short")]
    [InlineData("my key is abcDEF0123456789")]
    [InlineData("abcDEF0123456789\nabcDEF0123456789")]
    [InlineData("abcDEF0123456789ñññññññ")]
    public void What_is_not_a_key_is_said_and_left_there(string text)
    {
        File.WriteAllText(Written, text);
        var e = Assert.Throws<PlayerException>(Keys.Read);
        Assert.Equal("Lo que hay en nexus-key.txt no es una clave de Nexus. Cópiala entera, sin nada más.", e.Message);
        Assert.Equal([Written], Directory.GetFiles(_root));
    }

    [Fact]
    public void One_that_Windows_cannot_open_is_said()
    {
        File.WriteAllText(Kept, "from another machine");
        var e = Assert.Throws<PlayerException>(new NexusKey(_root, Turned, _ => throw new CryptographicException("no")).Read);
        Assert.Equal("Windows no me deja usar la clave de Nexus guardada. Ponla otra vez en nexus-key.txt.", e.Message);
    }

    [Fact]
    public void Windows_keeps_it_for_this_user()
    {
        if (!OperatingSystem.IsWindows()) return;
        File.WriteAllText(Written, Key);
        Assert.Equal(Key, new NexusKey(_root).Read());
        Assert.DoesNotContain(Key, File.ReadAllText(Kept, Encoding.Latin1));
        Assert.Equal(Key, new NexusKey(_root).Read());
        File.WriteAllText(Kept, "damaged");
        Assert.Throws<PlayerException>(new NexusKey(_root).Read);
    }
}
