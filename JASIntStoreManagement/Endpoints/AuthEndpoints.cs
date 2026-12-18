using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using JASIntStoreManagement.Client.DTOs;
using JASIntStoreManagement.Client.Security;
using JASIntStoreManagement.Persistence;
using JASIntStoreManagement.Persistence.Entities;
using JASIntStoreManagement.Security;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Endpoints;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/antiforgery", GetAntiforgeryToken).AllowAnonymous();
        group.MapPost("/login", LoginAsync).AllowAnonymous();
        group.MapPost("/logout", LogoutAsync).RequireAuthorization();
        group.MapGet("/me", MeAsync).RequireAuthorization();
        group.MapPost("/change-password", ChangePasswordAsync).RequireAuthorization();
        group.MapGet("/working-date", GetWorkingDateAsync).RequireAuthorization();
        group.MapPost("/working-date", SetWorkingDateAsync).RequireAuthorization();
        return group;
    }

    public sealed record WorkingDateRequest(DateOnly Date, decimal? OpeningCash = null);

    public static AntiforgeryResponse GetAntiforgeryToken(HttpContext context, IAntiforgery antiforgery)
    {
        context.Response.Headers.CacheControl = "no-store";
        return new(antiforgery.GetAndStoreTokens(context).RequestToken!);
    }

    public static async Task<IResult> LoginAsync(
        LoginRequest input,
        SignInManager<User> signInManager,
        UserManager<User> userManager,
        AppDbContext db,
        AppSettingsService appSettings,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Username) || string.IsNullOrEmpty(input.Password))
        {
            return Results.BadRequest(new InventoryApiError("Username and password are required."));
        }

        var username = input.Username.Trim();
        var result = await signInManager.PasswordSignInAsync(username, input.Password, input.RememberMe, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return Results.Json(
                new InventoryApiError("This account is temporarily locked. Try again later or contact an admin."),
                statusCode: StatusCodes.Status423Locked);
        }

        if (!result.Succeeded)
        {
            return Results.Json(
                new InventoryApiError("The username or password is incorrect."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var user = await userManager.FindByNameAsync(username);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var payload = await BuildUserResponseAsync(user, userManager, db, appSettings, ct);
        return Results.Ok(payload);
    }

    public static async Task<IResult> LogoutAsync(SignInManager<User> signInManager)
    {
        await signInManager.SignOutAsync();
        return Results.NoContent();
    }

    public static async Task<IResult> MeAsync(
        HttpContext context,
        UserManager<User> userManager,
        AppDbContext db,
        AppSettingsService appSettings,
        CancellationToken ct)
    {
        var userIdStr = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
        {
            return Results.Unauthorized();
        }

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var payload = await BuildUserResponseAsync(user, userManager, db, appSettings, ct);
        return Results.Ok(payload);
    }

    public static async Task<IResult> ChangePasswordAsync(
        ChangePasswordInput input,
        HttpContext context,
        UserAdministration userAdmin)
    {
        var result = await userAdmin.ChangeOwnPasswordAsync(
            context.User,
            input.CurrentPassword,
            input.NewPassword,
            input.ConfirmPassword);
        if (!result.Succeeded)
        {
            var message = string.Join(" ", result.Errors.Select(e => e.Description));
            return Results.BadRequest(new InventoryApiError(string.IsNullOrWhiteSpace(message) ? "Unable to change password." : message));
        }
        return Results.NoContent();
    }

    public static async Task<IResult> GetWorkingDateAsync(HttpContext context, ClosingService closings)
    {
        var date = await closings.SelectedAsync(context.User, context.RequestAborted);
        return Results.Ok(new { date });
    }

    public static async Task<IResult> SetWorkingDateAsync(WorkingDateRequest input, HttpContext context, ClosingService closings)
    {
        await closings.SelectAsync(context.User, input.Date, context.RequestAborted, input.OpeningCash);
        return Results.Ok(new { date = input.Date });
    }

    private static async Task<AuthUserResponse> BuildUserResponseAsync(
        User user,
        UserManager<User> userManager,
        AppDbContext db,
        AppSettingsService appSettings,
        CancellationToken ct)
    {
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        var policies = new List<string>();
        foreach (var (policyName, _, _) in RolePermissionService.ConfigurablePolicies)
        {
            if (await RolePermissionService.HasPolicyForRolesAsync(db, roles, policyName, ct))
            {
                policies.Add(policyName);
            }
        }

        if (roles.Contains(AppRoles.Admin))
        {
            policies.Add(AppPolicies.ManageUsers);
            policies.Add(AppPolicies.VoidSale);
        }

        var settings = await appSettings.GetAsync(ct);

        return new AuthUserResponse(
            user.Id,
            user.UserName ?? string.Empty,
            roles,
            policies.Distinct(StringComparer.Ordinal).ToArray(),
            user.CashLocationId,
            settings.StoreName,
            settings.StoreSubtitle,
            settings.CurrencyCode,
            user.MustChangePassword);
    }
}
