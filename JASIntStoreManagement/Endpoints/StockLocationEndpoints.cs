namespace JASIntStoreManagement.Endpoints;

public static class StockLocationEndpoints
{
    public static RouteGroupBuilder MapStockLocationEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);
        group.MapPut("/{id:int}", UpdateSellingAsync);

        return group;
    }

    public sealed record UpdateLocationSellingInput(bool CanSell);

    public static Task<IReadOnlyList<LocationRow>> ListAsync(
        HttpContext context,
        StockTransferService transfers)
    {
        return transfers.LocationsAsync(context.User, context.RequestAborted);
    }

    public static Task<int> CreateAsync(
        LocationInput input,
        HttpContext context,
        InventoryService inventory)
    {
        return inventory.AddLocationAsync(context.User, input.Name, context.RequestAborted, input.CanSell);
    }

    public static async Task<IResult> UpdateSellingAsync(
        int id,
        UpdateLocationSellingInput input,
        HttpContext context,
        StockTransferService transfers)
    {
        await transfers.SetSellingAsync(context.User, id, input.CanSell, context.RequestAborted);
        return Results.NoContent();
    }
}
