using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>The panel that comes out on the right, over the game.</summary>
public partial class WidgetWindow : PadWindow
{
    private nint _game;
    private Action? _next;
    private int _times;

    // What Windows does with the game, for the tests to do without a real one.
    internal Func<nint> Front { get; init; } = () => OperatingSystem.IsWindows() ? FrontWindow.Current() : 0;
    internal Func<nint, bool> IsPutAway { get; init; } = w => OperatingSystem.IsWindows() && FrontWindow.IsPutAway(w);
    internal Action<nint> GiveBack { get; init; } = w => { if (OperatingSystem.IsWindows()) FrontWindow.GiveBack(w); };
    /// <summary>What a game in exclusive full screen may take to put itself away.</summary>
    internal TimeSpan Fold { get; init; } = TimeSpan.FromSeconds(1);

    public WidgetWindow()
    {
        InitializeComponent();
        Deactivated += (_, _) => Model?.Away();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // Having listened, on to what the tab is for, and not to whatever is near a button that is no longer there.
        if (Model is { } model) model.PropertyChanged += (_, c) => { if (c.PropertyName == nameof(model.Hearing)) LastFocus = null; };
    }

    private WidgetModel? Model => DataContext as WidgetModel;
    protected override bool ChangeTab(int by) => Model?.MoveTab(by) == true;
    protected override bool Back() { if (Model?.Back() != true) Leave(); return true; }
    protected override void Talk() => Model?.NoteCommand.Execute(null);

    /// <summary>What the buttons do: the panel over a game, the whole window without one, and away with whichever is there. Never one over the other.</summary>
    /// <returns>The one that has been brought, or null if it was to put it away.</returns>
    public Window? Call(CallFor what, Window whole, bool playing, Action openWhole)
    {
        bool onWhole = !IsVisible && whole is { IsVisible: true, IsActive: true };
        if (what == CallFor.Talk)
        {
            if (onWhole) whole.Hide();
            if (!IsVisible) Come(); else if (!IsActive) TakeControls();
            if (onWhole && !playing) _next = openWhole; // back to where they were
            Model?.TalkNow();
            return this;
        }
        if (onWhole) { whole.Hide(); return null; }
        if (IsVisible || playing) { Toggle(); return IsVisible ? this : null; }
        openWhole();
        return whole;
    }

    public void Toggle()
    {
        if (!IsVisible) Come();
        else if (IsActive) Leave();
        else TakeControls(); // something else has got in front, and then not even B gets here
    }
    private Func<nint>? _ask; // for the window of the game, if what was in front was not it
    /// <summary>Always there after this, whoever asks: who was in front may be Game Bar, and the controls do not go back to that one.</summary>
    /// <param name="game">Asked when the panel goes away, because the game may not have been seen yet. 0 if there is none.</param>
    public void Bring(Func<nint> game)
    {
        if (IsVisible) { if (!IsActive) TakeControls(); return; }
        Come();
        _ask = game;
    }
    /// <summary>Runs it when the panel is out of the way, which may be now.</summary>
    public void Afterwards(Action run) { if (IsVisible) _next = run; else run(); }

    private void Come()
    {
        _game = Front();
        Model?.Appear();
        LastFocus = null;
        // Where the game is, which may be a television.
        var over = OperatingSystem.IsWindows() && FrontWindow.Middle(_game) is var (x, y) ? Screens.ScreenFromPoint(new(x, y)) : null;
        if ((over ?? Screens.ScreenFromVisual(this) ?? Screens.Primary) is { } screen)
        {
            Height = screen.Bounds.Height / screen.Scaling;
            Position = new PixelPoint(screen.Bounds.Right - (int)Math.Ceiling(Width * screen.Scaling), screen.Bounds.Y);
        }
        bool already = IsPutAway(_game);
        Show();
        TakeControls();
        int mine = ++_times;
        if (!already) DispatcherTimer.RunOnce(() => { if (IsVisible && mine == _times && IsPutAway(_ask?.Invoke() ?? _game)) Model?.PutAway(); }, Fold);
    }

    private void TakeControls()
    {
        Activate();
        if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { } me) FrontWindow.Take(me.Handle);
    }

    /// <summary>Goes away and gives the controls back to the game, unless there is something else to see: a game in exclusive full screen would come out only to go again.</summary>
    public void Leave()
    {
        if (!IsVisible) return;
        if (_ask is { } ask) (_game, _ask) = (ask(), null);
        Hide();
        Model?.Disappear();
        (_next, var next) = (null, _next);
        if (next is null) GiveBack(_game); else next();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Alt+F4 puts it away; it only ends with the app.
        if (e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic) { e.Cancel = true; Leave(); }
        base.OnClosing(e);
    }
}
