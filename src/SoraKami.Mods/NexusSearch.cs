using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using SoraKami.Games;

namespace SoraKami.Mods;

/// <param name="Game">The number of the game there.</param>
/// <param name="Updated">Null when Nexus does not say.</param>
/// <param name="Page">Where the player reads the rest.</param>
/// <param name="Picture">Null when it has none, or it is not kept by Nexus.</param>
/// <param name="Adult">Nexus says that it is only for adults.</param>
public sealed record NexusMod(int Id, int Game, string Name, string What, string Author, string Version, DateTime? Updated, int Likes, int Downloads, string Page, Uri? Picture, bool Adult = false);
/// <param name="Next">Where to go on from, or null if that is all.</param>
public sealed record NexusResult(IReadOnlyList<NexusMod> Mods, int Total, int? Next);

/// <param name="Kind">Main, an update of it, or something to go with it.</param>
/// <param name="Bytes">Null when Nexus does not say.</param>
/// <param name="Saved">What it is called once it is downloaded, or null if it is not something that can be installed from here.</param>
/// <param name="Page">Where the player downloads it.</param>
/// <param name="Id">Its number there.</param>
public sealed record NexusFile(int Mod, string Name, string Version, string What, NexusKind Kind, long? Bytes, DateTime? Date, string? Saved, string Page, int Id = 0);
public enum NexusKind { Main, Update, Optional }
/// <param name="Text">What the author says of it.</param>
/// <param name="Needs">The names of what has to be in the game too.</param>
public sealed record NexusPage(string Text, IReadOnlyList<string> Needs, IReadOnlyList<NexusFile> Files);

/// <summary>
/// The mods of a game on Nexus Mods. It only reads what Nexus shows to anybody, and only what the player goes to see: they download them
/// there. It says that it is SoraKami, as Nexus asks, and never who the player is.
/// </summary>
/// <param name="http">What <see cref="Connect"/> gives.</param>
public sealed class NexusSearch(HttpClient http, string version, TimeProvider? clock = null)
{
    public const int Page = 20;
    private const string Query = """
        query($f:ModsFilter,$s:[ModsSort!],$skip:Int,$count:Int){mods(filter:$f,sort:$s,offset:$skip,count:$count){
        totalCount nodes{modId gameId name summary author version updatedAt endorsements downloads adultContent status thumbnailLargeUrl}}}
        """;
    private const string PageQuery = """
        query($m:ID!,$g:ID!){mod(modId:$m,gameId:$g){description modRequirements{nexusRequirements{nodes{modName}}}}
        modFiles(modId:$m,gameId:$g){fileId name version category date sizeInBytes description uri}}
        """;

    private sealed record Reply(Body? Data);
    private sealed record Body(Results? Mods, Whole? Mod, JsonElement[]? ModFiles);
    private sealed record Results(int TotalCount, JsonElement[]? Nodes);
    private sealed record Whole(string? Description, Requirements? ModRequirements);
    private sealed record Requirements(Results? NexusRequirements);
    private sealed record Needed(string? ModName);
    private sealed record Stored(int FileId, string? Name, string? Version, string? Category, long? Date, long? SizeInBytes, string? Description, string? Uri);
    private sealed record Entry(int ModId, int GameId, string? Name, string? Summary, string? Author, string? Version, DateTime? UpdatedAt, int? Endorsements, int? Downloads, bool? AdultContent, string? Status, string? ThumbnailLargeUrl);

    // Going back to what has just been seen does not ask again.
    private readonly ConcurrentDictionary<(string, string, bool, int, bool), (DateTimeOffset At, NexusResult Result)> _seen = [];
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    private readonly SemaphoreSlim _few = new(4); // a page of mods must not ask for all its pictures at once

