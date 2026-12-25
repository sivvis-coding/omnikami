using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Views;

public partial class MainWindow : PadWindow
{
    private Point? _libraryFocus;

    public MainWindow()
    {
        InitializeComponent();
        // The screen can be smaller than this if everything on it is enlarged.
        if (Screens.Primary is { } screen)
            (Width, Height) = (Math.Min(Width, screen.WorkingArea.Width / screen.Scaling), Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - TitleHeight));
        Opened += (_, _) => PaintTitle();
        Deactivated += (_, _) => Model?.Away();
        ActualThemeVariantChanged += (_, _) => PaintTitle();
    }

    private const int TitleHeight = 34;
    private void PaintTitle()
    {
        if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { } me) FrontWindow.PaintTitle(me.Handle, Of("Ground"), Of("Text"));
        uint Of(string name) => ((ISolidColorBrush)this.FindResource(ActualThemeVariant, name)!).Color.ToUInt32() & 0xFFFFFF;
    }

    private MainModel? Model => DataContext as MainModel;
    protected override bool ChangeTab(int by) => Model?.MoveTab(by) == true;
    protected override bool Back() => Model?.Back() == true;
    protected override void Talk() => Model?.Talk();
    protected override bool Deaf => Model?.Settings.Learning is not null;
    protected override void Play() => Model?.Play((FocusManager?.GetFocusedElement() as Control)?.DataContext as GameTile);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsVisibleProperty || Model is not { } model) return;
        model.Shown = IsVisible;
        if (IsVisible) _ = model.Library.Update.Look();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is not { } model) return;
        // A game starts at the top; the library, at the game you come from.
        model.PropertyChanging += (_, c) => { if (c.PropertyName == nameof(MainModel.Screen) && model.Screen is LibraryModel) _libraryFocus = LastFocus; };
        model.PropertyChanged += (_, c) => { if (c.PropertyName == nameof(MainModel.Screen)) LastFocus = model.Screen is LibraryModel ? _libraryFocus : null; };
    }
}
