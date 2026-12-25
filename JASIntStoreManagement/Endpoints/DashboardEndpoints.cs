using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Security;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Endpoints;

public static class DashboardEndpoints
{
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder group)
    {
        group.RequireAuthorization();
        group.AddEndpointFilter<StoreRequestFilter>();
        group.MapGet("", GetAsync);
        group.MapGet("/month-pace", MonthPaceAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);
        return group;
    }

    public static Task<DashboardData> GetAsync(bool? includeForecast, HttpContext context, InventoryService inventory)
    {
        return inventory.DashboardAsync(context.User, context.RequestAborted, includeForecast ?? true);
    }

    public static Task<DashboardMonthPaceResult> MonthPaceAsync(HttpContext context, InventoryService inventory)
    {
        return inventory.LoadDashboardMonthPaceAsync(context.User, context.RequestAborted);
    }
}
