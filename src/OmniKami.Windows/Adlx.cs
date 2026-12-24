using System.Runtime.InteropServices;
using OmniKami.Performance;

namespace OmniKami.Windows;

/// <summary>
/// Minimal client for AMD's ADLX (MIT, github.com/GPUOpen-LibrariesAndSDKs/ADLX), whose DLL ships
/// with the Radeon driver. ADLX objects are C++ interfaces, so methods are called by their position
/// in the function table; the numbers below follow the C declarations in the SDK headers.
/// </summary>
public sealed unsafe class Adlx : IAmdDriver
{
    // Ask for ADLX 1.4: old enough for every driver the handheld may have.
    private const ulong Version = (1UL << 48) | (4UL << 32);
    private const int Release = 1, QueryInterface = 2;

    [DllImport("amdadlx64.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADLXInitialize(ulong version, out nint system);
    [DllImport("amdadlx64.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADLXTerminate();

    private readonly List<nint> _owned = [];
    private readonly nint _cap, _rsr, _ris, _afmf;

    public string GpuName { get; }

    private Adlx(nint system)
    {
        nint gpus = Own(Get(system, 1));
        nint gpu = Own(At(gpus, 0));
        GpuName = Text(gpu, 7);
        nint settings = Own(Get(system, 7));
        _ris = Own(TryGetFor(settings, 6, gpu));
        _cap = Own(TryGetFor(settings, 9, gpu));
        _rsr = Own(TryGet(settings, 14));
        nint settings1 = Own(Query(settings, "IADLX3DSettingsServices1"));
        _afmf = settings1 == 0 ? 0 : Own(TryGet(settings1, 17));
    }

    /// <summary>Returns null when there is no AMD driver or it does not answer.</summary>
    public static Adlx? TryOpen(out string? problem)
    {
        problem = null;
        try
        {
            int r = ADLXInitialize(Version, out nint system);
            if (!Ok(r) || system == 0) { problem = $"ADLX no arranca (código {r})."; return null; }
            return new Adlx(system);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or DriverException)
        {
            problem = e is DllNotFoundException ? "No hay driver de AMD con ADLX." : e.Message;
            return null;
        }
    }

    /// <summary>Options that exist but whose state the driver would not give, for the player to see.</summary>
    public IReadOnlyList<string> Problems => _problems;
    private readonly List<string> _problems = [];

    public DriverState Read()
    {
        _problems.Clear();
        return new(
            Cap: ReadOne("límite de FPS", _cap, 6),
            Rsr: ReadOne("RSR", _rsr, 7),
            Ris: ReadOne("RIS", _ris, 6),
            Afmf: ReadOne("AFMF", _afmf, null));
    }

    public Setting? ReadCap()
    {
        try { return Ask(_cap, 6); }
        catch (DriverException) { return null; }
    }

    private static Setting? Ask(nint o, int? valueSlot) =>
        o == 0 || !Flag(o, 3) ? null : new(Flag(o, 4), valueSlot is { } v ? Int(o, v) : 0);

    // One option the driver refuses to report must not hide the others.
    private Setting? ReadOne(string name, nint o, int? valueSlot)
    {
        try
        {
            return Ask(o, valueSlot);
        }
        catch (DriverException e)
        {
            _problems.Add($"{name}: {e.Message}");
            return null;
        }
    }

    public (int Min, int Max) CapRange()
    {
        Range r;
        Check(((delegate* unmanaged[Stdcall]<nint, Range*, int>)Slot(_cap, 5))(_cap, &r), "leer el rango de FPS");
        return (r.Min, r.Max);
    }

    /// <summary>Changes only what differs, and leaves alone what <paramref name="wanted"/> does not mention.</summary>
    public void Write(DriverState wanted)
    {
        var now = Read();
        if (wanted.Cap is { On: true } cap && now.Cap is not null && CapRange() is var (min, max) && (cap.Value < min || cap.Value > max))
            throw new DriverException($"El driver solo admite límites entre {min} y {max} FPS.");
        WriteOne(_cap, 7, 8, wanted.Cap, now.Cap, "el límite de FPS");
        WriteOne(_rsr, 5, 8, wanted.Rsr, now.Rsr, "RSR");
        WriteOne(_ris, 7, 8, wanted.Ris, now.Ris, "RIS");
        WriteOne(_afmf, 5, null, wanted.Afmf, now.Afmf, "AFMF");
    }

    // The driver may refuse a value while the option is off, so: on, value, and off last.
    private static void WriteOne(nint o, int flagSlot, int? valueSlot, Setting? wanted, Setting? now, string name)
    {
        if (wanted is not { } w || now is not { } n || w == n) return;
        bool changeValue = valueSlot is not null && w.Value != n.Value && (w.On || n.On);
        if (w.On && !n.On) SetFlag(o, flagSlot, true, $"activar {name}");
        if (changeValue) SetInt(o, valueSlot!.Value, w.Value, $"ajustar {name}");
        if (!w.On && n.On) SetFlag(o, flagSlot, false, $"desactivar {name}");
    }

    public void Dispose()
    {
        for (int i = _owned.Count - 1; i >= 0; i--)
            ((delegate* unmanaged[Stdcall]<nint, int>)Slot(_owned[i], Release))(_owned[i]);
        _owned.Clear();
        ADLXTerminate();
    }

    // --- function table helpers ---

    [StructLayout(LayoutKind.Sequential)]
    private struct Range { public int Min, Max, Step; }

    private static nint Slot(nint o, int i) => (*(nint**)o)[i];
    private static bool Ok(int r) => r is 0 or 1 or 2; // OK, already enabled, already initialised

    private static void Check(int r, string what)
    {
        if (!Ok(r)) throw new DriverException($"El driver de AMD no me deja {what}. Prueba otra vez y, si sigue igual, reinicia la consola. Detalle técnico: ADLX {r}.");
    }

    private nint Own(nint o) { if (o != 0) _owned.Add(o); return o; }

    private static nint Get(nint o, int slot) =>
        TryGet(o, slot) is var p and not 0 ? p : throw new DriverException($"El driver de AMD no responde. Reinicia la consola y, si sigue igual, actualízalo desde Armoury Crate. Detalle técnico: función {slot}.");

    private static nint TryGet(nint o, int slot)
    {
        nint p = 0;
        return Ok(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(o, slot))(o, &p)) ? p : 0;
    }

    private static nint TryGetFor(nint o, int slot, nint gpu)
    {
        nint p = 0;
        return Ok(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(o, slot))(o, gpu, &p)) ? p : 0;
    }

    private static nint At(nint list, uint i)
    {
        nint p = 0;
        Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(list, 11))(list, i, &p), "leer la gráfica");
        return p;
    }

