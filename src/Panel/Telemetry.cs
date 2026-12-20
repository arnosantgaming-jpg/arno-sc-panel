using System.Net;
using System.Net.Http.Headers;
using System.Xml;

namespace ArnoSc.Panel;

/// <summary>A lamp as the game reports it: on or off, and whether it's still moving there (landing gear).</summary>
public readonly record struct Lamp(bool On, bool Moving = false);

/// <summary>Where the game's telemetry stands, for the PC window and the phone.</summary>
public enum TelemetryState { Off, NoProfile, NoPassphrase, Waiting, Refused, Connected }

/// <summary>Reads the game's own telemetry: the stream Star Citizen serves on this PC (gRPC on
/// 127.0.0.1:2942) once Game Telemetry is on in its Comms options. Only lamps are read from it: what
/// the ship's switches really are, so the phone's lamps match even after a key pressed on the keyboard.
/// It only reads; presses still go through the keyboard. The passphrase the game asks for on every
/// call is read from its player profile (attributes.xml, beside actionmaps.xml), unless one is set in
/// the panel. Only the few fields the lamps use are decoded, by hand, so no schema files are needed;
/// field numbers are from CIG's published telemetry schema (sc.game.telemetry.v1).</summary>
public sealed class Telemetry : IDisposable
{
    const string Service = "/sc.game.telemetry.v1.GameTelemetryService/TelemetryStream";
    const int DefaultPort = 2942;
    /// <summary>Frames come about every 50 ms; this long without one and the lamps aren't trusted.</summary>
    const long StaleMs = 2000;

