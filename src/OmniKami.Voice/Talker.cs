using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace OmniKami.Voice;

/// <summary>Something to be heard: one channel, 16 bits.</summary>
/// <param name="Rate">Samples per second.</param>
public sealed record Sound(short[] Samples, int Rate);

public interface IMouth : IDisposable
{
    /// <summary>What a sentence sounds like. One at a time.</summary>
    Sound Read(string sentence);
}

public interface ISpeaker
{
    /// <summary>Plays them one after the other. Ends when the last one has been heard, or at once if it is stopped.</summary>
    /// <param name="level">How loud it is now, from 0 to 1. Called from another thread, several times per second.</param>
    Task Play(IAsyncEnumerable<Sound> sounds, Action<double> level, CancellationToken stop);
}

/// <summary>Reads aloud a text that is still being written: each sentence is made ready while the one before is heard.</summary>
public sealed class Talker(IMouth mouth, ISpeaker speaker)
{
    /// <param name="sentences">See <see cref="Sentences"/>.</param>
    /// <param name="level"><inheritdoc cref="ISpeaker.Play" path="/param[@name='level']"/></param>
    public async Task Say(IAsyncEnumerable<string> sentences, Action<double> level, CancellationToken stop)
    {
        using var over = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var ready = Channel.CreateBounded<Sound>(1);
        var reading = Task.Run(async () =>
        {
            try
            {
                await foreach (var sentence in sentences.WithCancellation(over.Token))
                {
                    over.Token.ThrowIfCancellationRequested(); // not everything that gives sentences looks at it
                    await ready.Writer.WriteAsync(mouth.Read(sentence), over.Token);
                }
                ready.Writer.Complete();
            }
            catch (Exception e) { ready.Writer.Complete(e); }
        }, CancellationToken.None);
        try { await speaker.Play(ready.Reader.ReadAllAsync(stop), level, stop).ConfigureAwait(false); }
        finally
        {
            over.Cancel(); // a speaker that breaks does not take the rest
            await reading.ConfigureAwait(false);
        }
    }
}

/// <summary>Finds the sentences in a text that keeps growing, so that the first one can be said before the last one is written.</summary>
public sealed partial class Sentences
{
    // A voice makes no sense of a couple of words by themselves, so they go with what follows.
    private const int Least = 20;
    private string _said = "";

    /// <param name="text">All of it, from the beginning. If it is another one, that is where it goes on.</param>
    /// <param name="whole">Nothing else is coming, so what is left is a sentence too.</param>
    /// <returns>Those that have been finished since the last time.</returns>
    public IEnumerable<string> Next(string text, bool whole)
    {
        if (!text.StartsWith(_said, StringComparison.Ordinal)) _said = "";
        foreach (Match end in End().Matches(text, _said.Length))
            if (end.Index - _said.Length >= Least) yield return Cut(end.Index + end.Length);
        if (whole && text[_said.Length..].Trim().Length > 0) yield return Cut(text.Length);

        string Cut(int to)
        {
            var sentence = text[_said.Length..to].Trim();
            _said = text[..to].TrimEnd(); // the space after it may not be there the next time
            return sentence;
        }
    }

    // The space after it tells the end of a sentence from the point of a number.
    [GeneratedRegex(@"[.!?…:][»”"")]*\s+|\n+")] private static partial Regex End();
}
