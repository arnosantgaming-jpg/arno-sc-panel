namespace ArnoSc.Panel;

/// <summary>A warning panel lamp, as the game's annunciator shows it.</summary>
public enum Warning { Unknown, Nominal, Off, MinorFlashing, MinorOn, MajorFlashing, MajorOn }

/// <summary>The tracked contract; the game sends its details only when they change, so it's kept between frames.</summary>
public sealed record Contract(string Title, string? Objective, uint Done, uint Total, long? EndsAtMs);

/// <summary>What the HUD shows, from one telemetry frame. Numbers the game left out are null.
/// Field numbers are from CIG's published telemetry schema (sc.game.telemetry.v1).</summary>
public sealed class HudState
{
    public static readonly string[] WarningNames = ["PWR", "WPN", "THR", "SHLD", "COOL", "QDRV", "RADR", "PROX", "HIT", "MISL"];
    public static readonly string[] PowerNames = ["Power plant", "Engines", "Weapons", "Coolers", "Life support", "Gravity", "Sensors", "Shield gen.", "Shield emit."];

    // Game
    public int GameState { get; private set; }
    public bool MenuOpen { get; private set; }
    public bool InGame => GameState == 3;

    // Vehicle
    public bool InVehicle { get; private set; }
    public string? Ship { get; private set; }
    public string? Maker { get; private set; }
    /// <summary>1 NAV, 2 SCM, 3 stealth; 0 when the ship has none.</summary>
    public int MasterMode { get; private set; }
    public bool Spooled { get; private set; }
    public float? Speed { get; private set; }
    public float? Heading { get; private set; }
    public float? Altitude { get; private set; }
    public float? RadarAltitude { get; private set; }
    public float? VerticalSpeed { get; private set; }
    public float? G { get; private set; }
    public float? GPeak { get; private set; }
    public float? Fuel { get; private set; }
    public float? QuantumFuel { get; private set; }
    public float? Boost { get; private set; }
    public bool Boosting { get; private set; }
    public bool BoostCritical { get; private set; }
    public float? Hull { get; private set; }
    public float? Shields { get; private set; }
    public float[] ShieldFaces { get; private set; } = [];
    public bool Landed { get; private set; }
    /// <summary>1 retracted, 2 deploying, 3 deployed, 4 retracting; 0 when the ship has no gear.</summary>
    public int Gear { get; private set; }
    /// <summary>1 off, 2 idle, 3 aligning, 4 traveling, 5 cooling down; 0 without a quantum drive.</summary>
    public int Quantum { get; private set; }
    public float QuantumSpool { get; private set; }
    public float QuantumCalibration { get; private set; }
    public string? QuantumTarget { get; private set; }
    public float? QuantumEta { get; private set; }
    public double? QuantumDistance { get; private set; }
    public Warning[] Warnings { get; } = new Warning[10];
    public bool[]? Power { get; private set; }

    // Weapons
    public string? WeaponGroup { get; private set; }
    public uint? Decoys { get; private set; }
    public uint? Noise { get; private set; }

    // Player
    public bool HasPlayer { get; private set; }
    public float? Health { get; private set; }
    public float? HealthMax { get; private set; }
    public float? Oxygen { get; private set; }
    public float? BodyTemperature { get; private set; }
    public float? HeartRate { get; private set; }
    public float? Gravity { get; private set; }
    public float? Pressure { get; private set; }
    public float? OutsideTemperature { get; private set; }
    public bool Breathable { get; private set; }
    public string? Location { get; private set; }
    public string? Jurisdiction { get; private set; }
    public bool Armistice { get; private set; }
    public long Uec { get; private set; }
    public uint CrimeStat { get; private set; }
    public string? Player { get; private set; }
    /// <summary>The seat's operator mode: 2 flight, 3 combat, 4 turret, 5 missiles, 6 scanning, 7 mining,
    /// 8 quantum navigation, 9 refuelling, 11 salvage; 0 when not seated or none is chosen.</summary>
    public int OperatorMode { get; private set; }
    /// <summary>1 pilot, 2 turret gunner, 3 other crew; 0 when not seated.</summary>
    public int CrewRole { get; private set; }
    /// <summary>Whether a contract is tracked, and its details when this frame carries them.</summary>
    public bool Tracking { get; private set; }
    public Contract? Contract { get; set; }

