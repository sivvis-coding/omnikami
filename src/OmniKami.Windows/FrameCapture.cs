using System.Diagnostics;
using System.Security.Cryptography;
using OmniKami.Performance;

namespace OmniKami.Windows;

/// <summary>
/// Measures a running game with Intel's PresentMon (MIT), which comes inside OmniKami. It listens to
/// what Windows reports about each frame, so nothing is injected into the game.
/// </summary>
public sealed class FrameCapture : IDisposable
{
    private const string Sha256 = "809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
    private const string Session = "OmniKami";

    private readonly Process _tool;
    private readonly int _game;

    /// <summary>Raised from another thread for each frame of the game.</summary>
    public event Action<Frame>? Frame;
    /// <summary>Raised once if measuring stops by itself, with the reason.</summary>
    public event Action<string>? Stopped;

    private bool _disposed;

    private FrameCapture(Process tool, int game) => (_tool, _game) = (tool, game);

    /// <param name="folder">Private folder where the tool is kept.</param>
    public static FrameCapture Start(int gameProcess, string folder)
    {
        var info = new ProcessStartInfo(Unpack(folder))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        // Filtering by name does not work without administrator rights, so everything is read and filtered here.
        foreach (var a in new[] { "--output_stdout", "--no_console_stats", "--session_name", Session, "--stop_existing_session", "--track_frame_type" })
            info.ArgumentList.Add(a);
        var capture = new FrameCapture(new Process { StartInfo = info, EnableRaisingEvents = true }, gameProcess);
        capture._tool.Start();
        _ = Task.Run(capture.Read);
        return capture;
    }

    private void Read()
    {
        var errors = _tool.StandardError.ReadToEndAsync();
        var reader = new FrameReader(_game);
        try
        {
            while (_tool.StandardOutput.ReadLine() is { } line)
                if (reader.Line(line) is { } frame) Frame?.Invoke(frame);
            if (_disposed) return;
            _tool.WaitForExit(2000);
            var why = errors.Result;
            Stopped?.Invoke(why.Contains("access denied", StringComparison.OrdinalIgnoreCase)
                ? "Windows no deja medir todavía. Concede el permiso y vuelve a iniciar sesión."
                : $"La medición se ha parado. {why.Split('\n')[0].Trim()}");
        }
        catch (Exception e) when (e is FormatException or IOException or InvalidOperationException or ObjectDisposedException or AggregateException)
        {
            if (!_disposed) Stopped?.Invoke($"La medición se ha parado. {e.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { if (!_tool.HasExited) _tool.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _tool.Dispose();
    }

    // The copy on disk could have been replaced, so it is checked every time before running it.
    private static string Unpack(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "PresentMon-2.6.1.exe");
        if (File.Exists(path) && Hash(path) == Sha256) return path;
        using (var from = typeof(FrameCapture).Assembly.GetManifestResourceStream("PresentMon.exe")!)
        using (var to = File.Create(path))
            from.CopyTo(to);
        return Hash(path) == Sha256 ? path : throw new InvalidOperationException("PresentMon no es el original. No lo ejecuto.");
    }

    private static string Hash(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }
}

/// <summary>Turns PresentMon's output into the frames of one game.</summary>
public sealed class FrameReader(int gameProcess)
{
    private PresentMonCsv? _csv;

    public Frame? Line(string line)
    {
        if (PresentMonCsv.IsHeader(line)) { _csv = PresentMonCsv.FromHeader(line); return null; }
        return _csv?.Parse(line) is { } f && f.ProcessId == gameProcess ? f : null;
    }
}
