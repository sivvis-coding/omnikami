namespace OmniKami.Voice.Tests;

public class ListenerTests
{
    /// <summary>Plays what it is given at once. In "2.5 talk 1 quiet", the voice is a constant sound.</summary>
    private sealed class Tape(params (double Seconds, float Sound)[] parts) : IMicrophone
    {
        public double Played;
        public bool Opened, Closed;
        public Action<double>? At;
        public string? Breaks;

        public IDisposable Open(Action<float[]> heard, Action<string> broke)
        {
            Opened = true;
            _ = Task.Run(() =>
            {
                foreach (var (seconds, sound) in parts)
                    for (double s = 0; s < seconds - 1e-6 && !Closed; s += .05)
                    {
                        heard([.. Enumerable.Repeat(sound, Listener.Rate / 20)]);
                        At?.Invoke(Played += .05);
                    }
                if (Breaks is not null) broke(Breaks);
            });
            return new End(this);
        }

        private sealed class End(Tape tape) : IDisposable { public void Dispose() => tape.Closed = true; }
    }

    /// <summary>Answers how long each stretch of voice was, so a test can tell what it was given.</summary>
    private sealed class Ear : IEar
    {
        public readonly List<string> Answers = [];
        public Func<string, Task<string>> Think = Task.FromResult;
        public Action Looking = () => { };

        public IReadOnlyList<(double From, double To)> Talking(ReadOnlyMemory<float> sound)
        {
            Looking();
            var found = new List<(double, double)>();
            int start = -1;
            for (int i = 0; i <= sound.Length; i++)
            {
                bool voice = i < sound.Length && sound.Span[i] > .1f;
                if (voice && start < 0) start = i;
                if (!voice && start >= 0) { found.Add((start / 16000.0, i / 16000.0)); start = -1; }
            }
            return found;
        }

        public Task<string> Understand(ReadOnlyMemory<float> sound)
        {
            var answer = string.Join("+", Talking(sound).Select(t => FormattableString.Invariant($"{t.To - t.From:0.0}")));
            lock (Answers) Answers.Add(answer);
            return Think(answer);
        }

        public void Dispose() { }
    }

    private const float Talk = .5f, Quiet = .001f;
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(1.4);
    private readonly Ear _ear = new();
    private readonly List<Heard> _seen = [];

    private Task<string> Listen(Tape tape, CancellationToken enough = default, CancellationToken stop = default) =>
        new Listener(tape, _ear, Silence).Listen(h => { lock (_seen) _seen.Add(h); }, enough, stop).WaitAsync(TimeSpan.FromSeconds(20));

    [Fact]
    public async Task Ends_when_the_player_stops_talking_and_not_when_they_stop_to_think()
    {
        var tape = new Tape((1, Quiet), (2, Talk), (1.2, Quiet), (1, Talk), (30, Quiet));
        Assert.Equal("2.0+1.0", await Listen(tape));
        Assert.True(tape.Closed);
    }

    [Fact]
    public async Task Shows_what_it_has_understood_in_each_pause_and_asks_nothing_twice()
    {
        await Listen(new Tape((2, Talk), (1, Quiet), (1, Talk), (30, Quiet)));
        Assert.Contains(_seen, h => h.Text == "2.0");
        Assert.Equal(["2.0", "2.0+1.0"], _ear.Answers); // the last pause was the end: nothing left to wait for
        Assert.Contains(_seen, h => h.Level > .5);
        Assert.Equal(0, _seen[^1].Level);
    }

    [Fact]
    public async Task Waits_for_a_slow_answer_and_understands_what_came_after()
    {
        var first = new TaskCompletionSource<string>();
        _ear.Think = answer => answer == "1.0" ? first.Task : Task.FromResult(answer);
        var listening = Listen(new Tape((1, Talk), (1, Quiet), (1, Talk), (30, Quiet)));
        await Task.Delay(100);
        first.SetResult("late");
        Assert.Equal("1.0+1.0", await listening);
    }

