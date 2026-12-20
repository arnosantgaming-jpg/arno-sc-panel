using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace ArnoSc.Panel;

/// <summary>The PC side, laid out like the A2 toolkit's hub: a top bar with the ship and the phone,
/// a side menu of pages (the phone link, the buttons and their keys, the game's keybinds, ships
/// flown, what was pressed) and a status bar along the bottom.</summary>
public sealed class MainWindow : Window
{
    const int LogLines = 200;
    const string PhonePage = "phone", ButtonsPage = "buttons", KeybindsPage = "keybinds", ShipsPage = "ships", ActivityPage = "activity";
    // The Buttons page's tab for the on and off actions, beside the phone's pages.
    const string SwitchesTab = "switches";

    readonly Settings settings;
    /// <summary>"Update to v…" in the top bar, shown when a newer release is out.</summary>
    readonly Border updatePill = new() { IsVisible = false };
    readonly Bindings bindings;
    readonly Presser presser;
    readonly PhoneBoard phone;
    readonly ShipWatch ships;
    readonly Telemetry telemetry;
    readonly TextBlock telemetryStatus = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
    HudWindow? hud;
    ShipModels? shipModels;
    readonly ComboBox hudScreen = new() { MinWidth = 260 };
    Border? hudButton, hudMinimise;