    readonly Settings settings;
    readonly Func<string?> actionmaps;
    readonly CancellationTokenSource stop = new();
    readonly HttpClient http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(2), PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30) }) { Timeout = Timeout.InfiniteTimeSpan };
    readonly Lock frameLock = new();
    IReadOnlyDictionary<string, Lamp> lamps = new Dictionary<string, Lamp>();
    HudState? hud;
    Contract? contract;
    long lastFrame = long.MinValue;
    CancellationTokenSource? attempt;

    public TelemetryState State { get; private set; } = TelemetryState.Waiting;

    /// <param name="actionmaps">The game's actionmaps.xml as known now; the profile sits beside it.</param>
    public Telemetry(Settings settings, Func<string?> actionmaps)
    {
        this.settings = settings;
        this.actionmaps = actionmaps;
        _ = Task.Run(Run);
    }

    /// <summary>What the game says each lamp is, by button id, empty while not connected; buttons the
    /// game says nothing about (or not in this seat) are left out.</summary>
    public IReadOnlyDictionary<string, Lamp> Lamps
    {
        get
        {
            lock (frameLock)
                return State == TelemetryState.Connected && Environment.TickCount64 - lastFrame < StaleMs ? lamps : new Dictionary<string, Lamp>();
        }
    }

    /// <summary>The latest frame as the HUD shows it, null while not connected.</summary>
    public HudState? Hud
    {
        get
        {
            lock (frameLock)
                return State == TelemetryState.Connected && Environment.TickCount64 - lastFrame < StaleMs ? hud : null;
        }
    }

    public string Describe() => State switch
    {
        TelemetryState.Off => "Off. Lamps follow the phone's presses.",
        TelemetryState.NoProfile => "The game's player profile wasn't found, so its passphrase can't be read. Paste it below.",
        TelemetryState.NoPassphrase => "No passphrase yet. In the game: Options, Comms, FOIP, VR & Head Tracking: turn on Game Telemetry and make a passphrase.",
        TelemetryState.Waiting => "Waiting for the game. Start it with Game Telemetry on in Options, Comms, FOIP, VR & Head Tracking.",
        TelemetryState.Refused => "The game refused the passphrase. It changes when you make a new one in the game; paste the new one below, or clear the box to read it from the game.",
        TelemetryState.Connected => "Connected. Lamps show what the ship's switches really are.",
        _ => ""
    };

    /// <summary>Drops the connection and tries again at once, after a change of passphrase or of the switch.</summary>
    public void Retry() => attempt?.Cancel();

    async Task Run()
    {
        while (!stop.IsCancellationRequested)
        {
            using var once = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            attempt = once;
            var state = await Connect(once.Token);
            Set(state);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(state == TelemetryState.Refused ? 5 : 2), once.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    /// <summary>One connection, until it ends: returns why it ended or couldn't start.</summary>
    async Task<TelemetryState> Connect(CancellationToken token)
    {
        if (!settings.Telemetry)
            return TelemetryState.Off;
        var (passphrase, port, problem) = Passphrase();
        if (passphrase == null)
            return problem;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}{Service}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            // One gRPC message: not compressed, 0 bytes long (the request has no fields).
            Content = new ByteArrayContent(new byte[5])
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        request.Headers.TryAddWithoutValidation("te", "trailers");
        request.Headers.TryAddWithoutValidation("authorization", "Bearer " + passphrase);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (Status(response.Headers) is { } early)
                return Ended(early);
            if (response.StatusCode != HttpStatusCode.OK)
                return TelemetryState.Waiting;
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            var prefix = new byte[5];
            while (true)
            {
                // A stream stuck without frames is given up, so the next try starts clean.
                using var quiet = CancellationTokenSource.CreateLinkedTokenSource(token);
                quiet.CancelAfter(TimeSpan.FromSeconds(5));
                if (!await Fill(stream, prefix, quiet.Token))
                    return Ended(Status(response.TrailingHeaders));
                int length = (prefix[1] << 24) | (prefix[2] << 16) | (prefix[3] << 8) | prefix[4];
                if (prefix[0] != 0 || length is < 0 or > 1 << 20)
                    return TelemetryState.Waiting;
                var frame = new byte[length];
                if (!await Fill(stream, frame, quiet.Token))
                    return TelemetryState.Waiting;
                Read(frame);
            }
        }
        catch (OperationCanceledException)
        {
            return TelemetryState.Waiting;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            // Nothing listening: the game isn't running, or its telemetry is off.
            return TelemetryState.Waiting;
        }
    }

    /// <summary>What a gRPC status means here: 16 is a wrong passphrase, 14 the game having none yet.</summary>
    static TelemetryState Ended(int? status) => status switch
    {
        16 => TelemetryState.Refused,
        14 => TelemetryState.NoPassphrase,
        _ => TelemetryState.Waiting
    };

    static int? Status(HttpHeaders headers) => headers.TryGetValues("grpc-status", out var values) && int.TryParse(values.FirstOrDefault(), out int status) ? status : null;

    static async Task<bool> Fill(Stream stream, byte[] buffer, CancellationToken token)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int got = await stream.ReadAsync(buffer.AsMemory(read), token);
            if (got == 0)
                return false;
            read += got;
        }
        return true;
    }

    void Set(TelemetryState state) => State = state;

    /// <summary>The passphrase (set in the panel, else from the game's profile) and the port (from
    /// USER.cfg's grpc.client.server.port, else 2942), or why there's no passphrase.</summary>
    (string? Passphrase, int Port, TelemetryState Problem) Passphrase()
    {
        string? profile = actionmaps() is { } file ? Path.Combine(Path.GetDirectoryName(file)!, "attributes.xml") : null;
        int port = Environment.GetEnvironmentVariable("SC_PANEL_TELEMETRY_PORT") is { } test && int.TryParse(test, out int testPort) ? testPort : Port(profile) ?? DefaultPort;
        if (Clean(settings.TelemetryPassphrase) is { } set)
            return (set, port, TelemetryState.Connected);
        if (profile == null || !File.Exists(profile))
            return (null, port, TelemetryState.NoProfile);
        return (FromProfile(profile), port, TelemetryState.NoPassphrase);
    }

    /// <summary>A passphrase as the game takes it: trimmed, printable ASCII, at most 128 characters.</summary>
    public static string? Clean(string? passphrase)
    {
        string trimmed = passphrase?.Trim() ?? "";
        return trimmed.Length is > 0 and <= 128 && trimmed.All(c => c is >= ' ' and <= '~') ? trimmed : null;
    }

    /// <summary>The GameTelemetryPassphrase row of the game's attributes.xml.</summary>
    static string? FromProfile(string profile)
    {
        try
        {
            using var reader = XmlReader.Create(new FileStream(profile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            while (reader.Read())
                if (reader is { NodeType: XmlNodeType.Element, Name: "Attr" } && reader.GetAttribute("name") == "GameTelemetryPassphrase")
                    return Clean(reader.GetAttribute("value"));
        }
        catch (Exception ex) when (ex is IOException or XmlException or UnauthorizedAccessException)
        {
        }
        return null;
    }

    /// <summary>grpc.client.server.port from USER.cfg in the channel folder (LIVE, PTU), five folders above the profile.</summary>
    static int? Port(string? profile)
    {
        var folder = profile == null ? null : new FileInfo(profile).Directory;
        for (int i = 0; i < 5 && folder != null; i++)
            folder = folder.Parent;
        string? config = folder == null ? null : new[] { "USER.cfg", "user.cfg" }.Select(name => Path.Combine(folder.FullName, name)).FirstOrDefault(File.Exists);
        if (config == null)
            return null;
        try
        {
            foreach (string line in File.ReadLines(config))
                if (line.Split('=', 2) is [var name, var value] && name.Trim().Equals("grpc.client.server.port", StringComparison.OrdinalIgnoreCase) && int.TryParse(value.Trim(), out int port) && port is > 0 and < 65536)
                    return port;
        }
        catch (IOException)
        {
        }
        return null;
    }

    void Read(byte[] frame)
    {
        Dictionary<string, Lamp> now;
        HudState shown;
        try
        {
            now = Decode(frame);
            shown = HudState.Decode(frame);
        }
        catch (FormatException)
        {
            return;
        }

        lock (frameLock)
        {
            // The contract's details come only when they change: kept until it's no longer tracked.
            if (!shown.Tracking && shown.HasPlayer)
                contract = null;
            else if (shown.Contract != null)
                contract = shown.Contract;
            shown.Contract = contract;
            (lamps, hud) = (now, shown);
            lastFrame = Environment.TickCount64;
        }
        Set(TelemetryState.Connected);
    }

    // Field numbers, from CIG's sc.game.telemetry.v1 schema.
    const int FrameVehicle = 3, FrameWeapons = 4, FrameTurret = 8, FrameGame = 9;
    const int GameState = 1, InGame = 3;
    const int VehicleState = 2;
    const int StateLights = 5, StateDoors = 6, StateFlight = 8, StatePower = 9;
    const int DoorLock = 2, DoorLocked = 2;
    const int FlightState = 1, FlightSettings = 2;
    const int FlightGear = 2, Retracted = 1, Deploying = 2, Deployed = 3, Retracting = 4;
    const int SettingsCoupled = 1, SettingsNightVision = 19, AvailabilityActive = 2;
    const int PowerPlants = 1, PowerEngines = 2, PowerWeapons = 3, PowerShieldGenerators = 8;
    const int WeaponsSettings = 1, GimbalsLocked = 8;
    const int TurretNightVision = 1;

    /// <summary>The lamps one telemetry frame tells, by button id.</summary>
    public static Dictionary<string, Lamp> Decode(ReadOnlySpan<byte> frame)
    {
        var lit = new Dictionary<string, Lamp>();
        // In the menu or loading, nothing is known about the ship.
        if (!Proto.Message(frame, FrameGame, out var game) || Proto.Number(game, GameState) != InGame)
            return lit;

        bool inTurret = Proto.Message(frame, FrameTurret, out var turret);
        if (inTurret)
            lit["v_light_amplification_toggle"] = new(Proto.Flag(turret, TurretNightVision));
        if (Proto.Message(frame, FrameWeapons, out var weapons))
            lit["v_weapon_gimbals_state_toggle"] = new(Proto.Message(weapons, WeaponsSettings, out var weaponSettings) && Proto.Flag(weaponSettings, GimbalsLocked));

        if (!Proto.Message(frame, FrameVehicle, out var vehicle) || !Proto.Message(vehicle, VehicleState, out var state))
            return lit;
        lit["v_lights"] = new(Proto.Flag(state, StateLights));
        if (Proto.Message(state, StateDoors, out var doors))
            lit["v_toggle_all_doorlocks"] = new(Proto.Number(doors, DoorLock) == DoorLocked);
        if (Proto.Message(state, StatePower, out var power))
        {
            lit["v_power_toggle"] = new(Proto.Flag(power, PowerPlants));
            lit["v_power_toggle_thrusters"] = new(Proto.Flag(power, PowerEngines));
            lit["v_power_toggle_weapons"] = new(Proto.Flag(power, PowerWeapons));
            lit["v_power_toggle_shields"] = new(Proto.Flag(power, PowerShieldGenerators));
        }

        if (Proto.Message(state, StateFlight, out var flight))
        {
            if (Proto.Message(flight, FlightState, out var flightState) && Proto.Number(flightState, FlightGear) is { } gear and >= Retracted and <= Retracting)
                lit["v_toggle_landing_system"] = new(gear is Deploying or Deployed, gear is Deploying or Retracting);
            if (Proto.Message(flight, FlightSettings, out var flightSettings))
            {
                if (Proto.Message(flightSettings, SettingsCoupled, out var coupled))
                    lit["v_ifcs_vector_decoupling_toggle"] = new(!Proto.Flag(coupled, AvailabilityActive));
                if (!inTurret)
                    lit["v_light_amplification_toggle"] = new(Proto.Flag(flightSettings, SettingsNightVision));
            }
        }
        return lit;
    }

    public void Dispose()
    {
        stop.Cancel();
        http.Dispose();
    }
}

/// <summary>Picks single fields out of a protobuf message.</summary>
static class Proto
{
    /// <summary>The last embedded message (or string) with this field number.</summary>
    public static bool Message(ReadOnlySpan<byte> message, int number, out ReadOnlySpan<byte> found)
    {
        found = default;
        bool any = false;
        for (var w = new Wire(message); w.Next();)
            if (w.Field == number && w.Type == 2)
            {
                found = w.Bytes;
                any = true;
            }
        return any;
    }

    /// <summary>The last varint (bool, enum, integer) with this field number; null when left out, which in proto3 means 0.</summary>
    public static ulong? Number(ReadOnlySpan<byte> message, int number)
    {
        ulong? found = null;
        for (var w = new Wire(message); w.Next();)
            if (w.Field == number && w.Type == 0)
                found = w.Value;
        return found;
    }

    public static bool Flag(ReadOnlySpan<byte> message, int number) => Number(message, number) is > 0;
}
