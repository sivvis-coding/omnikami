using System.Text.Json;

namespace OmniKami.Performance;

/// <summary>
/// The only way to change the driver. It writes down how everything was before the first change, on
/// disk, so it can be put back even if the app or the machine dies in between.
/// </summary>
public sealed class DriverGuard(IAmdDriver driver, string undoFile)
{
    private sealed record Undo(DriverState Before, DriverState After);
    private readonly Lock _lock = new();

    public IAmdDriver Driver => driver;
    public bool Changed => File.Exists(undoFile);

    public DriverState Read() { lock (_lock) return driver.Read(); }

    public void Write(DriverState wanted)
    {
        lock (_lock)
        {
            var now = driver.Read();
            var change = wanted.Where(of => of(wanted) is { } w && of(now) is { } n && !w.SameEffect(n));
            if (change == new DriverState()) return;
            var undo = Load() ?? new(new(), new());
            // "Before" is always the first value seen, never one of ours.
            Save(new(undo.Before.Or(now.Where(of => of(change) is not null)), change.Or(undo.After)));
            try { driver.Write(change); }
            catch (DriverException)
            {
                // Part of it, or nothing, was done. What the driver has now is what we left there.
                var left = driver.Read().Where(of => of(change) is not null);
                Save(new(undo.Before.Or(now.Where(of => of(change) is not null)), left.Or(change).Or(undo.After)));
                throw;
            }
        }
    }

    /// <summary>Puts back what OmniKami changed, unless somebody else has changed it since.</summary>
    public void Restore()
    {
        lock (_lock)
        {
            if (!Changed) return;
            if (Load() is { } undo)
            {
                var now = driver.Read();
                driver.Write(undo.Before.Where(of => of(now) is { } n && of(undo.After) is { } ours && n.SameEffect(ours)));
                // An option that the driver would not report may still be as we left it: try again next time.
                var pending = undo.Before.Where(of => of(now) is null);
                if (pending != new DriverState()) { Save(new(pending, undo.After.Where(of => of(pending) is not null))); return; }
            }
            File.Delete(undoFile);
        }
    }

    private Undo? Load()
    {
        try { return File.Exists(undoFile) ? JsonSerializer.Deserialize<Undo>(File.ReadAllText(undoFile)) : null; }
        catch (JsonException) { return null; }
    }

    private void Save(Undo undo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(undoFile)!);
        File.WriteAllText(undoFile + ".new", JsonSerializer.Serialize(undo));
        File.Move(undoFile + ".new", undoFile, overwrite: true);
    }
}
