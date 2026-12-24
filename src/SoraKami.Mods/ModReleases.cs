using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SoraKami.Games;

namespace SoraKami.Mods;

/// <param name="Archive">Where it is now.</param>
/// <param name="From">Who made it and what they call this version, for the player.</param>
public sealed record BroughtMod(string Archive, string From);

/// <summary>
/// Brings a recommended mod from the page of its game folder, if its author publishes it on GitHub or Codeberg: they let any program ask
/// what there is and take it. It only does it when the player presses the button, and puts nothing in the game.
/// </summary>
/// <param name="folder">Private. Each mod has its own inside, with only the last that was brought.</param>
public sealed partial class ModReleases(HttpClient http, string folder)
{
    private const long Most = 500_000_000;
    private int _bringing;

    private sealed record Release([property: JsonPropertyName("tag_name")] string? Tag, bool Draft, bool Prerelease, Asset?[]? Assets);
    private sealed record Asset(string? Name, long Size, string? Digest, [property: JsonPropertyName("browser_download_url")] string? Address);

    [GeneratedRegex(@"\Ahttps://(github\.com|codeberg\.org)/([\w-]+/[\w-][\w.-]*)/releases/?\z", RegexOptions.ECMAScript)] private static partial Regex Page();
    [GeneratedRegex(@"\Asha256:([0-9a-fA-F]{64})\z")] private static partial Regex Digest();
    [GeneratedRegex(@"\A[\w-][\w. +()-]*\z", RegexOptions.ECMAScript)] private static partial Regex Plain();

    /// <summary>Its page is one of those.</summary>
    public static bool Has(ModInfo mod) => Page().IsMatch(mod.Url);

    /// <param name="progress">From 0 to 1. Called from another thread.</param>
    /// <exception cref="ModException">It could not be, and why. There is always its page.</exception>
    public async Task<BroughtMod> Bring(ModInfo mod, Action<double> progress, CancellationToken stop = default)
    {
        var page = Page().Match(mod.Url);
        if (!page.Success) throw new ArgumentException("This one is not there.", nameof(mod));
        var (site, project) = (page.Groups[1].Value, page.Groups[2].Value);
        if (Interlocked.Exchange(ref _bringing, 1) == 1) throw new ModException("Estoy descargando otro mod. Espera a que termine y prueba otra vez.");
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, site == "github.com" ? $"https://api.github.com/repos/{project}/releases?per_page=10" : $"https://codeberg.org/api/v1/repos/{project}/releases?limit=10");
            ask.Headers.Add("User-Agent", "SoraKami"); // GitHub does not answer without one
            using var reply = await http.SendAsync(ask, stop).ConfigureAwait(false);
            reply.EnsureSuccessStatusCode();
            var (tag, file) = Newest(await reply.Content.ReadAsStringAsync(stop).ConfigureAwait(false), mod.Name, $"https://{site}/{project}/releases/download/")
                ?? throw new ModException("No sé cuál de sus descargas es. Pulsa «Abrir página» y descárgalo allí.");

            var path = Path.Combine(folder, mod.Id, file.Name!);
            // Codeberg gives no hash. It comes from its author's page all the same, as it would with the browser. But then nobody could
            // tell that what was left half way is of another version, so it starts again.
            var hash = Digest().Match(file.Digest ?? "") is { Success: true } said ? said.Groups[1].Value : null;
            Clear(mod.Id, hash is null ? null : path);
            if (!await Download.To(path, http, new(file.Address!), file.Size, hash, progress, stop).ConfigureAwait(false))
                throw new ModException("Lo descargado no es lo que esperaba, así que lo he borrado. Prueba otra vez.");
            if (!DownloadFinder.Matches(ModArchive.List(path), mod))
            {
                SafeFile.Remove(path);
                throw new ModException("Su autor ha cambiado lo que trae, y ya no sé instalarlo. Pulsa «Abrir página» y mira lo que dice.");
            }
            return new(path, $"{SafePath.Shown(tag, 30)}, de {site}/{project}");
        }
        catch (JsonException) { throw new ModException("No entiendo lo que dice su página. Pulsa «Abrir página» y descárgalo allí."); }
        catch (Exception e) when (Download.Lost(e, stop)) { throw new ModException($"No he podido descargarlo. Mira la conexión y prueba otra vez, o pulsa «Abrir página». Detalle técnico: {e.Message}"); }
        finally { Volatile.Write(ref _bringing, 0); }
    }

    /// <summary>Takes away what was brought, once it is in the game.</summary>
    public void Tidy(ModInfo mod)
    {
        try { Clear(mod.Id, null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next one will
    }

    private void Clear(string id, string? but)
    {
        var own = Path.Combine(folder, id);
        if (Directory.Exists(own)) foreach (var file in Directory.GetFiles(own).Where(f => f != but && f != but + ".part")) SafeFile.Remove(file);
    }

    /// <summary>The first with something to download, and one that is finished before one that is not. They come with the newest first.</summary>
    private static (string Tag, Asset File)? Newest(string json, string name, string from) =>
        (JsonSerializer.Deserialize<Release?[]>(json, JsonSerializerOptions.Web) ?? []).OfType<Release>().Where(r => !r.Draft && r.Tag is not null).OrderBy(r => r.Prerelease)
            .Select(r => (Tag: r.Tag!, Files: Archives(r, from))).FirstOrDefault(r => r.Files is { Length: > 0 }) is ({ } tag, { } files) && One(files, name) is { } file ? (tag, file) : null;

    // What is not at the author's own address, or has a name that no mod has, is as if it were not there.
    private static Asset[] Archives(Release release, string from) =>
        [.. (release.Assets ?? []).OfType<Asset>().Where(a => a is { Name: { } n, Address: { } address, Size: > 0 and <= Most } && Plain().IsMatch(n) && ModArchive.IsArchive(n)
            && address.StartsWith(from, StringComparison.Ordinal) && address[from.Length..].Split('/') is [not ".." and not ".", var last] && last == Uri.EscapeDataString(n))];

    private static Asset? One(Asset[] all, string name) =>
        all is [var only] ? only : all.Where(a => Letters(a.Name!).StartsWith(Letters(name), StringComparison.Ordinal)).ToArray() is [var mine] ? mine : null;

    private static string Letters(string name) => string.Concat(name.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
}
