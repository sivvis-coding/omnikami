using System.Runtime.InteropServices;

namespace OmniKami.Windows;

public enum Pad { Up, Down, Left, Right, A, B, X, Y, LB, RB, Menu }

/// <summary>
/// Reads the gamepad with XInput, which is what the handheld's built-in controls look like to Windows.
/// Directions repeat while held, like a keyboard; buttons do not.
/// </summary>
public sealed partial class Gamepad
{
    private static readonly (Pad Button, ushort Mask)[] Buttons =
    [
        (Pad.Up, 0x0001), (Pad.Down, 0x0002), (Pad.Left, 0x0004), (Pad.Right, 0x0008), (Pad.Menu, 0x0010),
        (Pad.LB, 0x0100), (Pad.RB, 0x0200), (Pad.A, 0x1000), (Pad.B, 0x2000), (Pad.X, 0x4000), (Pad.Y, 0x8000),
    ];
    private const short StickThreshold = 18000;
    private const int FirstRepeatMs = 400, NextRepeatMs = 110;

    private readonly Dictionary<Pad, long> _next = [];

    /// <summary>What has just been pressed. Call it often, about 60 times per second.</summary>
    public IReadOnlyList<Pad> Poll()
    {
        ushort held = 0;
        try
        {
            for (uint i = 0; i < 4; i++)
                if (XInputGetState(i, out var s) == 0) held |= WithStick(s);
        }
        catch (DllNotFoundException) { return []; }
        return Pressed(held, Environment.TickCount64);
    }

    /// <summary>Forget what is held, so that a button pressed in the game does not act here.</summary>
    public void Reset()
    {
        foreach (var (button, _) in Buttons) _next[button] = long.MaxValue;
    }

    internal IReadOnlyList<Pad> Pressed(ushort held, long now)
    {
        List<Pad>? pressed = null;
        foreach (var (button, mask) in Buttons)
        {
            if ((held & mask) == 0) { _next.Remove(button); continue; }
            bool first = !_next.TryGetValue(button, out long next);
            if (!first && now < next) continue;
            (pressed ??= []).Add(button);
            _next[button] = button > Pad.Right ? long.MaxValue : now + (first ? FirstRepeatMs : NextRepeatMs);
        }
        return pressed ?? (IReadOnlyList<Pad>)[];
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
