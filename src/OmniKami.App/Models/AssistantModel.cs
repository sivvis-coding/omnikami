using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Channels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Assistant;
using OmniKami.Games;
using OmniKami.Voice;

namespace OmniKami.App.Models;

/// <summary>What the player has decided about the assistant. It is off until they say so.</summary>
/// <param name="Voice">Null for the first one of Windows, <see cref="AssistantModel.Mute"/> for none.</param>
/// <param name="Apart">It is not a plan that pays, and they know it.</param>
public sealed record AssistantChoice(bool On = false, string? Voice = null, bool Apart = false);

/// <summary>A button and what it does now.</summary>
public sealed class Choice(string text, Func<Task> press)
{
    public Choice(string text, Action press) : this(text, () => { press(); return Task.CompletedTask; }) { }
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

    private readonly IHandheld _handheld;
    private readonly Func<string, string, TimeSpan, Task<string?>> _hear;
    private readonly Func<GameModel?> _game;
    private readonly Action<string> _say;
    private readonly Action<Action> _onScreen;
    private readonly string _path;
    private readonly Conversation _conversation;
    private AssistantChoice _choice;
    private Access? _missing; // what has to be solved before asking
    private CancellationTokenSource _all = new();
    private CancellationTokenSource? _aloud; // what is being said, or is about to be
    private string _asked = "", _answer = "", _offered = "";
    private long _since;
    private bool _extra; // the player knows that it is being paid apart

    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Text { get; private set; } = "";
    /// <summary>While there is a voice, it is for making it quiet.</summary>
    public Choice Main => Talking ? Quiet : Usual;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Main))] private partial Choice Usual { get; set; } = null!;
    private Choice Quiet => field ??= new("Callar", () => GiveUp());
    [ObservableProperty] public partial Choice? Left { get; private set; }
    [ObservableProperty] public partial Choice? Right { get; private set; }
    /// <summary>The answer is on its way.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Awake))] public partial bool Thinking { get; private set; }
    /// <summary>The answer is being heard.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Awake), nameof(Main))] public partial bool Talking { get; private set; }
    public bool Awake => Thinking || Talking;
    /// <summary>How loud its voice is, from 0 to 1.</summary>
    [ObservableProperty] public partial double Level { get; private set; }

    /// <param name="hear">Listens to the player: what to ask, a hint, and how long a silence ends it.</param>
    /// <param name="game">The one that is open.</param>
    /// <param name="say">Something to tell the player that does not take the place of the answer.</param>
    /// <param name="onScreen">Runs something on the thread of the screen.</param>
    public AssistantModel(IHandheld handheld, Func<string, string, TimeSpan, Task<string?>> hear, Func<GameModel?> game, Action<string> say, Action<Action> onScreen)
    {
        (_handheld, _hear, _game, _say, _onScreen) = (handheld, hear, game, say, onScreen);
        _path = Path.Combine(handheld.DataFolder, "assistant.json");
        _choice = SafeFile.Read<AssistantChoice>(_path) ?? new();
        _conversation = new(handheld.Claude);
        Rest();
    }

    /// <summary>The main button. It changes by itself, and the player may still be pressing the one that was there before.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Press() => Stopwatch.GetElapsedTime(_since) < Blink ? Task.CompletedTask : Main.Press.ExecuteAsync(null);
    /// <summary>Enough to see it and to press twice by mistake.</summary>
    internal TimeSpan Blink { get; set; } = TimeSpan.FromSeconds(.4);
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Title) || e.PropertyName == nameof(Main) && Main.Text != _offered) (_offered, _since) = (Main.Text, Stopwatch.GetTimestamp());
        base.OnPropertyChanged(e);
    }

    private void Show(string title, string text, Choice main, Choice? left = null, Choice? right = null) =>
        (Usual, Title, Text, Left, Right) = (main, title, text, left, right);

    /// <summary>Nothing is going on.</summary>
    private void Rest()
    {
        if (_missing is { } missing)
            Show(missing switch { Access.Missing => "Me falta Claude Code", Access.SignedOut => "Falta entrar en tu cuenta", _ => "Ojo, esto no va con tu plan" }, Claude.WhatToDo(missing), new("Mirar otra vez", TurnOn),
                missing switch { Access.Missing => new("Ver cómo", () => _handheld.OpenPage("https://code.claude.com/docs/en/setup")), Access.Apart => new("Me vale", () => On(apart: true)), _ => null },
                new("Ahora no", TurnOff));
        else if (!_choice.On)
            Show("Pregunta sin soltar el mando", """
                Preguntas hablando y Claude te contesta en voz alta. Usa el Claude Code que tienes instalado, con tu cuenta, y gasta de tu plan.

                A Anthropic le llega por escrito lo que habláis y cómo va el juego: nombre, FPS, diagnóstico y el trofeo elegido. Claude Code añade tu cuenta, con su correo, un identificador de la consola y qué sistema usa. El sonido no sale de aquí.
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
        Hush();
        Thinking = false;
        return _all.Token;
    }

    // --- asking and answering ---

    private async Task Talk()
    {
        var stop = Begin();
        var ready = Channel.CreateUnbounded<string>();
        var sentences = new Sentences();
        var talking = Task.CompletedTask;
        try
        {
            var answer = await _conversation.Ask(Listen, SoFar, _choice.Apart, stop);
            stop.ThrowIfCancellationRequested();
            if (answer is not null)
            {
                if (_conversation.Extra && !_extra) _say("Has gastado lo de tu plan. Claude sigue porque tienes activado el uso extra, que se paga aparte.");
                _extra = _conversation.Extra;
                (_answer, Thinking, Text) = (answer, false, answer);
                foreach (var sentence in sentences.Next(answer, whole: true)) ready.Writer.TryWrite(sentence);
                ready.Writer.Complete();
                await talking;
                stop.ThrowIfCancellationRequested();
            }
            Rest();
        }
        catch (OperationCanceledException) { } // whoever has stopped it shows what comes next
        catch (Exception e) when (Trouble.Expected(e))
        {
            if (stop.IsCancellationRequested) return;
            Begin();
            _missing = (e as AssistantException)?.Found;
            if (_missing is null) Show("No ha podido ser", Trouble.Text(e), new("Hablar", Talk)); else Rest();
        }

        async Task<Question?> Listen()
        {
            if (await _hear("Te escucho", "Pregúntame lo que quieras.", TimeSpan.FromSeconds(1.3)) is not { } asked || stop.IsCancellationRequested) return null;
            (_asked, _answer, Thinking) = (asked, "", true);
            Show($"«{asked}»", "Pensando…", new("Parar", () => GiveUp()));
            talking = Say(ready.Reader.ReadAllAsync(stop), Aloud(stop));
            return new(asked, Facts.Of(_game()));
        }

        void SoFar(string text)
        {
            foreach (var sentence in sentences.Next(text, whole: false)) ready.Writer.TryWrite(sentence);
            _onScreen(() => { if (Thinking && !stop.IsCancellationRequested) Text = _answer = text; });
        }
    }

    private async Task Repeat()
    {
        var stop = Begin();
        Show(Title, Text, Quiet);
        await Say(new Sentences().Next(_answer, whole: true).ToAsyncEnumerable(), Aloud(stop));
        if (!stop.IsCancellationRequested) Rest();
    }

    /// <summary>There is something to say, or there will be. Asked for before getting it ready, so that <see cref="Hush"/> counts from now on.</summary>
    private CancellationTokenSource Aloud(CancellationToken stop) => _aloud = CancellationTokenSource.CreateLinkedTokenSource(stop);

    /// <summary>Reads aloud, if that is what the player wants. Without a voice there is still the text, so it is no reason to stop.</summary>
    private async Task Say(IAsyncEnumerable<string> sentences, CancellationTokenSource aloud)
    {
        try
        {
            if (_choice.Voice != Mute) await Task.Run(async () =>
            {
                using var mouth = _handheld.OpenMouth(_choice.Voice);
                await new Talker(mouth, _handheld.Speaker).Say(sentences, level => _onScreen(() => { if (_aloud == aloud) (Talking, Level) = (true, level); }), aloud.Token);
            }, aloud.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        finally { if (_aloud == aloud) Hush(); }
    }

    /// <summary>Goes quiet. What it was saying can still be read.</summary>
    public void Hush()
    {
        _aloud?.Cancel();
        (_aloud, Talking, Level) = (null, false, 0);
    }

    /// <summary>What B does: first the voice, and then the question.</summary>
    /// <returns>False if nothing was going on.</returns>
    public bool GiveUp()
    {
        if (Thinking && !Talking) Begin();
        else if (_aloud is not null) Hush();
        else return false;
        if (!Thinking) Rest();
        return true;
    }

    /// <summary>The player has gone back to the game: nothing goes on without them.</summary>
    public void Leave()
    {
        Begin();
        Rest();
    }

    /// <summary>Another game, or none. What was being read stays.</summary>
    public void Refresh() { if (_asked.Length == 0 && !Awake) Rest(); }

    private void Forget()
    {
        Begin();
        _conversation.Forget();
        (_asked, _answer) = ("", "");
        Rest();
    }

    // --- turning it on and off ---

    private async Task TurnOn()
    {
        var stop = Begin();
        Show("Un momento…", "", new("Parar", Leave));
        try
        {
            var access = await Task.Run(() => Claude.Look(_handheld.Claude, TimeSpan.FromSeconds(20), stop), stop);
            if (stop.IsCancellationRequested) return;
            if (access == Access.Plan) { On(apart: false); return; }
            _missing = access;
            Rest();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (Trouble.Expected(e)) { if (!stop.IsCancellationRequested) Show("No ha podido ser", Trouble.Text(e), new("Otra vez", TurnOn)); }
    }

    private void On(bool apart)
    {
        _missing = null;
        Keep(_choice with { On = true, Apart = apart });
    }

    private void TurnOff()
    {
        _missing = null;
        Forget();
        Keep(_choice with { On = false });
    }

    private async Task NextVoice()
    {
        var stop = Begin();
        var aloud = Aloud(stop);
        try
        {
            string[] all = [.. await Task.Run(_handheld.Voices), Mute];
            if (stop.IsCancellationRequested) return;
            int now = Math.Max(0, Array.IndexOf(all, _choice.Voice));
            Keep(_choice with { Voice = all[(now + 1) % all.Length] });
            await Say(new[] { $"Hola. Así sueno yo, {_choice.Voice}." }.ToAsyncEnumerable(), aloud);
        }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        finally { if (_aloud == aloud) Hush(); }
    }

    private void Keep(AssistantChoice choice)
    {
        _choice = choice;
        try { SafeFile.Write(_path, choice); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); } // it counts until the app is closed
        Rest();
    }
}
