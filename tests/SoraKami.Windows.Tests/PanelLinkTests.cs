using Microsoft.Win32;

namespace SoraKami.Windows.Tests;

public class PanelLinkTests
{
    [Fact]
    public void Only_that_address_opens_the_panel() => Assert.Equal(Linked.Panel, PanelLink.Read(["sorakami:panel"]));

    /// <summary>Windows puts the link where it says %1 without looking at it, so what it brings may become several arguments.</summary>
    [Theory]
    [InlineData("sorakami:")]
    [InlineData("sorakami:panel/")]
    [InlineData("sorakami:panel?talk=1")]
    [InlineData("sorakami:PANEL")]
    [InlineData("SoraKami:quit")]
    [InlineData(" sorakami:panel")]
    [InlineData("sorakami://panel")]
    [InlineData("sorakami:panel", "--replace")]
    [InlineData("sorakami:x", "--demo")]
    [InlineData("--background", "sorakami:panel")]
    [InlineData("--replace", "sorakami:panel", "5")]
    public void Anything_else_does_nothing(params string[] arguments) => Assert.Equal(Linked.Nothing, PanelLink.Read(arguments));

    [Theory, InlineData, InlineData("--background"), InlineData("--replace", @"C:\sorakami\SoraKami.exe", "5")]
    public void What_is_not_a_link_goes_on_as_always(params string[] arguments) => Assert.Equal(Linked.No, PanelLink.Read(arguments));

    /// <summary>In a place of its own: whoever runs the tests may be using theirs.</summary>
    [Fact]
    public void Windows_is_told_which_program_opens_it_and_nothing_is_left_afterwards()
    {
        if (!OperatingSystem.IsWindows()) return;
        const string place = @"Software\SoraKami, a test of links", exe = @"C:\Juegos d'Iván\SoraKami.exe";
        try
        {
            using var classes = Registry.CurrentUser.CreateSubKey(place);
            classes.CreateSubKey("other").Dispose();
            Assert.Null(PanelLink.Opens(classes));
            PanelLink.Put(classes, exe, on: true);
            Assert.Equal($"\"{exe}\" \"%1\"", PanelLink.Opens(classes));
            using (var scheme = classes.OpenSubKey("sorakami")) Assert.Equal("", scheme!.GetValue("URL Protocol"));
            PanelLink.Put(classes, @"D:\SoraKami.exe", on: true); // it has been moved
            Assert.Equal(PanelLink.Line(@"D:\SoraKami.exe"), PanelLink.Opens(classes));
            PanelLink.Put(classes, exe, on: false);
            PanelLink.Put(classes, exe, on: false);
            Assert.Equal(["other"], classes.GetSubKeyNames());
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(place, throwOnMissingSubKey: false); }
    }
}
