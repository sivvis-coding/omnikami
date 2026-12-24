using System.Net;
using System.Text.RegularExpressions;
using SoraKami.Games;

namespace SoraKami.Mods;

/// <summary>What the author of a mod has written, with the marks of a forum, as plain text. Its pictures, videos and links stay out: nothing in it is ever opened.</summary>
internal static class NexusText
{
    // Strangers write what goes through these: without going back, no text can make them take for ever.
    private const RegexOptions Safely = RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline;
    private static readonly Regex Line = new(@"\r?\n?<br\s*/?>\r?\n?|\[/?(?:line|heading|center|quote|code|spoiler|list)(?:=[^\]\n]{0,200})?\]", Safely);
    private static readonly Regex Seen = new(@"\[(?:img|youtube|video)(?:=[^\]\n]{0,200})?\][^\[]{0,500}\[/(?:img|youtube|video)\]", Safely);
    // Only the ones there are: authors write things like [NSFW] or [1.2] too.
    private static readonly Regex Mark = new(@"\[/?(?:b|i|u|s|url|size|color|font|left|right|justify|sub|sup|email|img|youtube|video|\*)(?:=[^\]\n]{0,500})?\]|</?[a-z][^<>\n]{0,300}>", Safely);

    public static string Plain(string text, int most)
    {
        var plain = Line.Replace(SafePath.Start(text, 40_000), "\n");
        plain = Mark.Replace(Seen.Replace(plain, "").Replace("[*]", "\n• "), "");
        var lines = WebUtility.HtmlDecode(plain).Split('\n').Select(l => SafePath.Shown(l, int.MaxValue).Replace("\uFEFF", "").Trim());
        // Never two empty lines together, nor a bullet with nothing.
        plain = string.Join('\n', lines.Where(l => l != "•").Aggregate(new List<string>(), (all, line) => { if (line.Length > 0 || all.Count > 0 && all[^1].Length > 0) all.Add(line); return all; })).Trim();
        return plain.Length > most ? SafePath.Start(plain, most).TrimEnd() + "…" : plain;
    }
}
