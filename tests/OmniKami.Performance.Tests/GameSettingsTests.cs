using System.Text;
using OmniKami.Games;
using OmniKami.Performance.Settings;

namespace OmniKami.Performance.Tests;

public class GameSettingsTests : InFolder
{
    private string File_ => Path.Combine(_root, "config");
    private bool _open;

    private const string Xml = "<?xml version=\"1.0\"?>\r\n<!-- mine -->\r\n<config>\r\n  <GI>HIGH</GI><NEW x='1'>?</NEW>\r\n  <MIN> 25 </MIN>\r\n  <PRESET>HIGH_QUALITY</PRESET>\r\n</config>\r\n";
    private const string Ini = "; mine\r\n[/Script/Engine.GameUserSettings]\r\nGI=HIGH\r\nMIN = 25\r\nPRESET=HIGH_QUALITY\r\nPaths=(A=1,B=\"x\")\r\n[Other]\r\nGI=keep\r\n";
    private const string Json = "{\n  // mine\n  \"other\": { \"GI\": \"keep\", \"list\": [1, {\"GI\": 2}] },\n  \"video\": { \"GI\": \"HIGH\", \"ñ\": \"é\", \"MIN\": 25, \"PRESET\": \"HIGH_QUALITY\" },\n}\n";

    private GameSettings Make(SettingsFormat format, string text, Encoding? encoding = null)
    {
        File.WriteAllText(File_, text, encoding ?? new UTF8Encoding(false));
        var prefix = format switch { SettingsFormat.Ini => "/Script/Engine.GameUserSettings/", SettingsFormat.Json => "video/", _ => "" };
        return new(new("%GAME%/config.xml", format, new Dictionary<Option, OptionMap>
        {
            [Option.GlobalIllumination] = new(prefix + "GI", ["LIGHT", "HIGH"]),
            [Option.RenderScaleMin] = new(prefix + "MIN", Min: 25, Max: 100, Step: 5),
            [Option.Preset] = new(prefix + "PRESET", ["CUSTOM", "HIGH_QUALITY"]),
            [Option.Shadows] = new(prefix + "NOT_THERE", ["LOW"]),
        }, new Dictionary<Option, string> { [Option.Preset] = "CUSTOM" }), File_, Path.Combine(_root, "store"), () => _open);
    }

    public static TheoryData<SettingsFormat, string> All => new() { { SettingsFormat.Xml, Xml }, { SettingsFormat.Ini, Ini }, { SettingsFormat.Json, Json } };
    private static Dictionary<Option, string> Set(string gi, string min) => new() { [Option.GlobalIllumination] = gi, [Option.RenderScaleMin] = min };

    [Theory, MemberData(nameof(All))]
    public void Changes_only_what_it_should_and_restores_the_exact_file(SettingsFormat format, string text)
    {
        var s = Make(format, text);
        var before = File.ReadAllBytes(File_);
        Assert.Equal(("HIGH", "25"), (s.Read()[Option.GlobalIllumination], s.Read()[Option.RenderScaleMin]));
        Assert.False(s.Read().ContainsKey(Option.Shadows));

        s.Apply(Set("LIGHT", "60"));
        Assert.Equal(("LIGHT", "60", "CUSTOM"), (s.Read()[Option.GlobalIllumination], s.Read()[Option.RenderScaleMin], s.Read()[Option.Preset]));
        var expected = format == SettingsFormat.Xml ? text.Replace(" 25 ", "60") : text.Replace("25", "60");
        expected = expected.Replace("HIGH_QUALITY", "CUSTOM").Replace(">HIGH<", ">LIGHT<").Replace("GI=HIGH", "GI=LIGHT").Replace("\"HIGH\"", "\"LIGHT\"");
        Assert.Equal(expected, File.ReadAllText(File_));

        s.Apply(Set("LIGHT", "70")); // a second change must not make the first one "the original"
        s.Restore();
        Assert.Equal(before, File.ReadAllBytes(File_));
        Assert.False(s.CanRestore);
    }

    [Theory, MemberData(nameof(All))]
    public void Restoring_respects_what_the_player_changed_since(SettingsFormat format, string text)
    {
        var s = Make(format, text);
        s.Apply(Set("LIGHT", "60"));
        File.WriteAllText(File_, File.ReadAllText(File_).Replace("60", "80").Replace("mine", "yours"));
        var promised = s.Read(restored: true);
        s.Restore();
        Assert.Equal(promised, s.Read());
        Assert.Equal(("HIGH", "80"), (s.Read()[Option.GlobalIllumination], s.Read()[Option.RenderScaleMin]));
        Assert.Contains("yours", File.ReadAllText(File_));
    }

