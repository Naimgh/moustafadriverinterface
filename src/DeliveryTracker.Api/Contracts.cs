using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using DeliveryTracker.Core.Services.Import;

namespace DeliveryTracker.Api;

// Request and response shapes of the API. Days are "yyyy-MM-dd" (business day in the settings time zone),
// timestamps are UTC, money is a JSON number with 2 decimals, status is "Assigned" | "Delivered" | "Returned".

// ---------- auth ----------
public record LoginInput(string? UserName, string? Password, bool RememberMe);
public record SetupInput(string? FullName, string? UserName, string? Password, string? SetupKey = null);
/// <summary><see cref="NeedsSetupKey"/>: the first admin needs the one-time key from the AWS console (SSM Parameter Store).</summary>
public record SetupStatusDto(bool NeedsSetup, bool NeedsSetupKey = false, bool SetupDisabled = false);
public record AntiforgeryDto(string Token);
public record MeDto(string Id, string UserName, string FullName, bool IsAdmin, DateOnly Today, SettingsDto Settings);

// ---------- settings ----------
public record SettingsDto(string CompanyName, string CurrencyCode, string CurrencySymbol, decimal DefaultDeliveryFee, string TimeZone)
{
    public static SettingsDto From(GeneralSettings s) =>
        new(s.CompanyName, s.CurrencyCode, s.CurrencySymbol, s.DefaultDeliveryFee, s.TimeZone);

    public GeneralSettings ToModel() => new()
    {
        CompanyName = CompanyName ?? string.Empty,
        CurrencyCode = CurrencyCode ?? string.Empty,
        CurrencySymbol = CurrencySymbol ?? string.Empty,
        DefaultDeliveryFee = DefaultDeliveryFee,
        TimeZone = TimeZone ?? string.Empty,
    };
}

// ---------- drivers and areas ----------
public record DriverDto(int Id, string Name, string Phone, string? Notes, decimal? CommissionPerOrder, bool IsActive)
{
    public static DriverDto From(Driver d) => new(d.Id, d.Name, d.Phone, d.Notes, d.CommissionPerOrder, d.IsActive);
}

public record DriverInput(string? Name, string? Phone, string? Notes, decimal? CommissionPerOrder, bool IsActive = true);

public record AreaDto(int Id, string Name, bool IsActive)
{
    public static AreaDto From(Area a) => new(a.Id, a.Name, a.IsActive);
}

public record NameInput(string? Name);
public record ActiveInput(bool IsActive);

