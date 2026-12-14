using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace MKPlayer;

/// <summary>Built-in theme. Colors are stored as #RRGGBB strings so settings stay JSON-friendly.</summary>
internal sealed record ThemeSpec(string Name, string Background, string Surface, string Accent, string Accent2,
    string Text, string Border, string Highlight, string Glow, bool Light = false,
    double GradientAngle = 135, double GradientIntensity = 0.35,
    bool Neon = false, double NeonStrength = 0.5, bool HoverGlow = true, bool BorderGlow = false);

internal static class ThemeEngine
{
    public static readonly ThemeSpec[] Presets =
    [
        new("Tối mặc định", "#0B111C", "#131D2C", "#5AA9FF", "#3D6FD6", "#F2F6FC", "#2C405C", "#7FC1FF", "#5AA9FF"),
        new("Sáng", "#EEF2F7", "#FFFFFF", "#1F6FE5", "#5B8DEF", "#101826", "#C9D3E1", "#2F7BEA", "#1F6FE5", Light: true, GradientIntensity: 0.18),
        new("Xanh nửa đêm", "#070D1F", "#0F1A36", "#4C8DFF", "#2541B2", "#EAF0FF", "#22355F", "#86ABFF", "#4C8DFF", GradientIntensity: 0.5),
        new("Tím trầm", "#120A1F", "#1D1231", "#A974FF", "#6A3FD1", "#F3EDFF", "#3A2860", "#C9A6FF", "#A974FF", GradientIntensity: 0.45),
        new("Ngọc lục bảo", "#06140F", "#0E2219", "#2FD39A", "#1E8F6A", "#E9FBF4", "#1E4535", "#6BEBC0", "#2FD39A", GradientIntensity: 0.4),
        new("Đỏ thẫm", "#160709", "#251013", "#FF4D5E", "#B3263A", "#FFEDEF", "#4D2128", "#FF8592", "#FF4D5E", GradientIntensity: 0.4),
        new("Neon xanh", "#03070F", "#0A1324", "#00C8FF", "#0057FF", "#E6FAFF", "#123459", "#5CE1FF", "#00C8FF", Neon: true, NeonStrength: 0.65, BorderGlow: true, GradientIntensity: 0.55),
        new("Neon tím", "#07030F", "#140A24", "#C04DFF", "#6B1BFF", "#F7EBFF", "#3B1B5E", "#DD8CFF", "#C04DFF", Neon: true, NeonStrength: 0.65, BorderGlow: true, GradientIntensity: 0.55),
        new("Cyberpunk Neon", "#0A0614", "#170D26", "#FF2BD6", "#00F0FF", "#FFF0FD", "#46205E", "#FFE600", "#FF2BD6", Neon: true, NeonStrength: 0.75, BorderGlow: true, GradientIntensity: 0.65),
        new("Chuyển sắc pha trộn", "#0A0B1A", "#15162E", "#6E8BFF", "#E25CFF", "#F1F0FF", "#2D2F5C", "#A9B7FF", "#8F7BFF", GradientIntensity: 0.7, GradientAngle: 120),
    ];

