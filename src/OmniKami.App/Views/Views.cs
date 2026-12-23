using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using OmniKami.App.Models;
using OmniKami.Trophies;

namespace OmniKami.App.Views;

public partial class LibraryView : UserControl { public LibraryView() => InitializeComponent(); }
public partial class FpsPanel : UserControl { public FpsPanel() => InitializeComponent(); }
public partial class PerformanceView : UserControl { public PerformanceView() => InitializeComponent(); }
public partial class ModsView : UserControl { public ModsView() => InitializeComponent(); }
public partial class TrophiesView : UserControl { public TrophiesView() => InitializeComponent(); }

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
