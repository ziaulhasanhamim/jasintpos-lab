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
        var (customStart, setCustomStart) = UseState<DateOnly?>(null);
        var (customEnd, setCustomEnd) = UseState<DateOnly?>(null);
        var (search, setSearch) = UseState("");
        var (sortBy, setSortBy) = UseState("date_desc");
        var (page, setPage) = UseState(1);

        var (locations, setLocations) = UseState<IReadOnlyList<Lookup>>([]);
        var (categories, setCategories) = UseState<IReadOnlyList<Lookup>>([]);
        var (suppliers, setSuppliers) = UseState<IReadOnlyList<Lookup>>([]);
        var (locationId, setLocationId) = UseState<int?>(null);
        var (categoryId, setCategoryId) = UseState<int?>(null);
        var (supplierId, setSupplierId) = UseState<int?>(null);
        var (pickerMode, setPickerMode) = UseState<string?>(null);

        var (analyticsSub, setAnalyticsSub) = UseState("categories");
        var (stmtAccount, setStmtAccount) = UseState("cash");

        var (salesReport, setSalesReport) = UseState<ReportPage?>(null);
        var (profitReport, setProfitReport) = UseState<ProfitReport?>(null);
        var (productsReport, setProductsReport) = UseState<ProductSalesReport?>(null);
        var (receivingReport, setReceivingReport) = UseState<ReceivingActivityReport?>(null);
        var (expenseReport, setExpenseReport) = UseState<ExpenseReportDto?>(null);
        var (lossReport, setLossReport) = UseState<StockLossReportPage?>(null);
        var (statementReport, setStatementReport) = UseState<BalanceStatement?>(null);
        var (catAnalytics, setCatAnalytics) = UseState<CategoryPerformanceReportData?>(null);
        var (supAnalytics, setSupAnalytics) = UseState<SupplierSalesPerformanceReportData?>(null);
        var (velAnalytics, setVelAnalytics) = UseState<InventoryVelocityReportData?>(null);
        var (timelineAnalytics, setTimelineAnalytics) = UseState<SalesTimelineReportData?>(null);

        var (selectedBillId, setSelectedBillId) = UseState<int?>(null);
        var (billFormat, setBillFormat) = UseState("a4");
        var (loading, setLoading) = UseState(true);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadLookupsAsync(api, setLocations, setCategories, setSuppliers, cts.Token);
            return () => cts.Cancel();
        }, 0);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadReportAsync(
                api, tab, analyticsSub, stmtAccount, period, customStart, customEnd,
                locationId, categoryId, supplierId, search, sortBy, page,
                setSalesReport, setProfitReport, setProductsReport, setReceivingReport,
                setExpenseReport, setLossReport, setStatementReport,
                setCatAnalytics, setSupAnalytics, setVelAnalytics, setTimelineAnalytics,
                setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, tab, analyticsSub, stmtAccount, period, customStart, customEnd, locationId, categoryId, supplierId, search, sortBy, page, tick);

        var padH = isCompact ? 14 : 20;
        var locLabel = locationId is null ? "All Branches" : locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "Branch";
        var catLabel = categoryId is null ? "All Categories" : categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "Category";
        var supLabel = supplierId is null ? "All Suppliers" : suppliers.FirstOrDefault(s => s.Id == supplierId)?.Name ?? "Supplier";

        return Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Business Reports & Analytics").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Full web reporting: date ranges, branch/category/supplier filters, statements & server bills.")
                            .FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    HStack(
                        PosUi.SecondaryButton("Export CSV", () => _ = ExportCsvAsync(api, printService, tab, period, customStart, customEnd, locationId, search, sortBy, setError, setNotice)),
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
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Statements", tab == "statements", () => { setTab("statements"); setPage(1); }) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Analytics", tab == "analytics", () => setTab("analytics")) : BoxView().WidthRequest(0)
                    ).Spacing(6)
                ).Orientation(ScrollOrientation.Horizontal),

                DateFilterBar.Render(period, customStart, customEnd, (nextPeriod, s, e) =>
                {
                    setPeriod(nextPeriod);
                    setCustomStart(s);
                    setCustomEnd(e);
                    setPage(1);
                }),

                ScrollView(
                    HStack(
                        PosUi.SearchInput(search, v => { setSearch(v); setPage(1); }, "Search invoice, item, party…").WidthRequest(isCompact ? 170 : 240),
                        PosUi.ChipButton($"📍 {locLabel}", locationId.HasValue, () => setPickerMode("location")),
                        PosUi.ChipButton($"Tag: {catLabel}", categoryId.HasValue, () => setPickerMode("category")),
                        PosUi.ChipButton($"Sup: {supLabel}", supplierId.HasValue, () => setPickerMode("supplier")),
                        PosUi.ChipButton($"Sort: {SortLabel(sortBy)}", sortBy != "date_desc", () => setPickerMode("sort"))
                    ).Spacing(6)
                ).Orientation(ScrollOrientation.Horizontal)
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
                        "loss" => RenderStockLoss(lossReport, currency, page, setPage, isCompact),
                        "statements" => RenderStatement(statementReport, stmtAccount, currency, page, acc => { setStmtAccount(acc); setPage(1); }, setPage, isCompact),
                        "analytics" => RenderAnalytics(analyticsSub, setAnalyticsSub, catAnalytics, supAnalytics, velAnalytics, timelineAnalytics, currency),
                        _ => RenderSales(salesReport, currency, page, setPage, isCompact, (id, fmt) => { setBillFormat(fmt); setSelectedBillId(id); })
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14),

            selectedBillId.HasValue
                ? new BillViewerModal(
                    selectedBillId.Value,
                    currency,
                    () => setSelectedBillId(null),
                    _ => setTick(tick + 1),
                    isCompact: isCompact,
                    initialFormat: billFormat).GridRowSpan(3)
                : (VisualNode)BoxView().HeightRequest(0),

            RenderPickerOverlay(
                pickerMode, locations, categories, suppliers, locationId, categoryId, supplierId, sortBy,
                v => { setLocationId(v); setPage(1); },
                v => { setCategoryId(v); setPage(1); },
                v => { setSupplierId(v); setPage(1); },
                v => { setSortBy(v); setPage(1); },
                () => setPickerMode(null))
                .GridRowSpan(3)
        );
    }

    private static VisualNode RenderSales(ReportPage? r, string currency, int page, Action<int> setPage, bool isCompact, Action<int, string> onOpenBill)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No sales in this period", "Change dates, branch, or search filters.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Sales Total", PosFormat.Money(r.Total, currency), $"{r.Count} invoices · Paid {PosFormat.Money(r.Paid, currency)}", $"{r.Range.Start:MM-dd}→{r.Range.End:MM-dd}", PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Gross Profit", r.Profit.HasValue ? PosFormat.Money(r.Profit.Value, currency) : "—", r.Cost.HasValue ? $"COGS: {PosFormat.Money(r.Cost.Value, currency)}" : "Permission hidden", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8).AnimateEnter(6, 150);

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
            }.Rows("Auto").Columns("*,Auto"), () => onOpenBill(cap.Id, "a4"), padding: new Thickness(12))
            .WithContextMenu(
                new PosContextAction("View Full A4 Invoice (HTML)", () => onOpenBill(cap.Id, "a4")),
                new PosContextAction("View 80mm Thermal Receipt", () => onOpenBill(cap.Id, "thermal")),
                new PosContextAction("View Plain Text Receipt", () => onOpenBill(cap.Id, "text80"))));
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
        }.Spacing(8).AnimateEnter(6, 150);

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
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No product sales", "Adjust date range or filters.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Product Revenue", PosFormat.Money(r.Total, currency), $"Profit: {PosFormat.Money(r.Profit, currency)} · {r.Count} SKUs", null, PosColors.Primary, PosColors.PrimarySoft)
        }.Spacing(8).AnimateEnter(6, 150);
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
        }.Spacing(8).AnimateEnter(6, 150);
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
        }.Spacing(8).AnimateEnter(6, 150);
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

    private static VisualNode RenderStockLoss(StockLossReportPage? r, string currency, int page, Action<int> setPage, bool isCompact)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No stock losses", "Shrinkage and waste adjustments appear here.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Total Stock Loss", PosFormat.Money(r.TotalFinancialLoss, currency), $"{r.TotalQuantity:0.##} units lost", null, PosColors.Danger, PosColors.DangerSoft)
        }.Spacing(8).AnimateEnter(6, 150);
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
        if (r.Pagination is not null)
        {
            stack.Add(PosUi.PaginationBar(page, r.Pagination.Size, r.Pagination.Total, setPage, isCompact: isCompact));
        }
        return stack;
    }

    private static VisualNode RenderStatement(
        BalanceStatement? s, string account, string currency, int page,
        Action<string> setAccount, Action<int> setPage, bool isCompact)
    {
        var accounts = new[] { ("cash", "Cash"), ("bank", "Bank"), ("sales", "Sales"), ("purchases", "Purchases"), ("expenses", "Expenses") };
        var bar = new MauiReactor.HStack().Spacing(6);
        foreach (var (key, label) in accounts)
        {
            var cap = key;
            bar.Add(PosUi.ChipButton(label, account == cap, () => setAccount(cap)));
        }
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(bar).Orientation(ScrollOrientation.Horizontal)
        }.Spacing(8).AnimateEnter(6, 150);

        if (s is null)
        {
            stack.Add(PosUi.EmptyCard("No statement entries", "Adjust date range or choose another account."));
            return stack;
        }

        stack.Add(new MauiReactor.Grid
        {
            PosUi.KpiCard("Opening → Closing", PosFormat.Money(s.Closing, currency), $"Opening: {PosFormat.Money(s.Opening, currency)}", account.ToUpperInvariant(), PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
            PosUi.KpiCard("In / Out Movement", $"+{PosFormat.Money(s.MoneyIn, currency)}", $"Out: -{PosFormat.Money(s.MoneyOut, currency)}", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
        }.Rows("Auto").Columns("*,*"));

        foreach (var row in s.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{row.Type} · {row.PostedAt.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{(string.IsNullOrWhiteSpace(row.Reference) ? row.Notes : $"{row.Reference} · {row.Notes}")} · Bal: {PosFormat.Money(row.Balance, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(row.Amount >= 0 ? $"+{PosFormat.Money(row.Amount, currency)}" : $"-{PosFormat.Money(Math.Abs(row.Amount), currency)}",
                    row.Amount >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft,
                    row.Amount >= 0 ? PosColors.SuccessText : PosColors.DangerText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        if (s.Count > 0)
        {
            stack.Add(PosUi.PaginationBar(page, 30, s.Count, setPage, isCompact: isCompact));
        }
        return stack;
    }

    private static VisualNode RenderAnalytics(
        string subTab, Action<string> setSubTab,
        CategoryPerformanceReportData? cat, SupplierSalesPerformanceReportData? sup,
        InventoryVelocityReportData? vel, SalesTimelineReportData? timeline,
        string currency)
    {
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Categories", subTab == "categories", () => setSubTab("categories")),
                    PosUi.ChipButton("Suppliers", subTab == "suppliers", () => setSubTab("suppliers")),
                    PosUi.ChipButton("Velocity / Dead Stock", subTab == "velocity", () => setSubTab("velocity")),
                    PosUi.ChipButton("Sales Timeline", subTab == "timeline", () => setSubTab("timeline"))
                }.Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal)
        }.Spacing(8).AnimateEnter(6, 150);

        if (subTab == "suppliers")
        {
            if (sup is null || sup.Suppliers.Count == 0)
            {
                stack.Add(PosUi.EmptyCard("No supplier analytics", "Adjust dates or filters."));
                return stack;
            }
            stack.Add(PosUi.KpiCard("Supplier Sales", PosFormat.Money(sup.TotalRevenue, currency), $"Profit: {PosFormat.Money(sup.TotalProfit, currency)} · Stock Value: {PosFormat.Money(sup.TotalStockValue, currency)}", "Suppliers", PosColors.Primary, PosColors.PrimarySoft));
            foreach (var r in sup.Suppliers.Take(40))
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label(r.SupplierName).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Units: {r.UnitsSold:0.##} · Margin: {r.MarginPercent:N1}% · Stock: {PosFormat.Money(r.CurrentStockValue, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(PosFormat.Money(r.TotalRevenue, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
            return stack;
        }

        if (subTab == "velocity")
        {
            if (vel is null || vel.Items.Count == 0)
            {
                stack.Add(PosUi.EmptyCard("No inventory velocity rows", "Adjust branch/category filters."));
                return stack;
            }
            stack.Add(PosUi.KpiCard("Dead Stock Capital", PosFormat.Money(vel.TotalDeadStockCapital, currency), $"{vel.DeadStockItemsCount} dead SKUs · {vel.FastMoversCount} fast movers", $"{vel.DaysThreshold}d", PosColors.Danger, PosColors.DangerSoft));
            foreach (var r in vel.Items.Take(50))
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{r.ProductName} · {r.Tier}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"On hand: {r.QuantityOnHand:0.##} · {r.DaysSinceLastSale}d idle · Sold {r.UnitsSoldPeriod:0.##}").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(PosFormat.Money(r.TiedUpCapital, currency), r.Tier == StockVelocityTier.Dead ? PosColors.DangerSoft : PosColors.SuccessSoft, r.Tier == StockVelocityTier.Dead ? PosColors.DangerText : PosColors.SuccessText).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
            return stack;
        }

        if (subTab == "timeline")
        {
            if (timeline is null || timeline.Points.Count == 0)
            {
                stack.Add(PosUi.EmptyCard("No timeline data", "Select a wider date range."));
                return stack;
            }
            foreach (var pt in timeline.Points.TakeLast(45).Reverse())
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{pt.Date:yyyy-MM-dd} · {pt.OrdersCount} orders").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Gross Profit: {PosFormat.Money(pt.GrossProfit, currency)}").FontSize(11).TextColor(PosColors.SuccessText)
                    }.GridColumn(0),
                    PosUi.Pill(PosFormat.Money(pt.SalesRevenue, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
            return stack;
        }

        if (cat is null || cat.Categories.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No category analytics data", "Need sales data in selected period."));
            return stack;
        }
        stack.Add(PosUi.KpiCard("Category Performance", PosFormat.Money(cat.TotalRevenue, currency), $"Profit {PosFormat.Money(cat.TotalProfit, currency)} · Margin {cat.OverallMarginPercent:N1}%", "Categories", PosColors.Primary, PosColors.PrimarySoft));
        foreach (var row in cat.Categories)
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

    private static VisualNode RenderPickerOverlay(
        string? mode, IReadOnlyList<Lookup> locs, IReadOnlyList<Lookup> cats, IReadOnlyList<Lookup> sups,
        int? locId, int? catId, int? supId, string sortBy,
        Action<int?> setLoc, Action<int?> setCat, Action<int?> setSup, Action<string> setSort, Action onClose)
    {
        if (mode is null) return new MauiReactor.BoxView().HeightRequest(0);
        return mode switch
        {
            "location" => new SearchablePickerModal("Filter Branch", locs.Select(x => new PickerOption(x.Id, x.Name)).ToArray(), locId, o => setLoc(o?.Id), onClose, allowClear: true, clearLabel: "All Branches"),
            "category" => new SearchablePickerModal("Filter Category", cats.Select(x => new PickerOption(x.Id, x.Name)).ToArray(), catId, o => setCat(o?.Id), onClose, allowClear: true, clearLabel: "All Categories"),
            "supplier" => new SearchablePickerModal("Filter Supplier", sups.Select(x => new PickerOption(x.Id, x.Name)).ToArray(), supId, o => setSup(o?.Id), onClose, allowClear: true, clearLabel: "All Suppliers"),
            "sort" => new SearchablePickerModal("Sort Report",
                [
                    new PickerOption(1, "Newest First", "Date descending"),
                    new PickerOption(2, "Oldest First", "Date ascending"),
                    new PickerOption(3, "Highest Amount", "Value descending"),
                    new PickerOption(4, "Lowest Amount", "Value ascending")
                ],
                sortBy switch { "date_asc" => 2, "total_desc" => 3, "total_asc" => 4, _ => 1 },
                o => setSort(o?.Id switch { 2 => "date_asc", 3 => "total_desc", 4 => "total_asc", _ => "date_desc" }), onClose),
            _ => new MauiReactor.BoxView().HeightRequest(0)
        };
    }

    private static string SortLabel(string sort) => sort switch
    {
        "date_asc" => "Oldest",
        "total_desc" => "Highest",
        "total_asc" => "Lowest",
        _ => "Newest"
    };

    private static async Task LoadLookupsAsync(
        PosApiClient api, Action<IReadOnlyList<Lookup>> setLocs, Action<IReadOnlyList<Lookup>> setCats, Action<IReadOnlyList<Lookup>> setSups, CancellationToken ct)
    {
        try
        {
            var lTask = api.GetLocationsAsync(ct);
            var cTask = api.GetCategoriesAsync(ct);
            var sTask = api.GetSuppliersAsync(ct);
            await Task.WhenAll(lTask, cTask, sTask).ConfigureAwait(false);
            if (!ct.IsCancellationRequested)
            {
                setLocs(lTask.Result.Locations);
                setCats(cTask.Result);
                setSups(sTask.Result);
            }
        }
        catch { }
    }

    private static async Task LoadReportAsync(
        PosApiClient api, string tab, string analyticsSub, string stmtAccount,
        string period, DateOnly? customStart, DateOnly? customEnd,
        int? locationId, int? categoryId, int? supplierId, string search, string sortBy, int page,
        Action<ReportPage?> setSales, Action<ProfitReport?> setProfit, Action<ProductSalesReport?> setProducts,
        Action<ReceivingActivityReport?> setReceiving, Action<ExpenseReportDto?> setExpenses,
        Action<StockLossReportPage?> setLoss, Action<BalanceStatement?> setStatement,
        Action<CategoryPerformanceReportData?> setCat, Action<SupplierSalesPerformanceReportData?> setSup,
        Action<InventoryVelocityReportData?> setVel, Action<SalesTimelineReportData?> setTimeline,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            if (!string.IsNullOrWhiteSpace(search))
            {
                await Task.Delay(180, ct).ConfigureAwait(false);
            }
            var apiPeriod = period == "yesterday" ? "custom" : period;
            switch (tab)
            {
                case "profit": setProfit(await api.GetProfitReportAsync(apiPeriod, customStart, customEnd, null, ct).ConfigureAwait(false)); break;
                case "products": setProducts(await api.GetProductSalesReportAsync(apiPeriod, customStart, customEnd, locationId, supplierId, categoryId, search, sortBy, page, 30, ct).ConfigureAwait(false)); break;
                case "receiving": setReceiving(await api.GetReceivingReportAsync(apiPeriod, customStart, customEnd, locationId, supplierId, categoryId, search, sortBy, page, 30, ct).ConfigureAwait(false)); break;
                case "expenses": setExpenses(await api.GetExpenseReportAsync(apiPeriod, customStart, customEnd, locationId, categoryId, search, ct).ConfigureAwait(false)); break;
                case "loss": setLoss(await api.GetStockLossReportAsync(apiPeriod, customStart, customEnd, locationId, supplierId, categoryId, search, page, 30, ct).ConfigureAwait(false)); break;
                case "statements": setStatement(await api.GetStatementAsync(stmtAccount, apiPeriod, customStart, customEnd, locationId, page, 30, ct).ConfigureAwait(false)); break;
                case "analytics":
                    if (analyticsSub == "suppliers") setSup(await api.GetSupplierAnalyticsAsync(customStart, customEnd, locationId, categoryId, search, ct).ConfigureAwait(false));
                    else if (analyticsSub == "velocity") setVel(await api.GetVelocityAnalyticsAsync(60, locationId, categoryId, supplierId, search, ct).ConfigureAwait(false));
                    else if (analyticsSub == "timeline") setTimeline(await api.GetTimelineAnalyticsAsync(customStart, customEnd, locationId, ct).ConfigureAwait(false));
                    else setCat(await api.GetCategoryAnalyticsAsync(customStart, customEnd, locationId, supplierId, search, ct).ConfigureAwait(false));
                    break;
                default: setSales(await api.GetSalesReportAsync(apiPeriod, customStart, customEnd, search, page, 30, locationId, categoryId, supplierId, sortBy, ct).ConfigureAwait(false)); break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task ExportCsvAsync(
        PosApiClient api, ReceiptPrintService ps, string tab, string period, DateOnly? start, DateOnly? end,
        int? locId, string search, string sort, Action<string?> setError, Action<string?> setNotice)
    {
        var kind = tab switch
        {
            "products" => "products",
            "receiving" => "receiving",
            _ => "sales"
        };
        try
        {
            var apiPeriod = period == "yesterday" ? "custom" : period;
            var csv = await api.DownloadCsvReportAsync(kind, apiPeriod, start, end, locId, search, sort);
            await ps.ShareTextFileAsync($"jas_{kind}_{period}.csv", csv, $"Export {kind} CSV");
            setNotice($"Prepared {kind} CSV export.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }
}
