using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace OmniKami.Voice;

/// <summary>
/// The file that knows how to write down speech: Parakeet TDT 0.6B v3 by NVIDIA (CC BY 4.0). It is too big to travel
/// inside the program, so it is downloaded once, if the player wants.
/// </summary>
/// <param name="folder">Private folder where it is kept.</param>
public sealed class SpeechModel(HttpClient http, string folder)
{
    private static readonly Uri Address = new("https://huggingface.co/sandrohanea/whisper.net/resolve/3172f1d6a8051229081aeb628e7021e0ee6217a3/parakeet/ggml-parakeet-tdt-0.6b-v3-q4_0.bin");
    private const string Sha256 = "AA7FE2F5FB47D863CA23E8B1D490632D63A2599F515268B6D6BD656158DAD45E";
    private static readonly TimeSpan Stalled = TimeSpan.FromSeconds(30);

    /// <summary>In bytes. The tests use a smaller one.</summary>
    public long Size { get; internal init; } = 355_615_679;
    public int Mb => (int)(Size >> 20);
    internal string Hash { get; init; } = Sha256;

    public string Path { get; } = System.IO.Path.Combine(folder, "parakeet-tdt-0.6b-v3-q4.bin");
    public bool Ready => new FileInfo(Path) is { Exists: true } f && f.Length == Size;

    /// <summary>Goes on where it stopped the last time.</summary>
    /// <param name="progress">From 0 to 1. Called from another thread.</param>
    public async Task Download(Action<double> progress, CancellationToken stop)
    {
        Directory.CreateDirectory(folder);
        var part = Path + ".part";
        try
        {
            await using (var file = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                if (file.Length > Size) file.SetLength(0);
                if (file.Length < Size) await Fetch(file, progress, stop).ConfigureAwait(false);
                file.Flush(flushToDisk: true); // or without battery there may be a whole file of nothing
            }
            string hash;
            await using (var file = File.OpenRead(part)) hash = Convert.ToHexString(await SHA256.HashDataAsync(file, stop).ConfigureAwait(false));
            if (hash != Hash)
            {
                File.Delete(part);
                throw new VoiceException("Lo descargado no es lo que esperaba, así que lo he borrado. Prueba otra vez.");
            }
            File.Move(part, Path, overwrite: true);
        }
        catch (Exception e) when (e is HttpRequestException or HttpIOException or IOException { InnerException: SocketException } || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            throw new VoiceException($"La descarga se ha parado. Mira la conexión y vuelve a pulsar: seguirá donde estaba. Detalle técnico: {e.Message}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new VoiceException($"No puedo guardar la descarga. Mira que queden {Mb} MB libres y vuelve a pulsar. Detalle técnico: {e.Message}");
        }
    }

    private async Task Fetch(FileStream file, Action<double> progress, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, Address);
        if (file.Length > 0) ask.Headers.Range = new RangeHeaderValue(file.Length, null);
        using var reply = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        reply.EnsureSuccessStatusCode();
        // Without a "partial" answer it starts again from the beginning.
        if (reply.StatusCode != HttpStatusCode.PartialContent) file.SetLength(0);
        file.Position = file.Length;
        await using var from = await reply.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var block = new byte[1 << 17];
        while (file.Position < Size)
        {
            quiet.CancelAfter(Stalled);
            var room = block.AsMemory(0, (int)Math.Min(block.Length, Size - file.Position));
            int read = await from.ReadAtLeastAsync(room, room.Length, throwOnEndOfStream: false, quiet.Token).ConfigureAwait(false); // or it comes, and is told, in crumbs
            if (read == 0) throw new HttpIOException(HttpRequestError.ResponseEnded, "The connection ended.");
            await file.WriteAsync(block.AsMemory(0, read), stop).ConfigureAwait(false);
            progress((double)file.Position / Size);
        }
    }
}
