using Microsoft.AspNetCore.Antiforgery;

namespace DeliveryTracker.Api.Security;

/// <summary>
/// حماية من CSRF: كل طلب بيغيّر شي (POST, PUT, PATCH, DELETE) لازم يبعت الهيدر X-XSRF-TOKEN
/// اللي بيجي من GET /api/v1/antiforgery. بعد الدخول لازم ينطلب توكن جديد.
/// </summary>
internal sealed class AntiforgeryHeaderFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
            return await next(context);

        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(
                title: "Antiforgery",
                detail: "انتهت صلاحية الصفحة. حدّث الصفحة وجرّب مرّة تانية.",
                statusCode: StatusCodes.Status400BadRequest);
        }
        return await next(context);
    }
}
