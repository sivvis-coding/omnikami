using System.Net;

namespace SoraKami.Mods.Tests;

public class NexusAccountTests : InFolder
{
    private const string Key = "abcDEF0123456789+/==--xyz";
    private static readonly NexusFile Wanted = new(7, "File", "1", "", NexusKind.Main, 3, null, "File-7-1-0-1750582212.zip", "", 4);
    private readonly Site _site = new();
    private NexusAccount Account => new(new(_site), new(_site), "1.2.3");

    private sealed class Site : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Api = () => Says("""[{"URI":"https://files.nexus-cdn.com/a.zip"}]""");
        public string File = "mod";
        public readonly List<(string Url, string? Key)> Asked = [];
        public static HttpResponseMessage Says(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage asked, CancellationToken stop)
        {
            Asked.Add((asked.RequestUri!.AbsoluteUri, asked.Headers.TryGetValues("apikey", out var key) ? key.Single() : null));
            if (asked.RequestUri.Host != "api.nexusmods.com") return Task.FromResult(Says(File));
            Assert.Equal(("SoraKami", "1.2.3"), (asked.Headers.GetValues("Application-Name").Single(), asked.Headers.GetValues("Application-Version").Single()));
            return Task.FromResult(Api());
        }
    }

    [Fact]
    public async Task The_key_goes_to_Nexus_and_not_to_where_the_file_is()
    {
        var path = await Account.Bring("game", Wanted, Key, _root, _ => { });
        Assert.Equal([("https://api.nexusmods.com/v1/games/game/mods/7/files/4/download_link.json", Key), ("https://files.nexus-cdn.com/a.zip", null)], _site.Asked);
        Assert.Equal((Path.Combine(_root, "File-7-1-0-1750582212.zip"), "mod"), (path, File.ReadAllText(path)));
    }

    [Theory]
    [InlineData("http://files.nexus-cdn.com/a.zip")]
    [InlineData("https://nexus-cdn.com.example.com/a.zip")]
    [InlineData("https://evilnexus-cdn.com/a.zip")]
    [InlineData("file:///c:/a.zip")]
    public async Task Only_the_machines_of_Nexus_are_asked_for_the_file(string address)
    {
        _site.Api = () => Site.Says($$"""[null,{"URI":"{{address}}"}]""");
        Assert.Equal("Nexus no me dice de dónde descargarlo. Prueba más tarde.", (await Assert.ThrowsAsync<ModException>(() => Account.Bring("game", Wanted, Key, _root, _ => { }))).Message);
        Assert.Single(_site.Asked);
    }

    [Fact]
    public async Task What_is_not_what_was_expected_is_not_kept()
    {
        _site.File = "mo";
        await Assert.ThrowsAsync<ModException>(() => Account.Bring("game", Wanted, Key, _root, _ => { }));
        Assert.False(File.Exists(Path.Combine(_root, Wanted.Saved!)));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Nexus ya no acepta tu clave.")]
    [InlineData(HttpStatusCode.Forbidden, "Nexus no me deja descargarlo con tu cuenta.")]
    [InlineData(HttpStatusCode.NotFound, "Ese archivo ya no está en Nexus.")]
    [InlineData(HttpStatusCode.TooManyRequests, "Has descargado mucho en poco tiempo")]
    [InlineData(HttpStatusCode.Redirect, "Nexus no ha podido contestar.")]
    public async Task Says_what_has_gone_wrong_and_never_the_key(HttpStatusCode code, string said)
    {
        _site.Api = () => new(code) { Content = new StringContent(Key) };
        var e = await Assert.ThrowsAsync<ModException>(() => Account.Bring("game", Wanted, Key, _root, _ => { }));
        Assert.StartsWith(said, e.Message);
        Assert.DoesNotContain(Key, e.Message);
    }

    [Theory]
    [InlineData("""{"is_premium":true,"is_supporter":false}""", true)]
    [InlineData("""{"is_premium":false,"is_supporter":true}""", false)]
    [InlineData("{}", false)]
    public async Task Knows_who_can_download(string says, bool can)
    {
        _site.Api = () => Site.Says(says);
        Assert.Equal(can, await Account.IsPremium(Key));
        Assert.Equal(("https://api.nexusmods.com/v1/users/validate.json", Key), _site.Asked.Single());
    }

    [Fact]
    public async Task A_key_that_Nexus_does_not_know_is_said()
    {
        _site.Api = () => new(HttpStatusCode.Unauthorized);
        Assert.Equal("Nexus no reconoce esa clave. Cópiala entera y prueba otra vez.", (await Assert.ThrowsAsync<ModException>(() => Account.IsPremium(Key))).Message);
        _site.Api = () => Site.Says("<html>");
        Assert.Equal("No entiendo lo que ha contestado Nexus. Prueba más tarde.", (await Assert.ThrowsAsync<ModException>(() => Account.IsPremium(Key))).Message);
    }
}
