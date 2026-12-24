using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using Microsoft.Win32;

namespace SoraKami.Windows;

/// <summary>
/// Has Windows open SoraKami out of sight when the player signs in, as any other program that does. In Xbox mode those wait until the
/// player goes to the desktop, unless they choose another thing for each in the settings of Windows: only they can.
/// </summary>
public static class StartWithWindows
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Said = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", Background = "--background";
    // It was called OmniKami before, and until v0.1.14 it started with a scheduled task: that list does not have those.
    private static readonly string[] Names = ["SoraKami", "OmniKami"];
    private static string Me => Environment.ProcessPath!;

    /// <summary>Of this copy: one that was opened from another folder does not count.</summary>
    public static bool Get()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(Run), said = Registry.CurrentUser.OpenSubKey(Said);
        return IsIn(key, said, Me) || Names.Any(n => string.Equals(TaskOpens(n), Me, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>To take out the task of an older version, Windows may ask the player to confirm it. What came of it is what <see cref="Get"/> says next.</summary>
    public static async Task Set(bool on)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(Run), said = Registry.CurrentUser.CreateSubKey(Said);
        Put(key, said, Me, on);
        // With both, the second one to start leaves without a word, so to turn it on there is nothing to ask.
        if (!on) foreach (var name in Names.Where(n => TaskOpens(n) is not null)) await Ask(Remove(name));
    }

    /// <param name="said">What the player has chosen for each one on the list of Windows.</param>
    internal static bool IsIn(RegistryKey? run, RegistryKey? said, string exe) =>
        Names.Any(n => string.Equals(run?.GetValue(n) as string, Line(exe), StringComparison.OrdinalIgnoreCase) && !IsOff(said, n));
    internal static void Put(RegistryKey run, RegistryKey said, string exe, bool on)
    {
        foreach (var name in Names) run.DeleteValue(name, throwOnMissingValue: false);
        if (!on) return;
        run.SetValue(Names[0], Line(exe));
        if (IsOff(said, Names[0])) said.DeleteValue(Names[0]); // the player has just said otherwise here. Any other choice is theirs
    }
    /// <summary>Windows leaves the entry where it is and notes it here, with an odd number.</summary>
    private static bool IsOff(RegistryKey? said, string name) => said?.GetValue(name) is byte[] { Length: > 0 } note && note[0] % 2 == 1;

    /// <summary>The list of Windows with the programs that start with it, where the player says which ones do it in Xbox mode too.</summary>
    public static void ShowList() => Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();

    /// <summary>First as the player: whether that is enough depends on the machine.</summary>
    private static async Task<bool> Ask(string command) => await PowerShell.Run(command, false) || await PowerShell.Run(command, true);

    private static string Line(string exe) => $"\"{exe}\" {Background}";

    internal static string Remove(string name) => $"Unregister-ScheduledTask -TaskName '{name}' -Confirm:$false -ErrorAction Stop";

    /// <summary>The program that the task opens, or null if there is no task or it is turned off.</summary>
    internal static string? TaskOpens(string name)
    {
        try
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
            service.Connect();
            var task = service.GetFolder("\\").GetTask(name);
            return task.Enabled ? ((string)task.Definition.Actions[1].Path).Trim('"') : null;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or RuntimeBinderException) { return null; }
    }
}

/// <summary>The full screen of Xbox, which some handhelds start with instead of the desktop.</summary>
public static unsafe class XboxMode
{
    public static bool IsOn() => Says("IsGamingFullScreenExperienceActive");
    /// <summary>This machine has it, whether it is in it or not.</summary>
    public static bool IsHere() => Says("IsGamingFullScreenExperienceSupported");

    private static bool Says(string question)
    {
        // Windows did not have it before 2025.
        if (!NativeLibrary.TryLoad("api-ms-win-gaming-experience-l1-1-0.dll", typeof(XboxMode).Assembly, DllImportSearchPath.System32, out var library)) return false;
        return NativeLibrary.TryGetExport(library, question, out var ask) && ((delegate* unmanaged<int>)ask)() != 0;
    }
}