    public static Color Parse(string value, Color fallback)
    {
        if (value is { Length: 7 } && value[0] == '#' &&
            uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return fallback;
    }

    private static double Channel(byte v)
    {
        var c = v / 255d;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    public static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);

    public static double Contrast(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Contrast protection: keeps the requested text color only if it stays readable (WCAG AA 4.5:1).</summary>
    public static Color ReadableText(Color text, Color background) =>
        Contrast(text, background) >= 4.5 ? text :
        Contrast(Colors.White, background) >= Contrast(Color.FromRgb(16, 24, 38), background) ? Colors.White : Color.FromRgb(16, 24, 38);

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>Resolved palette; separated from WPF so contrast rules can be unit tested.</summary>
    public sealed record Palette(Color Background, Color Surface, Color Button, Color Stroke, Color Text, Color Muted,
        Color Accent, Color Accent2, Color OnAccent, Color Highlight, Color Glow, Color Selection);

    public static Palette Resolve(ThemeSpec spec)
    {
        var dark = !spec.Light;
        var bg = Parse(spec.Background, Color.FromRgb(11, 17, 28));
        var surface = Parse(spec.Surface, Mix(bg, Colors.White, dark ? .06 : 1));
        var accent = Parse(spec.Accent, Color.FromRgb(90, 169, 255));
        var accent2 = Parse(spec.Accent2, accent);
        var text = ReadableText(Parse(spec.Text, dark ? Colors.White : Colors.Black), bg);
        text = ReadableText(text, surface);
        var muted = Mix(text, surface, dark ? .36 : .42);
        if (Contrast(muted, surface) < 3) muted = Mix(text, surface, .2);
        var button = Mix(surface, accent, dark ? .12 : .06);
        var stroke = Parse(spec.Border, Mix(surface, text, .2));
        var onAccent = Contrast(Colors.White, accent) >= Contrast(Color.FromRgb(8, 12, 20), accent) ? Colors.White : Color.FromRgb(8, 12, 20);
        return new(bg, surface, button, stroke, text, muted, accent, accent2, onAccent,
            Parse(spec.Highlight, accent), Parse(spec.Glow, accent), Mix(surface, accent, dark ? .28 : .18));
    }

    private static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public static void Apply(ResourceDictionary target, ThemeSpec spec)
    {
        var p = Resolve(spec);
        var intensity = Math.Clamp(spec.GradientIntensity, 0, 1);
        target["WindowBrush"] = Solid(p.Background);
        target["PanelBrush"] = Solid(p.Surface);
        target["SurfaceBrush"] = Solid(Mix(p.Surface, p.Text, spec.Light ? .03 : .04));
        target["ButtonBrush"] = Solid(p.Button);
        target["ButtonHoverBrush"] = Solid(Mix(p.Button, p.Accent, .22));
        target["StrokeBrush"] = Solid(p.Stroke);
        target["TextBrush"] = Solid(p.Text);
        target["MutedBrush"] = Solid(p.Muted);
        target["AccentBrush"] = Solid(p.Accent);
        target["Accent2Brush"] = Solid(p.Accent2);
        target["OnAccentBrush"] = Solid(p.OnAccent);
        target["HighlightBrush"] = Solid(p.Highlight);
        target["SelectionBrush"] = Solid(p.Selection);
        target["AccentSoftBrush"] = Solid(Color.FromArgb(48, p.Accent.R, p.Accent.G, p.Accent.B));
        target["DangerBrush"] = Solid(Color.FromRgb(232, 72, 85));
        target["NavBrush"] = Solid(Mix(p.Background, Colors.Black, spec.Light ? 0 : .25));
        target["VideoBrush"] = Solid(Colors.Black);
        target["InputBrush"] = Solid(Mix(p.Background, p.Surface, .5));
        var bar = new LinearGradientBrush(Mix(p.Surface, p.Accent, .05 * intensity), Mix(p.Background, p.Surface, .5), 90);
        bar.Freeze();
        target["BarBrush"] = bar;
        var home = new LinearGradientBrush
        {
            StartPoint = Point(spec.GradientAngle, false), EndPoint = Point(spec.GradientAngle, true),
            GradientStops =
            {
                new(Mix(p.Background, p.Accent, .30 * intensity), 0),
                new(Mix(p.Background, p.Accent2, .20 * intensity), .45),
                new(p.Background, 1)
            }
        };
        home.Freeze();
        target["HomeBrush"] = home;
        var accentGradient = new LinearGradientBrush(p.Accent, p.Accent2, spec.GradientAngle);
        accentGradient.Freeze();
        target["AccentGradientBrush"] = accentGradient;
        target["GlowColor"] = p.Glow;
        Effect? Glow(double scale)
        {
            if (!spec.Neon) return null;
            var e = new DropShadowEffect { Color = p.Glow, ShadowDepth = 0, BlurRadius = 6 + 18 * spec.NeonStrength * scale, Opacity = Math.Clamp(.25 + .6 * spec.NeonStrength, 0, .9) };
            e.Freeze();
            return e;
        }
        target["AccentGlow"] = Glow(1);
        target["HoverGlow"] = spec.HoverGlow ? Glow(.8) : null;
        target["BorderGlow"] = spec.BorderGlow ? Glow(.6) : null;
    }

    private static Point Point(double angle, bool end)
    {
        var r = angle * Math.PI / 180;
        var (x, y) = (Math.Cos(r) / 2, Math.Sin(r) / 2);
        return end ? new(.5 + x, .5 + y) : new(.5 - x, .5 - y);
    }

}
