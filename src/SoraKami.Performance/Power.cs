using SoraKami.Games;

namespace SoraKami.Performance;

/// <summary>The watts that the machine gives to its processor and its graphics, as its maker lets them be changed.</summary>
public interface IPower
{
    /// <summary>The mode of the maker that is on (silent, performance, turbo), or null if it is not known. Then there would be no way back.</summary>
    int? Mode();
    /// <summary>The watts of that mode.</summary>
    int WattsOf(int mode);
    /// <summary>The fewest that the maker admits.</summary>
    int Least { get; }
    /// <exception cref="PowerException">The machine refused.</exception>
    void Write(int watts);
    /// <summary>With its mode put in again, the machine has the watts of it.</summary>
    /// <exception cref="PowerException">The machine refused.</exception>
    void Back(int mode);
}

public sealed class PowerException(string message) : DriverException(message);

/// <summary>
/// The only way to change the watts. It never goes over those of the mode that the player has on, and writes that mode down before the
/// first change, so it can be put back even if the app dies in between.
/// </summary>
public sealed class PowerGuard(IPower power, string undoFile)
{
    private sealed record Undo(int Mode);
    private readonly Lock _lock = new();

    public bool Changed => File.Exists(undoFile);
    public int Least => power.Least;

    /// <summary>The watts of the mode that is on. Null if they cannot be changed here.</summary>
    public int? Most { get { lock (_lock) return power.Mode() is { } mode ? power.WattsOf(mode) : null; } }

    /// <returns>False if somebody has picked another mode since the first change, or there is none known: the watts are theirs now.</returns>
    public bool Write(int watts)
    {
        lock (_lock)
        {
            if (power.Mode() is not { } mode) return false;
            if (SafeFile.Read<Undo>(undoFile) is { } undo) { if (undo.Mode != mode) return false; }
            else SafeFile.Write(undoFile, new Undo(mode));
            power.Write(Math.Clamp(watts, power.Least, power.WattsOf(mode)));
            return true;
        }
    }

    /// <summary>Puts back the mode, unless somebody has picked another one: that one came with its own watts.</summary>
    public void Restore()
    {
        lock (_lock)
        {
            if (!Changed) return;
            if (SafeFile.Read<Undo>(undoFile) is { } undo && (power.Mode() ?? undo.Mode) == undo.Mode) power.Back(undo.Mode);
            File.Delete(undoFile);
        }
    }
}

/// <summary>
/// Looks for the fewest watts with which a game still holds its limit. FPS do not go up as watts do, so it is not worked out: it takes one
/// away, plays for a while, and goes on for as long as it holds.
/// </summary>
/// <param name="start">Those that were enough another day.</param>
public sealed class WattKeeper(int least, int most, int? start = null)
{
    private const int GoodToLower = 3;
    private int _floor = least, _good;
    private bool _fresh; // the last window may have begun before the change

    public int Watts { get; private set; } = Math.Clamp(start ?? most, least, most);
    public int Most => most;
    /// <summary>With fewer it does not hold, or there are no fewer.</summary>
    public bool Found { get; private set; }
    /// <summary>If it does not hold now, it may be because of the watts.</summary>
    public bool Short => Watts < most;

    /// <summary>For a while it has had others, so the next window says nothing about these.</summary>
    public void Again() => _fresh = true;

    /// <returns>Whether the watts have to change.</returns>
    public bool Observe(FrameStats window, int cap)
    {
        if (window.Frames < 20) return false;
        if (_fresh) { _fresh = false; return false; }
        if (window.AvgFps < cap * .95 || window.Low1Fps < cap * .7)
        {
            _good = 0;
            if (!Short) return false;
            // At once, or the player would notice. The place where it takes the most is what counts from now on.
            (_floor, Found) = (Math.Min(Watts + 1, most), false);
            return To(Math.Min(Watts + 2, most));
        }
        if (Watts <= _floor) { Found = true; return false; }
        if (++_good < GoodToLower) return false;
        return To(Watts - 1);
    }

    private bool To(int watts) { (Watts, _good, _fresh) = (watts, 0, true); return true; }
}
