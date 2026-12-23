using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Voice;

namespace OmniKami.App.Models;

/// <summary>
/// The player talking: what to show from asking for the microphone until the words are there, and what the two buttons do meanwhile.
/// There is one for the whole app, because there is one microphone.
/// </summary>
/// <param name="onScreen">Runs something on the thread of the screen.</param>
public sealed partial class ListenModel(GameHub hub, Action<Action> onScreen) : ObservableObject
{
    private readonly IHandheld _handheld = hub.Handheld;
    private IEar? _ear;
    private Task _turn = Task.CompletedTask;
    private Task? _fetching;
    private CancellationTokenSource? _stopFetching, _enough, _stop;
    private TaskCompletionSource<bool?>? _choice;
    private bool _away;
    private int _latest; // changes with each turn, and when the player goes

    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Detail { get; private set; } = "";
    /// <summary>What each button says. Empty when it is not there. B is always the second one.</summary>
    [ObservableProperty] public partial string First { get; private set; } = "";
    [ObservableProperty] public partial string Second { get; private set; } = "";
    /// <summary>The microphone is open.</summary>
    [ObservableProperty] public partial bool Open { get; private set; }
    /// <summary>How loud the voice is, from 0 to 1.</summary>
    [ObservableProperty] public partial double Level { get; private set; }
    [ObservableProperty] public partial bool Fetching { get; private set; }
    [ObservableProperty] public partial double Percent { get; private set; }

    /// <summary>Listens until the player goes quiet. Whatever is missing or goes wrong is asked and told here.</summary>
    /// <param name="question">On the screen while the microphone is open.</param>
    /// <param name="hint">Under it, until there are words.</param>
    /// <returns>The words, or null if the player leaves it.</returns>
    public Task<string?> Listen(string question, string hint, TimeSpan silence)
    {
        var turn = Turn(_turn);
        _turn = turn;
        return turn;

        async Task<string?> Turn(Task before)
        {
            int mine = ++_latest;
            (Title, Detail, First, Second) = ("Un momento…", "", "", "");
            End();
            // One at a time. What was being understood is still kept, though its player is talking about something else.
            await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            _away = mine != _latest;
            try
            {
                while (!_away && (_handheld.CanHear || await Fetch()))
                {
                    try
                    {
                        if (await Hear(question, hint, silence) is { Length: > 0 } words) return words;
                        if (!await Ask("No te he oído", "Acércate un poco al micrófono y prueba otra vez.", "Otra vez", "Dejarlo")) return null;
                    }
                    catch (OperationCanceledException) { return null; }
                    catch (Exception e) when (Trouble.Expected(e))
                    {
                        if (_away) hub.Tell(Trouble.Text(e)); // nobody is looking here any more
                        if (!await Ask("No ha podido ser", Trouble.Text(e), "Otra vez", "Dejarlo")) return null;
                    }
                }
                return null;
            }
            finally { if (_away) ForgetEar(); }
        }
    }

    /// <summary>Something to read for a moment, or until the player presses the button.</summary>
    /// <returns>False if the player has already gone.</returns>
    public async Task<bool> Tell(string title, string detail, string button, TimeSpan moment)
    {
        Show(title, detail, button, "");
        var choice = Choice();
        return await Task.WhenAny(choice, Task.Delay(moment)) != choice || await choice is not null;
    }

    /// <summary>The player has gone back to the game. What has been said counts; what was being asked, no longer.</summary>
    public void Leave()
    {
        _latest++;
        End();
        Free();
    }

    /// <summary>Gives back the memory that it takes to understand, unless somebody is waiting to talk.</summary>
    public void Free() { if (_turn.IsCompleted) ForgetEar(); }

    private void End()
    {
        _away = true;
        _enough?.Cancel();
        Give(null);
    }

    [RelayCommand]
    public void PressFirst()
    {
        if (First.Length == 0) return;
        _enough?.Cancel();
        Give(true);
    }

    [RelayCommand] private void PressSecond() => GiveUp();

    /// <summary>What B does.</summary>
    /// <returns>False if there is nothing to give up.</returns>
    public bool GiveUp()
    {
        if (Second.Length == 0) return false;
        _stop?.Cancel();
        Give(false);
        return true;
    }

    private void Show(string title, string detail, string first, string second)
    {
        if (!_away) (Title, Detail, First, Second) = (title, detail, first, second);
    }

    private async Task<bool> Ask(string title, string detail, string yes, string no)
    {
        Show(title, detail, yes, no);
        return await Choice() == true;
    }

    /// <returns>True for the first button, false for the second, null if the player goes away without pressing any.</returns>
    private Task<bool?> Choice()
    {
        _choice = new();
        if (_away) Give(null);
        return _choice.Task;
    }
    private void Give(bool? answer) => _choice?.TrySetResult(answer);

    private async Task<string> Hear(string question, string hint, TimeSpan silence)
    {
        using CancellationTokenSource enough = new(), stop = new();
        (_enough, _stop) = (enough, stop);
        Show("Un momento…", "", "", "Descartar");
        try
        {
            var ear = _ear ??= await Task.Run(_handheld.OpenEar);
            if (enough.IsCancellationRequested) return "";
            // Away from the screen, because it looks for the voice ten times per second.
            var words = await Task.Run(() => new Listener(_handheld.Microphone, ear, silence).Listen(h => onScreen(() => Update(h)), enough.Token, stop.Token), stop.Token);
            stop.Token.ThrowIfCancellationRequested(); // thrown away just as it ended
            return words;
        }
        catch (VoiceException) { ForgetEar(); throw; } // it may be the ear, so better a new one
        finally { (_enough, _stop, Open, Level) = (null, null, false, 0); }

        void Update(Heard heard)
        {
            if (_stop != stop || _away) return; // it was still on its way when it ended
            (Open, Level) = (heard.Open, heard.Level);
            Show(heard.Open ? question : "Un momento…", heard.Text.Length > 0 ? heard.Text : heard.Open ? hint : "", heard.Open ? "Ya está" : "", "Descartar");
        }
    }

    private async Task<bool> Fetch()
    {
        if (_fetching is null && !await Ask("Para entenderte me falta un fichero",
            $"Son {_handheld.SpeechMb} MB de internet, una sola vez. Con él te entiendo dentro de la consola: lo que digas no sale de aquí.\n\nEs Parakeet, de NVIDIA (licencia CC BY 4.0).", "Descargar", "Ahora no")) return false;
        while (!_handheld.CanHear)
        {
            var fetching = _fetching ??= Download();
            Fetching = true;
            Show("Descargando…", "Puedes volver al juego: sigue sola.", "", "Parar");
            var choice = Choice();
            if (await Task.WhenAny(fetching, choice) == choice && await choice is null) { Fetching = false; return false; }
            _stopFetching!.Cancel();
            (_fetching, Fetching) = (null, false);
            try { await fetching; }
            catch (OperationCanceledException) { return false; }
            catch (Exception e) when (Trouble.Expected(e)) { if (!await Ask("No ha podido ser", Trouble.Text(e), "Otra vez", "Dejarlo")) return false; }
        }
        // Not without asking: the player may be talking about something else by now.
        return await Ask("Ya puedo entenderte", "Pulsa y habla.", "Hablar", "Ahora no");
    }

    private Task Download()
    {
        var stop = _stopFetching = new();
        return Task.Run(() => _handheld.GetSpeech(p => onScreen(() => Percent = p * 100), stop.Token));
    }

    /// <summary>It takes too much memory to keep it for later.</summary>
    private void ForgetEar()
    {
        _ear?.Dispose();
        _ear = null;
    }
}
