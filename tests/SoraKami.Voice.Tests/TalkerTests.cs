using System.Collections.Concurrent;

namespace SoraKami.Voice.Tests;

public class TalkerTests
{
    private sealed class Mouth : IMouth
    {
        public readonly ConcurrentQueue<string> Read = [];
        public string? Breaks;
        Sound IMouth.Read(string sentence)
        {
            Read.Enqueue(sentence);
            return sentence == Breaks ? throw new VoiceException("No voice.") : new([(short)Read.Count], 1);
        }
        public void Dispose() { }
    }

    private sealed class Heard(Func<int, CancellationToken, Task>? during = null) : ISpeaker
    {
        public readonly List<int> Sounds = [];
        public async Task Play(IAsyncEnumerable<Sound> sounds, Action<double> level, CancellationToken stop)
        {
            await foreach (var s in sounds.WithCancellation(stop))
            {
                Sounds.Add(s.Samples[0]);
                await (during?.Invoke(s.Samples[0], stop) ?? Task.CompletedTask);
            }
        }
    }

    private static readonly TimeSpan Plenty = TimeSpan.FromSeconds(10);
    private static async Task Within(Func<bool> done) { for (int i = 0; i < 1000 && !done(); i++) await Task.Delay(10); Assert.True(done()); }

    [Fact]
    public async Task Makes_the_next_one_ready_while_the_one_before_is_heard()
    {
        var mouth = new Mouth();
        var speaker = new Heard(async (n, _) => { if (n == 1) await Within(() => mouth.Read.Count >= 2); });
        await new Talker(mouth, speaker).Say(new[] { "Uno.", "Dos.", "Tres." }.ToAsyncEnumerable(), _ => { }, default).WaitAsync(Plenty);
        Assert.Equal(["Uno.", "Dos.", "Tres."], mouth.Read);
        Assert.Equal([1, 2, 3], speaker.Sounds);
    }

    [Fact]
    public async Task Goes_quiet_at_once()
    {
        using var stop = new CancellationTokenSource();
        var mouth = new Mouth();
        var speaker = new Heard(async (_, s) => { stop.Cancel(); await Task.Delay(-1, s); });
        var many = Enumerable.Range(0, 50).Select(i => $"{i}.").ToAsyncEnumerable();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new Talker(mouth, speaker).Say(many, _ => { }, stop.Token).WaitAsync(Plenty));
        Assert.True(mouth.Read.Count < 5);
    }

    [Fact]
    public async Task Does_not_begin_if_it_has_to_be_quiet_already()
    {
        var mouth = new Mouth();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new Talker(mouth, new Heard()).Say(new[] { "Uno." }.ToAsyncEnumerable(), _ => { }, new(true)).WaitAsync(Plenty));
        Assert.Empty(mouth.Read);
    }

    [Fact]
    public async Task What_breaks_is_told_and_does_not_keep_it_waiting()
    {
        var many = Enumerable.Range(0, 50).Select(i => $"{i}.").ToAsyncEnumerable();
        var speaker = new Heard((_, _) => throw new VoiceException("No headphones."));
        Assert.Equal("No headphones.", (await Assert.ThrowsAsync<VoiceException>(() => new Talker(new Mouth(), speaker).Say(many, _ => { }, default).WaitAsync(Plenty))).Message);
        Assert.Equal("No voice.", (await Assert.ThrowsAsync<VoiceException>(() => new Talker(new Mouth { Breaks = "3." }, new Heard()).Say(many, _ => { }, default).WaitAsync(Plenty))).Message);
    }

    [Theory]
    [InlineData("Va a 43.5 de media, y pides 60. Baja la resolución.", new[] { "Va a 43.5 de media, y pides 60.", "Baja la resolución." })]
    [InlineData("Sí. Baja un poco la resolución. Y ya está.", new[] { "Sí. Baja un poco la resolución.", "Y ya está." })]
    [InlineData("¿Has probado con «cuarenta»? Va mucho mejor\n\nY gasta menos batería", new[] { "¿Has probado con «cuarenta»?", "Va mucho mejor\n\nY gasta menos batería" })]
    [InlineData("  ", new string[0])]
    public void Finds_the_sentences_while_they_are_being_written(string text, string[] sentences)
    {
        var (growing, found) = (new Sentences(), new List<string>());
        for (int i = 1; i <= text.Length; i++) found.AddRange(growing.Next(text[..i], whole: false));
        found.AddRange(growing.Next(text, whole: true));
        Assert.Equal(sentences, found);
        Assert.Equal(sentences, new Sentences().Next(text, whole: true));
    }

    [Fact]
    public void Begins_again_when_it_is_another_text()
    {
        var sentences = new Sentences();
        Assert.Equal(["Va a tirones porque pides sesenta."], sentences.Next("Va a tirones porque pides sesenta. Ponle", whole: false));
        Assert.Empty(sentences.Next("Pides", whole: false));
        Assert.Equal(["Pides sesenta y la gráfica no llega."], sentences.Next("Pides sesenta y la gráfica no llega. ", whole: false));
        Assert.Empty(sentences.Next("Pides sesenta y la gráfica no llega.", whole: true)); // the same one, though it has lost its end
        Assert.Equal(["Baja la resolución."], sentences.Next("Baja la resolución.", whole: true));
    }

    [Fact]
    public void The_silence_at_the_end_is_left_out()
    {
        short[] talk = [.. Enumerable.Repeat((short)3000, 24000)], quiet = new short[24000];
        Assert.Equal(24000 + 6000, WindowsMouth.Trimmed([.. talk, .. quiet]).Length);
        Assert.Equal(24000, WindowsMouth.Trimmed(talk).Length);
    }

    [Fact]
    public void How_loud_it_is_goes_from_nothing_to_one() => Assert.Equal((0, 1), (Speaker.Loudness(new short[1000]), Speaker.Loudness([.. Enumerable.Repeat((short)15000, 1000)])));
}
