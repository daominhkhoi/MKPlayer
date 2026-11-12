using System.Globalization;

namespace MKPlayer;

internal enum QualityPreset { Balanced, PowerSaving, HighQuality, Custom }

internal sealed record VideoQuality(QualityPreset Preset = QualityPreset.Balanced, string Aspect = "-1",
    bool Deband = false, int Sharpen = 0, bool Dither = true, bool Interpolate = false,
    bool QualityScaling = false, int DiagnosticsSeconds = 2)
{
    public bool LowPower => Preset == QualityPreset.PowerSaving;

    public IEnumerable<(string Name, string Value)> Options()
    {
        var custom = Preset == QualityPreset.Custom;
        var high = Preset == QualityPreset.HighQuality || custom && QualityScaling;
        var interpolate = custom && Interpolate;
        static string Flag(bool value) => value ? "yes" : "no";
        yield return ("video-aspect-override", Aspect);
        yield return ("scale", high ? "ewa_lanczossharp" : "bilinear");
        yield return ("cscale", high ? "ewa_lanczossharp" : "bilinear");
        yield return ("dscale", high ? "mitchell" : "bilinear");
        yield return ("deband", Flag(Preset == QualityPreset.HighQuality || custom && Deband));
        yield return ("sharpen", (custom ? Sharpen / 100d : 0).ToString(CultureInfo.InvariantCulture));
        yield return ("dither-depth", !LowPower && (!custom || Dither) ? "auto" : "no");
        yield return ("video-sync", interpolate ? "display-resample" : "audio");
        yield return ("interpolation", Flag(interpolate));
        yield return ("target-trc", "srgb");
        yield return ("target-prim", "bt.709");
    }

    public static bool Hdr(string? transfer) => transfer is "pq" or "hlg" or "smpte2084" or "arib-std-b67";
}
