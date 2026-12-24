namespace SoraKami.Assistant.Tests;

public class AnswerTests
{
    private const string Sharper = """<propuesta>{"para":"imagen","ris":"50"}</propuesta>""";

    [Theory]
    [InlineData("Va bien así.", "Va bien así.", null)]
    [InlineData(Sharper + "\n\nSe verá más nítido.", "Se verá más nítido.", "para=imagen, ris=50")]
    [InlineData("""<propuesta>{ "ris": 50, "afmf": true, "limite": false, "sharpness": 0.5 }</propuesta>Vale.""", "Vale.", "ris=50, afmf=sí, limite=no, sharpness=0.5")]
    [InlineData("Se verá más nítido. " + Sharper, "Se verá más nítido.", "para=imagen, ris=50")]
    [InlineData(Sharper + """Mejor así.<propuesta>{"ris":"90"}</propuesta>""", "Mejor así.", "para=imagen, ris=50")] // the player sees one, and it is the first
    [InlineData("<propuesta>{}</propuesta>Vale.", "Vale.", "")]
    [InlineData("Va a <40 FPS.", "Va a <40 FPS.", null)]
    public void Takes_what_it_proposes_out_of_what_it_says(string written, string text, string? proposed)
    {
        var all = Answer.From(written, whole: true);
        Assert.Equal((text, proposed), (all.Text, all.Proposed is { } p ? string.Join(", ", p.Select(o => $"{o.Key}={o.Value}")) : null));

        // It comes in pieces, cut anywhere.
        for (int length = 0; length < written.Length; length++)
        {
            var until = Answer.From(written[..length], whole: false);
            Assert.StartsWith(until.Text.TrimEnd(), text);
            Assert.True(until.Proposed is null || until.Proposed.Count == all.Proposed!.Count);
        }
    }

    [Theory]
    [InlineData("""<propuesta>{"ris":"50"</propuesta>Vale.""")]
    [InlineData("""<propuesta>ris 50</propuesta>Vale.""")]
    [InlineData("""<propuesta>["ris"]</propuesta>Vale.""")]
    [InlineData("""<propuesta>{"ris":null}</propuesta>Vale.""")]
    [InlineData("""<propuesta>{"ris":{"valor":50}}</propuesta>Vale.""")]
    [InlineData("<propuesta></propuesta>Vale.")]
    public void What_makes_no_sense_is_not_guessed(string written)
    {
        Assert.Throws<AssistantException>(() => Answer.From(written, whole: true));
        Assert.Throws<AssistantException>(() => Answer.From(written, whole: false)); // before anything is read aloud
    }

    [Fact]
    public void One_that_never_ends_is_not_a_proposal()
    {
        Assert.Equal(new Answer("Vale. "), Answer.From("""Vale. <propuesta>{"ris":"50"}""", whole: false));
        Assert.Throws<AssistantException>(() => Answer.From("""Vale. <propuesta>{"ris":"50"}""", whole: true));
    }
}
