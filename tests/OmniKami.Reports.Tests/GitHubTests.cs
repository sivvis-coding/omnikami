using System.Text.Json;
using OmniKami.Games;

namespace OmniKami.Reports.Tests;

public sealed class GitHubTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("omnikami-reports-").FullName;
    private readonly ReportBook _book;
    private readonly List<(string Arguments, string Input)> _asked = [];

    public GitHubTests() => _book = new(_folder, new Cleaner("", "", ""));
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Issue = $$"""{"html_url":"https://github.com/{{GitHub.Repository}}/issues/12"}""";

    /// <summary>A GitHub that gives these answers in turn.</summary>
    private GitHub Answering(params (int, string, string)[] answers) => new(_book, (arguments, input) =>
    {
        _asked.Add((string.Join(' ', arguments), input));
        return Task.FromResult(answers[_asked.Count - 1]);
    });

    private Task<Report> Publish(GitHub github) => github.Publish(_book.Pending()[0]);

    [Fact]
    public async Task Publishes_what_the_player_saw_and_nothing_else()
    {
        var report = _book.Add("El panel no se cierra. Pulso B y nada.", ["40 FPS"]);

        var published = await Publish(Answering((0, Issue, "")));

        var (arguments, input) = Assert.Single(_asked);
        Assert.Equal($"api --hostname github.com --method POST repos/{GitHub.Repository}/issues --input -", arguments);
        using var sent = JsonDocument.Parse(input);
        Assert.Equal(report.Headline, sent.RootElement.GetProperty("title").GetString());
        Assert.Equal(report.Body, sent.RootElement.GetProperty("body").GetString());
        Assert.Equal($"https://github.com/{GitHub.Repository}/issues/12", published.Url);
        Assert.Empty(_book.Pending());
    }

    [Fact]
    public async Task If_the_answer_never_came_back_it_is_not_published_twice()
    {
        var report = _book.Add("El panel no se cierra.", []);
        var lost = (1, "", "Post \"https://api.github.com\": connection reset");
        var there = JsonSerializer.Serialize(new[]
        {
            new { body = (string?)null, html_url = "https://github.com/otra" },
            new { body = (string?)report.Body, html_url = $"https://github.com/{GitHub.Repository}/issues/12" },
        });
        var github = Answering(lost, (0, there, ""));

        var error = await Assert.ThrowsAnyAsync<PlayerException>(() => Publish(github));
        Assert.Contains("no se publicará dos veces", error.Message);
        Assert.Single(_book.Pending());

        Assert.EndsWith("/issues/12", (await Publish(github)).Url);
        Assert.DoesNotContain("POST", _asked[1].Arguments);
        Assert.Equal(2, _asked.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_has_been_changed_since_the_answer_was_lost_arrives_too(bool joined)
    {
        var first = _book.Add("El panel no se cierra.", ["40 FPS"]);
        var second = _book.Add("El mapa no carga.", ["55 FPS"]);
        var github = Answering((1, "", "dial tcp: i/o timeout"), (0, JsonSerializer.Serialize(new[] { new { body = first.Body, html_url = $"https://github.com/{GitHub.Repository}/issues/12" } }), ""), (0, Issue, ""));
        await Assert.ThrowsAnyAsync<PlayerException>(() => github.Publish(first));
        first = _book.Pending().Single(r => r.Id == first.Id);

        var changed = joined ? _book.Join(first, second) : _book.Keep(first with { Text = "El panel no se cierra con B." });
        Assert.EndsWith("/issues/12", (await github.Publish(changed)).Url);

        Assert.Equal($"api --hostname github.com --method PATCH repos/{GitHub.Repository}/issues/12 --input -", _asked[2].Arguments);
        using var sent = JsonDocument.Parse(_asked[2].Input);
        Assert.Equal(changed.Body, sent.RootElement.GetProperty("body").GetString());
        Assert.DoesNotContain(_book.Pending(), r => r.Id == changed.Id);
    }

    [Fact]
    public async Task If_it_never_arrived_it_is_published_the_next_time()
    {
        _book.Add("El panel no se cierra.", []);
        var github = Answering((1, "", "dial tcp: i/o timeout"), (0, "[]", ""), (0, Issue, ""));

        await Assert.ThrowsAnyAsync<PlayerException>(() => Publish(github));
        await Publish(github);

        Assert.Empty(_book.Pending());
        Assert.Contains("POST", _asked[2].Arguments);
    }

    [Theory]
    [InlineData(4, "To get started with GitHub CLI, please run:  gh auth login", "gh auth login")]
    [InlineData(1, "gh: Bad credentials (HTTP 401)", "gh auth login")]
    [InlineData(1, "Get \"https://api.github.com/x\": dial tcp: i/o timeout", "Mira la conexión")]
    [InlineData(1, "gh: Server Error (HTTP 502)", "Mira la conexión")] // whoever stands before GitHub says so when it takes too long
    [InlineData(1, "gh: Issues are disabled for this repo (HTTP 410)", "GitHub no lo ha aceptado. Vuelve a probar")]
    public async Task Says_what_to_do_and_keeps_the_report(int code, string said, string advice)
    {
        _book.Add("El panel no se cierra.", []);
        var error = await Assert.ThrowsAnyAsync<PlayerException>(() => Publish(Answering((code, "", said))));
        Assert.Contains(advice, error.Message);
        Assert.Contains("sigue guardado", error.Message);
        // When it is certain that it was not sent, it can still be joined to another one.
        Assert.Equal(advice == "Mira la conexión", Assert.Single(_book.Pending()).Tried is not null);
    }

    [Fact]
    public async Task Without_the_GitHub_program_it_tells_how_to_get_it()
    {
        _book.Add("El panel no se cierra.", []);
        var error = await Assert.ThrowsAnyAsync<PlayerException>(() => Publish(new GitHub(_book, (_, _) => null)));
        Assert.Contains("cli.github.com", error.Message);
        Assert.Null(Assert.Single(_book.Pending()).Tried);
    }

    [Theory]
    [InlineData("""{"html_url":"https://example.com/otra"}""")]
    [InlineData("not json")]
    public async Task An_odd_answer_does_not_send_the_player_somewhere_else(string answer)
    {
        _book.Add("El panel no se cierra.", []);
        Assert.Equal($"https://github.com/{GitHub.Repository}/issues", (await Publish(Answering((0, answer, "")))).Url);
    }
}
