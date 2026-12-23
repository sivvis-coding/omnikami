using OmniKami.Mods;
using OmniKami.Performance;
using OmniKami.Performance.Settings;

namespace OmniKami.App;

/// <summary>Turns what can go wrong with files and the driver into something the player can act on.</summary>
public static class Trouble
{
    public static bool Expected(Exception e) => e is SettingsException or DriverException or ModException or IOException or UnauthorizedAccessException;

    public static string Text(Exception e) => e switch
    {
        SettingsException or DriverException or ModException => e.Message,
        UnauthorizedAccessException => $"Windows no me deja tocar ese fichero. Detalle técnico: {e.Message}",
        IOException => $"No he podido leer o guardar un fichero. Quizá lo usa otro programa o el disco está lleno. Detalle técnico: {e.Message}",
        _ => $"Algo ha fallado. Detalle técnico: {e.Message}",
    };
}
