namespace OmniKami.Voice.Tests;

public class EarTests
{
    [Fact]
    public async Task What_it_needs_to_run_travels_inside_the_program()
    {
        if (!OperatingSystem.IsWindows()) return; // only what Windows needs is there
        var folder = Directory.CreateTempSubdirectory("omnikami-ear").FullName;
        using var ear = new Ear(Path.Combine(folder, "missing.bin"), folder);
        Assert.Empty(ear.Talking(new float[2 * Listener.Rate]));
        await Assert.ThrowsAsync<VoiceException>(() => ear.Understand(new float[2 * Listener.Rate]));
    }
}
