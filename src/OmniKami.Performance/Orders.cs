using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OmniKami.Games;

namespace OmniKami.Performance;

/// <summary>Something that the player asks for in a few words.</summary>
public abstract record Order
{
    /// <param name="Fps">Null for no limit.</param>
    public sealed record Cap(int? Fps) : Order;
    public sealed record Help(Symptom Symptom) : Order;
    public sealed record Undo : Order;
}

/// <summary>
/// Understands what needs nobody else, and only when it is all that has been said: what else there is, and any question, is for
/// somebody who understands it better. To understand something new, add it to the phrases.
/// </summary>
public static partial class Orders
{
    // As they are said, without accents. # is a number, and can be followed by "fps".
    private static readonly string[]
        Limit = ["#", "a #", "ponlo a #", "ponlo en #", "ponmelo a #", "ponme a #", "pon #", "pon el limite a #", "pon el limite en #", "pon un limite de #",
            "limite #", "limite a #", "limite de #", "limita a #", "limitalo a #", "dejalo a #", "dejalo en #", "fijalo a #", "fijalo en #", "quiero #"],
        Move = ["baja a #", "sube a #", "bajalo a #", "subelo a #", "baja el limite a #", "sube el limite a #"],
        NoLimit = ["sin limite", "sin limite de fps", "ponlo sin limite", "dejalo sin limite", "quita limite", "quita el limite", "quitale el limite", "quita el limite de fps", "quita el tope", "quita el tope de fps"],
        Back = ["deshaz", "deshazlo", "deshazlo todo", "deshaz los cambios", "quita los cambios", "vuelve atras", "vuelve a como estaba",
            "dejalo como estaba", "dejalo todo como estaba", "dejalo como estaba antes", "ponlo como estaba", "ponlo todo como estaba", "ponlo como estaba antes"],
        Stutter = ["va a tirones", "me va a tirones", "el juego va a tirones", "va a saltos", "va a trompicones", "da tirones", "pega tirones",
            "va mal", "me va mal", "el juego va mal", "me va muy mal", "va lento", "me va lento", "el juego va lento", "me va muy lento", "no va fluido",
            "mas fluidez", "quiero mas fluidez", "mas fluido", "quiero que vaya mas fluido", "quiero que vaya mejor", "mas fps", "quiero mas fps"],
        Blurry = ["se ve borroso", "lo veo borroso", "el juego se ve borroso", "esta borroso", "se ve mal", "el juego se ve mal", "se ve muy mal", "se ve fatal",
            "quiero verlo mejor", "quiero que se vea mejor", "mas nitidez", "quiero mas nitidez", "quiero mejor imagen"];

    /// <param name="Spare">Letters that may be others.</param>
    private sealed record Phrase(string Letters, string Turns, int Spare, Func<int, Order> What);
    private static readonly Phrase[] Phrases =
    [
        .. Said(Limit.SelectMany(p => new[] { p, p + " fps" }), n => new Order.Cap(n)),
        .. Said(Move.SelectMany(p => new[] { p, p + " fps" }), n => new Order.Cap(n), exact: true), // without the "a" it is how much
        .. Said(NoLimit, _ => new Order.Cap(null)), .. Said(Back, _ => new Order.Undo()),
        .. Said(Stutter, _ => new Order.Help(Symptom.Stutter)), .. Said(Blurry, _ => new Order.Help(Symptom.Blurry)),
    ];

    // One letter in six may be another: "Poloa 60" and "Va tirones" are what sometimes comes from the microphone.
    private static IEnumerable<Phrase> Said(IEnumerable<string> phrases, Func<int, Order> what, bool exact = false) =>
        phrases.Select(p => new Phrase(Joined(p), Turning(p), exact ? 0 : Joined(p).Length / 6, what));

    private static readonly (string Word, int Value)[] Numbers = [.. Spelled().OrderByDescending(n => n.Word.Length)];

    /// <param name="words">As they come from the microphone.</param>
    /// <returns>Null if it is anything else.</returns>
    public static Order? Understand(string words)
    {
        if (words.AsSpan().ContainsAny('?', '¿', '%')) return null;
        // "Me va mal, quiero más fluidez" asks for the same twice.
        var asked = Pieces().Split(Manners().Replace(Plain(words), " ")).Where(p => Joined(p).Length > 0).Select(One).Distinct().ToArray();
        return asked is [{ } order] ? order : null;
    }

    private static Order? One(string piece)
    {
        var (text, turns) = (Joined(piece), Turning(piece));
        foreach (var (word, value) in Numbers) text = text.Replace(word, $"{value}");
        int fps = 0;
        if (Number().Matches(text) is [var number])
        {
            if (!int.TryParse(number.Value, out fps) || fps is < GamePlan.LowestTarget or > GamePlan.HighestTarget) return null;
            text = text.Replace(number.Value, "#");
        }
        // The number is no letter that can be missing, and what is around it may change everything: "a 20 más", "25 W". "Al 80" may be of
        // anything that goes up to 100.
        int at = text.IndexOf('#');
        if (at >= 0 && (text[(at + 1)..] is not ("" or "fps") || text[..at].EndsWith("al"))) return null;
        return Phrases.Where(p => p.Letters.Contains('#') == at >= 0).Select(p => (Phrase: p, Off: Distance(text, p.Letters)))
            .Where(p => p.Off == 0 || p.Off <= p.Phrase.Spare && p.Phrase.Turns == turns).OrderBy(p => p.Off).FirstOrDefault().Phrase?.What(fps);
    }

    /// <summary>The words that make it mean the opposite, or something else. They are so short that they would pass for a few wrong letters.</summary>
    private static string Turning(string words) => string.Join(' ', Turns().Matches(words).Select(m => m.Value));

    private static string Plain(string words) =>
        string.Concat(words.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    // Where a word ends is the first thing to get lost.
    private static string Joined(string words) => string.Concat(Plain(words).Where(c => char.IsAsciiLetterOrDigit(c) || c == '#'));

    private static IEnumerable<(string Word, int Value)> Spelled()
    {
        string[] units = ["", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve"], tens = ["treinta", "cuarenta", "cincuenta", "sesenta", "setenta", "ochenta", "noventa"];
        for (int u = 0; u < 10; u++)
        {
            yield return (u == 0 ? "veinte" : "veinti" + units[u], 20 + u);
            for (int t = 0; t < tens.Length; t++) yield return (u == 0 ? tens[t] : $"{tens[t]}y{units[u]}", 30 + 10 * t + u);
        }
        yield return ("cien", 100);
        yield return ("cientoveinte", 120);
    }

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

    [GeneratedRegex(@"[.,;:!¡]+")] private static partial Regex Pieces();
    [GeneratedRegex(@"\b(?:oye|vale|venga|anda(?! a\b)|bueno|porfa|por favor)\b")] private static partial Regex Manners(); // "anda a 40" is how it runs
    // "Como está" is to leave it alone; "como estaba", to go back. There are other limits than the one of the FPS, and what is heard is
    // not what is seen. "Ponla a 80" is of the sharpness, or of the screen.
    [GeneratedRegex(@"\b(?:no|ni|sin|con|menos|peor|esta|fps|va|vaya|ve|veo|vea|verlo|\w+las?(?=\s+(?:a|en)\b))\b")] private static partial Regex Turns();
    [GeneratedRegex("[0-9]+")] private static partial Regex Number();
}
