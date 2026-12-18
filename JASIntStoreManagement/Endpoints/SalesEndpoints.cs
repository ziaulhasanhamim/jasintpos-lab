namespace JASIntStoreManagement.Endpoints;

public static class SalesEndpoints
{
    public static RouteGroupBuilder MapSalesEndpoints(this RouteGroupBuilder group)
    {
        group.RequireAuthorization(AppPolicies.MakeSales);
        group.AddEndpointFilter<StoreRequestFilter>();
        group.MapGet("/antiforgery", InventoryEndpoints.GetAntiforgeryToken);
        group.MapGet("/options", OptionsAsync);
        group.MapGet("/items", SearchAsync);
        group.MapGet("/catalog", CatalogAsync);
        group.MapPost("/drafts", SaveDraftAsync);
        group.MapGet("/drafts/{id:guid}", DraftAsync);
        group.MapDelete("/drafts/{id:guid}", DiscardDraftAsync);
        group.MapGet("/receipt/{number}", FindReceiptAsync);
        group.MapGet("/bill/{id:int}", BillAsync);
        group.MapGet("/bill/{id:int}/receipt-text", ReceiptTextAsync);
        group.MapPost("/bill/{id:int}/void", VoidSaleAsync).RequireAuthorization(AppPolicies.VoidSale);
        group.MapPost("/complete", CompleteAsync);
        group.MapPost("/customers", AddCustomerAsync);
        return group;
    }

    public static Task<SalesOptions> OptionsAsync(HttpContext context, SalesService sales)
    {
        return sales.OptionsAsync(context.User, context.RequestAborted);
    }

    public static Task<IReadOnlyList<SalesProduct>> SearchAsync(int locationId, string? search, HttpContext context, SalesService sales)
    {
        return sales.SearchAsync(context.User, locationId, search, context.RequestAborted);
    }

    public static Task<PagedResult<SalesProduct>> CatalogAsync(
        int locationId,
        string? search,
        int? categoryId,
        bool? inStockOnly,
        string? sort,
        int? page,
        int? pageSize,
        HttpContext context,
        SalesService sales)
    {
        return sales.CatalogPageAsync(
            context.User,
            locationId,
            search,
            categoryId,
            inStockOnly ?? false,
            sort,
            Math.Max(1, page ?? 1),
            Math.Clamp(pageSize ?? 24, 1, 100),
            context.RequestAborted);
    }

    public static Task<SalesResult> SaveDraftAsync(SalesCommand command, HttpContext context, SalesService sales)
    {
        return sales.SaveAsync(context.User, command, false, context.RequestAborted);
    }

    public static Task<SalesResult> CompleteAsync(SalesCommand command, HttpContext context, SalesService sales)
    {
        return sales.SaveAsync(context.User, command, true, context.RequestAborted);
    }

    public static async Task<IResult> DraftAsync(Guid id, HttpContext context, SalesService sales)
    {
        var draft = await sales.DraftAsync(context.User, id, context.RequestAborted);
        return draft is null ? Results.NotFound(new InventoryApiError("Draft not found.")) : Results.Ok(draft);
    }

    public static async Task<IResult> FindReceiptAsync(string number, HttpContext context, SalesService sales)
    {
        var bill = await sales.FindReceiptAsync(context.User, number, context.RequestAborted);
        return bill is null ? Results.NotFound(new InventoryApiError("Receipt not found.")) : Results.Ok(bill);
    }

    public static async Task<IResult> BillAsync(int id, HttpContext context, SalesService sales)
    {
        var bill = await sales.BillAsync(context.User, id, context.RequestAborted);
        return bill is null ? Results.NotFound(new InventoryApiError("Invoice not found.")) : Results.Ok(bill);
    }

    public static async Task<IResult> ReceiptTextAsync(
        int id,
        int? width,
        HttpContext context,
        SalesService sales,
        AppSettingsService appSettings)
    {
        var bill = await sales.BillAsync(context.User, id, context.RequestAborted);
        if (bill is null)
        {
            return Results.NotFound(new InventoryApiError("Invoice not found."));
        }

        var settings = await appSettings.GetAsync(context.RequestAborted);
        var cols = width == 58 ? 32 : 48;
        var text = FormatThermalReceipt(bill, settings, cols);
        return Results.Ok(new { bill.Id, ReceiptNumber = bill.Number, WidthMm = cols == 32 ? 58 : 80, Text = text });
    }

