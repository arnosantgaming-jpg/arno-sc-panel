namespace ArnoSc.Panel;

/// <summary>Something that can put keys down and let them up, as if typed on this PC.</summary>
public interface IKeyboard : IDisposable
{
    /// <summary>What it is, for the main window: "Virtual keyboard" or why there is none.</summary>
    string Description { get; }
    bool Works { get; }
    void Send(Key key, bool down);
}

public static class Keyboard
{
    /// <summary>The platform's keyboard, or one that only writes to the log when
    /// <c>SC_PANEL_DRY=1</c> is set or the real one can't be made.</summary>
    public static IKeyboard Open()
    {
        if (Environment.GetEnvironmentVariable("SC_PANEL_DRY") == "1")
            return new LogOnly("Practice mode (SC_PANEL_DRY=1): keys go to the log only.", true);
        try
        {
            if (OperatingSystem.IsWindows())
                return new WindowsKeyboard();
            if (OperatingSystem.IsLinux())
                return new LinuxKeyboard();
            return new LogOnly("This system has no keyboard for the panel.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new LogOnly(ex.Message, false);
        }
    }

    sealed class LogOnly(string description, bool works) : IKeyboard
    {
        public string Description => description;
        public bool Works => works;
        public void Send(Key key, bool down) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {(down ? "down" : "up  ")} {key.Name}");
        public void Dispose() { }
    }
}
