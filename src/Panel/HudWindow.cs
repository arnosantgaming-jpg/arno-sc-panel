using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace ArnoSc.Panel;

/// <summary>A window of the game's own readouts, from its telemetry, for a second monitor, laid out
/// as a ship's info screen: a bar of seat modes and the clock at the top; the ship and its systems
/// on the left; the ship as a hologram in the middle, from above, with its hull and shields at its
/// sides and its state below; shields, warnings and the contract on the right; and flight, quantum
/// travel, fuel, the pilot and combat along the bottom. Drawn at 1600 × 900 and scaled to the
/// window. It never takes focus from the game when it opens. Buttons in the top corner (shown while
/// the mouse moves over it) minimise it, switch full screen and close it; double-click or F11 also
/// switches full screen, and Escape leaves it.</summary>
public sealed class HudWindow : Window
{
    static readonly IBrush Back = Brush.Parse("#03090E"), Edge = Brush.Parse("#2A5A6C"), Line = Brush.Parse("#163444"),
        Cyan = Brush.Parse("#35E3F0"), Text = Brush.Parse("#E6F4F8"), Dim = Brush.Parse("#8AA6B4"), Faint = Brush.Parse("#2F4656"),
        Good = Brush.Parse("#3BE07A"), Amber = Brush.Parse("#F2B94B"), Red = Brush.Parse("#F05B65"), Purple = Brush.Parse("#A77BFF");

    readonly Telemetry telemetry;
    readonly ShipModels models;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly List<Action<HudState?>> updates = new();
    readonly Hologram hologram = new(HologramView.Top), shieldView = new(HologramView.Shields), sideView = new(HologramView.Side);
    readonly Border cover;
    readonly TextBlock coverText = new() { FontSize = 30, FontWeight = FontWeight.SemiBold, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    readonly StackPanel corner;
    long cornerUntil;
    bool flash;
    int ticks;

    public HudWindow(Telemetry telemetry, ShipModels models)
    {
        this.telemetry = telemetry;
        this.models = models;
        Title = "SC Panel HUD";
        Icon = Navy.AppIcon;
        Background = Back;
        Width = 1280;
        Height = 720;
        MinWidth = 480;
        MinHeight = 270;
        ShowActivated = false;

        var page = new Canvas { Width = 1600, Height = 900 };
        page.Children.Add(new Dots { Width = 1600, Height = 900 });
        Place(page, TopBar(), 0, 0, 1600, 62);
        Place(page, OverviewPanel(), 10, 76, 410, 250);
        Place(page, StatusPanel(), 10, 338, 410, 304);
        Place(page, CentrePanel(), 432, 76, 736, 566);
        Place(page, ShieldsPanel(), 1180, 76, 410, 300);
        Place(page, WarningsPanel(), 1180, 388, 410, 150);
        Place(page, ContractPanel(), 1180, 550, 410, 92);
        double x = 10;
        foreach (var (panel, width) in new (Control, double)[] { (FlightPanel(), 372), (QuantumPanel(), 330), (FuelPanel(), 280), (PilotPanel(), 290), (CombatPanel(), 268) })
        {
            Place(page, panel, x, 654, width, 238);
            x += width + 10;
        }

        cover = new Border { Background = Brush.Parse("#E602060A"), Child = coverText };
        corner = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Opacity = 0,
            Children =
            {
                CornerButton("—", "Minimise", () => WindowState = WindowState.Minimized),
                CornerButton("⛶", "Full screen", () => FullScreen(WindowState != WindowState.FullScreen)),
                CornerButton("✕", "Close", Close)
            }
        };
        Content = new Avalonia.Controls.Panel
        {
            Children =
            {
                new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(12), Child = new Avalonia.Controls.Panel { Children = { page, cover } } },
                corner
            }
        };

