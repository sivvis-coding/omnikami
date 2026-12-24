using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using SoraKami.Games;

namespace SoraKami.Performance.Settings;

/// <summary>Where a value sits in the text, so that it can be replaced without touching anything else.</summary>
/// <param name="Write">Turns the plain value into how this file spells it.</param>
public sealed record Spot(int Start, int Length, string Value, Func<string, string> Write);

/// <summary>
/// Finds a value inside a settings file. To support a new format, add a class here and a name to
/// <see cref="SettingsFormat"/>. Values are replaced in place: comments, order and unknown keys survive.
/// </summary>
public interface ISettingsFormat
{
    /// <summary>Null if the key is not in the file.</summary>
    /// <exception cref="FormatException">The file is damaged.</exception>
    Spot? Find(string text, string key);

    static ISettingsFormat For(SettingsFormat format) => format switch
    {
        SettingsFormat.Xml => new XmlSettings(),
        SettingsFormat.Ini => new IniSettings(),
        SettingsFormat.Json => new JsonSettings(),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };
}

/// <summary>Key: "Name", "Parent/Name" or "Parent/@attribute".</summary>
internal sealed class XmlSettings : ISettingsFormat
{
    public Spot? Find(string text, string key)
    {
        XDocument doc;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException e) { throw new FormatException(e.Message, e); }

        var parts = key.Split('/');
        var attribute = parts[^1].StartsWith('@') ? parts[^1][1..] : null;
        var path = attribute is null ? parts : parts[..^1];
        var element = doc.Descendants().FirstOrDefault(e => Matches(e, path) && (attribute is null || e.Attribute(attribute) is not null));
        if (element is null) return null;

        if (attribute is not null)
        {
            var a = element.Attribute(attribute)!;
            int from = Offset(text, a);
            int open = text.IndexOfAny(['"', '\''], from);
            return new(open + 1, text.IndexOf(text[open], open + 1) - open - 1, a.Value, Escape);
        }
        if (element.HasElements || element.Nodes().FirstOrDefault() is not XText t || t is XCData) return null;
        int start = Offset(text, t);
        return new(start, text.IndexOf('<', start) - start, element.Value.Trim(), Escape);
    }

    private static bool Matches(XElement e, string[] path)
    {
        XElement? at = e;
        for (int i = path.Length - 1; i >= 0; i--, at = at.Parent)
            if (at is null || at.Name.LocalName != path[i]) return false;
        return true;
    }

    private static int Offset(string text, IXmlLineInfo at)
    {
        int i = 0;
        for (int line = 1; line < at.LineNumber; line++)
        {
            i = text.IndexOfAny(['\r', '\n'], i);
            i += text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
        }
        return i + at.LinePosition - 1;
    }

    private static string Escape(string v) => v.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;").Replace("'", "&apos;");
}

/// <summary>Key: "Section/Key". The section may contain slashes, as in Unreal's files.</summary>
internal sealed class IniSettings : ISettingsFormat
{
    public Spot? Find(string text, string key)
    {
        int cut = key.LastIndexOf('/');
        string section = key[..cut], name = key[(cut + 1)..];
        string current = "";
        for (int i = 0; i < text.Length;)
        {
            int end = text.IndexOfAny(['\r', '\n'], i);
            if (end < 0) end = text.Length;
            var line = text.AsSpan(i, end - i);
            var trimmed = line.Trim();
            if (trimmed.Length > 1 && trimmed[0] == '[' && trimmed[^1] == ']') current = trimmed[1..^1].ToString();
            else if (current.Equals(section, StringComparison.OrdinalIgnoreCase) && trimmed.Length > 0 && trimmed[0] is not (';' or '#')
                && line.IndexOf('=') is > 0 and var eq && line[..eq].Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                var value = line[(eq + 1)..];
                int lead = value.Length - value.TrimStart().Length;
                return new(i + eq + 1 + lead, value.Trim().Length, value.Trim().ToString(), v => v);
            }
            i = end + 1;
        }
        return null;
    }
}

/// <summary>Key: "a/b/c". Numbers and booleans keep their type.</summary>
internal sealed class JsonSettings : ISettingsFormat
{
    public Spot? Find(string text, string key)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var path = key.Split('/');
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        int matched = 0; // how many levels of the path we are inside of
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType is JsonTokenType.EndObject && reader.CurrentDepth < matched) return null; // left the right branch without finding it
                if (reader.TokenType is not JsonTokenType.PropertyName) continue;
                bool here = reader.CurrentDepth == matched + 1 && reader.ValueTextEquals(path[matched]);
                reader.Read();
                if (!here) { reader.Skip(); continue; }
                if (matched < path.Length - 1)
                {
                    if (reader.TokenType != JsonTokenType.StartObject) return null;
                    matched++;
                    continue;
                }
                var kind = reader.TokenType;
                if (kind is JsonTokenType.StartObject or JsonTokenType.StartArray) return null;
                int start = Encoding.UTF8.GetCharCount(bytes, 0, (int)reader.TokenStartIndex);
                int length = Encoding.UTF8.GetCharCount(bytes, (int)reader.TokenStartIndex, (int)(reader.BytesConsumed - reader.TokenStartIndex));
                var raw = text.Substring(start, length);
                return new(start, length, kind == JsonTokenType.String ? reader.GetString()! : raw,
                    v => kind == JsonTokenType.String ? JsonSerializer.Serialize(v) : v);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new FormatException(e.Message, e); } // the second one, for half a character
        return null;
    }
}
