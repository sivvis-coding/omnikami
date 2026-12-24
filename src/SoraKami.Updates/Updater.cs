using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SoraKami.Games;

namespace SoraKami.Updates;

public sealed class UpdateException(string message) : PlayerException(message);

/// <summary>A version that can be downloaded.</summary>
public sealed record Update(Version Version, Uri Address, long Size, string Sha256);

/// <param name="current">The version of this program.</param>
/// <param name="exe">This program, or null if it is not the one that is downloaded: then there is nothing to change.</param>
/// <param name="folder">Where the new one waits until it is whole.</param>
/// <param name="starts">Whether a program opens here. It is asked with <see cref="Question"/>.</param>
public sealed partial class Updater(HttpClient http, string current, string? exe, string folder, Func<string, Task<bool>> starts)
{
    /// <summary>With this, SoraKami answers that it can start, and ends.</summary>
    public const string Question = "--starts";
    /// <summary>With this, the program to replace and the number of its process, a new version takes its place. See <see cref="Replace"/>.</summary>
    public const string Order = "--replace";
    // The repository still has the name that the program had. It is going to change, and whoever has this version has to find the ones that come later.
    private static readonly string[] Repositories = ["omnikami", "sorakami"];
    private const long Most = 500_000_000;

    private sealed record Release([property: JsonPropertyName("tag_name")] string? Tag, bool Draft, Asset[]? Assets);
    private sealed record Asset(string? Name, long Size, string? Digest, [property: JsonPropertyName("browser_download_url")] string? Address);

    // An early version can have something after the numbers.
    private readonly Version _current = Version.Parse(current.Split('-')[0]);

    /// <summary>What the program is called once it is no longer the good one, and while it is not yet.</summary>
    internal static string Old(string exe) => exe + ".old";
    internal static string Next(string exe) => exe + ".new";

    /// <summary>The newest one, or null if it is this. Early versions count too: for now there are no others.</summary>
    /// <exception cref="UpdateException">GitHub cannot be asked now.</exception>
    public async Task<Update?> Look(CancellationToken stop = default)
    {
        if (exe is null) return null;
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/sivvis-coding/omnikami/releases?per_page=10");
            ask.Headers.Add("User-Agent", "SoraKami"); // GitHub does not answer without one
            using var reply = await http.SendAsync(ask, stop).ConfigureAwait(false);
            reply.EnsureSuccessStatusCode();
            return Newest(await reply.Content.ReadAsStringAsync(stop).ConfigureAwait(false), _current);
        }
        catch (Exception e) when (e is JsonException || Download.Lost(e, stop)) { throw new UpdateException("No he podido mirar si hay una versión nueva."); }
    }

    internal static Update? Newest(string json, Version current) =>
        (JsonSerializer.Deserialize<Release?[]>(json, JsonSerializerOptions.Web) ?? []).OfType<Release>().Where(r => !r.Draft).Select(One).OfType<Update>()
            .Where(u => u.Version > current).MaxBy(u => u.Version);

    // Without a hash, or from another place, it is as if there were none.
    private static Update? One(Release release) =>
        Tag().Match(release.Tag ?? "") is { Success: true } tag && release.Assets?.FirstOrDefault(a => a?.Name == "SoraKami.exe") is { Size: > 0 and <= Most, Address: { } address } file
        && Digest().Match(file.Digest ?? "") is { Success: true } hash && Repositories.Any(r => address == $"https://github.com/sivvis-coding/{r}/releases/download/{release.Tag}/{file.Name}")
            ? new(Version.Parse(tag.Groups[1].Value), new(address), file.Size, hash.Groups[1].Value) : null;

    [GeneratedRegex(@"\Av(\d{1,5}\.\d{1,5}\.\d{1,5})\z")] private static partial Regex Tag();
    [GeneratedRegex(@"\Asha256:([0-9a-fA-F]{64})\z")] private static partial Regex Digest();

    /// <summary>Leaves the new one ready beside this one, which goes on as it was. The new one takes its place with <see cref="Replace"/>.</summary>
    /// <param name="progress">From 0 to 1. Called from another thread.</param>
    /// <returns>The new program, which has to be opened with <see cref="Order"/>.</returns>
    /// <exception cref="UpdateException">It could not be, and why.</exception>
    public async Task<string> Prepare(Update update, Action<double> progress, CancellationToken stop = default)
    {
        var program = exe ?? throw new InvalidOperationException("There is nothing to update.");
        var fresh = Path.Combine(folder, $"SoraKami-{update.Version}.exe");
        try
        {
            File.Create(Next(program)).Dispose(); // better to know now than after the download
            if (Directory.Exists(folder))
                foreach (var other in Directory.GetFiles(folder).Where(f => !f.StartsWith(fresh, StringComparison.OrdinalIgnoreCase))) SafeFile.Remove(other);
            if (!await Download.To(fresh, http, update.Address, update.Size, update.Sha256, progress, stop).ConfigureAwait(false))
                throw new UpdateException("Lo descargado no es lo que esperaba, así que lo he borrado. Prueba otra vez.");
            if (!await starts(fresh).ConfigureAwait(false))
                throw new UpdateException($"La versión {update.Version} no arranca en esta consola, así que sigues con la que tenías.");
            SafeFile.Copy(fresh, Next(program));
            return fresh;
        }
        catch (Exception e) when (Download.Lost(e, stop))
        {
            throw new UpdateException($"La descarga se ha parado. Mira la conexión y vuelve a pulsar: seguirá donde estaba. Detalle técnico: {e.Message}");
        }
        catch (UnauthorizedAccessException e)
        {
            throw new UpdateException($"Windows no me deja cambiar el programa. Sal de SoraKami, muévelo a una carpeta tuya, como Documentos, y prueba otra vez. Si arrancaba con Windows, tendrás que volver a ponerlo. Detalle técnico: {e.Message}");
        }
        catch (IOException e)
        {
            throw new UpdateException($"No he podido guardar la versión nueva. Vuelve a pulsar y, si sigue igual, mira que haya sitio en el disco. Detalle técnico: {e.Message}");
        }
    }

    /// <summary>
    /// Run by the new version, once the one before has ended: a program reads parts of its own file while it is open, and
    /// if it were another one it would break in the middle of a game.
    /// </summary>
    /// <param name="program">Afterwards there is one there, whatever happens.</param>
    /// <returns>False if it is still the one before.</returns>
    public static bool Replace(string program)
    {
        try
        {
            if (!File.Exists(Next(program))) return false;
            SafeFile.Copy(program, Old(program)); // not moved: with the battery dead in between, there would be none
            SafeFile.Move(Next(program), program);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Deletes the version before this one, when this one has been open for a while. What cannot be deleted now will be the next time.</summary>
    public void Tidy()
    {
        if (exe is null) return;
        try
        {
            SafeFile.Remove(Old(exe));
            // The version before called it by the name that it had itself.
            foreach (var name in new[] { "SoraKami", "OmniKami" }) SafeFile.Remove(Path.Combine(folder, $"{name}-{_current}.exe"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
