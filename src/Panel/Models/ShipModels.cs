using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArnoSc.Panel;

/// <summary>A ship's hologram as the HUD draws it: points (x across, y up, z along the ship,
/// half its length 1) and the edges between them, in pairs of point numbers.</summary>
public sealed record ShipModel(string Name, float[] Points, int[] Edges);

/// <summary>Gets the HUD's hologram of the ship you're in from the RSI website's own Holoviewer:
/// the list of ships and their model files from the website's store, then the ship's model
/// (an OpenCTM file of a few MB), downloaded once. Only the creases of the model are kept, where
/// its surface bends sharply, which outline the ship as a hologram does; they're kept on this PC
/// in the panel's folder, under holograms. The models are Cloud Imperium's; they're only fetched
/// and drawn here, never shared.</summary>
public sealed class ShipModels
{
    const string Store = "https://robertsspaceindustries.com/graphql";
    const string Query = "query($q: SearchQuery!){ store(name:\"pledge\", browse:true){ search(query:$q){ resources { ... on RSIShip { id name manufacturer { name } media { ctm } } } } } }";
    /// <summary>The most edges kept: the longest, so the outline stays and the busy detail goes.</summary>
    const int MaxEdges = 30_000;
    /// <summary>Faces meeting at a sharper angle than this make an edge.</summary>
    const double CreaseDegrees = 35;

    sealed record Entry(string Id, string Name, string Maker, string Url);

    readonly Settings settings;
    readonly HttpClient http;
    readonly Lock gate = new();
    readonly Dictionary<string, ShipModel?> models = new();
    List<Entry>? catalog;
    Task? working;
    string? wanted;