        PointerMoved += (_, _) => cornerUntil = Environment.TickCount64 + 2500;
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
        Closed += (_, _) => timer.Stop();
        Refresh();
    }

    public void FullScreen(bool on) => WindowState = on ? WindowState.FullScreen : WindowState.Normal;

    public void Minimise() => WindowState = WindowState.Minimized;

    /// <summary>Brings a minimised HUD back, without taking the game's focus.</summary>
    public void Restore(bool fullScreen)
    {
        if (WindowState == WindowState.Minimized)
            WindowState = fullScreen ? WindowState.FullScreen : WindowState.Normal;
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
        if (++ticks % 10 == 0)
            flash = !flash;
        corner.Opacity = Environment.TickCount64 < cornerUntil ? 1 : 0;
        var hud = telemetry.Hud;
        coverText.Text = hud == null ? Waiting() : hud.GameState == 2 ? "LOADING" : !hud.InGame ? "MAIN MENU" : "";
        cover.IsVisible = coverText.Text.Length > 0;
        var model = hud?.InVehicle == true ? models.For(hud.Ship) : null;
        string? status = hud?.InVehicle == true ? models.Status : null;
        hologram.Show(hud, model, status);
        shieldView.Show(hud, model);
        sideView.Show(hud, model);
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

    static void Place(Canvas canvas, Control control, double x, double y, double width, double height)
    {
        Canvas.SetLeft(control, x);
        Canvas.SetTop(control, y);
        control.Width = width;
        control.Height = height;
        canvas.Children.Add(control);
    }

    static Border CornerButton(string glyph, string tip, Action act) => Navy.Hot(new Border
    {
        Width = 34, Height = 30, Background = Brush.Parse("#CC0A1824"), BorderBrush = Edge, BorderThickness = new Thickness(1),
        Child = new TextBlock { Text = glyph, FontSize = 15, Foreground = Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
    }, act, tip);

    /// <summary>A panel: cut corners, a lit edge, and a heading strip with its title.</summary>
    static Control Panel(string? title, Control content, string? icon = null, Control? aside = null)
    {
        var frame = new Frame { Titled = title != null };
        var dock = new DockPanel();
        if (title != null)
        {
            var heading = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10, Height = 40, Margin = new Thickness(18, 0, 0, 10),
                Children =
                {
                    icon != null ? HudIcons.Make(icon, Cyan, 22) : new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M 5,0 L 10,5 L 5,10 L 0,5 Z"), Fill = Cyan, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Text, LetterSpacing = 0.5, VerticalAlignment = VerticalAlignment.Center }
                }
            };
            Control top = heading;
            if (aside != null)
            {
                // Something small at the right end of the title strip.
                aside.Margin = new Thickness(0, 0, 16, 10);
                aside.VerticalAlignment = VerticalAlignment.Center;
                aside.HorizontalAlignment = HorizontalAlignment.Right;
                top = new Avalonia.Controls.Panel { Children = { heading, aside } };
            }
            DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
            dock.Children.Add(top);
        }
        content.Margin = new Thickness(18, title == null ? 14 : 0, 18, 12);
        dock.Children.Add(content);
        frame.Child = dock;
        return frame;
    }

    static Control IconPanel(string icon, string title, Control content) => Panel(title, content, icon);

    static TextBlock Label(string text, double size = 15, IBrush? color = null) => new() { Text = text, FontSize = size, Foreground = color ?? Dim, VerticalAlignment = VerticalAlignment.Center };

    static StackPanel Stack(double spacing, params Control[] children)
    {
        var stack = new StackPanel { Spacing = spacing };
        stack.Children.AddRange(children);
        return stack;
    }

    /// <summary>A row: its name on the left, its value on the right, a thin line under it.</summary>
    Control Row(string label, Func<HudState, string?> value, Func<HudState, IBrush>? color = null, double height = 30)
    {
        var shown = new TextBlock { FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Text, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 230 };
        updates.Add(hud =>
        {
            string? text = hud == null ? null : value(hud);
            shown.Text = text ?? "--";
            shown.Foreground = text == null || hud == null ? Faint : color?.Invoke(hud) ?? Text;
        });
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Height = height, Children = { Label(label) } };
        Grid.SetColumn(shown, 1);
        row.Children.Add(shown);
        return new Border { BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
    }

    /// <summary>A rounded bar from 0 to 1, coloured by how full it is unless told.</summary>
    Meter Bar(Func<HudState, float?> value, Func<HudState, float, IBrush?>? color = null, double height = 10)
    {
        var meter = new Meter { Height = height };
        updates.Add(hud =>
        {
            float? v = hud == null ? null : value(hud);
            float ratio = Math.Clamp(v ?? 0, 0, 1);
            meter.Set(v == null ? 0 : ratio, (hud == null ? null : color?.Invoke(hud, ratio)) ?? (ratio < 0.15 ? Red : ratio < 0.35 ? Amber : Cyan));
        });
        return meter;
    }

    /// <summary>A named bar with its percentage on the right of the name.</summary>
    Control NamedBar(string label, Func<HudState, float?> value, Func<HudState, float, IBrush?>? color = null)
    {
        var number = new TextBlock { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Text, HorizontalAlignment = HorizontalAlignment.Right };
        updates.Add(hud =>
        {
            float? v = hud == null ? null : value(hud);
            number.Text = v is { } x ? $"{x * 100:0}%" : "--";
            number.Foreground = v == null ? Faint : Text;
        });
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Label(label, 16, color == null ? Dim : Cyan) } };
        Grid.SetColumn(number, 1);
        head.Children.Add(number);
        return Stack(6, head, Bar(value, color, 12));
    }

    /// <summary>A small state box, ONLINE or OFFLINE and the like, its colour from the state.</summary>
    Border Badge(Func<HudState?, (string Text, IBrush Color)> state, double width = 92)
    {
        var text = new TextBlock { FontSize = 13, FontWeight = FontWeight.Bold, LetterSpacing = 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var badge = new Border { Width = width, Height = 24, BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Child = text };
        updates.Add(hud =>
        {
            var (shown, color) = state(hud);
            text.Text = shown;
            text.Foreground = badge.BorderBrush = color;
            badge.Background = color is ISolidColorBrush c ? new SolidColorBrush(c.Color, 0.12) : null;
        });
        return badge;
    }

    // ---------------------------------------------------------------- top bar

    /// <summary>Seat modes the game sends, as tabs; the one you're in is lit.</summary>
    static readonly (string Name, string Icon, int[] Modes)[] Tabs =
    [
        ("FLIGHT", HudIcons.Flight, [2]), ("COMBAT", HudIcons.Combat, [3, 4, 5]), ("QUANTUM", HudIcons.Quantum, [8]),
        ("SCANNING", HudIcons.Scanning, [6]), ("MINING", HudIcons.Mining, [7]), ("SALVAGE", HudIcons.Salvage, [11])
    ];

    Control TopBar()
    {
        var bar = new Canvas { Width = 1600, Height = 62 };
        var title = new Slant { Width = 330, Height = 50, Child = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(26, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M 13,0 L 26,13 L 13,26 L 0,13 Z M 13,6 L 20,13 L 13,20 L 6,13 Z"), Fill = Cyan, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "SHIP INFO", FontSize = 26, FontWeight = FontWeight.Bold, Foreground = Text, LetterSpacing = 1, VerticalAlignment = VerticalAlignment.Center }
            }
        } };
        Canvas.SetLeft(title, 10);
        Canvas.SetTop(title, 6);
        bar.Children.Add(title);

        double x = 360;
        foreach (var (name, icon, modes) in Tabs)
        {
            var text = new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var glyph = HudIcons.Make(icon, Dim, 18);
            var tab = new Slant { Width = 150, Height = 46, Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Children = { glyph, text } } };
            updates.Add(hud =>
            {
                tab.Lit = hud != null && modes.Contains(hud.OperatorMode);
                text.Foreground = glyph.Stroke = tab.Lit ? Text : Dim;
            });
            Canvas.SetLeft(tab, x);
            Canvas.SetTop(tab, 8);
            bar.Children.Add(tab);
            x += 158;
        }

        var clock = new TextBlock { FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Text };
        var link = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M 0,14 L 4,14 L 4,20 L 0,20 Z M 7,9 L 11,9 L 11,20 L 7,20 Z M 14,4 L 18,4 L 18,20 L 14,20 Z M 21,0 L 25,0 L 25,20 L 21,20 Z"), VerticalAlignment = VerticalAlignment.Center };
        updates.Add(hud =>
        {
            clock.Text = DateTime.Now.ToString("HH:mm:ss");
            link.Fill = hud != null ? Cyan : telemetry.State == TelemetryState.Off ? Faint : Amber;
        });
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { clock, link } };
        Canvas.SetLeft(right, 1340);
        Canvas.SetTop(right, 14);
        bar.Children.Add(right);
        return bar;
    }

    // ---------------------------------------------------------------- left

    static string? SeatName(int mode) => mode switch
    {
        2 => "Flight", 3 => "Combat", 4 => "Turret", 5 => "Missiles", 6 => "Scanning", 7 => "Mining", 8 => "Quantum nav", 11 => "Salvage", _ => null
    };

    Control OverviewPanel()
    {
        var name = new TextBlock { FontSize = 19, FontWeight = FontWeight.SemiBold, Foreground = Text, TextWrapping = TextWrapping.Wrap, MaxLines = 2, VerticalAlignment = VerticalAlignment.Center };
        updates.Add(hud => name.Text = hud?.InVehicle == true ? hud.Ship : hud?.HasPlayer == true ? "On foot" : "--");
        var thumb = new Border { Width = 120, Height = 62, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = sideView, Margin = new Thickness(0, 0, 14, 0) };
        var top = new DockPanel { Height = 66, Children = { thumb, name } };
        DockPanel.SetDock(thumb, Avalonia.Controls.Dock.Left);
        return IconPanel(HudIcons.Overview, "SHIP OVERVIEW", Stack(0,
            new Border { BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = top },
            Row("Manufacturer", h => h.InVehicle ? h.Maker : null),
            Row("Seat", h => SeatName(h.OperatorMode)),
            Row("Location", h => h.Location),
            Row("Jurisdiction", h => h.Jurisdiction)));
    }

    Control StatusPanel()
    {
        var rows = new StackPanel();
        for (int i = 0; i < HudState.PowerNames.Length; i++)
        {
            int index = i;
            var row = new DockPanel { Height = 26 };
            var badge = Badge(hud =>
            {
                bool? on = hud?.InVehicle == true && hud.Power is { } power && index < power.Length ? power[index] : null;
                return on switch { true => ("ONLINE", Good), false => ("OFFLINE", Red), _ => ("--", Faint) };
            });
            DockPanel.SetDock(badge, Avalonia.Controls.Dock.Right);
            row.Children.Add(badge);
            row.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center,
                Children = { HudIcons.Make(HudIcons.Systems[Math.Min(i, HudIcons.Systems.Length - 1)], Cyan, 17), Label(HudState.PowerNames[i], 15, Text) }
            });
            rows.Children.Add(new Border { BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
        }
        return IconPanel(HudIcons.Status, "SHIP STATUS", rows);
    }

    // ---------------------------------------------------------------- middle

    Control CentrePanel()
    {
        var canvas = new Canvas { Width = 700, Height = 540 };
        // Along the top, where you're heading, climbing and pulling.
        var head = new UniformGrid { Columns = 3, Width = 420 };
        foreach (var (label, value) in new (string, Func<HudState, string?>)[]
        {
            ("HEADING", h => h.InVehicle && h.Heading != null ? $"{h.Heading:000}°" : null),
            ("VERTICAL", h => h.InVehicle && h.VerticalSpeed != null ? $"{h.VerticalSpeed:+0;-0;0} m/s" : null),
            ("G", h => h.InVehicle && h.G != null ? $"{h.G:+0.0;-0.0;0.0}" : null)
        })
        {
            var number = new TextBlock { FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Text, HorizontalAlignment = HorizontalAlignment.Center };
            updates.Add(hud => number.Text = hud == null ? "--" : value(hud) ?? "--");
            head.Children.Add(new StackPanel { Children = { new TextBlock { Text = label, FontSize = 16, Foreground = Cyan, HorizontalAlignment = HorizontalAlignment.Center }, number } });
        }
        Canvas.SetLeft(head, 140);
        Canvas.SetTop(head, 0);
        canvas.Children.Add(head);

        hologram.Width = 460;
        hologram.Height = 400;
        Canvas.SetLeft(hologram, 120);
        Canvas.SetTop(hologram, 58);
        canvas.Children.Add(hologram);

        // Hull on the left, shields on the right, each over a bar.
        foreach (var (label, value, left, align) in new (string, Func<HudState, float?>, double, HorizontalAlignment)[]
        {
            ("HULL", h => h.InVehicle ? h.Hull : null, 0, HorizontalAlignment.Left),
            ("SHIELD", h => h.InVehicle ? h.Shields : null, 560, HorizontalAlignment.Right)
        })
        {
            var number = new TextBlock { FontSize = 32, FontWeight = FontWeight.Bold, Foreground = Text, HorizontalAlignment = align };
            updates.Add(hud => number.Text = hud != null && value(hud) is { } v ? $"{v * 100:0}%" : "--");
            var block = new StackPanel { Width = 140, Spacing = 6, Children = { new TextBlock { Text = label, FontSize = 20, Foreground = Text, HorizontalAlignment = align }, number, Bar(value, null, 9) } };
            Canvas.SetLeft(block, left);
            Canvas.SetTop(block, 210);
            canvas.Children.Add(block);
        }

        // The ship's state, in tiles along the bottom.
        var tiles = new UniformGrid { Columns = 5, Width = 700 };
        tiles.Children.Add(StateTile("MODE", h => h.InVehicle && h.MasterMode is 1 or 2 or 3
            ? (h.MasterMode switch { 1 => "NAV", 3 => "STEALTH", _ => "SCM" } + (h.Spooled ? "" : " · SPOOL"), h.Spooled ? Good : Amber) : null));
        tiles.Children.Add(StateTile("QUANTUM", h => h.InVehicle ? h.Quantum switch
        {
            1 => ("OFF", Dim), 2 => ("READY", Good), 3 => ("ALIGNING", Amber), 4 => ("TRAVELING", Cyan), 5 => ("COOLDOWN", Amber), _ => ((string, IBrush)?)null
        } : null));
        tiles.Children.Add(StateTile("LANDING GEAR", h => h.InVehicle ? h.Gear switch
        {
            1 => ("RETRACTED", Dim), 2 => ("DEPLOYING", Amber), 3 => ("DEPLOYED", Good), 4 => ("RETRACTING", Amber), _ => ((string, IBrush)?)null
        } : null));
        tiles.Children.Add(StateTile("SHIP", h => h.InVehicle ? (h.Landed ? "LANDED" : "FLYING", h.Landed ? Dim : Cyan) : null));
        tiles.Children.Add(StateTile("LAW", h => h.CrimeStat > 0 ? ($"CRIMESTAT {h.CrimeStat}", Red) : h.Armistice ? ("ARMISTICE", Good) : h.HasPlayer ? ("CLEAR", Dim) : null));
        Canvas.SetLeft(tiles, 0);
        Canvas.SetTop(tiles, 470);
        canvas.Children.Add(tiles);
        return Panel(null, canvas);
    }

    Control StateTile(string label, Func<HudState, (string Text, IBrush Color)?> state)
    {
        var name = new TextBlock { Text = label, FontSize = 13, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center };
        var value = new TextBlock { FontSize = 16, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var tile = new Border { Height = 58, Margin = new Thickness(4, 0), BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 6), Child = new StackPanel { Spacing = 2, Children = { name, value } } };
        updates.Add(hud =>
        {
            var s = hud == null ? null : state(hud);
            IBrush color = s?.Color ?? Faint;
            value.Text = s?.Text ?? "--";
            value.Foreground = tile.BorderBrush = color;
            tile.Background = color is ISolidColorBrush c && s != null ? new SolidColorBrush(c.Color, 0.1) : null;
        });
        return tile;
    }

    // ---------------------------------------------------------------- right

    /// <summary>The Power index of the shield generator in <see cref="HudState.PowerNames"/>.</summary>
    const int ShieldGenerator = 7;

    /// <summary>Shields in two tones: cyan, the hologram's, and red under 25%.</summary>
    static IBrush DefenseColor(float v) => v < 0.25f ? Red : Cyan;

    /// <summary>The shields as on the SC Telemetry Dashboard: the ship's hologram inside a ring of an
    /// arc per face, a legend of the faces under it, and the total at the end of the title strip.</summary>
    Control ShieldsPanel()
    {
        static bool? Powered(HudState h) => h.InVehicle && h.Power is { } power && power.Length > ShieldGenerator ? power[ShieldGenerator] : null;

        var totalName = new TextBlock { Text = "TOTAL", FontSize = 13, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center };
        var total = new TextBlock { FontSize = 18, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, MinWidth = 52, TextAlignment = TextAlignment.Right, FontFeatures = FontFeatureCollection.Parse("tnum") };
        updates.Add(hud =>
        {
            bool off = hud == null || !hud.InVehicle || Powered(hud) == false;
            float? level = hud?.Shields is { } v && float.IsFinite(v) ? Math.Clamp(v, 0, 1) : null;
            total.Text = hud?.InVehicle != true ? "--" : Powered(hud) == false ? "OFF" : level is { } l ? $"{l * 100:0}%" : "--";
            total.Foreground = off || level == null ? Faint : DefenseColor(level.Value);
        });
        var aside = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { totalName, total } };

        // A cell per face: four (front, back, left, right), two (front, back), or as many as there are.
        var legend = new UniformGrid { Rows = 1, Height = 42 };
        var cells = new List<(TextBlock Name, TextBlock Value, StackPanel Cell)>();
        for (int i = 0; i < 4; i++)
        {
            var name = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Dim, LetterSpacing = 1, HorizontalAlignment = HorizontalAlignment.Center };
            var value = new TextBlock { FontSize = 17, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, FontFeatures = FontFeatureCollection.Parse("tnum") };
            var cell = new StackPanel { Children = { name, value } };
            cells.Add((name, value, cell));
            legend.Children.Add(cell);
        }
        updates.Add(hud =>
        {
            var faces = hud?.InVehicle == true ? hud.ShieldFaces : [];
            int n = Math.Min(faces.Length, 4);
            // The row keeps its room with no faces, so the ring stays the same size.
            legend.Columns = Math.Max(n, 1);
            bool powered = hud != null && Powered(hud) != false;
            for (int i = 0; i < 4; i++)
            {
                var (name, value, cell) = cells[i];
                cell.IsVisible = i < n;
                if (i >= n)
                    continue;
                name.Text = n == 4 ? new[] { "FRONT", "BACK", "LEFT", "RIGHT" }[i] : n == 2 ? (i == 0 ? "FRONT" : "BACK") : $"FACE {i + 1}";
                float v = float.IsFinite(faces[i]) ? Math.Clamp(faces[i], 0, 1) : 0;
                value.Text = $"{v * 100:0}%";
                value.Foreground = powered ? DefenseColor(v) : Faint;
            }
        });

        DockPanel.SetDock(legend, Avalonia.Controls.Dock.Bottom);
        shieldView.Margin = new Thickness(0, 0, 0, 6);
        return Panel("SHIELDS", new DockPanel { Children = { legend, shieldView } }, HudIcons.Shield, aside);
    }

    Control WarningsPanel()
    {
        var tiles = new UniformGrid { Columns = 5 };
        for (int i = 0; i < 10; i++)
            tiles.Children.Add(WarningTile(i));
        return IconPanel(HudIcons.Warning, "WARNINGS", tiles);
    }

    Border WarningTile(int index)
    {
        var name = new TextBlock { Text = HudState.WarningNames[index], FontSize = 14, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var tile = new Border { Height = 40, Margin = new Thickness(0, 0, 6, 8), BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(3), Child = name };
        updates.Add(hud =>
        {
            var w = hud?.InVehicle == true ? hud.Warnings[index] : Warning.Unknown;
            bool lit = w is Warning.MinorOn or Warning.MajorOn || (w is Warning.MinorFlashing or Warning.MajorFlashing && flash);
            IBrush color = w switch { Warning.Nominal => Good, Warning.MinorOn or Warning.MinorFlashing => Amber, Warning.MajorOn or Warning.MajorFlashing => Red, _ => Faint };
            tile.BorderBrush = color;
            tile.Background = lit ? color : color is ISolidColorBrush c && w != Warning.Unknown ? new SolidColorBrush(c.Color, 0.1) : null;
            name.Foreground = lit ? Back : color;
        });
        return tile;
    }

    Control ContractPanel()
    {
        var title = new TextBlock { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Text, TextTrimming = TextTrimming.CharacterEllipsis };
        var detail = new TextBlock { FontSize = 13, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis };
        updates.Add(hud =>
        {
            var c = hud?.Contract;
            title.Text = c?.Title is { Length: > 0 } t ? t : "No contract tracked";
            title.Foreground = c == null ? Faint : Text;
            var parts = new List<string>();
            if (c?.Objective is { Length: > 0 } objective)
                parts.Add(objective);
            if (c is { Total: > 0 })
                parts.Add($"{c.Done} of {c.Total}");
            if (c?.EndsAtMs is { } ends && DateTimeOffset.FromUnixTimeMilliseconds(ends) - DateTimeOffset.UtcNow is { } left && left > TimeSpan.Zero)
                parts.Add($"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00} left");
            detail.Text = string.Join("  ·  ", parts);
        });
        return IconPanel(HudIcons.Contract, "CONTRACT", Stack(4, title, detail));
    }

    // ---------------------------------------------------------------- bottom

    Control FlightPanel()
    {
        static string? M(float? metres) => metres is { } m ? Math.Abs(m) >= 10000 ? $"{m / 1000:0.0} km" : $"{m:0} m" : null;
        var rows = Stack(0,
            Row("Altitude", h => h.InVehicle ? M(h.Altitude) : null),
            Row("Above ground", h => h.InVehicle && h.Altitude != null ? M(h.RadarAltitude) : null),
            Row("G load", h => h.InVehicle && h.G != null ? $"{h.G:0.0}" : null, h => h.G > 7 ? Red : h.G > 5 ? Amber : Text),
            Row("Peak G", h => h.InVehicle && h.GPeak != null ? $"{h.GPeak:0.0}" : null));
        var ring = new SpeedRing { Width = 120, Height = 120, VerticalAlignment = VerticalAlignment.Center };
        updates.Add(hud => ring.Set(hud?.InVehicle == true ? hud.Speed : null));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { rows } };
        ring.Margin = new Thickness(14, 0, 0, 0);
        Grid.SetColumn(ring, 1);
        grid.Children.Add(ring);
        return IconPanel(HudIcons.Speed, "FLIGHT", grid);
    }

    Control QuantumPanel()
    {
        var head = new DockPanel { Height = 30 };
        var badge = Badge(hud => hud?.InVehicle != true ? ("--", Faint) : hud.Quantum switch
        {
            1 => ("OFF", Dim), 2 => ("READY", Good), 3 => ("ALIGNING", Amber), 4 => ("TRAVELING", Cyan), 5 => ("COOLDOWN", Amber), _ => ("--", Faint)
        }, 104);
        DockPanel.SetDock(badge, Avalonia.Controls.Dock.Right);
        head.Children.Add(badge);
        head.Children.Add(Label("Status"));
        return IconPanel(HudIcons.Quantum, "QUANTUM DRIVE", Stack(0,
            new Border { BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = head },
            Row("Spool", h => h.InVehicle && h.Quantum == 3 ? $"{h.QuantumSpool * 100:0}%" : h.InVehicle ? "0%" : null),
            Row("Destination", h => h.InVehicle && h.Quantum is 3 or 4 ? h.QuantumTarget : null),
            Row("Distance", h => h.InVehicle && h.Quantum == 4 && h.QuantumDistance is { } m ? m >= 1e9 ? $"{m / 1e9:0.00} Gm" : $"{m / 1e6:0.0} Mm" : null),
            Row("ETA", h => h.InVehicle && h.Quantum == 4 && h.QuantumEta is { } s ? TimeSpan.FromSeconds(s).ToString(s >= 3600 ? @"h\:mm\:ss" : @"m\:ss") : null)));
    }

    Control FuelPanel() => IconPanel(HudIcons.Fuel, "FUEL", Stack(14,
        NamedBar("Hydrogen", h => h.InVehicle ? h.Fuel : null, (_, r) => r < 0.15 ? Red : r < 0.35 ? Amber : Cyan),
        NamedBar("Quantum", h => h.InVehicle ? h.QuantumFuel : null, (_, r) => r < 0.15 ? Red : r < 0.35 ? Amber : Purple),
        NamedBar("Boost", h => h.InVehicle ? h.Boost : null, (h, r) => h.BoostCritical ? Red : h.Boosting ? Amber : Cyan)));

    Control PilotPanel() => IconPanel(HudIcons.Pilot, "PILOT", Stack(0,
        Row("Health", h => h.HasPlayer && h.HealthMax > 0 ? $"{h.Health / h.HealthMax * 100:0}%" : null, h => h.HealthMax > 0 && h.Health / h.HealthMax < 0.35 ? Red : Text),
        Row("Oxygen", h => h.HasPlayer && h.Oxygen != null ? $"{h.Oxygen * 100:0}%" : null, h => h.Oxygen < 0.25 ? Red : Text),
        Row("Body temp", h => h.HasPlayer && h.BodyTemperature != null ? $"{h.BodyTemperature:0.0}°C" : null, h => h.BodyTemperature is < 35 or > 39 ? Amber : Good),
        Row("Heart rate", h => h.HasPlayer && h.HeartRate != null ? $"{h.HeartRate:0} bpm" : null),
        Row("Air", h => h.HasPlayer ? h.Breathable ? "Breathable" : "None" : null, h => h.Breathable ? Good : Amber)));

    Control CombatPanel()
    {
        var group = new TextBlock { FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Text, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6) };
        updates.Add(hud => group.Text = hud?.WeaponGroup is { Length: > 0 } g ? g : "--");
        return IconPanel(HudIcons.Weapons, "WEAPONS", Stack(0,
            group,
            Row("Decoys", h => h.Decoys?.ToString(), h => h.Decoys == 0 ? Red : Text),
            Row("Noise", h => h.Noise?.ToString(), h => h.Noise == 0 ? Red : Text),
            Row("aUEC", h => h.HasPlayer ? h.Uec.ToString("N0") : null)));
    }
}