    /// <summary>It does not follow redirections: there is nothing to ask anywhere else.</summary>
    public static HttpClient Connect() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2_000_000 };

    /// <param name="game">What Nexus calls it in its addresses.</param>
    /// <param name="text">Part of the name. Empty for the ones that players like most, or the newest.</param>
    /// <param name="adults">Those that are only for adults too.</param>
    /// <exception cref="ModException">It could not be, and why.</exception>
    public async Task<NexusResult> Find(string game, string text, bool newest = false, int skip = 0, bool adults = false, CancellationToken stop = default)
    {
        var words = string.Join(' ', text.Split([' ', '*', '?', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > 0 && words.Length < 2) throw new ModException("Escribe al menos dos letras.");
        var now = _clock.GetUtcNow();
        var question = (game, words.ToLowerInvariant(), newest, skip, adults);
        if (_seen.TryGetValue(question, out var before) && now - before.At < TimeSpan.FromMinutes(10)) return before.Result;

        var result = Parse(await Ask(Question(game, words, newest, skip, adults), stop), game, skip, adults);
        if (_seen.Count >= 50) _seen.Clear();
        _seen[question] = (now, result);
        return result;
    }

    /// <summary>What the page of a mod says, and what can be downloaded from it.</summary>
    /// <exception cref="ModException">It could not be, and why.</exception>
    public async Task<NexusPage> Read(NexusMod mod, CancellationToken stop = default) =>
        ParsePage(await Ask(JsonSerializer.Serialize(new { query = PageQuery, variables = new { m = $"{mod.Id}", g = $"{mod.Game}" } }), stop), mod);

    /// <summary>The image file, or null if there is none or it cannot be had now. A picture is never worth an error.</summary>
    public async Task<byte[]?> Picture(NexusMod mod)
    {
        if (mod.Picture is null) return null;
        await _few.WaitAsync().ConfigureAwait(false);
        try
        {
            using var request = Signed(HttpMethod.Get, mod.Picture);
            using var answer = await http.SendAsync(request).ConfigureAwait(false);
            return answer.StatusCode == HttpStatusCode.OK && await answer.Content.ReadAsByteArrayAsync().ConfigureAwait(false) is var file && IsPicture(file) ? file : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { return null; }
        finally { _few.Release(); }
    }

    // It says .png or .jpg in the address, and what comes is nearly always WebP.
    private static bool IsPicture(ReadOnlySpan<byte> b) =>
        b.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || b.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) || b.Length > 12 && b.StartsWith("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8);

    private HttpRequestMessage Signed(HttpMethod how, Uri where)
    {
        var request = new HttpRequestMessage(how, where);
        request.Headers.Add("Application-Name", "SoraKami");
        request.Headers.Add("Application-Version", version);
        return request;
    }

    private static string Question(string game, string words, bool newest, int skip, bool adults)
    {
        static object Is(object value, string op = "EQUALS") => new[] { new { value, op } };
        var filter = new Dictionary<string, object> { ["gameDomainName"] = Is(game), ["status"] = Is("published") };
        if (!adults) filter["adultContent"] = Is(false);
        if (words.Length > 0) filter["name"] = Is(words, "WILDCARD");
        var order = new Dictionary<string, object> { [words.Length > 0 ? "relevance" : newest ? "createdAt" : "endorsements"] = new { direction = "DESC" } };
        return JsonSerializer.Serialize(new { query = Query, variables = new { f = filter, s = new[] { order }, skip, count = Page } });
    }

    private async Task<string> Ask(string question, CancellationToken stop)
    {
        using var request = Signed(HttpMethod.Post, new("https://api.nexusmods.com/v2/graphql"));
        request.Content = new StringContent(question, Encoding.UTF8, "application/json");
        try
        {
            using var answer = await http.SendAsync(request, stop);
            return answer.StatusCode switch
            {
                HttpStatusCode.OK => Encoding.UTF8.GetString(await answer.Content.ReadAsByteArrayAsync(stop)),
                HttpStatusCode.TooManyRequests => throw new ModException("Has mirado mucho en poco tiempo, y Nexus pide esperar. Prueba más tarde."),
                var other => throw new ModException($"Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: {(int)other}."),
            };
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            throw new ModException("No he podido llegar a Nexus. Mira la conexión y prueba otra vez.");
        }
    }

    /// <summary>What it says is somebody else's: only text comes out of here, and the address is ours.</summary>
    internal static NexusResult Parse(string json, string game, int skip, bool adults = false)
    {
        if (Data(json)?.Mods is not { Nodes: { } nodes } found) throw Odd();
        if (nodes.Length > Page) nodes = nodes[..Page];
        int next = skip + nodes.Length;
        return new([.. nodes.Select(One<Entry>).OfType<Entry>()
            // It has been asked for already. What does not say what it is, is not shown either.
            .Where(e => e is { ModId: > 0, GameId: > 0, AdultContent: { } adult, Status: "published" } && (adults || !adult))
            .Select(e => new NexusMod(e.ModId, e.GameId, Name(e.Name, 80), Short(e.Summary), Name(e.Author, 40), Name(e.Version, 20).TrimStart('v', 'V'),
                e.UpdatedAt, e.Endorsements ?? 0, e.Downloads ?? 0, $"https://www.nexusmods.com/{game}/mods/{e.ModId}", Theirs(e.ThumbnailLargeUrl), e.AdultContent == true))
            .Where(m => m.Name.Length > 0)], // some have only what is taken out
            found.TotalCount, nodes.Length > 0 && next < found.TotalCount ? next : null);
    }

    internal static NexusPage ParsePage(string json, NexusMod mod)
    {
        if (Data(json) is not { Mod: { } page } data) throw Odd();
        return new(NexusText.Plain(page.Description ?? "", 6000),
            [.. (page.ModRequirements?.NexusRequirements?.Nodes ?? []).Select(One<Needed>).Select(n => Name(n?.ModName, 80)).Where(n => n.Length > 0).Distinct().Take(10)],
            [.. (data.ModFiles ?? []).Select(One<Stored>).OfType<Stored>()
                // The rest are old, or have been taken away.
                .Where(f => f is { FileId: > 0, Category: "MAIN" or "UPDATE" or "OPTIONAL" } && !string.IsNullOrWhiteSpace(f.Name))
                .Select(f => new NexusFile(mod.Id, Name(f.Name, 80), Name(f.Version, 20).TrimStart('v', 'V'), Short(NexusText.Plain(f.Description ?? "", 600)),
                    f.Category switch { "MAIN" => NexusKind.Main, "UPDATE" => NexusKind.Update, _ => NexusKind.Optional }, f.SizeInBytes is > 0 ? f.SizeInBytes : null,
                    f.Date is > 0 and < 253402300800 and var date ? DateTimeOffset.FromUnixTimeSeconds(date).UtcDateTime : null,
                    f.Uri is { } saved && SafePath.IsOrdinary(saved) && saved.IndexOfAny(['/', '\\', ':']) < 0 && ModArchive.IsArchive(saved) ? saved : null, $"{mod.Page}?tab=files&file_id={f.FileId}", f.FileId))
                .OrderBy(f => f.Kind).ThenByDescending(f => f.Date).Take(40)]);
    }

    private static Body? Data(string json)
    {
        try { return JsonSerializer.Deserialize<Reply>(json, JsonSerializerOptions.Web)?.Data; }
        catch (JsonException) { return null; }
    }
    private static ModException Odd() => new("No entiendo lo que ha contestado Nexus. Prueba más tarde.");

    // One that cannot be read does not take the others with it.
    private static T? One<T>(JsonElement e) where T : class
    {
        try { return e.Deserialize<T>(JsonSerializerOptions.Web); }
        catch (JsonException) { return null; }
    }

    /// <summary>Authors can put any address there. Only the machines of Nexus are asked for a picture.</summary>
    private static Uri? Theirs(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri is { Scheme: "https", IsDefaultPort: true, Host: "images.nexusmods.com" or "staticdelivery.nexusmods.com" } ? uri : null;

    private static string Name(string? text, int most) => SafePath.Shown(WebUtility.HtmlDecode(text ?? ""), most).Trim();

    private static string Short(string? text)
    {
        var plain = Name(text, int.MaxValue);
        return plain.Length > 300 ? SafePath.Start(plain, 300).TrimEnd() + "…" : plain;
    }
}