    public ShipModels(Settings settings, string version)
    {
        this.settings = settings;
        http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"arno-sc-panel/{version}");
    }

    static string Folder => Path.Combine(Settings.Folder, "holograms");

    /// <summary>What's happening with the last ship asked for, for the HUD to show.</summary>
    public string? Status { get; private set; }

    /// <summary>The hologram for the ship with this name (as the game's telemetry gives it), or null
    /// while it's being fetched, or when there's none. Asking starts the fetch.</summary>
    public ShipModel? For(string? ship)
    {
        if (!settings.Holograms || string.IsNullOrWhiteSpace(ship))
            return null;
        lock (gate)
        {
            if (models.TryGetValue(ship, out var known))
                return known;
            wanted = ship;
            if (working is not { IsCompleted: false })
                working = Task.Run(Work);
            return null;
        }
    }

    async Task Work()
    {
        while (true)
        {
            string? ship;
            lock (gate)
            {
                ship = wanted;
                wanted = null;
                if (ship == null || models.ContainsKey(ship))
                    return;
            }
            ShipModel? model = null;
            try
            {
                model = await Load(ship);
                Status = model == null ? "No hologram for this ship on the RSI website" : null;
            }
            catch (Exception ex)
            {
                Status = "Couldn't get the hologram: " + ex.Message;
                // Tried again when asked again, after a while.
                await Task.Delay(TimeSpan.FromMinutes(1));
                continue;
            }
            lock (gate)
                models[ship] = model;
        }
    }

    async Task<ShipModel?> Load(string ship)
    {
        var list = await Catalog();
        if (Match(list, ship) is not { } entry)
            return null;
        Directory.CreateDirectory(Folder);
        string cached = Path.Combine(Folder, $"{entry.Id}.edges");
        if (File.Exists(cached) && ReadCache(cached, entry.Name) is { } kept)
            return kept;
        Status = $"Downloading the {entry.Name} hologram…";
        var file = await http.GetByteArrayAsync(entry.Url);
        Status = $"Drawing the {entry.Name} hologram…";
        var model = Outline(entry.Name, Ctm.Read(file));
        WriteCache(cached, model);
        return model;
    }

    /// <summary>The website's ships and their model files, kept for a week.</summary>
    async Task<List<Entry>> Catalog()
    {
        if (catalog != null)
            return catalog;
        string file = Path.Combine(Folder, "ships.json");
        if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromDays(7))
            try
            {
                return catalog = JsonSerializer.Deserialize<List<Entry>>(await File.ReadAllTextAsync(file)) ?? [];
            }
            catch (JsonException)
            {
            }

        Status = "Getting the list of ship holograms from the RSI website…";
        var list = new List<Entry>();
        for (int page = 1; page <= 40; page++)
        {
            var body = new JsonObject { ["query"] = Query, ["variables"] = new JsonObject { ["q"] = new JsonObject { ["ships"] = new JsonObject { ["all"] = true }, ["limit"] = 30, ["page"] = page, ["sort"] = new JsonObject { ["field"] = "name", ["direction"] = "asc" } } } };
            using var reply = await http.PostAsync(Store, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"));
            reply.EnsureSuccessStatusCode();
            var found = JsonNode.Parse(await reply.Content.ReadAsStringAsync())?["data"]?["store"]?["search"]?["resources"]?.AsArray();
            if (found == null || found.Count == 0)
                break;
            // Sorted, or the pages come in a different order each time and miss ships.
            foreach (var ship in found)
                if (ship?["media"]?["ctm"]?.GetValue<string>() is { Length: > 0 } link && Address(link) is { } url
                    && ship["id"]?.ToString() is { Length: > 0 } id && id.All(char.IsAsciiLetterOrDigit) && !list.Any(e => e.Id == id))
                    list.Add(new Entry(id, ship["name"]?.GetValue<string>()?.Trim() ?? "", ship["manufacturer"]?["name"]?.GetValue<string>() ?? "", url));
        }
        if (list.Count == 0)
            throw new InvalidOperationException("the RSI website listed no ships");
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(list));
        return catalog = list;
    }

    /// <summary>A model's address: newer ones are whole, older ones on the website itself ("/media/…").
    /// Only Roberts Space Industries' own sites.</summary>
    static string? Address(string link)
    {
        if (link.StartsWith('/') && !link.StartsWith("//", StringComparison.Ordinal))
            link = "https://robertsspaceindustries.com" + link;
        return Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == "https"
            && (uri.Host == "robertsspaceindustries.com" || uri.Host.EndsWith(".robertsspaceindustries.com", StringComparison.Ordinal))
            ? uri.ToString() : null;
    }

    static string[] Words(string text) => new string(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The website's ship for the game's name of it, such as "Anvil F7A Hornet Mk II" for
    /// the F7A Hornet Mk II: the one with the most of its name's words in the game's name, all of them there.</summary>
    static Entry? Match(List<Entry> list, string ship)
    {
        var said = Words(ship).ToHashSet();
        return list
            .Select(e => (Entry: e, Words: Words(e.Name)))
            .Where(e => e.Words.Length > 0 && e.Words.All(said.Contains))
            .OrderByDescending(e => e.Words.Length)
            .ThenByDescending(e => Words(e.Entry.Maker).Count(said.Contains))
            .Select(e => e.Entry)
            .FirstOrDefault();
    }

    /// <summary>The creases of a mesh: edges where its faces meet at a sharp angle, and open edges,
    /// the longest of them, centred and sized so half the ship's length is 1.</summary>
    static ShipModel Outline(string name, Ctm.Mesh mesh)
    {
        var p = mesh.Points;
        // Points at the same place are one, so seams between parts don't show as edges.
        double size = Math.Max(Math.Max(mesh.Max[0] - mesh.Min[0], mesh.Max[1] - mesh.Min[1]), mesh.Max[2] - mesh.Min[2]);
        double snap = size / 2000;
        var merged = new Dictionary<(long, long, long), int>();
        var same = new int[p.Length / 3];
        var points = new List<float>();
        for (int i = 0; i < same.Length; i++)
        {
            var key = ((long)Math.Round(p[i * 3] / snap), (long)Math.Round(p[i * 3 + 1] / snap), (long)Math.Round(p[i * 3 + 2] / snap));
            if (!merged.TryGetValue(key, out int at))
            {
                merged[key] = at = points.Count / 3;
                points.Add(p[i * 3]);
                points.Add(p[i * 3 + 1]);
                points.Add(p[i * 3 + 2]);
            }
            same[i] = at;
        }

        var q = points.ToArray();
        var t = mesh.Triangles;
        int faces = t.Length / 3;
        var normals = new float[faces * 3];
        // Each edge, by its two points, and the faces on it: the first, and the second or -1.
        var edges = new Dictionary<long, (int A, int B)>(faces * 2);
        for (int f = 0; f < faces; f++)
        {
            int a = same[t[f * 3]], b = same[t[f * 3 + 1]], c = same[t[f * 3 + 2]];
            if (a == b || b == c || a == c)
                continue;
            float ux = q[b * 3] - q[a * 3], uy = q[b * 3 + 1] - q[a * 3 + 1], uz = q[b * 3 + 2] - q[a * 3 + 2];
            float vx = q[c * 3] - q[a * 3], vy = q[c * 3 + 1] - q[a * 3 + 1], vz = q[c * 3 + 2] - q[a * 3 + 2];
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            float length = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            if (length == 0)
                continue;
            (normals[f * 3], normals[f * 3 + 1], normals[f * 3 + 2]) = (nx / length, ny / length, nz / length);
            foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) })
            {
                long key = (long)Math.Min(x, y) << 32 | (uint)Math.Max(x, y);
                edges[key] = edges.TryGetValue(key, out var on) ? (on.A, on.B == -1 ? f : -2) : (f, -1);
            }
        }

        float crease = (float)Math.Cos(CreaseDegrees * Math.PI / 180);
        var kept = new List<(long Key, float Length)>();
        foreach (var (key, on) in edges)
        {
            bool sharp = on.B == -1 || on.B >= 0 && normals[on.A * 3] * normals[on.B * 3] + normals[on.A * 3 + 1] * normals[on.B * 3 + 1] + normals[on.A * 3 + 2] * normals[on.B * 3 + 2] < crease;
            if (!sharp)
                continue;
            int a = (int)(key >> 32), b = (int)(key & 0xFFFFFFFF);
            float dx = q[a * 3] - q[b * 3], dy = q[a * 3 + 1] - q[b * 3 + 1], dz = q[a * 3 + 2] - q[b * 3 + 2];
            kept.Add((key, dx * dx + dy * dy + dz * dz));
        }
        // Longest first: the HUD's glow pass draws only the first few thousand.
        kept = kept.OrderByDescending(k => k.Length).Take(MaxEdges).ToList();

        // Only the points the edges use, centred, with half the length 1.
        var used = new Dictionary<int, int>();
        var outPoints = new List<float>();
        var outEdges = new int[kept.Count * 2];
        float cx = (mesh.Min[0] + mesh.Max[0]) / 2, cy = (mesh.Min[1] + mesh.Max[1]) / 2, cz = (mesh.Min[2] + mesh.Max[2]) / 2;
        float scale = 2f / (float)size;
        int Use(int point)
        {
            if (!used.TryGetValue(point, out int at))
            {
                used[point] = at = outPoints.Count / 3;
                outPoints.Add((q[point * 3] - cx) * scale);
                outPoints.Add((q[point * 3 + 1] - cy) * scale);
                outPoints.Add((q[point * 3 + 2] - cz) * scale);
            }
            return at;
        }
        for (int i = 0; i < kept.Count; i++)
        {
            outEdges[i * 2] = Use((int)(kept[i].Key >> 32));
            outEdges[i * 2 + 1] = Use((int)(kept[i].Key & 0xFFFFFFFF));
        }
        return new ShipModel(name, outPoints.ToArray(), outEdges);
    }

    static void WriteCache(string file, ShipModel model)
    {
        using var writer = new BinaryWriter(File.Create(file + ".new"));
        writer.Write(0x48534843); // "CHSH"
        writer.Write(model.Points.Length);
        writer.Write(model.Edges.Length);
        foreach (float f in model.Points)
            writer.Write(f);
        foreach (int e in model.Edges)
            writer.Write(e);
        writer.Close();
        File.Move(file + ".new", file, true);
    }

    static ShipModel? ReadCache(string file, string name)
    {
        try
        {
            using var reader = new BinaryReader(File.OpenRead(file));
            if (reader.ReadInt32() != 0x48534843)
                return null;
            int points = reader.ReadInt32(), edges = reader.ReadInt32();
            if (points < 0 || edges < 0 || points > 30_000_000 || edges > 2 * MaxEdges)
                return null;
            var p = new float[points];
            for (int i = 0; i < points; i++)
                p[i] = reader.ReadSingle();
            var e = new int[edges];
            for (int i = 0; i < edges; i++)
                if ((uint)(e[i] = reader.ReadInt32()) >= (uint)(points / 3))
                    return null;
            return new ShipModel(name, p, e);
        }
        catch (Exception ex) when (ex is IOException or EndOfStreamException)
        {
            return null;
        }
    }
}
