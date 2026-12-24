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
        try
        {
            if (!await OmniKami.Games.Download.To(Path, http, Address, Size, Hash, progress, stop).ConfigureAwait(false))
                throw new VoiceException("Lo descargado no es lo que esperaba, así que lo he borrado. Prueba otra vez.");
        }
        catch (Exception e) when (OmniKami.Games.Download.Lost(e, stop))
        {
            throw new VoiceException($"La descarga se ha parado. Mira la conexión y vuelve a pulsar: seguirá donde estaba. Detalle técnico: {e.Message}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new VoiceException($"No puedo guardar la descarga. Mira que queden {Mb} MB libres y vuelve a pulsar. Detalle técnico: {e.Message}");
        }
    }
}
