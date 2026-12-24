using System.Globalization;
using System.Text.RegularExpressions;

namespace SoraKami.Reports;

/// <summary>Takes out of a text what says who the player is: the reports are public.</summary>
/// <param name="user">Name of the Windows account.</param>
/// <param name="home">Its folder.</param>
public sealed partial class Cleaner(string user, string machine, string home)
{
    public static Cleaner ForThisMachine() =>
        new(Environment.UserName, Environment.MachineName, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public string Clean(string text)
    {
        text = Without(text, home, "(tu carpeta)", whole: false);
        foreach (var path in new[] { QuotedPath(), AnyPath() }) text = path.Replace(text, m => m.Groups["file"].Value is { Length: > 0 } file ? file : "(carpeta)");
        text = Mail().Replace(text, "(correo)");
        text = Key().Replace(text, "(clave)");
        text = SteamId().Replace(text, "(cuenta de Steam)");
        // One may be part of the other.
        (string Name, string Instead)[] who = [(user, "(usuario)"), (machine, "(equipo)")];
        return who.OrderByDescending(w => w.Name.Length).Aggregate(text, (t, w) => Without(t, w.Name, w.Instead));
    }

    // The account may be "ivan" and the player say "Iván".
    private static string Without(string text, string name, string instead, bool whole = true)
    {
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        // An account called "usuario" says nothing about anybody, and what is clean must not change when it is cleaned again.
        if (name.Trim().Length < 3 || compare.Compare($"({name})", instead, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0) return text;
        for (int from = 0; from < text.Length;)
        {
            int at = compare.IndexOf(text.AsSpan(from), name, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace, out int length);
            if (at < 0) break;
            at += from;
            bool inside = whole && (at > 0 && char.IsLetterOrDigit(text[at - 1]) || at + length < text.Length && char.IsLetterOrDigit(text[at + length]));
            if (inside) { from = at + Math.Max(1, length); continue; }
            text = text[..at] + instead + text[(at + length)..];
            from = at + instead.Length;
        }
        return text;
    }

    // Windows tells where a path ends, and then nothing has to be guessed. It may have quotes of its own inside.
    [GeneratedRegex("""(?<=')(?:[A-Za-z]:|\\\\|\(tu carpeta\))[^\r\n]*?(?:[\\/](?<file>[^\\/\r\n]*?\.[A-Za-z0-9]{1,8}))?(?='(?![\p{L}\d]))""")]
    private static partial Regex QuotedPath();
    // Of a path only the name of the file stays: it helps, and the folders say whose machine it is.
    // A folder can have spaces, so everything up to the last slash goes. Better to lose a word than to tell a name.
    [GeneratedRegex("""(?:(?<![A-Za-z])[A-Za-z]:|\\\\[^\\/\s'"«»]+|\(tu carpeta\))(?:[\\/]+(?:[^\\/:*?"<>|'«»\r\n]|(?<=\p{L})'(?=\p{L}))+)*[\\/]+(?:(?<file>[^\\/:*?"<>|'«»\r\n]*?\.[A-Za-z0-9]{1,8})(?![A-Za-z0-9])|[^\\/:*?"<>|'«»\s]*)""")]
    private static partial Regex AnyPath();
    [GeneratedRegex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")] private static partial Regex Mail();
    [GeneratedRegex(@"\b(?:gh[a-z]_|github_pat_|sk-)[\w-]{10,}")] private static partial Regex Key();
    [GeneratedRegex(@"\b7656119\d{10}\b")] private static partial Regex SteamId();
}
