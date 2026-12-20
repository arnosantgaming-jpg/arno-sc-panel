using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace ArnoSc.Panel;

/// <summary>The HUD's line icons, drawn on a 24 × 24 grid.</summary>
static class HudIcons
{
    public const string Overview = "M12,2 A10,10 0 1 1 11.99,2 Z M12,10 V17 M12,6.5 V7.5";
    public const string Status = "M2,12 H7 L10,5 L14,19 L17,12 H22";
    public const string Flight = "M12,2 V7 M12,17 V22 M2,12 H7 M17,12 H22 M12,7 A5,5 0 1 1 11.99,7 Z";
    public const string Combat = "M4,4 L20,20 M20,4 L4,20 M3,15 L9,21 M15,21 L21,15";
    public const string Quantum = "M12,3 A9,9 0 1 1 11.99,3 Z M12,9 A3,3 0 1 1 11.99,9 Z M12,3 V9 M12,15 V21 M3,12 H9 M15,12 H21";
    public const string Scanning = "M12,12 L19,5 M12,2 A10,10 0 1 1 11.99,2 Z M12,7 A5,5 0 1 1 11.99,7 Z";
    public const string Mining = "M3,21 L14,10 M7,5 Q16,2 21,11 M12,7 L17,12";
    public const string Salvage = "M14,3 A5,5 0 1 0 21,10 L18,9 L15,6 Z M15,9 L4,20";
    public const string Shield = "M12,2 L20,5 V11 C20,16 16,20 12,22 C8,20 4,16 4,11 V5 Z";
    public const string Power = "M13,2 L5,13 H11 L10,22 L19,10 H13 Z";
    public const string Engine = "M3,8 H9 V16 H3 Z M9,10 H14 V14 H9 M14,7 L21,4 V20 L14,17 Z";
    public const string Weapons = "M6,22 V9 L8,4 L10,9 V22 Z M14,22 V9 L16,4 L18,9 V22 Z";
    public const string Cooling = "M12,2 V22 M3.3,7 L20.7,17 M3.3,17 L20.7,7 M9,4 L12,6 L15,4 M9,20 L12,18 L15,20";
    public const string Life = "M12,21 C5,15 2,11 5,7 C8,4 11,6 12,8 C13,6 16,4 19,7 C22,11 19,15 12,21 Z";
    public const string Gravity = "M12,3 V17 M7,12 L12,17 L17,12 M4,21 H20";
    public const string Sensors = "M5,19 A10,10 0 0 1 5,5 M19,5 A10,10 0 0 1 19,19 M8,16 A5,5 0 0 1 8,8 M16,8 A5,5 0 0 1 16,16 M12,10.5 A1.5,1.5 0 1 1 11.99,10.5 Z";
    public const string Emitter = "M12,6 L17,8 V12 C17,15 15,17 12,18 C9,17 7,15 7,12 V8 Z M3,5 A12,12 0 0 0 3,19 M21,5 A12,12 0 0 1 21,19";
    public const string Warning = "M12,3 L22,20 H2 Z M12,9 V14 M12,16.5 V17.5";
    public const string Contract = "M6,2 H15 L19,6 V22 H6 Z M9,10 H16 M9,14 H16 M9,18 H13";
    public const string Pilot = "M12,3 A4,4 0 1 1 11.99,3 Z M4,22 C4,14 20,14 20,22";
    public const string Fuel = "M4,22 V4 H13 V22 Z M4,10 H13 M13,8 L18,11 V18 A1.5,1.5 0 0 0 21,18 V9 L18,6";
    public const string Speed = "M3,18 A9,9 0 1 1 21,18 M12,17 L17,9";

    /// <summary>The system rows' icons, in the order of <see cref="HudState.PowerNames"/>.</summary>
    public static readonly string[] Systems = [Power, Engine, Weapons, Cooling, Life, Gravity, Sensors, Shield, Emitter];

    public static Avalonia.Controls.Shapes.Path Make(string data, IBrush stroke, double size = 20) => new()
    {
        Data = Geometry.Parse(data), Stroke = stroke, StrokeThickness = 1.7, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
        Stretch = Stretch.Uniform, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center
    };
}
