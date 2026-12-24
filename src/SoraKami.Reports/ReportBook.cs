using System.Text.Json.Serialization;
using SoraKami.Games;

namespace SoraKami.Reports;

/// <summary>Something that went wrong, as the player told it.</summary>
/// <param name="Facts">What the machine was doing then, in lines ready to read.</param>
/// <param name="Tried">When it was first sent. Written down before sending it, because the answer may never come back.</param>
/// <param name="Url">The issue, once it is published. Those are no longer kept.</param>
public sealed record Report(string Id, DateTimeOffset When, string Text, IReadOnlyList<string> Facts, DateTimeOffset? Tried = null, string? Url = null)
{
    /// <summary>The first sentence.</summary>
    [JsonIgnore] public string Headline
    {
        get
        {
            var line = Text.Trim().Split('\n')[0].Trim().TrimEnd('.');
            int end = line.IndexOfAny(['.', '?', '!']);
            if (end > 15) line = line[..(line[end] == '.' ? end : end + 1)];
            if (line.Length > 80) line = line[..(line.LastIndexOf(' ', 79) is > 40 and var cut ? cut : 79)].TrimEnd(' ', ',') + "…";
            return line.Length == 0 ? "Sin título" : char.ToUpper(line[0]) + line[1..];
        }
    }

    /// <summary>Exactly what is published. GitHub shows the facts as they are, without giving a meaning to any sign.</summary>
    [JsonIgnore] public string Body => $"{Text.Trim()}\n\n```text\n{string.Join('\n', Facts).Replace("```", "'''")}\n```\n\n{Mark}\n";

    /// <summary>Tells this report from any other in the repository. It is not seen there. With the name that the program had: some were sent like that.</summary>
    internal string Mark => $"<!-- omnikami:{Id} -->";
}

/// <summary>What the player has noted, one file each. What says who they are is taken out before keeping it.</summary>
/// <param name="folder">Private folder where they are kept.</param>
public sealed class ReportBook(string folder, Cleaner cleaner)
{
    // The screen reads them while they are written from other threads, and Windows does not let a file that is being read be changed.
    private readonly Lock _one = new();

    /// <summary>The ones that are not published yet, oldest first.</summary>
    public IReadOnlyList<Report> Pending()
    {
        lock (_one) return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*.json").Select(Read).OfType<Report>().OrderBy(r => r.When)];
    }

    // The name of the file says which one it is, whatever is written inside. It is published too, so it can only be one of ours.
    private static Report? Read(string path)
    {
        try
        {
            return Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id)
                && SafeFile.Read<Report>(path) is { Text: not null, Facts: not null } r && !r.Facts.Contains(null) ? r with { Id = id.ToString("N") } : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } // another program has it: the next time
    }

    public Report Add(string text, IEnumerable<string> facts) => Keep(new(Guid.NewGuid().ToString("N"), DateTimeOffset.Now, text, [.. facts]));

    /// <returns>As it has been kept, which is as it will be published.</returns>
    public Report Keep(Report report)
    {
        report = report with { Text = cleaner.Clean(report.Text), Facts = [.. report.Facts.Select(cleaner.Clean)] };
        lock (_one) SafeFile.Write(Path.Combine(folder, report.Id + ".json"), report);
        return report;
    }

    public void Delete(Report report) { lock (_one) File.Delete(Path.Combine(folder, report.Id + ".json")); }

    /// <summary>One report out of two about the same thing.</summary>
    public Report Join(Report first, Report second)
    {
        // Whichever may be published already must go on being the same one.
        if (first.Tried is not null && second.Tried is not null) throw new PlayerException("Publica antes uno de los dos: puede que ya estén en GitHub.");
        var stays = second.Tried is null ? first : second;
        var joined = Keep(stays with
        {
            When = first.When < second.When ? first.When : second.When,
            Text = $"{first.Text.Trim()}\n\n{second.Text.Trim()}", Facts = [.. first.Facts, "", .. second.Facts],
        });
        Delete(stays == first ? second : first);
        return joined;
    }
}
