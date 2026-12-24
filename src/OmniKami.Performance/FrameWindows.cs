namespace OmniKami.Performance;

/// <summary>
/// Groups frames into windows of a few seconds of real play. A long gap means a loading screen, a
/// pause or that the player switched to something else: what came before it is thrown away, because
/// judging the game by it would lower the frame rate for no reason.
/// </summary>
public sealed class FrameWindows
{
    public const int Seconds = 5;
    private const double GapMs = 700;
    private List<Frame> _frames = [];
    private double _ms;

    /// <summary>Returns a complete window when this frame finishes one.</summary>
    public IReadOnlyList<Frame>? Add(Frame frame)
    {
        if (frame.FrameMs >= GapMs) { Clear(); return null; }
        _frames.Add(frame);
        if (!frame.Generated) _ms += frame.FrameMs;
        if (_ms < 1000 * Seconds) return null;
        var done = _frames;
        Clear();
        return done;
    }

    public void Clear() { _frames = []; _ms = 0; }
}
