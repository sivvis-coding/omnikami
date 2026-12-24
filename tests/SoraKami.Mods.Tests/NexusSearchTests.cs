using System.Net;
using System.Text.Json;

namespace SoraKami.Mods.Tests;

public class NexusSearchTests : HttpMessageHandler
{
    private const string Key = "a-key-of-the-player-0123456789";
    private readonly List<(string Url, string Key, string Program, string Body)> _asked = [];
    private Func<HttpResponseMessage> _answer = () => Says(Reply(1, Mod(7)));
    private string? _key = Key;
    private readonly Later _clock = new();

    private sealed class Later : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop)
    {
        string Header(string name) => r.Headers.GetValues(name).Single();
        _asked.Add((r.RequestUri!.AbsoluteUri, Header("apikey"), $"{Header("Application-Name")} {Header("Application-Version")}", await r.Content!.ReadAsStringAsync(stop)));
        stop.ThrowIfCancellationRequested();
        return _answer();
    }

    private NexusSearch Search => field ??= new(new(this, disposeHandler: false), "1.2.3", () => _key, _clock);
    private static HttpResponseMessage Says(string body, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(body) };
    private static string Reply(int total, params string[] mods) => $$$$"""{"data":{"mods":{"totalCount":{{{{total}}}},"nodes":[{{{{string.Join(",", mods)}}}}]}}}""";
    private static string Mod(int id, string more = "") => $$"""{"modId":{{id}},"name":"Mod {{id}}","adultContent":false,"status":"published"{{more}}}""";

    [Fact]
    public async Task Asks_for_what_the_player_wants()
    {
        var found = await Search.Find("game", "  free * camera? ");
        await Search.Find("game", "");
        await Search.Find("game", "", newest: true, skip: 20);
        Assert.All(_asked, a => Assert.Equal(("https://api.nexusmods.com/v2/graphql", Key, "SoraKami 1.2.3"), (a.Url, a.Key, a.Program)));
        var sent = _asked.Select(a => JsonDocument.Parse(a.Body).RootElement.GetProperty("variables")).ToArray();
        Assert.All(sent, v => Assert.Contains("""{"gameDomainName":[{"value":"game","op":"EQUALS"}],"adultContent":[{"value":false,"op":"EQUALS"}],"status":[{"value":"published","op":"EQUALS"}]""", v.GetProperty("f").GetRawText()));
        Assert.EndsWith(""","name":[{"value":"free camera","op":"WILDCARD"}]}""", sent[0].GetProperty("f").GetRawText());
        Assert.Equal(["relevance", "endorsements", "createdAt"], sent.Select(v => v.GetProperty("s")[0].EnumerateObject().Single().Name));
        Assert.Equal([0, 0, 20], sent.Select(v => v.GetProperty("skip").GetInt32()));
        Assert.Equal("Mod 7", found.Mods.Single().Name);
    }

    [Fact]
    public async Task What_the_player_writes_is_never_part_of_the_question()
    {
        await Search.Find("game", "\"}){x} \\ camera");
        var sent = JsonDocument.Parse(_asked.Single().Body).RootElement;
        Assert.Equal("\"}){x} \\ camera", sent.GetProperty("variables").GetProperty("f").GetProperty("name")[0].GetProperty("value").GetString());
        Assert.DoesNotContain("camera", sent.GetProperty("query").GetString());
    }

    [Fact]
    public async Task Without_a_key_it_asks_nothing()
    {
        _key = null;
        Assert.False(Search.Ready);
        Assert.Equal("Para buscar en Nexus falta tu clave.", (await Assert.ThrowsAsync<ModException>(() => Search.Find("game", "camera"))).Message);
        Assert.Empty(_asked);
    }

    [Theory]
    [InlineData("a")]
    [InlineData(" * ")]
    public async Task Too_little_to_look_for_is_not_asked(string text)
    {
        Assert.Equal("Escribe al menos dos letras.", (await Assert.ThrowsAsync<ModException>(() => Search.Find("game", text))).Message);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task What_has_just_been_seen_is_not_asked_again()
    {
        await Search.Find("game", "Camera");
        await Search.Find("game", "camera ");
        Assert.Single(_asked);
        await Search.Find("other", "camera");
        _clock.Now += TimeSpan.FromMinutes(11);
        await Search.Find("game", "camera");
        Assert.Equal(3, _asked.Count);
    }

    [Fact]
    public async Task A_failure_is_not_remembered()
    {
        _answer = () => Says("", HttpStatusCode.BadGateway);
        await Assert.ThrowsAsync<ModException>(() => Search.Find("game", "camera"));
        _answer = () => Says(Reply(1, Mod(7)));
        Assert.Single((await Search.Find("game", "camera")).Mods);
    }

    public static TheoryData<string, Func<HttpResponseMessage>> Failures => new()
    {
        { "Nexus no acepta tu clave. Copia la de tu cuenta otra vez.", () => Says("""{"message":"Please provide a valid API Key"}""", HttpStatusCode.Unauthorized) },
        { "Has buscado mucho en poco tiempo, y Nexus pide esperar. Prueba más tarde.", () => Says("", HttpStatusCode.TooManyRequests) },
        { "Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: 503.", () => Says("", HttpStatusCode.ServiceUnavailable) },
        { "Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: 302.", () => Says("", HttpStatusCode.Redirect) },
        { "No he podido llegar a Nexus. Mira la conexión y prueba otra vez.", () => throw new HttpRequestException("offline") },
        { "No he podido llegar a Nexus. Mira la conexión y prueba otra vez.", () => throw new TaskCanceledException("too slow") },
        { "No entiendo lo que ha contestado Nexus. Prueba más tarde.", () => Says("<html>") },
        { "No entiendo lo que ha contestado Nexus. Prueba más tarde.", () => Says("""{"errors":[{"message":"no"}],"data":null}""") },
        { "No entiendo lo que ha contestado Nexus. Prueba más tarde.", () => Says("null") },
    };

    [Theory, MemberData(nameof(Failures), DisableDiscoveryEnumeration = true)]
    public async Task Says_what_has_gone_wrong_and_never_the_key(string message, Func<HttpResponseMessage> answer)
    {
        _answer = answer;
        var e = await Assert.ThrowsAsync<ModException>(() => Search.Find("game", "camera"));
        Assert.Equal(message, e.Message);
        Assert.DoesNotContain(Key, e.ToString());
    }

    [Fact]
    public async Task Leaving_it_is_not_a_failure()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Search.Find("game", "camera", stop: stop.Token));
    }

    [Fact]
    public async Task Only_what_says_that_it_is_for_everybody_is_shown()
    {
        _answer = () => Says(Reply(9, Mod(1), """{"modId":2,"name":"Adult","adultContent":true,"status":"published"}""", """{"modId":3,"name":"Who knows","status":"published"}""",
            """{"modId":4,"name":"Hidden","adultContent":false,"status":"hidden"}""", """{"modId":5,"name":" ","adultContent":false,"status":"published"}""", """{"modId":-6,"name":"Bad","adultContent":false,"status":"published"}""", "null"));
        var found = await Search.Find("game", "");
        Assert.Equal(1, found.Mods.Single().Id);
        Assert.Equal(7, found.Next); // the ones that are not shown count too, or they would come again
    }

    [Theory]
    [InlineData(0, 3, 2)]
    [InlineData(1, 3, null)]
    [InlineData(0, 2, null)]
    public void Knows_whether_there_are_more(int skip, int total, int? next) => Assert.Equal(next, NexusSearch.Parse(Reply(total, Mod(1), Mod(2)), "game", skip).Next);

    [Fact]
    public void It_does_not_take_more_than_it_asked_for()
    {
        var found = NexusSearch.Parse(Reply(5000, [.. Enumerable.Range(1, 3000).Select(i => Mod(i))]), "game", 0);
        Assert.Equal((20, 20), (found.Mods.Count, found.Next));
    }

    [Theory]
    [InlineData("\"downloads\":99999999999")]
    [InlineData("\"updatedAt\":\"soon\"")]
    [InlineData("\"version\":2")]
    [InlineData("\"author\":\"\\ud83d\"")]
    public void An_odd_one_does_not_take_the_others_with_it(string odd) =>
        Assert.Equal([1, 3], NexusSearch.Parse(Reply(3, Mod(1), Mod(2, "," + odd), Mod(3, ",\"downloads\":null,\"endorsements\":null,\"updatedAt\":null")), "game", 0).Mods.Select(m => m.Id));

    [Fact]
    public async Task An_odd_encoding_does_not_break_it()
    {
        _answer = () => { var a = Says(Reply(1, Mod(7))); a.Content.Headers.Remove("Content-Type"); a.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json; charset=utf8"); return a; };
        Assert.Single((await Search.Find("game", "")).Mods);
    }

    [Fact]
    public async Task The_key_does_not_follow_a_redirection()
    {
        using var door = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        door.Start();
        var here = $"http://127.0.0.1:{((IPEndPoint)door.LocalEndpoint).Port}/";
        var served = Task.Run(async () =>
        {
            using var visitor = await door.AcceptTcpClientAsync();
            var stream = visitor.GetStream();
            await stream.ReadAtLeastAsync(new byte[4096], 1);
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: {here}elsewhere\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
        });
        using var http = NexusSearch.Connect();
        using var ask = new HttpRequestMessage(HttpMethod.Get, here);
        ask.Headers.Add("apikey", Key);
        using var answer = await http.SendAsync(ask).WaitAsync(TimeSpan.FromSeconds(20));
        await served;
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.False(door.Pending());
    }

    [Fact]
    public void An_empty_page_is_the_last() => Assert.Null(NexusSearch.Parse(Reply(100), "game", 40).Next);

    [Fact]
    public void What_they_write_cannot_mislead_and_the_address_is_ours()
    {
        var json = Reply(1, $$"""
            {"modId":7,"name":"Good\u202Efdp\nmod","summary":"Fire &amp; ice.\r\nBetter {{new string('x', 400)}}","author":"Me\u0007","version":"1.0","updatedAt":"2026-03-08T23:49:20Z",
             "endorsements":5,"downloads":90,"adultContent":false,"status":"published","url":"https://evil.example"}
            """);
        var mod = NexusSearch.Parse(json, "game", 0).Mods.Single();
        Assert.Equal(("Good fdp mod", "Me", "1.0", 5, 90, "https://www.nexusmods.com/game/mods/7?tab=files"), (mod.Name, mod.Author, mod.Version, mod.Likes, mod.Downloads, mod.Page));
        Assert.StartsWith("Fire & ice.  Better xxx", mod.What);
        Assert.Equal(301, mod.What.Length);
    }
}
