using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Api.Security;
using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Api.Endpoints;

internal static class OrderEndpoints
{
    private const int MaxSearchResults = 200;

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/dashboard", async (DateOnly? date, OrderService orders, IClock clock) =>
        {
            var day = Day(date, clock);
            return TypedResults.Ok(new DashboardDto(DateOnly.FromDateTime(day), DaySummaryDto.From(await orders.GetDaySummaryAsync(day))));
        });

        var group = api.MapGroup("/orders");

        // Orders of one day (whole day, newest first), optionally filtered by driver and status.
        group.MapGet("", async (DateOnly? date, int? driverId, OrderStatus? status, OrderService orders, IClock clock) =>
        {
            var list = await orders.GetForDayAsync(Day(date, clock));
            var filtered = list
                .Where(o => driverId is not > 0 || o.DriverId == driverId)
                .Where(o => status is null || o.Status == status)
                .Select(OrderDto.From)
                .ToList();
            return TypedResults.Ok(filtered);
        });

        group.MapGet("/search", async (
            string? text, int? areaId, int? driverId, OrderStatus? status, DateOnly? from, DateOnly? to, int? limit,
            OrderService orders) =>
        {
            var criteria = new OrderSearchCriteria
            {
                Text = text,
                AreaId = areaId ?? 0,
                DriverId = driverId ?? 0,
                Status = status,
                From = from?.ToDateTime(TimeOnly.MinValue),
                To = to?.ToDateTime(TimeOnly.MinValue),
            };
            if (criteria.IsEmpty)
                return ApiResults.Problem(StatusCodes.Status400BadRequest, "اكتب شي للبحث أو اختار فلتر.");

            var result = await orders.SearchAsync(criteria, Math.Clamp(limit ?? MaxSearchResults, 1, MaxSearchResults));
            return TypedResults.Ok(new SearchResultDto(
                result.Items.Select(OrderDto.From).ToList(), result.TotalCount, DaySummaryDto.From(result.Summary)));
        });

        // Send an "Idempotency-Key" header (any unique text, e.g. a GUID) so a retry never creates the order twice.
        group.MapPost("", async (OrderInput input, OrderService orders) =>
            {
                var order = input.ToModel(0);
                return ApiResults.From(await orders.SaveAsync(order),
                    () => TypedResults.Created($"/api/v1/orders/{order.Id}", new CreatedDto(order.Id)));
            })
            .AddEndpointFilter<IdempotencyFilter>();

        group.MapPut("/{id:int}", async (int id, OrderInput input, OrderService orders) =>
            ApiResults.From(await orders.SaveAsync(input.ToModel(id))));

        group.MapPatch("/{id:int}/status", async (int id, StatusInput input, OrderService orders) =>
            ApiResults.From(await orders.SetStatusAsync(id, input.Status, input.Version)));

        group.MapDelete("/{id:int}", async (int id, OrderService orders) =>
            ApiResults.From(await orders.DeleteAsync(id)));
    }

    internal static DateTime Day(DateOnly? date, IClock clock) =>
        date?.ToDateTime(TimeOnly.MinValue) ?? clock.Today;
}
