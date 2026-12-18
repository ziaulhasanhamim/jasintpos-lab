namespace JASIntStoreManagement.Endpoints;

public static class SupplierEndpoints
{
    public static RouteGroupBuilder MapSupplierEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("", ListAsync);
        group.MapGet("/{id:int}", DetailAsync);
        group.MapPost("", CreateAsync);
        group.MapPost("/pay", PayAsync);

        return group;
    }

    public static Task<PagedResult<SupplierRow>> ListAsync(
        string? search,
        string? balanceFilter,
        string? sort,
        int? page,
        int? pageSize,
        HttpContext context,
        SupplierService suppliers)
    {
        return suppliers.PageAsync(
            context.User,
            search,
            Math.Max(1, page ?? 1),
            Math.Clamp(pageSize ?? 30, 1, 100),
            context.RequestAborted,
            balanceFilter,
            sort);
    }

    public static async Task<IResult> DetailAsync(
        int id,
        int? page,
        int? pageSize,
        HttpContext context,
        SupplierService suppliers)
    {
        var detail = await suppliers.DetailAsync(
            context.User,
            id,
            context.RequestAborted,
            Math.Max(1, page ?? 1),
            Math.Clamp(pageSize ?? 30, 1, 100));

        return detail is null
            ? Results.NotFound(new InventoryApiError("Supplier not found."))
            : Results.Ok(detail);
    }

    public static Task<int> CreateAsync(
        SupplierInput input,
        HttpContext context,
        InventoryService inventory)
    {
        return inventory.AddSupplierAsync(
            context.User,
            input.Name,
            input.Phone,
            input.OpeningDue,
            context.RequestAborted);
    }

    public static Task<int> PayAsync(
        SupplierPaymentInput input,
        HttpContext context,
        SupplierService suppliers)
    {
        return suppliers.PayAsync(context.User, input, context.RequestAborted);
    }
}
