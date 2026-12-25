using Microsoft.Win32;

namespace SoraKami.Windows;

/// <summary>What a program has been opened for, when it was through a link.</summary>
public enum Linked { No, Panel, Nothing }

/// <summary>
/// A link that opens the panel, for Game Bar, which can do nothing else to a program. Any page or program can use it too, so that one
/// address is all there is: it takes nothing with it, and anything that is not exactly it does nothing.
/// </summary>
public static class PanelLink
{
    public const string Address = "sorakami:panel";
    private const string Scheme = "sorakami", Classes = @"Software\Classes", Command = Scheme + @"\shell\open\command";
    private static string Me => Environment.ProcessPath!;

    /// <summary>Asked before anything else is made of them: whoever writes the link may have put orders of ours after it.</summary>
    public static Linked Read(IReadOnlyList<string> arguments) =>
        !arguments.Any(a => a.TrimStart().StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase)) ? Linked.No : arguments is [Address] ? Linked.Panel : Linked.Nothing;

    /// <summary>It opens this copy.</summary>
    public static bool Get() { using var classes = Registry.CurrentUser.OpenSubKey(Classes); return Opens(classes) == Line(Me); }
    public static void Set(bool on) { using var classes = Registry.CurrentUser.CreateSubKey(Classes); Put(classes, Me, on); }

    /// <summary>The player may have moved the program, or have another version: the one that is open is the one that counts.</summary>
    public static void Follow()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(Classes);
        if (Opens(classes) is { } line && line != Line(Me)) Set(true);
    }

    internal static string? Opens(RegistryKey? classes) { using var command = classes?.OpenSubKey(Command); return command?.GetValue(null) as string; }

    internal static void Put(RegistryKey classes, string exe, bool on)
    {
        if (!on) { classes.DeleteSubKeyTree(Scheme, throwOnMissingSubKey: false); return; }
        using RegistryKey scheme = classes.CreateSubKey(Scheme), command = classes.CreateSubKey(Command);
        scheme.SetValue(null, "URL:SoraKami");
        scheme.SetValue("URL Protocol", ""); // without it Windows does not take it for a link
        command.SetValue(null, Line(exe));
    }

    internal static string Line(string exe) => $"\"{exe}\" \"%1\"";
}
