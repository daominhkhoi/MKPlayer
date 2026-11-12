namespace MKPlayer;

/// <summary>
/// Content-oriented audio modes implemented with libmpv's FFmpeg audio filter chain (property <c>af</c>).
/// Every boosting chain starts with negative pre-gain and ends with a limiter so the output cannot clip.
/// No per-band dB controls are exposed to the user.
/// </summary>
internal static class AudioPresets
{
    public const string Default = "Default";

    public sealed record Mode(string Id, string Name, string Description, string Filter);

    public static readonly Mode[] All =
    [
        new(Default, "Mặc định", "Âm thanh gốc, không xử lý thêm.", ""),
        new("Action", "Hành động / Điện ảnh",
            "Âm thanh dành cho phim hành động, tăng cảm giác mạnh mẽ khi xem.",
            "lavfi=[volume=-4dB,bass=g=5:f=90:w=0.7,treble=g=2:f=7000,acompressor=threshold=-18dB:ratio=2:attack=20:release=250,alimiter=limit=0.89:level=disabled]"),
        new("Music", "Âm nhạc",
            "Giữ độ trong và cân bằng âm sắc cho nội dung âm nhạc.",
            "lavfi=[volume=-2dB,bass=g=2:f=80:w=0.6,treble=g=1.5:f=9000,alimiter=limit=0.95:level=disabled]"),
        new("Dialogue", "Lời thoại",
            "Ưu tiên độ rõ của lời thoại.",
            "lavfi=[highpass=f=90,equalizer=f=250:t=q:w=1:g=-3,equalizer=f=2800:t=q:w=1.2:g=4,acompressor=threshold=-22dB:ratio=3:attack=10:release=200:makeup=2,alimiter=limit=0.9:level=disabled]"),
        new("Night", "Ban đêm",
            "Giảm sự chênh lệch âm lượng để xem vào ban đêm dễ chịu hơn.",
            "lavfi=[dynaudnorm=f=250:g=15:p=0.7:m=6,alimiter=limit=0.85:level=disabled]"),
    ];

    public static Mode Find(string? id) => All.FirstOrDefault(m => m.Id == id) ?? All[0];

    /// <summary>Applies the chain at runtime (no restart). Default clears every filter so nothing stale remains.</summary>
    public static void Apply(IMediaEngine engine, string? id) => engine.Command("set", "af", Find(id).Filter);
}
