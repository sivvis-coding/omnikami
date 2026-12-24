using System.Text.Json;
using System.Text.RegularExpressions;

namespace SoraKami.Assistant;

/// <param name="Text">What it says.</param>
/// <param name="Proposed">What it would change: names and values as it has written them, that nobody has checked. Null for nothing.</param>
public sealed partial record Answer(string Text, IReadOnlyDictionary<string, string>? Proposed = null)
{
    private const string Opening = "<propuesta>";
    public bool Empty => this is { Text: "", Proposed: null };

    /// <summary>Takes apart what has been written until now. What is for the program never gets to the player, not even in part.</summary>
    /// <param name="whole">There is no more to come.</param>
    /// <exception cref="AssistantException">It proposes something that cannot be understood.</exception>
    internal static Answer From(string written, bool whole)
    {
        var text = Tag().Replace(written, "");
        if (text.LastIndexOf('<') is >= 0 and var last && Opening.StartsWith(text[last..])) text = text[..last];
        text = whole ? text.Trim() : text.TrimStart();
        if (Tag().Match(written) is not { Success: true } tag) return new(text);
        if (!tag.Groups["end"].Success) return whole ? throw Nonsense() : new(text);
        try
        {
            using var json = JsonDocument.Parse(tag.Groups["what"].Value);
            var proposed = new Dictionary<string, string>();
            foreach (var one in json.RootElement.EnumerateObject())
                proposed[one.Name] = one.Value.ValueKind switch
                {
                    JsonValueKind.String => one.Value.GetString()!.Trim(), JsonValueKind.Number => one.Value.GetRawText(),
                    JsonValueKind.True => "sí", JsonValueKind.False => "no",
                    _ => throw Nonsense(),
                };
            return new(text, proposed);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw Nonsense(); }
    }

    private static AssistantException Nonsense() => new("Claude ha propuesto algo que no entiendo, así que no he tocado nada. Pídeselo de otra manera.");

    [GeneratedRegex("<propuesta>(?<what>.*?)(?:(?<end></propuesta>)|$)", RegexOptions.Singleline)] private static partial Regex Tag();
}
