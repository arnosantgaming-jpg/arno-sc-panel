using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using QRCoder;

namespace ArnoSc.Panel;

/// <summary>The phone panel: a page phones on the network open while this is on, with a button
/// for each game action. A press there becomes a key press on this PC, through the virtual
/// keyboard, so it reaches whatever window is in front: the game, while you play.</summary>
public sealed class PhoneBoard
{
    readonly Settings settings;
    readonly Bindings bindings;
    readonly Presser presser;
    readonly ShipWatch ships;
    readonly Telemetry telemetry;
    readonly Lock lampLock = new();
    readonly HashSet<string> lamps = new();
    /// <summary>Toggles just pressed on the phone, shown the way they were pressed until the game's
    /// telemetry agrees or a moment passes, so the lamp doesn't flick back while the game catches up.</summary>
    readonly Dictionary<string, (bool On, long Until)> pressed = new();
    const long PressedMs = 1500;
    PhoneServer? server;
    long lastSeen;
    // A phone app asking for the key, waiting for Allow or Deny on the PC; one at a time.
    static readonly TimeSpan PairWait = TimeSpan.FromSeconds(60);
    readonly Lock pairLock = new();
    (string Id, string Phone, bool? Allowed, DateTimeOffset At)? pairing;

    public PhoneBoard(Settings settings, Bindings bindings, Presser presser, ShipWatch ships, Telemetry telemetry)
    {
        this.ships = ships;
        this.telemetry = telemetry;
        this.settings = settings;
        this.bindings = bindings;
        this.presser = presser;
    }

    /// <summary>A phone asks to connect: shows its name and calls back with Allow (true) or Deny,
    /// or false when nobody answers in time, and whether to remember the phone; set by the main window.</summary>
    public Action<string, TimeSpan, Action<bool, bool>>? PairAsked { get; set; }

    public bool Running => server != null;
    public string? Problem { get; private set; }
    public int Port => server?.Port ?? PhoneServer.DefaultPort;
    /// <summary>Whether a phone asked for anything in the last few seconds.</summary>
    public bool PhoneConnected => Environment.TickCount64 - Volatile.Read(ref lastSeen) < 5000;
    /// <summary>The private link to open on a phone, null while off or without a network.</summary>
    public string? Link => server != null && PhoneServer.LocalAddress() is { } address ? $"http://{address}:{Port}/?k={settings.Key}" : null;

    public bool Start(int port = PhoneServer.DefaultPort)
    {
        if (server != null)
            return true;
        if (settings.Key.Length == 0)
        {
            settings.Key = PhoneServer.NewKey();
            settings.Save();
        }

        var starting = new PhoneServer(settings.Key, Answer, port, Open);
        try
        {
            starting.Start();
        }
        catch (SocketException)
        {
            starting.Dispose();
            Problem = $"Port {port} is in use by something else.";
            return false;
        }

        (server, Problem) = (starting, null);
        return true;
    }

    public void Stop()
    {
        server?.Dispose();
        server = null;
        presser.ReleaseAll();
    }

    /// <summary>Replaces the link, so a phone that had the old one can't use it any more.</summary>
    public void NewLink()
    {
        bool running = Running;
        Stop();
        settings.Key = PhoneServer.NewKey();
        // A remembered phone would just fetch the new key, so it's forgotten too.
        settings.Phones.Clear();
        settings.Save();
        if (running)
            Start();
    }

    public void ForgetPhones()
    {
        settings.Phones.Clear();
        settings.Save();
    }

    /// <summary>The link as a QR code, null without one.</summary>
    public Bitmap? Code()
    {
        if (Link is not { } link)
            return null;
        using var data = new QRCodeGenerator().CreateQrCode(link, QRCodeGenerator.ECCLevel.M);
        using var image = new MemoryStream(new PngByteQRCode(data).GetGraphic(8));
        return new Bitmap(image);
    }

    /// <summary>Puts every lamp out, for when they no longer match the ship.</summary>
    public void ClearLamps()
    {
        lock (lampLock)
        {
            lamps.Clear();
            pressed.Clear();
        }
    }

