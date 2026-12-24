using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Games;
using SoraKami.Performance;
using SoraKami.Voice;
using SoraKami.Windows;

namespace SoraKami.App.Models;

/// <param name="Voice">Null for the first one of Windows, <see cref="AssistantModel.Mute"/> for none.</param>
public sealed record AssistantChoice(string? Voice = null);

/// <summary>
/// The tab where the player says something and hears the answer. What they ask for is for <see cref="Tuning"/>. It is always one
/// <see cref="Page"/> with one to three buttons; what goes on decides which. The main one is always there, so that the gamepad does
/// not lose its place.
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
    private readonly Choice _speak, _quiet;
    private AssistantChoice _choice;
    private Page? _last; // what there was to read
    private (Trial Trial, Page Page, bool Sure)? _verdict; // what the player already knows of the last change
    private CancellationTokenSource _all = new();
    private string _offered = "";
    private long _since;

    internal Tuning Tuning { get; }

    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Text { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Changes> Changes { get; private set; } = [];
    /// <summary>While there is something to hear, it is for making it quiet.</summary>
    public Choice Main => Saying is not null ? _quiet : Usual;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Main))] private partial Choice Usual { get; set; } = null!;
    [ObservableProperty] public partial Choice? Left { get; private set; }
    [ObservableProperty] public partial Choice? Right { get; private set; }
    /// <summary>The answer is being heard.</summary>
    [ObservableProperty] public partial bool Talking { get; private set; }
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
        (_speak, _quiet) = (new("Hablar", Talk), new("Callar", () => GiveUp()));
        Tuning = new(hub, say, Tell, _speak);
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
        Show(Last ?? Beginning);
    }

    // Also with an answer, if there is nothing to decide: that is when somebody wants it to be quiet.
    private Choice Voice => new(_choice.Voice switch { null => "Cambiar de voz", Mute => "Voz: ninguna", var name => $"Voz: {name}" }, NextVoice);
    private Page? Last => _last?.Main == _speak ? _last with { Right = _last.Right ?? Voice } : _last;

    private Page Beginning => new("¿Qué necesitas?", (_game() is null ? "Abre un juego y pídeme lo que quieras:\n" : "") + "«Ponlo a cuarenta»\n«Va a tirones»\n«Se ve borroso»\n«Déjalo como estaba»",
        _speak, Voice);

    /// <summary>Shows it and reads it aloud. Null for the one at the beginning.</summary>
    internal Task Tell(Page? page)
    {
        var stop = Begin();
        _last = page;
        Rest();
        if (_last is null) return Task.CompletedTask;
        var text = _last.Text.Split("Detalle técnico:")[0]; // that is only to be read: it is in English and full of folders
        return Say(new Sentences().Next(text, whole: true).ToAsyncEnumerable(), Aloud(stop));
    }

    /// <summary>What was going on ends here, whatever it was.</summary>
    /// <returns>Until when what comes now goes on.</returns>
    private CancellationToken Begin()
    {
        _all.Cancel();
        _all = new();
        Hush();
        return _all.Token;
    }

    // --- asking and answering ---

    private async Task Talk()
    {
        var stop = Begin();
        try
        {
            var words = await _hear("Te escucho", "Pídeme un cambio, con pocas palabras.", TimeSpan.FromSeconds(1.3));
            if (stop.IsCancellationRequested) return;
            if (words is null) Rest();
            else await Tell(_game()?.Game is not { } game ? new($"«{words}»", "Para cambiar algo, abre antes el juego.", _speak, Stands: () => _game() is null)
                : Tuning.Obey(game, words) ?? new($"«{words}»", "Eso no lo entiendo. Dime «ponlo a cuarenta», «va a tirones», «se ve borroso» o «déjalo como estaba».", _speak));
        }
        catch (Exception e) when (Trouble.Expected(e))
        {
            if (stop.IsCancellationRequested) return;
            Begin();
            Show(new("No ha podido ser", Trouble.Text(e), _speak));
        }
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

    /// <summary>What B does.</summary>
    /// <returns>False if nothing was going on.</returns>
    public bool GiveUp()
    {
        if (Saying is null) return false;
        Hush();
        Rest();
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
        else if (_last is null && !Talking) Rest();
    }

    /// <summary>Looks whether the last change has helped.</summary>
    /// <returns>True if there is something new to tell. After that it waits here for the player to decide, with what has been measured since.</returns>
    public bool Judge()
    {
        if (_game()?.Game is not { } game || _hub.Saved(game.Profile.Id).Trial is not { } trial || Tuning.Verdict(game) is not var (page, sure)) return false;
        var known = _verdict?.Trial == trial ? _verdict : null;
        bool news = known is null || sure && !known.Value.Sure;
        if (!news && _last is not null && _last != _verdict?.Page) return false; // they are reading something else
        (_verdict, _last) = ((trial, page, sure || known?.Sure == true), page); // once it has been told for sure, it is no longer new
        Rest();
        return news;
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
            Keep(new(all[(now + 1) % all.Length]));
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
