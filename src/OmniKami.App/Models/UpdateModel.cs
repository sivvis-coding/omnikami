using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OmniKami.Updates;

namespace OmniKami.App.Models;

/// <summary>Says that there is a newer OmniKami, and changes to it when the player wants.</summary>
/// <param name="giveWay">Ends this one and has the new one, which it is given, take its place.</param>
public sealed partial class UpdateModel(GameHub hub, Action<Action> onScreen, Action<string> giveWay, TimeProvider? clock = null) : ObservableObject
{
    private static readonly TimeSpan Often = TimeSpan.FromHours(6), Soon = TimeSpan.FromMinutes(1);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTimeOffset _next;
    private Update? _update;
    private string? _ready;

    /// <summary>Empty when there is nothing newer.</summary>
    [ObservableProperty] public partial string Text { get; private set; } = "";
    [ObservableProperty] public partial bool Busy { get; private set; }
    [ObservableProperty] public partial int Percent { get; private set; }

    /// <summary>Only now and then. Without a connection nothing is said: the player has not asked.</summary>
    public async Task Look()
    {
        var now = _clock.GetUtcNow();
        if (Busy || _ready is not null || now < _next) return;
        _next = now + Soon;
        try
        {
            if (await hub.Handheld.Updates.Look() is { } update && !Busy)
                (_update, Text) = (update, $"Hay una versión nueva de OmniKami, la {update.Version}. Tienes la {Facts.Version}.");
            _next = now + Often;
        }
        catch (UpdateException) { }
    }

    /// <summary>It has been tried, and this is still the version before.</summary>
    public void Failed() => hub.Tell("No he podido cambiar de versión, así que sigues con la que tenías. Prueba otra vez.");

    [RelayCommand]
    private async Task Install()
    {
        if (_update is not { } update || Busy) return;
        if (hub.Active is not null) { Text = "Cierra antes el juego: OmniKami se cierra un momento para cambiar de versión."; return; }
        if (_ready is null)
        {
            (Busy, Percent, Text) = (true, 0, $"Bajando la versión {update.Version}…");
            try
            {
                _ready = await hub.Handheld.Updates.Prepare(update, part => onScreen(() =>
                {
                    Percent = (int)(part * 100);
                    if (part >= 1) Text = "Comprobando que funciona aquí…";
                }));
            }
            catch (UpdateException e) { Text = e.Message; return; }
            finally { Busy = false; }
            // One may have been opened meanwhile.
            if (hub.Active is not null) { Text = $"La versión {update.Version} está lista. Pulsa «Actualizar» cuando acabes de jugar."; return; }
        }
        try { giveWay(_ready); }
        catch (Win32Exception e) { (_ready, Text) = (null, $"No he podido abrir la versión nueva. Prueba otra vez. Detalle técnico: {e.Message}"); }
    }
}
