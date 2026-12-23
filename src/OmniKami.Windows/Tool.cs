using System.Diagnostics;
using System.Text;

namespace OmniKami.Windows;

/// <summary>Command line programs of the player, used without showing a window.</summary>
public static class Tool
{
    /// <summary>
    /// Its whole path, or null if it is not installed. Never in the current folder, where anybody could have left another one.
    /// </summary>
    /// <param name="usual">Where its installer leaves it. It goes before the PATH, as it is now and not as it was when this app was
    /// opened: some of the folders there can be written by anybody who uses the machine.</param>
    public static string? Find(string exe, params IEnumerable<string> usual) => usual.Concat(
        new[] { EnvironmentVariableTarget.Machine, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Process }
            .SelectMany(from => Environment.GetEnvironmentVariable("PATH", from)?.Split(Path.PathSeparator) ?? [])
            .Select(folder => folder.Trim(' ', '"')))
            .Where(Path.IsPathFullyQualified).Select(folder => Path.Combine(folder, exe)).FirstOrDefault(File.Exists);

    /// <param name="input">Goes in as if it were typed. Never put in the arguments what comes from somebody else.</param>
    /// <returns>What it wrote. When it takes longer than <paramref name="patience"/> it is ended, and the code is -1.</returns>
    public static async Task<(int Code, string Output, string Error)> Run(
        string program, IEnumerable<string> arguments, string input, TimeSpan patience, CancellationToken stop, params (string Name, string Value)[] environment)
    {
        using var process = Start(program, arguments, Path.GetDirectoryName(program)!, environment);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(patience);
        try
        {
            var (output, error) = (process.StandardOutput.ReadToEndAsync(limit.Token), process.StandardError.ReadToEndAsync(limit.Token));
            await Type(process, input, limit.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            return (process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            stop.ThrowIfCancellationRequested();
            return (-1, "", $"{Path.GetFileName(program)} no ha respondido en {patience.TotalSeconds:0} segundos.");
        }
    }

    /// <summary>For one that takes its time to wake up, or to write: starts it at once, and tells what it writes as it comes.</summary>
    /// <param name="folder">Where it runs.</param>
    /// <param name="input">Goes in as soon as it is known.</param>
    /// <param name="line">Called from another thread, one at a time.</param>
    /// <param name="stop">Ends it, whatever it is doing.</param>
    public static async Task<(int Code, string Error)> Follow(
        string program, IEnumerable<string> arguments, string folder, Task<string> input, Action<string> line, CancellationToken stop)
    {
        Directory.CreateDirectory(folder);
        using var process = Start(program, arguments, folder);
        try
        {
            var error = process.StandardError.ReadToEndAsync(stop);
            var reading = Task.Run(async () => { while (await process.StandardOutput.ReadLineAsync(stop).ConfigureAwait(false) is { } l) line(l); }, stop);
            // One that ends before being asked does not have to wait for the question.
            if (await Task.WhenAny(input, reading).ConfigureAwait(false) == input) await Type(process, await input.ConfigureAwait(false), stop).ConfigureAwait(false);
            await reading.ConfigureAwait(false);
            await process.WaitForExitAsync(stop).ConfigureAwait(false);
            return (process.ExitCode, await error.ConfigureAwait(false));
        }
        catch
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static Process Start(string program, IEnumerable<string> arguments, string folder, params (string Name, string Value)[] environment)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var start = new ProcessStartInfo(program, arguments)
        {
            WorkingDirectory = folder, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8,
        };
        foreach (var (name, value) in environment) start.Environment[name] = value;
        return Process.Start(start)!;
    }

    private static async Task Type(Process process, string input, CancellationToken stop)
    {
        try
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), stop).ConfigureAwait(false);
            process.StandardInput.Close();
        }
        catch (IOException) { } // it has ended without reading it, and says why
    }
}
