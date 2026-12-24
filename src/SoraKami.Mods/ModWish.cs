using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SoraKami.Games;

namespace SoraKami.Mods;

/// <summary>Which mod the player asks for out loud. Being wrong is not dangerous: before anything is installed they are told which one it is.</summary>
public static partial class ModWish
{
    /// <summary>What is left of the words without the asking: "Oye, instálame el OptiScaler." is "OptiScaler".</summary>
    /// <returns>Null if nothing is left, or if it is for not having it.</returns>
    public static string? Of(string words)
    {
        if (Not().IsMatch(Plain(words))) return null;
        var left = words.Split((char[])[' ', ',', ';', ':', '¡', '!', '¿', '?', '"', '«', '»'], StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('.')).SkipWhile(w => w.Length == 0 || Asking().IsMatch(Plain(w)));
        var wish = string.Join(' ', left.Reverse().SkipWhile(w => w.Length == 0 || Manners().IsMatch(Plain(w))).Reverse());
        return Letters(wish).Length < 2 ? null : wish[..Math.Min(wish.Length, 60)].Trim();
    }

    /// <summary>The one that sounds most like it, if there is only one. The microphone writes English names as it can: "Opti Escaler".</summary>
    public static ModInfo? Among(IEnumerable<ModInfo> mods, string wish)
    {
        var said = Letters(wish);
        string[] words = [.. wish.Split(' ').Select(Letters)];
        // Among other words it has to be said just like that, or half of the language would sound like some mod.
        var parts = Enumerable.Range(0, words.Length).SelectMany(from => Enumerable.Range(1, words.Length - from).Select(count => string.Concat(words.Skip(from).Take(count)))).ToHashSet();
        var close = mods.Select(m => (Mod: m, Name: Letters(m.Name))).Select(m => (m.Mod, Off: parts.Contains(m.Name) ? 0 : Distance(said, m.Name), Most: m.Name.Length / 3))
            .Where(m => m.Off <= m.Most).OrderBy(m => m.Off).ToArray();
        return close.Length > 0 && (close.Length == 1 || close[0].Off < close[1].Off) ? close[0].Mod : null;
    }

    private static string Letters(string text) => string.Concat(Plain(text).Where(char.IsAsciiLetterOrDigit));
    private static string Plain(string text) =>
        string.Concat(text.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    /// <summary>How many letters have to be added, taken out or changed.</summary>
    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            (int corner, row[0]) = (row[0], i);
            for (int j = 1; j <= b.Length; j++) (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }

    // There are mods called "No" something, so it only counts before the asking.
    [GeneratedRegex(@"\b(?:(?:no|ni|nunca|tampoco)\s+(?:\w+\s+){0,2}?(?:instal|pon|quier|descarg|baj|busc|busqu|met|anad|necesit)|quita|desinstal|desactiv|deshabilit|borra|elimin|saca|(?:que|como|cual|cuanto|donde)\s+(?:es|son|hace|va|funciona|instal|se)\b)")] private static partial Regex Not();
    [GeneratedRegex(@"\A(?:oye|vale|venga|bueno|por|favor|porfa|claude|sora|sorakami|quiero|quisiera|querria|necesito|dame|(?:instal|busc|busqu|descarg|baj|anad)(?:a|ar|alo|ala|ame|amelo|amela|arme|e|es)|(?:pon|mete)(?:r|me|lo|melo)?|que|me|puedes|podrias|el|la|los|las|un|una|unos|unas|algun|alguno|mods?|de|del|para|llamado|llama|se)\z")] private static partial Regex Asking();
    [GeneratedRegex(@"\A(?:por|favor|porfa|gracias|vale|anda|venga|claude|sora)\z")] private static partial Regex Manners();
}
