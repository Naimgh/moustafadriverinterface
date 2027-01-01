using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Tests.Unit;

public class ClockTests
{
    private sealed class FixedTime(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Fact]
    public void Resolves_iana_names_and_rejects_unknown_ones()
    {
        Assert.NotNull(ZonedClock.Resolve("Asia/Beirut"));
        Assert.Null(ZonedClock.Resolve("Not/AZone"));
        Assert.Null(ZonedClock.Resolve(""));
        Assert.Null(ZonedClock.Resolve(null));
    }

    [Fact]
    public void Beirut_business_day_starts_at_local_midnight_not_utc_midnight()
    {
        // 22:30 UTC on 28 Dec is already 00:30 on 29 Dec in Beirut (UTC+2 in winter).
        var late = new ZonedClock(new FixedTime(new DateTimeOffset(2026, 12, 28, 22, 30, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTime(2026, 12, 29), late.Today);

        // 21:30 UTC is still 28 Dec locally.
        var early = new ZonedClock(new FixedTime(new DateTimeOffset(2026, 12, 28, 21, 30, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTime(2026, 12, 28), early.Today);
    }

    [Fact]
    public void Changing_the_zone_changes_today_and_unknown_zones_are_ignored()
    {
        var clock = new ZonedClock(new FixedTime(new DateTimeOffset(2026, 12, 28, 22, 30, 0, TimeSpan.Zero)));

        Assert.True(clock.TrySetZone("UTC"));
        Assert.Equal(new DateTime(2026, 12, 28), clock.Today);

        Assert.False(clock.TrySetZone("Not/AZone"));
        Assert.Equal(TimeSpan.Zero, clock.Zone.BaseUtcOffset);
        Assert.Equal(new DateTime(2026, 12, 28, 23, 0, 0), clock.ToLocal(new DateTime(2026, 12, 28, 23, 0, 0)));
    }
}
