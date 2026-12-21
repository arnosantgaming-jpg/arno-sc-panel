using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace ArnoSc.Panel;

public enum HologramView
{
    /// <summary>The HUD's middle: from above, swaying a little, glowing, in a dashed ring with the hull
    /// and shield arcs at its sides.</summary>
    Top,
    /// <summary>Still, from above, with an arc per shield face around it.</summary>
    Shields,
    /// <summary>Still, from the side, small.</summary>
    Side
}

/// <summary>The ship you're in, drawn as a hologram. The game sends no ship models; the ship's own
/// comes from the RSI website's Holoviewer (see <see cref="ShipModels"/>), and until then, or
/// without one, it's one fighter shape. Its colour shows the hull's health.</summary>
public sealed class Hologram : Control
{
    static readonly Color Track = Color.Parse("#11303D"), Cyan = Color.Parse("#35E3F0"), Amber = Color.Parse("#F2B94B"), Red = Color.Parse("#F05B65"), Grey = Color.Parse("#4A6070");

    readonly HologramView view;
    readonly DispatcherTimer? timer;
    readonly long start = Environment.TickCount64;
    float? hull, shields;
    float[] faces = [];
    /// <summary>Whether the shield generator has power; null when the game doesn't say.</summary>
    bool? shieldsPowered;
    bool inVehicle;
    bool flicker;
    ShipModel? model;
    string? status;
    string drawn = "";

    // How the ship moves, for the middle view. The game sends its heading, speed and vertical
    // speed, not its attitude, so the climb is worked out from the vertical speed, and the bank
    // from how fast the heading turns at that speed, as in a balanced turn.
    double? headingSeen;
    long headingAt;
    double turnRate;
    double targetHeading, targetClimb, targetBank;
    double heading, climb, bank;
    bool moving;
    long lastFrame;

