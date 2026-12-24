using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using SoraKami.Games;

namespace SoraKami.Mods;

/// <param name="Updated">Null when Nexus does not say.</param>
/// <param name="Page">Where the player downloads it.</param>
public sealed record NexusMod(int Id, string Name, string What, string Author, string Version, DateTime? Updated, int Likes, int Downloads, string Page);
/// <param name="Next">Where to go on from, or null if that is all.</param>
public sealed record NexusResult(IReadOnlyList<NexusMod> Mods, int Total, int? Next);

/// <summary>
/// Looks for mods on Nexus Mods. It only reads: the player downloads them there. Without the key of the player it asks nothing, even though
/// Nexus would answer.
/// </summary>
/// <param name="http">What <see cref="Connect"/> gives.</param>
/// <param name="key">Asked for each time, and kept nowhere here. Null when there is none.</param>
public sealed class NexusSearch(HttpClient http, string version, Func<string?> key, TimeProvider? clock = null)
{
    public const int Page = 20;
    private const string Query = """
        query($f:ModsFilter,$s:[ModsSort!],$skip:Int,$count:Int){mods(filter:$f,sort:$s,offset:$skip,count:$count){
        totalCount nodes{modId name summary author version updatedAt endorsements downloads adultContent status}}}
        """;

    private sealed record Reply(Body? Data);
    private sealed record Body(Results? Mods);
    private sealed record Results(int TotalCount, JsonElement[]? Nodes);
    private sealed record Entry(int ModId, string? Name, string? Summary, string? Author, string? Version, DateTime? UpdatedAt, int? Endorsements, int? Downloads, bool? AdultContent, string? Status);

    // Going back to what has just been seen does not ask again.
    private readonly ConcurrentDictionary<(string, string, bool, int), (DateTimeOffset At, NexusResult Result)> _seen = [];
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>It does not follow redirections, or it would take the key to wherever they say.</summary>
    public static HttpClient Connect() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2_000_000 };

    /// <exception cref="PlayerException">There is one that cannot be used.</exception>
    public bool Ready => key() is not null;

    /// <param name="game">What Nexus calls it in its addresses.</param>
    /// <param name="text">Part of the name. Empty for the ones that players like most, or the newest.</param>
    /// <exception cref="ModException">It could not be, and why.</exception>
    public async Task<NexusResult> Find(string game, string text, bool newest = false, int skip = 0, CancellationToken stop = default)
    {
        var words = string.Join(' ', text.Split([' ', '*', '?', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > 0 && words.Length < 2) throw new ModException("Escribe al menos dos letras.");
        if (key() is not { } mine) throw new ModException("Para buscar en Nexus falta tu clave.");
        var now = _clock.GetUtcNow();
        var question = (game, words.ToLowerInvariant(), newest, skip);
        if (_seen.TryGetValue(question, out var before) && now - before.At < TimeSpan.FromMinutes(10)) return before.Result;

        var result = Parse(await Ask(Question(game, words, newest, skip), mine, stop), game, skip);
        if (_seen.Count >= 50) _seen.Clear();
        _seen[question] = (now, result);
        return result;
    }

    private static string Question(string game, string words, bool newest, int skip)
    {
        static object Is(object value, string op = "EQUALS") => new[] { new { value, op } };
        var filter = new Dictionary<string, object> { ["gameDomainName"] = Is(game), ["adultContent"] = Is(false), ["status"] = Is("published") };
        if (words.Length > 0) filter["name"] = Is(words, "WILDCARD");
        var order = new Dictionary<string, object> { [words.Length > 0 ? "relevance" : newest ? "createdAt" : "endorsements"] = new { direction = "DESC" } };
        return JsonSerializer.Serialize(new { query = Query, variables = new { f = filter, s = new[] { order }, skip, count = Page } });
    }

    private async Task<string> Ask(string question, string mine, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.nexusmods.com/v2/graphql") { Content = new StringContent(question, Encoding.UTF8, "application/json") };
        request.Headers.Add("Application-Name", "SoraKami");
        request.Headers.Add("Application-Version", version);
        request.Headers.Add("apikey", mine);
        try
        {
            using var answer = await http.SendAsync(request, stop);
            return answer.StatusCode switch
            {
                HttpStatusCode.OK => Encoding.UTF8.GetString(await answer.Content.ReadAsByteArrayAsync(stop)),
                HttpStatusCode.Unauthorized => throw new ModException("Nexus no acepta tu clave. Copia la de tu cuenta otra vez."),
                HttpStatusCode.TooManyRequests => throw new ModException("Has buscado mucho en poco tiempo, y Nexus pide esperar. Prueba más tarde."),
                var other => throw new ModException($"Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: {(int)other}."),
            };
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            throw new ModException("No he podido llegar a Nexus. Mira la conexión y prueba otra vez.");
        }
    }

    /// <summary>What it says is somebody else's: only text comes out of here, and the address is ours.</summary>
    internal static NexusResult Parse(string json, string game, int skip)
    {
        Results? found;
        try { found = JsonSerializer.Deserialize<Reply>(json, JsonSerializerOptions.Web)?.Data?.Mods; }
        catch (JsonException) { found = null; }
        if (found is not { Nodes: { } nodes }) throw new ModException("No entiendo lo que ha contestado Nexus. Prueba más tarde.");
        if (nodes.Length > Page) nodes = nodes[..Page];
        int next = skip + nodes.Length;
        return new([.. nodes.Select(One).OfType<Entry>()
            // It has been asked for already. What does not say what it is, is not shown either.
            .Where(e => e is { ModId: > 0, AdultContent: false, Status: "published" } && !string.IsNullOrWhiteSpace(e.Name))
            .Select(e => new NexusMod(e.ModId, SafePath.Shown(e.Name!, 80).Trim(), Short(e.Summary), SafePath.Shown(e.Author ?? "", 40).Trim(), SafePath.Shown(e.Version ?? "", 20).Trim(),
                e.UpdatedAt, e.Endorsements ?? 0, e.Downloads ?? 0, $"https://www.nexusmods.com/{game}/mods/{e.ModId}?tab=files"))],
            found.TotalCount, nodes.Length > 0 && next < found.TotalCount ? next : null);
    }

    // One that cannot be read does not take the others with it.
    private static Entry? One(JsonElement e)
    {
        try { return e.Deserialize<Entry>(JsonSerializerOptions.Web); }
        catch (JsonException) { return null; }
    }

    private static string Short(string? text)
    {
        var plain = SafePath.Shown(WebUtility.HtmlDecode(text ?? ""), int.MaxValue).Trim();
        return plain.Length > 300 ? SafePath.Start(plain, 300).TrimEnd() + "…" : plain;
    }
}
