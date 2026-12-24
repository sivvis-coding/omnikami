using OmniKami.Games;

namespace OmniKami.Performance;

/// <summary>
/// The only way to change the driver. It writes down how everything was before the first change, on
/// disk, so it can be put back even if the app or the machine dies in between.
/// </summary>
public sealed class DriverGuard(IAmdDriver driver, string undoFile)
{
    private sealed record Undo(DriverState Before, DriverState After);
    private readonly Lock _lock = new();
    private DriverState _left = new(); // how it was left from here, also what was already so

    public bool Changed => File.Exists(undoFile);

    public DriverState Read() { lock (_lock) return driver.Read(); }
    public Setting? ReadCap() { lock (_lock) return driver.ReadCap(); }

    /// <summary>What of <paramref name="now"/> somebody else has changed since it was left from here.</summary>
    public DriverState Theirs(DriverState now) { lock (_lock) return now.Where(of => of(now) is { } its && of(_left) is { } ours && !its.SameEffect(ours)); }

    public void Write(DriverState wanted)
    {
        lock (_lock)
        {
            var now = driver.Read();
            var change = wanted.Where(of => of(wanted) is { } w && of(now) is { } n && !w.SameEffect(n));
            var undo = SafeFile.Read<Undo>(undoFile) ?? new(new(), new());
            // What is not as we left it somebody else has chosen since. That is what they will want back, even if they end up with ours.
            var ours = undo.After.Where(of => of(now) is not { } its || of(undo.After) is { } left && its.SameEffect(left));
            var next = new Undo(undo.Before.Only(ours).Or(now.Only(change)), change.Or(ours));
            if (next != undo) SafeFile.Write(undoFile, next);
            if (change != new DriverState())
            {
                try { driver.Write(change); }
                catch (DriverException)
                {
                    // Part of it, or nothing, was done. What the driver has now is what we left there.
                    var left = driver.Read().Only(change);
                    SafeFile.Write(undoFile, next with { After = left.Or(next.After) });
                    _left = left.Or(_left);
                    throw;
                }
            }
            _left = wanted.Or(_left);
        }
    }

    /// <summary>Puts back what OmniKami changed, unless somebody else has changed it since.</summary>
    /// <returns>False if the driver would not report some option, which is then still to be put back.</returns>
    public bool Restore()
    {
        lock (_lock)
        {
            _left = new();
            if (!Changed) return true;
            if (SafeFile.Read<Undo>(undoFile) is { } undo)
            {
                var now = driver.Read();
                driver.Write(undo.Before.Where(of => of(now) is { } n && of(undo.After) is { } ours && n.SameEffect(ours)));
                // An option that the driver would not report may still be as we left it: try again next time.
                var pending = undo.Before.Where(of => of(now) is null);
                if (pending != new DriverState()) { SafeFile.Write(undoFile, new Undo(pending, undo.After.Only(pending))); return false; }
            }
            File.Delete(undoFile);
            return true;
        }
    }
}
