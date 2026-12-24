using Microsoft.Win32;

namespace SoraKami.Windows;

public static class Taskbar
{
    /// <summary>It can be dark with light windows: Windows has a setting for each.</summary>
    public static bool IsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is 1;
    }
}
