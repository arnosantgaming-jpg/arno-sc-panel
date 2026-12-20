using System.Text;
using System.Text.RegularExpressions;

namespace ArnoSc.Panel;

/// <summary>A ship by the game's name for it, such as ARGO_MOLE, and how it reads to a person.</summary>
public sealed record Ship(string Code, string Name, string? Page);

/// <summary>A ship you've flown, from the logs.</summary>
public sealed record KnownShip(string Code, string Name, DateTime LastFlown, int Sessions);

/// <summary>Follows the game's Game.log to tell which ship you're flying. While you sit in a pilot
/// seat the game keeps logging that ship's navigation (route checks every half minute or so,
/// quantum targets), and when you get up it logs the ship giving back its controls. Nothing
/// says when you sit down, so a ship shows from its first navigation line, usually within a
/// minute; it stays until you get up or the game restarts. The same lines in the game's saved
/// logs (logbackups, one per session) say which ships you've flown; each is read once.</summary>
public sealed partial class ShipWatch : IDisposable
{
    const int MaxRead = 8 << 20;
    readonly Timer timer;
    readonly Lock reading = new();
    readonly Settings settings;
    readonly Action<Action> post;
    long position;
    string partial = "";

    /// <summary>Called on a background thread when the ship changes, null when you got up.</summary>
    public event Action<Ship?>? Changed;
    /// <summary>Called on the UI thread when the list of flown ships grows or changes.</summary>
    public event Action? Flown;

    public string? Log { get; }
    public Ship? Current { get; private set; }

    /// <param name="post">Runs an action on the UI thread, where the settings are changed and saved.</param>
    public ShipWatch(string? bindsFile, Settings settings, Action<Action> post)
    {
        this.settings = settings;
        this.post = post;
        Log = Environment.GetEnvironmentVariable("SC_PANEL_GAMELOG") is { Length: > 0 } test ? test : Find(bindsFile);
        // The game may be running already, so the whole log is read once to catch up.
        Read();
        timer = new Timer(_ => Read(), null, 1000, 1000);
        _ = Task.Run(ScanSaved);
    }

    /// <summary>The ships you've flown, the latest first.</summary>
    public IReadOnlyList<KnownShip> Known => settings.Ships.Select(s => new KnownShip(s.Key, Name(s.Key), s.Value.LastFlown, s.Value.Sessions)).OrderByDescending(s => s.LastFlown).ToList();

    /// <summary>Reads the saved logs not read before, for the ships in them.</summary>
    void ScanSaved()
    {
        string? folder = Log == null ? null : Path.Combine(Path.GetDirectoryName(Log)!, "logbackups");
        if (folder == null || !Directory.Exists(folder))
            return;
        var read = new HashSet<string>(settings.ScannedLogs);
        foreach (string file in Directory.EnumerateFiles(folder, "*.log").Where(f => !read.Contains(Path.GetFileName(f))))
        {
            var ships = new Dictionary<string, DateTime>();
            try
            {
                foreach (string line in File.ReadLines(file))
                    if (Parse(line) is (true, { } code))
                        ships[code] = Time(line) ?? File.GetLastWriteTimeUtc(file);
            }
            catch (IOException)
            {
                continue;
            }

            string name = Path.GetFileName(file);
            post(() =>
            {
                foreach (var (code, at) in ships)
                    Flew(code, at, newSession: true);
                settings.ScannedLogs.Add(name);
                settings.Save();
                Flown?.Invoke();
            });
        }
    }

    /// <summary>Counts a ship as flown, on the UI thread.</summary>
    void Flew(string code, DateTime at, bool newSession)
    {
        var ship = settings.Ships.TryGetValue(code, out var known) ? known : settings.Ships[code] = new FlownShip();
        if (at > ship.LastFlown)
            ship.LastFlown = at;
        if (newSession)
            ship.Sessions++;
    }

    /// <summary>The time at the start of a log line, such as &lt;2026-07-04T10:26:31.574Z&gt;.</summary>
    static DateTime? Time(string line) => line.Length > 26 && line[0] == '<' && DateTime.TryParse(line.AsSpan(1, 24), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var at) ? at : null;

    /// <summary>Game.log sits in the channel folder (LIVE, PTU) that holds the keybind file's user folder.</summary>
    static string? Find(string? bindsFile)
    {
        // actionmaps.xml is in default, under Profiles, 0, client and user, five folders below the channel.
        var folder = bindsFile == null ? null : new FileInfo(bindsFile).Directory;
        for (int i = 0; i < 5 && folder != null; i++)
            folder = folder.Parent;
        string? log = folder == null ? null : Path.Combine(folder.FullName, "Game.log");
        return log != null && File.Exists(log) ? log : null;
    }

