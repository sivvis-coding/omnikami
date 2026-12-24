using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Channels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Assistant;
using OmniKami.Games;
using OmniKami.Performance;
using OmniKami.Voice;
using OmniKami.Windows;

namespace OmniKami.App.Models;

/// <summary>What the player has decided about Claude. It is off until they say so.</summary>
/// <param name="Agreed">To what it is told. With a new name each time that it is told more, so that everybody is asked again.</param>
/// <param name="Voice">Null for the first one of Windows, <see cref="AssistantModel.Mute"/> for none.</param>
/// <param name="Apart">It is not a plan that pays, and they know it.</param>
public sealed record AssistantChoice(bool Agreed = false, string? Voice = null, bool Apart = false);

/// <summary>
/// The tab where the player says something and hears the answer. What OmniKami understands by itself is for <see cref="Tuning"/>, and
/// the rest for Claude, if the player wants to. It is always one <see cref="Page"/> with one to three buttons; what goes on decides
/// which. The main one is always there, so that the gamepad does not lose its place.
/// </summary>
public sealed partial class AssistantModel : ObservableObject
{
    public const string Mute = "no";

    private readonly GameHub _hub;
    private readonly IHandheld _handheld;
    private readonly Func<string, string, TimeSpan, Task<string?>> _hear;
    private readonly Func<GameModel?> _game;
    private readonly Action<string> _say;
    private readonly Action<Action> _onScreen;
    private readonly string _path;
    private readonly Conversation _conversation;
    private readonly Tuning _tuning;
    private readonly Choice _speak, _quiet;
    private AssistantChoice _choice;
    private Access? _missing; // what has to be solved before asking
    private Page? _last; // what there was to read
    private (Trial Trial, Page Page)? _verdict; // what the player already knows of the last change
    private bool _deciding; // about Claude, with something to go back to
    private CancellationTokenSource _all = new();
    private string _offered = "";
    private long _since;
    private bool _extra; // the player knows that it is being paid apart

    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Text { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Changes> Changes { get; private set; } = [];
    /// <summary>While there is something to hear, it is for making it quiet.</summary>
    public Choice Main => Talking || Saying is not null && !Thinking ? _quiet : Usual;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Main))] private partial Choice Usual { get; set; } = null!;
    [ObservableProperty] public partial Choice? Left { get; private set; }
    [ObservableProperty] public partial Choice? Right { get; private set; }
    /// <summary>The answer is on its way.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Awake), nameof(Main))] public partial bool Thinking { get; private set; }
    /// <summary>The answer is being heard.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Awake), nameof(Main))] public partial bool Talking { get; private set; }
    public bool Awake => Thinking || Talking;
    /// <summary>How loud its voice is, from 0 to 1.</summary>
    [ObservableProperty] public partial double Level { get; private set; }
    /// <summary>There is something to hear, or there will be. Cancelling it makes it quiet.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Main))] private partial CancellationTokenSource? Saying { get; set; }

    /// <param name="hear">Listens to the player: what to ask, a hint, and how long a silence ends it.</param>
    /// <param name="game">The one that is open.</param>
    /// <param name="say">Something to tell the player that does not take the place of the answer.</param>
    /// <param name="onScreen">Runs something on the thread of the screen.</param>
    public AssistantModel(GameHub hub, Func<string, string, TimeSpan, Task<string?>> hear, Func<GameModel?> game, Action<string> say, Action<Action> onScreen)
    {
        (_hub, _handheld, _hear, _game, _say, _onScreen) = (hub, hub.Handheld, hear, game, say, onScreen);
        _path = Path.Combine(_handheld.DataFolder, "assistant.json");
        _choice = SafeFile.Read<AssistantChoice>(_path) ?? new();
        _conversation = new(_handheld.Claude);
        (_speak, _quiet) = (new("Hablar", Talk), new("Callar", () => GiveUp()));
        _tuning = new(hub, say, Tell, _speak);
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

    // --- what there is to read ---

    private void Show(Page page) => (Usual, Title, Text, Changes, Left, Right) = (page.Main, page.Title, page.Text, page.Changes ?? [], page.Left, page.Right);

    /// <summary>Nothing is going on.</summary>
    private void Rest()
    {
        if (_last?.Stands?.Invoke() == false) _last = null;
        _deciding = false;
        Show(_missing is { } missing ? ToSolve(missing) : _last ?? (_choice.Agreed || _game() is not null ? Beginning : Terms()));
    }

    private Page Beginning => new("¿Qué necesitas?", (_choice.Agreed, _game()) switch
        {
            (true, null) => "«¿Qué es la generación de fotogramas?»\n«¿Qué juego de rol va bien en esta consola?»",
            (true, _) => "«Ponlo a cuarenta»\n«Que se vea mejor, aunque pierda FPS»\n«¿Por qué va a tirones?»\n«¿Cómo consigo este trofeo?»",
            _ => "«Ponlo a cuarenta»\n«Va a tirones»\n«Se ve borroso»\n«Déjalo como estaba»",
        },
        _speak, new(_choice.Voice switch { null => "Cambiar de voz", Mute => "Voz: ninguna", var name => $"Voz: {name}" }, NextVoice),
        _choice.Agreed ? new("Apagar Claude", TurnOff) : new("Preguntar a Claude", () => Decide()));

    /// <param name="then">What to do as soon as it is on.</param>
    private Page Terms(Func<Task>? then = null) => new("Pregunta sin soltar el mando", """
        Preguntas hablando y Claude te contesta en voz alta. Usa el Claude Code que tienes instalado, con tu cuenta, y gasta de tu plan.

        A Anthropic le llega por escrito lo que habláis y cómo va el juego: nombre, FPS, diagnóstico, gráficos, mods, opciones del driver, si usas Lossless Scaling y el trofeo que miras. Claude Code añade tu cuenta, con su correo, un identificador de la consola y qué sistema usa. El sonido no sale de aquí.
        """, new("Activar", () => TurnOn(then)));

    private void Decide(Func<Task>? then = null)
    {
        Begin();
        Show(Terms(then));
        _deciding = true;
    }

    private Page ToSolve(Access missing) => new(
        missing switch { Access.Missing => "Me falta Claude Code", Access.SignedOut => "Falta entrar en tu cuenta", _ => "Ojo, esto no va con tu plan" },
        Claude.WhatToDo(missing), new("Mirar otra vez", () => TurnOn(null)),
        missing switch { Access.Missing => new("Ver cómo", () => _handheld.OpenPage("https://code.claude.com/docs/en/setup")), Access.Apart => new("Me vale", () => On(apart: true)), _ => null },
        new("Ahora no", TurnOff));

    private Page Answered(string words, string text) => new($"«{words}»", text.Length > 0 ? text : "Lo hemos dejado aquí.", _speak,
        text.Length > 0 && _choice.Voice != Mute ? new("Repetir", () => Tell(_last)) : null, new("Empezar de cero", Forget));

    /// <summary>Shows it and reads it aloud. Null for the one at the beginning.</summary>
    private Task Tell(Page? page)
    {
        var stop = Begin();
        _last = page;
        Rest();
        return _last is null ? Task.CompletedTask : Say(new Sentences().Next(_last.Text, whole: true).ToAsyncEnumerable(), Aloud(stop));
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

    private Task Talk() => _choice.Agreed ? Ask(Hear) : Alone();

    /// <summary>Listens to the player. What is understood without Claude is answered here.</summary>
    /// <returns>What is left to answer, if there is something.</returns>
    private async Task<string?> Hear(CancellationToken stop)
    {
        var hint = _choice.Agreed ? "Pregunta o pide lo que quieras." : "Pídeme un cambio, con pocas palabras.";
        if (await _hear("Te escucho", hint, TimeSpan.FromSeconds(1.3)) is not { } words || stop.IsCancellationRequested) return null;
        if (_game()?.Game is not { } game || _tuning.Obey(game, words, alone: !_choice.Agreed, seen => ToClaude(words, seen)) is not { } page) return words;
        _ = Tell(page);
        return null;
    }

    /// <summary>The same words, for Claude. If it is off, the player has to decide first.</summary>
    private Choice ToClaude(string words, string? more = null)
    {
        Func<Task> ask = () => Ask(_ => Task.FromResult<string?>(words), more);
        return _choice.Agreed ? new("Preguntar a Claude", ask) : new("Preguntar a Claude", () => Decide(ask));
    }

    private async Task Alone()
    {
        var stop = Begin();
        try
        {
            if (await Hear(stop) is { } words)
                await Tell(new($"«{words}»", "Eso no lo entiendo yo solo. Pídeme «ponlo a cuarenta», «va a tirones», «se ve borroso» o «déjalo como estaba». Lo demás se lo puedes preguntar a Claude.",
                    _speak, ToClaude(words)));
            else if (!stop.IsCancellationRequested) Rest();
        }
        catch (Exception e) when (Trouble.Expected(e)) { Fail(e, stop); }
    }

    /// <param name="hear">Gets the question once Claude is on its way.</param>
    /// <param name="more">Something else that it has to know.</param>
    private async Task Ask(Func<CancellationToken, Task<string?>> hear, string? more = null)
    {
        var stop = Begin();
        var ready = Channel.CreateUnbounded<string>();
        var sentences = new Sentences();
        var talking = Task.CompletedTask;
        var words = "";
        KnownGame? game = null;
        SavedGame? saved = null;
        Situation? now = null;
        Proposal? proposal = null;
        IReadOnlyDictionary<string, string>? asked = null; // to change, as Claude has written it
        try
        {
            var answer = await _conversation.Ask(Listen, SoFar, _choice.Apart, stop);
            stop.ThrowIfCancellationRequested();
            if (answer is not null)
            {
                if (_conversation.Extra && !_extra) _say("Has gastado lo de tu plan. Claude sigue porque tienes activado el uso extra, que se paga aparte.");
                _extra = _conversation.Extra;
                Check(answer);
                var mind = answer.Proposed is null ? "" : now is null ? "Para cambiar algo, abre antes el juego." : proposal is null ? "Ya está todo así: no hay nada que cambiar." : Proposals.Mind(proposal, now);
                if (proposal is not null && !_hub.Stands(game!, saved!)) (proposal, mind) = (null, "Pero el juego ya no está como cuando me lo has pedido, así que no lo cambio. Pídemelo otra vez.");
                var text = $"{answer.Text}\n\n{mind}".Trim();
                foreach (var sentence in sentences.Next(text, whole: true)) ready.Writer.TryWrite(sentence);
                ready.Writer.Complete();
                Thinking = false;
                _last = proposal is null ? Answered(words, text) : _tuning.Agree(game!, $"«{words}»", text, proposal, now!, _speak);
            }
            Rest();
            await talking;
        }
        catch (OperationCanceledException) { } // whoever has stopped it shows what comes next
        catch (Exception e) when (Trouble.Expected(e)) { Fail(e, stop); }

        async Task<Question?> Listen()
        {
            if (await hear(stop) is not { } said) return null;
            (words, game) = (said, _game()?.Game);
            if (game is not null) (saved, now) = (_hub.Saved(game.Profile.Id), _hub.SituationOf(game, _say));
            (_last, Thinking) = (Answered(words, ""), true);
            Show(new($"«{words}»", "Pensando…", new("Parar", () => GiveUp())));
            talking = Say(ready.Reader.ReadAllAsync(stop), Aloud(stop));
            var facts = Facts.Of(_game(), saved);
            return new(words, more is null ? facts : [.. facts, more], now is null ? [] : Proposals.Choices(now));
        }

        void SoFar(Answer answer)
        {
            Check(answer); // not a word of it is told before knowing that it can be done
            foreach (var sentence in sentences.Next(answer.Text, whole: false)) ready.Writer.TryWrite(sentence);
            var changes = proposal is null ? [] : _tuning.ChangesOf(game!, proposal, now!);
            _onScreen(() =>
            {
                if (!Thinking || stop.IsCancellationRequested) return;
                if (!changes.SequenceEqual(Changes)) Changes = changes;
                if (answer.Text.Length > 0) (_last, Text) = (Answered(words, answer.Text), answer.Text);
            });
        }

        // It may propose something else half way: if the connection is lost, it begins again.
        void Check(Answer answer)
        {
            if (answer.Proposed is { } it ? asked is not null && it.SequenceEqual(asked) : asked is null) return;
            asked = answer.Proposed;
            try { proposal = asked is null || now is null ? null : Proposals.Read(asked, now); }
            catch (ProposalException e) { throw new AssistantException($"Claude quería un cambio que no puede ser, así que no he tocado nada. {e.Message}"); }
        }
    }

    private void Fail(Exception e, CancellationToken stop)
    {
        if (stop.IsCancellationRequested) return;
        Begin();
        _missing = (e as AssistantException)?.Found;
        if (_missing is null) Show(new("No ha podido ser", Trouble.Text(e), _speak)); else Rest();
    }

    /// <summary>There is something to say, or there will be. Asked for before getting it ready, so that <see cref="Hush"/> counts from now on.</summary>
    private CancellationTokenSource Aloud(CancellationToken stop) => Saying = CancellationTokenSource.CreateLinkedTokenSource(stop);

    /// <summary>Reads aloud, if that is what the player wants. Without a voice there is still the text, so it is no reason to stop.</summary>
    private async Task Say(IAsyncEnumerable<string> sentences, CancellationTokenSource aloud)
    {
        try
        {
            if (_choice.Voice != Mute) await Task.Run(async () =>
            {
                using var mouth = _handheld.OpenMouth(_choice.Voice);
                await new Talker(mouth, _handheld.Speaker).Say(sentences, level => _onScreen(() => { if (Saying == aloud) (Talking, Level) = (true, level); }), aloud.Token);
            }, aloud.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); }
        finally { if (Saying == aloud) Hush(); }
    }

    /// <summary>Goes quiet. What it was saying can still be read.</summary>
    public void Hush()
    {
        Saying?.Cancel();
        (Saying, Talking, Level) = (null, false, 0);
    }

    /// <summary>What B does: first the voice, and then the question.</summary>
    /// <returns>False if nothing was going on.</returns>
    public bool GiveUp()
    {
        if (Thinking && !Talking || Saying is null && _deciding) Begin();
        else if (Saying is not null) Hush();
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

    /// <summary>The game may be another, or not as it was. What was being read stays, if it still makes sense.</summary>
    public void Refresh()
    {
        if (_last?.Stands?.Invoke() == false) Leave();
        else if (_last is null && !Awake) Rest();
    }

    /// <summary>Looks whether the last change has helped.</summary>
    /// <returns>True if there is something to tell. Only once: after that it is here for when the player comes, with what has been measured since.</returns>
    public bool Judge()
    {
        if (_missing is not null || _game()?.Game is not { } game || _hub.Saved(game.Profile.Id).Trial is not { } trial) return false;
        bool known = trial == _verdict?.Trial;
        if (known && _last != _verdict?.Page || _tuning.Verdict(game) is not { } page) return false;
        (_verdict, _last) = ((trial, page), page);
        Rest();
        return !known;
    }

    private void Forget()
    {
        Begin();
        _conversation.Forget();
        _last = null;
        Rest();
    }

    // --- turning it on and off ---

    private async Task TurnOn(Func<Task>? then)
    {
        var stop = Begin();
        Show(new("Un momento…", "", new("Parar", Leave)));
        try
        {
            var access = await Task.Run(() => Claude.Look(_handheld.Claude, TimeSpan.FromSeconds(20), stop), stop);
            if (stop.IsCancellationRequested) return;
            if (access != Access.Plan)
            {
                _missing = access;
                Rest();
                return;
            }
            On(apart: false);
            if (then is not null) await then();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (Trouble.Expected(e)) { if (!stop.IsCancellationRequested) Show(new("No ha podido ser", Trouble.Text(e), new("Otra vez", () => TurnOn(then)))); }
    }

    private void On(bool apart)
    {
        (_missing, _last) = (null, null);
        Keep(_choice with { Agreed = true, Apart = apart });
    }

    private void TurnOff()
    {
        _missing = null;
        Forget();
        Keep(_choice with { Agreed = false });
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
        catch (Exception e) when (Trouble.Expected(e))
        {
            _say(Trouble.Text(e));
            if (Saying == aloud) Hush();
        }
    }

    private void Keep(AssistantChoice choice)
    {
        _choice = choice;
        try { SafeFile.Write(_path, choice); }
        catch (Exception e) when (Trouble.Expected(e)) { _say(Trouble.Text(e)); } // it counts until the app is closed
        Rest();
    }
}
