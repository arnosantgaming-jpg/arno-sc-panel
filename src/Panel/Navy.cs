using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ArnoSc.Panel;

/// <summary>The A2 toolkit's dark navy look (its 0.7 hub), with the phone panel's cyan as the accent:
/// a sidebar and bars a shade darker than the page, cards on a lighter surface, flat buttons and switches.</summary>
public static class Navy
{
    public static readonly IBrush Background = Brush.Parse("#080D16"), Sidebar = Brush.Parse("#0B111D"), Surface1 = Brush.Parse("#101A29"), Surface2 = Brush.Parse("#152236"), Surface3 = Brush.Parse("#1C2B40"),
        Line = Brush.Parse("#26364C"), LineStrong = Brush.Parse("#3A5270"), Text = Brush.Parse("#E8EEF7"), Text2 = Brush.Parse("#A8B7CA"), Muted = Brush.Parse("#71839A"),
        Accent = Brush.Parse("#35E3F0"), AccentSoft = Brush.Parse("#1A35E3F0"), AccentRim = Brush.Parse("#6635E3F0"),
        Success = Brush.Parse("#29D391"), Warning = Brush.Parse("#F2B94B"), Danger = Brush.Parse("#F05B65");
    public static readonly Color AccentColor = Color.Parse("#35E3F0");

    static readonly Lazy<WindowIcon?> Logo = new(() => File.Exists(Path.Combine(AppContext.BaseDirectory, "icon.png")) ? new WindowIcon(Path.Combine(AppContext.BaseDirectory, "icon.png")) : null);

    public static WindowIcon? AppIcon => Logo.Value;

    public static string? LogoFile => File.Exists(Path.Combine(AppContext.BaseDirectory, "icon.png")) ? Path.Combine(AppContext.BaseDirectory, "icon.png") : null;

    /// <summary>Makes the standard controls under <paramref name="element"/> use the accent.</summary>
    public static void Tint(StyledElement element)
    {
        foreach (string key in new[] { "SystemAccentColor", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3" })
            element.Resources[key] = AccentColor;
        foreach (string key in new[] { "SystemControlHighlightAccentBrush", "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed", "CheckBoxCheckBackgroundStrokeChecked", "TextControlBorderBrushFocused" })
            element.Resources[key] = Accent;
    }

    public static TextBlock Label(string text, double size, IBrush brush, FontWeight? weight = null) => new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight ?? FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Note(string text) => new() { Text = text, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, LineHeight = 17 };

    /// <summary>A page's title and the line under it.</summary>
    public static StackPanel Title(string title, string about) => new()
    {
        Margin = new Thickness(2, 0, 0, 16),
        Children = { Label(title, 24, Text, FontWeight.Bold), new TextBlock { Text = about, FontSize = 12.5, Foreground = Text2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) } }
    };

    /// <summary>A card: a title over a line, then its contents.</summary>
    public static Border Card(string? title, params Control[] children)
    {
        var body = new StackPanel { Spacing = 10 };
        body.Children.AddRange(children);
        var inside = new StackPanel();
        if (title != null)
        {
            inside.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Text });
            inside.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(-16, 10, -16, 12) });
        }

        inside.Children.Add(body);
        return new Border { Padding = new Thickness(16, 12, 16, 14), CornerRadius = new CornerRadius(8), Background = Surface2, BorderBrush = Line, BorderThickness = new Thickness(1), Child = inside };
    }

    /// <summary>A flat button; the primary one filled with the accent.</summary>
    public static Border Button(string label, Action act, string? tip = null, bool primary = false) =>
        Hot(new Border
        {
            Padding = new Thickness(12, 5), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Background = primary ? Accent : Surface3, BorderBrush = primary ? Accent : LineStrong,
            Child = Label(label, 12.5, primary ? Background : Text, primary ? FontWeight.SemiBold : FontWeight.Normal)
        }, act, tip);

    /// <summary>A rounded label with an optional coloured dot.</summary>
    public static Border Pill(Control? dot, TextBlock text)
    {
        var inside = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (dot != null)
        {
            dot.VerticalAlignment = VerticalAlignment.Center;
            inside.Children.Add(dot);
        }

        inside.Children.Add(text);
        return new Border { Padding = new Thickness(9, 3), CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), BorderBrush = LineStrong, Background = Surface1, VerticalAlignment = VerticalAlignment.Center, Child = inside };
    }

    public static Avalonia.Controls.Shapes.Ellipse Dot(IBrush fill) => new() { Width = 8, Height = 8, Fill = fill, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Clickable on a left click, dimmed a little under the pointer and a lot while disabled.</summary>
    public static T Hot<T>(T control, Action action, string? tip = null) where T : Control
    {
        control.Cursor = new Cursor(StandardCursorType.Hand);
        if (tip != null)
            ToolTip.SetTip(control, tip);
        void Rest() => control.Opacity = control.IsEnabled ? 1 : 0.4;
        control.PropertyChanged += (_, e) =>
        {
            if (e.Property == InputElement.IsEnabledProperty)
                Rest();
        };
        control.PointerEntered += (_, _) => control.Opacity = 0.85;
        control.PointerExited += (_, _) => Rest();
        control.PointerPressed += (_, e) => e.Handled = true;
        // A switch or button inside a row acts alone, not as a click on the row too.
        control.PointerReleased += (_, e) =>
        {
            if (e.Handled || e.InitialPressMouseButton != MouseButton.Left || !control.IsPointerOver)
                return;
            e.Handled = true;
            action();
        };
        return control;
    }
}

/// <summary>An on/off switch: a track that fills with the accent, its knob at the right when on.</summary>
public sealed class Switch : Border
{
    readonly Border knob = new() { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Margin = new Thickness(2) };
    bool on;

    public Switch(bool on, string? tip = null)
    {
        Width = 32;
        Height = 16;
        CornerRadius = new CornerRadius(8);
        VerticalAlignment = VerticalAlignment.Center;
        Child = knob;
        IsOn = on;
        Navy.Hot(this, () =>
        {
            IsOn = !IsOn;
            Changed?.Invoke(IsOn);
        }, tip);
    }

    public event Action<bool>? Changed;

    public bool IsOn
    {
        get => on;
        set
        {
            on = value;
            Background = on ? Navy.Accent : Navy.LineStrong;
            knob.Background = on ? Navy.Background : Navy.Text;
            knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        }
    }
}
