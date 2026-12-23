using System.Text.Json;

namespace OmniKami.Trophies;

/// <summary>What the player has written down about one trophy.</summary>
public sealed record TrophyMark(bool Done = false, int Count = 0, string? Note = null, bool Revealed = false);

/// <summary>
/// The player's progress in one game, saved on this machine only. It is kept by Steam's internal name,
/// so new trophies from a DLC, or renamed ones, never lose what was already marked. Use a single copy per
/// file: a second one would write its own old marks over the new ones.
/// </summary>
public sealed class TrophyProgress
{
    private readonly string _path;
    private readonly Dictionary<string, TrophyMark> _marks;

    public TrophyProgress(string path)
    {
        _path = path;
        _marks = Read(path) ?? Read(path + ".bak") ?? [];
    }

    public TrophyMark this[string id] => _marks.GetValueOrDefault(id) ?? new();

    public void Set(string id, TrophyMark mark)
    {
        _marks[id] = mark;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Write aside and swap: running out of battery here must not cost the player their list.
        var draft = _path + ".new";
        File.WriteAllText(draft, JsonSerializer.Serialize(_marks));
        if (File.Exists(_path)) File.Replace(draft, _path, _path + ".bak"); else File.Move(draft, _path);
    }

    /// <summary>Adds one to a counter, and marks the trophy when it reaches the target.</summary>
    public void Count(Trophy trophy, int change)
    {
        if (trophy.Target is not { } target) return;
        var mark = this[trophy.Id];
        int count = Math.Clamp(mark.Count + change, 0, target);
        Set(trophy.Id, mark with { Count = count, Done = count == target });
    }

    public void SetDone(Trophy trophy, bool done) =>
        Set(trophy.Id, this[trophy.Id] with { Done = done, Count = done ? trophy.Target ?? 0 : this[trophy.Id].Count == trophy.Target ? 0 : this[trophy.Id].Count });

    private static Dictionary<string, TrophyMark>? Read(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, TrophyMark>>(File.ReadAllText(path)) : null; }
        catch (JsonException) { return null; }
    }
}
