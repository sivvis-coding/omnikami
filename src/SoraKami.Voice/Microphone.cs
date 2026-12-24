using System.Runtime.InteropServices;
using static SoraKami.Voice.Wave;

namespace SoraKami.Voice;

/// <summary>
/// The microphone that Windows keeps for talking to people. Opened that way, Windows also turns the game down
/// while it listens, which is what the words need to be understood.
/// </summary>
public sealed unsafe partial class Microphone : IMicrophone
{
    public IDisposable Open(Action<float[]> heard, Action<string> broke) => new Recording(heard, broke);

    private sealed class Recording : IDisposable
    {
        private const int Blocks = 6, Samples = Listener.Rate / 20;
        private readonly AutoResetEvent _full = new(false);
        private readonly Header* _headers = (Header*)NativeMemory.AllocZeroed(Blocks, (nuint)sizeof(Header));
        private readonly short* _sound = (short*)NativeMemory.AllocZeroed(Blocks * Samples, sizeof(short));
        private readonly Thread _thread;
        private readonly nint _device;
        private volatile bool _closing;

        public Recording(Action<float[]> heard, Action<string> broke)
        {
            const uint TellByEvent = 0x50000;
            uint error = waveInOpen(out _device, Default, At(Listener.Rate), _full.SafeWaitHandle.DangerousGetHandle(), 0, ForTalking | TellByEvent);
            for (int i = 0; i < Blocks && error == 0; i++)
            {
                _headers[i] = new() { Data = _sound + i * Samples, Length = Samples * sizeof(short) };
                error = waveInPrepareHeader(_device, _headers + i, (uint)sizeof(Header));
                if (error == 0) error = waveInAddBuffer(_device, _headers + i, (uint)sizeof(Header));
            }
            if (error == 0) error = waveInStart(_device);
            _thread = new(() => Listen(heard, broke)) { IsBackground = true, Name = "Microphone", Priority = ThreadPriority.AboveNormal };
            if (error == 0) { _thread.Start(); return; }
            Free();
            throw new VoiceException(error is 2 or 6 ? "No encuentro ningún micrófono. Conecta uno y vuelve a probar."
                : $"Windows no me deja usar el micrófono. Mira en Configuración, Privacidad y seguridad, Micrófono. Detalle técnico: waveIn {error}");
        }

        private void Listen(Action<float[]> heard, Action<string> broke)
        {
            for (int next = 0; !_closing;)
            {
                if ((Volatile.Read(ref _headers[next].Flags) & Done) == 0)
                {
                    if (_full.WaitOne(3000) || _closing) continue;
                    broke("El micrófono ha dejado de responder. Mira que siga conectado.");
                    return;
                }
                var block = new float[_headers[next].Recorded / sizeof(short)];
                for (int i = 0; i < block.Length; i++) block[i] = _headers[next].Data[i] / 32768f;
                heard(block);
                _headers[next].Flags &= ~Done;
                if (waveInAddBuffer(_device, _headers + next, (uint)sizeof(Header)) != 0 && !_closing)
                {
                    broke("El micrófono se ha desconectado. Conéctalo y vuelve a probar.");
                    return;
                }
                next = (next + 1) % Blocks;
            }
        }

        public void Dispose()
        {
            if (_closing) return;
            _closing = true;
            _full.Set();
            if (Thread.CurrentThread != _thread) _thread.Join();
            Free();
        }

        private void Free()
        {
            bool mine = true;
            if (_device != 0)
            {
                waveInReset(_device);
                for (int i = 0; i < Blocks; i++) mine &= waveInUnprepareHeader(_device, _headers + i, (uint)sizeof(Header)) == 0;
                waveInClose(_device);
            }
            _full.Dispose();
            if (!mine) return; // Windows may still be writing there, so it is better to lose that memory than to free it
            NativeMemory.Free(_headers);
            NativeMemory.Free(_sound);
        }
    }

    [LibraryImport("winmm.dll")] private static partial uint waveInOpen(out nint device, uint id, in Format format, nint tell, nint instance, uint flags);
    [LibraryImport("winmm.dll")] private static partial uint waveInPrepareHeader(nint device, Header* header, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInUnprepareHeader(nint device, Header* header, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInAddBuffer(nint device, Header* header, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInStart(nint device);
    [LibraryImport("winmm.dll")] private static partial uint waveInReset(nint device);
    [LibraryImport("winmm.dll")] private static partial uint waveInClose(nint device);
}
