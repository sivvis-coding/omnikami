using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>A window that can be used with nothing but a gamepad.</summary>
public abstract class PadWindow : Window
{
    private readonly Gamepad _pad = new();
    private readonly DispatcherTimer _padTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    /// <summary>Null means "start at the top".</summary>
    protected Point? LastFocus { get; set; }
    private ScrollViewer? _page; // the one that was on, if it was on any
    private (object?, object?) _there; // what A would press
    private TimeSpan? _changed; // when that became another thing by itself, and not because the player went to it

    /// <summary>Two quick presses are one decision: the second must not fall on what the first has put there.</summary>
    internal static readonly TimeSpan Blink = TimeSpan.FromSeconds(.4);

    /// <returns>False if there is nowhere to go now.</returns>
    protected abstract bool ChangeTab(int by);
    /// <summary>False if there is nowhere to go back to.</summary>
    protected abstract bool Back();
    /// <summary>What Y is for: the player wants to say something.</summary>
    protected abstract void Talk();
    /// <summary>What X is for: the player wants to play.</summary>
    protected virtual void Play() { }
    /// <summary>What is pressed now is to choose it.</summary>
    protected virtual bool Deaf => false;

    static PadWindow()
    {
        static void WithHalo(Control _, RequestBringIntoViewEventArgs e) => e.TargetRect = e.TargetRect.Inflate(16);
        RequestBringIntoViewEvent.AddClassHandler<Button>(WithHalo);
        RequestBringIntoViewEvent.AddClassHandler<TextBox>(WithHalo);
    }

    protected PadWindow()
    {
        _padTimer.Tick += (_, _) =>
        {
            Tick(_pad.Poll());
            if (_pad.Scroll != 0) Scroll(_pad.Scroll * 18);
        };
        // The gamepad belongs to the game unless this window is in front.
        Activated += (_, _) => { _pad.Reset(); _padTimer.Start(); Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Background); };
        Deactivated += (_, _) => _padTimer.Stop();
        AddHandler(KeyDownEvent, Shortcuts, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, (_, e) => { if (e.Source is Visual v) (LastFocus, _page) = (Center(v), Page(v)); }, RoutingStrategies.Bubble, handledEventsToo: true);
        // A long message at the bottom takes its place from the page, and what was chosen may be right there.
        AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) => { if (e.ViewportDelta.Y < 0) Dispatcher.UIThread.Post(() => (FocusManager?.GetFocusedElement() as Control)?.BringIntoView()); });
        // Lists are rebuilt after each action. Never leave the gamepad without a place to be.
        LayoutUpdated += (_, _) => KeepFocus();
    }

    internal Func<TimeSpan> Clock { get; set; } = () => Stopwatch.GetElapsedTime(0);

    internal void Tick(params IEnumerable<Pad> pressed)
    {
        var now = Clock();
        (object?, object?) There() => FocusManager?.GetFocusedElement() is var here ? (here, (here as ContentControl)?.Content) : default;
        void Look() { if (There() is var there && !Equals(there, _there)) (_there, _changed) = (there, now); }
        Look();
        foreach (var button in pressed)
        {
            if (button == Pad.A && now - _changed < Blink) continue;
            Press(button);
            if (button == Pad.A) Look(); else (_there, _changed) = (There(), null);
        }
    }

    internal void Press(Pad button)
    {
        if (Deaf) return;
        KeepFocus();
        switch (button)
        {
            case Pad.LB: MoveTab(-1); return;
            case Pad.RB: MoveTab(1); return;
            case Pad.B: Back(); return;
            // On the keyboard that Windows puts on the screen, these two are the space and the one that deletes.
            case Pad.Y: if (!Writing) Talk(); return;
            case Pad.X: if (!Writing) Play(); return;
        }
        // On a list the choice is already made by being there: A goes on to what can be done with it.
        if (button == Pad.A && FocusManager?.GetFocusedElement() is ListBoxItem chosen)
        {
            chosen.FindAncestorOfType<UserControl>()?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("main") && b.IsEffectivelyVisible)?.Focus(NavigationMethod.Directional);
            return;
        }
        // Everything else becomes the same key a keyboard would send, so there is only one way in.
        Key? key = button switch { Pad.Up => Key.Up, Pad.Down => Key.Down, Pad.Left => Key.Left, Pad.Right => Key.Right, Pad.A => Key.Enter, _ => null };
        if (key is not { } k) return;
        var target = FocusManager?.GetFocusedElement() as Interactive ?? this;
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = k, Source = target });
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = k, Source = target });
    }

    /// <summary>What the right stick does: moves what does not fit, there where the gamepad is or, if that is all in sight, in the biggest place.</summary>
    internal void Scroll(double by)
    {
        static bool Moves(ScrollViewer s) => s.IsEffectivelyVisible && s.Extent.Height > s.Viewport.Height + 1;
        var place = (FocusManager?.GetFocusedElement() as Visual)?.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault(Moves)
            ?? this.GetVisualDescendants().OfType<ScrollViewer>().Where(Moves).MaxBy(s => s.Bounds.Width * s.Bounds.Height);
        if (place is not null) place.Offset += new Vector(0, by);
    }

    private bool Writing => FocusManager?.GetFocusedElement() is TextBox { IsReadOnly: false };

    private void Shortcuts(object? sender, KeyEventArgs e)
    {
        if (Deaf) { e.Handled = true; return; }
        bool writing = Writing;
        if (e.Key == Key.Escape) e.Handled = Back();
        else if (!writing && e.Key is Key.Q or Key.PageUp) { MoveTab(-1); e.Handled = true; }
        else if (!writing && e.Key is Key.E or Key.PageDown) { MoveTab(1); e.Handled = true; }
        else if (!writing && e.Key is Key.Y) { Talk(); e.Handled = true; }
        else if (!writing && e.Key is Key.X) { Play(); e.Handled = true; }
    }

    private void MoveTab(int by)
    {
        if (ChangeTab(by)) StartOver();
    }

    /// <summary>What is on the screen is for something else now, even if there are buttons that are still there.</summary>
    public void StartOver()
    {
        LastFocus = null;
        FocusManager?.Focus(null);
        Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Background); // even if nothing has moved
    }

    private void KeepFocus()
    {
        if (FocusManager?.GetFocusedElement() is InputElement { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } and not Window and var here)
        {
            (LastFocus, _page) = (Center(here), Page(here)); // it may have moved
            return;
        }
        var nearest = this.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or ListBoxItem or TextBox && c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && c.Bounds.Width > 0)
            .Where(c => c is not Button { TemplatedParent: not null }) // parts of scroll bars and the like
            .OrderBy(c => LastFocus is not null && _page is not null && Page(c) != _page) // the tabs may be closer than what is left on it
            .ThenBy(c => LastFocus is { } last ? Distance(Center(c), last) : Top(c)).ThenBy(c => Center(c).X).FirstOrDefault();
        nearest?.Focus(NavigationMethod.Directional);
    }

    private static ScrollViewer? Page(Visual v) => v.GetVisualAncestors().OfType<ScrollViewer>().LastOrDefault();
    private Point Center(Visual v) => v.TranslatePoint(new(v.Bounds.Width / 2, v.Bounds.Height / 2), this) ?? default;
    // The tabs are at the top of everything, but nobody comes to press them.
    private double Top(Control c) => c.GetVisualAncestors().OfType<Control>().Any(a => a.Classes.Contains("tabs")) ? double.MaxValue : Math.Round(Center(c).Y / 20);
    private static double Distance(Point a, Point b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
}