    [Theory, MemberData(nameof(All))]
    public void A_second_change_does_not_forget_what_the_player_did_in_between(SettingsFormat format, string text)
    {
        var s = Make(format, text);
        s.Apply(Set("LIGHT", "60"));
        File.WriteAllText(File_, File.ReadAllText(File_).Replace("60", "80").Replace("mine", "yours")); // in the game's own menu
        s.Apply(Set("LIGHT", "50"));
        s.Apply(Set("LIGHT", "40")); // nor a third one
        s.Restore();
        Assert.Equal(("HIGH", "80", "HIGH_QUALITY"), (s.Read()[Option.GlobalIllumination], s.Read()[Option.RenderScaleMin], s.Read()[Option.Preset]));
        Assert.Contains("yours", File.ReadAllText(File_));
    }

    [Theory, MemberData(nameof(All))]
    public void A_change_that_could_not_be_written_does_not_lose_what_the_player_had(SettingsFormat format, string text)
    {
        var s = Make(format, text);
        var had = s.Read();
        Directory.CreateDirectory(File_ + ".omnikami");
        Assert.ThrowsAny<Exception>(() => s.Apply(Set("LIGHT", "60")));
        Assert.False(s.CanRestore); // nothing has changed
        Directory.Delete(File_ + ".omnikami");
        s.Apply(Set("LIGHT", "60"));
        Directory.CreateDirectory(File_ + ".omnikami"); // the disk is full, or somebody has the file open
        Assert.ThrowsAny<Exception>(() => s.Apply(Set("LIGHT", "70")));
        Assert.Equal(had, s.Read(restored: true));
        Directory.Delete(File_ + ".omnikami");
        s.Apply(Set("LIGHT", "70")); // it is tried again when the next game is closed
        s.Restore();
        Assert.Equal(text, File.ReadAllText(File_));
    }

    [Theory, MemberData(nameof(All))]
    public void The_game_may_write_our_numbers_in_its_own_way(SettingsFormat format, string text)
    {
        var s = Make(format, text);
        void Rewritten(string number) => File.WriteAllText(File_, File.ReadAllText(File_).Replace(number, $"{number}.000000"));
        s.Apply(Set("LIGHT", "60"));
        Rewritten("60");
        Assert.Equal("25", s.Read(restored: true)[Option.RenderScaleMin]);
        s.Apply(Set("LIGHT", "70")); // the 60 was still ours
        Rewritten("70");
        s.Restore();
        Assert.Equal("25", s.Read()[Option.RenderScaleMin]);

        Rewritten("25");
        s.Apply(Set("LIGHT", "60"));
        s.Apply(Set("HIGH", "25"));
        Assert.Equal(("25.000000", false), (s.Read()[Option.RenderScaleMin], s.CanRestore)); // nothing is left of what had changed
    }

    [Fact]
    public void Repeated_keys_and_names_that_look_alike_are_left_alone()
    {
        // How Unreal writes them: lists as repeated keys, paths between quotes, and names that start like others.
        const string text = "[/Script/Engine.GameUserSettings]\r\nGIOld=HIGH\r\nStep=1.0\r\nStep=2.0\r\nMonitor=\"\\\\.\\DISPLAY1\"\r\nGI=HIGH\r\nMINIMUM=25\r\nMIN=25\r\nPRESET=CUSTOM\r\nEmpty=\r\n\r\n[Other]\r\nMIN=25";
        var s = Make(SettingsFormat.Ini, text);
        s.Apply(Set("LIGHT", "60"));
        Assert.Equal(text.Replace("\r\nGI=HIGH", "\r\nGI=LIGHT").Replace("\r\nMIN=25\r\nP", "\r\nMIN=60\r\nP"), File.ReadAllText(File_));
        s.Restore();
        Assert.Equal(text, File.ReadAllText(File_));
    }

    [Fact]
    public void Another_file_of_the_same_game_has_its_own_way_back()
    {
        var s = Make(SettingsFormat.Xml, Xml);
        s.Apply(Set("LIGHT", "60"));
        var other = Path.Combine(_root, "other");
        File.WriteAllText(other, Xml.Replace("25", "35"));
        var file = new SettingsFile("%GAME%/config.xml", SettingsFormat.Xml, new Dictionary<Option, OptionMap> { [Option.RenderScaleMin] = new("MIN", Min: 25, Max: 100) });
        var o = new GameSettings(file, other, Path.Combine(_root, "store"), () => false);
        Assert.False(o.CanRestore);
        o.Restore();
        Assert.Equal("35", o.Read()[Option.RenderScaleMin]);
        Assert.True(s.CanRestore);
    }

