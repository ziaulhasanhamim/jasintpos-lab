using JASIntStoreManagement.Client.DTOs;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Endpoints;

public static class CatalogEndpoints
{
    public static RouteGroupBuilder MapCatalogEndpoints(this RouteGroupBuilder group)
    {
        group.RequireAuthorization();
        group.AddEndpointFilter<StoreRequestFilter>();
        group.MapGet("", ListAsync);
        group.MapGet("/{id:int}", DetailAsync);
        group.MapGet("/categories", CategoriesAsync);
        group.MapGet("/locations", LocationsAsync);
        group.MapGet("/suppliers", SuppliersAsync);
        return group;
    }

    public static async Task<PagedResult<ItemRow>> ListAsync(
        string? search,
        int? locationId,
        int? categoryId,
        int? supplierId,
        bool? stockedOnly,
        string? sort,
        int? page,
        int? pageSize,
        HttpContext context,
        InventoryService inventory,
        decimal? minStock = null,
        decimal? maxStock = null,
        bool? lowStockOnly = null,
        bool? nonStockedOnly = null)
    {
        var currentPage = Math.Max(1, page ?? 1);
        var currentSize = Math.Clamp(pageSize ?? 30, 1, 100);
        var onlyStocked = stockedOnly ?? false;
        var onlyLow = lowStockOnly ?? false;
        var onlyNonStocked = nonStockedOnly ?? false;
        var items = await inventory.ListAsync(
            context.User,
            search,
            currentPage,
            context.RequestAborted,
            locationId,
            onlyStocked,
            sort,
            currentSize,
            categoryId,
            supplierId,
            minStock,
            maxStock,
            lowStockOnly: onlyLow,
            nonStockedOnly: onlyNonStocked);
        var total = await inventory.CountAsync(
            context.User,
            search,
            context.RequestAborted,
            locationId,
            onlyStocked,
            categoryId,
            supplierId,
            minStock,
            maxStock,
            lowStockOnly: onlyLow,
            nonStockedOnly: onlyNonStocked);

        return new PagedResult<ItemRow>(items, new PageInfo(currentPage, currentSize, total));
    }

    public static async Task<IResult> DetailAsync(
        int id,
        int? locationId,
        int? page,
        HttpContext context,
        InventoryService inventory)
    {
        var detail = await inventory.FindForLocationAsync(
            context.User,
            id,
            locationId,
            context.RequestAborted,
            Math.Max(1, page ?? 1));

        return detail is null
            ? Results.NotFound(new InventoryApiError("Product not found."))
            : Results.Ok(detail);
    }

    public static Task<IReadOnlyList<Lookup>> CategoriesAsync(HttpContext context, InventoryService inventory) =>
        inventory.CategoriesAsync(context.User, context.RequestAborted);

    public static Task<ItemLocationOptions> LocationsAsync(HttpContext context, InventoryService inventory) =>
        inventory.ItemLocationsAsync(context.User, context.RequestAborted);

    public static Task<IReadOnlyList<Lookup>> SuppliersAsync(HttpContext context, InventoryService inventory) =>
        inventory.SuppliersAsync(context.User, context.RequestAborted);
}
