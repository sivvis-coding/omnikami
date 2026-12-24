using System.Threading.Channels;

namespace SoraKami.Voice;

// Sound is mono, 16,000 samples per second, from -1 to 1.

public interface IMicrophone
{
    /// <summary>Open until disposed. Both are called from another thread; <paramref name="broke"/> once at most, with words for the player.</summary>
    IDisposable Open(Action<float[]> heard, Action<string> broke);
}

public interface IEar : IDisposable
{
    /// <summary>When somebody is talking, in seconds from the start of the sound.</summary>
    IReadOnlyList<(double From, double To)> Talking(ReadOnlyMemory<float> sound);
    Task<string> Understand(ReadOnlyMemory<float> sound);
}

/// <param name="Level">How loud it is now, from 0 to 1.</param>
/// <param name="Text">What has been understood so far.</param>
/// <param name="Open">False once the microphone is closed, while the last words are being understood.</param>
public sealed record Heard(double Level, string Text, bool Open = true);

/// <summary>Opens the microphone, notices when the player has finished and gives back the words. The sound is never kept.</summary>
/// <param name="silence">How long to wait after the last word. Whoever has been talking for a while gets up to a second more, to think.</param>
public sealed class Listener(IMicrophone microphone, IEar ear, TimeSpan silence)
{
    public const int Rate = 16000;
    // In seconds. Margin: sounds at both ends of a word that are too soft to be noticed.
    private const double Patience = 6, Longest = 90, Look = .1, Window = 3, Pause = .3, Margin = .25, Piece = 6;

    /// <param name="progress">Called from another thread, several times per second.</param>
    /// <param name="enough">The player says that this is all.</param>
    /// <param name="stop">Forget it: ends with an <see cref="OperationCanceledException"/>.</param>
    /// <returns>Empty if nobody has talked.</returns>
    public async Task<string> Listen(Action<Heard> progress, CancellationToken enough, CancellationToken stop)
    {
        var blocks = Channel.CreateUnbounded<float[]>();
        var sound = new float[(int)(Longest * Rate)];
        int length = 0;
        double looked = 0, first = -1, last = -1; // when it looked, and when the voice began and ended
        double from = 0, asked = 0, until = 0; // the piece that is being understood, and how far it is
        string settled = "", text = "";
        Task<string>? work = null;

        ReadOnlyMemory<float> Between(double a, double b) => sound.AsMemory((int)(Math.Max(0, a) * Rate)..Math.Min(length, (int)(b * Rate)));
        void FindVoice()
        {
            double start = Math.Max(0, looked - Window);
            foreach (var (a, b) in ear.Talking(Between(start, looked))) { if (first < 0) from = (first = start + a) - Margin; last = start + b; }
        }
        void Ask() => (asked, work) = (last, ear.Understand(Between(from, last + Margin)));
        async Task Answer() => (text, until, work) = (await work!, asked, null);

        // The player may have gone while this was on its way.
        stop.ThrowIfCancellationRequested();
        if (enough.IsCancellationRequested) return "";
        try
        {
            using (enough.Register(() => blocks.Writer.TryComplete()))
            using (microphone.Open(b => blocks.Writer.TryWrite(b), why => blocks.Writer.TryComplete(new VoiceException(why))))
                await foreach (var block in blocks.Reader.ReadAllAsync(stop))
                {
                    stop.ThrowIfCancellationRequested(); // it only looks at it when it has nothing to give
                    int fits = Math.Min(block.Length, sound.Length - length);
                    block.AsSpan(0, fits).CopyTo(sound.AsSpan(length));
                    length += fits;
                    double now = (double)length / Rate;
                    if (now - looked >= Look)
                    {
                        looked = now;
                        FindVoice();
                        if (work?.IsCompleted == true)
                        {
                            await Answer();
                            // Going over everything again after each pause gives better sentences, but takes longer and longer.
                            if (until - from > Piece) (settled, text, from) = (Joined(settled, text), "", until + Margin);
                        }
                        // Pauses are the moment to do it: if it was the end, the words are ready when the silence is.
                        if (work is null && last > until && now - last >= Pause) Ask();
                    }
                    progress(new(Loudness(block), Joined(settled, text)));
                    if (first < 0 ? now >= Patience : now - last >= silence.TotalSeconds + Math.Min(1, (last - first) / 10) || length == sound.Length) break;
                }
        }
        catch (VoiceException) when (first >= 0) { } // the microphone has gone, but what has been said is here
        progress(new(0, Joined(settled, text), Open: false));

        looked = (double)length / Rate;
        FindVoice();
        if (first < 0)
            return sound.AsSpan(0, length).IndexOfAnyExcept(0f) >= 0 || length < Rate ? ""
                : throw new VoiceException("El micrófono está en silencio. Mira que no esté apagado y que Windows deje usarlo: Configuración, Privacidad y seguridad, Micrófono.");
        if (work is not null) await Answer().WaitAsync(stop);
        if (last > until) { Ask(); await Answer().WaitAsync(stop); }
        return Joined(settled, text);
    }

    // Each piece comes as if it were the last one, with its full stop. If the sentence goes on, that stop is not there.
    private static string Joined(string before, string after) => before.Length == 0 || after.Length == 0 ? before + after
        : $"{(char.IsLower(after[0]) ? before.TrimEnd('.', '…') : before)} {after}";

    private static double Loudness(float[] block)
    {
        double sum = 0;
        foreach (var s in block) sum += s * s;
        return Math.Clamp((10 * Math.Log10(sum / Math.Max(1, block.Length) + 1e-9) + 55) / 40, 0, 1);
    }
}

/// <summary>With words for the player.</summary>
public sealed class VoiceException(string message) : Games.PlayerException(message);