    /// <summary>A lamp as the phone shows it: the game's telemetry when it tells, else the phone's own
    /// record of presses. Live says it came from the game. Called with lampLock held.</summary>
    (bool On, bool Moving, bool Live) Shown(string id, IReadOnlyDictionary<string, Lamp> live)
    {
        if (!live.TryGetValue(id, out var lamp))
            return (lamps.Contains(id), false, false);
        if (pressed.TryGetValue(id, out var press))
        {
            if (press.On != lamp.On && Environment.TickCount64 < press.Until)
                return (press.On, lamp.Moving, true);
            pressed.Remove(id);
        }
        // Kept in step, so the lamps stay right if the telemetry stops.
        if (lamp.On)
            lamps.Add(id);
        else
            lamps.Remove(id);
        return (lamp.On, lamp.Moving, true);
    }

    /// <summary>Flips a toggle's lamp for a press on the phone, and returns which way it now points.</summary>
    bool Pressed(GameAction action)
    {
        var live = telemetry.Lamps;
        lock (lampLock)
        {
            var (was, _, isLive) = Shown(action.Id, live);
            if (isLive)
                pressed[action.Id] = (!was, Environment.TickCount64 + PressedMs);
            if (was)
                lamps.Remove(action.Id);
            else
                lamps.Add(action.Id);
            return !was;
        }
    }

    async Task<PhoneReply> Answer(string method, string path, IReadOnlyDictionary<string, string> query)
    {
        Volatile.Write(ref lastSeen, Environment.TickCount64);
        if (method == "POST")
            return path switch
            {
                "/press" => await Dispatcher.UIThread.InvokeAsync(() => Press(query)),
                "/custom" => await Dispatcher.UIThread.InvokeAsync(() => SetCustom(query)),
                _ => PhoneReply.Text(404, "Not found")
            };
        return path switch
        {
            "/" => new PhoneReply(200, "text/html; charset=utf-8", Resource("panel.html")),
            "/keep-awake.mp4" => new PhoneReply(200, "video/mp4", Resource("keep-awake.mp4"), Keep: true),
            "/fonts/rajdhani-500.woff2" or "/fonts/rajdhani-600.woff2" or "/fonts/rajdhani-700.woff2" => new PhoneReply(200, "font/woff2", Resource(path[7..]), Keep: true),
            "/state" => Json(await Dispatcher.UIThread.InvokeAsync(State)),
            _ => PhoneReply.Text(404, "Not found")
        };
    }

