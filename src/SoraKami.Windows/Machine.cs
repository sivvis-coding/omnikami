using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SoraKami.Performance;

namespace SoraKami.Windows;

/// <summary>Reads what can make the same game run differently on another day.</summary>
public static partial class Machine
{
    public static Conditions Now(DriverState driver, string gpuName, IReadOnlyList<string> mods, string? gameBuild)
    {
        GetSystemPowerStatus(out var power);
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref memory);
        QueryInterruptTime(out ulong all);
        QueryUnbiasedInterruptTime(out ulong awake);
        return new(
            OnBattery: power.OnMains == 0,
            PowerMode: PowerMode(),
            GpuDriver: DriverVersion(gpuName) ?? "?",
            HoursSinceBoot: (int)TimeSpan.FromMilliseconds(Environment.TickCount64).TotalHours,
            SleptSinceBoot: TimeSpan.FromTicks((long)(all - Math.Min(all, awake))) > TimeSpan.FromMinutes(1),
            FreeMemoryMb: (long)(memory.Available >> 20),
            Driver: driver,
            Helpers: Helpers(),
            GameMods: mods,
            GameBuild: gameBuild);
    }

    /// <summary>False too if Windows does not know.</summary>
    public static bool OnBattery => GetSystemPowerStatus(out var power) && power.OnMains == 0;

    /// <summary>Other programs that scale or generate frames.</summary>
    public static IReadOnlyList<string> Helpers()
    {
        var running = Process.GetProcessesByName("LosslessScaling");
        foreach (var p in running) p.Dispose();
        return running.Length > 0 ? [Helper.LosslessScaling] : [];
    }

    /// <summary>Refresh rate of the main screen right now. The handheld can lower it to save battery.</summary>
    public static unsafe int RefreshHz()
    {
        // DEVMODEW: 220 bytes, with its own size at 68 and the frequency at 184.
        var mode = stackalloc byte[220];
        new Span<byte>(mode, 220).Clear();
        *(ushort*)(mode + 68) = 220;
        const int Current = -1;
        return EnumDisplaySettingsW(null, Current, mode) && *(uint*)(mode + 184) is > 1 and <= 500 and var hz ? (int)hz : 120;
    }

    private static string PowerMode() => PowerGetEffectiveOverlayScheme(out var id) != 0 ? "?" : id.ToString() switch
    {
        "961cc777-2547-4f9d-8174-7d86181b8a7a" => "Mejor eficiencia",
        "00000000-0000-0000-0000-000000000000" => "Equilibrado",
        "3af9b8d9-7c97-431d-ad78-34a8bfea439f" => "Mejor rendimiento",
        "ded574b5-45a0-4f42-8737-46345c09c238" => "Máximo rendimiento",
        _ => "Personalizado",
    };

    private static string? DriverVersion(string gpuName)
    {
        try
        {
            using var cards = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var name in cards?.GetSubKeyNames().Where(n => n.All(char.IsDigit)) ?? [])
            {
                using var card = cards!.OpenSubKey(name);
                if (card?.GetValue("DriverDesc") as string == gpuName) return card.GetValue("DriverVersion") as string;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { } // no reason to stop measuring
        return null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct PowerStatus { public byte OnMains, Battery, Percent, Saver; public int Left, Full; }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus { public uint Length, Load; public ulong Total, Available, A, B, C, D, E; }

    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetSystemPowerStatus(out PowerStatus s);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GlobalMemoryStatusEx(ref MemoryStatus s);
    [LibraryImport("kernelbase.dll")] private static partial void QueryInterruptTime(out ulong t);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool QueryUnbiasedInterruptTime(out ulong t);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static unsafe partial bool EnumDisplaySettingsW(char* device, int mode, byte* settings);
    [LibraryImport("powrprof.dll")] private static partial uint PowerGetEffectiveOverlayScheme(out Guid id);
}
