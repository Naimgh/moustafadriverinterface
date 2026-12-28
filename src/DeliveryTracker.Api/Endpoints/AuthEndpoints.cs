using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace DeliveryTracker.Api.Endpoints;

internal static class AuthEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // Token for the X-XSRF-TOKEN header. Ask again after login and logout.
        api.MapGet("/antiforgery", (HttpContext http, IAntiforgery antiforgery) =>
                TypedResults.Ok(new AntiforgeryDto(antiforgery.GetAndStoreTokens(http).RequestToken!)))
            .AllowAnonymous();

        var auth = api.MapGroup("/auth");

        auth.MapGet("/setup-status", async (UserService users) =>
                TypedResults.Ok(new SetupStatusDto(!await users.AnyUsersAsync())))
            .AllowAnonymous();

        // First admin, only while there are no users at all.
        auth.MapPost("/setup", async (SetupInput input, UserService users, UserManager<AppUser> userManager, SignInManager<AppUser> signIn) =>
            {
                if (await users.AnyUsersAsync())
                    return ApiResults.Problem(StatusCodes.Status409Conflict, "في مستخدمين من قبل. فوت من صفحة الدخول.");

                var userName = (input.UserName ?? string.Empty).Trim();
                var error = await users.CreateAsync(input.FullName, userName, input.Password, AppRoles.Admin);
                if (error is not null) return ApiResults.From(error);

                var user = await userManager.FindByNameAsync(userName);
                if (user is not null) await signIn.SignInAsync(user, isPersistent: true);
                return Results.NoContent();
            })
            .AllowAnonymous()
            .RequireRateLimiting(ApiSetup.LoginPolicy);

        auth.MapPost("/login", async (LoginInput input, SignInManager<AppUser> signIn) =>
            {
                var result = await signIn.PasswordSignInAsync(
                    (input.UserName ?? string.Empty).Trim(), input.Password ?? string.Empty, input.RememberMe, lockoutOnFailure: true);

                if (result.Succeeded) return Results.NoContent();
                return ApiResults.Problem(StatusCodes.Status401Unauthorized, result.IsLockedOut
                    ? "الحساب مقفول هلّق (محاولات غلط كتير أو موقوف). جرّب بعد شوي أو احكي المدير."
                    : "اسم المستخدم أو كلمة السر غلط.");
            })
            .AllowAnonymous()
            .RequireRateLimiting(ApiSetup.LoginPolicy);

        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        api.MapGet("/me", async (HttpContext http, UserManager<AppUser> userManager, SettingsService settings, IClock clock) =>
        {
            var user = await userManager.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();
            return TypedResults.Ok(new MeDto(
                user.Id,
                user.UserName ?? string.Empty,
                user.FullName,
                http.User.IsInRole(AppRoles.Admin),
                DateOnly.FromDateTime(clock.Today),
                SettingsDto.From(await settings.GetAsync())));
        });
    }
}
