using System.Diagnostics;
using System.Runtime.InteropServices;
using static SoraKami.Voice.Wave;

namespace SoraKami.Voice;

/// <summary>Sounds where Windows puts the people one talks to, so it turns the game down meanwhile.</summary>
public sealed partial class Speaker : ISpeaker
{
    public async Task Play(IAsyncEnumerable<Sound> sounds, Action<double> level, CancellationToken stop)
    {
        Device? device = null;
        try
        {
            await foreach (var sound in sounds.WithCancellation(stop).ConfigureAwait(false))
            {
                device ??= new(sound.Rate);
                device.Start(sound.Samples);
                for (var clock = Stopwatch.StartNew(); !device.Over; await Task.Delay(40, stop).ConfigureAwait(false))
                {
                    int now = (int)(clock.Elapsed.TotalSeconds * sound.Rate);
                    // Headphones that go away may take the end of it with them.
                    if (now > sound.Samples.Length + 2 * sound.Rate) throw new VoiceException("El sonido se ha parado. Mira que sigan conectados los altavoces o los auriculares.");
                    level(Loudness(sound.Samples.AsSpan(Math.Min(now, sound.Samples.Length))[..Math.Min(sound.Rate / 20, Math.Max(0, sound.Samples.Length - now))]));
                }
            }
        }
        finally { device?.Dispose(); level(0); }
    }

    internal static double Loudness(ReadOnlySpan<short> piece)
    {
        double sum = 0;
        foreach (var s in piece) sum += (double)s * s;
        return Math.Clamp(Math.Sqrt(sum / Math.Max(1, piece.Length)) / 6000, 0, 1);
    }

    private sealed unsafe partial class Device : IDisposable
    {
        private readonly nint _device;
        private readonly Header* _header = (Header*)NativeMemory.AllocZeroed((nuint)sizeof(Header));

        public Device(int rate)
        {
            if (waveOutOpen(out _device, Default, At(rate), 0, 0, ForTalking) is var error and not 0)
            {
                NativeMemory.Free(_header);
                throw Failed(error);
            }
        }

        public bool Over => (Volatile.Read(ref _header->Flags) & Done) != 0;

        public void Start(short[] samples)
        {
            uint error = Clear();
            if (error == 0)
            {
                *_header = new() { Data = (short*)NativeMemory.Alloc((nuint)samples.Length + 1, sizeof(short)), Length = (uint)samples.Length * sizeof(short) };
                samples.CopyTo(new Span<short>(_header->Data, samples.Length));
                error = waveOutPrepareHeader(_device, _header, (uint)sizeof(Header));
            }
            if (error == 0) error = waveOutWrite(_device, _header, (uint)sizeof(Header));
            if (error != 0) throw Failed(error);
        }

        /// <returns>Not zero if Windows may still be reading it. Then it is better to lose that memory than to free it.</returns>
        private uint Clear()
        {
            if (_header->Data is null) return 0;
            uint error = waveOutUnprepareHeader(_device, _header, (uint)sizeof(Header));
            if (error != 0) return error;
            NativeMemory.Free(_header->Data);
            _header->Data = null;
            return 0;
        }

        /// <summary>Goes quiet at once.</summary>
        public void Dispose()
        {
            waveOutReset(_device);
            if (Clear() == 0) NativeMemory.Free(_header);
            waveOutClose(_device);
        }

        private static VoiceException Failed(uint error) => new($"No puedo sonar. Mira que haya altavoces o auriculares. Detalle técnico: waveOut {error}");

        [LibraryImport("winmm.dll")] private static partial uint waveOutOpen(out nint device, uint id, in Format format, nint tell, nint instance, uint flags);
        [LibraryImport("winmm.dll")] private static partial uint waveOutPrepareHeader(nint device, Header* header, uint size);
        [LibraryImport("winmm.dll")] private static partial uint waveOutUnprepareHeader(nint device, Header* header, uint size);
        [LibraryImport("winmm.dll")] private static partial uint waveOutWrite(nint device, Header* header, uint size);
        [LibraryImport("winmm.dll")] private static partial uint waveOutReset(nint device);
        [LibraryImport("winmm.dll")] private static partial uint waveOutClose(nint device);
    }
}