    readonly Image code = new() { Width = 176, Height = 176 };
    readonly Border codeFrame;
    readonly SelectableTextBlock link = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text2 };
    readonly TextBlock phoneStatus = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text };
    readonly Switch phoneSwitch;
    readonly Border firewall, newLink, forget;
    readonly string? firewallName = OperatingSystem.IsWindows() ? "Windows Firewall" : LinuxFirewall.Running;
    string? firewallNote;

    readonly TextBlock shipText = Navy.Label("", 13, Navy.Text, FontWeight.SemiBold);
    readonly Avalonia.Controls.Shapes.Ellipse shipDot = Navy.Dot(Navy.Muted), phoneDot = Navy.Dot(Navy.Muted), keyboardDot = Navy.Dot(Navy.Muted);
    readonly TextBlock phonePillText = Navy.Label("", 12, Navy.Text2), keyboardText = Navy.Label("", 11.5, Navy.Text2), bindsText = Navy.Label("", 11.5, Navy.Text2), lastText = Navy.Label("", 11.5, Navy.Text2);
    readonly TextBlock shipCardText = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text };
    readonly StackPanel flown = new() { Spacing = 6 };

    readonly TextBlock bindsStatus = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text2 };
    readonly TextBlock pendingStatus = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Warning, VerticalAlignment = VerticalAlignment.Center };
    readonly Border pendingBar, saveBinds, undoBinds;
    readonly UniformGrid tabs = new() { Rows = 1 };
    readonly StackPanel table = new() { Spacing = 2 };
    readonly ContentControl tabHead = new();
    string tab = Catalog.Pages[1].Id;
    DateTime bindsWritten;
    // Game binds typed in but not yet written, by "map/action"; and each shown row's clash check, run again after any change.
    readonly Dictionary<string, string> pending = new();
    readonly List<Action> clashChecks = new();

    readonly SelectableTextBlock log = new() { FontSize = 12, FontFamily = new FontFamily("monospace"), Foreground = Navy.Text2, TextWrapping = TextWrapping.Wrap, LineHeight = 18 };
    readonly Queue<string> lines = new();

    readonly Dictionary<string, Control> pages = new();
    readonly List<(string Key, Border Tile, Avalonia.Controls.Shapes.Path Icon)> navigation = new();
    readonly Decorator page = new();

    public MainWindow(Settings settings, Bindings bindings, Presser presser, PhoneBoard phone, ShipWatch ships, Telemetry telemetry)
    {
        this.telemetry = telemetry;
        this.settings = settings;
        this.bindings = bindings;
        this.presser = presser;
        this.phone = phone;
        this.ships = ships;
        Title = "Arno's SC Panel";
        Icon = Navy.AppIcon;
        Width = 1180;
        Height = 780;
        MinWidth = 900;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowDecorations = WindowDecorations.None;
        // See-through window with a rounded face, like the A2 toolkit; square when maximised.
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Navy.Tint(this);

        presser.Pressed += text => Dispatcher.UIThread.Post(() =>
        {
            Log(text);
            lastText.Text = text;
        });
        ships.Changed += now => Dispatcher.UIThread.Post(() =>
        {
            ShowShip();
            Log(now == null ? "Left the pilot seat." : $"Flying the {now.Name}.");
        });
        ships.Flown += ShowFlown;
        phone.PairAsked = (device, wait, answer) => new PairWindow(device, wait, answer).Show();

        phoneSwitch = new Switch(phone.Running, "Open the panel to phones on this network");
        phoneSwitch.Changed += on =>
        {
            if (on)
                phone.Start();
            else
                phone.Stop();
            settings.PhoneOn = phone.Running;
            settings.Save();
            UpdatePhone();
        };
        firewall = Navy.Button("Allow phones through the firewall", AllowPhones, "Asks for your password, then opens this one port to your home network only", primary: true);
        newLink = Navy.Button("Make a new link", () => { phone.NewLink(); UpdatePhone(); }, "The old link and any phone using it stop working");
        forget = Navy.Button("Forget remembered phones", () => { phone.ForgetPhones(); UpdatePhone(); }, "They'll need Allow on the PC again to connect");
        codeFrame = new Border { Padding = new Thickness(8), CornerRadius = new CornerRadius(8), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = code };
        saveBinds = Navy.Button("Make a game profile", SaveBinds, "Writes your binds with the keys typed under In the game as a control profile, sc_panel, to load in the game", primary: true);
        undoBinds = Navy.Button("Undo typing", () => { pending.Clear(); Rebuild(); }, "Forgets the keys typed under In the game that aren't saved yet");
        var barInside = new DockPanel { LastChildFill = true };
        var barButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { saveBinds, undoBinds } };
        DockPanel.SetDock(barButtons, Dock.Right);
        barInside.Children.Add(barButtons);
        barInside.Children.Add(pendingStatus);
        pendingBar = new Border { Padding = new Thickness(14, 8), Margin = new Thickness(0, 0, 0, 12), CornerRadius = new CornerRadius(8), Background = Brush.Parse("#1AF2B94B"), BorderBrush = Brush.Parse("#66F2B94B"), BorderThickness = new Thickness(1), Child = barInside, IsVisible = false };

        pages[PhonePage] = PhoneView();
        pages[ButtonsPage] = ButtonsView();
        pages[KeybindsPage] = KeybindsView();
        pages[ShipsPage] = ShipsView();
        pages[ActivityPage] = ActivityView();

        var body = new DockPanel();
        var top = TopBar();
        DockPanel.SetDock(top, Dock.Top);
        body.Children.Add(top);
        var bottom = BottomBar();
        DockPanel.SetDock(bottom, Dock.Bottom);
        body.Children.Add(bottom);
        var side = SideMenu();
        DockPanel.SetDock(side, Dock.Left);
        body.Children.Add(side);
        page.Margin = new Thickness(22, 18, 22, 0);
        body.Children.Add(page);
        Compact(page);

        var grip = new Border { Width = 16, Height = 16, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.BottomRightCorner), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        grip.PointerPressed += (_, e) =>
        {
            BeginResizeDrag(WindowEdge.SouthEast, e);
            e.Handled = true;
        };
        // The outline is drawn on top, so the bars' corners don't cover it.
        var face = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Background = Navy.Background, Child = new Avalonia.Controls.Panel { Children = { body, grip } } };
        var outline = new Border { CornerRadius = new CornerRadius(12), BorderBrush = Navy.LineStrong, BorderThickness = new Thickness(1), IsHitTestVisible = false };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                bool full = WindowState is WindowState.Maximized or WindowState.FullScreen;
                face.CornerRadius = outline.CornerRadius = new CornerRadius(full ? 0 : 12);
                outline.IsVisible = !full;
            }
        };
        Content = new Avalonia.Controls.Panel { Children = { face, outline } };

        ShowPage(PhonePage);
        ShowShip();
        ShowFlown();
        Rebuild();
        UpdatePhone();
        Log("Ready.");
        Opened += async (_, _) => await CheckForUpdates();
        Opened += (_, _) =>
        {
            FillScreens();
            if (settings.HudOpen)
                OpenHud();
        };
        Closed += (_, _) => hud?.Close();
        // Logged by the window's timer, so a change before the window opened isn't missed.
        TelemetryState? logged = null;
        void LogTelemetry()
        {
            var state = telemetry.State;
            if (state == logged)
                return;
            // Waiting is where it starts and where it goes between games: only worth saying after being connected.
            if (logged != null || state != TelemetryState.Waiting)
                Log(state switch
                {
                    TelemetryState.Connected => "Telemetry connected: lamps follow the game.",
                    TelemetryState.Refused => "Telemetry: the game refused the passphrase.",
                    TelemetryState.NoPassphrase => "Telemetry: the game has no passphrase yet.",
                    TelemetryState.NoProfile => "Telemetry: the game's profile wasn't found, so its passphrase can't be read.",
                    TelemetryState.Off => "Telemetry off.",
                    _ => "Telemetry: waiting for the game."
                });
            logged = state;
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            UpdatePhone();
            WatchBinds();
            LogTelemetry();
        };
        timer.Start();
        Closed += (_, _) => timer.Stop();

        // For working on the window's looks: SC_PANEL_SNAPSHOT=file.png saves it as a picture and quits;
        // SC_PANEL_SNAPSHOT_SIZE=1180x780 sets the size and SC_PANEL_SNAPSHOT_PAGE=buttons the page first.
        if (Environment.GetEnvironmentVariable("SC_PANEL_SNAPSHOT") is { Length: > 0 } shot)
        {
            if (Environment.GetEnvironmentVariable("SC_PANEL_SNAPSHOT_SIZE")?.Split('x') is [var w, var h] && int.TryParse(w, out int width) && int.TryParse(h, out int height))
                (Width, Height) = (width, height);
            if (Environment.GetEnvironmentVariable("SC_PANEL_SNAPSHOT_PAGE") is { } start && pages.ContainsKey(start))
                ShowPage(start);
            Opened += async (_, _) =>
            {
                await Task.Delay(1500);
                using var picture = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                picture.Render(this);
#pragma warning disable CS0618 // The encoder-options overload needs a codec package for plain PNG.
                picture.Save(shot);
#pragma warning restore CS0618
                Close();
            };
        }
    }

    // ---------------------------------------------------------------- frame

    Control TopBar()
    {
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center, Children = { Logo(24), Navy.Label("SC PANEL", 14, Navy.Text, FontWeight.SemiBold) } };
        brand.Children[1].SetValue(TextBlock.LetterSpacingProperty, 1.5);
        var ship = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 0), Children = { Navy.Label("Ship", 12, Navy.Muted), shipDot, shipText } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(WindowButton("—", () => WindowState = WindowState.Minimized, "Minimise"));
        buttons.Children.Add(WindowButton("□", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, "Maximise"));
        buttons.Children.Add(WindowButton("✕", Close, "Close SC Panel"));
        var phonePill = Navy.Hot(Navy.Pill(phoneDot, phonePillText), () => ShowPage(PhonePage), "The phone link");
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Center, Children = { updatePill, phonePill, buttons } };
        var bar = new DockPanel { Height = 50 };
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        bar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { brand, ship } });
        var frame = new Border { Background = Navy.Sidebar, BorderBrush = Navy.Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 0, 8, 0), Child = bar };
        frame.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                if (e.ClickCount == 2)
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                else
                    BeginMoveDrag(e);
            }
        };
        return frame;
    }

    Control BottomBar()
    {
        static Control Fact(string label, Control value, Control? dot = null)
        {
            var fact = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            if (dot != null)
                fact.Children.Add(dot);
            fact.Children.Add(Navy.Label(label, 11.5, Navy.Muted));
            fact.Children.Add(value);
            return fact;
        }
        lastText.TextTrimming = TextTrimming.CharacterEllipsis;
        lastText.MaxWidth = 420;
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 26, VerticalAlignment = VerticalAlignment.Center, Children = { Fact("Keyboard:", keyboardText, keyboardDot), Fact("Keybinds:", bindsText) } };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { Fact("Last press:", lastText) } };
        var bar = new DockPanel { Height = 34 };
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        bar.Children.Add(left);
        return new Border { Background = Navy.Sidebar, BorderBrush = Navy.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 0, 22, 0), Child = bar };
    }

    Control SideMenu()
    {
        var brand = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 18), Spacing = 10, Children = { Logo(72), Navy.Label("Arno's SC Panel", 15, Navy.Text, FontWeight.SemiBold) } };
        brand.Children[0].HorizontalAlignment = HorizontalAlignment.Center;
        var items = new StackPanel { Spacing = 4, Margin = new Thickness(10, 0) };
        // Line icons on a 24-unit grid: a phone, a button grid, a keyboard, a ship, a chart.
        foreach (var (key, label, about, icon) in new[]
        {
            (PhonePage, "Phone", "Phone connection and configuration", "M8 3h8v18H8zM11 18h2"),
            (ButtonsPage, "Buttons", "Mobile control button editor", "M4 4h16v16H4zM4 9.3h16M4 14.7h16M9.3 4v16M14.7 4v16"),
            (KeybindsPage, "Keybinds", "Keyboard bindings and mappings", "M3 6h18v12H3zM6.5 9.5h1M10 9.5h1M13.5 9.5h1M17 9.5h1M6.5 12.5h1M10 12.5h1M13.5 12.5h1M17 12.5h1M8 15.5h8"),
            (ShipsPage, "Ships", "Ship selection and profiles", "M14 4.5c2.5-1 4.5-1 5.5-0.5 0.5 1 0.5 3-0.5 5.5l-6 6-4.5-4.5zM9 10.5l-3.5 0.5-1.5 1.5 3 1M13 14.5l-0.5 3.5-1.5 1.5-1-3M7 17l-2.5 2.5M15 9a1 1 0 1 0 0.01 0"),
            (ActivityPage, "Activity", "Input history and live events", "M4 4h16v16H4zM7 15l3-4 3 2 4-5")
        })
        {
            var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(icon), Stroke = Navy.Text2, StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Width = 24, Height = 24, Stretch = Stretch.None };
            var tile = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Child = new Viewbox { Width = 18, Height = 18, Child = path } };
            var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { Navy.Label(label, 14, Navy.Text, FontWeight.SemiBold), new TextBlock { Text = about, FontSize = 11.5, Foreground = Navy.Text2, TextTrimming = TextTrimming.CharacterEllipsis } } };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { tile, words } };
            var item = Navy.Hot(new Border { Padding = new Thickness(8, 6), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Child = row }, () => ShowPage(key));
            navigation.Add((key, tile, path));
            items.Children.Add(item);
        }

        var check = new Switch(settings.CheckUpdates, "Asks GitHub for the newest version number at start; nothing about you is sent.");
        check.Changed += on =>
        {
            settings.CheckUpdates = on;
            settings.Save();
        };
        var foot = new StackPanel
        {
            Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, Children = { check, Navy.Label("Check for updates", 11.5, Navy.Text2) } },
                new TextBlock { Text = "v" + Version, FontSize = 12, Foreground = Navy.Muted, HorizontalAlignment = HorizontalAlignment.Center }
            }
        };
        var side = new DockPanel { Width = 270 };
        DockPanel.SetDock(brand, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        side.Children.Add(brand);
        side.Children.Add(foot);
        side.Children.Add(items);
        return new Border { Background = Navy.Sidebar, BorderBrush = Navy.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = side };
    }

    static string Version => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>Asks once, at start, whether a newer version is out, and if so shows it in the top bar.</summary>
    async Task CheckForUpdates()
    {
        if (!settings.CheckUpdates || await UpdateCheck.Run(Version) is not { } update)
            return;
        var pill = Navy.Pill(Navy.Dot(Navy.Accent), Navy.Label($"Update to v{update.Version}", 12, Navy.Accent, FontWeight.SemiBold));
        pill.BorderBrush = Navy.AccentRim;
        pill.Background = Navy.AccentSoft;
        updatePill.Child = Navy.Hot(pill, () => _ = Launcher.LaunchUriAsync(new Uri(update.Page)), "Open the download page");
        updatePill.IsVisible = true;
        Log($"Version {update.Version} is out: {update.Page}");
    }

    void ShowPage(string key)
    {
        page.Child = pages[key];
        // The chosen page's tile glows in the accent; the others sit on the surface.
        foreach (var (item, tile, icon) in navigation)
        {
            bool on = item == key;
            tile.Background = on ? Brush.Parse("#2635E3F0") : Navy.Surface2;
            tile.BorderBrush = on ? Navy.AccentRim : Navy.Line;
            icon.Stroke = on ? Navy.Accent : Navy.Text2;
        }
    }

    static Image Logo(double size)
    {
        var image = new Image { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        if (Navy.LogoFile is { } file)
            image.Source = new Bitmap(file);
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        return image;
    }

    static Border WindowButton(string glyph, Action act, string tip) =>
        Navy.Hot(new Border { Width = 34, Height = 30, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Child = new TextBlock { Text = glyph, FontSize = 13, Foreground = Navy.Text2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }, act, tip);

    // Smaller text and controls inside the pages, as in the A2 toolkit's settings.
    static void Compact(Control area)
    {
        area.Styles.Add(new Avalonia.Styling.Style(x => x.OfType<TextBox>())
        {
            Setters =
            {
                new Avalonia.Styling.Setter(MinHeightProperty, 28.0), new Avalonia.Styling.Setter(TemplatedControl.PaddingProperty, new Thickness(8, 4)),
                new Avalonia.Styling.Setter(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center),
                new Avalonia.Styling.Setter(TemplatedControl.FontSizeProperty, 12.5), new Avalonia.Styling.Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(4)),
                new Avalonia.Styling.Setter(TemplatedControl.BackgroundProperty, Navy.Surface1), new Avalonia.Styling.Setter(TemplatedControl.BorderBrushProperty, Navy.LineStrong)
            }
        });
    }

    static ScrollViewer Scrolled(Control content) => new() { Content = new Border { Padding = new Thickness(0, 0, 10, 18), Child = content } };

    // ---------------------------------------------------------------- pages

    Control PhoneView()
    {
        var head = new DockPanel();
        DockPanel.SetDock(phoneSwitch, Dock.Right);
        head.Children.Add(phoneSwitch);
        head.Children.Add(Navy.Label("Open the panel to phones on this network", 13, Navy.Text));
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8, Children = { firewall, newLink, forget } };
        var linkSide = new StackPanel { Spacing = 10, Children = { phoneStatus, link, buttons } };
        var linkRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 18 };
        linkRow.Children.Add(codeFrame);
        Grid.SetColumn(linkSide, 1);
        linkRow.Children.Add(linkSide);
        var connect = Navy.Card("Connect a phone", head, linkRow,
            Navy.Note("Scan the code with a phone on the same Wi-Fi, or open the SC Panel phone app, which finds this PC by itself and asks here before it connects. A press on the phone presses the key on this PC, in whatever window is in front. The link isn't encrypted, so use it on your home network."));

        var keyboard = new TextBlock { Text = presser.Keyboard.Description, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = presser.Keyboard.Works ? Navy.Success : Navy.Danger };
        var game = Navy.Card("Game", shipCardText, keyboard,
            Navy.Button("Put all lamps out", () => { phone.ClearLamps(); Log("Lamps put out."); }, "For when the phone's lamps no longer match the ship"),
            Navy.Note("The ship shows within a minute of sitting in its pilot seat, from the game's log. Without the game's telemetry, lamps light on the phone as you press toggles; toggles with on and off keys always match what they sent."));

        var useTelemetry = new Switch(settings.Telemetry, "Read the lamps from the game's telemetry");
        useTelemetry.Changed += on =>
        {
            settings.Telemetry = on;
            settings.Save();
            telemetry.Retry();
        };
        var modePages = new Switch(settings.ModePages, "Open the Flight, Combat or Mining & Salvage page when the seat's mode changes in the game");
        modePages.Changed += on =>
        {
            settings.ModePages = on;
            settings.Save();
        };
        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { modePages, Navy.Label("Switch the phone's page with the seat's mode (flight, combat, mining, salvage)", 12.5, Navy.Text2) } };
        var holograms = new Switch(settings.Holograms, "Draw the ship you're in from the RSI website's Holoviewer model, downloaded once per ship (a few MB)");
        holograms.Changed += on =>
        {
            settings.Holograms = on;
            settings.Save();
        };
        var hologramRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { holograms, Navy.Label("HUD hologram from the ship's RSI Holoviewer model", 12.5, Navy.Text2) } };
        var telemetryHead = new DockPanel();
        DockPanel.SetDock(useTelemetry, Dock.Right);
        telemetryHead.Children.Add(useTelemetry);
        telemetryHead.Children.Add(Navy.Label("Light the phone's lamps from the game", 13, Navy.Text));
        var passphrase = new TextBox { Text = settings.TelemetryPassphrase, PasswordChar = '•', PlaceholderText = "Read from the game", Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        void UsePassphrase()
        {
            string text = passphrase.Text?.Trim() ?? "";
            if (text.Length > 0 && Telemetry.Clean(text) == null)
            {
                Log("That passphrase can't be right: the game's are up to 128 plain characters.");
                return;
            }
            settings.TelemetryPassphrase = text;
            settings.Save();
            telemetry.Retry();
            Log(text.Length > 0 ? "Telemetry passphrase set." : "Telemetry passphrase: read from the game.");
        }
        passphrase.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                UsePassphrase();
        };
        var passphraseRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { passphrase, Navy.Button("Use", UsePassphrase, "Leave the box empty to read the passphrase from the game's profile") } };
        hudButton = Navy.Button(hud != null ? "Close HUD" : "Open HUD", () => { if (hud != null) CloseHud(); else OpenHud(); }, "The game's readouts in a window of their own");
        hudScreen.SelectionChanged += (_, _) =>
        {
            if (hudScreen.SelectedItem is ComboBoxItem { Tag: string corner } && corner != settings.HudScreen)
            {
                settings.HudScreen = corner;
                settings.Save();
                if (hud != null)
                {
                    CloseHud();
                    OpenHud();
                }
            }
        };
        hudMinimise = Navy.Button("Minimise", () =>
        {
            if (hud == null)
                return;
            if (hud.WindowState == WindowState.Minimized)
                hud.Restore(settings.HudFullScreen);
            else
                hud.Minimise();
        }, "Minimise the HUD, or bring it back");
        hudMinimise.IsVisible = false;
        var hudFull = new Switch(settings.HudFullScreen, "Fill the whole monitor");
        hudFull.Changed += on =>
        {
            settings.HudFullScreen = on;
            settings.Save();
            hud?.FullScreen(on);
        };
        var hudRow = new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = 12, LineSpacing = 8,
            Children = { hudButton, hudMinimise, hudScreen, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { hudFull, Navy.Label("Full screen", 12.5, Navy.Text2) } } }
        };
        var telemetryCard = Navy.Card("Game telemetry", telemetryHead, telemetryStatus, passphraseRow, modeRow, hologramRow,
            Navy.Label("HUD on another monitor", 13, Navy.Text), hudRow,
            Navy.Note("The HUD shows flight, ship, quantum travel, the warning panel, power, your vitals and the tracked contract, from the game's telemetry. It opens without taking the game's focus. Double-click it or press F11 for full screen; Escape leaves full screen."),
            Navy.Note("Star Citizen reports what the ship's switches are (power, engines, shields, weapons, gear, decoupled, gimbal lock, lights, night vision, door locks) to programs on this PC. The phone also shows the ship's mode, warnings, speed, fuel, shields and hull over its buttons. Turn it on in the game: Options, Comms, FOIP, VR & Head Tracking, Game Telemetry, and make a passphrase there. The panel reads the passphrase from the game's profile by itself. Lamps the game doesn't report work as before. The panel only reads; presses still go through the keyboard, and nothing leaves this PC."),
            Navy.Note("Arno's SC Panel is an independent, unofficial project, not made or endorsed by Cloud Imperium Games."));

        return Scrolled(new StackPanel { Spacing = 12, Children = { Navy.Title("Phone", "Your phone as a control panel for Star Citizen, over your home Wi-Fi."), connect, game, telemetryCard } });
    }

    Control ButtonsView()
    {
        var tabsFrame = new Border { CornerRadius = new CornerRadius(8), BorderBrush = Navy.Line, BorderThickness = new Thickness(1), Background = Navy.Background, Padding = new Thickness(2), Margin = new Thickness(0, 0, 0, 12), Child = tabs };
        var card = new Border { Padding = new Thickness(16, 12, 16, 14), CornerRadius = new CornerRadius(8), Background = Navy.Surface2, BorderBrush = Navy.Line, BorderThickness = new Thickness(1), Child = new StackPanel { Spacing = 10, Children = { tabHead, table } } };
        var note = Navy.Note("In the game: the game's own bind, changed through a control profile you load in the game. Panel only: a key the phone presses instead, without changing the game, for when the game's bind is a mouse button or stick. Keys look like n, lalt+n, f6, np_5 or rctrl+up; clear the box for unbound. Test presses a button's keys 3 seconds after the click, so you can switch to the game first.");
        note.Margin = new Thickness(0, 12, 0, 0);
        var top = new StackPanel { Children = { Navy.Title("Buttons", "Every button on the phone, the keys it presses, and where they come from."), pendingBar, tabsFrame } };
        var view = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        view.Children.Add(top);
        view.Children.Add(Scrolled(new StackPanel { Children = { card, note } }));
        return view;
    }

    Control KeybindsView()
    {
        var file = Navy.Card("The game's keybinds", bindsStatus, new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8,
            Children = { Navy.Button("Read again", () => { bindings.Load(); Rebuild(); }, "After changing binds in the game"), Navy.Button("Choose file…", PickFile, "The game's actionmaps.xml, under user/client/0/Profiles/default") }
        });
        var profile = Navy.Card("Changing them",
            Navy.Note($"Keys typed under In the game, on the Buttons page, go into a control profile, {GameBinds.Profile}, with the rest of your binds. Load it in the game: Options, Keybindings, Control Profiles, {GameBinds.Profile}. The game then keeps them; the keys here update once it has saved them."),
            Navy.Note($"To undo, load {GameBinds.Before} there instead: your binds as they were before the panel's first profile."),
            Navy.Note("The panel warns when a key is already used by something else in the same group of the game's controls. Keys the game's own defaults share on purpose, like a tap and a hold of N, don't count."));
        return Scrolled(new StackPanel { Spacing = 12, Children = { Navy.Title("Keybinds", "Where the keys come from, and how the panel changes the game's own."), file, profile } });
    }

    Control ShipsView() => Scrolled(new StackPanel
    {
        Spacing = 12,
        Children =
        {
            Navy.Title("Ships", "Ships you sat in as pilot, your own or not, from the game's logs."),
            Navy.Card("Ships you've flown", flown, Navy.Note("A mining or salvage ship opens the Mining & Salvage page on the phone when you sit in it. Importing your RSI hangar comes later."))
        }
    });

    Control ActivityView() => Scrolled(new StackPanel { Spacing = 12, Children = { Navy.Title("Activity", "What the phones pressed and what the panel did, newest first. Also kept in panel.log."), Navy.Card(null, log) } });

    // ---------------------------------------------------------------- state

    void Log(string text)
    {
        lines.Enqueue($"{DateTime.Now:HH:mm:ss}  {text}");
        // Also kept in panel.log, to look back at what happened.
        try
        {
            File.AppendAllText(Path.Combine(Settings.Folder, "panel.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\n");
        }
        catch (IOException)
        {
        }
        while (lines.Count > LogLines)
            lines.Dequeue();
        log.Text = string.Join("\n", lines.Reverse());
    }

    void ShowShip()
    {
        var now = ships.Current;
        shipText.Text = ships.Log == null ? "Game log not found" : now?.Name ?? "Not in a pilot seat";
        shipText.Foreground = now != null ? Navy.Text : Navy.Text2;
        shipDot.Fill = now != null ? Navy.Success : Navy.Muted;
        shipCardText.Text = ships.Log == null ? "The game's Game.log wasn't found, so the ship isn't known." : now == null ? "Ship: none (not in a pilot seat)." : $"Ship: {now.Name}";
    }

    void ShowFlown()
    {
        flown.Children.Clear();
        var known = ships.Known;
        if (known.Count == 0)
        {
            flown.Children.Add(Navy.Note("None yet. Ships show here once you've flown them, read from the game's saved logs."));
            return;
        }

        string? now = ships.Current?.Code;
        foreach (var ship in known)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,90"), ColumnSpacing = 12 };
            row.Children.Add(Navy.Label(ship.Name, 13, ship.Code == now ? Navy.Accent : Navy.Text, ship.Code == now ? FontWeight.SemiBold : FontWeight.Normal));
            var when = Navy.Label(ship.Code == now ? "flying now" : ship.LastFlown.ToLocalTime().ToString("d MMM yyyy"), 12, Navy.Text2);
            Grid.SetColumn(when, 1);
            row.Children.Add(when);
            var sessions = Navy.Label(ship.Sessions > 1 ? $"{ship.Sessions} sessions" : "", 12, Navy.Muted);
            sessions.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(sessions, 2);
            row.Children.Add(sessions);
            flown.Children.Add(new Border { Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(6), Background = Navy.Surface1, BorderBrush = Navy.Line, BorderThickness = new Thickness(1), Child = row });
        }
    }

    /// <summary>Lists the monitors to put the HUD on, the one chosen before first, else one that isn't this window's.</summary>
    void FillScreens()
    {
        var all = Screens.All;
        var items = all.Select((screen, i) => new ComboBoxItem
        {
            Content = $"Monitor {i + 1}: {screen.Bounds.Width} × {screen.Bounds.Height}{(screen.IsPrimary ? " (main)" : "")}",
            Tag = $"{screen.Bounds.X},{screen.Bounds.Y}"
        }).ToList();
        hudScreen.ItemsSource = items;
        var here = Screens.ScreenFromWindow(this);
        var chosen = items.FirstOrDefault(item => (string)item.Tag! == settings.HudScreen)
            ?? items.FirstOrDefault(item => here == null || (string)item.Tag! != $"{here.Bounds.X},{here.Bounds.Y}")
            ?? items.FirstOrDefault();
        hudScreen.SelectedItem = chosen;
        hudScreen.IsVisible = items.Count > 1;
    }

    void OpenHud()
    {
        if (hud != null)
            return;
        var screen = Screens.All.FirstOrDefault(s => $"{s.Bounds.X},{s.Bounds.Y}" == (hudScreen.SelectedItem as ComboBoxItem)?.Tag as string);
        hud = new HudWindow(telemetry, shipModels ??= new ShipModels(settings, Version));
        hud.Closed += (_, _) =>
        {
            hud = null;
            if (hudButton?.Child is TextBlock closedText)
                closedText.Text = "Open HUD";
            // Closed by hand, not by the panel quitting: it stays closed next start.
            if (IsVisible)
            {
                settings.HudOpen = false;
                settings.Save();
            }
        };
        hud.ShowOn(screen, settings.HudFullScreen);
        if (hudButton?.Child is TextBlock text)
            text.Text = "Close HUD";
        settings.HudOpen = true;
        settings.Save();
        Log("HUD opened.");
    }

    void CloseHud() => hud?.Close();

    void UpdatePhone()
    {
        if (hudMinimise != null)
        {
            hudMinimise.IsVisible = hud != null;
            if (hudMinimise.Child is TextBlock minimiseText)
                minimiseText.Text = hud?.WindowState == WindowState.Minimized ? "Show HUD" : "Minimise";
        }
        telemetryStatus.Text = telemetry.Describe();
        telemetryStatus.Foreground = telemetry.State switch { TelemetryState.Connected => Navy.Success, TelemetryState.Refused => Navy.Danger, TelemetryState.Off => Navy.Text2, _ => Navy.Warning };
        string? url = phone.Link;
        if (code.Tag as string != url)
        {
            code.Source = phone.Code();
            code.Tag = url;
        }
        codeFrame.IsVisible = link.IsVisible = url != null;
        link.Text = url;
        phoneSwitch.IsOn = phone.Running;
        newLink.IsVisible = phone.Running;
        forget.IsVisible = settings.Phones.Count > 0;
        firewall.IsVisible = phone.Running && url != null && firewallName != null;
        phoneStatus.Text = phone.Problem ?? (!phone.Running ? "Off. Switch it on to use your phone." : url == null ? "No network found."
            : firewallNote ?? (phone.PhoneConnected ? "On. A phone is connected." : firewallName != null ? $"On. {firewallName} is running: if the phone can't open the page, allow it below." : "On. Waiting for a phone."));
        phonePillText.Text = phone.Problem != null ? "Phone: problem" : !phone.Running ? "Phone off" : phone.PhoneConnected ? "Phone connected" : "Waiting for a phone";
        phoneDot.Fill = phone.Problem != null ? Navy.Danger : !phone.Running ? Navy.Muted : phone.PhoneConnected ? Navy.Success : Navy.Warning;
        keyboardText.Text = presser.Keyboard.Works ? "ready" : "not working";
        keyboardDot.Fill = presser.Keyboard.Works ? Navy.Success : Navy.Danger;
    }

    // ---------------------------------------------------------------- buttons and keys

    void Rebuild()
    {
        bindsStatus.Text = bindings.Problem ?? $"{bindings.GameCount} binds changed from the defaults, read from {bindings.File}, and the {GameBinds.Profile} profile when there is one. Everything else uses the game's default.";
        bindsText.Text = bindings.Problem != null ? "defaults only" : $"{bindings.GameCount} changed in the game";

        // One segmented bar: the phone's pages, then the on and off actions.
        tabs.Children.Clear();
        var all = Catalog.Pages.Select(p => (p.Id, p.Name)).Append((SwitchesTab, "On / Off")).ToList();
        tabs.Columns = all.Count;
        foreach (var (id, name) in all)
        {
            bool on = id == tab;
            var label = new TextBlock { Text = name, FontSize = 13, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal, Foreground = on ? Navy.Background : Navy.Text2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            tabs.Children.Add(Navy.Hot(new Border { Height = 34, Margin = new Thickness(2), CornerRadius = new CornerRadius(6), Background = on ? Navy.Accent : Brushes.Transparent, Child = label }, () =>
            {
                tab = id;
                Rebuild();
            }));
        }

        table.Children.Clear();
        clashChecks.Clear();
        if (tab == SwitchesTab)
        {
            tabHead.Content = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    Navy.Note("The game's separate on and off actions behind the toggles, unbound unless you bind them. Once a toggle's on and off both have keys, its phone button presses the one its lamp asks for, so a lamp that's out always turns that thing on, whatever state the ship was in. Spare keys fills the unbound ones with Right Ctrl and a numpad or F key, which nothing in the game uses."),
                    Navy.Button("Spare keys for the unbound ones", SpareKeys, "Types them in under In the game; then Make a game profile keeps them")
                }
            };
            table.Children.Add(Header());
            foreach (var action in Catalog.Switches)
                table.Children.Add(Row(action));
        }
        else
        {
            var shown = Catalog.Pages.First(p => p.Id == tab);
            var onPhone = new Switch(!settings.HiddenPages.Contains(shown.Id), "Show or hide this page on the phone");
            onPhone.Changed += on =>
            {
                settings.HiddenPages.Remove(shown.Id);
                if (!on)
                    settings.HiddenPages.Add(shown.Id);
                settings.Save();
            };
            var head = new DockPanel();
            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { Navy.Label("On the phone", 12.5, Navy.Text2), onPhone } };
            DockPanel.SetDock(right, Dock.Right);
            head.Children.Add(right);
            head.Children.Add(Navy.Label(shown.Name, 14, Navy.Text, FontWeight.SemiBold));
            tabHead.Content = head;
            if (shown.Id == Catalog.Custom)
            {
                table.Children.Add(Navy.Note(settings.Custom.Count == 0 ? "Your own page, empty for now. Choose its buttons on the phone: open Custom and tap EDIT."
                    : "Your own page, chosen on the phone (Custom, then EDIT). Its buttons and their keys are on their own pages here."));
                foreach (var id in settings.Custom)
                    if (Catalog.Find(id) is { } action)
                        table.Children.Add(Navy.Label($"·  {action.Label}", 13, Navy.Text));
            }
            else
            {
                table.Children.Add(Header());
                foreach (var action in Catalog.Actions.Where(a => a.Page == shown.Id))
                    table.Children.Add(Row(action));
            }
        }

        CheckClashes();
    }

    static readonly string Columns = "180,*,100,112,100,64";

    static Control Header()
    {
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(0, 4, 0, 4) };
        foreach (var (text, column) in new[] { ("Button", 0), ("Presses", 1), ("From", 2), ("In the game", 3), ("Panel only", 4) })
        {
            var cell = Navy.Label(text.ToUpperInvariant(), 10.5, Navy.Muted, FontWeight.SemiBold);
            cell.LetterSpacing = 1;
            Grid.SetColumn(cell, column);
            header.Children.Add(cell);
        }
        return new StackPanel { Children = { header, new Border { Height = 1, Background = Navy.Line, Margin = new Thickness(0, 0, 0, 4) } } };
    }

    /// <summary>A "map/action" bind as it will be: typed and not saved yet, else the game's.</summary>
    string Current(string name) => pending.TryGetValue(name, out var typed) ? typed : bindings.InGame(name);

    void CheckClashes()
    {
        foreach (var check in clashChecks)
            check();
        int waiting = pending.Count;
        if (waiting > 0)
            pendingStatus.Text = $"{waiting} game {(waiting == 1 ? "bind" : "binds")} typed in, not saved yet.";
        pendingBar.IsVisible = waiting > 0 || pendingStatus.Text?.StartsWith("Now load", StringComparison.Ordinal) == true;
        saveBinds.IsVisible = undoBinds.IsVisible = waiting > 0;
        saveBinds.IsEnabled = bindings.File != null;
    }

    static string Describe(string action) => Catalog.Actions.Concat(Catalog.Switches).FirstOrDefault(a => a.Id == action)?.Label ?? action;

    static string From(Source source) => source switch { Source.Game => "from the game", Source.Panel => "set here", _ => "default" };

    Control Row(GameAction action)
    {
        var bound = bindings.For(action);
        string kind = action.Kind switch { Kind.Hold => "hold", Kind.Toggle => "toggle", _ => "tap" } + (action.Guarded ? " · covered" : "");
        var keys = Navy.Label(bound.Text, 13, bound.Usable ? Navy.Text : Navy.Warning, FontWeight.SemiBold);
        var source = Navy.Label(From(bound.Source), 11.5, bound.Source == Source.Default ? Navy.Muted : Navy.Accent);
        var field = new TextBox { Text = bindings.Overrides.GetValueOrDefault(action.Id, ""), PlaceholderText = "none", Width = 92, HorizontalAlignment = HorizontalAlignment.Left };
        void Commit()
        {
            string text = field.Text?.Trim().ToLowerInvariant() ?? "";
            if (text.Length > 0 && Keys.Parse(text) == null)
            {
                field.BorderBrush = Navy.Danger;
                ToolTip.SetTip(field, "Not a key name the game uses. Examples: n, lalt+n, f6, np_5, rctrl+up");
                return;
            }

            field.ClearValue(TextBox.BorderBrushProperty);
            ToolTip.SetTip(field, null);
            if (text == bindings.Overrides.GetValueOrDefault(action.Id, ""))
                return;
            if (text.Length == 0)
                bindings.Overrides.Remove(action.Id);
            else
                bindings.Overrides[action.Id] = text;
            settings.Save();
            var now = bindings.For(action);
            keys.Text = now.Text;
            keys.Foreground = now.Usable ? Navy.Text : Navy.Warning;
            source.Text = From(now.Source);
            source.Foreground = now.Source == Source.Default ? Navy.Muted : Navy.Accent;
        }
        field.LostFocus += (_, _) => Commit();
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                Commit();
        };
        var test = Navy.Button("Test", () => Test(action), "Presses its keys 3 seconds after the click");
        test.Padding = new Thickness(12, 3);

        string name = action.Map + "/" + action.Id;
        string Shown(string bind) => bind.Trim();
        var inGame = new TextBox { Text = Shown(Current(name)), PlaceholderText = "unbound", Width = 104, HorizontalAlignment = HorizontalAlignment.Left };
        var clash = new TextBlock { FontSize = 11.5, Foreground = Navy.Warning, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(180, 0, 0, 4) };
        void Mark()
        {
            bool typed = pending.ContainsKey(name);
            if (typed)
                inGame.BorderBrush = Navy.Warning;
            else
                inGame.ClearValue(TextBox.BorderBrushProperty);
            string now = Shown(bindings.InGame(name));
            ToolTip.SetTip(inGame, typed ? $"Typed in, not saved yet. In the game now: {(now.Length > 0 ? now : "unbound")}" : null);
        }
        Mark();
        clashChecks.Add(() =>
        {
            var others = GameBinds.Clashes(action.Map, action.Id, Current(name), Current).Select(Describe).ToList();
            clash.Text = others.Count == 0 ? "" : $"⚠  {Shown(Current(name))} is also bound to {string.Join(", ", others)} in the game's {action.Map} group.";
            clash.IsVisible = others.Count > 0;
        });
        void CommitGame()
        {
            string text = inGame.Text?.Trim().ToLowerInvariant() ?? "";
            string was = bindings.InGame(name);
            if (GameBinds.Normal(text) == GameBinds.Normal(was))
                pending.Remove(name);
            else if (text.Length > 0 && Keys.Parse(text) == null)
            {
                inGame.BorderBrush = Navy.Danger;
                ToolTip.SetTip(inGame, "Not a key name the game uses. Examples: n, lalt+n, f6, np_5, rctrl+up");
                return;
            }
            else
                pending[name] = text.Length == 0 ? " " : GameBinds.Normal(text);
            Mark();
            CheckClashes();
        }
        inGame.LostFocus += (_, _) => CommitGame();
        inGame.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                CommitGame();
        };

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(0, 2) };
        void Put(Control control, int column)
        {
            Grid.SetColumn(control, column);
            row.Children.Add(control);
        }
        Put(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Navy.Label(action.Label, 13, Navy.Text), Navy.Label(kind, 10.5, action.Guarded ? Navy.Danger : Navy.Muted) } }, 0);
        Put(keys, 1);
        Put(source, 2);
        Put(inGame, 3);
        Put(field, 4);
        Put(test, 5);
        return new StackPanel { Children = { row, clash } };
    }

    async void Test(GameAction action)
    {
        var bound = bindings.For(action);
        if (!bound.Usable)
        {
            Log($"{action.Label}: no keyboard key to press.");
            return;
        }

        Log($"{action.Label}: pressing in 3 seconds…");
        await Task.Delay(3000);
        if (action.Kind == Kind.Hold)
        {
            // A held test lasts two seconds, long enough for the game's hold-to-use actions.
            await presser.Hold("test:" + action.Id, action.Label, bound.Keys!);
            await Task.Delay(1200);
            await presser.Hold("test:" + action.Id, action.Label, bound.Keys!);
            await Task.Delay(800);
            presser.Release("test:" + action.Id);
        }
        else
            await presser.Tap(action.Label, bound.Keys!);
    }

    void SaveBinds()
    {
        if (bindings.File is not { } file || pending.Count == 0)
            return;
        if (GameBinds.WriteProfile(file, pending) is { } problem)
        {
            pendingStatus.Text = problem;
            Log("No profile made: " + problem);
            return;
        }

        Log($"Profile {GameBinds.Profile} made with {pending.Count} new {(pending.Count == 1 ? "bind" : "binds")}. Load it in the game: Options, Keybindings, Control Profiles.");
        pending.Clear();
        pendingStatus.Text = $"Now load {GameBinds.Profile} in the game: Options, Keybindings, Control Profiles. The keys here update once the game saves them.";
        Rebuild();
    }

    /// <summary>Reads the game's binds again when it has saved them, such as after loading a profile.</summary>
    void WatchBinds()
    {
        if (bindings.File is not { } file || !File.Exists(file))
            return;
        var written = File.GetLastWriteTimeUtc(file);
        if (bindsWritten == default)
            bindsWritten = written;
        else if (written != bindsWritten)
        {
            bindsWritten = written;
            bindings.Load();
            Rebuild();
            Log("The game saved its keybinds; read them again.");
        }
    }

    void SpareKeys()
    {
        using var spare = GameBinds.Spare(Current).GetEnumerator();
        int given = 0;
        foreach (var action in Catalog.Switches)
        {
            string name = action.Map + "/" + action.Id;
            if (GameBinds.Normal(Current(name)).Length > 0)
                continue;
            if (!spare.MoveNext())
                break;
            pending[name] = spare.Current;
            given++;
        }

        Log(given == 0 ? "Every on and off action already has a key." : $"{given} spare keys typed in. Click Make a game profile to keep them.");
        Rebuild();
    }

    async void PickFile()
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "The game's actionmaps.xml", AllowMultiple = false, FileTypeFilter = [new FilePickerFileType("Keybinds") { Patterns = ["actionmaps.xml", "*.xml"] }] });
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } file)
            return;
        settings.BindsFile = file;
        settings.Save();
        bindings.Load(file);
        Rebuild();
    }

    async void AllowPhones()
    {
        if (PhoneServer.LocalNetwork() is not { } network)
            return;
        firewall.IsEnabled = false;
        firewallNote = "Waiting for the password dialog…";
        UpdatePhone();
        string? problem = OperatingSystem.IsWindows() ? await WindowsFirewall.Allow(phone.Port) : await LinuxFirewall.Allow(network, phone.Port);
        firewallNote = problem ?? $"On. {firewallName} now lets phones on {network} reach port {phone.Port}.";
        firewall.IsEnabled = true;
        UpdatePhone();
    }
}
