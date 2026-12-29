using DeliveryTracker.Core.Services;

namespace DeliveryTracker.Api.Endpoints;

/// <summary>
/// The services answer with an Arabic message (or null on success). This turns it into an HTTP answer:
/// admin-only → 403, locked day or a conflict → 409, any other rule → 400. The message is in "detail".
/// </summary>
internal static class ApiResults
{
    private static readonly string[] ConflictMessages =
    [
        OrderService.LockedMessage,
        OrderService.ConflictMessage,
        "هالدرايفر مسكّر بهاليوم من قبل.",
        "هالدرايفر انسكّر بهاليوم من شي حدا تاني هلّق.",
    ];

    public static IResult From(string? error, Func<IResult>? onSuccess = null)
    {
        if (error is null) return onSuccess?.Invoke() ?? Results.NoContent();
        if (error == AppRoles.AdminOnlyMessage) return Problem(StatusCodes.Status403Forbidden, error);
        if (ConflictMessages.Contains(error) || error.StartsWith("في تسكير", StringComparison.Ordinal))
            return Problem(StatusCodes.Status409Conflict, error);
        return Problem(StatusCodes.Status400BadRequest, error);
    }

    public static IResult Problem(int status, string detail) => Results.Problem(detail: detail, statusCode: status);
}
