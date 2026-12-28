using DeliveryTracker.Core.Data.Entities;

namespace DeliveryTracker.Core.Services.Import;

/// <summary>
/// سطر للحفظ من ملف PDF: المنطقة (موجودة أو اسم منطقة جديدة) والدرايفر اللي اختارهم المستخدم.
/// </summary>
public record ImportRowRequest(TaskListRow Row, DateTime OrderDate, int? AreaId, string? NewAreaName, int DriverId);

/// <summary>
/// حفظ الاستيراد بخطوة وحدة (نفس اللي بتعملو صفحة الاستيراد):
/// 1) المناطق الجديدة (للمدير بس) 2) الذاكرة للملفات الجاية 3) الطلبيات بنفس شروط الإدخال العادي.
/// </summary>
public class ImportCommitService(ImportService import, AreaService areas)
{
    public async Task<List<ImportOutcome>> CommitAsync(IReadOnlyList<ImportRowRequest> rows, bool remember)
    {
        // 1) المناطق الجديدة: وحدة لكل اسم
        var newAreaIds = new Dictionary<string, int>();
        var newAreaErrors = new Dictionary<string, string>();
        foreach (var name in rows.Where(r => r.AreaId is null && !string.IsNullOrWhiteSpace(r.NewAreaName))
                     .Select(r => Cut(r.NewAreaName!.Trim(), 100)!)
                     .DistinctBy(ImportService.Normalize))
        {
            var key = ImportService.Normalize(name);
            var error = await areas.SaveAsync(0, name); // إذا موجودة من قبل منلاقيها تحت
            var area = (await areas.GetAllAsync()).FirstOrDefault(a => ImportService.Normalize(a.Name) == key);
            if (area is not null) newAreaIds[key] = area.Id;
            else newAreaErrors[key] = error ?? $"ما قدرنا نعمل منطقة «{name}».";
        }

        int? AreaOf(ImportRowRequest r) =>
            r.AreaId ?? (r.NewAreaName is { } n && newAreaIds.TryGetValue(ImportService.Normalize(n), out var id) ? id : null);

        // 2) الذاكرة: هالعنوان = هالمنطقة، هالاسم = هالدرايفر
        if (remember)
        {
            foreach (var r in rows)
            {
                if (AreaOf(r) is int areaId && areaId > 0)
                    await import.RememberAsync(ImportAlias.AreaKind, r.Row.Address, areaId);
                if (r.DriverId > 0)
                    await import.RememberAsync(ImportAlias.DriverKind, r.Row.Driver, r.DriverId);
            }
        }

        // 3) الطلبيات
        var outcomes = new ImportOutcome?[rows.Count];
        var toSave = new List<(int Index, TaskListRow Row, Order Order)>();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (AreaOf(r) is not int areaId)
            {
                var key = ImportService.Normalize(r.NewAreaName);
                outcomes[i] = new ImportOutcome(r.Row,
                    newAreaErrors.GetValueOrDefault(key) ?? "اختار المنطقة.");
                continue;
            }

            toSave.Add((i, r.Row, new Order
            {
                OrderDate = r.OrderDate.Date,
                Reference = Cut(r.Row.IssueNum, 50),
                CustomerName = Cut(r.Row.Customer, 100),
                CustomerPhone = r.Row.Phone,
                AreaId = areaId,
                Address = Cut(r.Row.Address, 250),
                Amount = r.Row.Amount,
                DriverId = r.DriverId,
            }));
        }

        var saved = await import.ImportAsync(toSave.Select(t => (t.Row, t.Order)));
        for (var j = 0; j < toSave.Count; j++)
            outcomes[toSave[j].Index] = saved[j];

        return outcomes.Select(o => o!).ToList();
    }

    private static string? Cut(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length <= max ? text : text[..max];
}
