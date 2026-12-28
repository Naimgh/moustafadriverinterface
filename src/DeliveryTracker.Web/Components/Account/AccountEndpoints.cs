using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace DeliveryTracker.Web.Components.Account;

/// <summary>
/// الدخول والخروج وإنشاء أوّل مدير. هودي endpoints عادية (مش صفحات تفاعلية)
/// لأنو الكوكي تبع الدخول لازم ينحط برد HTTP عادي.
/// عناوينها غير عناوين الصفحات (/account/login و /account/setup) لأنو صفحات Blazor كمان بتقبل POST.
/// </summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var account = endpoints.MapGroup("/account");

        // ---------- الدخول ----------
        account.MapPost("/signin", async (HttpContext http, IAntiforgery antiforgery, SignInManager<AppUser> signIn) =>
        {
            if (!await IsValidFormAsync(http, antiforgery))
                return Results.Redirect("/account/login");

            var form = await http.Request.ReadFormAsync();
            var userName = form["userName"].ToString().Trim();
            var password = form["password"].ToString();
            var rememberMe = form["rememberMe"] == "true";
            var returnUrl = SafeReturnUrl(form["returnUrl"]);

            var result = await signIn.PasswordSignInAsync(userName, password, rememberMe, lockoutOnFailure: true);
            if (result.Succeeded)
                return Results.LocalRedirect(returnUrl);

            var error = result.IsLockedOut ? "locked" : "invalid";
            return Results.Redirect(
                $"/account/login?error={error}&user={Uri.EscapeDataString(userName)}&returnUrl={Uri.EscapeDataString(returnUrl)}");
        });

        // ---------- أوّل مدير (بيشتغل بس إذا ما في ولا مستخدم) ----------
        account.MapPost("/create-admin", async (
            HttpContext http,
            IAntiforgery antiforgery,
            UserService users,
            UserManager<AppUser> userManager,
            SignInManager<AppUser> signIn) =>
        {
            if (!await IsValidFormAsync(http, antiforgery))
                return Results.Redirect("/account/setup");

            if (await users.AnyUsersAsync())
                return Results.Redirect("/account/login");

            var form = await http.Request.ReadFormAsync();
            var fullName = form["fullName"].ToString();
            var userName = form["userName"].ToString().Trim();
            var password = form["password"].ToString();
            var confirm = form["confirm"].ToString();

            string? error = password != confirm
                ? "كلمتين السر مش متطابقين."
                : await users.CreateAsync(fullName, userName, password, AppRoles.Admin);

            if (error is not null)
            {
                return Results.Redirect(
                    $"/account/setup?error={Uri.EscapeDataString(error)}&user={Uri.EscapeDataString(userName)}&name={Uri.EscapeDataString(fullName)}");
            }

            var user = await userManager.FindByNameAsync(userName);
            if (user is not null)
                await signIn.SignInAsync(user, isPersistent: true);

            return Results.Redirect("/");
        });

        // ---------- الخروج ----------
        account.MapPost("/logout", async (HttpContext http, IAntiforgery antiforgery, SignInManager<AppUser> signIn) =>
        {
            if (await IsValidFormAsync(http, antiforgery))
                await signIn.SignOutAsync();

            return Results.Redirect("/account/login");
        });

        return endpoints;
    }

    private static async Task<bool> IsValidFormAsync(HttpContext http, IAntiforgery antiforgery)
    {
        if (!http.Request.HasFormContentType) return false;
        try
        {
            await antiforgery.ValidateRequestAsync(http);
            return true;
        }
        catch (AntiforgeryValidationException)
        {
            return false;
        }
    }

    /// <summary>بس روابط داخلية: ما منرجّع المستخدم على موقع تاني.</summary>
    private static string SafeReturnUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "/";
        if (!url.StartsWith('/') || url.StartsWith("//") || url.StartsWith("/\\")) return "/";
        return url;
    }
}
