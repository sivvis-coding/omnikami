using System.Runtime.InteropServices;

namespace SoraKami.Windows;

public enum Pad { Up, Down, Left, Right, A, B, X, Y, LB, RB, Menu, View }

/// <summary>
/// Reads the gamepad with XInput, which is what the handheld's built-in controls look like to Windows.
/// Directions repeat while held, like a keyboard; buttons do not.
/// </summary>
public sealed partial class Gamepad
{
    private static readonly (Pad Button, ushort Mask)[] Known =
    [
        (Pad.Up, 0x0001), (Pad.Down, 0x0002), (Pad.Left, 0x0004), (Pad.Right, 0x0008), (Pad.Menu, 0x0010), (Pad.View, 0x0020),
        (Pad.LB, 0x0100), (Pad.RB, 0x0200), (Pad.A, 0x1000), (Pad.B, 0x2000), (Pad.X, 0x4000), (Pad.Y, 0x8000),
    ];
    private const short StickThreshold = 18000, StickRest = 8000;
    private const int FirstRepeatMs = 400, NextRepeatMs = 110;

    private readonly Dictionary<Pad, long> _next = [];
    // Asking for a gamepad that is not there is slow, so the empty ports are only tried now and then.
    private readonly long[] _tryAgain = new long[4];

    /// <summary>How far down the right stick is, from -1 (all the way up) to 1, when it was last read.</summary>
    public double Scroll { get; private set; }

    /// <summary>What has just been pressed. Call it often, about 60 times per second.</summary>
    public IReadOnlyList<Pad> Poll()
    {
        return Pressed(Held(), Environment.TickCount64);
    }

    /// <summary>Everything that is down right now, in any gamepad. The left stick counts as directions.</summary>
    internal ushort Held() => Read(WithStick);
    /// <summary>Only what is a button, and the triggers.</summary>
    internal ushort Buttons() => Read(WithTriggers);

    private ushort Read(Func<State, ushort> what)
    {
        ushort held = 0;
        Scroll = 0;
        long now = Environment.TickCount64;
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (now < _tryAgain[i]) continue;
                if (XInputGetState(i, out var s) != 0) { _tryAgain[i] = now + 3000; continue; }
                held |= what(s);
                if (Math.Abs((int)s.RightY) > StickRest) Scroll = s.RightY / -32768.0;
            }
        }
        catch (DllNotFoundException) { }
        return held;
    }

    /// <summary>Forget what is held, so that a button pressed in the game does not act here.</summary>
    public void Reset()
    {
        foreach (var (button, _) in Known) _next[button] = long.MaxValue;
    }

    internal IReadOnlyList<Pad> Pressed(ushort held, long now)
    {
        List<Pad>? pressed = null;
        foreach (var (button, mask) in Known)
        {
            if ((held & mask) == 0) { _next.Remove(button); continue; }
            bool first = !_next.TryGetValue(button, out long next);
            if (!first && now < next) continue;
            (pressed ??= []).Add(button);
            _next[button] = button > Pad.Right ? long.MaxValue : now + (first ? FirstRepeatMs : NextRepeatMs);
        }
        return pressed ?? (IReadOnlyList<Pad>)[];
    }

    private static ushort WithTriggers(State s)
    {
        const byte Down = 128;
        return (ushort)(s.Buttons | (s.LeftTrigger > Down ? Call.LT : 0) | (s.RightTrigger > Down ? Call.RT : 0));
    }

    private static ushort WithStick(State s)
    {
        ushort b = s.Buttons;
        if (s.LeftY > StickThreshold) b |= 0x0001;
        if (s.LeftY < -StickThreshold) b |= 0x0002;
        if (s.LeftX < -StickThreshold) b |= 0x0004;
        if (s.LeftX > StickThreshold) b |= 0x0008;
        return b;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Packet; public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LeftX, LeftY, RightX, RightY; }

    [LibraryImport("xinput1_4.dll")] private static partial uint XInputGetState(uint index, out State state);
}
