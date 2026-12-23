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

    public bool Changed => File.Exists(undoFile);

    public DriverState Read() { lock (_lock) return driver.Read(); }
    public Setting? ReadCap() { lock (_lock) return driver.ReadCap(); }

    public void Write(DriverState wanted)
    {
        lock (_lock)
        {
            var now = driver.Read();
            var change = wanted.Where(of => of(wanted) is { } w && of(now) is { } n && !w.SameEffect(n));
            if (change == new DriverState()) return;
            var undo = SafeFile.Read<Undo>(undoFile) ?? new(new(), new());
            // "Before" is always the first value seen, never one of ours.
            var before = undo.Before.Or(now.Only(change));
            SafeFile.Write(undoFile, new Undo(before, change.Or(undo.After)));
            try { driver.Write(change); }
            catch (DriverException)
            {
                // Part of it, or nothing, was done. What the driver has now is what we left there.
                SafeFile.Write(undoFile, new Undo(before, driver.Read().Only(change).Or(change).Or(undo.After)));
                throw;
            }
        }
    }

    /// <summary>Puts back what OmniKami changed, unless somebody else has changed it since.</summary>
    /// <returns>False if the driver would not report some option, which is then still to be put back.</returns>
    public bool Restore()
    {
        lock (_lock)
        {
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
