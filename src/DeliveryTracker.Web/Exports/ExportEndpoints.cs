using System.Globalization;
using DeliveryTracker.Core.Exports;
using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Web.Exports;

/// <summary>تنزيل ملفات Excel. لازم يكون المستخدم داخل.</summary>
public static class ExportEndpoints
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // /export/settlement?date=2026-12-20
        endpoints.MapGet("/export/settlement", async (
                string? date,
                SettlementService settlements,
                OrderService orders,
                SettingsService settingsService,
                IClock clock) =>
            {
                var day = DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? d.Date
                    : clock.Today;

                var settings = await settingsService.GetAsync();
                var rows = await settlements.GetDayAsync(day);
                var dayOrders = await orders.GetForDayAsync(day);

                var bytes = SettlementWorkbook.Build(day, settings, rows, dayOrders);
                var fileName = $"settlement-{day:yyyy-MM-dd}.xlsx";
                return Results.File(bytes, XlsxType, fileName);
            })
            .RequireAuthorization();

        return endpoints;
    }
}