// ---------- orders ----------
public record OrderDto(
    int Id, DateOnly OrderDate, string? Reference, string? CustomerName, string CustomerPhone,
    int AreaId, string? AreaName, string? Address, decimal Amount, int DriverId, string? DriverName,
    OrderStatus Status, decimal Commission, string? Notes, DateTime CreatedAt, DateTime? DeliveredAt, int Version)
{
    public static OrderDto From(Order o) => new(
        o.Id, DateOnly.FromDateTime(o.OrderDate), o.Reference, o.CustomerName, o.CustomerPhone,
        o.AreaId, o.Area?.Name, o.Address, o.Amount, o.DriverId, o.Driver?.Name,
        o.Status, o.Commission, o.Notes, Utc(o.CreatedAt), o.DeliveredAt is { } d ? Utc(d) : null, o.Version);

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

/// <summary>
/// For PUT, <see cref="Status"/> is the order's status after the edit, and <see cref="Version"/> the version
/// the user loaded (409 if someone changed the order since; 0 = don't check). POST always starts as Assigned.
/// </summary>
public record OrderInput(
    DateOnly OrderDate, string? Reference, string? CustomerName, string? CustomerPhone, int AreaId,
    string? Address, decimal Amount, int DriverId, string? Notes, OrderStatus Status = OrderStatus.Assigned, int Version = 0)
{
    public Order ToModel(int id) => new()
    {
        Id = id,
        OrderDate = OrderDate.ToDateTime(TimeOnly.MinValue),
        Reference = Reference,
        CustomerName = CustomerName,
        CustomerPhone = CustomerPhone ?? string.Empty,
        AreaId = AreaId,
        Address = Address,
        Amount = Amount,
        DriverId = DriverId,
        Notes = Notes,
        Status = Status,
        Version = Version,
    };
}

/// <summary><see cref="Version"/>: the version the user loaded (0 = don't check).</summary>
public record StatusInput(OrderStatus Status, int Version = 0);

public record CreatedDto(int Id);

public record DaySummaryDto(int Total, int Assigned, int Delivered, int Returned, decimal DeliveredAmount, decimal DeliveredCommission, decimal Net)
{
    public static DaySummaryDto From(DaySummary s) =>
        new(s.Total, s.Assigned, s.Delivered, s.Returned, s.DeliveredAmount, s.DeliveredCommission, s.Net);
}

public record DashboardDto(DateOnly Date, DaySummaryDto Summary);
public record SearchResultDto(List<OrderDto> Items, int TotalCount, DaySummaryDto Summary);

// ---------- settlements ----------
public record SettlementDto(
    int DeliveredCount, int ReturnedCount, decimal CollectedAmount, decimal Commission, decimal PreviousBalance,
    decimal AmountDue, decimal AmountReceived, decimal Balance, string? Notes, DateTime SettledAt, string SettledBy)
{
    public static SettlementDto From(Settlement s) => new(
        s.DeliveredCount, s.ReturnedCount, s.CollectedAmount, s.Commission, s.PreviousBalance,
        s.AmountDue, s.AmountReceived, s.Balance, s.Notes, DateTime.SpecifyKind(s.SettledAt, DateTimeKind.Utc), s.SettledBy);
}

public record SettlementRowDto(
    int DriverId, string DriverName, string DriverPhone, DaySummaryDto Summary,
    decimal DayNet, decimal Carried, decimal Due, bool IsSettled, bool HasOpenOrders, bool CanReopen, SettlementDto? Settled)
{
    public static SettlementRowDto From(SettlementRow r) => new(
        r.DriverId, r.DriverName, r.DriverPhone, DaySummaryDto.From(r.Summary),
        r.DayNet, r.Carried, r.Due, r.IsSettled, r.HasOpenOrders, r.CanReopen,
        r.Settled is { } s ? SettlementDto.From(s) : null);
}

public record SettleInput(int DriverId, DateOnly Day, decimal AmountReceived, string? Notes);

// ---------- import ----------
public record ParsedFileDto(
    string FileName, DateOnly? Date, List<TaskListRow> Rows, int? FooterCount, decimal? FooterTotal, decimal RowsTotal,
    List<string> Warnings);

/// <summary>
/// Matches are keyed by the normalized text (lower case, single spaces) of the address or driver name.
/// A null value means "no match: the user must choose".
/// </summary>
public record ParseResultDto(
    List<ParsedFileDto> Files, Dictionary<string, int?> AreaMatches, Dictionary<string, int?> DriverMatches,
    List<string> ExistingReferences);

public record ImportRowInput(TaskListRow Row, DateOnly OrderDate, int? AreaId, string? NewAreaName, int DriverId);
public record ImportCommitInput(List<ImportRowInput> Rows, bool Remember);
public record ImportOutcomeDto(string IssueNum, string? Error);

// ---------- audit ----------
public record AuditDto(long Id, DateTime At, string UserName, string Action, string Entity, string EntityId, string? Changes)
{
    public static AuditDto From(AuditEntry a) =>
        new(a.Id, DateTime.SpecifyKind(a.At, DateTimeKind.Utc), a.UserName, a.Action, a.Entity, a.EntityId, a.Changes);
}

// ---------- users ----------
public record CreateUserInput(string? FullName, string? UserName, string? Password, string? Role);
public record UpdateUserInput(string? FullName, string? Role);
public record PasswordInput(string? Password);
public record DisabledInput(bool Disabled);
