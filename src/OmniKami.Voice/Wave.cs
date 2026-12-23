using System.Runtime.InteropServices;

namespace OmniKami.Voice;

/// <summary>What the microphone and the speaker of Windows have in common.</summary>
internal static unsafe class Wave
{
    // For talking: with the device that Windows keeps for people. It turns everything else down meanwhile.
    public const uint Default = uint.MaxValue, ForTalking = 0x10, Done = 1;

    /// <summary>One channel, 16 bits.</summary>
    public static Format At(int rate) => new() { Tag = 1, Channels = 1, Rate = (uint)rate, BytesPerSecond = (uint)rate * 2, BlockAlign = 2, Bits = 16 };

    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Format { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort BlockAlign, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct Header { public short* Data; public uint Length, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }
}
