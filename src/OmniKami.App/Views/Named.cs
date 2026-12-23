using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace OmniKami.App.Views;

/// <summary>Some words with the Japanese for them, which is decoration: everything is said in the other words too.</summary>
public sealed class Named : StackPanel
{
    private readonly TextBlock _seal = new() { VerticalAlignment = VerticalAlignment.Center }, _text = new() { VerticalAlignment = VerticalAlignment.Center };

    public Named()
    {
        (Orientation, Spacing) = (Orientation.Horizontal, 9);
        AutomationProperties.SetAccessibilityView(_seal, AccessibilityView.Raw);
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        // A heading has it on a stamp; a button, as it is.
        if (Classes.Contains("title"))
        {
            _text.Classes.Add("title");
            Children.Add(new Border { Classes = { "seal" }, Child = _seal });
        }
        else { _seal.Classes.Add("kanji"); Children.Add(_seal); }
        Children.Add(_text);
    }

    public string? Seal { get => _seal.Text; set => _seal.Text = value; }
    public string? Text { get => _text.Text; set => _text.Text = value; }
}
