using System.Security.Cryptography;
using System.Text;
using OmniKami.Games;

namespace OmniKami.Windows;

/// <summary>
/// The key of the player's own account at Nexus Mods, for whoever tries the search out. No screen asks for one: Nexus does not let an app
/// for everybody use them. It is left in a text file, and from then on it is kept so that only this user of Windows can read it.
/// </summary>
public sealed class NexusKey(string folder, Func<byte[], byte[]>? seal = null, Func<byte[], byte[]>? open = null)
{
    public const string File = "nexus-key.txt";
    private readonly string _written = Path.Combine(folder, File), _kept = Path.Combine(folder, "nexus-key.bin");
    private readonly Func<byte[], byte[]> _seal = seal ?? (b => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser));
    private readonly Func<byte[], byte[]> _open = open ?? (b => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser));
    private readonly Lock _lock = new();

    /// <returns>Null when there is none.</returns>
    /// <exception cref="PlayerException">What there is cannot be used.</exception>
    public string? Read()
    {
        lock (_lock)
        {
            try
            {
                // Empty while the player is still going to paste it.
                if (System.IO.File.Exists(_written) && System.IO.File.ReadAllText(_written).Trim() is { Length: > 0 } key)
                {
                    if (key.Length is < 20 or > 1000 || !key.All(c => c is > ' ' and <= '~')) throw new PlayerException($"Lo que hay en {File} no es una clave de Nexus. Cópiala entera, sin nada más.");
                    SafeFile.Write(_kept, _seal(Encoding.ASCII.GetBytes(key)));
                    SafeFile.Remove(_written);
                    return key;
                }
                return System.IO.File.Exists(_kept) ? Encoding.ASCII.GetString(_open(System.IO.File.ReadAllBytes(_kept))) : null;
            }
            catch (CryptographicException) { throw new PlayerException($"Windows no me deja usar la clave de Nexus guardada. Ponla otra vez en {File}."); }
        }
    }
}
