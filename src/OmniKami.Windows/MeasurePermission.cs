using System.Security.Principal;

namespace OmniKami.Windows;

public enum Permission { Granted, NeedsSignOut, Missing }

/// <summary>
/// Windows only lets administrators, or members of its "Performance Log Users" group, measure frames.
/// Joining the group once is better than running OmniKami as administrator every day.
/// </summary>
/// <param name="note">File that remembers that it was granted and only signing in again is missing.</param>
public sealed class MeasurePermission(string note)
{
    private static readonly SecurityIdentifier Group = new("S-1-5-32-559");

    public Permission State()
    {
        using var me = WindowsIdentity.GetCurrent();
        if (me.Groups?.Contains(Group) == true || new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator))
        {
            if (File.Exists(note)) File.Delete(note);
            return Permission.Granted;
        }
        return File.Exists(note) ? Permission.NeedsSignOut : Permission.Missing;
    }

    /// <summary>Windows shows its own confirmation. Returns false if the player says no, or it fails.</summary>
    public async Task<bool> Grant()
    {
        using var me = WindowsIdentity.GetCurrent();
        // Both are identifiers like S-1-5-…, never text that somebody typed, and they work in every language.
        if (!await PowerShell.Run($"Add-LocalGroupMember -SID '{Group.Value}' -Member '{me.User!.Value}' -ErrorAction Stop", asAdministrator: true)) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(note)!);
            File.WriteAllText(note, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it was granted all the same
        return true;
    }
}