/// <summary>A panel's shape: corners cut at the top left and bottom right, a soft glow along a lit
/// edge, and a lighter strip under the title.</summary>
sealed class Frame : Decorator
{
    static readonly IBrush Fill = Brush.Parse("#C8071520"), Strip = Brush.Parse("#300F3442");
    static readonly Pen Edge = new(Brush.Parse("#7735E3F0"), 1.2), Glow = new(Brush.Parse("#1835E3F0"), 6), Accent = new(Brush.Parse("#35E3F0"), 2.5);
    const double Cut = 14;

    public bool Titled { get; init; }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        var shape = new StreamGeometry();
        using (var s = shape.Open())
        {
            s.BeginFigure(new Point(Cut, 0), true);
            s.LineTo(new Point(w - Cut, 0));
            s.LineTo(new Point(w, Cut));
            s.LineTo(new Point(w, h - Cut));
            s.LineTo(new Point(w - Cut, h));
            s.LineTo(new Point(Cut, h));
            s.LineTo(new Point(0, h - Cut));
            s.LineTo(new Point(0, Cut));
            s.EndFigure(true);
        }
        context.DrawGeometry(Fill, Glow, shape);
        if (Titled)
        {
            context.DrawRectangle(Strip, null, new Rect(Cut / 2, 1, w - Cut, 40));
            context.DrawLine(new Pen(Brush.Parse("#4435E3F0"), 1), new Point(1, 41), new Point(w - 1, 41));
        }
        context.DrawGeometry(null, Edge, shape);
        context.DrawLine(Accent, new Point(0, Cut + 18), new Point(0, Cut));
        context.DrawLine(Accent, new Point(0, Cut), new Point(Cut, 0));
        context.DrawLine(Accent, new Point(Cut, 0), new Point(Cut + 50, 0));
        context.DrawLine(Accent, new Point(w, h - Cut - 18), new Point(w, h - Cut));
        context.DrawLine(Accent, new Point(w, h - Cut), new Point(w - Cut, h));
        context.DrawLine(Accent, new Point(w - Cut, h), new Point(w - Cut - 50, h));
    }
}

