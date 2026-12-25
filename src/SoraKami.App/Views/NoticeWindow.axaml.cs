using Avalonia;
using Avalonia.Controls;

namespace SoraKami.App.Views;

/// <summary>Says something in a corner for a while and goes away. The controls stay where they are: it is never in front to be used.</summary>
public partial class NoticeWindow : Window
{
    public NoticeWindow() : this("") { }

    public NoticeWindow(string words, TimeSpan? stays = null)
    {
        InitializeComponent();
        Words.Text = words;
        Opened += async (_, _) =>
        {
            if ((Screens.ScreenFromVisual(this) ?? Screens.Primary) is { } screen)
            {
                int gap = (int)(24 * screen.Scaling);
                Position = new PixelPoint(screen.Bounds.Right - (int)Math.Ceiling(Width * screen.Scaling) - gap, screen.Bounds.Y + gap);
            }
            await Task.Delay(stays ?? TimeSpan.FromSeconds(10));
            Close();
        };
    }
}
