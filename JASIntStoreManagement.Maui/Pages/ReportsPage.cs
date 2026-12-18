using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed class ReportsPage(AuthUserResponse user, string initialTab = "sales", bool isCompact = false) : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var printService = Services.GetRequiredService<ReceiptPrintService>();
        var currency = user.CurrencyCode;

        var (tab, setTab) = UseState(string.IsNullOrWhiteSpace(initialTab) ? "sales" : initialTab);
        var (period, setPeriod) = UseState("today");
        var (search, setSearch) = UseState("");
        var (page, setPage) = UseState(1);

        var (salesReport, setSalesReport) = UseState<ReportPage?>(null);
        var (profitReport, setProfitReport) = UseState<ProfitReport?>(null);
        var (productsReport, setProductsReport) = UseState<ProductSalesReport?>(null);
        var (receivingReport, setReceivingReport) = UseState<ReceivingActivityReport?>(null);
        var (expenseReport, setExpenseReport) = UseState<ExpenseReportDto?>(null);
        var (lossReport, setLossReport) = UseState<StockLossReportPage?>(null);
        var (catAnalytics, setCatAnalytics) = UseState<CategoryPerformanceReportData?>(null);

        var (selectedBill, setSelectedBill) = UseState<SaleBill?>(null);
        var (voidReason, setVoidReason) = UseState("");
        var (loading, setLoading) = UseState(true);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadReportAsync(
                api, tab, period, search, page,
                setSalesReport, setProfitReport, setProductsReport, setReceivingReport,
                setExpenseReport, setLossReport, setCatAnalytics, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, tab, period, search, page, tick);

        var padH = isCompact ? 14 : 20;

        return Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Business Reports").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Sales, profit & loss, products, receiving, expenses, stock loss & analytics.").FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    HStack(
                        PosUi.SecondaryButton("Export CSV", () => _ = ExportCsvAsync(api, printService, tab, period, setError, setNotice)),
                        PosUi.SecondaryButton("Refresh", () => setTick(tick + 1), !loading)
                    ).Spacing(6).GridColumn(1)
                ),
                ScrollView(
                    HStack(
                        PosUi.ChipButton("Sales", tab == "sales", () => { setTab("sales"); setPage(1); }),
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Profit & Loss", tab == "profit", () => setTab("profit")) : BoxView().WidthRequest(0),
                        PosUi.ChipButton("Products", tab == "products", () => { setTab("products"); setPage(1); }),
                        PosUi.ChipButton("Receiving", tab == "receiving", () => { setTab("receiving"); setPage(1); }),
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Expenses", tab == "expenses", () => setTab("expenses")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Stock Loss", tab == "loss", () => { setTab("loss"); setPage(1); }) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Analytics", tab == "analytics", () => setTab("analytics")) : BoxView().WidthRequest(0)
                    ).Spacing(6)
                ).Orientation(ScrollOrientation.Horizontal),
                HStack(
                    PosUi.ChipButton("Today", period == "today", () => { setPeriod("today"); setPage(1); }),
                    PosUi.ChipButton("Week", period == "week", () => { setPeriod("week"); setPage(1); }),
                    PosUi.ChipButton("Month", period == "month", () => { setPeriod("month"); setPage(1); }),
                    PosUi.SearchInput(search, v => { setSearch(v); setPage(1); }, "Filter report…").WidthRequest(isCompact ? 160 : 260)
                ).Spacing(6)
            ).Spacing(8).GridRow(0).Margin(padH, 12, padH, 8),

            (error is not null || notice is not null)
                ? VStack(
                    error is not null ? PosUi.Banner(error, true, () => setError(null)) : BoxView().HeightRequest(0),
                    notice is not null ? PosUi.Banner(notice, false, () => setNotice(null)) : BoxView().HeightRequest(0)
                  ).Spacing(6).GridRow(1).Margin(padH, 0, padH, 8)
                : (VisualNode)BoxView().HeightRequest(0).GridRow(1),

            ScrollView(
                loading
                    ? PosUi.LoadingBox("Generating report…")
                    : tab switch
                    {
                        "profit" => RenderProfit(profitReport, currency),
                        "products" => RenderProductSales(productsReport, currency, page, setPage, isCompact),
                        "receiving" => RenderReceiving(receivingReport, currency, page, setPage, isCompact),
                        "expenses" => RenderExpenseReport(expenseReport, currency),
                        "loss" => RenderStockLoss(lossReport, currency),
                        "analytics" => RenderCategoryAnalytics(catAnalytics, currency),
                        _ => RenderSales(salesReport, currency, page, setPage, isCompact, id => _ = OpenBillAsync(api, id, setSelectedBill, setError))
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14),

            selectedBill is not null
                ? PosUi.ModalOverlay(RenderBillDetail(
                    selectedBill, currency, voidReason, setVoidReason,
                    () => _ = VoidBillAsync(api, selectedBill, voidReason, setSelectedBill, setVoidReason, setNotice, setError, setTick, tick),
                    () => _ = ShareBillAsync(printService, selectedBill.Id, selectedBill.Number, setError)),
                    () => setSelectedBill(null), $"Invoice {selectedBill.Number}", isCompact).GridRowSpan(3)
                : (VisualNode)BoxView().HeightRequest(0)
        );
    }

    private static VisualNode RenderSales(ReportPage? r, string currency, int page, Action<int> setPage, bool isCompact, Action<int> onOpenBill)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No sales in this period", "Change period or search filters.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Sales Total", PosFormat.Money(r.Total, currency), $"{r.Count} invoices · Paid {PosFormat.Money(r.Paid, currency)}", null, PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Gross Profit", r.Profit.HasValue ? PosFormat.Money(r.Profit.Value, currency) : "—", r.Cost.HasValue ? $"COGS: {PosFormat.Money(r.Cost.Value, currency)}" : "Permission hidden", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

        foreach (var row in r.Rows)
        {
            var cap = row;
            stack.Add(PosUi.ClickableCard(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{cap.Number} · {cap.Party}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{cap.At.ToLocalTime():yyyy-MM-dd HH:mm} · Paid {PosFormat.Money(cap.Paid, currency)}").FontSize(11).TextColor(PosColors.TextMuted)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(cap.Total, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), () => onOpenBill(cap.Id), padding: new Thickness(12)));
        }
        stack.Add(PosUi.PaginationBar(page, 30, r.Count, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderProfit(ProfitReport? p, string currency)
    {
        if (p is null) return PosUi.EmptyCard("No profit data", "Try another date range.");
        var net = p.Revenue - p.Cogs - p.Expenses - p.Salaries + p.ServicingProfit + p.DeliveryIncome + p.DeliveryFines + p.StockVariance;
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Net Profit", PosFormat.Money(net, currency), $"Revenue {PosFormat.Money(p.Revenue, currency)} · COGS {PosFormat.Money(p.Cogs, currency)}", "P&L", net >= 0 ? PosColors.Success : PosColors.Danger, net >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft),
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Gross Sales: {PosFormat.Money(p.GrossSales, currency)} · Returns: {PosFormat.Money(p.Returns, currency)} · Discounts: {PosFormat.Money(p.Discount, currency)}").FontSize(12).TextColor(PosColors.TextPrimary),
                new MauiReactor.Label($"Expenses: {PosFormat.Money(p.Expenses, currency)} · Salaries: {PosFormat.Money(p.Salaries, currency)}").FontSize(12).TextColor(PosColors.TextSecondary),
                new MauiReactor.Label($"Servicing Profit: {PosFormat.Money(p.ServicingProfit, currency)} · Stock Variance: {PosFormat.Money(p.StockVariance, currency)}").FontSize(12).TextColor(PosColors.SuccessText)
            }.Spacing(4))
        }.Spacing(8);

        foreach (var row in p.Periods)
        {
            var rowNet = row.Revenue - row.Cogs - row.Expenses - row.Salaries + row.ServicingProfit + row.StockVariance;
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(row.Label).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Rev: {PosFormat.Money(row.Revenue, currency)} · Exp: {PosFormat.Money(row.Expenses, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(rowNet, currency), rowNet >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft, rowNet >= 0 ? PosColors.SuccessText : PosColors.DangerText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderProductSales(ProductSalesReport? r, string currency, int page, Action<int> setPage, bool isCompact)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No product sales", "Adjust period or filters.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Product Revenue", PosFormat.Money(r.Total, currency), $"Profit: {PosFormat.Money(r.Profit, currency)} · {r.Count} SKUs", null, PosColors.Primary, PosColors.PrimarySoft)
        }.Spacing(8);
        foreach (var row in r.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(row.Name).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Qty: {row.Quantity:0.##} {row.Unit} · Profit: {PosFormat.Money(row.Profit, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                new MauiReactor.Label(PosFormat.Money(row.Total, currency)).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).VCenter().GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        stack.Add(PosUi.PaginationBar(page, 30, r.Count, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderReceiving(ReceivingActivityReport? r, string currency, int page, Action<int> setPage, bool isCompact)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No receiving activity", "Change period or search filters.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Purchases & Transfers", PosFormat.Money(r.PurchaseValue, currency), $"Paid: {PosFormat.Money(r.SupplierPaid, currency)} · Unpaid: {PosFormat.Money(r.SupplierUnpaid, currency)}", null, PosColors.Info, PosColors.InfoSoft)
        }.Spacing(8);
        foreach (var row in r.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{row.Product} (×{row.Quantity:0.##})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{row.Source} → {row.Destination} · {row.At.ToLocalTime():yyyy-MM-dd}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(row.Value, currency), PosColors.SurfaceMuted, PosColors.TextPrimary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        stack.Add(PosUi.PaginationBar(page, 30, r.Count, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderExpenseReport(ExpenseReportDto? r, string currency)
    {
        if (r is null) return PosUi.EmptyCard("No expenses found", "Try another date range.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Total Expenses", PosFormat.Money(r.TotalExpenses, currency), $"Top: {r.TopCategoryName ?? "—"} ({PosFormat.Money(r.TopCategoryAmount, currency)})", null, PosColors.Warning, PosColors.WarningSoft)
        }.Spacing(8);
        foreach (var e in r.Items)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{e.CategoryName} · {e.LocationName ?? "Store"}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{e.OccurredAt.ToLocalTime():yyyy-MM-dd HH:mm} · {e.Notes}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(e.Amount, currency), PosColors.WarningSoft, PosColors.WarningText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderStockLoss(StockLossReportPage? r, string currency)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No stock losses", "Shrinkage and waste adjustments appear here.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Total Stock Loss", PosFormat.Money(r.TotalFinancialLoss, currency), $"{r.TotalQuantity:0.##} units lost", null, PosColors.Danger, PosColors.DangerSoft)
        }.Spacing(8);
        foreach (var row in r.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{row.ProductName} (-{row.Quantity:0.##} {row.Unit})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{row.LocationName} · {row.Reason} · {row.OccurredAt.ToLocalTime():yyyy-MM-dd}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(row.FinancialLoss, currency), PosColors.DangerSoft, PosColors.DangerText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderCategoryAnalytics(CategoryPerformanceReportData? c, string currency)
    {
        if (c is null || c.Categories.Count == 0) return PosUi.EmptyCard("No analytics data", "Need sales data in selected period.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Category Performance", PosFormat.Money(c.TotalRevenue, currency), $"Profit {PosFormat.Money(c.TotalProfit, currency)} · Margin {c.OverallMarginPercent:N1}%", "Analytics", PosColors.Primary, PosColors.PrimarySoft)
        }.Spacing(8);
        foreach (var row in c.Categories)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(row.CategoryName).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Units: {row.UnitsSold:0.##} · Share: {row.RevenueSharePercent:N1}% · Margin: {row.MarginPercent:N1}%").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(row.TotalRevenue, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderBillDetail(SaleBill bill, string currency, string voidReason, Action<string> setVoidReason, Action onVoid, Action onShare)
    {
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Label($"{bill.At.ToLocalTime():yyyy-MM-dd HH:mm} · {bill.Location} · {bill.Cashier}").FontSize(12).TextColor(PosColors.TextSecondary),
            new MauiReactor.Label($"Customer: {bill.Customer ?? "Walk-in"} · Total: {PosFormat.Money(bill.Total, currency)} · Paid: {PosFormat.Money(bill.Paid, currency)}")
                .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary)
        }.Spacing(8);
        foreach (var l in bill.Lines)
        {
            stack.Add(new MauiReactor.Label($"• {l.Name} ({l.Quantity:0.##} × {PosFormat.Money(l.UnitPrice, currency)}) = {PosFormat.Money(l.Total, currency)}")
                .FontSize(12).TextColor(PosColors.TextPrimary));
        }
        stack.Add(PosUi.SecondaryButton("Print / Share Thermal Receipt", onShare));
        if (bill.CanVoid && !bill.IsVoided)
        {
            stack.Add(PosUi.InputField("Void Reason", voidReason, setVoidReason, "Enter reason before voiding"));
            stack.Add(PosUi.PrimaryButton("Void Invoice", onVoid, bg: PosColors.Danger));
        }
        return stack;
    }

    private static async Task LoadReportAsync(
        PosApiClient api, string tab, string period, string search, int page,
        Action<ReportPage?> setSales, Action<ProfitReport?> setProfit, Action<ProductSalesReport?> setProducts,
        Action<ReceivingActivityReport?> setReceiving, Action<ExpenseReportDto?> setExpenses,
        Action<StockLossReportPage?> setLoss, Action<CategoryPerformanceReportData?> setCat,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            switch (tab)
            {
                case "profit": setProfit(await api.GetProfitReportAsync(period, null, ct)); break;
                case "products": setProducts(await api.GetProductSalesReportAsync(period, search, page, 30, ct)); break;
                case "receiving": setReceiving(await api.GetReceivingReportAsync(period, search, page, 30, ct)); break;
                case "expenses": setExpenses(await api.GetExpenseReportAsync(period, search, ct)); break;
                case "loss": setLoss(await api.GetStockLossReportAsync(period, search, page, 30, ct)); break;
                case "analytics": setCat(await api.GetCategoryAnalyticsAsync(null, null, ct)); break;
                default: setSales(await api.GetSalesReportAsync(period, search, page, 30, ct: ct)); break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task OpenBillAsync(PosApiClient api, int id, Action<SaleBill?> setBill, Action<string?> setError)
    {
        try { setBill(await api.GetBillAsync(id)); }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task VoidBillAsync(
        PosApiClient api, SaleBill bill, string reason,
        Action<SaleBill?> setBill, Action<string> setReason, Action<string?> setNotice, Action<string?> setError,
        Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(reason)) { setError("Enter a void reason."); return; }
        try
        {
            var updated = await api.VoidSaleAsync(bill.Id, new VoidSaleRequest(reason.Trim(), bill.Revision));
            setBill(updated); setReason(""); setTick(tick + 1); setNotice($"Invoice {bill.Number} voided.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task ShareBillAsync(ReceiptPrintService ps, int id, string num, Action<string?> setError)
    {
        try
        {
            var res = await ps.LoadThermalTextAsync(id, 80);
            await ps.ShareReceiptAsync(num, res.Text);
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task ExportCsvAsync(PosApiClient api, ReceiptPrintService ps, string tab, string period, Action<string?> setError, Action<string?> setNotice)
    {
        var kind = tab switch
        {
            "products" => "products",
            "receiving" => "receiving",
            _ => "sales"
        };
        try
        {
            var csv = await api.DownloadCsvReportAsync(kind, period);
            await ps.ShareTextFileAsync($"jas_{kind}_{period}.csv", csv, $"Export {kind} CSV");
            setNotice($"Prepared {kind} CSV export.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }
}