    [Fact]
    public void Keeps_the_encoding()
    {
        var s = Make(SettingsFormat.Ini, Ini, Encoding.Unicode);
        s.Apply(Set("LIGHT", "60"));
        Assert.Equal([0xFF, 0xFE], File.ReadAllBytes(File_)[..2]);
        Assert.Equal("LIGHT", s.Read()[Option.GlobalIllumination]);
    }

    [Fact]
    public void Refuses_while_the_game_is_open()
    {
        var s = Make(SettingsFormat.Xml, Xml);
        _open = true;
        Assert.Contains("Cierra el juego", Assert.Throws<SettingsException>(() => s.Apply(Set("LIGHT", "60"))).Message);
        Assert.Equal(Xml, File.ReadAllText(File_));
    }

    [Fact]
    public void Refuses_a_file_that_somebody_has_protected()
    {
        var s = Make(SettingsFormat.Xml, Xml);
        File.SetAttributes(File_, FileAttributes.ReadOnly);
        Assert.Contains("«solo lectura»", Assert.Throws<SettingsException>(() => s.Apply(Set("LIGHT", "60"))).Message);
        Assert.Equal((Xml, false), (File.ReadAllText(File_), s.CanRestore));
    }

    [Theory]
    [InlineData("%LOCALAPPDATA%/Studio/Game/config.xml", "Studio/Game/config.xml")]
    [InlineData("%LOCALAPPDATA%/Game/Saved/Config/Windows/GameUserSettings.ini", "Game/…/GameUserSettings.ini")]
    [InlineData("%APPDATA%\\Chat\\settings.json", "Chat/settings.json")]
    [InlineData("%GAME%/settings.ini", "settings.ini")]
    [InlineData("%DOCUMENTS%/My Games/Game/Saved/Config/Windows/GameUserSettings.ini", "Game/…/GameUserSettings.ini")] // there everybody has a folder
    [InlineData("%DOCUMENTS%/My Games/Game/config.xml", "My Games/Game/config.xml")]
    [InlineData("%LOCALAPPDATA%/Packages/Microsoft.WindowsTerminal_8wekyb3d8bbwe/LocalState/settings.json", "Microsoft.WindowsTerminal_8wekyb3d8bbwe/LocalState/settings.json")]
    [InlineData("%LOCALAPPDATA%\\packages\\Other.Program\\LocalState\\a\\settings.json", "Other.Program/…/settings.json")]
    [InlineData("%LOCALAPPDATA%/Programs/Other Program/resources/app/settings.json", "Other Program/…/settings.json")]
    public void Says_whose_file_it_is(string written, string told) =>
        Assert.Equal(told, new GameSettings(new(written, SettingsFormat.Ini, new Dictionary<Option, OptionMap>()), File_, _root, () => false).Where);

    [Theory] // the folder has the words of another version of the game
    [InlineData("2")] [InlineData("null")] [InlineData("true")]
    public void The_game_can_always_read_its_file_afterwards(string now)
    {
        var text = Json.Replace("\"HIGH\"", now);
        var s = Make(SettingsFormat.Json, text);
        Assert.Contains("«LIGHT»", Assert.Throws<SettingsException>(() => s.Apply(Set("LIGHT", "60"))).Message);
        Assert.Equal((text, false), (File.ReadAllText(File_), s.CanRestore));
    }

    [Fact]
    public void And_also_after_putting_back_what_it_had()
    {
        var s = Make(SettingsFormat.Json, Json.Replace("25", "\"auto\""));
        s.Apply(Set("LIGHT", "60"));
        File.WriteAllText(File_, File.ReadAllText(File_).Replace("\"60\"", "60")); // the game writes our number in its own way
        s.Restore();
        Assert.Equal(("HIGH", "60"), (s.Read()[Option.GlobalIllumination], s.Read()[Option.RenderScaleMin])); // ours is better than one that cannot be read
    }

    [Fact]
    public void A_file_with_half_a_character_is_damaged() =>
        Assert.Contains("dañado", Assert.Throws<SettingsException>(() => Make(SettingsFormat.Json, Json.Replace("\"HIGH\"", "\"\\ud800\"")).Read()).Message);

