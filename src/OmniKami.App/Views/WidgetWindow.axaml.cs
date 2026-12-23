using Avalonia;
using Avalonia.Controls;
using OmniKami.App.Models;
using OmniKami.Windows;

namespace OmniKami.App.Views;

/// <summary>The panel that comes out on the right, over the game.</summary>
public partial class WidgetWindow : PadWindow
{
    private nint _game;

    public WidgetWindow()
    {
        InitializeComponent();
        Deactivated += (_, _) => Model?.Away();
    }

    private WidgetModel? Model => DataContext as WidgetModel;
    protected override void ChangeTab(int by) => Model?.MoveTab(by);
    protected override bool Back() { if (Model?.Back() != true) Leave(); return true; }
    protected override void Talk() => Model?.NoteCommand.Execute(null);

    public void Toggle() { if (IsVisible) Leave(); else Come(); }

    private void Come()
    {
        if (OperatingSystem.IsWindows()) _game = FrontWindow.Current();
        Model?.Appear();
        LastFocus = null;
        if ((Screens.ScreenFromVisual(this) ?? Screens.Primary) is { } screen)
        {
            Height = screen.Bounds.Height / screen.Scaling;
            Position = new PixelPoint(screen.Bounds.Right - (int)Math.Ceiling(Width * screen.Scaling), screen.Bounds.Y);
        }
        Show();
        Activate();
        if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { } me) FrontWindow.Take(me.Handle);
    }

    /// <summary>Goes away and gives the controls back to the game.</summary>
    public void Leave()
    {
        if (!IsVisible) return;
        Hide();
        Model?.Disappear();
        if (OperatingSystem.IsWindows()) FrontWindow.GiveBack(_game);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Alt+F4 puts it away; it only ends with the app.
        if (e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic) { e.Cancel = true; Leave(); }
        base.OnClosing(e);
    }
}
