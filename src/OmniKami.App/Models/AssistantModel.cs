using System.Threading.Channels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Assistant;
using OmniKami.Games;
using OmniKami.Voice;

namespace OmniKami.App.Models;

/// <summary>What the player has decided about the assistant. It is off until they say so.</summary>
/// <param name="Voice">Null for the first one of Windows, <see cref="AssistantModel.Mute"/> for none.</param>
public sealed record AssistantChoice(bool On = false, string? Voice = null);

/// <summary>A button and what it does now.</summary>
public sealed class Choice(string text, Func<Task> press)
{
    public string Text { get; } = text;
    public IAsyncRelayCommand Press { get; } = new AsyncRelayCommand(press, AsyncRelayCommandOptions.AllowConcurrentExecutions);
}

/// <summary>
/// The tab where the player asks something out loud and hears the answer. It is always one screen with a title, a text and one to
/// three buttons; what goes on decides which. The main one is always there, so that the gamepad does not lose its place.
/// </summary>
public sealed partial class AssistantModel : ObservableObject
{
    public const string Mute = "no";

    private readonly GameHub _hub;
    private readonly Func<string, string, TimeSpan, Task<string?>> _hear;
    private readonly Func<GameModel?> _game;
    private readonly Action<string> _say;
    private readonly Action<Action> _onScreen;
    private readonly string _path;
    private readonly Conversation _conversation;
    private AssistantChoice _choice;
    private CancellationTokenSource _all = new(), _aloud = new();
    private Task _talking = Task.CompletedTask;
    private IMouth? _mouth;
    private string _asked = "", _answer = "";

    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Text { get; private set; } = "";
    [ObservableProperty] public partial Choice Main { get; private set; } = null!;
    [ObservableProperty] public partial Choice? Left { get; private set; }
    [ObservableProperty] public partial Choice? Right { get; private set; }
    /// <summary>The answer is on its way.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Awake))] public partial bool Thinking { get; private set; }
    /// <summary>The answer is being heard.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Awake))] public partial bool Talking { get; private set; }
    public bool Awake => Thinking || Talking;
    /// <summary>How loud its voice is, from 0 to 1.</summary>
    [ObservableProperty] public partial double Level { get; private set; }

    /// <param name="hear">Listens to the player: what to ask, a hint, and how long a silence ends it.</param>
    /// <param name="game">The one that is open.</param>
    /// <param name="say">Something to tell the player that does not take the place of the answer.</param>
    /// <param name="onScreen">Runs something on the thread of the screen.</param>
    public AssistantModel(GameHub hub, Func<string, string, TimeSpan, Task<string?>> hear, Func<GameModel?> game, Action<string> say, Action<Action> onScreen)
    {
        (_hub, _hear, _game, _say, _onScreen) = (hub, hear, game, say, onScreen);
        _path = Path.Combine(hub.Handheld.DataFolder, "assistant.json");
        _choice = SafeFile.Read<AssistantChoice>(_path) ?? new();
        _conversation = new(hub.Handheld.Claude);
        Rest();
    }

    private void Show(string title, string text, Choice main, Choice? left = null, Choice? right = null) =>
        (Title, Text, Main, Left, Right) = (title, text, main, left, right);

    /// <summary>Nothing is going on.</summary>
    private void Rest()
    {
        if (!_choice.On)
            Show("Pregunta sin soltar el mando", """
                Preguntas hablando y Claude te contesta en voz alta. Usa el Claude Code que tienes instalado, con tu cuenta.

                Se envía a Anthropic lo que preguntas, ya escrito, y cómo va el juego: nombre, FPS, diagnóstico y el trofeo que miras. Gasta de tu plan. El sonido no sale de la consola.
                """, new("Activar", TurnOn));
        else if (_asked.Length == 0)
            Show("¿Qué quieres saber?", _game() is null
                    ? "«¿Qué es la generación de fotogramas?»\n«¿Qué juego de rol va bien en esta consola?»"
                    : "«¿Por qué va a tirones?»\n«¿Me conviene limitarlo a cuarenta?»\n«¿Cómo consigo este trofeo?»",
                new("Hablar", Talk), new(_choice.Voice switch { null => "Cambiar de voz", Mute => "Voz: ninguna", var name => $"Voz: {name}" }, NextVoice), new("Desactivar", TurnOff));
        else Show($"«{_asked}»", _answer.Length > 0 ? _answer : "Lo hemos dejado aquí.", new("Hablar", Talk), _answer.Length > 0 && _choice.Voice != Mute ? new("Repetir", Repeat) : null, new("Empezar de cero", Forget));
    }

