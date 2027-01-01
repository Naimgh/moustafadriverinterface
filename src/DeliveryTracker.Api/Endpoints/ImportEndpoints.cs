using DeliveryTracker.Api.Security;
using DeliveryTracker.Core.Services.Import;

namespace DeliveryTracker.Api.Endpoints;

internal static class ImportEndpoints
{
    private const int MaxFiles = 10;
    private const long MaxFileBytes = 5 * 1024 * 1024;

    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/imports");

        // Step 1: read the PDF task lists (multipart, field "files"). Nothing is saved.
        // On AWS this moves to an S3 upload (P4); the answer stays the same.
        group.MapPost("/parse", async (IFormFileCollection files, ImportService import) =>
            {
                if (files.Count == 0) return ApiResults.Problem(StatusCodes.Status400BadRequest, "اختار ملف PDF.");
                if (files.Count > MaxFiles) return ApiResults.Problem(StatusCodes.Status400BadRequest, $"بالكتير {MaxFiles} ملفات بالمرّة.");

                var parsed = new List<TaskListFile>();
                foreach (var file in files)
                {
                    if (file.Length > MaxFileBytes)
                        return ApiResults.Problem(StatusCodes.Status400BadRequest, $"الملف «{file.FileName}» أكبر من 5 MB.");

                    using var stream = new MemoryStream();
                    await file.CopyToAsync(stream);
                    try
                    {
                        parsed.Add(TaskListPdfParser.Parse(stream.ToArray(), Path.GetFileName(file.FileName)));
                    }
                    catch (Exception)
                    {
                        return ApiResults.Problem(StatusCodes.Status400BadRequest,
                            $"ما قدرنا نقرا «{Path.GetFileName(file.FileName)}». تأكّد إنو ملف PDF صحيح.");
                    }
                }

                var rows = parsed.SelectMany(f => f.Rows).ToList();
                var areaMatches = await import.MatchAreasAsync(rows.Select(r => r.Address));
                var driverMatches = await import.MatchDriversAsync(rows.Select(r => r.Driver));
                var existing = await import.GetExistingReferencesAsync(rows.Select(r => r.IssueNum));

                return TypedResults.Ok(new ParseResultDto(
                    parsed.Select(f => new ParsedFileDto(
                        f.FileName, f.Date is { } d ? DateOnly.FromDateTime(d) : null, f.Rows,
                        f.FooterCount, f.FooterTotal, f.RowsTotal, f.Warnings)).ToList(),
                    areaMatches, driverMatches, existing.Order().ToList()));
            })
            .DisableAntiforgery(); // the X-XSRF-TOKEN header is still checked by the API's own filter

        // Step 2: save the rows the user confirmed. New areas need an admin.
        group.MapPost("/commit", async (ImportCommitInput input, ImportCommitService commit) =>
        {
            if (input.Rows is not { Count: > 0 })
                return ApiResults.Problem(StatusCodes.Status400BadRequest, "ما في طلبيات للحفظ.");

            var outcomes = await commit.CommitAsync(
                input.Rows.Select(r => new ImportRowRequest(
                    r.Row, r.OrderDate.ToDateTime(TimeOnly.MinValue), r.AreaId, r.NewAreaName, r.DriverId)).ToList(),
                input.Remember);

            return TypedResults.Ok(outcomes.Select(o => new ImportOutcomeDto(o.Row.IssueNum, o.Error)).ToList());
        })
        .AddEndpointFilter<IdempotencyFilter>();
    }
}
