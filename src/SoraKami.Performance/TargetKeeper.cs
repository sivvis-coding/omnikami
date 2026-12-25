namespace SoraKami.Performance;

public enum KeeperAction { None, Lower, Raise }

public readonly record struct KeeperDecision(KeeperAction Action, int? Cap, string Reason);

/// <summary>
/// Keeps the frame rate even. If the game cannot hold what the player asked for, it moves the cap
/// down to what it does hold, among the steps that divide the screen's refresh rate (120 → 60 → 40 → 30 on 120 Hz) and 90, which these
/// screens follow too, and back up when there is clear room. It never goes above the player's choice.
/// </summary>
public sealed class TargetKeeper
{
    public const int Floor = 30;
    private const int BadWindowsToLower = 3, GoodWindowsToRaise = 12;
    private const double HoldRatio = .93, RaiseMargin = 1.15;

    private readonly int[] _steps; // highest first
    private int _step, _bad, _good, _raisePenalty = 1;

    public int? Chosen { get; }
    public int? Cap => Chosen is null ? null : _steps[_step];
    /// <summary>There has been room for a while, so it may be about to go up.</summary>
    public bool Rising => _good >= 3;

    /// <param name="chosen">FPS wanted, or null for no limit.</param>
    public TargetKeeper(int? chosen, int refreshHz = 120)
    {
        if (chosen is < 1) throw new ArgumentOutOfRangeException(nameof(chosen));
        Chosen = chosen;
        _steps = chosen is not { } want ? [] :
            [want, .. Enumerable.Range(1, refreshHz).Where(d => refreshHz % d == 0).Select(d => refreshHz / d)
                .Where(f => f >= Floor && f <= 60).Append(90).Where(f => f < want && f <= refreshHz).OrderDescending()];
    }

    /// <summary>Feed one window of a few seconds of play. Menus and loading screens should be left out.</summary>
    public KeeperDecision Observe(FrameStats window)
    {
        if (Cap is not { } cap || window.Frames < 20) return new(KeeperAction.None, Cap, "");

        // Average alone hides unevenness: the slowest 1 % must not be far below either.
        bool holds = window.AvgFps >= cap * HoldRatio && window.Low1Fps >= cap * .7;
        _bad = holds ? 0 : _bad + 1;
        _good = holds && _step > 0 && window.CapableFps >= _steps[_step - 1] * RaiseMargin ? _good + 1 : 0;

        if (_bad >= BadWindowsToLower && _step < _steps.Length - 1)
        {
            // Failing soon after going up means the room was not real: wait longer before trying again.
            // Above 60 there are too many steps to go down one by one while the player waits.
            do _step++; while (cap > 60 && _step < _steps.Length - 1 && _steps[_step] > window.AvgFps / HoldRatio);
            _bad = _good = 0; _raisePenalty = Math.Min(_raisePenalty * 2, 8);
            return new(KeeperAction.Lower, Cap,
                $"No llega a {cap} de forma estable (va a {window.AvgFps:0}). Lo fijo en {Cap}: se nota más suave.");
        }
        if (_good >= GoodWindowsToRaise * _raisePenalty / 2)
        {
            _step--; _bad = _good = 0;
            return new(KeeperAction.Raise, Cap, $"Hay margen de sobra: subo a {Cap}.");
        }
        return new(KeeperAction.None, Cap, "");
    }
}
