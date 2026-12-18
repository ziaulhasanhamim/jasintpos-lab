namespace JASIntStoreManagement.Endpoints;

public static class ItemEndpoints
{
    public static RouteGroupBuilder MapItemEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("", SearchAsync);
        group.MapPost("", CreateAsync);
        group.MapPut("/{id:int}", UpdateAsync);
        group.MapGet("/categories", CategoriesAsync);
        group.MapPost("/categories", SaveCategoryAsync);
        group.MapGet("/attributes", AttributesAsync);
        group.MapPost("/attributes", SaveAttributeAsync);
        group.MapPost("/bulk-edit", BulkEditAsync);
        group.MapGet("/intelligence", IntelligenceAsync);
        group.MapGet("/valuation", ValuationAsync);

        return group;
    }

    public static Task<IReadOnlyList<ItemRow>> SearchAsync(
        string? search,
        int? locationId,
        HttpContext context,
        InventoryService inventory)
    {
        return inventory.ListAsync(context.User, search, ct: context.RequestAborted, locationId: locationId, stockedOnly: true);
    }

    public static async Task<ItemRow> CreateAsync(
        ProductInput input,
        HttpContext context,
        InventoryService inventory)
    {
        var id = await inventory.SaveProductAsync(context.User, null, input, context.RequestAborted);
        var item = await inventory.FindAsync(context.User, id, context.RequestAborted);

        return item!.Item;
    }

    public static async Task<IResult> UpdateAsync(
        int id,
        ProductInput input,
        HttpContext context,
        InventoryService inventory)
    {
        await inventory.SaveProductAsync(context.User, id, input, context.RequestAborted);
        var item = await inventory.FindAsync(context.User, id, context.RequestAborted);
        return item is null ? Results.NotFound(new InventoryApiError("Product not found.")) : Results.Ok(item.Item);
    }

    public static Task<IReadOnlyList<Lookup>> CategoriesAsync(HttpContext context, InventoryService inventory) =>
        inventory.CategoriesAsync(context.User, context.RequestAborted);

    public static Task<int> SaveCategoryAsync(CategoryInput input, HttpContext context, InventoryService inventory) =>
        inventory.SaveCategoryAsync(context.User, input, context.RequestAborted);

    public static Task<IReadOnlyList<ProductAttributeDefinitionOption>> AttributesAsync(HttpContext context, InventoryService inventory) =>
        inventory.AttributeDefinitionsAsync(context.User, context.RequestAborted);

    public static Task<int> SaveAttributeAsync(ProductAttributeDefinitionInput input, HttpContext context, InventoryService inventory) =>
        inventory.SaveAttributeDefinitionAsync(context.User, input, context.RequestAborted);

    public static async Task<IResult> BulkEditAsync(BulkEditInput input, HttpContext context, InventoryService inventory)
    {
        var updated = await inventory.BulkUpdateProductsAsync(context.User, input, context.RequestAborted);
        return Results.Ok(new { updated });
    }

    public static Task<StockIntelligenceReportData> IntelligenceAsync(
        int? locationId,
        bool? forceRefresh,
        HttpContext context,
        StockIntelligenceService intelligence) =>
        intelligence.GetStockIntelligenceAsync(context.User, locationId, forceRefresh ?? false, context.RequestAborted);

    public static Task<InventoryValueReport> ValuationAsync(
        int? supplierId,
        int? locationId,
        int? categoryId,
        string? search,
        string? sort,
        int? page,
        int? pageSize,
        HttpContext context,
        InventoryValuation valuation) =>
        valuation.ReadAsync(
            context.User,
            supplierId,
            locationId,
            search,
            Math.Max(1, page ?? 1),
            context.RequestAborted,
            sort,
            Math.Clamp(pageSize ?? 30, 1, 100),
            categoryId);
}
