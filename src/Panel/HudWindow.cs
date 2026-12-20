using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace ArnoSc.Panel;

/// <summary>A window of the game's own readouts, from its telemetry, for a second monitor: flight,
/// ship, quantum travel, the warning panel, power, the pilot and the tracked contract. Drawn at
/// 1600 × 900 and scaled to the window. It never takes focus from the game when it opens.
/// Double-click or F11 switches full screen; Escape leaves it.</summary>
public sealed class HudWindow : Window
{
    static readonly IBrush Back = Brush.Parse("#03070C"), PanelBack = Brush.Parse("#0A1520"), Edge = Brush.Parse("#1D3D4C"), Track = Brush.Parse("#132634"),
        Cyan = Navy.Accent, Text = Navy.Text, Dim = Brush.Parse("#6F8496"), Faint = Brush.Parse("#33475A"),
        Good = Navy.Success, Amber = Navy.Warning, Red = Navy.Danger;

    readonly Telemetry telemetry;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly List<Action<HudState?>> updates = new();
    readonly Border cover;
    readonly TextBlock coverText = new() { FontSize = 30, FontWeight = FontWeight.SemiBold, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    bool flash;
    int ticks;

    /// <summary>Called when the window closes, or goes in or out of full screen.</summary>
    public event Action? Moved;

    public HudWindow(Telemetry telemetry)
    {
        this.telemetry = telemetry;
        Title = "SC Panel HUD";
        Icon = Navy.AppIcon;
        Background = Back;
        Width = 1280;
        Height = 720;
        MinWidth = 480;
        MinHeight = 270;
        ShowActivated = false;

        var page = new Grid { Width = 1600, Height = 900, RowDefinitions = new RowDefinitions("84,500,*"), RowSpacing = 14, Margin = new Thickness(0) };
        var header = Header();
        page.Children.Add(header);
        var middle = Columns("*,*,*", FlightPanel(), ShipPanel(), SystemsPanel());
        Grid.SetRow(middle, 1);
        page.Children.Add(middle);
        var bottom = Columns("*,*,*", PilotPanel(), ContractPanel(), CombatPanel());
        Grid.SetRow(bottom, 2);
        page.Children.Add(bottom);

        cover = new Border { Background = Brush.Parse("#E603070C"), Child = coverText };
        Content = new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(18), Child = new Avalonia.Controls.Panel { Children = { page, cover } } };

        DoubleTapped += (_, _) => FullScreen(WindowState != WindowState.FullScreen);
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.F11)
                FullScreen(WindowState != WindowState.FullScreen);
            else if (e.Key == Avalonia.Input.Key.Escape && WindowState == WindowState.FullScreen)
                FullScreen(false);
        };
        timer.Tick += (_, _) => Refresh();
        Opened += (_, _) => timer.Start();
        // For working on its looks: SC_PANEL_HUD_SNAPSHOT=file.png saves a picture of it 3 seconds after it opens.
        if (Environment.GetEnvironmentVariable("SC_PANEL_HUD_SNAPSHOT") is { Length: > 0 } shot)
            Opened += async (_, _) =>
            {
                await Task.Delay(3000);
                using var picture = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                picture.Render(this);
#pragma warning disable CS0618 // The encoder-options overload needs a codec package for plain PNG.
                picture.Save(shot);
#pragma warning restore CS0618
            };
        Closed += (_, _) =>
        {
            timer.Stop();
            Moved?.Invoke();
        };
        Refresh();
    }

    public void FullScreen(bool on)
    {
        WindowState = on ? WindowState.FullScreen : WindowState.Normal;
        Moved?.Invoke();
    }

    /// <summary>Opens the window on <paramref name="screen"/>, full screen or as a window in its middle.</summary>
    public void ShowOn(Screen? screen, bool fullScreen)
    {
        if (screen != null)
        {
            var area = screen.WorkingArea;
            double scale = screen.Scaling;
            Position = new PixelPoint(area.X + (int)Math.Max(0, (area.Width - Width * scale) / 2), area.Y + (int)Math.Max(0, (area.Height - Height * scale) / 2));
        }
        Show();
        if (fullScreen)
            WindowState = WindowState.FullScreen;
    }

    void Refresh()
    {
        if (++ticks % 5 == 0)
            flash = !flash;
        var hud = telemetry.Hud;
        coverText.Text = hud == null ? Waiting() : hud.GameState == 2 ? "LOADING" : !hud.InGame ? "MAIN MENU" : "";
        cover.IsVisible = coverText.Text.Length > 0;
        foreach (var update in updates)
            update(hud);
    }

    string Waiting() => telemetry.State switch
    {
        TelemetryState.Off => "GAME TELEMETRY IS OFF\nturn it on in SC Panel",
        TelemetryState.Refused => "THE GAME REFUSED THE PASSPHRASE\nsee SC Panel's Phone page",
        TelemetryState.NoPassphrase or TelemetryState.NoProfile => "NO TELEMETRY PASSPHRASE\nmake one in the game: Options, Comms, FOIP, VR & Head Tracking",
        _ => "WAITING FOR THE GAME"
    };

    // ---------------------------------------------------------------- layout

    static Grid Columns(string columns, params Control[] children)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 14 };
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    static Border Panel(string title, Control content) => new()
    {
        Background = PanelBack, BorderBrush = Edge, BorderThickness = new Thickness(1), Padding = new Thickness(20, 14, 20, 16),
        Child = new DockPanel
        {
            Children =
            {
                Dock(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Cyan, LetterSpacing = 3, Margin = new Thickness(0, 0, 0, 12) }, Avalonia.Controls.Dock.Top),
                content
            }
        }
    };

    static T Dock<T>(T control, Avalonia.Controls.Dock side) where T : Control
    {
        DockPanel.SetDock(control, side);
        return control;
    }

    static TextBlock Small(string text) => new() { Text = text, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Dim, LetterSpacing = 1.5 };

    /// <summary>A named number, updated each tick.</summary>
    Control Readout(string label, Func<HudState, string?> value, double size = 34, Func<HudState, IBrush>? color = null)
    {
        var shown = new TextBlock { FontSize = size, FontWeight = FontWeight.SemiBold, Foreground = Text };
        updates.Add(hud =>
        {
            string? text = hud == null ? null : value(hud);
            shown.Text = text ?? "—";
            shown.Foreground = text == null || hud == null ? Faint : color?.Invoke(hud) ?? Text;
        });
        return new StackPanel { Spacing = 0, Margin = new Thickness(0, 0, 8, 14), Children = { Small(label), shown } };
    }

    /// <summary>A bar from 0 to 1 with its label and value, coloured by how full it is.</summary>
    Control Bar(string label, Func<HudState, float?> value, Func<float, string>? text = null, bool lowIsBad = true, Func<HudState, IBrush?>? color = null)
    {
        var fill = new ColumnDefinition(0, GridUnitType.Star);
        var rest = new ColumnDefinition(1, GridUnitType.Star);
        var filled = new Border { Background = Cyan };
        var track = new Grid { Height = 12, Background = Track, ColumnDefinitions = { fill, rest }, Children = { filled } };
        var number = new TextBlock { FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Text, HorizontalAlignment = HorizontalAlignment.Right };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Small(label) } };
        Grid.SetColumn(number, 1);
        head.Children.Add(number);
        updates.Add(hud =>
        {
            float? v = hud == null ? null : value(hud);
            float ratio = Math.Clamp(v ?? 0, 0, 1);
            fill.Width = new GridLength(ratio, GridUnitType.Star);
            rest.Width = new GridLength(1 - ratio, GridUnitType.Star);
            number.Text = v is { } x ? text?.Invoke(x) ?? $"{x * 100:0}%" : "—";
            number.Foreground = v == null ? Faint : Text;
            filled.Background = (hud == null ? null : color?.Invoke(hud)) ?? (!lowIsBad ? Cyan : ratio < 0.15 ? Red : ratio < 0.35 ? Amber : Cyan);
        });
        return new StackPanel { Spacing = 5, Children = { head, track } };
    }

    static StackPanel Stack(double spacing, params Control[] children)
    {
        var stack = new StackPanel { Spacing = spacing };
        stack.Children.AddRange(children);
        return stack;
    }

    static UniformGrid Tiles(int columns, params Control[] children)
    {
        var grid = new UniformGrid { Columns = columns };
        grid.Children.AddRange(children);
        return grid;
    }

    /// <summary>A chip in the header: text and colour from the state, hidden when the text is null.</summary>
    Border Chip(Func<HudState, (string? Text, IBrush Color)> state)
    {
        var text = new TextBlock { FontSize = 16, FontWeight = FontWeight.Bold, LetterSpacing = 2 };
        var chip = new Border { BorderThickness = new Thickness(1.5), Padding = new Thickness(14, 6), VerticalAlignment = VerticalAlignment.Center, Child = text };
        updates.Add(hud =>
        {
            var (shown, color) = hud == null ? (null, Dim) : state(hud);
            chip.IsVisible = shown != null;
            text.Text = shown;
            text.Foreground = chip.BorderBrush = color;
        });
        return chip;
    }

    // ---------------------------------------------------------------- panels

    Control Header()
    {
        var ship = new TextBlock { FontSize = 40, FontWeight = FontWeight.Bold, Foreground = Text, LetterSpacing = 1 };
        var under = new TextBlock { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Dim, LetterSpacing = 1.5 };
        updates.Add(hud =>
        {
            ship.Text = hud?.InVehicle == true ? hud.Ship?.ToUpperInvariant() : hud?.HasPlayer == true ? "ON FOOT" : "—";
            under.Text = hud == null ? "" : string.Join("   ·   ", new[] { hud.InVehicle ? hud.Maker : null, hud.Location, hud.Jurisdiction }.Where(s => !string.IsNullOrWhiteSpace(s)));
        });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { ship, under } };
        var chips = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right,
            Children =
            {
                Chip(h => (h.Armistice ? "ARMISTICE" : null, Good)),
                Chip(h => (h.CrimeStat > 0 ? $"CRIMESTAT {h.CrimeStat}" : null, Red)),
                Chip(h => (h.Landed && h.InVehicle ? "LANDED" : null, Dim)),
                Chip(h => (h.Gear switch { 2 => "GEAR ↓", 3 => "GEAR DOWN", 4 => "GEAR ↑", _ => null }, h.Gear == 3 ? Good : Amber)),
                Chip(h => (h.InVehicle ? h.MasterMode switch { 1 => "NAV", 2 => "SCM", 3 => "STEALTH", _ => null } + (h.Spooled ? "" : " · SPOOLING") : null, h.Spooled ? Cyan : Amber))
            }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { names } };
        Grid.SetColumn(chips, 1);
        row.Children.Add(chips);
        return new Border { BorderBrush = Edge, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 0, 4, 12), Child = row };
    }

    Control FlightPanel()
    {
        static string? M(float? metres) => metres is { } m ? Math.Abs(m) >= 10000 ? $"{m / 1000:0.0} km" : $"{m:0} m" : null;
        var speed = Readout("SPEED  m/s", h => h.InVehicle ? $"{h.Speed:0}" : null, 76);
        var grid = Tiles(2,
            Readout("HEADING", h => h.InVehicle ? $"{h.Heading:000}°" : null),
            Readout("VERTICAL  m/s", h => h.InVehicle ? $"{h.VerticalSpeed:+0;-0;0}" : null),
            Readout("ALTITUDE", h => h.InVehicle ? M(h.Altitude) : null),
            Readout("ABOVE GROUND", h => h.InVehicle && h.Altitude != null ? M(h.RadarAltitude) : null),
            Readout("G", h => h.InVehicle && h.G != null ? $"{h.G:0.0}" : null, color: h => h.G > 7 ? Red : h.G > 5 ? Amber : Text),
            Readout("PEAK G", h => h.InVehicle && h.GPeak != null ? $"{h.GPeak:0.0}" : null));
        var boost = Bar("BOOST", h => h.InVehicle ? h.Boost : null, color: h => h.BoostCritical ? Red : h.Boosting ? Amber : null);
        return Panel("FLIGHT", Stack(14, speed, grid, boost));
    }

    Control ShipPanel()
    {
        var faces = new UniformGrid { Rows = 1, Height = 8 };
        var faceBars = new List<(ColumnDefinition Fill, ColumnDefinition Empty, Border Box)>();
        updates.Add(hud =>
        {
            float[] shown = hud?.InVehicle == true ? hud.ShieldFaces : [];
            while (faceBars.Count < shown.Length)
            {
                var (fill, rest) = (new ColumnDefinition(0, GridUnitType.Star), new ColumnDefinition(1, GridUnitType.Star));
                var box = new Border { Margin = new Thickness(0, 0, 6, 0), Child = new Grid { Background = Track, ColumnDefinitions = { fill, rest }, Children = { new Border { Background = Cyan } } } };
                faceBars.Add((fill, rest, box));
                faces.Children.Add(box);
            }
            for (int i = 0; i < faceBars.Count; i++)
            {
                faceBars[i].Box.IsVisible = i < shown.Length;
                float v = i < shown.Length ? Math.Clamp(shown[i], 0, 1) : 0;
                faceBars[i].Fill.Width = new GridLength(v, GridUnitType.Star);
                faceBars[i].Empty.Width = new GridLength(1 - v, GridUnitType.Star);
            }
        });
        var faceNote = Small("");
        updates.Add(hud => faceNote.Text = hud?.InVehicle == true ? hud.ShieldFaces.Length switch { 4 => "FRONT · BACK · LEFT · RIGHT", 2 => "FRONT · BACK", _ => "" } : "");
        return Panel("SHIP", Stack(13,
            Bar("HULL", h => h.InVehicle ? h.Hull : null),
            Stack(5, Bar("SHIELDS", h => h.InVehicle ? h.Shields : null), faces, faceNote),
            Bar("HYDROGEN FUEL", h => h.InVehicle ? h.Fuel : null),
            Bar("QUANTUM FUEL", h => h.InVehicle ? h.QuantumFuel : null),
            QuantumBlock()));
    }

    Control QuantumBlock()
    {
        var state = new TextBlock { FontSize = 20, FontWeight = FontWeight.Bold, LetterSpacing = 2 };
        var detail = new TextBlock { FontSize = 15, Foreground = Text, TextTrimming = TextTrimming.CharacterEllipsis };
        updates.Add(hud =>
        {
            int q = hud?.InVehicle == true ? hud.Quantum : 0;
            state.Text = q switch { 1 => "QUANTUM OFF", 2 => "QUANTUM READY", 3 => $"ALIGNING  {hud!.QuantumSpool * 100:0}%", 4 => "IN QUANTUM", 5 => "QUANTUM COOLDOWN", _ => "QUANTUM —" };
            state.Foreground = q switch { 2 => Good, 3 or 5 => Amber, 4 => Cyan, _ => Faint };
            var parts = new List<string>();
            if (q is 3 or 4 && hud!.QuantumTarget is { } target)
                parts.Add("→ " + target);
            if (q == 4 && hud!.QuantumEta is { } eta)
                parts.Add(TimeSpan.FromSeconds(eta).ToString(eta >= 3600 ? @"h\:mm\:ss" : @"m\:ss"));
            if (q == 4 && hud!.QuantumDistance is { } metres)
                parts.Add(metres >= 1e9 ? $"{metres / 1e9:0.00} Gm" : $"{metres / 1e6:0.0} Mm");
            detail.Text = string.Join("   ", parts);
        });
        return Stack(2, state, detail);
    }

    Control SystemsPanel()
    {
        var warnings = Tiles(5, Enumerable.Range(0, 10).Select(i => (Control)WarningTile(i)).ToArray());
        var power = Tiles(3, Enumerable.Range(0, 9).Select(i => (Control)PowerLamp(i)).ToArray());
        return Panel("WARNINGS", Stack(16, warnings, Small("POWER"), power));
    }

    Border WarningTile(int index)
    {
        var name = new TextBlock { Text = HudState.WarningNames[index], FontSize = 18, FontWeight = FontWeight.Bold, LetterSpacing = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var tile = new Border { Height = 54, Margin = new Thickness(0, 0, 8, 8), BorderThickness = new Thickness(1.5), Child = name };
        updates.Add(hud =>
        {
            var w = hud?.InVehicle == true ? hud.Warnings[index] : Warning.Unknown;
            bool lit = w is Warning.MinorOn or Warning.MajorOn || (w is Warning.MinorFlashing or Warning.MajorFlashing && flash);
            IBrush color = w switch { Warning.Nominal => Good, Warning.MinorOn or Warning.MinorFlashing => Amber, Warning.MajorOn or Warning.MajorFlashing => Red, _ => Faint };
            tile.BorderBrush = color;
            tile.Background = lit ? color : Brushes.Transparent;
            name.Foreground = lit ? Back : color;
        });
        return tile;
    }

    Control PowerLamp(int index)
    {
        var dot = new Avalonia.Controls.Shapes.Ellipse { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = HudState.PowerNames[index].ToUpperInvariant(), FontSize = 13, FontWeight = FontWeight.SemiBold, LetterSpacing = 1, VerticalAlignment = VerticalAlignment.Center };
        updates.Add(hud =>
        {
            bool? on = hud?.InVehicle == true && hud.Power is { } power ? power[index] : null;
            dot.Fill = on == true ? Good : on == false ? Red : Faint;
            name.Foreground = on == null ? Faint : on == true ? Text : Dim;
        });
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 10), Children = { dot, name } };
    }

    Control PilotPanel() => Panel("PILOT", Stack(12,
        Bar("HEALTH", h => h.HasPlayer && h.HealthMax > 0 ? h.Health / h.HealthMax : null),
        Bar("OXYGEN", h => h.HasPlayer ? h.Oxygen : null),
        Tiles(3,
            Readout("BODY °C", h => h.HasPlayer ? $"{h.BodyTemperature:0.0}" : null, 24, h => h.BodyTemperature is < 35 or > 39 ? Amber : Text),
            Readout("HEART", h => h.HasPlayer ? $"{h.HeartRate:0}" : null, 24),
            Readout("OUTSIDE °C", h => h.HasPlayer ? $"{h.OutsideTemperature:0}" : null, 24),
            Readout("GRAVITY", h => h.HasPlayer ? $"{h.Gravity:0.00} g" : null, 24),
            Readout("PRESSURE", h => h.HasPlayer ? $"{h.Pressure:0.00} atm" : null, 24),
            Readout("AIR", h => h.HasPlayer ? h.Breathable ? "BREATHABLE" : "NO AIR" : null, 24, h => h.Breathable ? Good : Amber))));

    Control ContractPanel()
    {
        var title = new TextBlock { FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Text, TextWrapping = TextWrapping.Wrap, MaxLines = 2 };
        var objective = new TextBlock { FontSize = 17, Foreground = Text, TextWrapping = TextWrapping.Wrap, MaxLines = 3 };
        var progress = Small("");
        updates.Add(hud =>
        {
            var c = hud?.Contract;
            title.Text = c?.Title is { Length: > 0 } t ? t : "No contract tracked";
            title.Foreground = c == null ? Faint : Text;
            objective.Text = c?.Objective ?? "";
            var parts = new List<string>();
            if (c is { Total: > 0 })
                parts.Add($"{c.Done} OF {c.Total} OBJECTIVES");
            if (c?.EndsAtMs is { } ends && DateTimeOffset.FromUnixTimeMilliseconds(ends) - DateTimeOffset.UtcNow is { } left && left > TimeSpan.Zero)
                parts.Add($"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00} LEFT");
            progress.Text = string.Join("   ·   ", parts);
        });
        return Panel("CONTRACT", Stack(10, title, objective, progress));
    }

    Control CombatPanel() => Panel("COMBAT & WALLET", Stack(14,
        Readout("WEAPON GROUP", h => h.WeaponGroup is { Length: > 0 } g ? g.ToUpperInvariant() : null, 24),
        Tiles(2,
            Readout("DECOYS", h => h.Decoys?.ToString(), 30, h => h.Decoys == 0 ? Red : Text),
            Readout("NOISE", h => h.Noise?.ToString(), 30, h => h.Noise == 0 ? Red : Text)),
        Readout("aUEC", h => h.HasPlayer ? h.Uec.ToString("N0") : null, 30)));
}
