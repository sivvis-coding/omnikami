using System.Buffers.Binary;
using System.Text;
using Microsoft.Win32;

namespace SoraKami.Windows;

/// <summary>
/// Which trophies the player has, from what the Steam program keeps on this machine for each game that has been opened here.
/// Nobody has to sign in and nothing is asked over the internet. The files are Steam's own and it does not say how they are
/// made: whatever is not as expected counts as knowing nothing.
/// </summary>
public static class SteamUnlocked
{
    private const int TooBig = 16_000_000, TooDeep = 16;

    /// <summary>Steam's internal names. None if they cannot be known.</summary>
    public static IReadOnlySet<string> Of(int appId) => SteamLibrary.SteamFolder() is { } steam ? Of(steam, appId, Account()) : None;
    private static readonly IReadOnlySet<string> None = new HashSet<string>();

    /// <summary>Who is signed in to Steam now, or 0.</summary>
    private static uint Account() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", 0) is int id ? (uint)id : 0;

    internal static IReadOnlySet<string> Of(string steam, int appId, uint account)
    {
        try
        {
            var folder = Path.Combine(steam, "appcache", "stats");
            if (Mine(folder, appId, account) is not { } mine) return None;
            var had = Read(mine).Under("cache");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Each of these has up to 32 trophies, one per bit.
            foreach (var (id, stat) in Read(Path.Combine(folder, $"UserGameStatsSchema_{appId}.bin")).Under($"{appId}").Under("stats").Branches())
            {
                var (own, times) = (had.Under(id), had.Under(id).Under("AchievementTimes"));
                foreach (var (bit, trophy) in stat.Under("bits").Branches())
                    if (int.TryParse(bit, out int at) && at is >= 0 and < 32 && (own.Number("data") >> at & 1 | times.Number(bit)) != 0 && trophy.Leaves.GetValueOrDefault("name") is string name)
                        names.Add(name);
            }
            return names;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { return None; }
    }

    /// <summary>Of the one who is signed in. If nobody is, of the only one who has played it here: never of one among several.</summary>
    private static string? Mine(string folder, int appId, uint account)
    {
        if (!Directory.Exists(folder)) return null;
        if (account == 0) return Directory.GetFiles(folder, $"UserGameStats_*_{appId}.bin") is [var only] ? only : null;
        var path = Path.Combine(folder, $"UserGameStats_{account}_{appId}.bin");
        return File.Exists(path) ? path : null;
    }

    private sealed class Node
    {
        public Dictionary<string, object> Leaves { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Node Under(string name) => Leaves.GetValueOrDefault(name) as Node ?? new();
        public IEnumerable<(string Name, Node Node)> Branches() => Leaves.Where(l => l.Value is Node).Select(l => (l.Key, (Node)l.Value));
        public long Number(string name) => Leaves.GetValueOrDefault(name) is long n ? n : 0;
    }

    private static Node Read(string path)
    {
        // Steam may be writing it.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length > TooBig) throw new InvalidDataException();
        var all = new byte[file.Length];
        file.ReadExactly(all);
        int at = 0;
        return Branch(all, ref at, 0);
    }

    /// <summary>Each thing is what kind it is, its name ended in a zero, and its value.</summary>
    private static Node Branch(ReadOnlySpan<byte> all, ref int at, int depth)
    {
        if (depth > TooDeep) throw new InvalidDataException();
        var node = new Node();
        while (true)
        {
            byte kind = Next(all, ref at, 1)[0];
            if (kind == 8) return node;
            var name = Text(all, ref at);
            node.Leaves[name] = kind switch
            {
                0 => Branch(all, ref at, depth + 1),
                1 => Text(all, ref at),
                2 => (long)BinaryPrimitives.ReadInt32LittleEndian(Next(all, ref at, 4)),
                3 or 4 or 6 => Next(all, ref at, 4).ToArray(), // of no use here
                7 => (long)BinaryPrimitives.ReadUInt64LittleEndian(Next(all, ref at, 8)),
                _ => throw new InvalidDataException(),
            };
        }
    }

    private static ReadOnlySpan<byte> Next(ReadOnlySpan<byte> all, ref int at, int count)
    {
        if (count > all.Length - at) throw new InvalidDataException(); // it is cut short
        at += count;
        return all.Slice(at - count, count);
    }

    private static string Text(ReadOnlySpan<byte> all, ref int at)
    {
        int length = all[at..].IndexOf((byte)0);
        if (length < 0) throw new InvalidDataException();
        return Encoding.UTF8.GetString(Next(all, ref at, length + 1)[..length]);
    }
}
