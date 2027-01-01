using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.DataMove;

/// <summary>
/// Made-up data for rehearsals (no real names or numbers). It adds days after the last day already there, so a second
/// run means "new work since the first rehearsal". Only into MySQL databases whose name holds "test" or "rehearsal".
/// The data is chosen to catch copy mistakes: Arabic text, emoji, quotes, empty values, tiny and huge amounts,
/// microseconds, disabled users, settlements with running balances.
/// </summary>
public sealed class Seeder(Action<string> log)
{
    public async Task SeedAsync(Database target, int days, int randomSeed)
    {
        if (target.IsDsql || target.MySqlName is null ||
            !(target.MySqlName.Contains("test", StringComparison.OrdinalIgnoreCase) ||
              target.MySqlName.Contains("rehearsal", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Made-up data goes only into a MySQL database whose name holds 'test' or 'rehearsal'.");

        await target.EnsureSchemaAsync(log);
        var random = new Random(randomSeed);
        await using var db = target.NewContext();

        // settings and roles
        var company = await db.Settings.SingleAsync(s => s.Key == SettingKeys.CompanyName);
        company.Value = "شركة تجربة \"للتوصيل\" 🚚";
        foreach (var role in AppRoles.All)
            if (!await db.Roles.AnyAsync(r => r.Name == role))
                db.Roles.Add(new IdentityRole(role) { NormalizedName = role.ToUpperInvariant(), ConcurrencyStamp = Guid.NewGuid().ToString() });
        await db.SaveChangesAsync();

        // users (random passwords nobody knows)
        if (!await db.Users.AnyAsync())
        {
            var hasher = new PasswordHasher<AppUser>();
            var roles = await db.Roles.ToDictionaryAsync(r => r.Name!, r => r.Id);
            (string Name, string Full, string Role, bool Disabled)[] people =
            [
                ("admin.test", "مدير التجربة", AppRoles.Admin, false),
                ("staff.test", "موظف التجربة", AppRoles.Staff, false),
                ("old.staff", "موظف موقوف", AppRoles.Staff, true),
            ];
            foreach (var p in people)
            {
                var user = new AppUser
                {
                    Id = Guid.NewGuid().ToString(), UserName = p.Name, NormalizedUserName = p.Name.ToUpperInvariant(), FullName = p.Full,
                    SecurityStamp = Guid.NewGuid().ToString("N"), ConcurrencyStamp = Guid.NewGuid().ToString(), LockoutEnabled = true,
                    LockoutEnd = p.Disabled ? DateTimeOffset.MaxValue.AddYears(-1).ToUniversalTime() : null,
                };
                user.PasswordHash = hasher.HashPassword(user, Guid.NewGuid().ToString());
                db.Users.Add(user);
                db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = roles[p.Role] });
            }
            await db.SaveChangesAsync();
        }

        // areas and drivers
        if (!await db.Areas.AnyAsync())
        {
            for (var i = 1; i <= 30; i++)
                db.Areas.Add(new Area { Name = i == 7 ? "منطقة 'سابعة' مع \"علامات\"" : $"منطقة تجربة {i}", IsActive = i != 30 });
            for (var i = 1; i <= 10; i++)
                db.Drivers.Add(new Driver
                {
                    Name = $"درايفر تجربة {i}", Phone = $"00000{i:000}", Notes = i % 3 == 0 ? null : $"ملاحظة {i} ✓",
                    CommissionPerOrder = i % 2 == 0 ? null : 1.25m + i / 100m, IsActive = i != 10,
                    CreatedAt = new DateTime(2025, 1, 1, 8, 0, 0).AddTicks(i * 10),
                });
            await db.SaveChangesAsync();
            db.ImportAliases.AddRange(
                new ImportAlias { Kind = ImportAlias.AreaKind, Text = "jnub", TargetId = 1 },
                new ImportAlias { Kind = ImportAlias.AreaKind, Text = "الجنوب", TargetId = 1 },
                new ImportAlias { Kind = ImportAlias.AreaKind, Text = "beirut 2", TargetId = 2 },
                new ImportAlias { Kind = ImportAlias.DriverKind, Text = "driver one", TargetId = 1 },
                new ImportAlias { Kind = ImportAlias.DriverKind, Text = "السائق 2", TargetId = 2 });
            await db.SaveChangesAsync();
        }

        var areaIds = await db.Areas.Select(a => a.Id).ToListAsync();
        var drivers = await db.Drivers.AsNoTracking().ToListAsync();
        var lastDay = await db.Orders.MaxAsync(o => (DateTime?)o.OrderDate);
        var firstDay = lastDay?.Date.AddDays(1) ?? new DateTime(2026, 6, 1);
        var balance = new Dictionary<int, decimal>();
        foreach (var d in drivers)
            balance[d.Id] = await db.Settlements.Where(s => s.DriverId == d.Id).OrderByDescending(s => s.Day)
                .Select(s => (decimal?)s.Balance).FirstOrDefaultAsync() ?? 0m;

        var orderCount = 0;
        for (var day = 0; day < days; day++)
        {
            var date = firstDay.AddDays(day);
            var isLast = day == days - 1; // the last day stays open: some orders still with the drivers
            var orders = new List<Order>();
            var count = random.Next(80, 121);
            for (var n = 0; n < count; n++)
            {
                var driver = drivers[random.Next(drivers.Count - 1)]; // the stopped driver gets no new orders
                var status = isLast && random.Next(3) == 0 ? OrderStatus.Assigned
                    : random.Next(100) < 88 ? OrderStatus.Delivered : OrderStatus.Returned;
                var amount = orderCount == 0 ? 99_999_999.99m : n == 1 ? 0.01m : random.Next(100, 25_000) / 100m;
                var created = date.AddHours(8).AddSeconds(random.Next(0, 36_000)).AddTicks(random.Next(0, 1_000_000) * 10L);
                orders.Add(new Order
                {
                    OrderDate = date,
                    Reference = random.Next(4) == 0 ? null : $"R-{date:yyMMdd}-{n:000}",
                    CustomerName = random.Next(5) == 0 ? null : n % 17 == 0 ? "زبون \"مميّز\" O'Neil 😀" : $"زبون تجربة {n}",
                    CustomerPhone = $"0{random.Next(1_000_000, 9_999_999)}",
                    AreaId = areaIds[random.Next(areaIds.Count)],
                    Address = random.Next(3) == 0 ? null : $"بناية {n}، طابق {n % 9}\nقرب الدكانة",
                    Amount = amount,
                    DriverId = driver.Id,
                    Status = status,
                    Commission = status == OrderStatus.Delivered ? driver.CommissionPerOrder ?? 1.5m : 0m,
                    Notes = random.Next(6) == 0 ? "اتصل قبل ما توصل" : null,
                    CreatedAt = created,
                    DeliveredAt = status == OrderStatus.Delivered ? created.AddMinutes(random.Next(10, 240)) : null,
                    Version = random.Next(1, 5),
                });
                orderCount++;
            }
            db.Orders.AddRange(orders);

            // audit trail
            for (var a = 0; a < 5; a++)
                db.AuditLog.Add(new AuditEntry
                {
                    At = date.AddHours(9 + a).AddTicks(random.Next(0, 1_000_000) * 10L), UserName = a % 2 == 0 ? "admin.test" : "staff.test",
                    Action = AuditActions.StatusChanged, Entity = "Order", EntityId = $"{orderCount - a}",
                    Changes = "{\"الحالة\":[\"قيد التوصيل\",\"وصلت\"]}",
                });

            // settlements for the closed days
            if (!isLast)
            {
                foreach (var group in orders.GroupBy(o => o.DriverId))
                {
                    if (random.Next(10) == 0) continue; // some days a driver is not settled
                    var collected = group.Where(o => o.Status == OrderStatus.Delivered).Sum(o => o.Amount);
                    var commission = group.Sum(o => o.Commission);
                    var previous = balance[group.Key];
                    var due = collected - commission + previous;
                    var received = random.Next(4) == 0 ? Math.Round(due * 0.9m, 2) : due;
                    balance[group.Key] = due - received;
                    db.Settlements.Add(new Settlement
                    {
                        DriverId = group.Key, Day = date,
                        DeliveredCount = group.Count(o => o.Status == OrderStatus.Delivered),
                        ReturnedCount = group.Count(o => o.Status == OrderStatus.Returned),
                        CollectedAmount = collected, Commission = commission, PreviousBalance = previous,
                        AmountDue = due, AmountReceived = received, Balance = due - received,
                        Notes = received == due ? null : "باقي عليه",
                        SettledAt = date.AddHours(21).AddTicks(random.Next(0, 1_000_000) * 10L), SettledBy = "admin.test",
                    });
                }
            }
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        log($"Added {days} made-up days from {firstDay:yyyy-MM-dd}: {orderCount} orders.");
    }
}