    public Hologram(HologramView view)
    {
        this.view = view;
        if (view == HologramView.Top)
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            timer.Tick += (_, _) => InvalidateVisual();
            AttachedToVisualTree += (_, _) => timer.Start();
            DetachedFromVisualTree += (_, _) => timer.Stop();
        }
    }

    public void Show(HudState? hud, ShipModel? model = null, string? status = null)
    {
        this.model = model;
        this.status = status;
        inVehicle = hud?.InVehicle == true;
        hull = inVehicle ? hud!.Hull : null;
        shields = inVehicle ? hud!.Shields : null;
        if (timer != null)
            Follow(hud);
        // Bad numbers from the game (NaN, infinities) count as empty, so they can't break the drawing.
        faces = inVehicle ? hud!.ShieldFaces.Select(f => float.IsFinite(f) ? Math.Clamp(f, 0, 1) : 0).ToArray() : [];
        if (shields is { } s && !float.IsFinite(s))
            shields = 0;
        shieldsPowered = inVehicle && hud!.Power is { } power && power.Length > ShieldGenerator ? power[ShieldGenerator] : null;
        // The still views draw again only when something they show changes.
        if (timer == null)
        {
            string now = $"{inVehicle}|{hull:0.00}|{shields:0.00}|{shieldsPowered}|{string.Join(",", faces.Select(f => f.ToString("0.00", CultureInfo.InvariantCulture)))}|{model?.Name}";
            if (now != drawn)
            {
                drawn = now;
                InvalidateVisual();
            }
        }
    }

    // ---------------------------------------------------------------- the model, in metres-ish: x right, y up, z forward

    static readonly (double X, double Y, double Z)[] Points;
    static readonly (int A, int B)[] Edges;

    static Hologram()
    {
        var points = new List<(double, double, double)>();
        var edges = new List<(int, int)>();
        int Add(double x, double y, double z)
        {
            points.Add((x, y, z));
            return points.Count - 1;
        }
        void Loop(params int[] ids)
        {
            for (int i = 0; i < ids.Length; i++)
                edges.Add((ids[i], ids[(i + 1) % ids.Length]));
        }

        // The body: a nose and four cross-sections (top, right, bottom, left), the canopy raised.
        int nose = Add(0, 0, 3.6);
        (double Z, double W, double Top, double Bottom)[] sections = [(2.4, 0.32, 0.3, 0.22), (1.0, 0.62, 0.72, 0.4), (-0.8, 0.72, 0.5, 0.42), (-2.3, 0.52, 0.36, 0.32)];
        var rings = sections.Select(s => new[] { Add(0, s.Top, s.Z), Add(s.W, 0, s.Z), Add(0, -s.Bottom, s.Z), Add(-s.W, 0, s.Z) }).ToArray();
        foreach (int p in rings[0])
            edges.Add((nose, p));
        for (int r = 0; r < rings.Length; r++)
        {
            Loop(rings[r]);
            if (r > 0)
                for (int i = 0; i < 4; i++)
                    edges.Add((rings[r - 1][i], rings[r][i]));
        }

        foreach (int side in new[] { 1, -1 })
        {
            // Swept wings, with a gun along each tip.
            int rootFront = Add(side * 0.62, 0, 0.7), tipFront = Add(side * 2.7, -0.08, -0.9), tipBack = Add(side * 2.7, -0.08, -1.7), rootBack = Add(side * 0.7, 0, -1.9);
            Loop(rootFront, tipFront, tipBack, rootBack);
            edges.Add((tipFront, Add(side * 2.7, -0.08, 0.5)));
            // Twin fins, leaning out.
            Loop(Add(side * 0.34, 0.36, -1.1), Add(side * 0.62, 1.25, -2.25), Add(side * 0.62, 1.25, -2.7), Add(side * 0.34, 0.3, -2.3));
            // An engine ring at the back.
            var ring = Enumerable.Range(0, 10).Select(i => Add(side * 0.28 + 0.2 * Math.Cos(i * Math.PI / 5), 0.2 * Math.Sin(i * Math.PI / 5), -2.35)).ToArray();
            Loop(ring);
        }

        Points = points.ToArray();
        Edges = edges.ToArray();
    }

    /// <summary>Takes the ship's heading, climb and bank from the latest telemetry.</summary>
    void Follow(HudState? hud)
    {
        long now = Environment.TickCount64;
        if (!inVehicle || hud!.Heading is not { } degrees)
        {
            (moving, headingSeen, turnRate) = (false, null, 0);
            return;
        }
        double speed = hud.Speed ?? 0, vertical = hud.VerticalSpeed ?? 0;
        double ground = Math.Sqrt(Math.Max(0, speed * speed - vertical * vertical));
        double at = degrees * Math.PI / 180;
        if (headingSeen is { } before && now > headingAt)
        {
            double change = Math.IEEERemainder(at - before, Math.PI * 2);
            double seconds = (now - headingAt) / 1000.0;
            // Smoothed, as the heading comes in steps.
            turnRate += (change / seconds - turnRate) * Math.Min(1, seconds * 8);
        }
        (headingSeen, headingAt) = (at, now);
        moving = true;
        targetHeading = at;
        bool flying = !hud.Landed && speed > 2;
        targetClimb = flying ? Math.Clamp(Math.Atan2(vertical, Math.Max(ground, 1)), -1.2, 1.2) : 0;
        targetBank = flying ? Math.Clamp(Math.Atan(ground * turnRate / 9.81), -1.1, 1.1) : 0;
    }

    /// <summary>Eases the drawn heading, climb and bank towards the telemetry's, so they move smoothly
    /// between its updates.</summary>
    void Ease()
    {
        long now = Environment.TickCount64;
        double seconds = lastFrame == 0 ? 0 : Math.Min(0.2, (now - lastFrame) / 1000.0);
        lastFrame = now;
        double k = 1 - Math.Exp(-seconds * 9);
        if (!moving)
            (targetClimb, targetBank) = (0, 0);
        heading += Math.IEEERemainder(targetHeading - heading, Math.PI * 2) * k;
        climb += (targetClimb - climb) * k;
        bank += (targetBank - bank) * k;
    }

    // ---------------------------------------------------------------- drawing

    // For working on its speed: SC_PANEL_HUD_TIMING=file adds how long each view takes to draw to the file.
    static readonly string? Timing = Environment.GetEnvironmentVariable("SC_PANEL_HUD_TIMING") is { Length: > 0 } file ? file : null;
    readonly System.Diagnostics.Stopwatch spent = new();
    int frames;

    public override void Render(DrawingContext context)
    {
        if (Timing == null)
        {
            Draw(context);
            return;
        }
        spent.Start();
        Draw(context);
        spent.Stop();
        if (++frames % 25 == 0)
        {
            File.AppendAllText(Timing, $"{view}: {spent.Elapsed.TotalMilliseconds / 25:0.0} ms a frame at {DateTime.Now:HH:mm:ss.f}, {(model?.Edges.Length ?? 0) / 2} edges\n");
            spent.Reset();
        }
    }

    void Draw(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 10 || h < 10)
            return;
        double t = (Environment.TickCount64 - start) / 1000.0;
        var centre = new Point(w / 2, h / 2);
        double radius = Math.Min(w, h) / 2;
        if (view == HologramView.Top && Random.Shared.NextDouble() < 0.02)
            flicker = !flicker;
        double glow = flicker ? 0.8 : 1;
        Color body = !inVehicle ? Grey : hull < 0.35f ? Red : hull < 0.7f ? Amber : Cyan;

        // How it's seen: turned (yaw) about its up axis, then tipped (pitch) towards you; pitch π/2 is straight down.
        double yaw, pitch, size, perspective;
        switch (view)
        {
            case HologramView.Top:
                Ease();
                // North up: the ship turns with its heading; without one it sways gently.
                (yaw, pitch, size, perspective) = (moving ? heading : 0.22 * Math.Sin(t * 0.35), 1.15, radius * 0.74, 6);
                break;
            case HologramView.Shields:
                // Inside the shield ring, clear of it.
                (yaw, pitch, size, perspective) = (0, Math.PI / 2, ShieldRing(radius).Inner - 12, 0);
                break;
            default:
                (yaw, pitch, size, perspective) = (Math.PI / 2, 0.12, Math.Min(w / 2.1, h * 2), 0);
                break;
        }
        double cy = Math.Cos(yaw), sy = Math.Sin(yaw), cp = Math.Cos(pitch), sp = Math.Sin(pitch);
        // Ship units: half its length is 1, x right, y up, z towards the nose.
        double cb = Math.Cos(bank), sb = Math.Sin(bank), cc = Math.Cos(climb), sc = Math.Sin(climb);
        bool tilted = view == HologramView.Top && (Math.Abs(bank) > 0.001 || Math.Abs(climb) > 0.001);
        Point Project(double x, double y, double z)
        {
            if (tilted)
            {
                // Banked (right wing down when turning right), then the nose raised as it climbs.
                (x, y) = (x * cb + y * sb, y * cb - x * sb);
                (y, z) = (y * cc + z * sc, z * cc - y * sc);
            }
            double xr = x * cy + z * sy, zr = -x * sy + z * cy;
            double depth = zr * cp - y * sp;
            double f = perspective > 0 ? perspective / (perspective + depth) : 1;
            return new Point(centre.X + xr * size * f, centre.Y - (y * cp + zr * sp) * size * f);
        }

        if (view == HologramView.Top)
            DrawTopFrame(context, centre, radius, t, glow);
        else if (view == HologramView.Shields)
            DrawShieldArcs(context, centre, radius);

        if (view == HologramView.Shields && !inVehicle)
            Text(context, "NO VEHICLE", centre, 13, Grey);
        else if (model is { } ship)
            DrawModel(context, ship, Project, body, glow, view == HologramView.Top);
        else
        {
            var projected = Points.Select(p => Project(p.X / 3.6, p.Y / 3.6, p.Z / 3.6)).ToArray();
            if (view == HologramView.Top)
                foreach (var (a, b) in Edges)
                    context.DrawLine(Pen(body, 0.14 * glow, 7), projected[a], projected[b]);
            var thin = Pen(body, 0.95 * glow, view == HologramView.Top ? 1.5 : 1);
            foreach (var (a, b) in Edges)
                context.DrawLine(thin, projected[a], projected[b]);
        }

        if (view == HologramView.Top)
        {
            // A bright band running down through it, as projections do.
            double band = centre.Y - radius * 0.8 + (t * 0.3 % 1) * radius * 1.6;
            double half = Math.Sqrt(Math.Max(0, radius * radius * 0.64 - (band - centre.Y) * (band - centre.Y)));
            context.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(30 * glow), Cyan.R, Cyan.G, Cyan.B)), null, new Rect(centre.X - half, band, half * 2, 3));
            if (!inVehicle)
                Text(context, "NO VEHICLE", new Point(centre.X, centre.Y + radius * 0.9), 15, Color.FromArgb(200, Grey.R, Grey.G, Grey.B));
            else if (status != null && model == null)
                Text(context, status, new Point(centre.X, centre.Y + radius * 0.9), 12, Color.FromArgb(170, Cyan.R, Cyan.G, Cyan.B));
        }
    }

    /// <summary>The ring around the middle view: a dashed circle, turning ticks, and the hull (left)
    /// and shield (right) arcs, lit from the bottom up as far as they're full.</summary>
    void DrawTopFrame(DrawingContext context, Point centre, double radius, double t, double glow)
    {
        double ring = radius * 0.86;
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(90 * glow), Cyan.R, Cyan.G, Cyan.B)), 1, new DashStyle([3, 5], 0)), centre, ring, ring);
        context.DrawEllipse(null, Pen(Cyan, 0.08 * glow, 1), centre, ring * 0.62, ring * 0.62);
        for (int i = 0; i < 72; i++)
        {
            double a = i * Math.PI / 36 + t * 0.05;
            double inner = i % 6 == 0 ? ring - 10 : ring - 4;
            context.DrawLine(Pen(Cyan, (i % 6 == 0 ? 0.5 : 0.22) * glow, 1), new Point(centre.X + inner * Math.Cos(a), centre.Y + inner * Math.Sin(a)), new Point(centre.X + ring * Math.Cos(a), centre.Y + ring * Math.Sin(a)));
        }
        if (moving)
            foreach (var (mark, angle) in new[] { ("N", -Math.PI / 2), ("E", 0.0), ("S", Math.PI / 2), ("W", Math.PI) })
                Text(context, mark, new Point(centre.X + (ring - 22) * Math.Cos(angle), centre.Y + (ring - 22) * Math.Sin(angle)), 13, Color.FromArgb((byte)(150 * glow), Cyan.R, Cyan.G, Cyan.B));
        double outer = radius * 0.99, span = 0.95;
        foreach (var (side, level) in new[] { (Math.PI, hull), (0.0, shields) })
        {
            // From the bottom of the arc up.
            double bottom = side == 0 ? span / 2 : Math.PI - span / 2;
            double direction = side == 0 ? -1 : 1;
            Arc(context, centre, outer, bottom, bottom + direction * span, Pen(Cyan, 0.16, 6));
            if (level is { } l && l > 0)
            {
                Color color = l < 0.25f ? Red : l < 0.5f ? Amber : Cyan;
                double to = bottom + direction * span * Math.Clamp(l, 0, 1);
                Arc(context, centre, outer, bottom, to, Pen(color, 0.25 * glow, 14));
                Arc(context, centre, outer, bottom, to, Pen(color, 0.95 * glow, 6));
            }
        }
    }

    /// <summary>The Power index of the shield generator in <see cref="HudState.PowerNames"/>.</summary>
    const int ShieldGenerator = 7;

    /// <summary>The shield ring's radius (to the middle of its stroke), stroke and inside edge, for a view of this radius.</summary>
    static (double Ring, double Thick, double Inner) ShieldRing(double radius)
    {
        double thick = Math.Max(10, radius * 0.19), ring = radius - thick / 2 - 2;
        return (ring, thick, ring - thick / 2);
    }

    /// <summary>The shield ring, in two tones, cyan and red under 25%, as on the SC Telemetry Dashboard: a thick ring split into an arc per
    /// face (four: front at the top, back at the bottom, left, right; two: front and back halves;
    /// otherwise spread evenly), each filled from its middle outwards by that face's strength over a
    /// dark track. With no faces it's one ring filled round from the top by the total. Grey and
    /// dashed when the shields have no power; just the track with no vehicle.</summary>
    void DrawShieldArcs(DrawingContext context, Point centre, double radius)
    {
        var (ring, thick, _) = ShieldRing(radius);
        var track = Flat(Track, 1, thick);
        if (!inVehicle)
        {
            context.DrawEllipse(null, track, centre, ring, ring);
            return;
        }
        if (shieldsPowered == false)
        {
            context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(150, Grey.R, Grey.G, Grey.B)), thick, new DashStyle([0.35, 0.25], 0)), centre, ring, ring);
            return;
        }
        static Color Level(float v) => v < 0.25f ? Red : Cyan;
        int n = faces.Length;
        if (n == 0)
        {
            context.DrawEllipse(null, track, centre, ring, ring);
            if (shields is { } total && total > 0.005f)
            {
                float v = Math.Clamp(total, 0, 1);
                Arc(context, centre, ring, -Math.PI / 2, -Math.PI / 2 + Math.PI * 2 * Math.Min(v, 0.9999f), Flat(Level(v), 0.9, thick));
            }
            else
                Text(context, "NO SHIELDS", new Point(centre.X, centre.Y + ring - thick - 6), 11, Grey);
            return;
        }
        // Faces come front, back, left, right; on screen 0 is right, so the top is -π/2.
        double[] four = [-Math.PI / 2, Math.PI / 2, Math.PI, 0];
        double gap = 10 * Math.PI / 180, span = Math.PI * 2 / n - gap;
        for (int i = 0; i < n; i++)
        {
            double mid = n == 4 ? four[i] : -Math.PI / 2 + i * Math.PI * 2 / n;
            Arc(context, centre, ring, mid - span / 2, mid + span / 2, track);
            float v = Math.Clamp(faces[i], 0, 1);
            if (v > 0.005f)
            {
                Arc(context, centre, ring, mid - span * v / 2, mid + span * v / 2, Flat(Level(v), 0.18, thick + 6));
                Arc(context, centre, ring, mid - span * v / 2, mid + span * v / 2, Flat(Level(v), 0.92, thick));
            }
        }
    }

    static void Arc(DrawingContext context, Point centre, double radius, double from, double to, Pen pen)
    {
        if (Math.Abs(to - from) < 0.001)
            return;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(centre.X + radius * Math.Cos(from), centre.Y + radius * Math.Sin(from)), false);
            g.ArcTo(new Point(centre.X + radius * Math.Cos(to), centre.Y + radius * Math.Sin(to)), new Size(radius, radius), 0, Math.Abs(to - from) > Math.PI,
                to > from ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geometry);
    }

    /// <summary>How many of the longest edges get the wide glow; all of them would be slow.</summary>
    const int GlowEdges = 400;
    /// <summary>The most edges drawn, the longest; more cost more than they show, drawn by the CPU.</summary>
    const int TopEdges = 9000, StillEdges = 5000;

    /// <summary>The model's nose is towards -z; turned half round about its up axis it's towards +z, as here.</summary>
    static void DrawModel(DrawingContext context, ShipModel ship, Func<double, double, double, Point> project, Color body, double glow, bool bright)
    {
        var p = ship.Points;
        var at = new Point[p.Length / 3];
        for (int i = 0; i < at.Length; i++)
            at[i] = project(-p[i * 3], p[i * 3 + 1], -p[i * 3 + 2]);
        StreamGeometry Lines(int count)
        {
            var geometry = new StreamGeometry();
            using var g = geometry.Open();
            for (int i = 0; i < count; i++)
            {
                g.BeginFigure(at[ship.Edges[i * 2]], false);
                g.LineTo(at[ship.Edges[i * 2 + 1]]);
                g.EndFigure(false);
            }
            return geometry;
        }
        int edges = Math.Min(ship.Edges.Length / 2, bright ? TopEdges : StillEdges);
        if (bright)
            context.DrawGeometry(null, Flat(body, 0.13 * glow, 5), Lines(Math.Min(edges, GlowEdges)));
        context.DrawGeometry(null, Flat(body, (bright ? 0.6 : 0.55) * glow, 1), Lines(edges));
    }

    /// <summary>A pen with square-cut ends: far quicker to draw thousands of lines with than round ones.</summary>
    static Pen Flat(Color color, double alpha, double thickness) => new(new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), color.R, color.G, color.B)), thickness, lineCap: PenLineCap.Flat);

    static Pen Pen(Color color, double alpha, double thickness) => new(new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), color.R, color.G, color.B)), thickness, lineCap: PenLineCap.Round);

    static void Text(DrawingContext context, string text, Point centre, double size, Color color)
    {
        var shaped = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), size, new SolidColorBrush(color));
        context.DrawText(shaped, new Point(centre.X - shaped.Width / 2, centre.Y - shaped.Height / 2));
    }
}
