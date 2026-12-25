using Microsoft.Gaming.XboxGameBar;
using System.Diagnostics.CodeAnalysis;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using WinRT;

namespace SoraKami.Widget;

/// <summary>A button for Game Bar that opens the panel. Everything else is done by SoraKami itself.</summary>
internal sealed partial class App : Application
{
    private XboxGameBarWidget? _widget; // Game Bar lets go of the widget if nobody holds this

    private static void Main()
    {
        ComWrappersSupport.InitializeComWrappers();
        Start(_ => new App());
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args) => Show(new Frame(), "Ábreme con el botón Xbox: estoy en la lista de widgets.");

    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(XboxGameBarWidgetActivatedEventArgs))]
    protected override void OnActivated(IActivatedEventArgs args)
    {
        if (args is not IProtocolActivatedEventArgs { Uri.Scheme: "ms-gamebarwidget" }) return;
        var frame = new Frame();
        try
        {
            var game = args as XboxGameBarWidgetActivatedEventArgs ?? XboxGameBarWidgetActivatedEventArgs.FromAbi(((IWinRTObject)args).NativeObject.ThisPtr);
            if (!game.IsLaunchActivation) return; // it is already there
            Window.Current.Content = frame;
            _widget = new XboxGameBarWidget(game, Window.Current.CoreWindow, frame);
            frame.RequestedTheme = _widget.RequestedTheme;
            Show(frame, "Abre SoraKami encima del juego.");
        }
        catch (Exception e) { Show(frame, $"Game Bar me ha abierto, pero no nos entendemos.\nDetalle técnico: {e.GetType().Name}: {e.Message}"); }
    }

    private const string NotThere = "No he podido abrirlo. Abre SoraKami en el escritorio, entra en «Ajustes» y pon «Abrirme desde Game Bar: sí».";

    private void Show(Frame frame, string text)
    {
        var told = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 18 };
        var button = new Button { Content = "Abrir SoraKami", FontSize = 18, HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = _widget is not null };
        button.Click += async (_, _) =>
        {
            string how;
            try { how = await _widget!.LaunchUriAsync(new Uri("sorakami:panel")) ? "Abriendo SoraKami…" : NotThere; }
            catch (Exception e) { how = $"{NotThere}\nDetalle técnico: {e.GetType().Name}: {e.Message}"; }
            await told.Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () => told.Text = how);
        };
        frame.Content = new StackPanel { Padding = new Thickness(20), Spacing = 16, Children = { told, button } };
        Window.Current.Content = frame;
        Window.Current.Activate();
    }
}
