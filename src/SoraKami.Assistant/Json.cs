using System.Text.Json;

namespace SoraKami.Assistant;

/// <summary>What Claude Code writes may be anything, so nothing here takes for granted what is inside.</summary>
internal static class Json
{
    public static JsonDocument? Parse(string text)
    {
        try { return JsonDocument.Parse(text); }
        catch (JsonException) { return null; }
    }

    public static JsonElement? Find(this JsonElement from, params ReadOnlySpan<string> path)
    {
        foreach (var name in path)
            if (from.ValueKind != JsonValueKind.Object || !from.TryGetProperty(name, out from)) return null;
        return from;
    }

    public static string? Word(this JsonElement from, params ReadOnlySpan<string> path)
    {
        try { return from.Find(path) is { ValueKind: JsonValueKind.String } word ? word.GetString() : null; }
        catch (InvalidOperationException) { return null; } // half a character
    }
}