    /// <summary>The phone page that suits the seat's mode, if one does.</summary>
    public string? ModePage => OperatorMode switch
    {
        2 or 8 => "flight",
        3 or 4 or 5 => "combat",
        6 => "systems",
        7 or 11 => "work",
        _ => CrewRole == 2 ? "combat" : null
    };

    public string? MasterName => MasterMode switch { 1 => "NAV", 2 => "SCM", 3 => "STEALTH", _ => null };

    public string? QuantumName => Quantum switch { 1 => "OFF", 2 => "READY", 3 => "ALIGNING", 4 => "TRAVELING", 5 => "COOLDOWN", _ => null };

    public static HudState Decode(ReadOnlySpan<byte> frame)
    {
        var hud = new HudState();
        for (var w = new Wire(frame); w.Next();)
            switch (w.Field)
            {
                case 3: hud.Vehicle(w.Bytes); break;
                case 4: hud.Weapons(w.Bytes); break;
                case 6: hud.Actor(w.Bytes); break;
                case 9:
                    for (var g = new Wire(w.Bytes); g.Next();)
                        if (g.Field == 1) hud.GameState = (int)g.Value;
                        else if (g.Field == 2) hud.MenuOpen = g.Value != 0;
                    break;
            }
        return hud;
    }

    void Vehicle(ReadOnlySpan<byte> frame)
    {
        for (var f = new Wire(frame); f.Next();)
        {
            if (f.Field != 2)
                continue;
            InVehicle = true;
            for (var s = new Wire(f.Bytes); s.Next();)
                switch (s.Field)
                {
                    case 1: Ship = s.Text; break;
                    case 2: if (string.IsNullOrEmpty(Ship)) Ship = s.Text; break;
                    case 3: Maker = s.Text; break;
                    case 7:
                        for (var a = new Wire(s.Bytes); a.Next();)
                            if (a.Field is >= 1 and <= 10 && a.Value <= 6)
                                Warnings[a.Field - 1] = (Warning)a.Value;
                        break;
                    case 8: Flight(s.Bytes); break;
                    case 9:
                        Power = new bool[9];
                        for (var p = new Wire(s.Bytes); p.Next();)
                            if (p.Field is >= 1 and <= 9)
                                Power[p.Field - 1] = p.Value != 0;
                        break;
                    case 10:
                        Shields = 0;
                        var faces = new List<float>();
                        for (var sh = new Wire(s.Bytes); sh.Next();)
                            if (sh.Field == 1) Shields = sh.Float;
                            else if (sh.Field == 2) faces.AddRange(sh.Floats());
                        ShieldFaces = faces.ToArray();
                        break;
                    case 11: Hull = s.Float; break;
                    case 12:
                        MasterMode = 0;
                        for (var m = new Wire(s.Bytes); m.Next();)
                            if (m.Field == 1) MasterMode = (int)m.Value;
                            else if (m.Field == 2) Spooled = m.Value != 0;
                        break;
                    case 13: QuantumTravel(s.Bytes); break;
                }
        }
    }

