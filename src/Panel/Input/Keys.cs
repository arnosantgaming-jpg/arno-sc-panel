namespace ArnoSc.Panel;

/// <summary>A keyboard key: its name in Star Citizen's bindings, its Linux key code and its
/// Windows scan code. Linux codes match the PC scan codes for the main block; the keys that
/// differ are the ones Windows marks as extended.</summary>
public sealed record Key(string Name, ushort Linux, ushort Scan, bool Extended = false)
{
    public bool IsModifier => Name is "lalt" or "ralt" or "lshift" or "rshift" or "lctrl" or "rctrl";

    public override string ToString() => Keys.Label(this);
}

public static class Keys
{
    public static readonly IReadOnlyDictionary<string, Key> ByName = Build();

    static Dictionary<string, Key> Build()
    {
        var keys = new List<Key>
        {
            new("escape", 1, 1), new("minus", 12, 12), new("equals", 13, 13), new("backspace", 14, 14), new("tab", 15, 15),
            new("lbracket", 26, 26), new("rbracket", 27, 27), new("enter", 28, 28), new("lctrl", 29, 29), new("semicolon", 39, 39),
            new("apostrophe", 40, 40), new("grave", 41, 41), new("lshift", 42, 42), new("backslash", 43, 43), new("comma", 51, 51),
            new("period", 52, 52), new("slash", 53, 53), new("rshift", 54, 54), new("np_multiply", 55, 55), new("lalt", 56, 56),
            new("space", 57, 57), new("capslock", 58, 58), new("numlock", 69, 69), new("scrolllock", 70, 70),
            new("np_7", 71, 71), new("np_8", 72, 72), new("np_9", 73, 73), new("np_subtract", 74, 74), new("np_4", 75, 75),
            new("np_5", 76, 76), new("np_6", 77, 77), new("np_add", 78, 78), new("np_1", 79, 79), new("np_2", 80, 80),
            new("np_3", 81, 81), new("np_0", 82, 82), new("np_period", 83, 83), new("f11", 87, 87), new("f12", 88, 88),
            new("np_enter", 96, 0x1C, true), new("rctrl", 97, 0x1D, true), new("np_divide", 98, 0x35, true), new("ralt", 100, 0x38, true),
            new("home", 102, 0x47, true), new("up", 103, 0x48, true), new("pgup", 104, 0x49, true), new("left", 105, 0x4B, true),
            new("right", 106, 0x4D, true), new("end", 107, 0x4F, true), new("down", 108, 0x50, true), new("pgdn", 109, 0x51, true),
            new("insert", 110, 0x52, true), new("delete", 111, 0x53, true)
        };
        // 1–9 then 0, the letter rows and F1–F10 sit in runs of scan codes.
        for (int i = 0; i < 10; i++)
            keys.Add(new(((i + 1) % 10).ToString(), (ushort)(2 + i), (ushort)(2 + i)));
        foreach (var (row, first) in new[] { ("qwertyuiop", 16), ("asdfghjkl", 30), ("zxcvbnm", 44) })
            for (int i = 0; i < row.Length; i++)
                keys.Add(new(row[i].ToString(), (ushort)(first + i), (ushort)(first + i)));
        for (int i = 1; i <= 10; i++)
            keys.Add(new($"f{i}", (ushort)(58 + i), (ushort)(58 + i)));
        return keys.ToDictionary(k => k.Name);
    }

    /// <summary>Reads a binding such as <c>lalt+n</c> or <c>f6+lalt</c>, modifiers first. Null when
    /// it's empty or uses something that isn't a keyboard key, such as a mouse button.</summary>
    public static Key[]? Parse(string? bind)
    {
        if (string.IsNullOrWhiteSpace(bind))
            return null;
        var keys = new List<Key>();
        foreach (string part in bind.Trim().ToLowerInvariant().Split('+'))
        {
            if (!ByName.TryGetValue(part.Trim(), out var key))
                return null;
            keys.Add(key);
        }

        return keys.OrderBy(k => k.IsModifier ? 0 : 1).ToArray();
    }

    /// <summary>Back to the game's form, such as <c>lalt+n</c>.</summary>
    public static string Bind(IEnumerable<Key> keys) => string.Join("+", keys.Select(k => k.Name));

    /// <summary>How a key reads to a person: Left Alt, N, Numpad 5.</summary>
    public static string Label(Key key) => key.Name switch
    {
        "lalt" => "Left Alt", "ralt" => "Right Alt", "lshift" => "Left Shift", "rshift" => "Right Shift", "lctrl" => "Left Ctrl", "rctrl" => "Right Ctrl",
        "pgup" => "Page Up", "pgdn" => "Page Down", "lbracket" => "[", "rbracket" => "]", "minus" => "-", "equals" => "=", "semicolon" => ";",
        "apostrophe" => "'", "grave" => "`", "backslash" => "\\", "comma" => ",", "period" => ".", "slash" => "/", "np_add" => "Numpad +",
        "np_subtract" => "Numpad -", "np_multiply" => "Numpad *", "np_divide" => "Numpad /", "np_period" => "Numpad .", "np_enter" => "Numpad Enter",
        var n when n.StartsWith("np_") => "Numpad " + n[3..],
        var n when n.Length == 1 || n[0] == 'f' && n.Length <= 3 => n.ToUpperInvariant(),
        var n => char.ToUpperInvariant(n[0]) + n[1..]
    };

    public static string Label(IEnumerable<Key> keys) => string.Join(" + ", keys.Select(Label));
}
