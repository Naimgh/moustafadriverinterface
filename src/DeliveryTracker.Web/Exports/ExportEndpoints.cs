using System.Globalization;
using ClosedXML.Excel;
using DeliveryTracker.Web.Data.Entities;
using DeliveryTracker.Web.Services;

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
                SettingsService settingsService) =>
            {
                var day = DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? d.Date
                    : OrderService.Today;

                var settings = await settingsService.GetAsync();
                var rows = await settlements.GetDayAsync(day);
                var dayOrders = await orders.GetForDayAsync(day);

                var bytes = BuildSettlementWorkbook(day, settings, rows, dayOrders);
                var fileName = $"settlement-{day:yyyy-MM-dd}.xlsx";
                return Results.File(bytes, XlsxType, fileName);
            })
            .RequireAuthorization();

        return endpoints;
    }

    private static byte[] BuildSettlementWorkbook(
        DateTime day, GeneralSettings settings, List<SettlementRow> rows, List<Order> dayOrders)
    {
        using var wb = new XLWorkbook();
        var dayText = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var money = $"#,##0.00 \"{settings.CurrencySymbol.Replace("\"", "")}\"";

        // ================= الورقة 1: التسكير =================
        var ws = wb.Worksheets.Add("التسكير");
        ws.RightToLeft = true;

        ws.Cell(1, 1).Value = $"{settings.CompanyName} - التسكير اليومي";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"اليوم: {dayText}";

        string[] headers =
        [
            "الدرايفر", "الهاتف", "وصلت", "رجعت", "قيد التوصيل",
            "المقبوض", "العمولة", "صافي اليوم", "المدوّر من قبل", "المطلوب منه",
            "سلّم", "الباقي (بيتدوّر)", "الحالة", "سكّر بواسطة", "ملاحظات",
        ];
        const int headerRow = 4;
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(headerRow, i + 1).Value = headers[i];
        StyleHeader(ws.Range(headerRow, 1, headerRow, headers.Length));

        var r = headerRow + 1;
        foreach (var row in rows)
        {
            var s = row.Settled;
            ws.Cell(r, 1).Value = row.DriverName;
            ws.Cell(r, 2).Value = row.DriverPhone;
            ws.Cell(r, 3).Value = row.Summary.Delivered;
            ws.Cell(r, 4).Value = row.Summary.Returned;
            ws.Cell(r, 5).Value = row.Summary.Assigned;
            ws.Cell(r, 6).Value = (double)(s?.CollectedAmount ?? row.Summary.DeliveredAmount);
            ws.Cell(r, 7).Value = (double)(s?.Commission ?? row.Summary.DeliveredCommission);
            ws.Cell(r, 8).Value = (double)row.DayNet;
            ws.Cell(r, 9).Value = (double)row.Carried;
            ws.Cell(r, 10).Value = (double)row.Due;
            if (s is not null)
            {
                ws.Cell(r, 11).Value = (double)s.AmountReceived;
                ws.Cell(r, 12).Value = (double)s.Balance;
                ws.Cell(r, 13).Value = "مسكّر";
                ws.Cell(r, 14).Value = s.SettledBy;
                ws.Cell(r, 15).Value = s.Notes ?? string.Empty;
            }
            else
            {
                ws.Cell(r, 13).Value = row.HasOpenOrders ? "عنده طلبيات قيد التوصيل" : "مش مسكّر";
            }
            r++;
        }

        // سطر المجموع (بمعادلات حتى إذا عدّلت بالـ Excel بيتحدّث)
        if (rows.Count > 0)
        {
            var first = headerRow + 1;
            var last = r - 1;
            ws.Cell(r, 1).Value = "المجموع";
            foreach (var col in new[] { 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 })
            {
                var letter = XLHelper.GetColumnLetterFromNumber(col);
                ws.Cell(r, col).FormulaA1 = $"SUM({letter}{first}:{letter}{last})";
            }
            var totalRange = ws.Range(r, 1, r, headers.Length);
            totalRange.Style.Font.Bold = true;
            totalRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#E3F2FD");
            totalRange.Style.Border.TopBorder = XLBorderStyleValues.Thin;
        }

        ws.Range(headerRow + 1, 6, Math.Max(r, headerRow + 1), 12).Style.NumberFormat.Format = money;
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(headerRow);

        // ================= الورقة 2: طلبيات اليوم =================
        var wo = wb.Worksheets.Add("الطلبيات");
        wo.RightToLeft = true;

        string[] orderHeaders =
        [
            "رقم", "الدرايفر", "الزبون", "الهاتف", "المنطقة", "العنوان",
            "المبلغ", "العمولة", "الحالة", "رقم الطلبية", "ملاحظات",
        ];
        for (var i = 0; i < orderHeaders.Length; i++)
            wo.Cell(1, i + 1).Value = orderHeaders[i];
        StyleHeader(wo.Range(1, 1, 1, orderHeaders.Length));

        var o = 2;
        foreach (var order in dayOrders.OrderBy(x => x.Driver?.Name).ThenBy(x => x.Id))
        {
            wo.Cell(o, 1).Value = order.Id;
            wo.Cell(o, 2).Value = order.Driver?.Name ?? string.Empty;
            wo.Cell(o, 3).Value = order.CustomerName ?? string.Empty;
            wo.Cell(o, 4).Value = order.CustomerPhone;
            wo.Cell(o, 5).Value = order.Area?.Name ?? string.Empty;
            wo.Cell(o, 6).Value = order.Address ?? string.Empty;
            wo.Cell(o, 7).Value = (double)order.Amount;
            wo.Cell(o, 8).Value = order.Status == OrderStatus.Delivered ? (double)order.Commission : 0d;
            wo.Cell(o, 9).Value = OrderStatusInfo.Label(order.Status);
            wo.Cell(o, 10).Value = order.Reference ?? string.Empty;
            wo.Cell(o, 11).Value = order.Notes ?? string.Empty;

            if (order.Status == OrderStatus.Returned)
                wo.Range(o, 1, o, orderHeaders.Length).Style.Font.FontColor = XLColor.FromHtml("#9E9E9E");
            o++;
        }

        // رقم الهاتف كنص حتى ما ينشال الصفر من الأوّل
        wo.Column(4).Style.NumberFormat.Format = "@";
        wo.Range(2, 7, Math.Max(o, 2), 8).Style.NumberFormat.Format = money;
        wo.Columns().AdjustToContents();
        wo.SheetView.FreezeRows(1);

        using var stream = new MemoryStream();
        wb.SaveAs(stream);
        return stream.ToArray();
    }

    private static void StyleHeader(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#1565C0");
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
    }
}
