using SoraKami.Performance;

namespace SoraKami.Performance.Tests;

public class FrameTests
{
    internal static Frame[] Steady(double ms, int n = 300, double gpu = 0, double cpu = 0, bool generated = false) =>
        [.. Enumerable.Repeat(new Frame("nioh3.exe", 1, ms, cpu, gpu, generated), n)];

    [Fact]
    public void Reads_a_real_PresentMon_2_6_recording()
    {
        var lines = File.ReadAllLines("fixtures/presentmon-2.6-presentbench.csv");
        Assert.True(PresentMonCsv.IsHeader(lines[0]));
        var csv = PresentMonCsv.FromHeader(lines[0]);
        var frames = lines.Skip(1).Select(l => csv.Parse(l)).OfType<Frame>().Where(f => f.App == "PresentBench.exe").ToArray();

        Assert.True(frames.Length > 250);
        Assert.Equal(24892, frames[0].ProcessId);
        Assert.Equal(11.0622, frames[0].FrameMs, 4);
        Assert.Equal(1.5667, frames[0].GpuBusyMs, 4);
        Assert.DoesNotContain(frames, f => f.Generated);
    }

    [Theory]
    [InlineData("nioh3.exe,12")]                 // cut short
    [InlineData("nioh3.exe,12,NA,1,1")]          // first frame has no duration
    [InlineData("nioh3.exe,x,16,1,1")]
    public void Skips_rows_it_cannot_use(string row) =>
        Assert.Null(PresentMonCsv.FromHeader("Application,ProcessID,MsBetweenPresents,MsCPUBusy,MsGPUBusy").Parse(row));

    [Fact]
    public void Says_which_column_is_missing() =>
        Assert.Contains("MsGPUBusy", Assert.Throws<FormatException>(
            () => PresentMonCsv.FromHeader("Application,ProcessID,MsBetweenPresents,MsCPUBusy")).Message);

    [Theory]
    [InlineData(25, 24.5, 8, null, Limit.Gpu)]
    [InlineData(25, 10, 24, null, Limit.Cpu)]
    [InlineData(25, 15, 8, 40, Limit.Cap)]
    [InlineData(25, 24.5, 8, 60, Limit.Gpu)]   // asked for 60, stuck at 40
    [InlineData(25, 10, 8, null, Limit.Unknown)]
    public void Finds_what_limits_the_game(double ms, double gpu, double cpu, int? cap, Limit expected) =>
        Assert.Equal(expected, FrameStats.From(Steady(ms, gpu: gpu, cpu: cpu), cap).Limit);

    [Theory]
    [InlineData(39.6, true)] [InlineData(38.6, true)] [InlineData(38.2, true)] [InlineData(37.8, false)]
    public void Held_at_40_everybody_agrees_on_whether_it_gets_there(double fps, bool there)
    {
        var s = FrameStats.From(Steady(1000 / fps, gpu: 1000 / fps), 40);
        Assert.Equal((there, there ? Limit.Cap : Limit.Gpu), (s.Reaches(40), s.LimitFor(40)));
    }

    [Fact]
    public void Generated_frames_do_not_count_as_performance()
    {
        var s = FrameStats.From([.. Steady(25, 100, gpu: 20), .. Steady(12, 100, generated: true)], null);
        Assert.Equal(40, s.AvgFps, 1);
        Assert.Equal(.5, s.GeneratedShare, 2);
    }

    [Fact]
    public void Counts_stutters_you_can_feel()
    {
        var frames = Steady(16.6, 600);
        frames[100] = frames[100] with { FrameMs = 80 };
        frames[400] = frames[400] with { FrameMs = 20 }; // not noticeable
        var s = FrameStats.From(frames, null);
        Assert.Equal(1, s.StuttersPerMinute * s.Seconds / 60, 3);
    }

    [Fact]
    public void The_worst_moments_are_never_better_than_the_average()
    {
        var hitch = FrameStats.From([.. Steady(10, 200), .. Steady(2000, 1)], null);
        Assert.Equal((50, 50), (Math.Round(hitch.AvgFps), Math.Round(hitch.Low1Fps)));
        var slowAtFirst = FrameStats.Combine([FrameStats.From(Steady(25, 40), null), FrameStats.From(Steady(10, 100), null), FrameStats.From(Steady(10, 100), null)]);
        Assert.Equal((80, 80), (Math.Round(slowAtFirst.AvgFps), Math.Round(slowAtFirst.Low1Fps)));
    }

    [Fact]
    public void No_frames_is_not_a_crash() => Assert.Equal(FrameStats.Empty, FrameStats.From([], 60));

    [Theory]
    [InlineData("Composed: Flip", ScreenMode.Window)]
    [InlineData("Composed: Copy with GPU GDI", ScreenMode.Window)]
    [InlineData("Composed: Copy with CPU GDI", ScreenMode.Window)]
    [InlineData("Hardware: Legacy Flip", ScreenMode.Exclusive)]
    [InlineData("Hardware: Legacy Copy to front buffer", ScreenMode.Exclusive)]
    [InlineData("Hardware: Independent Flip", ScreenMode.Unknown)] // without borders or in full screen: it does not tell
    [InlineData("Hardware Composed: Independent Flip", ScreenMode.Unknown)]
    [InlineData("Other", ScreenMode.Unknown)]
    public void The_mode_says_how_the_game_has_the_screen(string mode, ScreenMode screen)
    {
        const string Header = "Application,ProcessID,MsBetweenPresents,MsCPUBusy,MsGPUBusy";
        Assert.Equal(screen, PresentMonCsv.FromHeader(Header + ",PresentMode").Parse($"a.exe,1,10,5,5,{mode}")!.Value.Screen);
        Assert.Equal(ScreenMode.Unknown, PresentMonCsv.FromHeader(Header).Parse("a.exe,1,10,5,5")!.Value.Screen);
    }
}
