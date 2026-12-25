using System.Text.Json;
using System.Xml.Linq;

namespace SoraKami.Architecture.Tests;

/// <summary>Keeps the monolith modular. If one of these fails, move the code instead of relaxing the rule.</summary>
public class ModuleTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "SoraKami.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Run the tests from inside the repository.");
    }

    [Theory]
    [InlineData("Games", new string[0])]
    [InlineData("Performance", new[] { "Games" })]
    [InlineData("Mods", new[] { "Games" })]
    [InlineData("Trophies", new[] { "Games" })]
    [InlineData("Voice", new[] { "Games" })]
    [InlineData("Reports", new[] { "Games" })]
    [InlineData("Assistant", new[] { "Games" })]
    [InlineData("Updates", new[] { "Games" })]
    [InlineData("Windows", new[] { "Games", "Performance" })]
    public void A_module_only_knows_the_modules_it_may(string module, string[] allowed)
    {
        var project = XDocument.Load(Path.Combine(Root, "src", $"SoraKami.{module}", $"SoraKami.{module}.csproj"));
        var used = project.Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')).Replace("SoraKami.", ""));
        Assert.Empty(used.Except(allowed));
    }

    [Fact]
    public void No_game_is_mentioned_in_the_code()
    {
        var games = Path.Combine(Root, "games");
        if (!Directory.Exists(games)) return;
        var names = Directory.GetFiles(games, "game.json", SearchOption.AllDirectories).SelectMany(f =>
        {
            using var json = JsonDocument.Parse(File.ReadAllText(f));
            return new[] { Path.GetFileName(Path.GetDirectoryName(f)!), json.RootElement.GetProperty("name").GetString()! };
        }).ToArray();

        var guilty = from file in Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.*", SearchOption.AllDirectories)
                     where Path.GetExtension(file) is ".cs" or ".axaml" && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     let text = File.ReadAllText(file)
                     from name in names
                     where text.Contains(name, StringComparison.OrdinalIgnoreCase)
                     select $"{Path.GetRelativePath(Root, file)}: {name}";
        Assert.True(!guilty.Any(), "src/ must work for any game, so it cannot name one. Move what is specific to games/<id>/:\n" + string.Join("\n", guilty));
    }

    [Fact]
    public void Every_module_explains_itself()
    {
        foreach (var dir in Directory.GetDirectories(Path.Combine(Root, "src")).Where(d => Directory.EnumerateFiles(d, "*.csproj").Any())) // git leaves the bin and obj of a module that has changed its name
            Assert.True(File.Exists(Path.Combine(dir, "README.md")), $"{Path.GetFileName(dir)} has no README.md");
    }
}
