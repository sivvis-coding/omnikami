using System.Text.Json;
using OmniKami.Games;

namespace OmniKami.Windows;

/// <summary>
/// The wide picture that Steam shows for each game. The one Steam has already saved comes first; if there
/// is none, it is downloaded once and kept in <paramref name="store"/>.
/// </summary>
/// <param name="steam">Folder of Steam, or null when it is not installed.</param>
public sealed class SteamPictures(HttpClient http, string store, string? steam)
{
    private const long Limit = 5_000_000; // the real ones weigh about 50 kB
    private readonly SemaphoreSlim _few = new(2); // a long list must not ask for everything at once

    /// <summary>The image file, or null if there is none or it cannot be had now. A picture is never worth an error.</summary>
    public async Task<byte[]?> Find(int appId)
    {
        await _few.WaitAsync().ConfigureAwait(false);
        try
        {
            var kept = Path.Combine(store, $"{appId}.jpg");
            if (Saved(appId).Append(kept).Select(Read).FirstOrDefault(p => p is not null) is { } here) return here;
            if (await Download(appId).ConfigureAwait(false) is not { } picture) return null;
            SafeFile.Write(kept, picture);
            return picture;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or UnauthorizedAccessException) { return null; }
        finally { _few.Release(); }
    }

    // Steam has changed where it keeps them: "10_header.jpg", "10/header.jpg" and "10/<hash>/library_header.jpg".
    private IEnumerable<string> Saved(int appId)
    {
        if (steam is null) return [];
        var cache = Path.Combine(steam, "appcache", "librarycache");
        var own = Path.Combine(cache, $"{appId}");
        return Directory.Exists(own)
            ? new[] { "header.jpg", "library_header.jpg" }.SelectMany(name => Directory.EnumerateFiles(own, name, SearchOption.AllDirectories))
            : [Path.Combine(cache, $"{appId}_header.jpg")];
    }

    private static byte[]? Read(string path) =>
        new FileInfo(path) is { Exists: true, Length: < Limit } && File.ReadAllBytes(path) is var b && IsPicture(b) ? b : null;

    private async Task<byte[]?> Download(int appId)
    {
        // Newer games have a code in the address, so it has to be asked for.
        using var reply = JsonDocument.Parse(await http.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={appId}&filters=basic").ConfigureAwait(false));
        if (reply.RootElement.ValueKind != JsonValueKind.Object || !reply.RootElement.TryGetProperty($"{appId}", out var game)
            || game.ValueKind != JsonValueKind.Object || !game.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("header_image", out var image) || image.ValueKind != JsonValueKind.String) return null;
        if (!Uri.TryCreate(image.GetString(), UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps
            || !address.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase)) return null;
        var picture = await http.GetByteArrayAsync(address).ConfigureAwait(false);
        return IsPicture(picture) ? picture : null;
    }

    // A hotel's network answers everything with its own page. Do not keep that as a picture.
    private static bool IsPicture(byte[] b) => b.Length < Limit && (b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]));
}
