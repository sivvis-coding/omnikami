using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace OmniKami.Voice.Tests;

public sealed class SpeechModelTests : IDisposable
{
    private static readonly byte[] Whole = RandomNumberGenerator.GetBytes(700_000);
    private readonly string _folder = Directory.CreateTempSubdirectory("omnikami-voice-").FullName;
    private readonly Server _server = new();
    private readonly List<double> _progress = [];
    private readonly SpeechModel _model;

    public SpeechModelTests() => _model = new(new HttpClient(_server), _folder) { Size = Whole.Length, Hash = Convert.ToHexString(SHA256.HashData(Whole)) };
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Task Download(CancellationToken stop = default) => _model.Download(_progress.Add, stop);

    /// <summary>Has the file, and can misbehave.</summary>
    private sealed class Server : HttpMessageHandler
    {
        public readonly List<long> AskedFrom = [];
        public byte[] Content = Whole;
        public int CutAfter = int.MaxValue;
        public bool CanGoOn = true, Offline, Drops;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            if (Offline) throw new HttpRequestException("No such host is known.");
            int from = (int)(request.Headers.Range?.Ranges.Single().From ?? 0);
            AskedFrom.Add(from);
            if (!CanGoOn) from = 0;
            var rest = Content.AsSpan(from);
            if (Drops) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Dropped()) });
            var reply = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new ByteArrayContent(rest[..Math.Min(rest.Length, CutAfter)].ToArray()) };
            return Task.FromResult(reply);
        }

        /// <summary>The wifi goes in the middle.</summary>
        private sealed class Dropped : MemoryStream
        {
            public override ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken stop = default) => throw new IOException("Unable to read data from the transport connection.", new SocketException(10054));
        }
    }

    [Fact]
    public async Task Is_ready_once_it_is_whole()
    {
        Assert.False(_model.Ready);
        await Download();
        Assert.True(_model.Ready);
        Assert.Equal(Whole, File.ReadAllBytes(_model.Path));
        Assert.Equal(_progress.Order(), _progress);
        Assert.Equal(1, _progress[^1]);
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // the server starts again from the beginning
    public async Task Goes_on_where_it_stopped(bool canGoOn)
    {
        (_server.CutAfter, _server.CanGoOn) = (300_000, canGoOn);
        var e = await Assert.ThrowsAsync<VoiceException>(() => Download());
        Assert.Contains("seguirá donde estaba", e.Message);
        Assert.False(_model.Ready);

        _server.CutAfter = int.MaxValue;
        await Download();
        Assert.Equal([0, 300_000], _server.AskedFrom);
        Assert.Equal(Whole, File.ReadAllBytes(_model.Path));
    }

    [Fact]
    public async Task Something_else_is_thrown_away()
    {
        _server.Content = new byte[Whole.Length];
        var e = await Assert.ThrowsAsync<VoiceException>(() => Download());
        Assert.Contains("lo he borrado", e.Message);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // or without it since half way
    public async Task Without_a_connection_it_says_what_to_do(bool offline)
    {
        (_server.Offline, _server.Drops) = (offline, !offline);
        Assert.Contains("Mira la conexión", (await Assert.ThrowsAsync<VoiceException>(() => Download())).Message);
    }

    [Fact]
    public async Task Leaving_it_for_later_keeps_what_has_arrived()
    {
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _model.Download(_ => stop.Cancel(), stop.Token));
        await Download();
        Assert.True(_server.AskedFrom[1] > 0);
        Assert.True(_model.Ready);
    }
}
