using System.Security.Cryptography;
using System.Text;
using SoraKami.Games;

namespace SoraKami.Windows;

/// <summary>The key of the player's own account at Nexus Mods, kept so that only this user of Windows can read it.</summary>
public sealed class NexusKey(string folder, Func<byte[], byte[]>? seal = null, Func<byte[], byte[]>? open = null)
{
    private readonly string _kept = Path.Combine(folder, "nexus-account.bin");
    private readonly Func<byte[], byte[]> _seal = seal ?? (b => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser));
    private readonly Func<byte[], byte[]> _open = open ?? (b => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser));

    public bool IsHere => File.Exists(_kept);

    /// <summary>What has been copied may be anything: this one looks like a key.</summary>
    public static bool Looks(string text) => text.Length is >= 20 and <= 1000 && text.All(c => c is > ' ' and <= '~') && !text.Contains("://");

    /// <returns>Null when there is none.</returns>
    /// <exception cref="PlayerException">Windows cannot open it.</exception>
    public string? Read()
    {
        try { return IsHere ? Encoding.ASCII.GetString(_open(File.ReadAllBytes(_kept))) : null; }
        catch (CryptographicException) { throw new PlayerException("Windows no me deja usar la clave de Nexus guardada. Quita la cuenta en Ajustes y conéctala otra vez."); }
    }

    /// <exception cref="PlayerException">Windows cannot keep it.</exception>
    public void Keep(string key)
    {
        try { SafeFile.Write(_kept, _seal(Encoding.ASCII.GetBytes(key))); }
        catch (CryptographicException e) { throw new PlayerException($"Windows no me deja guardar la clave. Detalle técnico: {e.Message}"); }
    }

    public void Forget() => SafeFile.Remove(_kept);
}
