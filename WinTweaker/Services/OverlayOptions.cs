namespace WinTweaker.Services;

public enum MetricKind { Cpu, Gpu, Ram, Down, Up, Fps }

public class OverlayOptions
{
    public bool Cpu { get; set; } = true;
    public bool Gpu { get; set; } = true;
    public bool Ram { get; set; } = true;
    public bool Download { get; set; } = true;
    public bool Upload { get; set; } = true;
    public bool RamInGb { get; set; }
    public bool Labels { get; set; } = true;
    public bool Graphs { get; set; }
    public string Preset { get; set; } = "Compact Panel";
    public string Position { get; set; } = "TopRight";
    public int X { get; set; }
    public int Y { get; set; }
    public string Ink { get; set; } = "#F2F3F5";
    public string Surface { get; set; } = "#11131C";
    public int Opacity { get; set; } = 88;
    public int Size { get; set; } = 14;
    public int Padding { get; set; } = 10;
    public int Spacing { get; set; } = 6;
    public int Radius { get; set; } = 8;
    public MetricKind[] Order { get; set; } = Enum.GetValues<MetricKind>();

    public void Normalize()
    {
        if (Preset is not ("Inline" or "Compact Panel")) Preset = "Compact Panel";
        if (Position is not ("TopRight" or "TopLeft" or "BottomRight" or "BottomLeft" or "Custom"))
            Position = "TopRight";
        if (!IsColor(Ink)) Ink = "#F2F3F5";
        if (!IsColor(Surface)) Surface = "#11131C";
        Opacity = Math.Clamp(Opacity, 0, 100);
        Size = Math.Clamp(Size, 10, 26);
        Padding = Math.Clamp(Padding, 0, 24);
        Spacing = Math.Clamp(Spacing, 0, 24);
        Radius = Math.Clamp(Radius, 0, 20);
        if (Order == null || !Order.Order().SequenceEqual(Enum.GetValues<MetricKind>()))
            Order = Enum.GetValues<MetricKind>();
    }

    internal static bool IsColor(string? text) =>
        text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(Uri.IsHexDigit);

    internal bool Includes(MetricKind kind) => kind switch
    {
        MetricKind.Cpu => Cpu,
        MetricKind.Gpu => Gpu,
        MetricKind.Ram => Ram,
        MetricKind.Down => Download,
        MetricKind.Up => Upload,
        _ => true // FPS collection always needs an explicit game choice.
    };
}
