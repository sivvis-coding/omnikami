using System.Text;

namespace SoraKami.Windows.Tests;

public class SteamUnlockedTests : IDisposable
{
    private readonly string _steam = Directory.CreateTempSubdirectory("sorakami-steam").FullName;
    private string Stats => Path.Combine(_steam, "appcache", "stats");
    public SteamUnlockedTests() => Directory.CreateDirectory(Stats);
    public void Dispose() => Directory.Delete(_steam, recursive: true);

    private static byte[] Name(string s) => [.. Encoding.UTF8.GetBytes(s), 0];
    private static byte[] Branch(string name, params byte[][] inside) => [0, .. Name(name), .. inside.SelectMany(i => i), 8];
    private static byte[] Word(string name, string value) => [1, .. Name(name), .. Name(value)];
    private static byte[] Number(string name, int value) => [2, .. Name(name), .. BitConverter.GetBytes(value)];
    private static byte[] Bits(string stat, params string[] trophies) => Branch(stat, Word("type", "ACHIEVEMENTS"),
        Branch("bits", [.. trophies.Select((t, i) => Branch($"{i}", Word("name", t), Branch("display", Branch("name", Word("english", "Name of " + t)))))]));

    private void Schema(params byte[][] stats) => File.WriteAllBytes(Path.Combine(Stats, "UserGameStatsSchema_440.bin"),
        [.. Branch("440", Word("gamename", "Game"), Branch("stats", [Branch("1", Word("type", "INT"), Word("name", "KILLS")), .. stats])), 8]);
    private void Player(uint account, params byte[][] stats) => File.WriteAllBytes(Path.Combine(Stats, $"UserGameStats_{account}_440.bin"),
        [.. Branch("cache", [Number("crc", 1), .. stats]), 8]);
    private string[] Has(uint account) => [.. SteamUnlocked.Of(_steam, 440, account).Order()];

    [Fact]
    public void They_are_the_ones_with_their_bit_or_the_time_when_it_was()
    {
        Schema(Bits("8", "A", "B", "C"), Bits("9", "D", "E"), Bits("10", "F"));
        Player(7, Branch("8", Number("data", 0b101)), Branch("9", Number("data", 0), Branch("AchievementTimes", Number("1", 1436938077))));
        Assert.Equal(["A", "C", "E"], Has(7));
    }

    [Fact]
    public void The_last_bit_of_32_counts_too()
    {
        Schema(Bits("8", [.. Enumerable.Range(0, 33).Select(i => $"T{i}")]));
        Player(7, Branch("8", Number("data", int.MinValue)));
        Assert.Equal(["T31"], Has(7));
    }

    [Fact]
    public void Those_of_somebody_else_are_never_taken()
    {
        Schema(Bits("8", "A", "B"));
        Player(7, Branch("8", Number("data", 1)));
        Assert.Empty(Has(5));
        Assert.Equal(["A"], Has(0)); // nobody is signed in now, and only one has played it
        Player(5, Branch("8", Number("data", 2)));
        Assert.Empty(Has(0)); // who knows which
        Assert.Equal(["B"], Has(5));
    }

    [Fact]
    public void Without_files_or_with_broken_ones_nothing_is_known()
    {
        Assert.Empty(Has(7));
        Player(7, Branch("8", Number("data", 1)));
        Assert.Empty(Has(7)); // the names are missing
        Schema(Bits("8", "A"));
        Assert.Equal(["A"], Has(7));
        var path = Path.Combine(Stats, "UserGameStats_7_440.bin");
        var whole = File.ReadAllBytes(path);
        for (int cut = 0; cut < whole.Length; cut++)
        {
            File.WriteAllBytes(path, whole[..cut]);
            Assert.Empty(Has(7));
        }
        File.WriteAllBytes(path, [.. Enumerable.Repeat(new byte[] { 0, 65, 0 }, 100_000).SelectMany(b => b)]); // endless branches
        Assert.Empty(Has(7));
        File.WriteAllText(path, "this is something else");
        Assert.Empty(Has(7));
        Player(7, Word("8", "x"), Branch("9", Word("data", "y")));
        Assert.Empty(Has(7));
        Directory.Delete(Stats, recursive: true);
        Assert.Empty(Has(0));
        Directory.CreateDirectory(Stats); // for the end
    }
}
