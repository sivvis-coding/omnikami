using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using SoraKami.Games;

namespace SoraKami.Mods;

/// <summary>
/// Downloads from Nexus Mods without going to its page, which it only lets those who pay for Premium do. It goes with the key of the player's
/// own account, which is sent to nobody else, and only after they have pressed the button of that file.
/// </summary>
/// <param name="nexus">What <see cref="NexusSearch.Connect"/> gives: the key must not follow a redirection.</param>
/// <param name="files">For the file itself, which is somewhere else and needs no key.</param>
public sealed class NexusAccount(HttpClient nexus, HttpClient files, string version)
{
    /// <summary>Where the player finds the key.</summary>
    public const string KeyPage = "https://www.nexusmods.com/users/myaccount?tab=api";
    private const string Api = "https://api.nexusmods.com/v1/";

    // It says who they are too, which is not looked at.
    private sealed record Account([property: JsonPropertyName("is_premium")] bool Premium);
    private sealed record Place([property: JsonPropertyName("URI")] string? Address);

    /// <returns>True if it can download with that key.</returns>
    /// <exception cref="ModException">Nexus does not know that key, or could not be asked.</exception>
    public async Task<bool> IsPremium(string key, CancellationToken stop = default) =>
        (await Ask<Account>("users/validate.json", key, "Nexus no reconoce esa clave. Cópiala entera y prueba otra vez.", stop).ConfigureAwait(false)).Premium;

    /// <summary>It can be brought: Nexus says how big it is, it is not too much, and it is something that is known how to install.</summary>
    public static bool Can(NexusFile file) => file is { Id: > 0, Saved: not null, Bytes: > 0 and <= ModArchive.MaxBytes };

    /// <param name="game">What Nexus calls it in its addresses.</param>
    /// <param name="progress">From 0 to 1. Called from another thread.</param>
    /// <returns>Where it is now.</returns>
    /// <exception cref="ModException">It could not be, and why.</exception>
    public async Task<string> Bring(string game, NexusFile file, string key, string folder, Action<double> progress, CancellationToken stop = default)
    {
        if (!Can(file)) throw new ArgumentException("This one cannot be brought.", nameof(file));
        var places = await Ask<Place?[]>($"games/{Uri.EscapeDataString(game)}/mods/{file.Mod}/files/{file.Id}/download_link.json", key,
            "Nexus ya no acepta tu clave. Quita la cuenta en Ajustes y conéctala otra vez.", stop).ConfigureAwait(false);
        var from = places.Select(p => Theirs(p?.Address)).FirstOrDefault(a => a is not null) ?? throw new ModException("Nexus no me dice de dónde descargarlo. Prueba más tarde.");
        var path = Path.Combine(folder, file.Saved!);
        try
        {
            if (await Download.To(path, files, from, file.Bytes!.Value, null, progress, stop).ConfigureAwait(false)) return path;
        }
        catch (Exception e) when (Download.Lost(e, stop)) { throw new ModException($"No he podido descargarlo. Mira la conexión y prueba otra vez. Detalle técnico: {e.Message}"); }
        throw new ModException("Lo descargado no es lo que esperaba, así que lo he borrado. Prueba otra vez.");
    }

    private async Task<T> Ask<T>(string what, string key, string unknown, CancellationToken stop) where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api + what);
        request.Headers.Add("Application-Name", "SoraKami");
        request.Headers.Add("Application-Version", version);
        request.Headers.Add("apikey", key);
        try
        {
            using var answer = await nexus.SendAsync(request, stop).ConfigureAwait(false);
            if (answer.StatusCode != HttpStatusCode.OK) throw new ModException(answer.StatusCode switch
            {
                HttpStatusCode.Unauthorized => unknown,
                HttpStatusCode.Forbidden => "Nexus no me deja descargarlo con tu cuenta. Si ya no es Premium, desconéctala en Ajustes y lo descargarás en su página.",
                HttpStatusCode.NotFound => "Ese archivo ya no está en Nexus.",
                HttpStatusCode.TooManyRequests => "Has descargado mucho en poco tiempo, y Nexus pide esperar. Prueba más tarde.",
                var other => $"Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: {(int)other}.",
            });
            return JsonSerializer.Deserialize<T>(await answer.Content.ReadAsStringAsync(stop).ConfigureAwait(false), JsonSerializerOptions.Web) ?? throw new JsonException();
        }
        catch (JsonException) { throw new ModException("No entiendo lo que ha contestado Nexus. Prueba más tarde."); }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            throw new ModException("No he podido llegar a Nexus. Mira la conexión y prueba otra vez.");
        }
    }

    private static Uri? Theirs(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri is { Scheme: "https", IsDefaultPort: true }
        && (uri.Host.EndsWith(".nexusmods.com", StringComparison.Ordinal) || uri.Host.EndsWith(".nexus-cdn.com", StringComparison.Ordinal)) ? uri : null;
}