    void Flight(ReadOnlySpan<byte> flight)
    {
        for (var f = new Wire(flight); f.Next();)
            if (f.Field == 1)
            {
                for (var s = new Wire(f.Bytes); s.Next();)
                    if (s.Field == 1) Landed = s.Value != 0;
                    else if (s.Field == 2) Gear = (int)s.Value;
            }
            else if (f.Field == 3)
            {
                (Speed, Fuel, Heading, RadarAltitude, VerticalSpeed) = (0, 0, 0, 0, 0);
                for (var i = new Wire(f.Bytes); i.Next();)
                    switch (i.Field)
                    {
                        case 1: Speed = i.Float; break;
                        case 2: Fuel = i.Float; break;
                        case 3: QuantumFuel = i.Float; break;
                        case 4:
                            (G, GPeak) = (0, 0);
                            for (var g = new Wire(i.Bytes); g.Next();)
                                if (g.Field == 1) G = g.Float;
                                else if (g.Field == 2) GPeak = g.Float;
                            break;
                        case 5:
                            Boost = 0;
                            for (var b = new Wire(i.Bytes); b.Next();)
                                if (b.Field == 1) Boosting = b.Value != 0;
                                else if (b.Field == 3) Boost = b.Float;
                                else if (b.Field == 4) BoostCritical = b.Value != 0;
                            break;
                        case 6: Altitude = i.Float; break;
                        case 7: RadarAltitude = i.Float; break;
                        case 8: VerticalSpeed = i.Float; break;
                        case 10: Heading = i.Float; break;
                    }
            }
    }

    void QuantumTravel(ReadOnlySpan<byte> quantum)
    {
        Quantum = 0;
        for (var q = new Wire(quantum); q.Next();)
            switch (q.Field)
            {
                case 1: Quantum = (int)q.Value; break;
                case 2: QuantumSpool = q.Float; break;
                case 3: QuantumCalibration = q.Float; break;
                case 4: QuantumTarget = Name(q.Bytes); break;
                case 5: QuantumEta = q.Float; break;
                case 6: QuantumDistance = q.Double; break;
            }
    }

    void Weapons(ReadOnlySpan<byte> weapons)
    {
        for (var w = new Wire(weapons); w.Next();)
            if (w.Field == 3)
                WeaponGroup = w.Text;
            else if (w.Field == 5)
            {
                ulong type = 0, amount = 0;
                for (var c = new Wire(w.Bytes); c.Next();)
                    if (c.Field == 1) type = c.Value;
                    else if (c.Field == 2) amount = c.Value;
                if (type == 1) Decoys = (Decoys ?? 0) + (uint)amount;
                else if (type == 2) Noise = (Noise ?? 0) + (uint)amount;
            }
    }

    void Actor(ReadOnlySpan<byte> actor)
    {
        HasPlayer = true;
        for (var a = new Wire(actor); a.Next();)
            switch (a.Field)
            {
                case 1:
                    for (var v = new Wire(a.Bytes); v.Next();)
                        switch (v.Field)
                        {
                            case 1: (Health, HealthMax) = Gauge(v.Bytes); break;
                            case 2: Oxygen = Gauge(v.Bytes).Current; break;
                            case 5: BodyTemperature = Gauge(v.Bytes).Current; break;
                            case 7: HeartRate = v.Float; break;
                            case 8: Gravity = v.Float; break;
                            case 9: Pressure = v.Float; break;
                        }
                    break;
                case 2: ActorState(a.Bytes); break;
                case 3:
                    for (var e = new Wire(a.Bytes); e.Next();)
                        if (e.Field == 1) OutsideTemperature = e.Float;
                        else if (e.Field == 3) Breathable = e.Value != 0;
                    break;
            }
    }

    void ActorState(ReadOnlySpan<byte> state)
    {
        for (var s = new Wire(state); s.Next();)
            switch (s.Field)
            {
                case 2: CrewRole = (int)s.Value; break;
                case 4: Uec = (long)s.Value; break;
                case 5: OperatorMode = (int)s.Value; break;
                case 6:
                    var places = new List<string>();
                    for (var l = new Wire(s.Bytes); l.Next();)
                        if (l.Field == 1 && Name(l.Bytes) is { } place) places.Add(place);
                        else if (l.Field == 2) Jurisdiction = Name(l.Bytes);
                        else if (l.Field == 3) Armistice = l.Value != 0;
                    // The system and the star say little: the last two places are where you are.
                    Location = places.Count == 0 ? null : string.Join(" · ", places.TakeLast(2));
                    break;
                case 7:
                    Tracking = true;
                    for (var c = new Wire(s.Bytes); c.Next();)
                        if (c.Field == 2)
                            Contract = Details(c.Bytes);
                    break;
                case 8: CrimeStat = (uint)s.Value; break;
                case 9: Player = s.Text; break;
            }
    }

