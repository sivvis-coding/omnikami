using System.Net;
using System.Text.Json;

namespace SoraKami.Mods.Tests;

public class NexusSearchTests : HttpMessageHandler
{
    private readonly List<(string Url, string Program, string Body)> _asked = [];
    private Func<HttpResponseMessage> _answer = () => Says(Reply(1, Mod(7)));
    private readonly Later _clock = new();

    private sealed class Later : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop)
    {
        string Header(string name) => r.Headers.GetValues(name).Single();
        _asked.Add((r.RequestUri!.AbsoluteUri, $"{Header("Application-Name")} {Header("Application-Version")}", r.Content is null ? "" : await r.Content.ReadAsStringAsync(stop)));
        // Nobody can be told from the rest by what is asked.
        Assert.Equal(["Application-Name", "Application-Version"], r.Headers.Select(h => h.Key));
        stop.ThrowIfCancellationRequested();
        return _answer();
    }

    private NexusSearch Search => field ??= new(new(this, disposeHandler: false), "1.2.3", _clock);
    private static HttpResponseMessage Says(string body, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(body) };
    private static string Reply(int total, params string[] mods) => $$$$"""{"data":{"mods":{"totalCount":{{{{total}}}},"nodes":[{{{{string.Join(",", mods)}}}}]}}}""";
    private static string Mod(int id, string more = "") => $$"""{"modId":{{id}},"gameId":5,"name":"Mod {{id}}","adultContent":false,"status":"published"{{more}}}""";

    [Fact]
    public async Task Asks_for_what_the_player_wants()
    {
        var found = await Search.Find("game", "  free * camera? ");
        await Search.Find("game", "");
        await Search.Find("game", "", newest: true, skip: 20);
        Assert.All(_asked, a => Assert.Equal(("https://api.nexusmods.com/v2/graphql", "SoraKami 1.2.3"), (a.Url, a.Program)));
        var sent = _asked.Select(a => JsonDocument.Parse(a.Body).RootElement.GetProperty("variables")).ToArray();
        Assert.All(sent, v => Assert.Contains("""{"gameDomainName":[{"value":"game","op":"EQUALS"}],"status":[{"value":"published","op":"EQUALS"}],"adultContent":[{"value":false,"op":"EQUALS"}]""", v.GetProperty("f").GetRawText()));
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
        { "Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: 401.", () => Says("", HttpStatusCode.Unauthorized) },
        { "Has mirado mucho en poco tiempo, y Nexus pide esperar. Prueba más tarde.", () => Says("", HttpStatusCode.TooManyRequests) },
        { "Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: 503.", () => Says("", HttpStatusCode.ServiceUnavailable) },
        { "Nexus no ha podido contestar. Prueba más tarde. Detalle técnico: 302.", () => Says("", HttpStatusCode.Redirect) },
        { "No he podido llegar a Nexus. Mira la conexión y prueba otra vez.", () => throw new HttpRequestException("offline") },
        { "No he podido llegar a Nexus. Mira la conexión y prueba otra vez.", () => throw new TaskCanceledException("too slow") },
        { "No entiendo lo que ha contestado Nexus. Prueba más tarde.", () => Says("<html>") },
        { "No entiendo lo que ha contestado Nexus. Prueba más tarde.", () => Says("""{"errors":[{"message":"no"}],"data":null}""") },
        { "No entiendo lo que ha contestado Nexus. Prueba más tarde.", () => Says("null") },
    };

    [Theory, MemberData(nameof(Failures), DisableDiscoveryEnumeration = true)]
    public async Task Says_what_has_gone_wrong(string message, Func<HttpResponseMessage> answer)
    {
        _answer = answer;
        var e = await Assert.ThrowsAsync<ModException>(() => Search.Find("game", "camera"));
        Assert.Equal(message, e.Message);
        var one = NexusSearch.Parse(Reply(1, Mod(7)), "game", 0).Mods[0];
        Assert.Equal(message, (await Assert.ThrowsAsync<ModException>(() => Search.Read(one))).Message);
    }

    [Fact]
    public async Task Leaving_it_is_not_a_failure()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Search.Find("game", "camera", stop: stop.Token));
    }

    [Fact]
    public async Task Those_for_adults_come_with_the_others_only_if_they_are_asked_for()
    {
        _answer = () => Says(Reply(3, Mod(1), """{"modId":2,"gameId":5,"name":"Adult","adultContent":true,"status":"published"}""", """{"modId":3,"gameId":5,"name":"Who knows","status":"published"}"""));
        Assert.Equal([(1, false)], (await Search.Find("game", "")).Mods.Select(m => (m.Id, m.Adult)));
        Assert.Equal([(1, false), (2, true)], (await Search.Find("game", "", adults: true)).Mods.Select(m => (m.Id, m.Adult))); // and one is not taken for the other
        Assert.Contains("adultContent\":[", _asked[0].Body);
        Assert.DoesNotContain("adultContent\":[", _asked[1].Body);
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task Only_what_says_that_it_is_for_everybody_is_shown()
    {
        _answer = () => Says(Reply(10, Mod(1), """{"modId":2,"gameId":5,"name":"Adult","adultContent":true,"status":"published"}""", """{"modId":3,"gameId":5,"name":"Who knows","status":"published"}""",
            """{"modId":4,"gameId":5,"name":"Hidden","adultContent":false,"status":"hidden"}""", """{"modId":5,"gameId":5,"name":" ","adultContent":false,"status":"published"}""", """{"modId":-6,"gameId":5,"name":"Bad","adultContent":false,"status":"published"}""", """{"modId":7,"gameId":5,"name":"&#32;\u202e","adultContent":false,"status":"published"}""", """{"modId":8,"name":"No game","adultContent":false,"status":"published"}""", "null"));
        var found = await Search.Find("game", "");
        Assert.Equal(1, found.Mods.Single().Id);
        Assert.Equal(9, found.Next); // the ones that are not shown count too, or they would come again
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
    public async Task It_does_not_go_where_it_is_sent()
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
            {"modId":7,"gameId":5,"name":"Good\u202Efdp\nmod","summary":"Fire &amp; ice.\r\nBetter {{new string('x', 400)}}","author":"Me\u0007","version":"1.0","updatedAt":"2026-03-08T23:49:20Z",
             "endorsements":5,"downloads":90,"adultContent":false,"status":"published","url":"https://evil.example"}
            """);
        var mod = NexusSearch.Parse(json, "game", 0).Mods.Single();
        Assert.Equal(("Good fdp mod", "Me", "1.0", 5, 90, "https://www.nexusmods.com/game/mods/7"), (mod.Name, mod.Author, mod.Version, mod.Likes, mod.Downloads, mod.Page));
        Assert.StartsWith("Fire & ice.  Better xxx", mod.What);
        Assert.Equal(301, mod.What.Length);
    }

    private static readonly NexusMod One = NexusSearch.Parse(Reply(1, Mod(7)), "game", 0).Mods[0];
    private static string Page(string about = "", string files = "", string needs = "") =>
        $$$$"""{"data":{"mod":{"description":{{{{JsonSerializer.Serialize(about)}}}},"modRequirements":{"nexusRequirements":{"nodes":[{{{{needs}}}}]}}},"modFiles":[{{{{files}}}}]}}""";
    private static string File(int id, string category, string more = "") => $$"""{"fileId":{{id}},"name":"File {{id}}","version":"v1.{{id}}","category":"{{category}}","date":{{1750582212 + id}},"sizeInBytes":"22027108","uri":"File-7-1-{{id}}-1750582212.zip"{{more}}}""";

    [Fact]
    public async Task Reads_the_page_of_one()
    {
        _answer = () => Says(Page("Hello", File(1, "OPTIONAL") + "," + File(2, "ARCHIVED") + "," + File(3, "MAIN") + "," + File(4, "MAIN") + "," + File(5, "OLD_VERSION") + "," + File(6, "UPDATE") + "," + File(7, "REMOVED"), """{"modName":"Other"},{"modName":"Other"},{"modName":null},7"""));
        var page = await Search.Read(One);
        var sent = JsonDocument.Parse(_asked.Single().Body).RootElement.GetProperty("variables");
        Assert.Equal(("7", "5"), (sent.GetProperty("m").GetString(), sent.GetProperty("g").GetString()));
        Assert.Equal(("Hello", "Other"), (page.Text, page.Needs.Single()));
        Assert.Equal(["File 4", "File 3", "File 6", "File 1"], page.Files.Select(f => f.Name));
        Assert.Equal(new NexusFile(7, "File 4", "1.4", "", NexusKind.Main, 22027108, new(2025, 6, 22, 8, 50, 16, DateTimeKind.Utc), "File-7-1-4-1750582212.zip", "https://www.nexusmods.com/game/mods/7?tab=files&file_id=4", 4), page.Files[0]);
    }

    [Theory]
    [InlineData("\"uri\":\"..\\\\evil.zip\"")]
    [InlineData("\"uri\":\"a/b.zip\"")]
    [InlineData("\"uri\":\"setup.exe\"")]
    [InlineData("\"uri\":null")]
    public void What_cannot_be_installed_is_told_apart(string odd) => Assert.Null(NexusSearch.ParsePage(Page(files: File(1, "MAIN", "," + odd)), One).Files.Single().Saved);

    [Fact]
    public void An_odd_file_does_not_take_the_others_with_it() =>
        Assert.Equal(["File 2"], NexusSearch.ParsePage(Page(files: File(1, "MAIN", ",\"date\":\"soon\"") + ",null," + File(0, "MAIN") + "," + File(2, "MAIN", ",\"date\":99999999999999,\"sizeInBytes\":null")), One).Files.Select(f => f.Name));

    [Fact]
    public void One_that_is_not_there_any_more_is_said() =>
        Assert.StartsWith("No entiendo", Assert.Throws<ModException>(() => NexusSearch.ParsePage("""{"data":{"mod":null,"modFiles":null}}""", One)).Message);

    [Theory]
    [InlineData("[b][size=6]Gives [i]a new look[/i].[/size][/b]\n<br />\n<br />\n<br />\n<br />More", "Gives a new look.\n\nMore")]
    [InlineData("Put it in &#92;Paks&#92;~mods &amp; [b]play[/B]", @"Put it in \Paks\~mods & play")]
    [InlineData("[list]\n[*]One\n[*]Two\n[*]\n[/list]", "• One\n\n• Two")]
    [InlineData("[NSFW] and [1.2] stay, a < b and 2 > 1 too", "[NSFW] and [1.2] stay, a < b and 2 > 1 too")]
    [InlineData("See [url=https://evil.example/x]this[/url][img]https://evil.example/a.png[/img][youtube]abc[/youtube].", "See this.")]
    [InlineData("Good\u202Efdp <script src=//evil.example>x</script>", "Good fdp x")]
    [InlineData("", "")]
    public void What_the_author_writes_comes_out_as_plain_text(string written, string read) => Assert.Equal(read, NexusText.Plain(written, 6000));

    [Fact]
    public void No_text_takes_for_ever()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var part in new[] { "[img]", "[url=", "<a", "\n<br", "[*]", "[quote=a" }) Assert.True(NexusText.Plain(string.Concat(Enumerable.Repeat(part, 400_000)), 6000).Length <= 6001);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"{clock.Elapsed}");
    }

    [Theory]
    [InlineData("https://images.nexusmods.com/a.png", true)]
    [InlineData("https://staticdelivery.nexusmods.com/a.png", true)]
    [InlineData("http://images.nexusmods.com/a.png", false)]
    [InlineData("https://images.nexusmods.com:8443/a.png", false)]
    [InlineData("https://evil.example/a.png", false)]
    [InlineData("https://images.nexusmods.com.evil.example/a.png", false)]
    [InlineData("https://images.nexusmods.com@evil.example/a.png", false)]
    [InlineData("file:///c:/a.png", false)]
    public void Only_Nexus_is_asked_for_pictures(string address, bool good) =>
        Assert.Equal(good, NexusSearch.Parse(Reply(1, Mod(7, $",\"thumbnailLargeUrl\":\"{address}\"")), "game", 0).Mods[0].Picture is not null);

    [Fact]
    public async Task A_picture_is_one_or_nothing()
    {
        var mod = One with { Picture = new("https://images.nexusmods.com/a.png") };
        HttpResponseMessage Brings(params byte[] file) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(file) };
        byte[] webp = [.. "RIFF1234WEBPVP8 "u8];
        _answer = () => Brings(webp);
        Assert.Equal(webp, await Search.Picture(mod));
        Assert.Equal("SoraKami 1.2.3", _asked.Single().Program);
        foreach (var answer in new Func<HttpResponseMessage>[] { () => Says("<html>"), () => Brings(), () => Says("", HttpStatusCode.NotFound), () => throw new HttpRequestException("offline"), () => throw new TaskCanceledException("slow") })
        {
            _answer = answer;
            Assert.Null(await Search.Picture(mod));
        }
        int before = _asked.Count;
        Assert.Null(await Search.Picture(One));
        Assert.Equal(before, _asked.Count);
    }

    [Fact]
    public void Knows_its_download_when_it_is_all_here()
    {
        var folder = Directory.CreateTempSubdirectory("sorakami-arrived");
        try
        {
            var file = new NexusFile(7, "File", "1", "", NexusKind.Main, 10, null, "File-7-1-0-1750582212.zip", "");
            void Put(string name, int size) => System.IO.File.WriteAllBytes(Path.Combine(folder.FullName, name), new byte[size]);
            string? Here() => Path.GetFileName(DownloadFinder.Arrived(folder.FullName, file));
            Put("Other-8-1-0-1750582212.zip", 10);
            Put("File-7-1-0-1750582212.zip.crdownload", 10);
            Put("File-7-0-9-1750500000.zip", 9); // an older one
            Put("File-7-1-0-1750582212.zip", 0); // its place, kept by the browser
            Assert.Null(Here());
            Put("File-7-1-0-1750582212 (1).zip", 10);
            Assert.Equal("File-7-1-0-1750582212 (1).zip", Here());
            System.IO.File.Delete(Path.Combine(folder.FullName, "File-7-1-0-1750582212 (1).zip"));
            Put("File-7-1-0-1750582212.zip", 11); // what Nexus says of its size is not always right
            Assert.Equal("File-7-1-0-1750582212.zip", Here());
            file = file with { Saved = null };
            Assert.Null(Here());
        }
        finally { folder.Delete(recursive: true); }
    }
}
