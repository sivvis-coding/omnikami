using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace SoraKami.Voice;

/// <summary>
/// Understands speech on this machine: Silero notices when somebody talks and NVIDIA's Parakeet writes the words.
/// Both run on the processor, because the graphics belong to the game. Takes about 700 MB until disposed.
/// </summary>
public sealed class Ear : IEar
{
    private readonly WhisperVadFactory _silero;
    private readonly WhisperVadProcessor _voice;
    private readonly Task<(WhisperFactory Factory, WhisperProcessor Words)> _parakeet;
    private readonly SemaphoreSlim _one = new(1);
    private bool _closed;

    /// <summary>Loads the big one on its own: that second passes while the player talks.</summary>
    /// <param name="model">See <see cref="SpeechModel"/>.</param>
    /// <param name="folder">Private folder for what Windows only runs from disk.</param>
    public Ear(string model, string folder)
    {
        try
        {
            if (OperatingSystem.IsWindows()) Unpack(folder);
            _silero = WhisperVadFactory.FromStream(Resource("silero.bin"), new WhisperFactoryOptions { UseGpu = false });
            _voice = _silero.CreateBuilder().WithThreads(1).WithUseGpu(false)
                .WithMinSpeechDuration(TimeSpan.FromMilliseconds(150)).WithMinSilenceDuration(TimeSpan.FromMilliseconds(100)).WithSpeechPadding(TimeSpan.Zero).Build();
        }
        catch (Exception e) when (e is not (IOException or UnauthorizedAccessException)) { throw Explained(e); }
        _parakeet = Task.Run(() =>
        {
            var factory = WhisperFactory.FromPath(model, new WhisperFactoryOptions { ModelFamily = WhisperModelFamily.Parakeet, UseGpu = false });
            return (factory, factory.CreateBuilder().WithThreads(Math.Clamp(Environment.ProcessorCount / 4, 2, 4)).Build());
        });
    }

    public IReadOnlyList<(double From, double To)> Talking(ReadOnlyMemory<float> sound)
    {
        lock (_voice) return _closed ? [] : [.. _voice.DetectSpeech(sound.Span).Select(s => (s.Start.TotalSeconds, s.End.TotalSeconds))];
    }

    public async Task<string> Understand(ReadOnlyMemory<float> sound)
    {
        await _one.WaitAsync().ConfigureAwait(false); // it can only do one thing at a time, and must not be closed meanwhile
        try
        {
            if (_closed) return "";
            var words = (await _parakeet.ConfigureAwait(false)).Words;
            var text = new StringBuilder();
            await foreach (var piece in words.ProcessAsync(sound).ConfigureAwait(false)) text.Append(piece.Text);
            return text.ToString().Trim();
        }
        catch (Exception e) { throw Explained(e); }
        finally { _one.Release(); }
    }

    private static VoiceException Explained(Exception e) => e as VoiceException
        ?? new($"No puedo entender la voz en este equipo. Instala «Microsoft Visual C++ Redistributable» x64 y vuelve a probar. Detalle técnico: {e.GetBaseException().Message}");

    /// <summary>Gives the memory back as soon as it finishes what it is doing.</summary>
    public void Dispose() => _ = Task.Run(async () =>
    {
        await _one.WaitAsync();
        try
        {
            lock (_voice)
            {
                if (_closed) return;
                _closed = true;
                _voice.Dispose();
                _silero.Dispose();
            }
            var (factory, words) = await _parakeet;
            words.Dispose();
            factory.Dispose();
        }
        catch (Exception) { } // it had not been able to open
        finally { _one.Release(); }
    });

    private static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;

    // The libraries travel inside the program. A copy that is not the same one is replaced before it is used.
    private static void Unpack(string folder)
    {
        foreach (var name in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith("runtimes/")))
        {
            using var from = Resource(name);
            var library = new byte[from.Length];
            from.ReadExactly(library);
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(library)) File.WriteAllBytes(path, library);
            // If it cannot be loaded it ends here. By itself, Whisper.net would go on to look next to the program, where a mod could
            // have left another one.
            NativeLibrary.Load(path, Assembly.GetExecutingAssembly(), DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
        }
        // It looks in "runtimes" next to this file, which does not have to be there.
        RuntimeOptions.LibraryPath = RuntimeOptions.ParakeetLibraryPath = Path.Combine(folder, "voice");
        RuntimeOptions.RuntimeLibraryOrder = RuntimeOptions.ParakeetRuntimeLibraryOrder = [RuntimeLibrary.Cpu];
    }
}
