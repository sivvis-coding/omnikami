using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using SoraKami.Performance;

namespace SoraKami.Windows;

/// <summary>
/// The watts of the ROG Xbox Ally X, through the driver of ASUS. Its maker does not say how to talk to it. How to do it on Windows, with the
/// shape of what is asked and the number of each mode, is known thanks to G-Helper (github.com/seerge/g-helper). The numbers of the methods
/// and of the devices are also in the Linux kernel (asus-wmi.h), and the fewest watts of each kind for this model are the ones listed there
/// (asus-armoury.h). Both are GPL: only those facts come from them, and none of their code is here.
/// Any other model is left alone: nobody has tried it there.
/// </summary>
public sealed unsafe partial class AsusPower : IPower, IDisposable
{
    private const uint Call = 0x0022240C, Read = 0x53545344, Set = 0x53564544; // DSTS and DEVS
    private const uint ModeDevice = 0x00120075, Sustained = 0x001200A3, Slow = 0x001200A0, Fast = 0x001200C1;
    private const uint Present = 0x00010000;
    private const int LeastSlow = 14, LeastFast = 19;

    private readonly SafeFileHandle _driver;
    private AsusPower(SafeFileHandle driver) => _driver = driver;

    /// <returns>Null when this is another machine, or the driver does not answer.</returns>
    public static AsusPower? TryOpen()
    {
        try
        {
            using var board = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (board?.GetValue("BaseBoardProduct") is not string name || !name.StartsWith("RC73XA", StringComparison.OrdinalIgnoreCase)) return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
        const uint ReadWrite = 0xC0000000, Shared = 3, Existing = 3;
        var driver = CreateFileW(@"\\.\ATKACPI", ReadWrite, Shared, 0, Existing, 0, 0);
        if (!driver.IsInvalid) return new(driver);
        driver.Dispose();
        return null;
    }

    public int Least => 7;

    // Those of Armoury Crate without the charger. With it Turbo gives more, but here they are only ever taken away.
    public int WattsOf(int mode) => mode switch { 1 => 25, 2 => 13, _ => 17 };

    public int? Mode() => Ask(Read, ModeDevice, 0) is { } said && (said & Present) != 0 && (said & 0xFFFF) is <= 2 and var mode ? (int)mode : null;

    public void Write(int watts)
    {
        // For a moment it may take more than what it can keep up. The maker does not admit those two as low as the first.
        Put(Sustained, watts);
        Put(Slow, Math.Max(watts, LeastSlow));
        Put(Fast, Math.Max(watts, LeastFast));
    }

    public void Back(int mode) => Put(ModeDevice, mode);

    private void Put(uint device, int value)
    {
        if (Ask(Set, device, (uint)value) != 1) throw new PowerException("La consola no me deja cambiar los vatios. Los dejo como estaban.");
    }

    private uint? Ask(uint method, uint device, uint value)
    {
        Span<byte> asked = stackalloc byte[16], said = stackalloc byte[16];
        said.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(asked, method);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[4..], 8); // what follows
        BinaryPrimitives.WriteUInt32LittleEndian(asked[8..], device);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[12..], value);
        fixed (byte* to = asked, from = said)
            return DeviceIoControl(_driver, Call, to, 16, from, 16, out _, 0) ? BinaryPrimitives.ReadUInt32LittleEndian(said) : null;
    }

    public void Dispose() => _driver.Dispose();

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [LibraryImport("kernel32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte* input, uint inputSize, byte* output, uint outputSize, out uint returned, nint overlapped);
}
