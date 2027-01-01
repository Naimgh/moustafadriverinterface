using DeliveryTracker.Core.Exports;
using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Api.Endpoints;

internal static class SettlementEndpoints
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/settlements");

        group.MapGet("", async (DateOnly? date, SettlementService settlements, IClock clock) =>
            TypedResults.Ok((await settlements.GetDayAsync(OrderEndpoints.Day(date, clock)))
                .Select(SettlementRowDto.From).ToList()));

        // Close a driver's day (admin). "Settled by" is the signed-in user.
        group.MapPost("", async (SettleInput input, SettlementService settlements) =>
                ApiResults.From(await settlements.SettleAsync(
                    input.DriverId, input.Day.ToDateTime(TimeOnly.MinValue), input.AmountReceived, input.Notes)))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        // Reopen (admin): only the latest settlement of that driver.
        group.MapDelete("/{driverId:int}/{day}", async (int driverId, DateOnly day, SettlementService settlements) =>
                ApiResults.From(await settlements.ReopenAsync(driverId, day.ToDateTime(TimeOnly.MinValue))))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        group.MapGet("/export", async (
            DateOnly? date, SettlementService settlements, OrderService orders, SettingsService settingsService, IClock clock) =>
        {
            var day = OrderEndpoints.Day(date, clock);
            var bytes = SettlementWorkbook.Build(
                day, await settingsService.GetAsync(), await settlements.GetDayAsync(day), await orders.GetForDayAsync(day));
            return Results.File(bytes, XlsxType, $"settlement-{day:yyyy-MM-dd}.xlsx");
        });
    }
}