    /// <summary>What was going on ends here, whatever it was.</summary>
    /// <returns>Until when what comes now goes on.</returns>
    private CancellationToken Begin()
    {
        _all.Cancel();
        _all = new();
        Thinking = false;
        return _all.Token;
    }

    // --- asking and answering ---

    private async Task Talk()
    {
        var stop = Begin();
        var question = new TaskCompletionSource<Question?>();
        var aloud = Channel.CreateUnbounded<string>();
        var sentences = new Sentences();
        bool whole = false;
        try
        {
            // It wakes up while the player talks.
            var asking = _conversation.Ask(question.Task, soFar =>
            {
                foreach (var sentence in sentences.Next(soFar, whole: false)) aloud.Writer.TryWrite(sentence);
                _onScreen(() => { if (!whole && !stop.IsCancellationRequested) Text = _answer = soFar; });
            }, stop);
            if (asking.IsFaulted) await asking;
            var asked = await _hear("Te escucho", "Pregúntame lo que quieras.", TimeSpan.FromSeconds(1.3));
            stop.ThrowIfCancellationRequested();
            question.SetResult(asked is null ? null : new(asked, Facts.Of(_game())));
            if (asked is null) { Rest(); return; }

            (_asked, _answer, Thinking) = (asked, "", true);
            Show($"«{asked}»", "Pensando…", new("Parar", Stop));
            var talking = Say(aloud.Reader.ReadAllAsync(stop), stop);
            _answer = (await asking)!;
            (whole, Thinking, Text) = (true, false, _answer);
            foreach (var sentence in sentences.Next(_answer, whole: true)) aloud.Writer.TryWrite(sentence);
            aloud.Writer.Complete();
            await talking;
            stop.ThrowIfCancellationRequested();
            Rest();
        }
        catch (OperationCanceledException) { } // whoever has stopped it shows what comes next
        catch (Exception e) when (Trouble.Expected(e))
        {
            Begin();
            Show("No ha podido ser", Trouble.Text(e), new("Hablar", Talk));
        }
        finally { question.TrySetResult(null); aloud.Writer.TryComplete(); }
    }

    private async Task Repeat()
    {
        var stop = Begin();
        Show(Title, Text, new("Callar", Stop));
        await Say(new Sentences().Next(_answer, whole: true).ToAsyncEnumerable(), stop);
        if (!stop.IsCancellationRequested) Rest();
    }

