using JASIntStoreManagement.Client.DTOs;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Endpoints;

public static class ServicingEndpoints
{
    public sealed record VoidServicingRequest(string Reason);
    public sealed record DepositServicingRequest(DateOnly Date, int LocationId);

    public static RouteGroupBuilder MapServicingEndpoints(this RouteGroupBuilder group)
    {
        group.RequireAuthorization(AppPolicies.ManageServicing);
        group.AddEndpointFilter<StoreRequestFilter>();

        group.MapGet("", ReadPageAsync);
        group.MapGet("/technicians", TechniciansAsync);
        group.MapPost("/technicians", SaveTechnicianAsync);
        group.MapPost("/entries", SaveEntryAsync);
        group.MapPost("/entries/{id:int}/void", VoidEntryAsync);
        group.MapPost("/deposit-profit", DepositProfitAsync);
        group.MapGet("/report", ReportAsync);

        return group;
    }

    public static Task<MobileServicingPageData> ReadPageAsync(
        int? locationId, DateOnly? date, HttpContext context, ServicingService servicing) =>
        servicing.GetMobileServicingPageDataAsync(context.User, locationId, context.RequestAborted, date);

    public static Task<IReadOnlyList<TechnicianDto>> TechniciansAsync(
        bool? includeArchived, ServicingService servicing, CancellationToken ct) =>
        servicing.GetTechniciansAsync(includeArchived ?? false, ct);

    public static async Task<IResult> SaveTechnicianAsync(
        TechnicianInput input, HttpContext context, ServicingService servicing)
    {
        var id = await servicing.SaveTechnicianAsync(context.User, input, context.RequestAborted);
        return Results.Ok(new { id });
    }

    public static async Task<IResult> SaveEntryAsync(
        MobileServicingEntryInput input, HttpContext context, ServicingService servicing)
    {
        var id = await servicing.SaveMobileServicingEntryAsync(context.User, input, context.RequestAborted);
        return Results.Ok(new { id });
    }

    public static async Task<IResult> VoidEntryAsync(
        int id, VoidServicingRequest input, HttpContext context, ServicingService servicing)
    {
        await servicing.VoidMobileServicingEntryAsync(context.User, id, input.Reason, context.RequestAborted);
        return Results.NoContent();
    }

    public static async Task<IResult> DepositProfitAsync(
        DepositServicingRequest input, HttpContext context, ServicingService servicing)
    {
        var (depositedAmount, entriesCount) = await servicing.DepositServicingProfitAsync(
            context.User, input.Date, input.LocationId, context.RequestAborted);
        return Results.Ok(new { depositedAmount, entriesCount });
    }

    public static Task<ServicingReportData> ReportAsync(
        DateOnly? startDate, DateOnly? endDate, int? locationId, int? technicianId, string? search,
        HttpContext context, ServicingService servicing, IConfiguration configuration)
    {
        var today = AccountingCalendar.Today(configuration);
        var start = startDate ?? today.AddDays(-29);
        var end = endDate ?? today;
        return servicing.GetServicingReportAsync(context.User, start, end, locationId, technicianId, search, context.RequestAborted);
    }
}
