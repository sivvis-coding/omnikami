using System.Net;
using SoraKami.Windows;

namespace SoraKami.Windows.Tests;

public class SteamPicturesTests : HttpMessageHandler
{
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 1, 2, 3];
    private readonly string _root = Directory.CreateTempSubdirectory("sorakami-test").FullName;
    private readonly List<string> _asked = [];
    private string _address = "https://shared.akamai.steamstatic.com/a/b/header.jpg?t=1";
    private byte[] _picture = Jpg;
    private bool _online = true;

    protected override void Dispose(bool disposing)
    {
        Directory.Delete(_root, recursive: true);
        base.Dispose(disposing);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
    {
        _asked.Add(r.RequestUri!.Host);
        if (!_online) throw new HttpRequestException("offline");
        HttpContent content = r.RequestUri.Host == "store.steampowered.com"
            ? new StringContent("{\"10\":{\"success\":true,\"data\":{\"header_image\":\"" + _address + "\"}}}") : new ByteArrayContent(_picture);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    private SteamPictures Pictures => new(new HttpClient(this, disposeHandler: false), Path.Combine(_root, "store"), Path.Combine(_root, "Steam"));

    [Theory]
    [InlineData("10_header.jpg"), InlineData("10/header.jpg"), InlineData("10/0a1b2c/library_header.jpg")]
    public async Task What_Steam_has_already_saved_needs_no_connection(string where)
    {
        var path = Path.Combine(_root, "Steam", "appcache", "librarycache", where);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Jpg);
        Assert.Equal(Jpg, await Pictures.Find(10));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Otherwise_it_is_downloaded_only_once()
    {
        Assert.Equal(Jpg, await Pictures.Find(10));
        _online = false;
        Assert.Equal(Jpg, await Pictures.Find(10));
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task Without_connection_there_is_no_picture_and_no_error()
    {
        _online = false;
        Assert.Null(await Pictures.Find(10));
        _online = true;
        Assert.NotNull(await Pictures.Find(10));
    }

    [Theory]
    [InlineData("https://example.com/header.jpg"), InlineData("http://shared.akamai.steamstatic.com/x.jpg"), InlineData("https://evilsteamstatic.com/x.jpg"), InlineData("file:///c:/x.jpg")]
    public async Task Pictures_only_come_from_Steam(string address)
    {
        _address = address;
        Assert.Null(await Pictures.Find(10));
        Assert.Equal(["store.steampowered.com"], _asked);
    }

    [Fact]
    public async Task A_page_is_not_kept_as_a_picture()
    {
        _picture = "<html>Log in to the hotel"u8.ToArray();
        Assert.Null(await Pictures.Find(10));
        Assert.False(Directory.Exists(Path.Combine(_root, "store")));
    }

    [Fact]
    public async Task A_game_that_Steam_does_not_know_has_none() => Assert.Null(await Pictures.Find(11));
}
