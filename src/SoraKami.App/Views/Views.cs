using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Trophies;

namespace SoraKami.App.Views;

public partial class LibraryView : UserControl { public LibraryView() => InitializeComponent(); }
public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        // The other one may be nearer to what was pressed, and pressing twice must not say it.
        AgeQuestion.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && AgeQuestion.IsVisible) Dispatcher.UIThread.Post(() => NotNowButton.Focus(NavigationMethod.Directional)); };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is SettingsModel model) model.Copied = async () =>
        {
            try { return TopLevel.GetTopLevel(this)?.Clipboard is { } copied ? await copied.TryGetTextAsync() : null; }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or TimeoutException) { return null; } // another program has it now
        };
    }
}
public partial class FpsPanel : UserControl { public FpsPanel() => InitializeComponent(); }
public partial class GraphicsPanel : UserControl { public GraphicsPanel() => InitializeComponent(); }
public partial class PerformanceView : UserControl { public PerformanceView() => InitializeComponent(); }
public partial class TrophiesView : UserControl { public TrophiesView() => InitializeComponent(); }

public partial class ModsView : UserControl
{
    public ModsView()
    {
        InitializeComponent();
        // What they find goes above them, and would push out of sight the one that is chosen.
        Looking.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty && Looking.IsKeyboardFocusWithin) Dispatcher.UIThread.Post(() => (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control)?.BringIntoView());
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // Until it has looked there is only the button to look again. Whoever is still on it did not choose it.
        if (DataContext is ModsModel model) model.PropertyChanged += (_, c) =>
        {
            if (c.PropertyName == nameof(model.Ready) && LookButton.IsFocused) (TopLevel.GetTopLevel(this) as PadWindow)?.StartOver();
        };
        if (DataContext is ModsModel mods) mods.Chosen += card =>
        {
            UpdateLayout();
            // One that is not recommended is for looking on Nexus, which has its own place to start.
            if (card is not null) (Cards.ContainerFromItem(card) ?? OtherCards.ContainerFromItem(card)).GoTo();
        };
        if (DataContext is ModsModel { Nexus: var nexus }) nexus.Went += _ =>
        {
            if (nexus.IsOpen) return;
            UpdateLayout();
            ToNexus.GoTo();
        };
    }
}

public partial class NexusView : UserControl
{
    public NexusView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not NexusModel nexus) return;
        nexus.Went += from =>
        {
            if (!nexus.IsOpen) return;
            UpdateLayout();
            if (nexus.Mod is null) { if (from is null) (nexus.Text.Length > 0 && nexus.Found.Count == 0 ? SearchButton : LikedButton).GoTo(); else List.ContainerFromItem(from).GoTo(); }
            // What can be downloaded takes a moment to come. By then they may have gone to something else.
            else if (nexus.Files.Count == 0) { OnePage.Offset = default; PageButton.GoTo(); }
            else if (PageButton.IsFocused) FileList.ContainerFromIndex(0).GoTo();
        };
        // Whoever has asked for more goes on from the first of them, and not from a button that is now far below.
        nexus.Added += first =>
        {
            if (!MoreButton.IsFocused) return;
            UpdateLayout();
            List.ContainerFromIndex(first).GoTo();
        };
    }

    // Not a KeyBinding: those only hear a real keyboard, and this has to hear the gamepad too.
    private void SearchWithEnter(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || (sender as Control)?.DataContext is not NexusModel nexus) return;
        nexus.SearchCommand.Execute(null);
        e.Handled = true;
    }
}

public partial class ListenView : UserControl
{
    public ListenView()
    {
        InitializeComponent();
        // Each question starts on what most players will answer.
        FirstButton.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && FirstButton.IsEffectivelyVisible) FirstButton.Focus(NavigationMethod.Directional); };
    }
}

public partial class AssistantView : UserControl
{
    public AssistantView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // Each screen starts on its main button. Otherwise, pressing "start again" twice would turn it all off.
        if (DataContext is AssistantModel model) model.PropertyChanged += (_, c) =>
        {
            if (IsEffectivelyVisible && (c.PropertyName == nameof(model.Title) || c.PropertyName == nameof(model.Left) && model.Left is null)) MainButton.Focus(NavigationMethod.Directional);
        };
    }
}

public partial class ReportsView : UserControl
{
    public ReportsView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not ReportsModel model) return;
        // A question starts on "no": pressing twice by mistake publishes nothing. To choose another one, on the list. And it all ends on
        // the button that asks before doing anything.
        model.PropertyChanged += (_, c) =>
        {
            if (c.PropertyName != nameof(ReportsModel.Doing)) return;
            var start = model.Doing switch
            {
                Doing.Publishing or Doing.Deleting => NoButton,
                Doing.Joining => List.ContainerFromItem(model.Selected!),
                Doing.Nothing when !List.IsKeyboardFocusWithin => PublishButton,
                _ => null,
            };
            start?.Focus(NavigationMethod.Directional);
        };
    }
}

public partial class GameView : UserControl
{
    public GameView() => InitializeComponent();
    private void Go(object? sender, RoutedEventArgs e) => ((GameModel)DataContext!).Tab = int.Parse((string)((Button)sender!).Tag!);
}

internal static class Going
{
    /// <summary>The gamepad goes on from here: the button itself, or the first one inside. If it is not on the screen, it stays where it is.</summary>
    public static void GoTo(this Control? place)
    {
        var button = place as Button ?? place?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible);
        if (button is { IsEffectivelyVisible: true }) button.Focus(NavigationMethod.Directional);
    }
}

/// <summary>Small questions for the views.</summary>
public static class Is
{
    public static readonly IValueConverter Zero = Same(0), One = Same(1), Two = Same(2);
    public static readonly IValueConverter Missing = Same(TrophyFilter.Missing), All = Same(TrophyFilter.All), Done = Same(TrophyFilter.Done),
        Counters = Same(TrophyFilter.Counters), Hidden = Same(TrophyFilter.Hidden);

    private static FuncValueConverter<T, bool> Same<T>(T what) => new(v => Equals(v, what));
}
