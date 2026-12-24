using System.Security.Cryptography;
using System.Text;
using SoraKami.Games;

namespace SoraKami.Performance.Settings;

public sealed class SettingsException(string message) : PlayerException(message);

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
    // Mixed = the player has changed things in between, so the original file as a whole is no longer the way back.
    private sealed record Undo(byte[] Original, string HashAfter, Dictionary<Option, string> Before, Dictionary<Option, string> After, bool Mixed = false);

    private readonly ISettingsFormat _format = ISettingsFormat.For(file.Format);
    private readonly string _undo = Path.Combine(store, $"undo-{Hash(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()))[..12]}.json"); // two store versions, two files, two ways back

    /// <summary>For the player to see whose file it is. The first folder says so, and those in the middle say nothing.</summary>
    public string Where => Whose(file.Path.Replace('\\', '/').Split('/', 2)[^1].Split('/'));
    private static string Whose(string[] path) => path switch
    {
        [var shelf, .. { Length: > 2 } theirs] when Shelves.Contains(shelf, StringComparer.OrdinalIgnoreCase) => Whose(theirs),
        [var whose, _, _, .., var name] => $"{whose}/…/{name}",
        _ => string.Join('/', path),
    };
    private static readonly string[] Shelves = ["My Games", "Packages", "Programs"]; // there everybody has a folder, and the next one says whose it is
    public bool Exists => File.Exists(path);
    public bool CanRestore => File.Exists(_undo);

    /// <summary>The options that are in the file. Empty if the game has not created it yet.</summary>
    /// <param name="restored">As they would be after <see cref="Restore"/>.</param>
    public IReadOnlyDictionary<Option, string> Read(bool restored = false)
    {
        if (!Exists) return new Dictionary<Option, string>();
        var text = Load().Text;
        var found = new Dictionary<Option, string>();
        foreach (var (option, map) in file.Options)
            if (Find(text, map.Key) is { } spot) found[option] = spot.Value;
        if (restored && SafeFile.Read<Undo>(_undo) is { } undo)
            foreach (var (option, before) in undo.Before)
                if (found.TryGetValue(option, out var now) && Same(option, now, undo.After[option])) found[option] = before;
        return found;
    }

    /// <returns>Options that could not be changed because the game's folder or this file do not have them. If it is all of them, nothing is written.</returns>
    public IReadOnlyList<Option> Apply(IReadOnlyDictionary<Option, string> changes)
    {
        Ready();
        var (text, encoding, bytes) = Load();
        var earlier = SafeFile.Read<Undo>(_undo);
        var missing = changes.Keys.Where(o => file.Options.GetValueOrDefault(o) is not { } map || Find(text, map.Key) is null).ToArray();
        var there = changes.Where(c => !missing.Contains(c.Key)).ToArray();
        foreach (var (option, value) in there)
            if (!file.Options[option].Allows(value) && earlier?.Before.GetValueOrDefault(option) != value) // what it had can always go back, whether the folder knows that value or not
                throw Cannot(value);
        if (there.Length == 0) return missing;

        var undo = earlier is not null ? earlier with { Before = new(earlier.Before), After = new(earlier.After), Mixed = earlier.Mixed || Hash(bytes) != earlier.HashAfter } : new(bytes, "", [], []);
        foreach (var (option, value) in there.Concat(file.WithEveryChange?.Where(w => !changes.ContainsKey(w.Key)) ?? []))
        {
            if (Find(text, file.Options[option].Key) is not { } spot) continue;
            // If it is not what we left, the player chose it, and that is what they will want back.
            if (!undo.After.TryGetValue(option, out var ours) || !Same(option, spot.Value, ours)) undo.Before[option] = spot.Value;
            undo.After[option] = value;
            text = Replace(text, spot, value);
            if (!Says(text, file.Options[option].Key, value)) throw Cannot(value);
        }
        if (undo.After.All(a => Same(a.Key, undo.Before[a.Key], a.Value) || file.WithEveryChange?.GetValueOrDefault(a.Key) == a.Value)) // nothing is left of what had changed, only what came along
        {
            Restore();
            return missing;
        }
        var result = Encode(text, encoding);
        // The way back is saved before the change, never after. If it cannot be made, the one there was is still good.
        SafeFile.Write(_undo, undo with { HashAfter = Hash(result) });
        try { SafeFile.Write(path, result); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (earlier is null) File.Delete(_undo); else SafeFile.Write(_undo, earlier);
            throw;
        }
        return missing;
    }

    /// <summary>
    /// Puts everything back. If the player changed other things in the game meanwhile, those stay, and
    /// so does any option they have set themselves since.
    /// </summary>
    public void Restore()
    {
        if (SafeFile.Read<Undo>(_undo) is not { } undo) return;
        Ready();
        var (text, encoding, bytes) = Load();
        if (!undo.Mixed && Hash(bytes) == undo.HashAfter) SafeFile.Write(path, undo.Original);
        else
        {
            foreach (var (option, before) in undo.Before)
                if (file.Options.GetValueOrDefault(option) is { } map && Find(text, map.Key) is { } spot && Same(option, spot.Value, undo.After[option]))
                    text = Replace(text, spot, before) is var put && Says(put, map.Key, before) ? put : text; // better ours than one that cannot be read
            SafeFile.Write(path, Encode(text, encoding));
        }
        File.Delete(_undo);
    }

    private bool Same(Option option, string a, string b) => a == b || file.Options.GetValueOrDefault(option)?.Same(a, b) == true;

    private void Ready()
    {
        if (!Exists) throw new SettingsException("El juego aún no ha creado sus ajustes. Ábrelo una vez y ciérralo.");
        if (gameIsOpen()) throw new SettingsException("Cierra el juego primero: al salir borraría estos cambios.");
        if (new FileInfo(path).IsReadOnly) throw new SettingsException("El fichero de ajustes está protegido como «solo lectura». Quítale esa marca en sus propiedades.");
    }

    private static SettingsException Cannot(string value) => new($"No sé poner «{value}» en este juego. Cámbialo en su propio menú.");

    // This version of the game may write numbers where the folder has words, and then it could not read its own file.
    private bool Says(string text, string key, string value)
    {
        try { return _format.Find(text, key)?.Value == value; }
        catch (FormatException) { return false; }
    }

    private Spot? Find(string text, string key)
    {
        try { return _format.Find(text, key); }
        catch (FormatException) { throw new SettingsException("El fichero de ajustes del juego está dañado. Bórralo y el juego creará uno nuevo."); }
    }

    private static string Replace(string text, Spot spot, string value) =>
        string.Concat(text.AsSpan(0, spot.Start), spot.Write(value), text.AsSpan(spot.Start + spot.Length));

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
}
