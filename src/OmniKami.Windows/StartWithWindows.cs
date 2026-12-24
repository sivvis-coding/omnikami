using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.CSharp.RuntimeBinder;
using Microsoft.Win32;

namespace OmniKami.Windows;

/// <summary>When Windows opens OmniKami by itself. <see cref="Desktop"/>: Xbox mode leaves out some of the programs that start that way.</summary>
public enum Startup { No, Desktop, Always }

/// <summary>Has Windows open OmniKami out of sight when the player signs in: with a scheduled task or, if it may not have one, as any other program.</summary>
public static class StartWithWindows
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "OmniKami", Background = "--background";
    private static string Me => Environment.ProcessPath!;

    /// <summary>Of this copy: one that was opened from another folder does not count.</summary>
    public static Startup Get()
    {
        if (string.Equals(TaskOpens(), Me, StringComparison.OrdinalIgnoreCase)) return Startup.Always;
        using var key = Registry.CurrentUser.OpenSubKey(Run);
        return string.Equals(key?.GetValue(Name) as string, Line(Me), StringComparison.OrdinalIgnoreCase) ? Startup.Desktop : Startup.No;
    }

    /// <summary>Windows may ask the player to confirm it. What came of it is what <see cref="Get"/> says next.</summary>
    public static async Task Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        using var user = WindowsIdentity.GetCurrent();
        bool done = on ? await Ask(Create(Me, user.User!.Value)) : TaskOpens() is null || await Ask(Remove());
        // Never both, or the second copy would bring the first one to the front. The task may be of a copy in another folder.
        if (on && !done && TaskOpens() is null) key.SetValue(Name, Line(Me));
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }

    /// <summary>First as the player: whether that is enough depends on the machine.</summary>
    private static async Task<bool> Ask(string command) => await PowerShell.Run(command, false) || await PowerShell.Run(command, true);

    private static string Line(string exe) => $"\"{exe}\" {Background}";

    internal static string Remove(string name = Name) => $"Unregister-ScheduledTask -TaskName '{name}' -Confirm:$false -ErrorAction Stop";

    /// <summary>
    /// The task runs without administrator rights: anybody who can write in the folder of OmniKami could change what it opens.
    /// Left to itself, Windows would not start it on battery, would end it after three days and would give it less than the normal priority.
    /// </summary>
    internal static string Create(string exe, string user, string name = Name) =>
        // A path can have quotes of several kinds. Like this it is never read as part of the command.
        $"$exe = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{Convert.ToBase64String(Encoding.UTF8.GetBytes(exe))}')); " +
        $"Register-ScheduledTask -TaskName '{name}' -Force -ErrorAction Stop " +
        $"-Action (New-ScheduledTaskAction -Execute $exe -Argument '{Background}') " +
        $"-Trigger (New-ScheduledTaskTrigger -AtLogOn -User '{user}') " +
        $"-Principal (New-ScheduledTaskPrincipal -UserId '{user}' -LogonType Interactive -RunLevel Limited) " +
        "-Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -Priority 5)";

    /// <summary>The program that the task opens, or null if there is no task or it is turned off.</summary>
    internal static string? TaskOpens(string name = Name)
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
    public static bool IsOn()
    {
        // Windows did not have it before 2025.
        if (!NativeLibrary.TryLoad("api-ms-win-gaming-experience-l1-1-0.dll", typeof(XboxMode).Assembly, DllImportSearchPath.System32, out var library)) return false;
        return NativeLibrary.TryGetExport(library, "IsGamingFullScreenExperienceActive", out var ask) && ((delegate* unmanaged<int>)ask)() != 0;
    }
}
