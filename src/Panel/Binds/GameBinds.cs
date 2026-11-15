using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace ArnoSc.Panel;

/// <summary>Changes the game's own keybinds. Editing its actionmaps.xml doesn't stick (the game keeps
/// its binds elsewhere too and writes that file back from them), so the panel writes a control profile
/// into the game's controls/mappings folder instead, which you load in the game's keybinding options;
/// the game then saves the binds itself.</summary>
public static class GameBinds
{
    /// <summary>The profile's name in the game's list, and the one holding your binds as they were
    /// before the panel's first profile, to load for undoing it.</summary>
    public const string Profile = "sc_panel", Before = "sc_panel_before";

    /// <summary>The game's default keyboard key for every action, by "map/action"; a space means unbound.
    /// From defaults.tsv, made by tools/defaults.py from the game's defaultProfile.xml.</summary>
    public static readonly IReadOnlyDictionary<string, string> Defaults = LoadDefaults();

    static Dictionary<string, string> LoadDefaults()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("defaults.tsv")!;
        using var reader = new StreamReader(stream);
        var defaults = new Dictionary<string, string>();
        while (reader.ReadLine() is { } line)
            if (line.Split('\t') is [var map, var action, var key])
                defaults[map + "/" + action] = key;
        return defaults;
    }

    /// <summary>A bind in one form, so <c>N+LAlt</c> and <c>lalt+n</c> compare equal. Empty when unbound.</summary>
    public static string Normal(string? bind) => string.IsNullOrWhiteSpace(bind) ? "" : Keys.Parse(bind) is { } keys ? Keys.Bind(keys) : bind.Trim().ToLowerInvariant();

    /// <summary>The game's control profiles folder, from its actionmaps.xml: user/client/0/controls/mappings.</summary>
    public static string MappingsFolder(string actionmaps) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(actionmaps)!, "..", "..", "controls", "mappings"));

    public static string ProfileFile(string actionmaps, string name) => Path.Combine(MappingsFolder(actionmaps), $"layout_{name}_exported.xml");

    /// <summary>Writes the sc_panel control profile: every keyboard bind in <paramref name="actionmaps"/>
    /// with <paramref name="changes"/> on top, each "map/action" to its new key, a space or empty for
    /// unbound. The first time, it also writes sc_panel_before, the binds as they were. Returns the
    /// problem, or null when it worked.</summary>
    public static string? WriteProfile(string actionmaps, IReadOnlyDictionary<string, string> changes)
    {
        try
        {
            var binds = Read(actionmaps);
            Directory.CreateDirectory(MappingsFolder(actionmaps));
            if (!File.Exists(ProfileFile(actionmaps, Before)))
                Save(ProfileFile(actionmaps, Before), Before, binds);
            foreach (var (name, bind) in changes)
            {
                string normal = Normal(bind);
                if (normal == Normal(Defaults.GetValueOrDefault(name, " ")))
                    binds.Remove(name);
                else
                    binds[name] = normal.Length == 0 ? " " : normal;
            }

            Save(ProfileFile(actionmaps, Profile), Profile, binds);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            return $"The control profile couldn't be written: {ex.Message}";
        }
    }

    /// <summary>The game's keyboard binds changed from the defaults, by "map/action": those in its
    /// actionmaps.xml, then those in the sc_panel profile that the file doesn't have. Once loaded, the
    /// game keeps a profile's binds without writing them into actionmaps.xml.</summary>
    public static Dictionary<string, string> Read(string actionmaps)
    {
        var binds = new Dictionary<string, string>();
        var document = XDocument.Load(actionmaps);
        var profile = document.Root?.Elements("ActionProfiles").FirstOrDefault(p => (string?)p.Attribute("profileName") == "default") ?? document.Root?.Element("ActionProfiles");
        Add(binds, profile);
        string mine = ProfileFile(actionmaps, Profile);
        if (File.Exists(mine))
            Add(binds, XDocument.Load(mine).Root);
        return binds;
    }

    static void Add(Dictionary<string, string> binds, XElement? from)
    {
        foreach (var map in from?.Elements("actionmap") ?? [])
            foreach (var action in map.Elements("action"))
                if (action.Elements("rebind").Select(r => (string?)r.Attribute("input")).FirstOrDefault(i => i?.StartsWith("kb1_") == true) is { } input)
                    binds.TryAdd((string?)map.Attribute("name") + "/" + (string?)action.Attribute("name"), input[4..]);
    }

    /// <summary>A profile as the game exports one: keyboard only, so loading it leaves a gamepad's
    /// or stick's binds alone.</summary>
    static void Save(string file, string name, Dictionary<string, string> binds)
    {
        var root = new XElement("ActionMaps", new XAttribute("version", "1"), new XAttribute("optionsVersion", "2"), new XAttribute("rebindVersion", "2"), new XAttribute("profileName", name),
            new XElement("CustomisationUIHeader", new XAttribute("label", name), new XAttribute("description", ""), new XAttribute("image", ""),
                new XElement("devices", new XElement("keyboard", new XAttribute("instance", "1")))),
            new XElement("modifiers"));
        foreach (var map in binds.GroupBy(b => b.Key[..b.Key.IndexOf('/')]))
            root.Add(new XElement("actionmap", new XAttribute("name", map.Key),
                map.Select(b => new XElement("action", new XAttribute("name", b.Key[(map.Key.Length + 1)..]), new XElement("rebind", new XAttribute("input", "kb1_" + b.Value))))));
        // Written next to it and moved over it, so a crash halfway leaves the old file whole.
        string temp = file + ".new";
        using (var writer = XmlWriter.Create(temp, new XmlWriterSettings { Indent = true, IndentChars = " ", OmitXmlDeclaration = true, Encoding = new System.Text.UTF8Encoding(false) }))
            new XDocument(root).Save(writer);
        File.Move(temp, file, overwrite: true);
    }

    /// <summary>Other actions in the same map already on <paramref name="bind"/>, by action name.
    /// <paramref name="current"/> gives each "map/action" its bind as it is now. Keys the game's
    /// defaults share on purpose (Landing Gear on a tap of N, Auto Land on a hold) don't count.</summary>
    public static IEnumerable<string> Clashes(string map, string action, string bind, Func<string, string> current)
    {
        string normal = Normal(bind);
        if (normal.Length == 0)
            return [];
        bool mineIsDefault = Normal(Defaults.GetValueOrDefault(map + "/" + action)) == normal;
        return Defaults.Where(d => d.Key.StartsWith(map + "/", StringComparison.Ordinal) && d.Key != map + "/" + action && Normal(current(d.Key)) == normal && !(mineIsDefault && Normal(d.Value) == normal))
            .Select(d => d.Key[(map.Length + 1)..]);
    }

    /// <summary>Keys free in every map, for the on and off actions: Right Ctrl with the numpad, then with F1–F12.
    /// No default uses Right Ctrl with these.</summary>
    public static IEnumerable<string> Spare(Func<string, string> current)
    {
        var used = Defaults.Keys.Select(k => Normal(current(k))).Where(b => b.Length > 0).ToHashSet();
        string[] keys = ["np_1", "np_2", "np_3", "np_4", "np_5", "np_6", "np_7", "np_8", "np_9", "np_0", "np_period", "np_divide", "np_multiply", "np_subtract", "np_add",
            "f1", "f2", "f3", "f4", "f5", "f6", "f7", "f8", "f9", "f10", "f11", "f12"];
        return keys.Select(k => "rctrl+" + k).Where(b => !used.Contains(Normal(b)));
    }
}
