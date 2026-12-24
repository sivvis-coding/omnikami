using System.Security.Principal;

namespace SoraKami.Windows.Tests;

public class StartWithWindowsTests
{
    private const string Odd = @"C:\Juegos d'Iván ’$(calc)’; ""x""\SoraKami.exe", Mine = "SoraKami, a test";

    [Fact]
    public void A_path_never_becomes_part_of_the_command()
    {
        var command = StartWithWindows.Create(Odd, "S-1-5-21-1", "x");
        Assert.DoesNotContain("calc", command);
        Assert.DoesNotContain('"', command); // it would end the command before its time
        Assert.DoesNotContain('’', command); // PowerShell takes it for an ordinary quote
    }

    [Fact]
    public void The_task_never_runs_as_administrator() => Assert.Contains("-RunLevel Limited", StartWithWindows.Create("x", "S-1-5-21-1", "x"));

    /// <summary>With a task of its own name: whoever runs the tests may be using theirs.</summary>
    [Fact]
    public async Task Windows_keeps_the_task_and_lets_it_go()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var me = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator)) return; // it would ask
        var exe = Odd.Replace("\"", "");
        Assert.Null(StartWithWindows.TaskOpens(Mine));
        Assert.True(await PowerShell.Run(StartWithWindows.Create(exe, me.User!.Value, Mine), asAdministrator: false));
        try
        {
            Assert.Equal(exe, StartWithWindows.TaskOpens(Mine));
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
            service.Connect();
            var task = service.GetFolder("\\").GetTask(Mine).Definition;
            Assert.Equal("--background", (string)task.Actions[1].Arguments);
            Assert.Equal(9, (int)task.Triggers[1].Type); // when somebody signs in
            Assert.Equal(0, (int)task.Principal.RunLevel); // as the player
            Assert.False((bool)task.Settings.DisallowStartIfOnBatteries);
            Assert.False((bool)task.Settings.StopIfGoingOnBatteries);
            Assert.Equal("PT0S", (string)task.Settings.ExecutionTimeLimit); // for ever
            Assert.Equal(5, (int)task.Settings.Priority);
        }
        finally { Assert.True(await PowerShell.Run(StartWithWindows.Remove(Mine), asAdministrator: false)); }
        Assert.Null(StartWithWindows.TaskOpens(Mine));
    }

    [Fact]
    public void Asking_does_no_harm_where_there_is_nothing()
    {
        if (!OperatingSystem.IsWindows()) return;
        StartWithWindows.Get();
        XboxMode.IsOn();
    }
}