/// <summary>A slanted tab, lit when it's the one in use.</summary>
sealed class Slant : Decorator
{
    static readonly IBrush Off = Brush.Parse("#B00A1824"), On = Brush.Parse("#C0145A70");
    static readonly Pen OffEdge = new(Brush.Parse("#5535E3F0"), 1.2), OnEdge = new(Brush.Parse("#35E3F0"), 2), OnGlow = new(Brush.Parse("#3035E3F0"), 8);
    bool lit;

    public bool Lit
    {
        get => lit;
        set
        {
            if (lit != value)
            {
                lit = value;
                InvalidateVisual();
            }
        }
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height, slant = h * 0.32;
        var shape = new StreamGeometry();
        using (var s = shape.Open())
        {
            s.BeginFigure(new Point(slant, 0), true);
            s.LineTo(new Point(w, 0));
            s.LineTo(new Point(w - slant, h));
            s.LineTo(new Point(0, h));
            s.EndFigure(true);
        }
        if (lit)
            context.DrawGeometry(null, OnGlow, shape);
        context.DrawGeometry(lit ? On : Off, lit ? OnEdge : OffEdge, shape);
    }
}

/// <summary>A rounded bar, filled part way.</summary>
sealed class Meter : Control
{
    static readonly IBrush Track = Brush.Parse("#11303D");
    double ratio;
    IBrush fill = Track;

