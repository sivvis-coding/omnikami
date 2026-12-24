using System.Runtime.InteropServices;

namespace SoraKami.Windows;

/// <summary>
/// Calls SoraKami from inside a game with the <see cref="Call"/> of the player, or with Ctrl+Alt+Shift+O, which is always there.
/// </summary>
/// <param name="with">Asked all the time: the player may change it.</param>
public sealed unsafe partial class Summon(Func<Call> with) : IDisposable
{
    private const int HoldMs = 500;
    private static readonly Call AlwaysThere = new(0, 'O', Call.Ctrl | Call.Alt | Call.Shift);
    private readonly CancellationTokenSource _stop = new();
    private Thread? _thread;
    private long _since, _sinceKept;
    private ushort _kept;
    private volatile Action<Call, Chosen>? _learn;

    /// <summary>Raised from another thread.</summary>
    public event Action? Called;

    public void Start() => (_thread = new(Watch) { IsBackground = true, Name = "Summon", Priority = ThreadPriority.BelowNormal }).Start();

    /// <summary>What the player holds or presses next does not call: it is what they want to call with from now on.</summary>
    /// <param name="to">Told once, from another thread. Null to stop listening.</param>
    public void Learn(Action<Call, Chosen>? to) => _learn = to;

    private void Watch()
    {
        const int Always = 1, Theirs = 2;
        const uint NoRepeat = 0x4000, HotKeyMessage = 0x0312;
        // If another program has the keys already, the rest still works.
        bool keys = RegisterHotKey(0, Always, NoRepeat | (uint)AlwaysThere.With, (uint)AlwaysThere.Key);
        var pad = new Gamepad();
        Call? on = null; // whose key has been asked for
        bool learning = false;
        while (!_stop.IsCancellationRequested)
        {
            var call = with();
            // Not while it is down, or choosing it would already call.
            if (call != on && !IsDown(call.Key))
            {
                UnregisterHotKey(0, Theirs);
                if (call.Key != 0) RegisterHotKey(0, Theirs, NoRepeat | (uint)call.With, (uint)call.Key);
                on = call;
            }
            bool pressed = false;
            while (PeekMessageW(out var m, 0, HotKeyMessage, HotKeyMessage, 1)) pressed |= m.Id == HotKeyMessage;
            var (held, now) = (pad.Buttons(), Environment.TickCount64);
            if (_learn is { } learn)
            {
                if (!learning) foreach (int key in Call.Keys) GetAsyncKeyState(key); // the ones pressed before are forgotten
                (learning, var chosen) = (true, learning ? KeyPressed() ?? Kept(held, now) : null);
                if (chosen is not null)
                {
                    (_learn, learning, _since) = (null, false, -1);
                    learn(chosen, !chosen.IsFine ? Chosen.OfTheGames : chosen.Key != 0 && chosen != on && chosen != AlwaysThere && !IsFree(chosen) ? Chosen.Taken : Chosen.Fine);
                }
            }
            else
            {
                learning = false;
                if (Held(held, now) || pressed) Called?.Invoke();
            }
            _stop.Token.WaitHandle.WaitOne(50);
        }
        if (keys) UnregisterHotKey(0, Always);
        UnregisterHotKey(0, Theirs);

        static bool IsDown(int key) => key != 0 && GetAsyncKeyState(key) < 0;
        static Call? KeyPressed()
        {
            // The last bit is for those that have come and gone since it was last asked.
            int key = Call.Keys.FirstOrDefault(k => (GetAsyncKeyState(k) & 0x8001) != 0);
            return key == 0 ? null : new(0, key, (IsDown(0x12) ? Call.Alt : 0) | (IsDown(0x11) ? Call.Ctrl : 0) | (IsDown(0x10) ? Call.Shift : 0));
        }
        static bool IsFree(Call call)
        {
            const int Trial = 3;
            return RegisterHotKey(0, Trial, NoRepeat | (uint)call.With, (uint)call.Key) && UnregisterHotKey(0, Trial);
        }
    }

    /// <summary>True once each time all of its buttons have been held long enough.</summary>
    internal bool Held(ushort buttons, long now)
    {
        ushort all = with().Buttons;
        if (all == 0 || (buttons & all) != all) { _since = 0; return false; }
        if (_since == 0) _since = now;
        if (_since < 0 || now - _since < HoldMs) return false;
        _since = -1;
        return true;
    }

    /// <summary>The buttons that have been held long enough without changing, if there is more than one: they are never pressed all at the same time.</summary>
    internal Call? Kept(ushort buttons, long now)
    {
        if (buttons != _kept) (_kept, _sinceKept) = (buttons, now);
        return now - _sinceKept >= HoldMs && new Call(buttons) is { IsFine: true } call ? call : null;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _thread?.Join(500);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; public uint Private; }
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnregisterHotKey(nint window, int id);
    [LibraryImport("user32.dll")] private static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool PeekMessageW(out Message m, nint window, uint from, uint to, uint remove);
}

/// <summary>Who has the keyboard and the gamepad: the game or the widget.</summary>
public static unsafe partial class FrontWindow
{
    public static nint Current() => GetForegroundWindow();

    /// <summary>
    /// Windows only lets a program come to the front if it received the last input. A mouse event that
    /// moves nothing counts as one.
    /// </summary>
    public static void Take(nint window)
    {
        var nothing = stackalloc byte[40]; // an INPUT structure of type mouse, all zeros
        new Span<byte>(nothing, 40).Clear();
        SendInput(1, nothing, 40);
        SetForegroundWindow(window);
    }

    /// <summary>The program that the player has just opened may come to the front; this lets another one do it instead.</summary>
    public static void LetOthers() { const uint Any = uint.MaxValue; AllowSetForegroundWindow(Any); }

    public static void GiveBack(nint window) { if (window != 0) SetForegroundWindow(window); }

    /// <summary>Gives the title bar the colour of what is under it, and that of the text to its letters.</summary>
    /// <param name="ground">0xRRGGBB, as the other.</param>
    public static void PaintTitle(nint window, uint ground, uint letters)
    {
        const uint Border = 34, Caption = 35, Text = 36;
        uint back = Turned(ground);
        DwmSetWindowAttribute(window, Border, back, 4);
        DwmSetWindowAttribute(window, Caption, back, 4);
        DwmSetWindowAttribute(window, Text, Turned(letters), 4);
        static uint Turned(uint c) => (c & 0xFF) << 16 | c & 0xFF00 | c >> 16 & 0xFF; // Windows has the red at the other end
    }

    [LibraryImport("dwmapi.dll")] private static partial int DwmSetWindowAttribute(nint window, uint what, in uint value, uint size);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetForegroundWindow(nint window);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool AllowSetForegroundWindow(uint process);
    [LibraryImport("user32.dll")] private static partial uint SendInput(uint count, byte* inputs, int size);
}
