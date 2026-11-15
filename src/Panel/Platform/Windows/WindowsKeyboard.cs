using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ArnoSc.Panel;

/// <summary>Keys sent through SendInput as scan codes, which games read like a real keyboard.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsKeyboard : IKeyboard
{
    const uint Keyboard = 1, Extended = 0x1, Up = 0x2, ScanCode = 0x8;

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort VirtualKey;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public uint Time;
        [FieldOffset(24)] public nint Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, Input[] inputs, int size);

    public string Description => "Sending keys through Windows.";
    public bool Works => true;

    public void Send(Key key, bool down)
    {
        uint flags = ScanCode | (key.Extended ? Extended : 0) | (down ? 0 : Up);
        SendInput(1, [new Input { Type = Keyboard, Scan = key.Scan, Flags = flags }], Marshal.SizeOf<Input>());
    }

    public void Dispose() { }
}