    public void Set(double value, IBrush color)
    {
        if (Math.Abs(value - ratio) < 0.001 && ReferenceEquals(color, fill))
            return;
        (ratio, fill) = (value, color);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height, r = h / 2;
        context.DrawRectangle(Track, null, new Rect(0, 0, w, h), r, r);
        if (ratio > 0)
        {
            context.DrawRectangle(fill, null, new Rect(0, 0, Math.Max(h, w * ratio), h), r, r);
            if (fill is ISolidColorBrush c)
                context.DrawRectangle(new SolidColorBrush(c.Color, 0.25), null, new Rect(-2, -2, Math.Max(h, w * ratio) + 4, h + 4), r + 2, r + 2);
        }
    }
}

/// <summary>The speed in a ring of ticks, lit round as far as the speed goes, up to 1,400 m/s.</summary>
sealed class SpeedRing : Control
{
    static readonly IBrush Lit = Brush.Parse("#35E3F0"), Unlit = Brush.Parse("#163444"), Number = Brush.Parse("#E6F4F8"), Unit = Brush.Parse("#8AA6B4");
    float? speed;

    public void Set(float? value)
    {
        if (value is { } v && speed is { } s && Math.Abs(v - s) < 0.5 || value == null && speed == null)
            return;
        speed = value;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height, r = Math.Min(w, h) / 2 - 2;
        var c = new Point(w / 2, h / 2);
        context.DrawEllipse(Brush.Parse("#0A1A24"), new Pen(Brush.Parse("#2A5A6C"), 1.5), c, r, r);
        const int Ticks = 40;
        double ratio = Math.Clamp((speed ?? 0) / 1400.0, 0, 1);
        for (int i = 0; i < Ticks; i++)
        {
            // From the bottom left round over the top to the bottom right.
            double a = Math.PI * 0.75 + i * Math.PI * 1.5 / (Ticks - 1);
            bool on = speed != null && i < Math.Round(ratio * Ticks);
            context.DrawLine(new Pen(on ? Lit : Unlit, 3), new Point(c.X + (r - 4) * Math.Cos(a), c.Y + (r - 4) * Math.Sin(a)), new Point(c.X + (r - 14) * Math.Cos(a), c.Y + (r - 14) * Math.Sin(a)));
        }
        var number = new FormattedText(speed is { } s ? $"{s:0}" : "--", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), 28, Number);
        context.DrawText(number, new Point(c.X - number.Width / 2, c.Y - number.Height / 2 - 6));
        var unit = new FormattedText("m/s", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default), 13, Unit);
        context.DrawText(unit, new Point(c.X - unit.Width / 2, c.Y + 14));
    }
}

/// <summary>The page's background: faint dots on a grid.</summary>
sealed class Dots : Control
{
    static readonly IBrush Dot = Brush.Parse("#16303E");

    public override void Render(DrawingContext context)
    {
        for (double y = 20; y < Bounds.Height; y += 40)
            for (double x = 20; x < Bounds.Width; x += 40)
                context.DrawRectangle(Dot, null, new Rect(x - 1, y - 1, 2, 2));
    }
}
