using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Api.Endpoints;

internal static class AuditEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // Who changed what (admin). Examples: ?entity=Order&entityId=42  ·  ?entity=Settlement&entityId=3/2026-01-10
        api.MapGet("/audit", async (
                string? entity, string? entityId, DateTime? from, DateTime? to, int? limit, AuditService audit) =>
            TypedResults.Ok((await audit.GetAsync(entity, entityId, from?.ToUniversalTime(), to?.ToUniversalTime(), limit ?? 200))
                .Select(AuditDto.From).ToList()))
            .RequireAuthorization(ApiSetup.AdminPolicy);
    }
}
