namespace Api;

/// <summary>Zegar z ustawionym na stałe dniem (do testów end-to-end).</summary>
public class FixedDayClock(DateOnly day) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
