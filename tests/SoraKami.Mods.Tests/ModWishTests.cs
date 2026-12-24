using SoraKami.Games;

namespace SoraKami.Mods.Tests;

public class ModWishTests
{
    private static ModInfo Mod(string name) => new(name.ToLowerInvariant(), name, "", "https://example.com", []);
    private static readonly ModInfo[] All = [Mod("OptiScaler"), Mod("REFramework"), Mod("nioh3fps"), Mod("Nioh3Fix"), Mod("Luma")];

    [Theory]
    [InlineData("Oye, instálame el OptiScaler.", "OptiScaler")] [InlineData("OptiScaler", "OptiScaler")] [InlineData("Ponme un mod de trajes, por favor.", "trajes")]
    [InlineData("¿Me puedes descargar el Black Pearl Suit?", "Black Pearl Suit")] [InlineData("Quiero que me busques Photo Mode", "Photo Mode")] [InlineData("Claude, bájame el mod Luma, porfa", "Luma")]
    [InlineData("Instálalo.", null)] [InlineData("Ponme un mod.", null)] [InlineData("...", null)] [InlineData("", null)]
    [InlineData("No instales el OptiScaler.", null)] [InlineData("Quita el OptiScaler.", null)] [InlineData("Desinstálame Luma.", null)] [InlineData("Quítame el Luma", null)]
    [InlineData("No me lo pongas.", null)] [InlineData("Nunca instales OptiScaler.", null)] [InlineData("Desactiva el OptiScaler.", null)] [InlineData("¿Qué es OptiScaler?", null)] [InlineData("¿Cómo se instala el OptiScaler?", null)]
    [InlineData("No Vignette", "No Vignette")] [InlineData("Instálame el No Intro", "No Intro")]
    public void What_is_asked_for_without_the_asking(string words, string? wish) => Assert.Equal(wish, ModWish.Of(words));

    [Theory]
    [InlineData("OptiScaler", "OptiScaler")] [InlineData("Opti Escaler", "OptiScaler")] [InlineData("Octis Caler", "OptiScaler")] [InlineData("optiscáler ese", "OptiScaler")]
    [InlineData("RE Framework", "REFramework")] [InlineData("Refréimwork", "REFramework")] [InlineData("Nioh 3 FPS", "nioh3fps")] [InlineData("Nio 3 Fix", "Nioh3Fix")] [InlineData("Luna", "Luma")]
    [InlineData("nioh3f", null)] // it could be either
    [InlineData("trajes", null)] [InlineData("Photo Mode", null)] [InlineData("una", null)] [InlineData("plumas", null)] [InlineData("traje de luna", null)]
    public void The_recommended_one_that_sounds_like_it(string wish, string? name) => Assert.Equal(name, ModWish.Among(All, wish)?.Name);
}
