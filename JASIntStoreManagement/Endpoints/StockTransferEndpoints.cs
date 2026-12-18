namespace JASIntStoreManagement.Endpoints;

public static class StockTransferEndpoints
{
    public static RouteGroupBuilder MapStockTransferEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);
        return group;
    }

    public static Task<PagedResult<TransferRow>> ListAsync(
        HttpContext context,
        StockTransferService transfers,
        int page = 1,
        int pageSize = 30)
    {
        return transfers.HistoryPageAsync(context.User, Math.Max(1, page), Math.Clamp(pageSize, 1, 100), context.RequestAborted);
    }

    public static Task<TransferResult> CreateAsync(
        TransferCommand command, HttpContext context, StockTransferService transfers)
    {
        return transfers.TransferItemsAsync(context.User, command, context.RequestAborted);
    }
}
