using OmniKami.Games;

namespace OmniKami.App;

/// <summary>Turns what can go wrong with files, Windows and the driver into something the player can act on.</summary>
public static class Trouble
{
    public static bool Expected(Exception e) =>
        e is PlayerException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Security.SecurityException;

    public static string Text(Exception e) => e switch
    {
        PlayerException => e.Message,
        UnauthorizedAccessException or System.Security.SecurityException => $"Windows no me deja hacerlo. Detalle técnico: {e.Message}",
        IOException => $"No he podido leer o guardar un fichero. Quizá lo usa otro programa o el disco está lleno. Detalle técnico: {e.Message}",
        _ => $"Algo ha fallado. Detalle técnico: {e.Message}",
    };
}