    [Fact]
    public void Refuses_values_the_game_does_not_accept()
    {
        var s = Make(SettingsFormat.Xml, Xml);
        Assert.Contains("«ULTRA»", Assert.Throws<SettingsException>(() => s.Apply(Set("ULTRA", "60"))).Message);
        Assert.Equal((Xml, false), (File.ReadAllText(File_), s.CanRestore));
    }

    [Theory, MemberData(nameof(All))]
    public void What_the_player_had_can_go_back_by_itself_although_the_folder_does_not_know_it(SettingsFormat format, string text)
    {
        var s = Make(format, text = text.Replace("\"HIGH\"", "\"ODD\"").Replace(">HIGH<", ">ODD<").Replace("\r\nGI=HIGH", "\r\nGI=ODD"));
        s.Apply(Set("LIGHT", "60"));
        Assert.Throws<SettingsException>(() => s.Apply(new Dictionary<Option, string> { [Option.GlobalIllumination] = "OTHER" }));
        s.Apply(new Dictionary<Option, string> { [Option.GlobalIllumination] = "ODD" });
        Assert.Equal(("ODD", "60", "CUSTOM"), (s.Read()[Option.GlobalIllumination], s.Read()[Option.RenderScaleMin], s.Read()[Option.Preset]));
        s.Restore();
        Assert.Equal(text, File.ReadAllText(File_));
    }

    [Theory, MemberData(nameof(All))]
    public void Once_all_of_it_is_back_nothing_is_left_of_what_came_along(SettingsFormat format, string text)
    {
        var s = Make(format, text);
        s.Apply(Set("LIGHT", "60"));
        s.Apply(new Dictionary<Option, string> { [Option.GlobalIllumination] = "HIGH" });
        Assert.True(s.CanRestore);
        s.Apply(new Dictionary<Option, string> { [Option.RenderScaleMin] = "25" });
        Assert.Equal((text, false), (File.ReadAllText(File_), s.CanRestore)); // the preset too, which nobody had asked for
    }

    [Theory, MemberData(nameof(All))]
    public void The_preset_can_be_what_is_asked_for(SettingsFormat format, string text)
    {
        var s = Make(format, text.Replace("HIGH_QUALITY", "CUSTOM"));
        s.Apply(new Dictionary<Option, string> { [Option.Preset] = "HIGH_QUALITY" });
        Assert.Equal((text, true), (File.ReadAllText(File_), s.CanRestore));
    }

    [Fact]
    public void An_option_that_the_folder_no_longer_has_does_not_stop_the_others()
    {
        var s = Make(SettingsFormat.Xml, Xml);
        Assert.Equal([Option.FilmGrain], s.Apply(new Dictionary<Option, string> { [Option.FilmGrain] = "0", [Option.GlobalIllumination] = "LIGHT" }));
        Assert.Equal("LIGHT", s.Read()[Option.GlobalIllumination]);
    }

    [Fact]
    public void Reports_options_the_file_does_not_have_and_then_writes_nothing()
    {
        var s = Make(SettingsFormat.Xml, Xml);
        Assert.Equal([Option.Shadows], s.Apply(new Dictionary<Option, string> { [Option.Shadows] = "LOW" }));
        Assert.Equal(Xml, File.ReadAllText(File_));
        Assert.False(s.CanRestore);

        s.Apply(Set("LIGHT", "60"));
        var chosen = File.ReadAllText(File_).Replace("CUSTOM", "HIGH_QUALITY"); // by the player, in the game
        File.WriteAllText(File_, chosen);
        s.Apply(new Dictionary<Option, string> { [Option.Shadows] = "LOW" });
        Assert.Equal(chosen, File.ReadAllText(File_));
    }

    [Theory]
    [InlineData(SettingsFormat.Xml, "<config><GI>HIGH</")]
    [InlineData(SettingsFormat.Json, "{ \"video\": { \"GI\": ")]
    public void A_damaged_file_is_explained_and_left_alone(SettingsFormat format, string text)
    {
        var s = Make(format, text);
        Assert.Contains("dañado", Assert.Throws<SettingsException>(() => s.Apply(Set("LIGHT", "60"))).Message);
        Assert.Equal(text, File.ReadAllText(File_));
    }

    [Fact]
    public void A_game_that_was_never_opened_has_no_settings()
    {
        var s = Make(SettingsFormat.Xml, Xml);
        File.Delete(File_);
        Assert.Empty(s.Read());
        Assert.Contains("Ábrelo una vez", Assert.Throws<SettingsException>(() => s.Apply(Set("LIGHT", "60"))).Message);
    }
}
