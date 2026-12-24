using System.Text.Json;
using SoraKami.Games;

namespace SoraKami.Trophies;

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
        _marks = SafeFile.Read<Dictionary<string, TrophyMark>>(path) ?? SafeFile.Read<Dictionary<string, TrophyMark>>(path + ".bak") ?? [];
    }

    public TrophyMark this[string id] => _marks.GetValueOrDefault(id) ?? new();

    public void Set(string id, TrophyMark mark)
    {
        _marks[id] = mark;
        Save();
    }

    private void Save()
    {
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

    public void SetDone(Trophy trophy, bool done) => Set(trophy.Id, With(trophy, done));

    /// <summary>All at once: each time is a file to write.</summary>
    public void SetDone(IReadOnlyCollection<Trophy> trophies)
    {
        foreach (var t in trophies) _marks[t.Id] = With(t, true);
        if (trophies.Count > 0) Save();
    }

    private TrophyMark With(Trophy trophy, bool done)
    {
        var mark = this[trophy.Id];
        return mark with { Done = done, Count = done ? trophy.Target ?? 0 : mark.Count == trophy.Target ? 0 : mark.Count };
    }
}
