using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OmniKami.App.Models;
using OmniKami.Windows;

namespace OmniKami.App.Views;

public partial class MainWindow : Window
{
    private readonly Gamepad _pad = new();
    private readonly DispatcherTimer _padTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    /// <summary>Null means "start at the top".</summary>
    private Point? _lastFocus, _libraryFocus;

    public MainWindow()
    {
        InitializeComponent();
        _padTimer.Tick += (_, _) => { foreach (var button in _pad.Poll()) Press(button); };
        // The gamepad belongs to the game unless this window is in front.
        Activated += (_, _) => { _pad.Reset(); _padTimer.Start(); Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Background); };
        Deactivated += (_, _) => _padTimer.Stop();
        AddHandler(KeyDownEvent, Shortcuts, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, (_, e) => { if (e.Source is Visual v) _lastFocus = Center(v); }, RoutingStrategies.Bubble, handledEventsToo: true);
        // Lists are rebuilt after each action. Never leave the gamepad without a place to be.
        LayoutUpdated += (_, _) => KeepFocus();
    }

    /// <summary>Looks for games every two seconds, away from the thread of the screen.</summary>
    public void Watch(GameHub hub)
    {
        var stop = new CancellationTokenSource();
        Closing += (_, _) => stop.Cancel();
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
            try { do hub.Tick(); while (await timer.WaitForNextTickAsync(stop.Token)); }
            catch (OperationCanceledException) { }
        });
    }

    internal void Press(Pad button)
    {
        KeepFocus();
        switch (button)
        {
            case Pad.LB: MoveTab(-1); return;
            case Pad.RB: MoveTab(1); return;
            case Pad.B: Model?.Back(); return;
        }
        // On a list the choice is already made by being there: A goes on to what can be done with it.
        if (button == Pad.A && FocusManager?.GetFocusedElement() is ListBoxItem)
        {
            this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("main") && b.IsEffectivelyVisible)?.Focus(NavigationMethod.Directional);
            return;
        }
        // Everything else becomes the same key a keyboard would send, so there is only one way in.
        Key? key = button switch { Pad.Up => Key.Up, Pad.Down => Key.Down, Pad.Left => Key.Left, Pad.Right => Key.Right, Pad.A => Key.Enter, _ => null };
        if (key is not { } k) return;
        var target = FocusManager?.GetFocusedElement() as Interactive ?? this;
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = k, Source = target });
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = k, Source = target });
    }

    private MainModel? Model => DataContext as MainModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is not { } model) return;
        // A game starts at the top; the library, at the game you come from.
        model.PropertyChanging += (_, c) => { if (c.PropertyName == nameof(MainModel.Screen) && model.Screen is LibraryModel) _libraryFocus = _lastFocus; };
        model.PropertyChanged += (_, c) => { if (c.PropertyName == nameof(MainModel.Screen)) _lastFocus = model.Screen is LibraryModel ? _libraryFocus : null; };
    }

    private void Shortcuts(object? sender, KeyEventArgs e)
    {
        bool writing = FocusManager?.GetFocusedElement() is TextBox;
        if (e.Key == Key.Escape) e.Handled = Model?.Back() == true;
        else if (writing && e.Key is Key.Up or Key.Down) { } // XY navigation takes it out of the box
        else if (!writing && e.Key is Key.Q or Key.PageUp) { MoveTab(-1); e.Handled = true; }
        else if (!writing && e.Key is Key.E or Key.PageDown) { MoveTab(1); e.Handled = true; }
    }

    private void MoveTab(int by) { _lastFocus = null; Model?.MoveTab(by); }

    private void KeepFocus()
    {
        if (FocusManager?.GetFocusedElement() is Visual { IsEffectivelyVisible: true } and InputElement { IsEffectivelyEnabled: true } and not Window) return;
        var nearest = this.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or ListBoxItem or TextBox && c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && c.Bounds.Width > 0)
            .Where(c => c is not Button { TemplatedParent: not null }) // parts of scroll bars and the like
            .OrderBy(c => _lastFocus is { } last ? Distance(Center(c), last) : Top(c)).ThenBy(c => Center(c).X).FirstOrDefault();
        nearest?.Focus(NavigationMethod.Directional);
    }

    private Point Center(Visual v) => v.TranslatePoint(new(v.Bounds.Width / 2, v.Bounds.Height / 2), this) ?? default;
    // The tabs are at the top of everything, but nobody comes to press them.
    private double Top(Control c) => c is Button { Tag: string } ? double.MaxValue : Math.Round(Center(c).Y / 20);
    private static double Distance(Point a, Point b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
}
