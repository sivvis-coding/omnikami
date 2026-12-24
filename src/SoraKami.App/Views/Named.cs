using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace SoraKami.App.Views;

/// <summary>Some words with one of the icons of Windows, which is decoration: everything is said in the words too.</summary>
public sealed class Named : StackPanel
{
    private readonly TextBlock _icon = new() { Classes = { "icon" }, VerticalAlignment = VerticalAlignment.Center }, _text = new() { VerticalAlignment = VerticalAlignment.Center };

    public Named()
    {
        (Orientation, Spacing) = (Orientation.Horizontal, 9);
        AutomationProperties.SetAccessibilityView(_icon, AccessibilityView.Raw);
        Children.AddRange([_icon, _text]);
    }

    public string? Icon { get => _icon.Text; set => _icon.Text = value; }
    public string? Text { get => _text.Text; set => _text.Text = value; }
}
