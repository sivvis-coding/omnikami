using System.Globalization;

namespace SoraKami.Performance;

/// <summary>How the game has the screen. Many modern games do not tell: they look the same without borders and in full screen.</summary>
public enum ScreenMode
{
    Unknown,
    /// <summary>With borders or without. The panel can be over it, and the limit of AMD may not hold it.</summary>
    Window,
    /// <summary>For itself: the limit holds it, and nothing can be over it.</summary>
    Exclusive,
}

/// <summary>One frame as PresentMon saw it. Times are in milliseconds.</summary>
public readonly record struct Frame(
    string App, int ProcessId, double FrameMs, double CpuBusyMs, double GpuBusyMs, bool Generated, ScreenMode Screen = ScreenMode.Unknown);

/// <summary>
/// Reads PresentMon 2.x default CSV. Columns are found by name because their order and
/// number change between PresentMon versions and command-line options.
/// </summary>
public sealed class PresentMonCsv
{
    private readonly int _app, _pid, _frame, _cpu, _gpu, _type, _mode, _needed;
    private string _name = ""; // the same one again and again

    private PresentMonCsv(string[] header)
    {
        int Find(string name) => Array.IndexOf(header, name);
        int Need(string name) => Find(name) is >= 0 and var i
            ? i : throw new FormatException($"PresentMon output has no '{name}' column.");
        _app = Need("Application");
        _pid = Need("ProcessID");
        _frame = Need("MsBetweenPresents");
        _cpu = Need("MsCPUBusy");
        _gpu = Need("MsGPUBusy");
        _type = Find("FrameType"); // optional, and so is the next one
        _mode = Find("PresentMode");
        _needed = new[] { _app, _pid, _frame, _cpu, _gpu, _type, _mode }.Max() + 1;
    }

    public static bool IsHeader(string line) => line.TrimStart('\uFEFF').StartsWith("Application,", StringComparison.Ordinal);

    public static PresentMonCsv FromHeader(string line) => new(line.TrimStart('\uFEFF').TrimEnd().Split(','));

    /// <summary>
    /// Returns null for rows that cannot be used: truncated, or a first frame with no duration. This runs for
    /// every frame of every program, so it looks at the row in place instead of cutting it into strings.
    /// </summary>
    /// <param name="process">The only one that matters, if any: rows from others are left at once.</param>
    public Frame? Parse(string line, int? process = null)
    {
        var rest = line.AsSpan().TrimEnd();
        ReadOnlySpan<char> app = default, type = default, mode = default;
        int pid = 0;
        double? ms = null, cpu = null, gpu = null;
        for (int i = 0; i < _needed; i++)
        {
            int comma = rest.IndexOf(',');
            if (comma < 0 && i < _needed - 1) return null; // cut short
            var cell = comma < 0 ? rest : rest[..comma];
            if (i == _app) app = cell;
            else if (i == _pid) { if (!int.TryParse(cell, out pid) || process is { } only && pid != only) return null; }
            else if (i == _frame) ms = Number(cell);
            else if (i == _cpu) cpu = Number(cell);
            else if (i == _gpu) gpu = Number(cell);
            else if (i == _type) type = cell;
            else if (i == _mode) mode = cell;
            rest = rest[(comma + 1)..];
        }
        if (ms is not > 0) return null;
        if (!app.SequenceEqual(_name)) _name = app.ToString();
        return new Frame(_name, pid, ms.Value, cpu ?? 0, gpu ?? 0, _type >= 0 && type is not ("Application" or "NA" or ""),
            ModeOf(mode));
    }

    private static ScreenMode ModeOf(ReadOnlySpan<char> mode) =>
        mode.StartsWith("Composed:", StringComparison.Ordinal) ? ScreenMode.Window
        : mode.StartsWith("Hardware: Legacy", StringComparison.Ordinal) ? ScreenMode.Exclusive : ScreenMode.Unknown;

    private static double? Number(ReadOnlySpan<char> s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
}
