using System.Text;
using System.Text.Json;
using OmniKami.Games;

namespace OmniKami.Assistant;

/// <summary>Runs Claude Code, as its maker ships it. Null when it is not installed.</summary>
/// <param name="input">Goes in as if it were typed, once it is known. The program starts at once and waits for it.</param>
/// <param name="line">Gets each line it writes, one at a time, from another thread.</param>
/// <param name="stop">Ends it.</param>
/// <returns>What it complains about, once it has ended.</returns>
public delegate Task<(int Code, string Error)>? RunClaude(IReadOnlyList<string> arguments, Task<string> input, Action<string> line, CancellationToken stop);

/// <summary>Whether Claude can be asked, and who pays for it.</summary>
public enum Access
{
    Missing, SignedOut,
    /// <summary>The plan of the player.</summary>
    Plan,
    /// <summary>A key that is in Windows, and is paid for apart from any plan.</summary>
    Key,
}

public static class Claude
{
    public static async Task<Access> Look(RunClaude run, CancellationToken stop)
    {
        var said = new StringBuilder();
        if (run(["auth", "status"], Task.FromResult(""), line => said.AppendLine(line), stop) is not { } looking) return Access.Missing;
        var (code, _) = await looking.ConfigureAwait(false);
        if (code != 0) return Access.SignedOut;
        try
        {
            using var status = JsonDocument.Parse(said.ToString());
            return status.RootElement.TryGetProperty("authMethod", out var method) && method.GetString() is "api_key" or "api_key_helper" ? Access.Key : Access.Plan;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return Access.Plan; }
    }
}

/// <summary>With words for the player.</summary>
public sealed class AssistantException(string message) : PlayerException(message);
