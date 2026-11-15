namespace ArnoSc.Panel;

/// <summary>Turns the phone's presses into key presses. A tap holds the keys long enough for the
/// game to see them, since it reads the keyboard once a frame. A held button keeps its keys down
/// while the phone keeps saying so: a phone that goes quiet, a dropped Wi-Fi or a closed page
/// lets them up within a second and a half, so no key is left stuck down.</summary>
public sealed class Presser : IDisposable
{
    static readonly TimeSpan TapLength = TimeSpan.FromMilliseconds(70), ModifierLead = TimeSpan.FromMilliseconds(25);
    const int QuietMs = 1500;
    readonly IKeyboard keyboard;
    readonly Lock holding = new();
    readonly Dictionary<string, (Key[] Keys, long Seen)> held = new();
    readonly Timer watchdog;

    public Presser(IKeyboard keyboard)
    {
        this.keyboard = keyboard;
        watchdog = new Timer(_ => LetGoQuiet(), null, 500, 500);
    }

    public IKeyboard Keyboard => keyboard;

    /// <summary>Each press, for the main window's log; on a background thread.</summary>
    public event Action<string>? Pressed;

    public async Task Tap(string label, Key[] keys)
    {
        Pressed?.Invoke($"{label}: {Keys.Label(keys)}");
        await Down(keys);
        await Task.Delay(TapLength);
        Up(keys);
    }

    /// <summary>Puts the keys down, or says they are still held when they already are.</summary>
    public async Task Hold(string id, string label, Key[] keys)
    {
        lock (holding)
        {
            if (held.TryGetValue(id, out var already))
            {
                held[id] = (already.Keys, Environment.TickCount64);
                return;
            }

            held[id] = (keys, Environment.TickCount64);
        }

        Pressed?.Invoke($"{label}: holding {Keys.Label(keys)}");
        await Down(keys);
    }

    public void Release(string id)
    {
        Key[]? keys;
        lock (holding)
            keys = held.Remove(id, out var entry) ? entry.Keys : null;
        if (keys != null)
            Up(keys);
    }

    public void ReleaseAll()
    {
        string[] ids;
        lock (holding)
            ids = held.Keys.ToArray();
        foreach (string id in ids)
            Release(id);
    }

    void LetGoQuiet()
    {
        long now = Environment.TickCount64;
        string[] quiet;
        lock (holding)
            quiet = held.Where(h => now - h.Value.Seen > QuietMs).Select(h => h.Key).ToArray();
        foreach (string id in quiet)
        {
            Release(id);
            Pressed?.Invoke($"Let go of a held key: the phone went quiet.");
        }
    }

    // Modifiers first, a moment apart, so the game sees Alt held before the N.
    async Task Down(Key[] keys)
    {
        foreach (var key in keys)
        {
            keyboard.Send(key, true);
            if (key.IsModifier)
                await Task.Delay(ModifierLead);
        }
    }

    void Up(Key[] keys)
    {
        for (int i = keys.Length - 1; i >= 0; i--)
            keyboard.Send(keys[i], false);
    }

    public void Dispose()
    {
        watchdog.Dispose();
        ReleaseAll();
        keyboard.Dispose();
    }
}