    [Fact]
    public async Task Pressing_again_sends_what_has_been_said_so_far()
    {
        using var enough = new CancellationTokenSource();
        var tape = new Tape((1, Quiet), (30, Talk)) { At = t => { if (t >= 3) enough.Cancel(); } };
        var said = await Listen(tape, enough.Token);
        Assert.InRange(double.Parse(said, System.Globalization.CultureInfo.InvariantCulture), 1.9, 29);
    }

    [Fact]
    public async Task Gives_up_when_nobody_talks()
    {
        var tape = new Tape((60, Quiet));
        Assert.Equal("", await Listen(tape));
        Assert.Empty(_ear.Answers);
    }

    [Fact]
    public async Task A_dead_microphone_is_not_a_quiet_player()
    {
        var e = await Assert.ThrowsAsync<VoiceException>(() => Listen(new Tape((60, 0f))));
        Assert.Contains("Privacidad", e.Message);
    }

    [Fact]
    public async Task Long_speeches_are_understood_in_pieces()
    {
        var said = await Listen(new Tape((7, Talk), (1, Quiet), (3, Talk), (30, Quiet)));
        Assert.Equal("7.0 3.0", said);
    }

    [Theory]
    [InlineData("Quiero pagar.", "a una cuenta.", "Quiero pagar a una cuenta.")]
    [InlineData("Quiero pagar.", "Y no me deja.", "Quiero pagar. Y no me deja.")]
    [InlineData("¿Me oyes?", "claro.", "¿Me oyes? claro.")]
    public async Task A_sentence_cut_in_two_becomes_one_again(string first, string second, string whole)
    {
        _ear.Think = answer => Task.FromResult(answer.StartsWith('7') ? first : second);
        Assert.Equal(whole, await Listen(new Tape((7, Talk), (1, Quiet), (3, Talk), (30, Quiet))));
    }

    [Theory]
    [InlineData(1, "1.0")] // an order
    [InlineData(5, "5.0+2.0")] // a story, with a stop to think
    public async Task Waits_longer_for_whoever_has_been_talking_for_a_while(double talk, string said) =>
        Assert.Equal(said, await Listen(new Tape((talk, Talk), (1.8, Quiet), (2, Talk), (30, Quiet))));

    [Fact]
    public async Task Never_listens_for_ever()
    {
        var tape = new Tape((600, Talk));
        await Listen(tape);
        Assert.True(tape.Closed);
        Assert.All(_ear.Answers, a => Assert.InRange(double.Parse(a, System.Globalization.CultureInfo.InvariantCulture), 0, 90));
    }

    [Fact]
    public async Task Leaving_closes_the_microphone_and_understands_nothing()
    {
        using var stop = new CancellationTokenSource();
        var tape = new Tape((30, Talk)) { At = t => { if (t >= 1) { stop.Cancel(); Thread.Sleep(5); } } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Listen(tape, stop: stop.Token));
        Assert.True(tape.Closed);
        Assert.Empty(_ear.Answers);
    }

    [Fact]
    public async Task Whoever_has_gone_already_is_not_listened_to()
    {
        var tape = new Tape((1, Talk));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Listen(tape, stop: new(true)));
        Assert.Equal("", await Listen(tape, enough: new(true)));
        Assert.False(tape.Opened);
    }

    [Fact]
    public async Task Throwing_it_away_does_not_wait_for_a_machine_that_cannot_keep_up()
    {
        using var stop = new CancellationTokenSource();
        int looks = 0;
        _ear.Looking = () => { if (++looks == 3) stop.Cancel(); Thread.Sleep(20); };
        var tape = new Tape((60, Talk)); // all of it at once
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Listen(tape, stop: stop.Token));
        Assert.True(tape.Closed);
        Assert.Equal(3, looks);
    }

    [Fact]
    public async Task Says_why_the_microphone_stopped() =>
        Assert.Equal("Se ha desconectado.", (await Assert.ThrowsAsync<VoiceException>(() => Listen(new Tape((1, Quiet)) { Breaks = "Se ha desconectado." }))).Message);

    [Fact]
    public async Task What_was_said_before_the_microphone_stopped_is_not_lost() =>
        Assert.Equal("1.0", await Listen(new Tape((1, Talk)) { Breaks = "Se ha desconectado." }));
}
