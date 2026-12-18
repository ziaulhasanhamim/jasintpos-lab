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
        group.MapGet("/bill/{id:int}/invoice-html", InvoiceHtmlAsync);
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

    public static async Task<IResult> InvoiceHtmlAsync(
        int id,
        string? format,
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
        var isThermal = string.Equals(format, "thermal", StringComparison.OrdinalIgnoreCase);
        var html = FormatInvoiceHtml(bill, settings, isThermal);
        return Results.Content(html, "text/html; charset=utf-8");
    }

    internal static string FormatInvoiceHtml(SaleBill bill, AppCustomizationSettings settings, bool thermal)
    {
        static string H(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "");
        var cur = string.IsNullOrWhiteSpace(settings.CurrencyCode) ? "BDT" : settings.CurrencyCode;
        var storeName = string.IsNullOrWhiteSpace(settings.StoreName) ? "JAS INTERNATIONAL" : settings.StoreName;
        var change = Math.Max(0m, bill.Tendered - bill.Paid);
        var due = Math.Max(0m, bill.Total - bill.Paid);
        var pageWidth = thermal ? "80mm" : "860px";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"/>");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"/>");
        sb.AppendLine($"<title>Invoice {H(bill.Number)} · {H(storeName)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("*{box-sizing:border-box}body{margin:0;padding:16px;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;background:#f8fafc;color:#0f172a}");
        sb.AppendLine($".sheet{{max-width:{pageWidth};margin:0 auto;background:#fff;border:1px solid #cbd5e1;border-radius:{(thermal ? "8px" : "12px")};padding:{(thermal ? "14px" : "28px")}}}");
        sb.AppendLine(".hdr{display:flex;justify-content:space-between;gap:16px;flex-wrap:wrap;border-bottom:2px solid #0f172a;padding-bottom:14px;margin-bottom:14px}");
        sb.AppendLine(".title{font-size:20px;font-weight:800;letter-spacing:-.02em;margin:0;text-transform:uppercase}.sub{font-size:12px;color:#475569;margin:2px 0 0}");
        sb.AppendLine(".meta{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:10px;background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:12px;margin-bottom:16px;font-size:12px}");
        sb.AppendLine(".meta strong{display:block;font-size:10px;text-transform:uppercase;color:#64748b;margin-bottom:2px}");
        sb.AppendLine(".banner{padding:10px 12px;border-radius:8px;font-weight:700;font-size:12px;margin-bottom:12px}");
        sb.AppendLine(".banner-void{background:#fef2f2;border:1px dashed #dc2626;color:#991b1b;text-align:center}");
        sb.AppendLine(".banner-warn{background:#fffbeb;border:1px solid #f59e0b;color:#92400e}");
        sb.AppendLine("table{width:100%;border-collapse:collapse;font-size:12px;margin-bottom:16px}th{text-align:left;padding:8px 6px;border-bottom:2px solid #e2e8f0;color:#475569;font-size:11px;text-transform:uppercase}td{padding:8px 6px;border-bottom:1px solid #f1f5f9;vertical-align:top}");
        sb.AppendLine(".num{text-align:right;white-space:nowrap}.tot{max-width:340px;margin-left:auto;font-size:13px}.tot-row{display:flex;justify-content:space-between;padding:4px 0}.tot-net{font-size:16px;font-weight:800;border-top:2px solid #0f172a;border-bottom:2px solid #0f172a;padding:8px 0;margin:6px 0}");
        sb.AppendLine(".ftr{margin-top:20px;padding-top:12px;border-top:1px dashed #cbd5e1;text-align:center;font-size:11px;color:#475569}");
        sb.AppendLine("@media print{body{background:#fff;padding:0}.sheet{border:none;border-radius:0;max-width:100%}}");
        sb.AppendLine("</style></head><body><article class=\"sheet\">");

        if (bill.IsVoided)
            sb.AppendLine($"<div class=\"banner banner-void\">*** VOIDED TRANSACTION {(bill.VoidedAt.HasValue ? $"({bill.VoidedAt.Value.ToLocalTime():yyyy-MM-dd HH:mm})" : "")} ***</div>");
        else if (bill.IsPendingDelivery)
            sb.AppendLine($"<div class=\"banner banner-warn\">PENDING DELIVERY (IN TRANSIT) {(string.IsNullOrWhiteSpace(bill.DeliveryCourier) ? "" : $"· {H(bill.DeliveryCourier)}")}</div>");
        else if (bill.IsDeliveryReturned)
            sb.AppendLine("<div class=\"banner banner-void\">DELIVERY RETURNED (RTO)</div>");

        sb.AppendLine("<header class=\"hdr\"><div>");
        sb.AppendLine($"<h1 class=\"title\">{H(storeName)}</h1>");
        if (!string.IsNullOrWhiteSpace(settings.StoreSubtitle)) sb.AppendLine($"<p class=\"sub\">{H(settings.StoreSubtitle)}</p>");
        if (!string.IsNullOrWhiteSpace(settings.StoreWebsite)) sb.AppendLine($"<p class=\"sub\">{H(settings.StoreWebsite)}</p>");
        sb.AppendLine("</div><div style=\"text-align:right;font-size:12px;color:#475569\">");
        sb.AppendLine($"<strong style=\"color:#0f172a;font-size:15px\">INVOICE {H(bill.Number)}</strong><br/>");
        if (!string.IsNullOrWhiteSpace(settings.StoreAddress)) sb.AppendLine($"{H(settings.StoreAddress)}<br/>");
        if (!string.IsNullOrWhiteSpace(settings.StoreCity)) sb.AppendLine($"{H(settings.StoreCity)}<br/>");
        if (!string.IsNullOrWhiteSpace(settings.StorePhone)) sb.AppendLine($"Tel: {H(settings.StorePhone)}");
        sb.AppendLine("</div></header>");

        sb.AppendLine("<section class=\"meta\">");
        sb.AppendLine($"<div><strong>Date &amp; Time</strong>{bill.At.ToLocalTime():yyyy-MM-dd hh:mm tt}</div>");
        sb.AppendLine($"<div><strong>Branch / Cashier</strong>{H(bill.Location)} · {H(bill.Cashier)}</div>");
        sb.AppendLine($"<div><strong>Customer</strong>{H(string.IsNullOrWhiteSpace(bill.Customer) ? "Walk-in Customer" : bill.Customer)}{(string.IsNullOrWhiteSpace(bill.CustomerPhone) ? "" : $" ({H(bill.CustomerPhone)})")}</div>");
        if (bill.RequiresDelivery)
            sb.AppendLine($"<div><strong>Courier / Tracking</strong>{H(bill.DeliveryCourier ?? "Courier")} {H(bill.TrackingNumber ?? "")}</div>");
        sb.AppendLine("</section>");

        sb.AppendLine("<table><thead><tr><th>Item</th><th class=\"num\">Qty</th><th class=\"num\">Rate</th><th class=\"num\">Amount</th></tr></thead><tbody>");
        foreach (var line in bill.Lines)
        {
            var warranty = !string.IsNullOrWhiteSpace(line.Warranty) ? $"<div style=\"font-size:10px;color:#64748b\">Warranty: {H(line.Warranty)}</div>" : "";
            var disc = line.UnitDiscount > 0 ? $"<div style=\"font-size:10px;color:#059669\">Disc: -{H(cur)} {line.UnitDiscount:N2}/unit</div>" : "";
            sb.AppendLine($"<tr><td><strong>{H(line.Name)}</strong><div style=\"font-size:10px;color:#64748b\">{H(line.Barcode)}</div>{warranty}{disc}</td>" +
                $"<td class=\"num\">{line.Quantity:0.###} {H(line.Unit)}</td>" +
                $"<td class=\"num\">{H(cur)} {line.UnitPrice:N2}</td>" +
                $"<td class=\"num\"><strong>{H(cur)} {line.Total:N2}</strong></td></tr>");
        }
        sb.AppendLine("</tbody></table>");

        sb.AppendLine("<section class=\"tot\">");
        sb.AppendLine($"<div class=\"tot-row\"><span>Subtotal</span><span>{H(cur)} {bill.Subtotal:N2}</span></div>");
        if (bill.Discount > 0) sb.AppendLine($"<div class=\"tot-row\" style=\"color:#059669\"><span>Discount</span><span>-{H(cur)} {bill.Discount:N2}</span></div>");
        if (bill.DeliveryCharge > 0) sb.AppendLine($"<div class=\"tot-row\"><span>Delivery Charge</span><span>{H(cur)} {bill.DeliveryCharge:N2}</span></div>");
        sb.AppendLine($"<div class=\"tot-row tot-net\"><span>NET PAYABLE</span><span>{H(cur)} {bill.Total:N2}</span></div>");
        sb.AppendLine($"<div class=\"tot-row\"><span>Paid</span><span>{H(cur)} {bill.Paid:N2}</span></div>");
        if (change > 0) sb.AppendLine($"<div class=\"tot-row\" style=\"color:#059669\"><span>Change</span><span>{H(cur)} {change:N2}</span></div>");
        if (due > 0) sb.AppendLine($"<div class=\"tot-row\" style=\"color:#dc2626;font-weight:700\"><span>Balance Due</span><span>{H(cur)} {due:N2}</span></div>");
        if (bill.Payments.Length > 0 && settings.ShowPaymentBreakdownOnBill)
        {
            sb.AppendLine("<div style=\"margin-top:8px;padding-top:6px;border-top:1px solid #e2e8f0;font-size:11px;color:#475569\">");
            foreach (var p in bill.Payments)
                sb.AppendLine($"<div class=\"tot-row\"><span>{H(p.Method.ToString())}</span><span>{H(cur)} {p.Amount:N2}</span></div>");
            sb.AppendLine("</div>");
        }
        sb.AppendLine("</section>");

        if (!string.IsNullOrWhiteSpace(bill.Notes))
            sb.AppendLine($"<p style=\"font-size:12px;color:#475569;margin-top:12px\"><strong>Notes:</strong> {H(bill.Notes)}</p>");

        sb.AppendLine("<footer class=\"ftr\">");
        if (!string.IsNullOrWhiteSpace(settings.InvoiceFooter)) sb.AppendLine($"<div>{H(settings.InvoiceFooter)}</div>");
        sb.AppendLine("<div>Thank you for shopping with us!</div></footer>");
        sb.AppendLine("</article></body></html>");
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
