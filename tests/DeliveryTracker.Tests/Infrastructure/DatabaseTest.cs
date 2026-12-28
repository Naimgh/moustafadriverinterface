using DeliveryTracker.Core.Data;
using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Core.Services.Import;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Tests.Infrastructure;

/// <summary>
/// Base class for tests against the real test database. Every concrete class must carry
/// [Collection(DatabaseCollection.Name)] so database tests run one at a time.
/// Each test starts with <see cref="StartAsync"/>, which skips when no database is configured.
/// </summary>
public abstract class DatabaseTest(TestDatabase database)
{
    /// <summary>Fixed business days, so tests never depend on today's date or the time zone.</summary>
    protected static readonly DateTime Day1 = new(2026, 1, 10);
    protected static readonly DateTime Day2 = new(2026, 1, 11);
    protected static readonly DateTime Day3 = new(2026, 1, 12);
    protected static readonly DateTime Day4 = new(2026, 1, 13);

    protected IDbContextFactory<AppDbContext> Factory { get; private set; } = null!;
    protected TestCurrentUser User { get; private set; } = null!;
    protected ZonedClock Clock { get; private set; } = null!;
    protected SettingsService Settings { get; private set; } = null!;
    protected OrderService Orders { get; private set; } = null!;
    protected SettlementService Settlements { get; private set; } = null!;
    protected DriverService Drivers { get; private set; } = null!;
    protected AreaService Areas { get; private set; } = null!;
    protected ImportService Import { get; private set; } = null!;
    protected AuditService AuditLog { get; private set; } = null!;

    protected async Task StartAsync()
    {
        await database.ResetAsync(); // skips the test if no database is configured
        Factory = database.Factory;
        User = new TestCurrentUser(); // admin unless a test calls User.BecomeStaff()
        Clock = new ZonedClock();
        Settings = new SettingsService(Factory, Clock, User);
        Orders = new OrderService(Factory, Settings, User);
        AuditLog = new AuditService(Factory, User);
        Settlements = new SettlementService(Factory, User);
        Drivers = new DriverService(Factory, User);
        Areas = new AreaService(Factory, User);
        Import = new ImportService(Factory, Orders);
    }

    protected async Task<Driver> AddDriverAsync(string name = "Driver One", string phone = "70000001",
        decimal? commission = null, bool active = true)
    {
        var error = await Drivers.SaveAsync(new Driver
        {
            Name = name, Phone = phone, CommissionPerOrder = commission, IsActive = active,
        });
        Assert.Null(error);
        await using var db = Factory.CreateDbContext();
        return await db.Drivers.AsNoTracking().SingleAsync(d => d.Phone == DriverService.NormalizePhone(phone));
    }

    protected async Task<Area> AddAreaAsync(string name = "Hamra")
    {
        Assert.Null(await Areas.SaveAsync(0, name));
        await using var db = Factory.CreateDbContext();
        return await db.Areas.AsNoTracking().SingleAsync(a => a.Name == name);
    }

    /// <summary>Adds an order through the real service and returns it as stored.</summary>
    protected async Task<Order> AddOrderAsync(Driver driver, Area area, DateTime day, decimal amount,
        string phone = "71111111", string? customer = null, string? reference = null,
        OrderStatus status = OrderStatus.Assigned)
    {
        var error = await Orders.SaveAsync(new Order
        {
            OrderDate = day, DriverId = driver.Id, AreaId = area.Id, Amount = amount,
            CustomerPhone = phone, CustomerName = customer, Reference = reference,
        });
        Assert.Null(error);

        await using var db = Factory.CreateDbContext();
        var order = await db.Orders.AsNoTracking().OrderByDescending(o => o.Id).FirstAsync();
        if (status != OrderStatus.Assigned)
        {
            Assert.Null(await Orders.SetStatusAsync(order.Id, status));
            order = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        }
        return order;
    }

    protected async Task<Order> GetOrderAsync(int id)
    {
        await using var db = Factory.CreateDbContext();
        return await db.Orders.AsNoTracking().SingleAsync(o => o.Id == id);
    }

    protected async Task<Settlement> GetSettlementAsync(int driverId, DateTime day)
    {
        await using var db = Factory.CreateDbContext();
        return await db.Settlements.AsNoTracking().SingleAsync(s => s.DriverId == driverId && s.Day == day.Date);
    }
}
