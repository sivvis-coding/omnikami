using System.Numerics;

namespace SoraKami.Windows;

/// <summary>What the player has chosen to call SoraKami with: some buttons of the gamepad held at once, or a key, which may be on one of the back buttons.</summary>
/// <param name="Buttons">As XInput has them, with the triggers in the two places that it leaves free.</param>
/// <param name="Key">As Windows numbers them, or 0.</param>
/// <param name="With">The ones held with that key, as RegisterHotKey wants them.</param>
public sealed record Call(ushort Buttons, int Key = 0, int With = 0)
{
    public const ushort View = 0x0020, Menu = 0x0010, LB = 0x0100, LT = 0x0400, RT = 0x0800;
    public const int Alt = 1, Ctrl = 2, Shift = 4;
    /// <summary>This one always opens it, whatever the player has chosen.</summary>
    public static readonly Call Always = new(0, 'O', Ctrl | Alt | Shift);
    /// <summary>Not <see cref="View"/> and <see cref="Menu"/>: in Xbox mode Windows takes them for the Xbox button and gives that to the game too, so what Steam has for it opens as well.</summary>
    public static readonly Call Default = new(Menu | LB);

    private static readonly int[] Apart = [0x13, 0x21, 0x22, 0x23, 0x24, 0x2D, 0x91]; // pause, the two of page, end, home, insert and scroll lock
    private static bool IsFunction(int key) => key is >= 0x70 and <= 0x87;
    /// <summary>The keys that can be chosen. Those that move around the screen are not among them.</summary>
    internal static readonly int[] Keys = [.. Apart, .. Enumerable.Range(0x70, 24), .. Enumerable.Range('0', 10), .. Enumerable.Range('A', 26)];

    /// <summary>One button alone belongs to the game, and so do letters and numbers.</summary>
    public bool IsFine => Key == 0 ? BitOperations.PopCount(Buttons) >= 2
        : Buttons == 0 && With is >= 0 and <= (Alt | Ctrl | Shift) && (IsFunction(Key) || Apart.Contains(Key) || Keys.Contains(Key) && (With & (Alt | Ctrl)) != 0);
}

/// <summary>What each one is for.</summary>
/// <param name="Talk">Nothing until the player chooses it: it opens the microphone.</param>
public sealed record Calls(Call Open, Call? Talk = null)
{
    public static readonly Calls Default = new(Call.Default);
    public Call? this[CallFor what] => what == CallFor.Open ? Open : Talk;
    public Calls With(CallFor what, Call? call) => what == CallFor.Open ? this with { Open = call ?? Call.Default } : this with { Talk = call };
    /// <summary>They have to be told apart: with one inside the other, both would answer.</summary>
    public bool Clash => Talk is { } t && (t == Open || t == Call.Always || t.Key == 0 && Open.Key == 0 && ((t.Buttons & Open.Buttons) == t.Buttons || (t.Buttons & Open.Buttons) == Open.Buttons));
}

public enum CallFor { Open, Talk }

/// <summary>What came of choosing one.</summary>
public enum Chosen { Fine, OfTheGames, Taken }
