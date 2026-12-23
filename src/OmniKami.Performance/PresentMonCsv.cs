using System.Globalization;

namespace OmniKami.Performance;

/// <summary>One frame as PresentMon saw it. Times are in milliseconds.</summary>
public readonly record struct Frame(
    string App, int ProcessId, double FrameMs, double CpuBusyMs, double GpuBusyMs, bool Generated);

/// <summary>
/// Reads PresentMon 2.x default CSV. Columns are found by name because their order and
/// number change between PresentMon versions and command-line options.
/// </summary>
public sealed class PresentMonCsv
{
    private readonly int _app, _pid, _frame, _cpu, _gpu, _type, _needed;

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
        _type = Find("FrameType"); // optional
        _needed = new[] { _app, _pid, _frame, _cpu, _gpu, _type }.Max() + 1;
    }

    public static bool IsHeader(string line) => line.TrimStart('\uFEFF').StartsWith("Application,", StringComparison.Ordinal);

    public static PresentMonCsv FromHeader(string line) => new(line.TrimStart('\uFEFF').TrimEnd().Split(','));

    /// <summary>Returns null for rows that cannot be used: truncated, or a first frame with no duration.</summary>
    public Frame? Parse(string line)
    {
        var c = line.TrimEnd().Split(',');
        if (c.Length < _needed || !int.TryParse(c[_pid], out var pid)) return null;
        if (Number(c[_frame]) is not { } ms || ms <= 0) return null;
        return new Frame(c[_app], pid, ms, Number(c[_cpu]) ?? 0, Number(c[_gpu]) ?? 0,
            _type >= 0 && c[_type] is not ("Application" or "NA" or ""));
    }

    private static double? Number(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
}
