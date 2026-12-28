using DeliveryTracker.Web.Services;

namespace DeliveryTracker.Tests.Unit;

public class AppClockTests
{
    [Fact]
    public void Resolves_iana_names_and_rejects_unknown_ones()
    {
        Assert.NotNull(AppClock.Resolve("Asia/Beirut"));
        Assert.Null(AppClock.Resolve("Not/AZone"));
        Assert.Null(AppClock.Resolve(""));
        Assert.Null(AppClock.Resolve(null));
    }

    [Fact]
    public void Beirut_business_day_starts_at_local_midnight_not_utc_midnight()
    {
        var beirut = AppClock.Resolve("Asia/Beirut")!;

        // 22:30 UTC on 28 Dec is already 00:30 on 29 Dec in Beirut (UTC+2 in winter).
        var local = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 12, 28, 22, 30, 0, DateTimeKind.Utc), beirut);
        Assert.Equal(new DateTime(2026, 12, 29), local.Date);

        // 21:30 UTC is still 28 Dec locally.
        local = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 12, 28, 21, 30, 0, DateTimeKind.Utc), beirut);
        Assert.Equal(new DateTime(2026, 12, 28), local.Date);
    }
}
