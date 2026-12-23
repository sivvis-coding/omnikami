using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OmniKami.Games;

namespace OmniKami.Performance.Settings;

public sealed class SettingsException(string message) : Exception(message);

/// <summary>
/// Reads and changes a game's own graphics options, and can put them back. It only writes keys that
/// already exist, with values its game folder allows, and never while the game is open: the game
/// would write its own over them when closing.
/// </summary>
/// <param name="path">Real path of the settings file.</param>
/// <param name="store">Private folder where the original is kept.</param>
/// <param name="gameIsOpen">Asked right before writing.</param>
public sealed class GameSettings(SettingsFile file, string path, string store, Func<bool> gameIsOpen)
{
    // Kept from the first change until it is undone. Before = what each option had; After = what we put.
    private sealed record Undo(byte[] Original, string HashAfter, Dictionary<Option, string> Before, Dictionary<Option, string> After);

    private readonly ISettingsFormat _format = ISettingsFormat.For(file.Format);
    private readonly string _undo = Path.Combine(store, "settings-undo.json");

    public bool Exists => File.Exists(path);
    public bool CanRestore => File.Exists(_undo);

    /// <summary>The options that are in the file. Empty if the game has not created it yet.</summary>
    public IReadOnlyDictionary<Option, string> Read()
    {
        if (!Exists) return new Dictionary<Option, string>();
        var text = Load().Text;
        var found = new Dictionary<Option, string>();
        foreach (var (option, map) in file.Options)
            if (Find(text, map.Key) is { } spot) found[option] = spot.Value;
        return found;
    }

    /// <returns>Options that could not be changed because this file does not have them.</returns>
    public IReadOnlyList<Option> Apply(IReadOnlyDictionary<Option, string> changes)
    {
        foreach (var (option, value) in changes)
            if (file.Options.GetValueOrDefault(option)?.Allows(value) != true) throw new SettingsException($"El juego no admite «{value}» en ese ajuste.");
        Ready();

        var (text, encoding, bytes) = Load();
        var undo = ReadUndo() ?? new(bytes, "", [], []);
        var missing = new List<Option>();
        foreach (var (option, value) in changes.Concat(file.WithEveryChange?.Where(w => !changes.ContainsKey(w.Key)) ?? []))
        {
            if (Find(text, file.Options[option].Key) is not { } spot) { missing.Add(option); continue; }
            undo.Before.TryAdd(option, spot.Value);
            undo.After[option] = value;
            text = Replace(text, spot, value);
        }
        var result = Encode(text, encoding);
        Directory.CreateDirectory(store);
        // The way back is saved before the change, never after.
        WriteSafely(_undo, JsonSerializer.SerializeToUtf8Bytes(undo with { HashAfter = Hash(result) }));
        WriteSafely(path, result);
        return missing;
    }

    /// <summary>
    /// Puts everything back. If the player changed other things in the game meanwhile, those stay, and
    /// so does any option they have set themselves since.
    /// </summary>
    public void Restore()
    {
        if (ReadUndo() is not { } undo) return;
        Ready();
        var (text, encoding, bytes) = Load();
        if (Hash(bytes) == undo.HashAfter) WriteSafely(path, undo.Original);
        else
        {
            foreach (var (option, before) in undo.Before)
                if (file.Options.GetValueOrDefault(option) is { } map && Find(text, map.Key) is { } spot && spot.Value == undo.After[option])
                    text = Replace(text, spot, before);
            WriteSafely(path, Encode(text, encoding));
        }
        File.Delete(_undo);
    }

    private void Ready()
    {
        if (!Exists) throw new SettingsException("El juego aún no ha creado sus ajustes. Ábrelo una vez y ciérralo.");
        if (gameIsOpen()) throw new SettingsException("Cierra el juego primero: al salir borraría estos cambios.");
        if (new FileInfo(path).IsReadOnly) throw new SettingsException("El fichero de ajustes está protegido como «solo lectura».");
    }

    private Spot? Find(string text, string key)
    {
        try { return _format.Find(text, key); }
        catch (FormatException) { throw new SettingsException("El fichero de ajustes del juego está dañado. Bórralo y el juego creará uno nuevo."); }
    }

    private static string Replace(string text, Spot spot, string value) =>
        string.Concat(text.AsSpan(0, spot.Start), spot.Write(value), text.AsSpan(spot.Start + spot.Length));

    private Undo? ReadUndo()
    {
        try { return CanRestore ? JsonSerializer.Deserialize<Undo>(File.ReadAllBytes(_undo)) : null; }
        catch (JsonException) { return null; }
    }

    private (string Text, Encoding Encoding, byte[] Bytes) Load()
    {
        var bytes = File.ReadAllBytes(path);
        foreach (var e in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode })
            if (e.Preamble.Length > 0 && bytes.AsSpan().StartsWith(e.Preamble)) return (e.GetString(bytes.AsSpan(e.Preamble.Length)), e, bytes);
        try { return (new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes), new UTF8Encoding(false), bytes); }
        catch (DecoderFallbackException) { return (Encoding.Latin1.GetString(bytes), Encoding.Latin1, bytes); } // any byte survives the round trip
    }

    private static byte[] Encode(string text, Encoding e) => [.. e.Preamble, .. e.GetBytes(text)];
    private static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b));

    private static void WriteSafely(string to, byte[] content)
    {
        var draft = to + ".omnikami";
        File.WriteAllBytes(draft, content);
        File.Move(draft, to, overwrite: true);
    }
}
