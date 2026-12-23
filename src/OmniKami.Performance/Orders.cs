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
            "limite #", "limite a #", "limite de #", "limita a #", "limitalo a #", "dejalo a #", "dejalo en #", "fijalo a #", "fijalo en #", "bajalo a #", "subelo a #", "quiero #"],
        NoLimit = ["sin limite", "sin limite de fps", "ponlo sin limite", "quita el limite", "quitale el limite", "quita el limite de fps", "quita el tope"],
        Back = ["deshaz", "deshazlo", "deshazlo todo", "deshaz los cambios", "quita los cambios", "vuelve atras", "vuelve a como estaba",
            "dejalo como estaba", "dejalo todo como estaba", "dejalo como estaba antes", "ponlo como estaba", "ponlo todo como estaba", "ponlo como estaba antes"],
        Stutter = ["va a tirones", "me va a tirones", "el juego va a tirones", "va a saltos", "va a trompicones", "da tirones", "pega tirones",
            "va mal", "me va mal", "el juego va mal", "me va muy mal", "va lento", "me va lento", "el juego va lento", "me va muy lento", "no va fluido",
            "mas fluidez", "quiero mas fluidez", "mas fluido", "quiero que vaya mas fluido", "quiero que vaya mejor", "mas fps", "quiero mas fps"],
        Blurry = ["se ve borroso", "lo veo borroso", "el juego se ve borroso", "esta borroso", "se ve mal", "el juego se ve mal", "se ve muy mal", "se ve fatal",
            "quiero verlo mejor", "quiero que se vea mejor", "mas nitidez", "quiero mas nitidez", "quiero mejor imagen"];

    private static readonly (string Letters, Func<int, Order> What)[] Phrases =
    [
        .. Limit.SelectMany(p => new[] { p, p + " fps" }).Select(p => (Joined(p), (Func<int, Order>)(n => new Order.Cap(n)))),
        .. NoLimit.Select(p => (Joined(p), (Func<int, Order>)(_ => new Order.Cap(null)))),
        .. Back.Select(p => (Joined(p), (Func<int, Order>)(_ => new Order.Undo()))),
        .. Stutter.Select(p => (Joined(p), (Func<int, Order>)(_ => new Order.Help(Symptom.Stutter)))),
        .. Blurry.Select(p => (Joined(p), (Func<int, Order>)(_ => new Order.Help(Symptom.Blurry)))),
    ];

    private static readonly (string Word, int Value)[] Numbers = [.. Spelled().OrderByDescending(n => n.Word.Length)];

    /// <param name="words">As they come from the microphone.</param>
    /// <returns>Null if it is anything else.</returns>
    public static Order? Understand(string words)
    {
        if (words.AsSpan().ContainsAny('?', '¿')) return null;
        // "Me va mal, quiero más fluidez" asks for the same twice.
        var asked = Pieces().Split(Manners().Replace(Plain(words), " ")).Select(Joined).Where(p => p.Length > 0).Select(One).Distinct().ToArray();
        return asked is [{ } order] ? order : null;
    }

    private static Order? One(string text)
    {
        foreach (var (word, value) in Numbers) text = text.Replace(word, $"{value}");
        int fps = 0;
        if (Number().Matches(text) is [var number])
        {
            if (!int.TryParse(number.Value, out fps) || fps is < GamePlan.LowestTarget or > GamePlan.HighestTarget) return null;
            text = text.Replace(number.Value, "#");
        }
        // One letter in six may be another: "Poloa 60" and "Va tirones" are what sometimes comes from the microphone.
        return Phrases.Select(p => (p.What, Off: Distance(text, p.Letters), Allowed: p.Letters.Length / 6)).Where(p => p.Off <= p.Allowed)
            .OrderBy(p => p.Off).FirstOrDefault().What?.Invoke(fps);
    }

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
    [GeneratedRegex(@"\b(?:oye|vale|venga|anda|bueno|porfa|por favor)\b")] private static partial Regex Manners();
    [GeneratedRegex("[0-9]+")] private static partial Regex Number();
}
