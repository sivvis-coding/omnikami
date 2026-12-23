using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace OmniKami.App.Views;

/// <summary>A heading with its Japanese seal, which is decoration: everything is said in the other words too.</summary>
public sealed class Heading : StackPanel
{
    private readonly TextBlock _seal = new(), _text = new() { Classes = { "title" }, VerticalAlignment = VerticalAlignment.Center };

    public Heading()
    {
        (Orientation, Spacing) = (Orientation.Horizontal, 12);
        AutomationProperties.SetAccessibilityView(_seal, AccessibilityView.Raw);
        Children.Add(new Border { Classes = { "seal" }, Child = _seal });
        Children.Add(_text);
    }

    public string? Seal { get => _seal.Text; set => _seal.Text = value; }
    public string? Text { get => _text.Text; set => _text.Text = value; }
}
