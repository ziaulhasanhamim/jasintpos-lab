using JASIntStoreManagement.Client.DTOs;
using JASIntStoreManagement.Security;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Endpoints;

public static class CashDrawerEndpoints
{
    public static RouteGroupBuilder MapCashDrawerEndpoints(this RouteGroupBuilder group)
    {
        group.RequireAuthorization();
        group.AddEndpointFilter<StoreRequestFilter>();
        group.MapGet("", ReadAsync);
        group.MapPost("/select-location", SelectLocationAsync);
        group.MapPost("/open", OpenAsync).RequireAuthorization(AppPolicies.ManageDrawer);
        group.MapPost("/close", CloseAsync).RequireAuthorization(AppPolicies.ManageDrawer);
        group.MapPost("/count", SubmitCountAsync).RequireAuthorization(AppPolicies.ManageDrawer);
        group.MapPost("/accept-variance", AcceptVarianceAsync).RequireAuthorization(AppPolicies.ManageCashTransfers);
        group.MapDelete("/count/{id:int}", DeleteCountAsync).RequireAuthorization(AppPolicies.ManageUsers);
        group.MapPost("/transfer", TransferAsync).RequireAuthorization(AppPolicies.ManageCashTransfers);
        group.MapPost("/adjust", AdjustAsync).RequireAuthorization(AppPolicies.ManageCashTransfers);
        return group;
    }

    public static Task<CashDrawerPage> ReadAsync(
        int? sessionId,
        int? movementPage,
        int? sessionPage,
        int? pageSize,
        int? countsPage,
        DateOnly? countsFrom,
        DateOnly? countsTo,
        HttpContext context,
        CashDrawerService drawer)
    {
        return drawer.ReadAsync(
            context.User,
            sessionId,
            context.RequestAborted,
            Math.Max(1, movementPage ?? 1),
            Math.Max(1, sessionPage ?? 1),
            Math.Clamp(pageSize ?? 30, 1, 100),
            Math.Max(1, countsPage ?? 1),
            countsFrom,
            countsTo);
    }

    public static async Task<IResult> SelectLocationAsync(
        SelectLocationRequest input,
        HttpContext context,
        CashDrawerService drawer)
    {
        await drawer.SelectLocationAsync(context.User, input.LocationId, context.RequestAborted);
        return Results.NoContent();
    }

    public static Task<int> OpenAsync(OpenCashInput input, HttpContext context, CashDrawerService drawer)
    {
        return drawer.OpenAsync(context.User, input, context.RequestAborted);
    }

    public static async Task<IResult> CloseAsync(CloseCashInput input, HttpContext context, CashDrawerService drawer)
    {
        await drawer.CloseAsync(context.User, input, context.RequestAborted);
        return Results.NoContent();
    }

    public static Task<int> SubmitCountAsync(CashCountInput input, HttpContext context, CashDrawerService drawer)
    {
        return drawer.SubmitCountAsync(context.User, input, context.RequestAborted);
    }

    public static async Task<IResult> AcceptVarianceAsync(
        AcceptVarianceInput input,
        HttpContext context,
        CashDrawerService drawer)
    {
        await drawer.AcceptVarianceAsync(context.User, input, context.RequestAborted);
        return Results.NoContent();
    }

    public static async Task<IResult> DeleteCountAsync(
        int id,
        HttpContext context,
        CashDrawerService drawer)
    {
        await drawer.DeleteCountAsync(context.User, id, context.RequestAborted);
        return Results.NoContent();
    }

    public static async Task<IResult> TransferAsync(
        CashTransferInput input,
        HttpContext context,
        CashDrawerService drawer)
    {
        await drawer.TransferAsync(context.User, input, context.RequestAborted);
        return Results.NoContent();
    }

    public static async Task<IResult> AdjustAsync(CashAdjustmentInput input, HttpContext context, CashDrawerService drawer)
    {
        await drawer.AdjustAsync(context.User, input, context.RequestAborted);
        return Results.NoContent();
    }
}
