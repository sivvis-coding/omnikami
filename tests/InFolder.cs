namespace SoraKami.Tests;

/// <summary>Tests that write files. Each of them has a folder of its own, that goes away with it.</summary>
public abstract class InFolder : IDisposable
{
    protected readonly string _root = Directory.CreateTempSubdirectory("sorakami-test").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Windows still has something open
        GC.SuppressFinalize(this);
    }
}
