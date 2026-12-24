using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using SoraKami.Games;

namespace SoraKami.Mods.Tests;

public class ModReleasesTests : InFolder
{
    private static readonly ModInfo Fix = Mod("https://github.com/someone/fix/releases");
    private static ModInfo Mod(string url) => new("sharp", "Sharp Fix", "Se ve mejor.", url, ["sharp.dll"]);
    private readonly Site _site = new();
    private string Folder => Path.Combine(_root, "brought");
    private string[] Left => Directory.GetFiles(Folder, "*", SearchOption.AllDirectories);
    private ModReleases Releases => new(new(_site), Folder);

    private static byte[] Zip(string file = "sharp.dll")
    {
        using var all = new MemoryStream();
        using (var zip = new ZipArchive(all, ZipArchiveMode.Create)) using (var w = new StreamWriter(zip.CreateEntry(file).Open())) w.Write("mod");
        return all.ToArray();
    }

    private sealed class Site : HttpMessageHandler
    {
        public string Releases = "[]";
        public byte[] File = Zip();
        public readonly List<string> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage asked, CancellationToken stop)
        {
            Asked.Add(asked.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = asked.RequestUri.AbsolutePath.Contains("/download/") ? new ByteArrayContent(File) : new StringContent(Releases) });
        }

        public string Asset(string name, string tag = "v2", string? address = null, long? size = null, string? digest = "", string site = "github.com") =>
            $$"""{"name":"{{name}}","size":{{size ?? File.Length}},"digest":{{(digest is null ? "null" : $"\"{(digest == "" ? $"sha256:{Convert.ToHexString(SHA256.HashData(File))}" : digest)}\"")}},"browser_download_url":"{{address ?? $"https://{site}/someone/fix/releases/download/{tag}/{name}"}}"}""";
    }

    private static string Release(string tag, params string[] assets) => $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false,"assets":[{{string.Join(',', assets)}}]}""";

    [Theory]
    [InlineData("https://github.com/a/b/releases", true)]
    [InlineData("https://codeberg.org/a/b.c/releases/", true)]
    [InlineData("https://www.nexusmods.com/game/mods/1", false)]
    [InlineData("https://github.com/a/../releases", false)]
    [InlineData("https://github.com.example.com/a/b/releases", false)]
    [InlineData("https://github.com/a/b", false)]
    public void Only_from_where_a_program_may(string url, bool expected) => Assert.Equal(expected, ModReleases.Has(Mod(url)));

    [Theory]
    [InlineData("github.com", "https://api.github.com/repos/someone/fix/releases?per_page=10")]
    [InlineData("codeberg.org", "https://codeberg.org/api/v1/repos/someone/fix/releases?limit=10")]
    public async Task Brings_the_newest_from_its_author(string site, string asks)
    {
        _site.Releases = $"[{Release("v2", _site.Asset("fix-2.zip", digest: site == "github.com" ? "" : null, site: site))},{Release("v1", _site.Asset("fix-1.zip", "v1", site: site))}]";
        var brought = await Releases.Bring(Mod($"https://{site}/someone/fix/releases"), _ => { });
        Assert.Equal((Path.Combine(Folder, "sharp", "fix-2.zip"), $"v2, de {site}/someone/fix"), (brought.Archive, brought.From));
        Assert.Equal(_site.File, File.ReadAllBytes(brought.Archive));
        Assert.Equal([asks, $"https://{site}/someone/fix/releases/download/v2/fix-2.zip"], _site.Asked);
        Releases.Tidy(Fix);
        Assert.Empty(Left);
    }

    [Fact]
    public async Task One_that_is_not_finished_or_has_nothing_to_download_gives_way()
    {
        _site.Releases = $"[{Release("nightly")},{Release("v3-rc", _site.Asset("fix-3.zip", "v3-rc")).Replace("\"prerelease\":false", "\"prerelease\":true")},null,{Release("v2", _site.Asset("fix-2.zip"))}]";
        Assert.EndsWith("fix-2.zip", (await Releases.Bring(Fix, _ => { })).Archive);
    }

    [Fact]
    public async Task Among_several_it_takes_the_one_with_its_name()
    {
        _site.Releases = $"[{Release("v2", _site.Asset("other.zip"), _site.Asset("SharpFix_2.zip"), _site.Asset("notes.txt"))}]";
        Assert.EndsWith("SharpFix_2.zip", (await Releases.Bring(Fix, _ => { })).Archive);
    }

    [Fact]
    public async Task What_cannot_be_trusted_is_not_there()
    {
        const string From = "https://github.com/someone/fix/releases/download/";
        string[] bad =
        [
            _site.Asset("fix.zip", address: "https://example.com/fix.zip"), _site.Asset("fix.zip", address: "https://github.com/other/fix/releases/download/v2/fix.zip"),
            _site.Asset("fix.zip", address: From + "../fix.zip"), _site.Asset("fix.zip", address: From + "v2/other.zip"), _site.Asset("../fix.zip"), _site.Asset("C:fix.zip"),
            _site.Asset("fix.exe"), _site.Asset("fix.zip", size: 0), _site.Asset("fix.zip", size: 900_000_000), _site.Asset("a.zip") + "," + _site.Asset("b.zip"), "null", "{}",
        ];
        foreach (var asset in bad)
        {
            _site.Releases = $"[{Release("v2", asset)}]";
            Assert.Contains("Abrir página", (await Assert.ThrowsAsync<ModException>(() => Releases.Bring(Fix, _ => { }))).Message);
        }
        Assert.DoesNotContain(_site.Asked, a => a.Contains("/download/"));
        _site.Releases = "<html>";
        await Assert.ThrowsAsync<ModException>(() => Releases.Bring(Fix, _ => { }));
    }

    [Theory]
    [InlineData(true)] // not what they said
    [InlineData(false)] // the author has changed what it brings
    public async Task What_is_not_the_mod_is_not_kept(bool changed)
    {
        if (!changed) _site.File = Zip("other.dll");
        _site.Releases = $"[{Release("v2", _site.Asset("fix-2.zip", digest: changed ? "sha256:" + new string('0', 64) : ""))}]";
        await Assert.ThrowsAsync<ModException>(() => Releases.Bring(Fix, _ => { }));
        Assert.Empty(Left);
    }

    [Fact]
    public async Task One_does_not_take_away_another()
    {
        _site.Releases = $"[{Release("v2", _site.Asset("fix-2.zip"))}]";
        var first = await Releases.Bring(Fix, _ => { });
        var second = await Releases.Bring(Fix with { Id = "other" }, _ => { });
        Releases.Tidy(Fix with { Id = "other" });
        Assert.Equal([first.Archive], Left);
        Assert.NotEqual(first.Archive, second.Archive);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // what there was could be of another version
    public async Task Goes_on_where_it_stopped_only_if_it_can_tell_that_it_is_the_same(bool hash)
    {
        _site.Releases = $"[{Release("v2", _site.Asset("fix-2.zip", digest: hash ? "" : null))}]";
        var part = Path.Combine(Folder, "sharp", "fix-2.zip.part");
        Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        File.WriteAllBytes(part, hash ? _site.File : new byte[_site.File.Length]);
        var brought = await Releases.Bring(Fix, _ => { });
        Assert.Equal(_site.File, File.ReadAllBytes(brought.Archive));
        Assert.Equal(hash ? 1 : 2, _site.Asked.Count);
    }

    [Fact]
    public async Task One_at_a_time()
    {
        _site.Releases = $"[{Release("v2", _site.Asset("fix-2.zip"))}]";
        var releases = Releases;
        ModException? second = null;
        await releases.Bring(Fix, _ => second ??= Assert.ThrowsAsync<ModException>(() => releases.Bring(Fix with { Id = "other" }, _ => { })).Result);
        Assert.StartsWith("Estoy descargando otro mod.", second!.Message);
        await releases.Bring(Fix, _ => { }); // and then it can again
    }

    [Fact]
    public async Task It_does_not_bring_an_old_one_without_saying_so()
    {
        _site.Releases = $"[{Release("v3", _site.Asset("sharp-fix-3.zip", "v3"), _site.Asset("sharp-fix-3-debug.zip", "v3"))},{Release("v2", _site.Asset("fix-2.zip"))}]";
        Assert.StartsWith("No sé cuál", (await Assert.ThrowsAsync<ModException>(() => Releases.Bring(Fix, _ => { }))).Message);
    }
}
