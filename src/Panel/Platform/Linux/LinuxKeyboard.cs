using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ArnoSc.Panel;

/// <summary>A keyboard made through the kernel's uinput. To the desktop, and so to the game under
/// Proton, it is one more keyboard plugged in, on Wayland and X11 alike: keys go to the window in
/// front, as from the real one. Writing to /dev/uinput needs the user's access to it, which
/// Steam's input rules already give on most desktops; tools/install.sh adds a rule otherwise.</summary>
[SupportedOSPlatform("linux")]
public sealed unsafe class LinuxKeyboard : IKeyboard
{
    const string Device = "/dev/uinput";
    const int WriteOnly = 1, NonBlocking = 0x800;
    const nuint SetEventBit = 0x40045564, SetKeyBit = 0x40045565, Setup = 0x405C5503, Create = 0x5501, Destroy = 0x5502;
    const ushort EventSync = 0, EventKey = 1, BusVirtual = 6;
    readonly int handle;
    readonly Lock writing = new();

    [StructLayout(LayoutKind.Sequential)]
    struct UinputSetup
    {
        public ushort Bus, Vendor, Product, Version;
        public fixed byte Name[80];
        public uint EffectsMax;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct InputEvent
    {
        public long Seconds, Microseconds;
        public ushort Type, Code;
        public int Value;
    }

    [DllImport("libc", SetLastError = true)]
    static extern int open(string path, int flags);

    [DllImport("libc", SetLastError = true)]
    static extern int ioctl(int handle, nuint request, nint value);

    [DllImport("libc", SetLastError = true)]
    static extern nint write(int handle, void* data, nint count);

    [DllImport("libc")]
    static extern int close(int handle);

    public LinuxKeyboard()
    {
        handle = open(Device, WriteOnly | NonBlocking);
        if (handle < 0)
            throw new UnauthorizedAccessException(Marshal.GetLastPInvokeError() == 13
                ? $"No access to {Device}, so no keys can be pressed. Run tools/install.sh once to allow it."
                : $"{Device} could not be opened (error {Marshal.GetLastPInvokeError()}).");
        try
        {
            Check(ioctl(handle, SetEventBit, EventKey));
            foreach (var key in Keys.ByName.Values)
                Check(ioctl(handle, SetKeyBit, key.Linux));
            var setup = new UinputSetup { Bus = BusVirtual, Vendor = 0x5343, Product = 0x0001, Version = 1 };
            var name = "Arno's SC Panel keyboard"u8;
            for (int i = 0; i < name.Length; i++)
                setup.Name[i] = name[i];
            Check(ioctl(handle, Setup, (nint)(&setup)));
            Check(ioctl(handle, Create, 0));
        }
        catch
        {
            close(handle);
            throw;
        }
    }

    static void Check(int result)
    {
        if (result < 0)
            throw new IOException($"The virtual keyboard could not be set up (error {Marshal.GetLastPInvokeError()}).");
    }

    public string Description => "Virtual keyboard ready.";
    public bool Works => true;

    public void Send(Key key, bool down)
    {
        Span<InputEvent> events = [new() { Type = EventKey, Code = key.Linux, Value = down ? 1 : 0 }, new() { Type = EventSync }];
        lock (writing)
            fixed (InputEvent* data = events)
                write(handle, data, sizeof(InputEvent) * events.Length);
    }

    public void Dispose()
    {
        ioctl(handle, Destroy, 0);
        close(handle);
    }
}
