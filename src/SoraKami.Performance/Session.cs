using System.Text.Json;

namespace SoraKami.Performance;

/// <summary>Everything about the machine that can make the same game run differently on another day.</summary>
/// <param name="Watts">Those that were left, if some were taken away on purpose.</param>
public sealed record Conditions(
    bool OnBattery, string PowerMode, string GpuDriver, int? HoursSinceBoot, bool SleptSinceBoot,
    long FreeMemoryMb, DriverState Driver, IReadOnlyList<string> Helpers, IReadOnlyList<string> GameMods,
    string? GameBuild, IReadOnlyList<string>? ModsByHand = null, int? Watts = null);

public sealed record Session(
    string Game, DateTimeOffset Start, double Minutes, int? ChosenFps, int? FinalCap,
    FrameStats Stats, Conditions Conditions);

/// <summary>One JSON line per play session, on this machine only.</summary>
public sealed class SessionLog(string path)
{
    public void Add(Session s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, JsonSerializer.Serialize(s) + "\n");
    }

    public IReadOnlyList<Session> Read(string game)
    {
        if (!File.Exists(path)) return [];
        var found = new List<Session>();
        foreach (var line in File.ReadLines(path))
        {
            // A line cut short by a crash or an empty battery must not lose the rest.
            try { if (JsonSerializer.Deserialize<Session>(line) is { } s && s.Game == game) found.Add(s); }
            catch (JsonException) { }
        }
        return found;
    }
}