    // "... | NOT AUTH | ARGO_MOLE_9738671761851[9738671761851]|CSCItemNavigation::..."
    [GeneratedRegex(@"\[ItemNavigation\]\[CL\].*?\| ([A-Za-z0-9_]+?)_(\d{6,})\[\2\]\|CSCItemNavigation")]
    private static partial Regex Navigation();

    // "<Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [...] releasing control token for 'ARGO_MOLE_9738671761851'"
    [GeneratedRegex(@"ClearDriver: Local client node \[\d+\] releasing control token for '([A-Za-z0-9_]+?)_\d{6,}'")]
    private static partial Regex LeftSeat();

    /// <summary>What one log line says: a ship you're in, null when you got up, or nothing.</summary>
    public static (bool Says, string? Code) Parse(string line)
    {
        // "Local Route Guard" lines are logged for every ship that loads in nearby, so they say nothing about yours.
        if (line.Contains("[ItemNavigation][CL]") && !line.Contains("<Local Route Guard") && Navigation().Match(line) is { Success: true } flying)
            return (true, flying.Groups[1].Value);
        if (line.Contains("ClearDriver") && LeftSeat().IsMatch(line))
            return (true, null);
        return (false, null);
    }

    void Read()
    {
        if (Log == null || !reading.TryEnter())
            return;
        try
        {
            using var file = new FileStream(Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // A shorter file is a new game session: start over, out of any ship.
            if (file.Length < position)
            {
                (position, partial) = (0, "");
                Set(null);
            }

            if (file.Length == position)
                return;
            // On the first read of a long log only its end matters.
            position = Math.Max(position, file.Length - MaxRead);
            file.Position = position;
            var bytes = new byte[file.Length - position];
            file.ReadExactly(bytes);
            position += bytes.Length;
            string text = partial + Encoding.UTF8.GetString(bytes);
            int end = text.LastIndexOf('\n');
            partial = end < 0 ? text : text[(end + 1)..];
            if (end < 0)
                return;
            string? code = Current?.Code;
            bool changed = false;
            var flown = new Dictionary<string, DateTime>();
            foreach (string line in text[..end].Split('\n'))
                if (Parse(line) is (true, var said))
                {
                    (code, changed) = (said, true);
                    if (said != null)
                        flown[said] = Time(line) ?? DateTime.UtcNow;
                }
            if (changed)
                Set(code);
            // Sessions are counted from the saved logs only: this one becomes one when the game next starts.
            if (flown.Count > 0)
                post(() =>
                {
                    foreach (var (ship, at) in flown)
                        Flew(ship, at, newSession: false);
                    settings.Save();
                    Flown?.Invoke();
                });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The game rotating its log; the next read tries again.
        }
        finally
        {
            reading.Exit();
        }
    }

    void Set(string? code)
    {
        if (code == Current?.Code)
            return;
        Current = code == null ? null : new Ship(code, Name(code), Page(code));
        Changed?.Invoke(Current);
    }

    static readonly Dictionary<string, string> Makers = new()
    {
        ["AEGS"] = "Aegis", ["ANVL"] = "Anvil", ["AOPOA"] = "Aopoa", ["XNAA"] = "Aopoa", ["ARGO"] = "Argo", ["BANU"] = "Banu", ["CNOU"] = "C.O.", ["CRUS"] = "Crusader",
        ["DRAK"] = "Drake", ["ESPR"] = "Esperia", ["GAMA"] = "Gatac", ["GRIN"] = "Greycat", ["KRIG"] = "Kruger", ["MISC"] = "MISC", ["MRAI"] = "Mirai", ["ORIG"] = "Origin",
        ["RSI"] = "RSI", ["TMBL"] = "Tumbril", ["VNCL"] = "Vanduul"
    };

    /// <summary>ARGO_MOLE → Argo MOLE, ANVL_Hornet_F7A_Mk2 → Anvil Hornet F7A Mk2.</summary>
    public static string Name(string code)
    {
        var parts = code.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return code;
        string maker = Makers.GetValueOrDefault(parts[0].ToUpperInvariant(), parts[0]);
        return parts.Length == 1 ? maker : maker + " " + string.Join(" ", parts[1..]);
    }

    /// <summary>The phone page that suits the ship's job, when it has one.</summary>
    public static string? Page(string code) => Regex.IsMatch(code, "Prospector|MOLE|Golem|Arrastra|Vulture|Reclaimer|Fortune|Salvation", RegexOptions.IgnoreCase) ? "work" : null;

    public void Dispose() => timer.Dispose();
}
