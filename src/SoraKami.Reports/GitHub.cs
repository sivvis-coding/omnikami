using System.Text.Json;
using System.Text.RegularExpressions;
using SoraKami.Games;

namespace SoraKami.Reports;

/// <summary>Runs the GitHub CLI with these arguments and this input. Null when it is not installed.</summary>
public delegate Task<(int Code, string Output, string Error)>? RunGitHub(IReadOnlyList<string> arguments, string input);

/// <summary>Publishes reports with the GitHub CLI of the player, who has signed in there. Their key is never seen here.</summary>
public sealed partial class GitHub(ReportBook book, RunGitHub run)
{
    /// <summary>Always the same one, whatever anything says.</summary>
    public const string Repository = "sivvis-coding/sorakami";

    /// <summary>What it needs in its environment to say only what is understood here, and nothing to anybody else.</summary>
    public static readonly (string, string)[] Quietly = [("GH_PROMPT_DISABLED", "1"), ("GH_NO_UPDATE_NOTIFIER", "1"), ("GH_TELEMETRY", "false"), ("NO_COLOR", "1")];

    /// <summary>Can be repeated until it works: it is published once.</summary>
    /// <returns>With its address.</returns>
    /// <exception cref="PlayerException">It is not known to be published, and what to do.</exception>
    public async Task<Report> Publish(Report report)
    {
        string Issue() => JsonSerializer.Serialize(new { title = report.Headline, body = report.Body, labels = new[] { "bug" } });
        // Last time it may have arrived without us hearing back, and since then it may have been corrected or joined to another one.
        if (report.Tried is { } tried && await Find(report, tried).ConfigureAwait(false) is var (there, body))
        {
            if (body.Trim() != report.Body.Trim()) await Ask(["--method", "PATCH", $"repos/{Repository}/issues/{there.Split('/')[^1]}", "--input", "-"], Issue()).ConfigureAwait(false);
            return Published(there);
        }
        report = book.Keep(report with { Tried = report.Tried ?? DateTimeOffset.UtcNow });
        try { return Published(Address(await Ask(["--method", "POST", $"repos/{Repository}/issues", "--input", "-"], Issue()).ConfigureAwait(false)) ?? $"https://github.com/{Repository}/issues"); }
        catch (NotSentException)
        {
            book.Keep(report with { Tried = null });
            throw;
        }

        // It is on GitHub: nothing is left to do with what is kept here.
        Report Published(string address) { book.Delete(report); return report with { Url = address }; }
    }

    /// <summary>It is certain that nothing has been published.</summary>
    private sealed class NotSentException(string message) : PlayerException(message);

    private async Task<(string Address, string Body)?> Find(Report report, DateTimeOffset tried)
    {
        var since = tried.UtcDateTime.AddHours(-1).ToString("yyyy-MM-ddTHH:mm:ssZ"); // clocks do not agree
        var issues = await Ask([$"repos/{Repository}/issues?state=all&per_page=100&since={since}"], "").ConfigureAwait(false);
        return issues.ValueKind != JsonValueKind.Array ? null : issues.EnumerateArray()
            .Select(i => i.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String && b.GetString()!.Contains(report.Mark) && Address(i) is { } address ? (address, b.GetString()!) : ((string, string)?)null)
            .FirstOrDefault(found => found is not null);
    }

    private static string? Address(JsonElement issue) =>
        issue.ValueKind == JsonValueKind.Object && issue.TryGetProperty("html_url", out var url) && url.GetString() is { } address && address.StartsWith($"https://github.com/{Repository}/", StringComparison.Ordinal) ? address : null;

    private async Task<JsonElement> Ask(string[] what, string input)
    {
        const string Kept = "Lo apuntado sigue guardado.";
        if (run(["api", "--hostname", "github.com", .. what], input) is not { } asking)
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
            "" when answer.Code == 4 => NoSession(),
            "401" => NoSession(),
            // No answer, or the one of a server in trouble: it may have arrived.
            "" or ['5', ..] => new PlayerException($"No he podido hablar con GitHub. Mira la conexión y vuelve a pulsar: no se publicará dos veces. {Kept} Detalle técnico: {detail}"),
            _ => new NotSentException($"GitHub no lo ha aceptado. Vuelve a probar dentro de un rato. {Kept} Detalle técnico: {detail}"),
        };
        static NotSentException NoSession() => new($"GitHub CLI no tiene la sesión iniciada. Abre una terminal, escribe «gh auth login» y vuelve a pulsar. {Kept}");
    }

    [GeneratedRegex(@"\(HTTP (\d{3})\)")] private static partial Regex Status();
}
