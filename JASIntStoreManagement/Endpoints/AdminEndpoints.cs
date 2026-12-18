using JASIntStoreManagement.Client.DTOs;
using JASIntStoreManagement.Client.Security;
using JASIntStoreManagement.Persistence;
using JASIntStoreManagement.Services;
using Microsoft.EntityFrameworkCore;

namespace JASIntStoreManagement.Endpoints;

public static class AdminEndpoints
{
    public sealed record RolePermissionToggle(string RoleName, string PolicyName, bool Granted);
    public sealed record RolePermissionsUpdateRequest(List<RolePermissionToggle> Grants);
    public sealed record AuditLogRow(
        int Id,
        string RecordType,
        int RecordId,
        string Action,
        string Reason,
        string Before,
        string After,
        DateTimeOffset CreatedAt,
        string CreatedBy);

    public static RouteGroupBuilder MapAdminEndpoints(this RouteGroupBuilder group)
    {
        group.RequireAuthorization(AppPolicies.ManageUsers);
        group.AddEndpointFilter<StoreRequestFilter>();

        group.MapGet("/settings", GetSettingsAsync);
        group.MapPut("/settings", SaveSettingsAsync);
        group.MapPost("/settings/reset", ResetSettingsAsync);

        group.MapGet("/users", UsersAsync);
        group.MapPost("/users", CreateUserAsync);
        group.MapPut("/users/{id:int}", UpdateUserAsync);
        group.MapGet("/roles/permissions", RolePermissionsAsync);
        group.MapPut("/roles/permissions", SaveRolePermissionsAsync);

        group.MapGet("/trading-calendar", TradingCalendarAsync);
        group.MapPost("/trading-calendar/closed", MarkClosedDayAsync);
        group.MapDelete("/trading-calendar/closed/{id:int}", RemoveClosedDayAsync);

        group.MapGet("/audit", AuditAsync);

        return group;
    }

    public static Task<AppCustomizationSettings> GetSettingsAsync(AppSettingsService settings, CancellationToken ct) =>
        settings.GetAsync(ct);

    public static Task<AppCustomizationSettings> SaveSettingsAsync(
        AppCustomizationInput input, HttpContext context, AppSettingsService settings) =>
        settings.SaveAsync(context.User, input, context.RequestAborted);

    public static Task<AppCustomizationSettings> ResetSettingsAsync(
        HttpContext context, AppSettingsService settings) =>
        settings.ResetToDefaultsAsync(context.User, context.RequestAborted);

    public static Task<PagedResult<UserListItem>> UsersAsync(
        int? page, int? pageSize, HttpContext context, UserAdministration users) =>
        users.PageAsync(context.User, Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? 30, 1, 100), context.RequestAborted);

    public static Task<IResult> CreateUserAsync(
        UserEditorInput input, HttpContext context, UserAdministration users) =>
        SaveUserInternalAsync(null, input, context, users);

    public static Task<IResult> UpdateUserAsync(
        int id, UserEditorInput input, HttpContext context, UserAdministration users) =>
        SaveUserInternalAsync(id, input, context, users);

    private static async Task<IResult> SaveUserInternalAsync(
        int? id, UserEditorInput input, HttpContext context, UserAdministration users)
    {
        var result = await users.SaveAsync(
            context.User,
            id,
            input.Username,
            input.Password,
            input.Role,
            input.MustChangePassword,
            input.CashLocationId);

        if (!result.Succeeded)
        {
            var msg = string.Join(" ", result.Errors.Select(e => e.Description));
            return Results.BadRequest(new InventoryApiError(string.IsNullOrWhiteSpace(msg) ? "Could not save user." : msg));
        }

        return Results.NoContent();
    }

    public static Task<IReadOnlyList<RolePermissionMatrixRow>> RolePermissionsAsync(
        HttpContext context, UserAdministration users) =>
        users.GetRolePermissionsAsync(context.User, context.RequestAborted);

    public static async Task<IResult> SaveRolePermissionsAsync(
        RolePermissionsUpdateRequest input, HttpContext context, UserAdministration users)
    {
        var granted = new HashSet<(string RoleName, string PolicyName)>();
        foreach (var item in input.Grants)
        {
            if (item.Granted)
            {
                granted.Add((item.RoleName, item.PolicyName));
            }
        }
        await users.SaveRolePermissionsAsync(context.User, granted, context.RequestAborted);
        return Results.NoContent();
    }

    public static Task<TradingCalendarPageData> TradingCalendarAsync(
        int? year, HttpContext context, TradingCalendarService calendar) =>
        calendar.GetTradingCalendarPageDataAsync(context.User, year, context.RequestAborted);

    public static Task<NonTradingDayDto> MarkClosedDayAsync(
        MarkNonTradingDayInput input, HttpContext context, TradingCalendarService calendar) =>
        calendar.MarkNonTradingDayAsync(context.User, input, context.RequestAborted);

    public static async Task<IResult> RemoveClosedDayAsync(
        int id, HttpContext context, TradingCalendarService calendar)
    {
        await calendar.RemoveNonTradingDayAsync(context.User, id, context.RequestAborted);
        return Results.NoContent();
    }

    public static async Task<PagedResult<AuditLogRow>> AuditAsync(
        string? recordType, string? search, int? page, int? pageSize,
        HttpContext context, AppDbContext db)
    {
        await StoreAccess.RequireAsync(db, context.User, AppRoles.Admin, context.RequestAborted);
        var currentPage = Math.Max(1, page ?? 1);
        var currentSize = Math.Clamp(pageSize ?? 30, 1, 100);

        var query = db.RecordChanges.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(recordType))
        {
            var rt = recordType.Trim();
            query = query.Where(c => c.RecordType == rt);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(c =>
                c.Reason.ToLower().Contains(term)
                || c.Action.ToLower().Contains(term)
                || c.RecordType.ToLower().Contains(term));
        }

        var ordered = query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Select(c => new AuditLogRow(
                c.Id,
                c.RecordType,
                c.RecordId,
                c.Action,
                c.Reason,
                c.Before,
                c.After,
                c.CreatedAt,
                db.Users.Where(u => u.Id == c.CreatedByUserId).Select(u => u.UserName).FirstOrDefault() ?? "System"));

        return await ordered.ToPageAsync(currentPage, currentSize, context.RequestAborted);
    }
}
