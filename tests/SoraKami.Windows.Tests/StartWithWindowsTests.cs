using System.Security.Principal;
using Microsoft.Win32;

namespace SoraKami.Windows.Tests;

public class StartWithWindowsTests
{
    private const string Odd = @"C:\Juegos d'Iván ’$(calc)’\SoraKami.exe";

    /// <summary>In a place of its own: whoever runs the tests may be using theirs.</summary>
    [Fact]
    public void Windows_is_told_once_whatever_it_was_called_before()
    {
        if (!OperatingSystem.IsWindows()) return;
        const string place = @"Software\SoraKami, a test";
        try
        {
            using RegistryKey run = Registry.CurrentUser.CreateSubKey(place), said = Registry.CurrentUser.CreateSubKey(place + @"\said");
            run.SetValue("Other", "stays");
            run.SetValue("OmniKami", $"\"{Odd}\" --background");
            Assert.True(StartWithWindows.IsIn(run, said, Odd));
            StartWithWindows.Put(run, said, Odd, on: true);
            Assert.Equal(["Other", "SoraKami"], run.GetValueNames().Order());
            Assert.Equal($"\"{Odd}\" --background", run.GetValue("SoraKami"));
            Assert.True(StartWithWindows.IsIn(run, said, Odd.ToUpperInvariant()));
            Assert.False(StartWithWindows.IsIn(run, said, @"C:\Other\SoraKami.exe"));
            // Turned off on the list of Windows, and on again here.
            said.SetValue("SoraKami", new byte[] { 3, 0, 0, 0 });
            Assert.False(StartWithWindows.IsIn(run, said, Odd));
            StartWithWindows.Put(run, said, Odd, on: true);
            Assert.True(StartWithWindows.IsIn(run, said, Odd));
            said.SetValue("SoraKami", new byte[] { 2, 0, 0, 0 });
            StartWithWindows.Put(run, said, Odd, on: true);
            Assert.NotNull(said.GetValue("SoraKami")); // what they chose there stays
            StartWithWindows.Put(run, said, Odd, on: false);
            Assert.Equal(["Other"], run.GetValueNames());
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(place, throwOnMissingSubKey: false); }
    }

    [Fact]
    public async Task The_task_of_an_older_version_is_seen_and_taken_out()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var me = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator)) return; // it would ask
        const string mine = "SoraKami, a test", exe = @"C:\Juegos\SoraKami.exe";
        Assert.Null(StartWithWindows.TaskOpens(mine));
        Assert.True(await PowerShell.Run($"Register-ScheduledTask -TaskName '{mine}' -ErrorAction Stop -Action (New-ScheduledTaskAction -Execute '{exe}') -Trigger (New-ScheduledTaskTrigger -AtLogOn -User '{me.User!.Value}')", asAdministrator: false));
        try { Assert.Equal(exe, StartWithWindows.TaskOpens(mine)); }
        finally { Assert.True(await PowerShell.Run(StartWithWindows.Remove(mine), asAdministrator: false)); }
        Assert.Null(StartWithWindows.TaskOpens(mine));
    }

    [Fact]
    public void Asking_does_no_harm_where_there_is_nothing()
    {
        if (!OperatingSystem.IsWindows()) return;
        StartWithWindows.Get();
        XboxMode.IsOn();
        XboxMode.IsHere();
    }
}
