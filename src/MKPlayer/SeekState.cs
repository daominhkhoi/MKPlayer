namespace MKPlayer;

internal sealed class SeekState
{
    public double? Requested { get; private set; }
    public double? InFlight { get; private set; }
    private ulong requestId;
    private bool accepted, observed;
    public bool Restarted { get; private set; }
    public bool TimedOut { get; private set; }
    public double? LastConfirmed { get; private set; }
    public bool CanConfirm => accepted && Restarted;

    public void Bind(ulong id) => requestId = id;
    public bool OnEvent(MediaEvent ev)
    {
        if (!InFlight.HasValue || requestId == 0) return false;
        if (ev.Id == 5 && ev.Request == requestId)
        {
            if (ev.Error < 0) return true;
            accepted = true;
        }
        if (ev.Id == 20) { observed = true; Restarted = false; }
        if (ev.Id == 21 && observed) Restarted = true;
        return false;
    }

    public void Timeout() { TimedOut = true; Requested = null; }
    public void Confirm(double position) { LastConfirmed = position; Finish(); }

    public double Display(double preview, bool dragging, double position) =>
        dragging ? preview : Requested ?? (TimedOut ? null : InFlight) ?? position;
    public bool Busy => Requested.HasValue || InFlight.HasValue;

    public static bool Valid(double position, double duration) =>
        double.IsFinite(position) && double.IsFinite(duration) && duration > 0 && position >= 0 && position <= duration;

    public static bool IsExpectedEnd(double position, double duration) =>
        Valid(position, duration) && duration - position <= Math.Clamp(duration * .01, .5, 5);

    // EOF during a seek counts as completion only if the decoder really reached the end (truncated files stop short).
    public static bool CompletesAt(double? seekTarget, double observed, double position, double duration) =>
        IsExpectedEnd(seekTarget.HasValue ? observed : position, duration);

    // An exact seek may advance during playback, but must not land far before its target.
    public static bool FellShort(double target, double actual, bool keyframes) =>
        !keyframes && double.IsFinite(target) && double.IsFinite(actual) && target - actual > 5;

    public static bool CanPersist(double position, double duration, double previous, bool restoring, bool explicitZero) =>
        !restoring && Valid(position, duration) && (position > 0 || previous <= 0 || explicitZero);

    public static double FromPointer(double x, double width, double duration) =>
        double.IsFinite(x) && double.IsFinite(width) && width > 0 && Valid(0, duration)
            ? Math.Clamp(x / width, 0, 1) * duration
            : double.NaN;

    public void Queue(double position, double duration)
    {
        if (!TimedOut && Valid(position, duration)) Requested = position;
    }

    public double? Begin()
    {
        if (InFlight.HasValue || !Requested.HasValue) return null;
        InFlight = Requested;
        Requested = null;
        Restarted = false;
        return InFlight;
    }

    public void Finish()
    {
        InFlight = null;
        requestId = 0;
        accepted = observed = Restarted = TimedOut = false;
    }

    public void Reset() { Requested = LastConfirmed = null; Finish(); }

    public static string Format(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || seconds >= TimeSpan.MaxValue.TotalSeconds) return "–:–:–";
        var time = TimeSpan.FromSeconds(Math.Floor(seconds));
        return $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }
}




