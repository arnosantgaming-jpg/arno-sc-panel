using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace ArnoSc.Panel;

/// <summary>The PC side: the phone link and its code, the keyboard, where the binds come from,
/// every button with its keys and a test press, and a log of what the phones pressed.</summary>
public sealed class MainWindow : Window
{
    const int LogLines = 60;
    readonly Settings settings;
    readonly Bindings bindings;
    readonly Presser presser;
    readonly PhoneBoard phone;
    readonly Image code = new() { Width = 200, Height = 200, HorizontalAlignment = HorizontalAlignment.Left };
    readonly SelectableTextBlock link = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text2 };
    readonly TextBlock phoneStatus = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text };
    readonly TextBlock bindsStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text2 };
    readonly TextBlock log = new() { FontSize = 12, FontFamily = new FontFamily("monospace"), Foreground = Navy.Text2, TextWrapping = TextWrapping.Wrap };
    readonly StackPanel buttons = new() { Spacing = 4 };
    readonly TextBlock pendingStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Warning };
    readonly Button saveBinds, undoBinds;
    DateTime bindsWritten;
    // Game binds typed in but not yet written, by "map/action"; and each row's clash check, run again after any change.
    readonly Dictionary<string, string> pending = new();
    readonly List<Action> clashChecks = new();
    readonly Queue<string> lines = new();
    readonly Button firewall, newLink, forget;
    readonly string? firewallName = OperatingSystem.IsWindows() ? "Windows Firewall" : LinuxFirewall.Running;
    string? firewallNote;

    public MainWindow(Settings settings, Bindings bindings, Presser presser, PhoneBoard phone, ShipWatch ships)
    {
        this.settings = settings;
        this.bindings = bindings;
        this.presser = presser;
        this.phone = phone;
        Title = "Arno's SC Panel";
        Icon = Navy.AppIcon;
        Width = 1100;
        Height = 760;
        MinWidth = 760;
        Background = Navy.Background;

        presser.Pressed += text => Dispatcher.UIThread.Post(() => Log(text));
        var ship = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Navy.Text };
        void ShowShip(Ship? now) => ship.Text = ships.Log == null ? "The game's Game.log wasn't found, so the ship isn't known." : now == null ? "Ship: none (not in a pilot seat)." : $"Ship: {now.Name}";
        ShowShip(ships.Current);
        ships.Changed += now => Dispatcher.UIThread.Post(() =>
        {
            ShowShip(now);
            Log(now == null ? "Left the pilot seat." : $"Flying the {now.Name}.");
        });
        phone.PairAsked = (device, wait, answer) => new PairWindow(device, wait, answer).Show();

        var toggle = new CheckBox { Content = new TextBlock { Text = "Open the panel to phones on this network", Foreground = Navy.Text }, IsChecked = phone.Running };
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (toggle.IsChecked == true)
                phone.Start();
            else
                phone.Stop();
            settings.PhoneOn = phone.Running;
            settings.Save();
            UpdatePhone();
        };
        firewall = Navy.Button("Allow phones through the firewall", AllowPhones, "Asks for your password, then opens this one port to your home network only");
        newLink = Navy.Button("Make a new link", () => { phone.NewLink(); UpdatePhone(); }, "The old link and any phone using it stop working");
        forget = Navy.Button("Forget remembered phones", () => { phone.ForgetPhones(); UpdatePhone(); }, "They'll need Allow on the PC again to connect");

        var phoneCard = Navy.Card("Phone", toggle, phoneStatus, code, link, firewall, newLink, forget,
            Navy.Note("Scan the code with a phone on the same Wi-Fi, or open the SC Panel phone app, which finds this PC by itself and asks here before it connects. A press on the phone presses the key on this PC, in whatever window is in front. The link isn't encrypted, so use it on your home network."));
        var keyboardCard = Navy.Card("Game", ship, new TextBlock { Text = presser.Keyboard.Description, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = presser.Keyboard.Works ? Navy.Success : Navy.Danger },
            Navy.Note("The ship shows within a minute of sitting in its pilot seat, from the game's log. Test presses a button's keys 3 seconds after the click, so you can switch to the game first."),
            Navy.Button("Put all lamps out", () => { phone.ClearLamps(); Log("Lamps put out."); }, "For when the phone's lamps no longer match the ship"));
        saveBinds = Navy.Button("Make a game profile", SaveBinds, "Writes your binds with the keys typed under In the game as a control profile, sc_panel, to load in the game");
        undoBinds = Navy.Button("Undo typing", () => { pending.Clear(); Rebuild(); }, "Forgets the keys typed under In the game that aren't saved yet");
        var bindsCard = Navy.Card("Keybinds", bindsStatus, new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8,
            Children = { Navy.Button("Read again", () => { bindings.Load(); Rebuild(); }, "After changing binds in the game"), Navy.Button("Choose file…", PickFile, "The game's actionmaps.xml, under user/client/0/Profiles/default") }
        }, pendingStatus, new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8,
            Children = { saveBinds, undoBinds }
        }, Navy.Note($"Keys typed under In the game go into a control profile, {GameBinds.Profile}, with the rest of your binds. Load it in the game: Options, Keybindings, Control Profiles, {GameBinds.Profile}. To undo, load {GameBinds.Before} there instead: your binds as they were before the first profile. The keys here update once the game has saved them."));
        var logCard = Navy.Card("Pressed", log);
        var flown = new TextBlock { FontSize = 12.5, Foreground = Navy.Text2, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
        void ShowFlown()
        {
            var known = ships.Known;
            flown.Text = known.Count == 0 ? "None yet. Ships show here once you've flown them, read from the game's saved logs."
                : string.Join("\n", known.Select(k => $"{k.Name}  ·  {k.LastFlown.ToLocalTime():d MMM yyyy}{(k.Sessions > 1 ? $"  ·  {k.Sessions} sessions" : "")}"));
        }
        ShowFlown();
        ships.Flown += ShowFlown;
        var flownCard = Navy.Card("Ships you've flown", flown, Navy.Note("From the game's logs: ships you sat in as pilot, your own or not. Importing your RSI hangar comes later."));

        var left = new StackPanel { Spacing = 12, Children = { phoneCard, keyboardCard, flownCard, bindsCard, logCard } };
        var right = Navy.Card("Buttons", Navy.Note("In the game: the game's own bind, changed through a control profile you load in the game. Panel only: a key the phone presses instead, without changing the game, for when the game's bind is a mouse button or stick. Keys look like n, lalt+n, f6, np_5 or rctrl+up; clear the box for unbound. Untick a page to hide it on the phone."), buttons);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("340,*"), Margin = new Thickness(14) };
        grid.Children.Add(new ScrollViewer { Content = left, Margin = new Thickness(0, 0, 12, 0) });
        var scroll = new ScrollViewer { Content = right };
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(scroll);
        Content = grid;

        Rebuild();
        UpdatePhone();
        Log("Ready.");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            UpdatePhone();
            WatchBinds();
        };
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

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
        log.Text = string.Join("\n", lines.Reverse().Take(14));
    }

    void UpdatePhone()
    {
        string? url = phone.Link;
        if (code.Tag as string != url)
        {
            code.Source = phone.Code();
            code.Tag = url;
        }
        code.IsVisible = link.IsVisible = url != null;
        link.Text = url;
        newLink.IsVisible = phone.Running;
        forget.IsVisible = settings.Phones.Count > 0;
        firewall.IsVisible = phone.Running && url != null && firewallName != null;
        phoneStatus.Text = phone.Problem ?? (!phone.Running ? "Off." : url == null ? "No network found."
            : firewallNote ?? (phone.PhoneConnected ? "On. A phone is connected." : firewallName != null ? $"On. {firewallName} is running: if the phone can't open the page, allow it below." : "On. Waiting for a phone."));
    }

    void Rebuild()
    {
        bindsStatus.Text = bindings.Problem ?? $"{bindings.GameCount} binds changed in the game, read from {bindings.File}. Everything else uses the default.";
        buttons.Children.Clear();
        clashChecks.Clear();
        foreach (var page in Catalog.Pages)
        {
            var shown = new CheckBox { IsChecked = !settings.HiddenPages.Contains(page.Id), Content = new TextBlock { Text = page.Name, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Navy.Text }, Margin = new Thickness(0, 10, 0, 2) };
            shown.IsCheckedChanged += (_, _) =>
            {
                settings.HiddenPages.Remove(page.Id);
                if (shown.IsChecked != true)
                    settings.HiddenPages.Add(page.Id);
                settings.Save();
            };
            buttons.Children.Add(shown);
            if (page.Id == Catalog.Custom)
            {
                buttons.Children.Add(Navy.Note(settings.Custom.Count == 0 ? "Your own page, empty for now. Choose its buttons on the phone: open Custom and tap EDIT."
                    : $"Your own page, chosen on the phone (Custom, then EDIT): {string.Join(", ", settings.Custom.Select(id => Catalog.Find(id)?.Label ?? id))}."));
                continue;
            }
            buttons.Children.Add(Header());
            foreach (var action in Catalog.Actions.Where(a => a.Page == page.Id))
                buttons.Children.Add(Row(action));
        }

        buttons.Children.Add(new TextBlock { Text = "On and off", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Navy.Text, Margin = new Thickness(0, 18, 0, 2) });
        buttons.Children.Add(Navy.Note("The game's separate on and off actions behind the toggles, unbound unless you bind them. Once a toggle's on and off both have keys, its phone button presses the one its lamp asks for, so a lamp that's out always turns that thing on, whatever state the ship was in. Spare keys fills the unbound ones with Right Ctrl and a numpad or F key, which nothing in the game uses."));
        buttons.Children.Add(Navy.Button("Spare keys for the unbound ones", SpareKeys, "Types them in under In the game; click Make a game profile to keep them"));
        buttons.Children.Add(Header());
        foreach (var action in Catalog.Switches)
            buttons.Children.Add(Row(action));
        CheckClashes();
    }

    static readonly string Columns = "170,*,90,110,100,60";

    static Grid Header()
    {
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(0, 2, 0, 0) };
        foreach (var (text, column) in new[] { ("Presses", 1), ("From", 2), ("In the game", 3), ("Panel only", 4) })
        {
            var cell = new TextBlock { Text = text, FontSize = 10.5, Foreground = Navy.Muted };
            Grid.SetColumn(cell, column);
            header.Children.Add(cell);
        }
        return header;
    }

    /// <summary>A "map/action" bind as it will be: typed and not saved yet, else the game's.</summary>
    string Current(string name) => pending.TryGetValue(name, out var typed) ? typed : bindings.InGame(name);

    void CheckClashes()
    {
        foreach (var check in clashChecks)
            check();
        int waiting = pending.Count;
        pendingStatus.Text = waiting == 0 ? "" : $"{waiting} game {(waiting == 1 ? "bind" : "binds")} typed in, not saved yet.";
        pendingStatus.IsVisible = waiting > 0;
        saveBinds.IsEnabled = undoBinds.IsEnabled = waiting > 0 && bindings.File != null;
    }

    static string Describe(string action) => Catalog.Actions.Concat(Catalog.Switches).FirstOrDefault(a => a.Id == action)?.Label ?? action;

    Control Row(GameAction action)
    {
        var bound = bindings.For(action);
        string kind = action.Kind switch { Kind.Hold => "hold", Kind.Toggle => "toggle", _ => "tap" } + (action.Guarded ? ", covered" : "");
        var keys = new TextBlock { Text = bound.Text, FontSize = 13, Foreground = bound.Usable ? Navy.Text : Navy.Warning, VerticalAlignment = VerticalAlignment.Center };
        var source = new TextBlock { Text = bound.Source switch { Source.Game => "from the game", Source.Panel => "set here", _ => "default" }, FontSize = 11, Foreground = Navy.Muted, VerticalAlignment = VerticalAlignment.Center };
        var field = new TextBox { Text = bindings.Overrides.GetValueOrDefault(action.Id, ""), PlaceholderText = "none", Width = 90, FontSize = 12, Padding = new Thickness(6, 3), MinHeight = 26 };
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
            source.Text = now.Source switch { Source.Game => "from the game", Source.Panel => "set here", _ => "default" };
        }
        field.LostFocus += (_, _) => Commit();
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                Commit();
        };
        var test = Navy.Button("Test", () => Test(action));
        test.Padding = new Thickness(10, 3);

        string name = action.Map + "/" + action.Id;
        string Shown(string bind) => bind.Trim();
        var inGame = new TextBox { Text = Shown(Current(name)), PlaceholderText = "unbound", Width = 100, FontSize = 12, Padding = new Thickness(6, 3), MinHeight = 26 };
        var clash = new TextBlock { FontSize = 11, Foreground = Navy.Warning, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(170, 0, 0, 3) };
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
            clash.Text = others.Count == 0 ? "" : $"{Shown(Current(name))} is also bound to {string.Join(", ", others)} in the game's {action.Map} group.";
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

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(0, 1) };
        void Put(Control control, int column)
        {
            Grid.SetColumn(control, column);
            row.Children.Add(control);
        }
        Put(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = action.Label, FontSize = 13, Foreground = Navy.Text }, new TextBlock { Text = kind, FontSize = 10.5, Foreground = Navy.Muted } } }, 0);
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
        Rebuild();
        pendingStatus.Text = $"Now load {GameBinds.Profile} in the game: Options, Keybindings, Control Profiles. The keys here update once the game saves them.";
        pendingStatus.IsVisible = true;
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
