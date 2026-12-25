using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using SoraKami.Games;
using SoraKami.Performance;

namespace SoraKami.Windows;

/// <summary>
/// Measures a running game with Intel's PresentMon (MIT), which comes inside SoraKami. It listens to
/// what Windows reports about each frame, so nothing is injected into the game.
/// </summary>
public sealed partial class FrameCapture : IDisposable
{
    private const string Sha256 = "809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
    private const string Session = "SoraKami";

    private readonly Process _tool;
    private readonly int _game;

    private readonly Action<Frame> _frame;
    private readonly Action<string, string?> _stopped;
    private bool _disposed;

    private FrameCapture(Process tool, int game, Action<Frame> frame, Action<string, string?> stopped) => (_tool, _game, _frame, _stopped) = (tool, game, frame, stopped);

    /// <param name="folder">Private folder where the tool is kept.</param>
    /// <param name="frame">Called from another thread for each frame of the game.</param>
    /// <param name="stopped">Called once, also from there, if measuring stops by itself, with what to tell the player and, if there is more, what only helps whoever mends it.</param>
    public static FrameCapture Start(int gameProcess, string folder, Action<Frame> frame, Action<string, string?> stopped)
    {
        var path = Unpack(folder);
        using var held = Verified(path); // while it is open for reading, nobody can replace it
        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        // Filtering by name does not work without administrator rights, so everything is read and filtered here.
        foreach (var a in new[] { "--output_stdout", "--no_console_stats", "--session_name", Session, "--stop_existing_session", "--track_frame_type" })
            info.ArgumentList.Add(a);
        var capture = new FrameCapture(new Process { StartInfo = info, EnableRaisingEvents = true }, gameProcess, frame, stopped);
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
                if (reader.Line(line) is { } frame) _frame(frame);
            if (_disposed) return;
            _tool.WaitForExit(2000);
            var why = errors.Result;
            if (why.Contains("access denied", StringComparison.OrdinalIgnoreCase)) _stopped("Windows no deja medir todavía. Concede el permiso y vuelve a iniciar sesión.", null);
            else _stopped(Stopped, Short(why));
        }
        catch (Exception e) // nobody is above this thread to notice
        {
            if (!_disposed) _stopped(Stopped, Short(e.Message));
        }
    }

    private const string Stopped = "He dejado de medir los FPS.";
    /// <summary>In one line. It writes its own in several, and the first alone may be half a sentence.</summary>
    internal static string Short(string why)
    {
        var all = string.Join(' ', why.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return all.Length > 300 ? $"{all[..300]}…" : all;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { if (!_tool.HasExited) _tool.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _tool.Dispose();
        if (OperatingSystem.IsWindows()) EndSession(Session);
    }

    /// <summary>Closed like that, the tool leaves Windows noting down every frame for nobody.</summary>
    /// <returns>What Windows says: 0 if it was there.</returns>
    internal static unsafe uint EndSession(string name)
    {
        // EVENT_TRACE_PROPERTIES, and after it the room that Windows wants for two names.
        const int Size = 120, Names = 2 * 1024 * sizeof(char), LogFileName = 112, LoggerName = 116;
        const uint Stop = 1;
        var about = stackalloc byte[Size + Names];
        new Span<byte>(about, Size + Names).Clear();
        *(int*)about = Size + Names;
        *(int*)(about + LogFileName) = Size + Names / 2;
        *(int*)(about + LoggerName) = Size;
        return ControlTraceW(0, name, about, Stop);
    }

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)] private static unsafe partial uint ControlTraceW(ulong session, string name, byte* about, uint what);

    private static string Unpack(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "PresentMon-2.6.1.exe");
        if (File.Exists(path) && Hash(path) == Sha256) return path;
        using (var from = typeof(FrameCapture).Assembly.GetManifestResourceStream("PresentMon.exe")!)
        using (var to = File.Create(path))
            from.CopyTo(to);
        return path;
    }

    // The copy on disk could have been replaced, so it is checked every time before running it.
    private static FileStream Verified(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (Convert.ToHexString(SHA256.HashData(file)) == Sha256) return file;
        file.Dispose();
        throw new PlayerException("PresentMon no es el original. No lo ejecuto.");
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
        return _csv?.Parse(line, gameProcess);
    }
}
