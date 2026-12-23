using OmniKami.Games;

namespace OmniKami.Reports.Tests;

public sealed class ReportBookTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("omnikami-reports-").FullName;
    private readonly ReportBook _book;

    public ReportBookTests() => _book = new(_folder, new Cleaner("lucia", "ALLY-DE-LUCIA", @"C:\Users\lucia"));
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void What_is_noted_is_there_when_the_app_opens_again()
    {
        var first = _book.Add("El panel no se cierra.", ["OmniKami 0.1.3"]);
        var second = _book.Add("Y va a tirones.", []);

        var pending = new ReportBook(_folder, new Cleaner("", "", "")).Pending();

        Assert.Equal([first.Id, second.Id], pending.Select(r => r.Id));
        Assert.Equal(["OmniKami 0.1.3"], pending[0].Facts);
    }

    [Fact]
    public void What_says_who_they_are_never_reaches_the_disk()
    {
        _book.Add("Soy Lucía y no se cierra.", [@"Último error: no se puede abrir C:\Users\lucia\x.json", "ALLY-DE-LUCIA"]);
        var written = File.ReadAllText(Assert.Single(Directory.GetFiles(_folder)));
        Assert.DoesNotContain("luc", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Users", written);
    }

    [Fact]
    public void One_that_another_program_is_using_does_not_hide_the_others()
    {
        var (one, _) = (_book.Add("Uno.", []), _book.Add("Dos.", []));
        using (new FileStream(Path.Combine(_folder, one.Id + ".json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal("Dos.", Assert.Single(_book.Pending()).Text);
        Assert.Equal(2, _book.Pending().Count);
    }

    [Fact]
    public async Task Can_be_read_while_it_is_written()
    {
        var report = _book.Add("Uno.", []);
        var writing = Task.Run(() => { for (int i = 0; i < 200; i++) _book.Keep(report with { Text = $"Uno {i}." }); });
        while (!writing.IsCompleted) Assert.Single(_book.Pending());
        await writing;
        Assert.Equal("Uno 199.", Assert.Single(_book.Pending()).Text);
    }

    [Fact]
    public void A_damaged_file_does_not_hide_the_others()
    {
        _book.Add("El panel no se cierra.", []);
        var good = File.ReadAllText(Assert.Single(Directory.GetFiles(_folder)));
        void Put(string name, string text) => File.WriteAllText(Path.Combine(_folder, name + ".json"), text);
        Put($"{Guid.NewGuid():N}", "{ rot");
        Put($"{Guid.NewGuid():N}", "{}");
        Put($"{Guid.NewGuid():N}", good.Replace("[]", "[null]"));
        Put("Mis cosas", good); // its name would be published
        Assert.Contains("[]", good);
        Assert.Single(_book.Pending());
    }

    [Theory]
    [InlineData("se ha cerrado el panel al pulsar el botón B. Y luego nada.", "Se ha cerrado el panel al pulsar el botón B")]
    [InlineData("¿por qué se cierra el panel? No lo entiendo", "¿por qué se cierra el panel?")]
    [InlineData("Hola. El panel no se cierra al pulsar B", "Hola. El panel no se cierra al pulsar B")]
    [InlineData("   ", "Sin título")]
    [InlineData("El contador de fotogramas se queda congelado cada vez que vuelvo del escritorio al juego", "El contador de fotogramas se queda congelado cada vez que vuelvo del escritorio…")]
    public void The_title_is_the_first_sentence(string text, string title) =>
        Assert.Equal(title, new Report("1", default, text, []).Headline);

    [Fact]
    public void Nothing_in_the_facts_is_read_as_a_sign_by_GitHub()
    {
        var body = new Report("1", default, "No va.", ["Juego: ``` @alguien #1"]).Body;
        Assert.Equal("No va.\n\n```text\nJuego: ''' @alguien #1\n```\n\n<!-- omnikami:1 -->\n", body);
    }

    [Fact]
    public void Two_about_the_same_become_one()
    {
        var first = _book.Add("El panel no se cierra.", ["40 FPS"]);
        var second = _book.Add("Con el botón B tampoco.", ["55 FPS"]);

        var joined = _book.Join(first, second);

        Assert.Equal([joined.Id], _book.Pending().Select(r => r.Id));
        Assert.Equal("El panel no se cierra.\n\nCon el botón B tampoco.", joined.Text);
        Assert.Equal(["40 FPS", "", "55 FPS"], joined.Facts);
        Assert.Equal(first.When, joined.When);
    }

    [Fact]
    public void The_one_that_may_be_published_goes_on_being_the_same()
    {
        var first = _book.Add("El panel no se cierra.", []);
        var sent = _book.Keep(_book.Add("Con el botón B tampoco.", []) with { Tried = DateTimeOffset.UtcNow });

        Assert.Equal(sent.Id, _book.Join(first, sent).Id);

        var other = _book.Keep(_book.Add("Otro.", []) with { Tried = DateTimeOffset.UtcNow });
        Assert.Throws<PlayerException>(() => _book.Join(_book.Pending()[0], other));
    }

    [Fact]
    public void What_is_deleted_is_gone()
    {
        _book.Delete(_book.Add("El panel no se cierra.", []));
        Assert.Empty(_book.Pending());
    }
}
