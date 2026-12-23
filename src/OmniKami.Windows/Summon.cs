using System.Runtime.InteropServices;

namespace OmniKami.Windows;

/// <summary>
/// Calls the widget from inside a game: holding View and Menu on the gamepad, or Ctrl+Alt+Shift+O,
/// which Armoury Crate can put on one of the back buttons.
/// </summary>
public sealed unsafe partial class Summon : IDisposable
{
    private const int HoldMs = 500;
    private const ushort Both = 0x0030;
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private long _since;

    /// <summary>Raised from another thread.</summary>
    public event Action? Called;

    public Summon()
    {
        _thread = new(Watch) { IsBackground = true, Name = "Summon", Priority = ThreadPriority.BelowNormal };
    }

    public void Start() => _thread.Start();

    private void Watch()
    {
        const uint AltCtrlShiftNoRepeat = 0x4007, HotKeyMessage = 0x0312;
        // If another program has the keys already, the gamepad still works.
        bool keys = RegisterHotKey(0, 1, AltCtrlShiftNoRepeat, 'O');
        var pad = new Gamepad();
        while (!_stop.IsCancellationRequested)
        {
            while (PeekMessageW(out var m, 0, HotKeyMessage, HotKeyMessage, 1))
                if (m.Id == HotKeyMessage) Called?.Invoke();
            if (Held(pad.Held(), Environment.TickCount64)) Called?.Invoke();
            _stop.Token.WaitHandle.WaitOne(50);
        }
        if (keys) UnregisterHotKey(0, 1);
    }

    /// <summary>True once each time both buttons have been held long enough.</summary>
    internal bool Held(ushort buttons, long now)
    {
        if ((buttons & Both) != Both) { _since = 0; return false; }
        if (_since == 0) _since = now;
        if (_since < 0 || now - _since < HoldMs) return false;
        _since = -1;
        return true;
    }

    public void Dispose()
    {
        _stop.Cancel();
        if (_thread.IsAlive) _thread.Join(500);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; public uint Private; }
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnregisterHotKey(nint window, int id);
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

    /// <summary>Gives the title bar the colour of what is under it, with white letters.</summary>
    /// <param name="colour">0xRRGGBB</param>
    public static void PaintTitle(nint window, uint colour)
    {
        const uint Border = 34, Caption = 35, Text = 36;
        uint back = (colour & 0xFF) << 16 | colour & 0xFF00 | colour >> 16 & 0xFF, white = 0xFFFFFF;
        DwmSetWindowAttribute(window, Border, back, 4);
        DwmSetWindowAttribute(window, Caption, back, 4);
        DwmSetWindowAttribute(window, Text, white, 4);
    }

    [LibraryImport("dwmapi.dll")] private static partial int DwmSetWindowAttribute(nint window, uint what, in uint value, uint size);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetForegroundWindow(nint window);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool AllowSetForegroundWindow(uint process);
    [LibraryImport("user32.dll")] private static partial uint SendInput(uint count, byte* inputs, int size);
}

/// <summary>Whether Windows opens OmniKami by itself, out of sight, when the player signs in.</summary>
public static class StartWithWindows
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "OmniKami";

    public static bool Get()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Run);
        return key?.GetValue(Name) is string;
    }

    public static void Set(bool on)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Run);
        if (on) key.SetValue(Name, $"\"{Environment.ProcessPath}\" --background");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
