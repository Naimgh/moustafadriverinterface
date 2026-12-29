using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Api.Endpoints;

/// <summary>Drivers, areas and settings: everyone can read, only admins can change.</summary>
internal static class AdminDataEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // ---------- drivers ----------
        var drivers = api.MapGroup("/drivers");

        drivers.MapGet("", async (DriverService service) =>
            TypedResults.Ok((await service.GetAllAsync()).Select(DriverDto.From).ToList()));

        drivers.MapPost("", async (DriverInput input, DriverService service) =>
                ApiResults.From(await service.SaveAsync(ToDriver(0, input))))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        drivers.MapPut("/{id:int}", async (int id, DriverInput input, DriverService service) =>
                ApiResults.From(await service.SaveAsync(ToDriver(id, input))))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        drivers.MapPatch("/{id:int}/active", async (int id, ActiveInput input, DriverService service) =>
            {
                await service.SetActiveAsync(id, input.IsActive);
                return Results.NoContent();
            })
            .RequireAuthorization(ApiSetup.AdminPolicy);

        drivers.MapDelete("/{id:int}", async (int id, DriverService service) =>
                ApiResults.From(await service.DeleteAsync(id)))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        // ---------- areas ----------
        var areas = api.MapGroup("/areas");

        areas.MapGet("", async (bool? activeOnly, AreaService service) =>
            TypedResults.Ok((await service.GetAllAsync(activeOnly ?? false)).Select(AreaDto.From).ToList()));

        areas.MapPost("", async (NameInput input, AreaService service) =>
                ApiResults.From(await service.SaveAsync(0, input.Name)))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        areas.MapPut("/{id:int}", async (int id, NameInput input, AreaService service) =>
                ApiResults.From(await service.SaveAsync(id, input.Name)))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        areas.MapPatch("/{id:int}/active", async (int id, ActiveInput input, AreaService service) =>
            {
                await service.SetActiveAsync(id, input.IsActive);
                return Results.NoContent();
            })
            .RequireAuthorization(ApiSetup.AdminPolicy);

        areas.MapDelete("/{id:int}", async (int id, AreaService service) =>
                ApiResults.From(await service.DeleteAsync(id)))
            .RequireAuthorization(ApiSetup.AdminPolicy);

        // ---------- settings ----------
        api.MapGet("/settings", async (SettingsService service) =>
            TypedResults.Ok(SettingsDto.From(await service.GetAsync())));

        api.MapPut("/settings", async (SettingsDto input, SettingsService service) =>
            {
                if (input.DefaultDeliveryFee < 0)
                    return ApiResults.Problem(StatusCodes.Status400BadRequest, "العمولة ما بتصير تكون بالسالب.");
                if (string.IsNullOrWhiteSpace(input.CompanyName))
                    return ApiResults.Problem(StatusCodes.Status400BadRequest, "اسم الشركة مطلوب.");
                if (ZonedClock.Resolve(input.TimeZone) is null)
                    return ApiResults.Problem(StatusCodes.Status400BadRequest, "المنطقة الزمنية مش معروفة (مثلاً Asia/Beirut).");

                await service.SaveAsync(input.ToModel());
                return Results.NoContent();
            })
            .RequireAuthorization(ApiSetup.AdminPolicy);
    }

    private static Driver ToDriver(int id, DriverInput input) => new()
    {
        Id = id,
        Name = input.Name ?? string.Empty,
        Phone = input.Phone ?? string.Empty,
        Notes = input.Notes,
        CommissionPerOrder = input.CommissionPerOrder,
        IsActive = input.IsActive,
    };
}
