using System.Net;
using OmniKami.Games;
using OmniKami.Trophies;

namespace OmniKami.Trophies.Tests;

public class TrophyTests
{
    private const string Reply = """
        { "response": { "achievements": [
          { "internal_name": "A", "localized_name": "Fácil", "localized_desc": "Empieza.", "hidden": false, "player_percent_unlocked": "94.5" },
          { "internal_name": "B", "localized_name": "Kodama", "localized_desc": "Todos.", "hidden": false, "player_percent_unlocked": "23.9", "min_progress_int": 0, "max_progress_int": 4 },
          { "internal_name": "C", "localized_name": "Secreto", "localized_desc": "Jefe.", "hidden": true, "player_percent_unlocked": "60" },
          { "internal_name": "D", "localized_name": "Se pierde", "localized_desc": "Ojo.", "hidden": false, "player_percent_unlocked": "1.2" },
          { "internal_name": "E", "localized_name": "" } ] } }
        """;

    private readonly string _dir = Directory.CreateTempSubdirectory("ok").FullName;
    private readonly GameProfile _game = GameProfile.Generic("Demo", "Demo.exe", 10) with
    {
        Trophies = new Dictionary<string, TrophyGuide> { ["D"] = new(How: "Antes del final.", Missable: true) },
    };

    private sealed class Fake(Func<string> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer()) });
    }
    private static SteamTrophies Steam(Func<string> answer) => new(new HttpClient(new Fake(answer)));

    private async Task<TrophyList> Loaded(string reply = Reply)
    {
        var list = new TrophyList(_game, _dir);
        Assert.True(await list.Refresh(Steam(() => reply)));
        return list;
    }

    [Fact]
    public async Task Skips_entries_without_a_name()
    {
        var list = await Loaded();
        Assert.Equal((0, 4), list.Score);
        Assert.Equal(4, list.Show(TrophyFilter.All).Single(v => v.Trophy.Id == "B").Trophy.Target);
    }

    [Fact]
    public async Task Suggests_missable_first_then_the_most_common_and_never_spoils()
    {
        var list = await Loaded();
        Assert.Equal(["D", "A", "B"], list.Next().Select(v => v.Trophy.Id));
        list.Progress.Set("C", new(Revealed: true));
        Assert.Contains("C", list.Next(4).Select(v => v.Trophy.Id));
    }

    [Fact]
    public async Task Works_without_a_connection_after_the_first_time()
    {
        await Loaded();
        var offline = new TrophyList(_game, _dir);
        offline.LoadSaved();
        Assert.False(await offline.Refresh(Steam(() => throw new HttpRequestException("no network"))));
        Assert.Equal(4, offline.Score.Total);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "response": {} }""")]
    [InlineData("<html>busy</html>")]
    public async Task A_useless_answer_from_Steam_does_not_erase_the_list(string reply)
    {
        var list = await Loaded();
        Assert.False(await list.Refresh(Steam(() => reply)));
        Assert.Equal(4, list.Score.Total);
    }

    [Fact]
    public async Task New_trophies_from_a_DLC_keep_what_was_marked()
    {
        var list = await Loaded();
        list.Progress.SetDone(list.Show(TrophyFilter.All)[0].Trophy, true);
        await list.Refresh(Steam(() => Reply.Replace("\"internal_name\": \"C\"", "\"internal_name\": \"DLC1\"")));
        Assert.Equal((1, 4), list.Score);
        Assert.Equal((1, 4), new Func<(int, int)>(() => { var again = new TrophyList(_game, _dir); again.LoadSaved(); return again.Score; })());
    }

    [Fact]
    public async Task A_counter_marks_the_trophy_when_it_is_full_and_only_then()
    {
        var list = await Loaded();
        var b = list.Show(TrophyFilter.Counters).Single().Trophy;
        for (int i = 0; i < 3; i++) list.Progress.Count(b, 1);
        Assert.False(list.Progress["B"].Done);
        list.Progress.Count(b, 5);
        Assert.Equal((4, true), (list.Progress["B"].Count, list.Progress["B"].Done));
        list.Progress.Count(b, -1);
        Assert.False(list.Progress["B"].Done);
        list.Progress.SetDone(b, true);
        list.Progress.SetDone(b, false);
        Assert.Equal(0, list.Progress["B"].Count); // otherwise it would look full and not done
    }

    [Fact]
    public void A_damaged_file_falls_back_to_the_previous_one()
    {
        var path = Path.Combine(_dir, "p.json");
        var p = new TrophyProgress(path);
        p.Set("A", new(true));
        p.Set("B", new(true));
        File.WriteAllText(path, "{\"A\":");
        Assert.True(new TrophyProgress(path)["A"].Done);
    }
}
