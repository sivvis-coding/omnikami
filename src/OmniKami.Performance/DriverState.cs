namespace OmniKami.Performance;

public readonly record struct Setting(bool On, int Value);

/// <summary>The Radeon driver options OmniKami uses. Null means "not available here" or "do not touch".</summary>
public sealed record DriverState(Setting? Cap = null, Setting? Rsr = null, Setting? Ris = null, Setting? Afmf = null);

public interface IAmdDriver : IDisposable
{
    string GpuName { get; }
    IReadOnlyList<string> Problems { get; }
    DriverState Read();
    void Write(DriverState wanted);
    (int Min, int Max) CapRange();
}
