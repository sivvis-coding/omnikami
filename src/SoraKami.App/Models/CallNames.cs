using SoraKami.Windows;

namespace SoraKami.App.Models;

/// <summary>How each button and key is called.</summary>
public static class CallNames
{
    private static readonly (int Mask, string Name)[] Buttons =
    [
        (Call.View, "Vista"), (Call.Menu, "Menú"), (Call.LB, "LB"), (0x0200, "RB"), (Call.LT, "LT"), (Call.RT, "RT"), (0x0040, "joystick izquierdo"), (0x0080, "joystick derecho"),
        (0x0001, "arriba"), (0x0002, "abajo"), (0x0004, "izquierda"), (0x0008, "derecha"), (0x1000, "A"), (0x2000, "B"), (0x4000, "X"), (0x8000, "Y"),
    ];

    public static string Of(Call call) => string.Join(" + ", call.Key == 0
        ? Buttons.Where(b => (call.Buttons & b.Mask) != 0).Select(b => b.Name)
        : new[] { (Call.Ctrl, "Ctrl"), (Call.Alt, "Alt"), (Call.Shift, "Mayús") }.Where(w => (call.With & w.Item1) != 0).Select(w => w.Item2).Append(Key(call.Key)));

    private static string Key(int key) => key switch
    {
        0x13 => "Pausa",
        0x21 => "Re Pág",
        0x22 => "Av Pág",
        0x23 => "Fin",
        0x24 => "Inicio",
        0x2D => "Insert",
        0x91 => "Bloq Despl",
        >= 0x70 and <= 0x87 => $"F{key - 0x6F}",
        _ => $"{(char)key}",
    };
}