    /// <summary>Reads aloud, if that is what the player wants. Without a voice there is still the text, so it is no reason to stop.</summary>
    private Task Say(IAsyncEnumerable<string> sentences, CancellationToken stop)
    {
        if (_choice.Voice == Mute) return Task.CompletedTask;
        var aloud = _aloud = CancellationTokenSource.CreateLinkedTokenSource(stop);
        return _talking = Turn(_talking);

        async Task Turn(Task before)
        {
            await before; // there is only one mouth
            try
            {
                await Task.Run(() => new Talker(_mouth ??= _hub.Handheld.OpenMouth(_choice.Voice), _hub.Handheld.Speaker).Say(sentences, level => _onScreen(() => Sound(level)), aloud.Token), aloud.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
            finally
            {
                aloud.Cancel(); // the last level may still be on its way to the screen
                (Talking, Level) = (false, 0);
                if (Thinking) Main = new("Parar", Stop);
            }
        }

        void Sound(double level)
        {
            if (aloud.IsCancellationRequested || _aloud != aloud) return;
            if (!Talking) Main = new("Callar", Stop);
            (Talking, Level) = (true, level);
        }
    }

    /// <summary>What B does: first the voice, and then the question.</summary>
    /// <returns>False if nothing was going on.</returns>
    public bool GiveUp()
    {
        if (Thinking && !Talking)
        {
            Begin();
            Rest();
            return true;
        }
        if (_talking.IsCompleted) return false;
        _aloud.Cancel(); // the rest of the answer can still be read
        return true;
    }
    private Task Stop() { GiveUp(); return Task.CompletedTask; }

    /// <summary>Goes quiet, because the player is about to say something else.</summary>
    public void Hush() => _aloud.Cancel();

    /// <summary>The player has gone back to the game: nothing goes on without them.</summary>
    public void Leave()
    {
        Begin();
        Rest();
        ForgetMouth();
    }

    /// <summary>Another game, or none. What was being read stays.</summary>
    public void Refresh() { if (_asked.Length == 0 && !Awake) Rest(); }

    // In its turn: it may still be finishing a word.
    private void ForgetMouth()
    {
        _talking = Turn(_talking);
        async Task Turn(Task before)
        {
            await before;
            (_mouth, var mouth) = (null, _mouth);
            mouth?.Dispose();
        }
    }

    private Task Forget()
    {
        Begin();
        _conversation.Forget();
        (_asked, _answer) = ("", "");
        Rest();
        return Task.CompletedTask;
    }

    // --- turning it on and off ---

    private async Task TurnOn()
    {
        var stop = Begin();
        Show("Un momento…", "", new("Parar", TurnOff));
        try
        {
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
            patience.CancelAfter(TimeSpan.FromSeconds(20));
            var access = await Task.Run(() => Claude.Look(_hub.Handheld.Claude, patience.Token), patience.Token);
            if (stop.IsCancellationRequested) return;
            var again = new Choice("Ya está", TurnOn);
            switch (access)
            {
                case Access.Missing:
                    Show("Me falta Claude Code", "Se instala una sola vez, desde el escritorio. Abre una terminal y escribe:\n\nwinget install Anthropic.ClaudeCode\n\nDespués escribe «claude» y entra con tu cuenta.", again,
                        new("Ver cómo", () => { _hub.Handheld.OpenPage("https://code.claude.com/docs/en/setup"); return Task.CompletedTask; }));
                    break;
                case Access.SignedOut:
                    Show("Falta entrar en tu cuenta", "Sal al escritorio, abre una terminal, escribe «claude» y sigue los pasos. Luego vuelve aquí.", again);
                    break;
                case Access.Key:
                    Show("Ojo, se paga aparte", "Windows tiene puesta una clave en ANTHROPIC_API_KEY. Con ella, cada pregunta se cobra en esa clave y no en tu plan. Si no es lo que quieres, quítala antes.", new("Me vale", On), new("Ya la he quitado", TurnOn));
                    break;
                default:
                    await On();
                    break;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e) when (e is OperationCanceledException || Trouble.Expected(e))
        {
            Show("No ha podido ser", e is OperationCanceledException ? "Claude Code no responde. Ábrelo una vez en una terminal, mira que funcione y vuelve a probar." : Trouble.Text(e), new("Otra vez", TurnOn));
        }
    }

    private Task On() { Keep(_choice with { On = true }); return Task.CompletedTask; }
    private Task TurnOff() { Begin(); Keep(_choice with { On = false }); return Task.CompletedTask; }

    private async Task NextVoice()
    {
        var stop = Begin();
        try
        {
            string[] all = [.. await Task.Run(_hub.Handheld.Voices), Mute];
            int now = Math.Max(0, Array.IndexOf(all, _choice.Voice));
            ForgetMouth();
            Keep(_choice with { Voice = all[(now + 1) % all.Length] });
            await Say(new[] { $"Hola. Así sueno yo, {_choice.Voice}." }.ToAsyncEnumerable(), stop);
            if (!stop.IsCancellationRequested) Rest();
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
    }

    private void Keep(AssistantChoice choice)
    {
        _choice = choice;
        try { SafeFile.Write(_path, choice); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); } // it counts until the app is closed
        Rest();
    }
}
