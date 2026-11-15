using System.Xml;
using System.Xml.Linq;

namespace ArnoSc.Panel;

/// <summary>Where a button's keys came from.</summary>
public enum Source { Default, Game, Panel }

/// <summary>A button's keys right now. Keys is null when the action has no keyboard bind: unbound,
/// or bound to a mouse button or stick only.</summary>
public sealed record Bound(string Bind, Key[]? Keys, Source Source)
{
    public bool Usable => Keys is { Length: > 0 };

    public string Text => Keys == null ? $"Not a key ({Bind})" : Keys.Length == 0 ? "Not bound" : ArnoSc.Panel.Keys.Label(Keys);
}

/// <summary>The keys each button presses: a key set in the panel wins, then the game's own
/// actionmaps.xml (which holds only the binds changed from the defaults), then the default.</summary>
public sealed class Bindings
{
    readonly Dictionary<string, string> game = new();

    /// <summary>The panel's own choices, by action id; saved with the settings.</summary>
    public Dictionary<string, string> Overrides { get; }
    public string? File { get; private set; }
    public string? Problem { get; private set; }
    public int GameCount => game.Count;

    public Bindings(Dictionary<string, string> overrides, string? file)
    {
        Overrides = overrides;
        Load(file ?? Find());
    }

    public Bound For(GameAction action)
    {
        if (Overrides.TryGetValue(action.Id, out var mine))
            return Make(mine, Source.Panel);
        if (game.TryGetValue(action.Map + "/" + action.Id, out var theirs))
            return Make(theirs, Source.Game);
        return Make(action.Default, Source.Default);
    }

    /// <summary>The game's keyboard bind for "map/action": changed in its file, else its default.
    /// A space means unbound.</summary>
    public string InGame(string name) => game.TryGetValue(name, out var theirs) ? theirs : GameBinds.Defaults.GetValueOrDefault(name, " ");

    static Bound Make(string bind, Source source) => new(bind, string.IsNullOrWhiteSpace(bind) ? [] : Keys.Parse(bind), source);

    /// <summary>Reads the game's binds again, from <paramref name="file"/> or the last file.</summary>
    public void Load(string? file = null)
    {
        game.Clear();
        File = file ?? File;
        Problem = null;
        if (File == null)
        {
            Problem = "The game's keybind file wasn't found, so the panel uses the default binds.";
            return;
        }

        try
        {
            // kb1_ is the keyboard; a lone "kb1_ " clears the default.
            foreach (var (name, bind) in GameBinds.Read(File))
                game[name] = bind;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            Problem = $"The game's keybind file couldn't be read ({ex.Message}), so the panel uses the default binds.";
        }
    }

    /// <summary>The game's keybind file: in a Wine or Proton prefix on Linux, under Program Files on Windows.
    /// LIVE before PTU, and the newest when there are several.</summary>
    public static string? Find()
    {
        const string Game = "Roberts Space Industries/StarCitizen";
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Game));
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
                roots.Add(Path.Combine(drive.RootDirectory.FullName, "Program Files", Game));
        }
        else
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var prefixes = new List<string> { Path.Combine(home, ".wine") };
            foreach (string folder in new[] { "Games", ".local/share/lutris/runners/wine", ".local/share/Steam/steamapps/compatdata" })
                if (Directory.Exists(Path.Combine(home, folder)))
                    foreach (string prefix in Directory.EnumerateDirectories(Path.Combine(home, folder)))
                    {
                        prefixes.Add(prefix);
                        prefixes.Add(Path.Combine(prefix, "pfx"));
                    }
            roots.AddRange(prefixes.Select(p => Path.Combine(p, "drive_c/Program Files", Game)));
        }

        return roots.Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateDirectories(root))
            .Select(channel => (Live: Path.GetFileName(channel).Equals("live", StringComparison.OrdinalIgnoreCase), File: Path.Combine(channel, "user", "client", "0", "Profiles", "default", "actionmaps.xml")))
            .Where(c => System.IO.File.Exists(c.File))
            .OrderByDescending(c => c.Live)
            .ThenByDescending(c => System.IO.File.GetLastWriteTimeUtc(c.File))
            .Select(c => c.File)
            .FirstOrDefault();
    }
}
