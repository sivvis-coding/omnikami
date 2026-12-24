namespace SoraKami.Mods;

/// <summary>Some downloads have the same file in several folders, one for each colour or for each store, and the player is meant to put one.</summary>
internal static class Versions
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    /// <summary>The files of each, with what comes for all of them. Empty if there is nothing to choose.</summary>
    /// <param name="names">Files of the mod, with forward slashes.</param>
    /// <param name="program">Folder of the game's program, or null.</param>
    public static IReadOnlyList<(string Name, IEnumerable<string> Files)> Of(IReadOnlyList<string> names, string? program)
    {
        bool unreal = Unreal.Is(program);
        // As much of the path of each as it takes to tell it from the others.
        var tops = names.Where(n => ModInstaller.IsDoor(n) || unreal && Unreal.IsPacked(n)).GroupBy(What, Folders.Of, Paths).Select(g => g.Distinct(Paths).ToArray()).Where(same => same.Length > 1).SelectMany(same =>
        {
            var times = same.SelectMany(Folders.Steps).CountBy(t => t, Paths).ToDictionary(Paths);
            return same.Select(f => Folders.Steps(f).FirstOrDefault(t => times[t] == 1) ?? f);
        }).ToHashSet(Paths);
        if (tops.Count == 0) return [];
        var of = names.Select(n => (Name: n, Top: Folders.Steps(Folders.Of(n)).LastOrDefault(tops.Contains))).ToArray();
        var common = Folders.Steps(tops.First()).Last(t => tops.All(o => IsIn(t, o)));
        return [.. tops.Order(Paths).Select(top => (top[common.Length..].Trim('/'), Files(top)))];

        // Only when somebody wants them: an archive could have thousands of versions.
        IEnumerable<string> Files(string top)
        {
            var replaced = of.Where(n => Paths.Equals(n.Top, top)).Select(n => What(n.Name)).ToHashSet(Paths);
            foreach (var n in of)
                if (n.Top is null || Paths.Equals(n.Top, top) || IsIn(n.Top, top) && !replaced.Contains(What(n.Name))) yield return n.Name;
        }
    }

    // The program only looks for doors in its own folder, so any two that are in different ones are of different versions. And a mod of
    // an Unreal game can have a packed file with the same name in each of the two folders for them.
    private static string What(string name) => ModInstaller.IsDoor(name) ? "a door" : $"{name.Split('/').Contains("LogicMods", Paths)} {name[(name.LastIndexOf('/') + 1)..]}";

    private static bool IsIn(string top, string folder) => top.Length == 0 || folder.StartsWith(top, StringComparison.OrdinalIgnoreCase) && (folder.Length == top.Length || folder[top.Length] == '/');
}
