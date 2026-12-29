using DeliveryTracker.Core.Services;
using Microsoft.AspNetCore.Diagnostics;

namespace DeliveryTracker.Api.Security;

/// <summary>
/// أي خطأ مش متوقّع: رسالة عامة للمستخدم، والتفاصيل بالـ logs بس (بدون بيانات الزباين).
/// </summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problems, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        int status;
        string detail;
        if (exception is UnauthorizedAccessException)
        {
            status = StatusCodes.Status403Forbidden;
            detail = AppRoles.AdminOnlyMessage;
        }
        else if (exception is BadHttpRequestException bad)
        {
            status = bad.StatusCode;
            detail = "الطلب مش صحيح.";
        }
        else
        {
            logger.LogError(exception, "Unhandled error on {Method} {Path} (trace {TraceId})",
                http.Request.Method, http.Request.Path, http.TraceIdentifier);
            status = StatusCodes.Status500InternalServerError;
            detail = "صار خطأ بالسيرفر. جرّب كمان شوي.";
        }

        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = status, Detail = detail },
            Exception = exception,
        });
    }
}
