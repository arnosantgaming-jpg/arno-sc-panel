using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ArnoSc.Panel;

/// <summary>The dark navy palette shared with the A2 toolkit, with the phone panel's cyan as its accent.</summary>
public static class Navy
{
    public static readonly IBrush Background = Brush.Parse("#080D16"), Surface1 = Brush.Parse("#101A29"), Surface2 = Brush.Parse("#152236"),
        Line = Brush.Parse("#26364C"), LineStrong = Brush.Parse("#3A5270"), Text = Brush.Parse("#E8EEF7"), Text2 = Brush.Parse("#A8B7CA"), Muted = Brush.Parse("#71839A"),
        Accent = Brush.Parse("#35E3F0"), Success = Brush.Parse("#29D391"), Warning = Brush.Parse("#F2B94B"), Danger = Brush.Parse("#F05B65");
    public static readonly Color AccentColor = Color.Parse("#35E3F0");

    static readonly Lazy<WindowIcon?> Logo = new(() => File.Exists(Path.Combine(AppContext.BaseDirectory, "icon.png")) ? new WindowIcon(Path.Combine(AppContext.BaseDirectory, "icon.png")) : null);

    public static WindowIcon? AppIcon => Logo.Value;

    public static Border Card(string title, params Control[] children)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, LetterSpacing = 1.2, Foreground = Muted });
        stack.Children.AddRange(children);
        return new Border { Background = Surface1, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12), Child = stack };
    }

    public static TextBlock Note(string text) => new() { Text = text, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap };

    public static Button Button(string label, Action act, string? tip = null, bool primary = false)
    {
        var button = new Button
        {
            Content = label, Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(7), HorizontalAlignment = HorizontalAlignment.Left,
            Background = primary ? Accent : Surface2, Foreground = primary ? Background : Text, BorderBrush = primary ? Accent : LineStrong, BorderThickness = new Thickness(1)
        };
        if (tip != null)
            ToolTip.SetTip(button, tip);
        button.Click += (_, _) => act();
        return button;
    }
}