    private static string FormatThermalReceipt(SaleBill bill, AppCustomizationSettings settings, int cols)
    {
        var sb = new System.Text.StringBuilder();
        var sep = new string('-', cols);
        var dsep = new string('=', cols);
        var cur = string.IsNullOrWhiteSpace(settings.CurrencyCode) ? "BDT" : settings.CurrencyCode;

        string Center(string s)
        {
            s = s.Trim();
            if (s.Length >= cols) return s[..cols];
            return new string(' ', (cols - s.Length) / 2) + s;
        }

        string Pair(string left, string right)
        {
            var maxLeft = Math.Max(4, cols - right.Length - 1);
            var l = left.Length > maxLeft ? left[..maxLeft] : left;
            var gap = Math.Max(1, cols - l.Length - right.Length);
            return l + new string(' ', gap) + right;
        }

        sb.AppendLine(Center(string.IsNullOrWhiteSpace(settings.StoreName) ? "JAS International" : settings.StoreName));
        if (!string.IsNullOrWhiteSpace(settings.StoreSubtitle)) sb.AppendLine(Center(settings.StoreSubtitle));
        if (!string.IsNullOrWhiteSpace(settings.StoreAddress)) sb.AppendLine(Center(settings.StoreAddress));
        if (!string.IsNullOrWhiteSpace(settings.StorePhone)) sb.AppendLine(Center($"Tel: {settings.StorePhone}"));
        sb.AppendLine(dsep);
        sb.AppendLine(Pair("Receipt:", bill.Number));
        sb.AppendLine(Pair("Date:", bill.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm")));
        sb.AppendLine(Pair("Branch:", bill.Location));
        sb.AppendLine(Pair("Cashier:", bill.Cashier));
        if (!string.IsNullOrWhiteSpace(bill.Customer)) sb.AppendLine(Pair("Customer:", bill.Customer));
        if (bill.IsVoided) sb.AppendLine(Center("*** VOIDED ***"));
        sb.AppendLine(sep);

        foreach (var line in bill.Lines)
        {
            sb.AppendLine(line.Name.Length > cols ? line.Name[..cols] : line.Name);
            var qtyUnit = $"{line.Quantity:0.###} x {line.UnitPrice:N2}";
            var amt = $"{line.Total:N2}";
            sb.AppendLine(Pair("  " + qtyUnit, amt));
        }

        sb.AppendLine(sep);
        sb.AppendLine(Pair("Subtotal", $"{cur} {bill.Subtotal:N2}"));
        if (bill.Discount > 0) sb.AppendLine(Pair("Discount", $"-{cur} {bill.Discount:N2}"));
        if (bill.DeliveryCharge > 0) sb.AppendLine(Pair("Delivery", $"{cur} {bill.DeliveryCharge:N2}"));
        sb.AppendLine(dsep);
        sb.AppendLine(Pair("TOTAL", $"{cur} {bill.Total:N2}"));
        sb.AppendLine(Pair("Paid", $"{cur} {bill.Paid:N2}"));
        var change = Math.Max(0m, bill.Tendered - bill.Paid);
        if (change > 0) sb.AppendLine(Pair("Change", $"{cur} {change:N2}"));
        var due = Math.Max(0m, bill.Total - bill.Paid);
        if (due > 0) sb.AppendLine(Pair("Balance Due", $"{cur} {due:N2}"));

        if (bill.Payments.Length > 0)
        {
            sb.AppendLine(sep);
            foreach (var p in bill.Payments)
            {
                sb.AppendLine(Pair(p.Method.ToString(), $"{cur} {p.Amount:N2}"));
            }
        }

        sb.AppendLine(dsep);
        if (!string.IsNullOrWhiteSpace(settings.InvoiceFooter)) sb.AppendLine(Center(settings.InvoiceFooter));
        sb.AppendLine(Center("Thank you for shopping with us!"));
        return sb.ToString();
    }

    public static async Task<IResult> VoidSaleAsync(
        int id,
        VoidSaleRequest input,
        HttpContext context,
        RecordAdministration records,
        SalesService sales)
    {
        var reason = string.IsNullOrWhiteSpace(input.Reason) ? "Voided from POS" : input.Reason.Trim();
        await records.ChangeAsync(context.User, "sale", id, new RecordCorrectionInput
        {
            Reason = reason,
            ExpectedRevision = input.ExpectedRevision
        }, delete: true, context.RequestAborted);

        var updated = await sales.BillAsync(context.User, id, context.RequestAborted);
        return updated is null ? Results.NotFound(new InventoryApiError("Invoice not found.")) : Results.Ok(updated);
    }

    public static async Task<IResult> DiscardDraftAsync(Guid id, HttpContext context, SalesService sales)
    {
        await sales.DiscardDraftAsync(context.User, id, context.RequestAborted);
        return Results.NoContent();
    }

    public static Task<int> AddCustomerAsync(CustomerInput input, HttpContext context, SalesService sales)
    {
        return sales.AddCustomerAsync(context.User, input, context.RequestAborted);
    }
}
