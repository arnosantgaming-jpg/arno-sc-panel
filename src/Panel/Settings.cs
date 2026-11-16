using System.Text.Json;

namespace ArnoSc.Panel;

/// <summary>What the panel remembers between starts, in one JSON file.</summary>
public sealed class Settings
{
    public bool PhoneOn { get; set; } = true;
    /// <summary>Ask GitHub for the newest version at start.</summary>
    public bool CheckUpdates { get; set; } = true;
    public string Key { get; set; } = "";
    public List<string> Phones { get; set; } = new();
    /// <summary>Keys set in the panel, by action id, over the game's binds.</summary>
    public Dictionary<string, string> Binds { get; set; } = new();
    /// <summary>The game's keybind file when picked by hand; null to look for it.</summary>
    public string? BindsFile { get; set; }
    /// <summary>Ships seen in a pilot seat in the game's logs, by the game's name for them.</summary>
    public Dictionary<string, FlownShip> Ships { get; set; } = new();
    /// <summary>Saved game logs already read for ships, by file name.</summary>
    public List<string> ScannedLogs { get; set; } = new();
    /// <summary>Pages hidden from the phone.</summary>
    public List<string> HiddenPages { get; set; } = new();
    /// <summary>The buttons on the Custom page, by action id, in order; chosen on the phone.</summary>
    public List<string> Custom { get; set; } = new();

    public static string Folder => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "arno-sc-panel")
        : Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } data ? data : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "arno-sc-panel");

    static string FilePath => Path.Combine(Folder, "settings.json");
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        string temporary = FilePath + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Options));
        File.Move(temporary, FilePath, true);
    }
}

/// <summary>When a ship was last flown, and in how many game sessions.</summary>
public sealed class FlownShip
{
    public DateTime LastFlown { get; set; }
    public int Sessions { get; set; }
}