    static Contract Details(ReadOnlySpan<byte> details)
    {
        string title = "";
        string? objective = null;
        uint done = 0, total = 0;
        long? ends = null;
        for (var d = new Wire(details); d.Next();)
            switch (d.Field)
            {
                case 2: title = d.Text; break;
                case 4:
                    for (var o = new Wire(d.Bytes); o.Next();)
                        if (o.Field == 1) objective = o.Text;
                    break;
                case 5: done = (uint)d.Value; break;
                case 6: total = (uint)d.Value; break;
                case 7: ends = (long)d.Value; break;
            }
        return new Contract(title, objective, done, total, ends);
    }

    /// <summary>A LocationName's display name, else its id.</summary>
    static string? Name(ReadOnlySpan<byte> location)
    {
        string? id = null, shown = null;
        for (var n = new Wire(location); n.Next();)
            if (n.Field == 1) id = n.Text;
            else if (n.Field == 2) shown = n.Text;
        return string.IsNullOrWhiteSpace(shown) ? id : shown;
    }

    static (float Current, float Max) Gauge(ReadOnlySpan<byte> gauge)
    {
        float current = 0, max = 0;
        for (var g = new Wire(gauge); g.Next();)
            if (g.Field == 1) current = g.Float;
            else if (g.Field == 2) max = g.Float;
        return (current, max);
    }
}

/// <summary>Steps through the fields of one protobuf message.</summary>
ref struct Wire(ReadOnlySpan<byte> message)
{
    readonly ReadOnlySpan<byte> message = message;
    int at;

    public int Field { get; private set; }
    public int Type { get; private set; }
    /// <summary>A varint's value, or the raw bits of a fixed 32- or 64-bit field.</summary>
    public ulong Value { get; private set; }
    /// <summary>A length-delimited field: a string, an embedded message or packed numbers.</summary>
    public ReadOnlySpan<byte> Bytes { get; private set; }

    public readonly float Float => Type == 5 ? BitConverter.Int32BitsToSingle((int)Value) : 0;
    public readonly double Double => Type == 1 ? BitConverter.Int64BitsToDouble((long)Value) : 0;
    public readonly string Text => Type == 2 ? System.Text.Encoding.UTF8.GetString(Bytes) : "";

    /// <summary>Floats, packed (the proto3 default) or a single one.</summary>
    public readonly float[] Floats()
    {
        if (Type == 5)
            return [Float];
        if (Type != 2 || Bytes.Length % 4 != 0)
            return [];
        var floats = new float[Bytes.Length / 4];
        for (int i = 0; i < floats.Length; i++)
            floats[i] = BitConverter.ToSingle(Bytes.Slice(i * 4, 4));
        return floats;
    }

    public bool Next()
    {
        if (at >= message.Length)
            return false;
        ulong tag = Varint();
        (Field, Type) = ((int)(tag >> 3), (int)(tag & 7));
        Bytes = default;
        switch (Type)
        {
            case 0:
                Value = Varint();
                break;
            case 1:
                Value = BitConverter.ToUInt64(Take(8));
                break;
            case 5:
                Value = BitConverter.ToUInt32(Take(4));
                break;
            case 2:
                Bytes = Take(checked((int)Varint()));
                Value = 0;
                break;
            default:
                throw new FormatException();
        }
        return true;
    }

    ReadOnlySpan<byte> Take(int length)
    {
        if (length < 0 || at + length > message.Length)
            throw new FormatException();
        var taken = message.Slice(at, length);
        at += length;
        return taken;
    }

    ulong Varint()
    {
        ulong value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (at >= message.Length)
                throw new FormatException();
            byte b = message[at++];
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80)
                return value;
        }
        throw new FormatException();
    }
}
