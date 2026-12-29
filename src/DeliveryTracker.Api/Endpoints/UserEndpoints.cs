using DeliveryTracker.Core.Data.Entities;
using DeliveryTracker.Core.Services;
using Microsoft.AspNetCore.Identity;

namespace DeliveryTracker.Api.Endpoints;

/// <summary>User management, admins only.</summary>
internal static class UserEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/users").RequireAuthorization(ApiSetup.AdminPolicy);

        group.MapGet("", async (UserService users) => TypedResults.Ok(await users.GetAllAsync()));

        group.MapPost("", async (CreateUserInput input, UserService users) =>
            ApiResults.From(await users.CreateAsync(input.FullName, input.UserName, input.Password, input.Role ?? AppRoles.Staff)));

        group.MapPut("/{id}", async (string id, UpdateUserInput input, UserService users) =>
            ApiResults.From(await users.UpdateAsync(id, input.FullName, input.Role ?? AppRoles.Staff)));

        group.MapPost("/{id}/reset-password", async (string id, PasswordInput input, UserService users) =>
            ApiResults.From(await users.ResetPasswordAsync(id, input.Password)));

        group.MapPatch("/{id}/disabled", async (string id, DisabledInput input, HttpContext http, UserManager<AppUser> manager, UserService users) =>
            ApiResults.From(await users.SetDisabledAsync(id, input.Disabled, manager.GetUserId(http.User))));

        group.MapDelete("/{id}", async (string id, HttpContext http, UserManager<AppUser> manager, UserService users) =>
            ApiResults.From(await users.DeleteAsync(id, manager.GetUserId(http.User))));
    }
}
