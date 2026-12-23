using System.Text.Json;
using System.Text.RegularExpressions;
using OmniKami.Games;

namespace OmniKami.Reports;

public sealed record ToolAnswer(int Code, string Output, string Error);

/// <summary>Runs the GitHub CLI with these arguments and this input. Null when it is not installed.</summary>
public delegate Task<ToolAnswer>? RunGitHub(IReadOnlyList<string> arguments, string input, CancellationToken stop);

/// <summary>Publishes reports with the GitHub CLI of the player, who has signed in there. Their key is never seen here.</summary>
public sealed partial class GitHub(ReportBook book, RunGitHub run)
{
    /// <summary>Always the same one, whatever anything says.</summary>
    public const string Repository = "sivvis-coding/omnikami";

    /// <summary>Can be repeated until it works: it is published once.</summary>
    /// <returns>With its address.</returns>
    /// <exception cref="PlayerException">It is not known to be published, and what to do.</exception>
    public async Task<Report> Publish(Report report, CancellationToken stop)
    {
        // Last time it may have arrived without us hearing back.
        if (report.Tried is { } tried && await Find(report, tried, stop).ConfigureAwait(false) is { } there) return book.Keep(report with { Url = there });
        report = book.Keep(report with { Tried = report.Tried ?? DateTimeOffset.UtcNow });
        try
        {
            var issue = await Ask(["--method", "POST", $"repos/{Repository}/issues", "--input", "-"],
                JsonSerializer.Serialize(new { title = report.Headline, body = report.Body, labels = new[] { "bug" } }), stop).ConfigureAwait(false);
            return book.Keep(report with { Url = Address(issue) ?? $"https://github.com/{Repository}/issues" });
        }
        catch (NotSentException)
        {
            book.Keep(report with { Tried = null });
            throw;
        }
    }

    /// <summary>It is certain that nothing has been published.</summary>
    private sealed class NotSentException(string message) : PlayerException(message);

    private async Task<string?> Find(Report report, DateTimeOffset tried, CancellationToken stop)
    {
        var since = tried.UtcDateTime.AddHours(-1).ToString("yyyy-MM-ddTHH:mm:ssZ"); // clocks do not agree
        var issues = await Ask([$"repos/{Repository}/issues?state=all&per_page=100&since={since}"], "", stop).ConfigureAwait(false);
        return issues.ValueKind != JsonValueKind.Array ? null : issues.EnumerateArray()
            .Where(i => i.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String && b.GetString()!.Contains(report.Mark)).Select(Address).FirstOrDefault();
    }

    private static string? Address(JsonElement issue) =>
        issue.ValueKind == JsonValueKind.Object && issue.TryGetProperty("html_url", out var url) && url.GetString() is { } address && address.StartsWith($"https://github.com/{Repository}/", StringComparison.Ordinal) ? address : null;

    private async Task<JsonElement> Ask(string[] what, string input, CancellationToken stop)
    {
        const string Kept = "Lo apuntado sigue guardado.";
        if (run(["api", "--hostname", "github.com", .. what], input, stop) is not { } asking)
            throw new NotSentException($"Para publicar hace falta GitHub CLI. Instálalo desde cli.github.com, inicia sesión con «gh auth login» y vuelve aquí. {Kept}");
        var answer = await asking.ConfigureAwait(false);
        if (answer.Code == 0)
        {
            try { return JsonDocument.Parse(answer.Output).RootElement; }
            catch (JsonException) { return default; }
        }
        var detail = answer.Error.Trim().Split('\n')[^1].Trim();
        throw Status().Match(answer.Error).Groups[1].Value switch
        {
            "" when answer.Code != 4 => new PlayerException($"No he podido hablar con GitHub. Mira la conexión y vuelve a pulsar: no se publicará dos veces. {Kept} Detalle técnico: {detail}"),
            "" or "401" => new NotSentException($"GitHub CLI no tiene la sesión iniciada. Abre una terminal, escribe «gh auth login» y vuelve a pulsar. {Kept}"),
            _ => new NotSentException($"GitHub no lo ha aceptado. {Kept} Detalle técnico: {detail}"),
        };
    }

    [GeneratedRegex(@"\(HTTP (\d{3})\)")] private static partial Regex Status();
}
