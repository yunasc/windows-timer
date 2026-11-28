namespace WindowsTimer.Core;

public enum Warning { None, Half, TenMinutes, FiveMinutes, OneMinute, TenSeconds, Expired }

/// <summary>Pure clock; caller supplies elapsed monotonic time and activity.</summary>
public sealed class SessionClock
{
    public TimeSpan Budget { get; private set; }
    public TimeSpan Elapsed { get; private set; }
    public TimeSpan Remaining => Budget > Elapsed ? Budget - Elapsed : TimeSpan.Zero;
    public bool Expired => Remaining == TimeSpan.Zero;

    public SessionClock(TimeSpan budget)
    {
        if (budget <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(budget));
        Budget = budget;
    }

    public Warning Advance(TimeSpan delta, bool charge)
    {
        if (delta < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delta));
        if (!charge || Expired) return Warning.None;
        var before = Remaining;
        Elapsed += delta > before ? before : delta;
        var after = Remaining;
        if (after == TimeSpan.Zero) return Warning.Expired;
        // Highest urgency wins if a delayed tick crosses several thresholds.
        if (Crossed(10)) return Warning.TenSeconds;
        if (Crossed(60)) return Warning.OneMinute;
        if (Crossed(300)) return Warning.FiveMinutes;
        if (Crossed(600)) return Warning.TenMinutes;
        if (before > TimeSpan.FromTicks(Budget.Ticks / 2) &&
            after <= TimeSpan.FromTicks(Budget.Ticks / 2)) return Warning.Half;
        return Warning.None;
        bool Crossed(double seconds) => before.TotalSeconds > seconds && after.TotalSeconds <= seconds;
    }

    public void Extend(TimeSpan extra)
    {
        if (extra <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(extra));
        Budget += extra;
    }
}
