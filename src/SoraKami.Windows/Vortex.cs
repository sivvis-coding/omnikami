using System.Security;
using Microsoft.Win32;

namespace SoraKami.Windows;

/// <summary>Another mod manager, the one of Nexus. What it has put in a game has to be taken out with it, or it would put it back.</summary>
public static class Vortex
{
    private const string Id = "57979c68-f490-55b8-8fed-8b017a5af2fe"; // what its installer calls it, whatever the version

    /// <summary>When it cannot be told it says that it is, so that nothing is touched.</summary>
    public static bool IsHere()
    {
        try
        {
            return new[] { "HKEY_LOCAL_MACHINE", "HKEY_CURRENT_USER" }.SelectMany(who => new[]
                {
                    Registry.GetValue($@"{who}\Software\{Id}", "InstallLocation", null) as string,
                    FolderOf(Registry.GetValue($@"{who}\Software\Microsoft\Windows\CurrentVersion\Uninstall\{Id}", "UninstallString", null) as string),
                })
                .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Black Tree Gaming Ltd", "Vortex"))
                .Any(folder => folder is not null && File.Exists(Path.Combine(folder, "Vortex.exe")));
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return true; }
    }

    /// <param name="command">The one that uninstalls it, with or without quotes and with something after it.</param>
    internal static string? FolderOf(string? command) => command?.TrimStart('"').Split('"')[0] is { } file && file.LastIndexOf('\\') is > 0 and var end ? file[..end] : null;
}
