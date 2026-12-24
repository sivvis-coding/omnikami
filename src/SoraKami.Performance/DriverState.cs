using SoraKami.Games;

namespace SoraKami.Performance;

public readonly record struct Setting(bool On, int Value)
{
    /// <summary>When both are off, the value makes no difference.</summary>
    public bool SameEffect(Setting other) => On == other.On && (!On || Value == other.Value);
}

/// <summary>The Radeon driver options SoraKami uses. Null means "not available here" or "do not touch".</summary>
public sealed record DriverState(Setting? Cap = null, Setting? Rsr = null, Setting? Ris = null, Setting? Afmf = null)
{
    /// <summary>This one, and where it says nothing, the other.</summary>
    public DriverState Or(DriverState other) => new(Cap ?? other.Cap, Rsr ?? other.Rsr, Ris ?? other.Ris, Afmf ?? other.Afmf);

    /// <summary>It scales the image, so the game runs in another way, whoever has turned it on.</summary>
    internal bool Scales => Rsr is { On: true };

    /// <summary>Only the options that the other one mentions.</summary>
    internal DriverState Only(DriverState other) => Where(of => of(other) is not null);

    internal DriverState Where(Func<Func<DriverState, Setting?>, bool> keep) => new(
        keep(s => s.Cap) ? Cap : null, keep(s => s.Rsr) ? Rsr : null, keep(s => s.Ris) ? Ris : null, keep(s => s.Afmf) ? Afmf : null);
}

public interface IAmdDriver : IDisposable
{
    string GpuName { get; }
    IReadOnlyList<string> Problems { get; }
    DriverState Read();
    /// <summary>Only the FPS limit, which is asked for every few seconds during a game.</summary>
    Setting? ReadCap() => Read().Cap;
    /// <summary>Changes only what <paramref name="wanted"/> mentions.</summary>
    /// <exception cref="DriverException">The driver refused.</exception>
    void Write(DriverState wanted);
    (int Min, int Max) CapRange();
}

public class DriverException(string message) : PlayerException(message);