    private static nint Query(nint o, string name)
    {
        nint p = 0;
        fixed (char* n = name)
            return Ok(((delegate* unmanaged[Stdcall]<nint, char*, nint*, int>)Slot(o, QueryInterface))(o, n, &p)) ? p : 0;
    }

    private static string Text(nint o, int slot)
    {
        byte* s = null;
        ((delegate* unmanaged[Stdcall]<nint, byte**, int>)Slot(o, slot))(o, &s);
        return Marshal.PtrToStringUTF8((nint)s) ?? "";
    }

    private static bool Flag(nint o, int slot)
    {
        byte b = 0;
        Check(((delegate* unmanaged[Stdcall]<nint, byte*, int>)Slot(o, slot))(o, &b), "leer un ajuste");
        return b != 0;
    }

    private static int Int(nint o, int slot)
    {
        int v = 0;
        Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(o, slot))(o, &v), "leer un ajuste");
        return v;
    }

    private static void SetFlag(nint o, int slot, bool on, string what) =>
        Check(((delegate* unmanaged[Stdcall]<nint, byte, int>)Slot(o, slot))(o, on ? (byte)1 : (byte)0), what);

    private static void SetInt(nint o, int slot, int v, string what) =>
        Check(((delegate* unmanaged[Stdcall]<nint, int, int>)Slot(o, slot))(o, v), what);
}