    /// <summary>What answers without the key: /hello says this is the panel, so the phone app can
    /// find the PC on the network, and /pair asks for the key, which is given only after Allow is
    /// clicked on the PC. POST starts asking; GET with its id says whether the answer is in.</summary>
    PhoneReply Open(string method, string path, IReadOnlyDictionary<string, string> query)
    {
        if (path == "/hello")
            return Json(new { app = "arno-sc-panel", computer = Environment.MachineName });
        var now = DateTimeOffset.UtcNow;
        lock (pairLock)
        {
            if (pairing is { } old && now - old.At > PairWait + TimeSpan.FromSeconds(10))
                pairing = null;
            if (method == "POST")
            {
                if (pairing is { Allowed: null })
                    return PhoneReply.Text(409, "Another phone is waiting for an answer on the PC.");
                string device = new string(query.GetValueOrDefault("device", "").Where(c => !char.IsControl(c)).Take(40).ToArray()).Trim();
                string phone = new string(query.GetValueOrDefault("phone", "").Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').Take(64).ToArray());
                // Phones is changed on the UI thread only; a stale read here at worst asks once more.
                if (phone.Length > 0 && settings.Phones.Contains(phone))
                    return Json(new { key = settings.Key, port = Port });
                string id = PhoneServer.NewKey();
                pairing = (id, phone, null, now);
                Dispatcher.UIThread.Post(() =>
                {
                    if (PairAsked == null)
                        Answered(id, false, false);
                    else
                        PairAsked(device.Length > 0 ? device : "A phone", PairWait, (allowed, remember) => Answered(id, allowed, remember));
                });
                return Json(new { id });
            }

            if (pairing is not { } asked || asked.Id != query.GetValueOrDefault("id"))
                return PhoneReply.Text(404, "No such request.");
            if (asked.Allowed == null)
                return new PhoneReply(202, "application/json", JsonSerializer.SerializeToUtf8Bytes(new { waiting = true }));
            pairing = null;
            return asked.Allowed == true ? Json(new { key = settings.Key, port = Port }) : PhoneReply.Text(403, "Not allowed on the PC.");
        }
    }

    void Answered(string id, bool allowed, bool remember)
    {
        string? phone = null;
        lock (pairLock)
            if (pairing is { } asked && asked.Id == id && asked.Allowed == null)
            {
                pairing = (asked.Id, asked.Phone, allowed, asked.At);
                phone = asked.Phone;
            }

        if (allowed && remember && phone is { Length: > 0 } && !settings.Phones.Contains(phone))
        {
            settings.Phones.Add(phone);
            settings.Save();
        }
    }

    static byte[] Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>A fingerprint of the phone page, so a phone still showing an older one reloads it.</summary>
    static readonly string PageVersion = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Resource("panel.html")))[..12];

    static PhoneReply Json(object value) => new(200, "application/json", JsonSerializer.SerializeToUtf8Bytes(value));

    /// <summary>The pages and buttons, with each one's keys and lamp.</summary>
    public object State()
    {
        var live = telemetry.Lamps;
        var hud = telemetry.Hud is { InGame: true } inGame ? inGame : null;
        // The game's own name for the ship, as soon as you sit; else the one from its log.
        var ship = hud is { InVehicle: true, Ship: { Length: > 0 } named }
            ? new { code = named, name = named, page = ShipWatch.Page(named) }
            : ships.Current is { } logged ? new { code = logged.Code, name = logged.Name, page = logged.Page } : null;
        Dictionary<string, (bool On, bool Moving, bool Live)> lit;
        lock (lampLock)
            lit = Catalog.Actions.Where(a => a.Kind == Kind.Toggle).ToDictionary(a => a.Id, a => Shown(a.Id, live));
        var pages = Catalog.Pages.Where(p => !settings.HiddenPages.Contains(p.Id)).ToArray();
        return new
        {
            version = PageVersion,
            computer = Environment.MachineName,
            telemetry = telemetry.State == TelemetryState.Connected,
            ship,
            // What the game reports, for the strip over the buttons; null without telemetry.
            game = hud == null ? null : new
            {
                vehicle = hud.InVehicle,
                page = settings.ModePages ? hud.ModePage : null,
                master = hud.InVehicle ? hud.MasterName : null,
                spooled = hud.Spooled,
                quantum = hud.InVehicle ? hud.QuantumName : null,
                speed = hud.InVehicle ? hud.Speed : null,
                fuel = hud.InVehicle ? hud.Fuel : null,
                quantumFuel = hud.InVehicle ? hud.QuantumFuel : null,
                shields = hud.InVehicle ? hud.Shields : null,
                hull = hud.InVehicle ? hud.Hull : null,
                health = hud.HasPlayer && hud.HealthMax > 0 ? hud.Health / hud.HealthMax : null,
                warnings = hud.InVehicle
                    ? HudState.WarningNames.Select((name, i) => (name, w: hud.Warnings[i])).Where(x => x.w >= Warning.MinorFlashing)
                        .Select(x => new { x.name, major = x.w >= Warning.MajorFlashing, flashing = x.w is Warning.MinorFlashing or Warning.MajorFlashing })
                    : null
            },
            flown = ships.Known.Select(k => new { code = k.Code, name = k.Name, last = k.LastFlown.ToString("yyyy-MM-dd"), sessions = k.Sessions }),
            keyboard = new { works = presser.Keyboard.Works, text = presser.Keyboard.Description },
            pages = pages.Select(p => new { id = p.Id, name = p.Name }),
            custom = settings.Custom,
            // Every button, even those on hidden pages, so the Custom page can be filled from all of them.
            buttons = Catalog.Actions.Select(a =>
            {
                var bound = bindings.For(a);
                var set = Set(a);
                // The on and off keys are too long for a button; saying it switches each way is enough.
                string keys = set != null ? "on · off keys" : bound.Text;
                var on = pages.Where(p => a.On(p.Id) || p.Id == Catalog.Custom && settings.Custom.Contains(a.Id)).Select(p => p.Id);
                var lamp = lit.GetValueOrDefault(a.Id);
                return new { id = a.Id, pages = on, home = Catalog.Pages.First(p => p.Id == a.Page).Name, label = a.Label, kind = a.Kind.ToString().ToLowerInvariant(), icon = a.Icon, guarded = a.Guarded, keys, usable = bound.Usable || set != null, on = lamp.On, moving = lamp.Moving, live = lamp.Live };
            })
        };
    }

    /// <summary>Sets the Custom page's buttons, in order: ids=a,b,c from the phone.</summary>
    PhoneReply SetCustom(IReadOnlyDictionary<string, string> query)
    {
        var ids = query.GetValueOrDefault("ids", "").Split(',', StringSplitOptions.RemoveEmptyEntries).Where(id => Catalog.Find(id) != null).Distinct().ToList();
        settings.Custom = ids;
        settings.Save();
        return PhoneReply.Text(200, "Done");
    }

    /// <summary>One press on the phone: tap, down (sent again every half second while held), up,
    /// lamp (flips a lamp without pressing, to match the ship again) or reset (all lamps out).</summary>
    public PhoneReply Press(IReadOnlyDictionary<string, string> query)
    {
        string what = query.GetValueOrDefault("a", "");
        if (what == "reset")
        {
            ClearLamps();
            return PhoneReply.Text(200, "Done");
        }

        if (Catalog.Find(query.GetValueOrDefault("id", "")) is not { } action)
            return PhoneReply.Text(404, "No such button");
        if (what == "lamp")
        {
            // A lamp the game reports can't be set by hand: it would only flick back.
            if (!telemetry.Lamps.ContainsKey(action.Id))
                Flip(action);
            return PhoneReply.Text(200, "Done");
        }

        if (what == "up")
        {
            presser.Release(action.Id);
            return PhoneReply.Text(200, "Done");
        }

        var bound = bindings.For(action);
        if (what == "tap" && Set(action) is { } set)
        {
            // The lamp says which way to go: the game's own on or off, not its toggle.
            bool on = Pressed(action);
            var keys = on ? set.On : set.Off;
            _ = presser.Tap($"{action.Label} {(on ? "on" : "off")}", keys);
            return PhoneReply.Text(200, "Done");
        }

        if (!bound.Usable)
            return PhoneReply.Text(409, $"{action.Label} has no keyboard key. Set one in the game, or in SC Panel on the PC.");
        switch (what)
        {
            case "tap" when action.Kind != Kind.Hold:
                if (action.Kind == Kind.Toggle)
                    Pressed(action);
                _ = presser.Tap(action.Label, bound.Keys!);
                break;
            case "down" when action.Kind == Kind.Hold:
                _ = presser.Hold(action.Id, action.Label, bound.Keys!);
                break;
            default:
                return PhoneReply.Text(400, "Unknown press");
        }

        return PhoneReply.Text(200, "Done");
    }

    /// <summary>The keys of a toggle's separate on and off actions, when both have one.</summary>
    (Key[] On, Key[] Off)? Set(GameAction action)
    {
        if (action.SetOn == null || action.SetOff == null || Catalog.Switches.FirstOrDefault(s => s.Id == action.SetOn) is not { } on || Catalog.Switches.FirstOrDefault(s => s.Id == action.SetOff) is not { } off)
            return null;
        var (onKeys, offKeys) = (bindings.For(on), bindings.For(off));
        return onKeys.Usable && offKeys.Usable ? (onKeys.Keys!, offKeys.Keys!) : null;
    }

    void Flip(GameAction action)
    {
        lock (lampLock)
            if (!lamps.Remove(action.Id))
                lamps.Add(action.Id);
    }
}
