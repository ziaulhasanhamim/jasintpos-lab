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
        group.MapGet("/bill/{id:int}/pdf", InvoicePdfAsync);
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

    public static async Task<IResult> InvoicePdfAsync(
        int id,
        string? format,
        HttpContext context,
        SalesService sales,
        AppSettingsService appSettings,
        IConfiguration configuration)
    {
        var bill = await sales.BillAsync(context.User, id, context.RequestAborted);
        if (bill is null)
        {
            return Results.NotFound(new InventoryApiError("Invoice not found."));
        }

        var settings = await appSettings.GetAsync(context.RequestAborted);
        var isThermal = string.Equals(format, "thermal", StringComparison.OrdinalIgnoreCase);
        var pdfBytes = InvoicePdfGenerator.GenerateSalePdf(bill, settings, configuration, isThermal);
        var suffix = isThermal ? "80mm" : "A4";
        context.Response.Headers.CacheControl = "no-store";
        return Results.File(pdfBytes, "application/pdf", $"Invoice_{bill.Id}_{suffix}.pdf");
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
        var address = string.IsNullOrWhiteSpace(settings.StoreAddress) ? "Khulna Shopping Complex, Shop 40/41, 3rd Floor" : settings.StoreAddress;
        var city = string.IsNullOrWhiteSpace(settings.StoreCity) ? "Khulna 9100, Bangladesh" : settings.StoreCity;
        var phone = string.IsNullOrWhiteSpace(settings.StorePhone) ? "01711465078" : settings.StorePhone;
        var email = string.IsNullOrWhiteSpace(settings.StoreEmail) ? "info@jasinternational.com.bd" : settings.StoreEmail;
        var website = string.IsNullOrWhiteSpace(settings.StoreWebsite) ? "www.jasinternational.com.bd" : settings.StoreWebsite;
        var footer = string.IsNullOrWhiteSpace(settings.InvoiceFooter) ? AppSettingsService.DefaultInvoiceFooter : settings.InvoiceFooter;
        var localTime = bill.At.ToBusinessTime();

        var collectedPayments = bill.Payments
            .Where(p => p.Method != PaymentMethod.CashOnDelivery)
            .GroupBy(p => p.Method)
            .Select(g => new { Method = g.Key, Amount = g.Sum(x => x.Amount) })
            .Where(g => g.Amount != 0)
            .ToArray();
        var collectedPaid = collectedPayments.Sum(p => p.Amount);
        var codAmount = bill.IsPendingDelivery
            ? bill.PendingCodAmount
            : bill.Payments.Where(p => p.Method == PaymentMethod.CashOnDelivery).Sum(p => p.Amount);
        var presentDue = bill.IsPendingDelivery
            ? Math.Max(0m, bill.Total + bill.PreviousDue - collectedPaid - codAmount)
            : (bill.IsDeliveryReturned || bill.IsVoided)
                ? bill.PreviousDue
                : bill.Total + bill.PreviousDue - bill.Paid;
        var pageWidth = thermal ? "80mm" : "860px";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"/>");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"/>");
        sb.AppendLine($"<title>Invoice {H(bill.Number)} · {H(storeName)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("*{box-sizing:border-box}body{margin:0;padding:16px;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;background:#f8fafc;color:#1e293b}");
        sb.AppendLine($".sheet{{max-width:{pageWidth};margin:0 auto;background:#fff;border:1px solid #e2e8f0;border-radius:{(thermal ? "10px" : "12px")};padding:{(thermal ? "14px" : "32px")};box-shadow:0 4px 20px -2px rgba(0,0,0,.08)}}");
        sb.AppendLine(".hdr{display:flex;justify-content:space-between;gap:16px;flex-wrap:wrap;align-items:flex-start}");
        sb.AppendLine(".sky-rule{margin:16px 0;border-bottom:2px solid #38bdf8}");
        sb.AppendLine(".meta{display:flex;justify-content:space-between;gap:16px;flex-wrap:wrap;margin-bottom:20px;align-items:flex-start}");
        sb.AppendLine(".cust-box{border-left:4px solid #0284c7;padding-left:12px}");
        sb.AppendLine(".banner{padding:10px 12px;border-radius:8px;font-weight:700;font-size:12px;margin-bottom:14px;text-align:center}");
        sb.AppendLine(".banner-void{background:#fef2f2;border:2px dashed #dc2626;color:#b91c1c}");
        sb.AppendLine(".banner-warn{background:#fffbeb;border:1px solid #f59e0b;color:#92400e}");
        sb.AppendLine("table.items{width:100%;border-collapse:collapse;font-size:12px}table.items th{text-align:left;padding:9px 8px;border-top:2px solid #000;border-bottom:2px solid #000;font-size:11px;text-transform:uppercase;letter-spacing:.05em}table.items td{padding:8px;border-bottom:1px solid #e2e8f0;vertical-align:top}");
        sb.AppendLine("table.items tr.qnty td{border-top:2px solid #000;border-bottom:2px solid #000;font-weight:800}");
        sb.AppendLine(".num{text-align:right;white-space:nowrap}.ctr{text-align:center;white-space:nowrap}");
        sb.AppendLine(".fin-wrap{margin-top:18px;display:flex;justify-content:flex-end}.fin{width:100%;max-width:320px;font-size:12px}");
        sb.AppendLine(".fin-row{display:flex;justify-content:space-between;padding:6px 0;border-bottom:1px solid #e2e8f0}");
        sb.AppendLine(".fin-bar{margin-top:8px;padding-top:8px;border-top:2px solid #000;display:flex;justify-content:space-between;font-size:14px;font-weight:900}");
        sb.AppendLine(".closing{margin-top:32px;padding-top:18px;border-top:1px solid #e2e8f0;display:flex;justify-content:space-between;align-items:flex-end;gap:24px;flex-wrap:wrap}");
        sb.AppendLine(".sigs{display:flex;gap:32px}.sig-line{width:140px;border-top:1px solid #94a3b8;text-align:center;padding-top:5px;font-size:10px;text-transform:uppercase;color:#64748b}");
        sb.AppendLine("@media print{body{background:#fff;padding:0}.sheet{border:none;border-radius:0;box-shadow:none;max-width:100%}}");
        sb.AppendLine("</style></head><body><article class=\"sheet\">");

        if (bill.IsVoided)
            sb.AppendLine($"<div class=\"banner banner-void\">*** VOIDED TRANSACTION {(bill.VoidedAt.HasValue ? $"({bill.VoidedAt.Value.ToBusinessTime():dd MMM yyyy, HH:mm})" : "")} ***</div>");
        else if (bill.IsPendingDelivery)
            sb.AppendLine($"<div class=\"banner banner-warn\">PENDING DELIVERY (IN TRANSIT) {(string.IsNullOrWhiteSpace(bill.DeliveryCourier) ? "" : $"· {H(bill.DeliveryCourier)}")}</div>");
        else if (bill.IsDeliveryReturned)
            sb.AppendLine("<div class=\"banner banner-void\">DELIVERY RETURNED (RTO)</div>");

        if (!thermal)
        {
            var totalQty = bill.Lines.Sum(l => l.Quantity);
            sb.AppendLine("<header class=\"hdr\"><div>");
            sb.AppendLine($"<div style=\"font-size:24px;font-weight:900;letter-spacing:-.02em;color:#0f172a;text-transform:uppercase\">{H(storeName)}</div>");
            if (!string.IsNullOrWhiteSpace(website)) sb.AppendLine($"<div style=\"font-size:12px;font-weight:600;color:#0284c7;margin-top:3px\">{H(website)}</div>");
            sb.AppendLine("</div><div style=\"text-align:right;font-size:12px;color:#475569;line-height:1.5\">");
            sb.AppendLine($"<strong style=\"color:#0f172a;font-size:13px\">{H(storeName)}</strong><br/>");
            if (!string.IsNullOrWhiteSpace(address)) sb.AppendLine($"{H(address)}<br/>");
            if (!string.IsNullOrWhiteSpace(city)) sb.AppendLine($"{H(city)}<br/>");
            if (!string.IsNullOrWhiteSpace(phone)) sb.AppendLine($"<strong style=\"color:#1e293b\">Phone: {H(phone)}</strong><br/>");
            if (!string.IsNullOrWhiteSpace(email)) sb.AppendLine($"<span style=\"color:#0284c7\">{H(email)}</span>");
            sb.AppendLine("</div></header><div class=\"sky-rule\"></div>");

            sb.AppendLine("<section class=\"meta\"><div class=\"cust-box\">");
            sb.AppendLine("<div style=\"font-size:11px;font-weight:700;letter-spacing:.08em;color:#94a3b8;text-transform:uppercase\">INVOICE TO:</div>");
            sb.AppendLine($"<div style=\"font-size:18px;font-weight:900;color:#0f172a;margin-top:2px\">{H(string.IsNullOrWhiteSpace(bill.Customer) ? "Walk-in Customer" : bill.Customer)}</div>");
            if (!string.IsNullOrWhiteSpace(bill.CustomerAddress)) sb.AppendLine($"<div style=\"font-size:12px;color:#475569;margin-top:2px\">{H(bill.CustomerAddress)}</div>");
            if (!string.IsNullOrWhiteSpace(bill.CustomerPhone)) sb.AppendLine($"<div style=\"font-size:12px;font-weight:600;color:#1e293b;margin-top:2px\">{H(bill.CustomerPhone)}</div>");
            sb.AppendLine("</div><div style=\"text-align:right\">");
            sb.AppendLine($"<div style=\"font-size:24px;font-weight:900;color:#0284c7\">INVOICE : {bill.Id}</div>");
            sb.AppendLine($"<div style=\"font-size:11px;color:#64748b\">Ref: {H(bill.Number)}</div>");
            sb.AppendLine($"<div style=\"font-size:12px;color:#334155;margin-top:4px\">Date of Invoice: <strong>{localTime:dd/MM/yyyy}</strong></div>");
            sb.AppendLine($"<div style=\"font-size:12px;color:#64748b;margin-top:2px\">Time: {localTime:hh:mm:ss tt} · Sold by: <strong style=\"color:#1e293b\">{H(bill.Cashier)}</strong></div>");
            if (!string.IsNullOrWhiteSpace(bill.DeliveryCourier) || !string.IsNullOrWhiteSpace(bill.TrackingNumber))
                sb.AppendLine($"<div style=\"font-size:12px;color:#334155;margin-top:2px\">{H(bill.DeliveryCourier)} {H(bill.TrackingNumber)}</div>");
            sb.AppendLine("</div></section>");

            sb.AppendLine("<table class=\"items\"><thead><tr><th>#</th><th>DESCRIPTION</th><th class=\"ctr\">QUANTITY</th><th class=\"num\">UNIT PRICE</th><th class=\"num\">TOTAL</th></tr></thead><tbody>");
            for (var i = 0; i < bill.Lines.Length; i++)
            {
                var line = bill.Lines[i];
                var warranty = !string.IsNullOrWhiteSpace(line.Warranty) ? $" <span style=\"display:inline-block;margin-left:6px;background:#f0f9ff;border:1px solid #bae6fd;color:#075985;padding:1px 5px;border-radius:4px;font-size:10px\">[W: {H(line.Warranty)}]</span>" : "";
                sb.AppendLine($"<tr><td>{i + 1}</td><td><strong>{H(line.Name)}</strong>{warranty}</td><td class=\"ctr\">{line.Quantity:0.###}</td><td class=\"num\">{line.UnitPrice:N2}</td><td class=\"num\"><strong>{line.Total:N2}</strong></td></tr>");
            }
            sb.AppendLine($"<tr class=\"qnty\"><td colspan=\"2\" class=\"num\">TOTAL QNTY</td><td class=\"ctr\">{totalQty:0.###}</td><td></td><td class=\"num\">{bill.Subtotal:N2}</td></tr>");
            sb.AppendLine("</tbody></table>");

            sb.AppendLine("<div class=\"fin-wrap\"><div class=\"fin\">");
            sb.AppendLine($"<div class=\"fin-row\"><span>SUB TOTAL</span><strong>{bill.Subtotal:N2}</strong></div>");
            sb.AppendLine($"<div class=\"fin-row\" style=\"color:{(bill.Discount > 0 ? "#e11d48" : "#94a3b8")}\"><span>DISCOUNT</span><strong>{(bill.Discount > 0 ? $"-{bill.Discount:N2}" : "0.00")}</strong></div>");
            if (bill.DeliveryCharge > 0) sb.AppendLine($"<div class=\"fin-row\"><span>DELIVERY CHARGE</span><strong>{bill.DeliveryCharge:N2}</strong></div>");
            sb.AppendLine($"<div class=\"fin-row\"><span>INVOICE TOTAL</span><strong>{bill.Total:N2}</strong></div>");
            sb.AppendLine($"<div class=\"fin-row\"><span>PREVIOUS DUES</span><strong>{bill.PreviousDue:N2}</strong></div>");
            sb.AppendLine($"<div class=\"fin-row\"><strong>GRAND TOTAL</strong><strong>{(bill.Total + bill.PreviousDue):N2}</strong></div>");
            sb.AppendLine($"<div class=\"fin-row\"><span>PAYMENT</span><strong>{collectedPaid:N2}</strong></div>");
            if (settings.ShowPaymentBreakdownOnBill && collectedPayments.Length > 0)
            {
                foreach (var p in collectedPayments)
                    sb.AppendLine($"<div class=\"fin-row\" style=\"padding-left:14px;color:#64748b;font-size:11px\"><span>↳ {H(p.Method.ToString())}</span><span>{p.Amount:N2}</span></div>");
            }
            if (codAmount > 0)
                sb.AppendLine($"<div class=\"fin-bar\" style=\"color:#b45309\"><span>CASH ON DELIVERY, COLLECT</span><span>{codAmount:N2}</span></div>");
            else if (presentDue > 0)
                sb.AppendLine($"<div class=\"fin-bar\" style=\"color:#047857\"><span>PRESENT DUES</span><span>{presentDue:N2}</span></div>");
            else if (bill.Tendered > bill.Paid)
                sb.AppendLine($"<div class=\"fin-bar\" style=\"color:#047857\"><span>CHANGE DUE</span><span>{(bill.Tendered - bill.Paid):N2}</span></div>");
            else
                sb.AppendLine("<div class=\"fin-bar\" style=\"color:#047857\"><span>PAID IN FULL</span><span>0.00</span></div>");
            sb.AppendLine("</div></div>");

            sb.AppendLine("<div class=\"closing\"><div>");
            sb.AppendLine("<div style=\"font-size:24px;font-weight:300;color:#1e293b\">Thank you!</div>");
            if (!string.IsNullOrWhiteSpace(bill.Notes)) sb.AppendLine($"<p style=\"font-size:12px;color:#64748b;margin:6px 0 0\">{H(bill.Notes)}</p>");
            if (!string.IsNullOrWhiteSpace(footer)) sb.AppendLine($"<p style=\"font-size:10px;color:#94a3b8;margin:8px 0 0;max-width:360px\">{H(footer)}</p>");
            sb.AppendLine("</div><div class=\"sigs\"><div class=\"sig-line\">Customer Signature</div><div class=\"sig-line\">Authorized Seal &amp; Signature</div></div></div>");
        }
        else
        {
            sb.AppendLine("<div style=\"text-align:center;padding-bottom:8px\">");
            sb.AppendLine($"<div style=\"font-size:16px;font-weight:900;text-transform:uppercase\">{H(storeName)}</div>");
            sb.AppendLine($"<div style=\"font-size:11px\">{H(address)}, {H(city)}</div>");
            sb.AppendLine($"<div style=\"font-size:11px\">Phone: {H(phone)} · {H(email)}</div>");
            sb.AppendLine($"<div style=\"font-size:11px\">{H(website)}</div>");
            sb.AppendLine("<div style=\"margin-top:8px;font-size:12px;font-weight:800;text-transform:uppercase\">Mini Invoice</div>");
            sb.AppendLine("<div style=\"border-bottom:1px dashed #94a3b8;margin:6px 0\"></div>");
            sb.AppendLine($"<div style=\"font-size:11px\">Sold by: {H(bill.Cashier)} · {localTime:dd.MM.yyyy hh:mm:ss tt}</div>");
            sb.AppendLine($"<div style=\"font-size:11px\">Bill: {H(bill.Number)} · {H(string.IsNullOrWhiteSpace(bill.Customer) ? "Walk-in Customer" : bill.Customer)}</div>");
            sb.AppendLine("</div>");

            sb.AppendLine("<table class=\"items\"><thead><tr><th>Item</th><th class=\"ctr\">Qty</th><th class=\"num\">Total</th></tr></thead><tbody>");
            foreach (var line in bill.Lines)
            {
                sb.AppendLine($"<tr><td>{H(line.Name)}</td><td class=\"ctr\">{line.Quantity:0.###}</td><td class=\"num\">{line.Total:N2}</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("<div style=\"border-top:1px solid #000;padding-top:6px;font-size:12px\">");
            sb.AppendLine($"<div class=\"fin-row\"><span>Sub Total</span><span>{H(cur)} {bill.Subtotal:N2}</span></div>");
            sb.AppendLine($"<div class=\"fin-row\" style=\"color:#e11d48\"><span>Discount</span><span>{(bill.Discount > 0 ? $"-{bill.Discount:N2}" : "0.00")}</span></div>");
            if (bill.DeliveryCharge > 0) sb.AppendLine($"<div class=\"fin-row\"><span>Delivery</span><span>{bill.DeliveryCharge:N2}</span></div>");
            sb.AppendLine($"<div class=\"fin-row\" style=\"font-weight:900\"><span>Invoice Total</span><span>{H(cur)} {bill.Total:N2}</span></div>");
            sb.AppendLine($"<div class=\"fin-row\"><span>Paid</span><span>{H(cur)} {collectedPaid:N2}</span></div>");
            if (presentDue > 0) sb.AppendLine($"<div class=\"fin-row\" style=\"color:#047857;font-weight:800\"><span>Present Dues</span><span>{presentDue:N2}</span></div>");
            else if (bill.Tendered > bill.Paid) sb.AppendLine($"<div class=\"fin-row\"><span>Change Due</span><span>{(bill.Tendered - bill.Paid):N2}</span></div>");
            sb.AppendLine("</div>");
            if (!string.IsNullOrWhiteSpace(footer)) sb.AppendLine($"<div style=\"margin-top:10px;text-align:center;font-size:10px;color:#64748b\">{H(footer)}</div>");
            sb.AppendLine($"<div style=\"margin-top:10px;text-align:center\">{BarcodeService.Svg($"POS {bill.Id}")}<div style=\"font-family:monospace;font-weight:700;font-size:11px\">POS {bill.Id}</div></div>");
        }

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
