using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace SoraKami.Games;

/// <summary>Brings a big file whose size is known beforehand, and its SHA-256 too if whoever has it says so.</summary>
public static class Download
{
    private static readonly TimeSpan Stalled = TimeSpan.FromSeconds(30);

    /// <summary>Goes on where it stopped the last time. Until it is whole and right it has another name.</summary>
    /// <param name="progress">From 0 to 1. Called from another thread.</param>
    /// <returns>False if what has come is not what was expected. Nothing of it is kept.</returns>
    public static async Task<bool> To(string path, HttpClient http, Uri address, long size, string? sha256, Action<double> progress, CancellationToken stop)
    {
        if (File.Exists(path) && await Is(path, size, sha256, stop).ConfigureAwait(false)) { progress(1); return true; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var part = path + ".part";
        await using (var file = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
        {
            if (file.Length > size) file.SetLength(0);
            if (file.Length < size) await Fetch(file, http, address, size, progress, stop).ConfigureAwait(false);
            file.Flush(flushToDisk: true); // or without battery there may be a whole file of nothing
        }
        if (!await Is(part, size, sha256, stop).ConfigureAwait(false))
        {
            File.Delete(part);
            return false;
        }
        File.Move(part, path, overwrite: true);
        return true;
    }

    private static async Task<bool> Is(string path, long size, string? sha256, CancellationToken stop)
    {
        if (new FileInfo(path).Length != size) return false;
        if (sha256 is null) return true;
        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, stop).ConfigureAwait(false)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The connection failed, and not the disk or the player.</summary>
    public static bool Lost(Exception e, CancellationToken stop) =>
        e is HttpRequestException or HttpIOException or IOException { InnerException: SocketException } || e is OperationCanceledException && !stop.IsCancellationRequested;

    private static async Task Fetch(FileStream file, HttpClient http, Uri address, long size, Action<double> progress, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, address);
        if (file.Length > 0) ask.Headers.Range = new RangeHeaderValue(file.Length, null);
        using var reply = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        reply.EnsureSuccessStatusCode();
        // Without a "partial" answer it starts again from the beginning.
        if (reply.StatusCode != HttpStatusCode.PartialContent) file.SetLength(0);
        file.Position = file.Length;
        await using var from = await reply.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var block = new byte[1 << 17];
        while (file.Position < size)
        {
            quiet.CancelAfter(Stalled);
            var room = block.AsMemory(0, (int)Math.Min(block.Length, size - file.Position));
            int read = await from.ReadAtLeastAsync(room, room.Length, throwOnEndOfStream: false, quiet.Token).ConfigureAwait(false); // or it comes, and is told, in crumbs
            if (read == 0) throw new HttpIOException(HttpRequestError.ResponseEnded, "The connection ended.");
            await file.WriteAsync(block.AsMemory(0, read), stop).ConfigureAwait(false);
            progress((double)file.Position / size);
        }
    }
}
