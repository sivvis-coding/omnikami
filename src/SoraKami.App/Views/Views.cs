using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Trophies;

namespace SoraKami.App.Views;

public partial class LibraryView : UserControl { public LibraryView() => InitializeComponent(); }
public partial class FpsPanel : UserControl { public FpsPanel() => InitializeComponent(); }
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
            var buttons = card is null ? [SearchButton, AllOnNexus] : Cards.ContainerFromItem(card)?.GetVisualDescendants().OfType<Button>() ?? [];
            buttons.FirstOrDefault(b => b.IsEffectivelyVisible)?.Focus(NavigationMethod.Directional);
        };
        // Whoever has asked for more goes on from the first of them, and not from a button that is now far below.
        if (DataContext is ModsModel { Nexus: var nexus }) nexus.Added += first =>
        {
            if (!MoreOnNexus.IsFocused) return;
            UpdateLayout();
            OnNexus.ContainerFromIndex(first)?.GetVisualDescendants().OfType<Button>().FirstOrDefault()?.Focus(NavigationMethod.Directional);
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

/// <summary>Small questions for the views.</summary>
public static class Is
{
    public static readonly IValueConverter Zero = Same(0), One = Same(1), Two = Same(2);
    public static readonly IValueConverter Missing = Same(TrophyFilter.Missing), All = Same(TrophyFilter.All), Done = Same(TrophyFilter.Done),
        Counters = Same(TrophyFilter.Counters), Hidden = Same(TrophyFilter.Hidden);

    private static FuncValueConverter<T, bool> Same<T>(T what) => new(v => Equals(v, what));
}
