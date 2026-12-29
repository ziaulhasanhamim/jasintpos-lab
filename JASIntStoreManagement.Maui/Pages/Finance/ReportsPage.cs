using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Shiny.Maui.Controls.DataGrid;

namespace JASIntStoreManagement.Maui.Pages;

public sealed record ReportCatalogEntry(
    string Key,
    string Category,
    string Title,
    string Description,
    string Icon,
    Color Accent,
    Color SoftBg,
    string? Policy = null);

public sealed partial class ReportsPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly ReceiptPrintService _printService;
    [Param] private readonly IParameter<PosAppSession> _session;
    [Param] private readonly IParameter<BillNavigationArgs> _billArgs;

    [Prop] private AuthUserResponse? _user;
    [Prop] private string? _initialReport;
    [Prop] private bool _isCompact;
    private static readonly ReportCatalogEntry[] AllReports =
    [
        // 1. Visual Analytics & Intelligence
        new("custanalytics", "Visual Analytics & Intelligence", "Customer Analytics & Segments", "VIP, loyal & at-risk buyers, repeat rate, lifetime value & walk-in share.", "☺", PosColors.Success, PosColors.SuccessSoft, PosPolicies.MakeSales),
        new("categories", "Visual Analytics & Intelligence", "Category Sales Performance", "Department revenue share bars, gross margin comparison & top movers.", "◫", PosColors.Primary, PosColors.PrimarySoft, PosPolicies.ViewFinancialReports),
        new("suppliers", "Visual Analytics & Intelligence", "Supplier Sales Performance", "Vendor revenue, gross profitability, margins & tied-up stock value.", "↓", PosColors.Info, PosColors.InfoSoft, PosPolicies.ViewFinancialReports),
        new("marginmatrix", "Visual Analytics & Intelligence", "Profit Margin Matrix", "Portfolio quadrants: Stars, Cash Cows, Opportunities & Laggards.", "✦", PosColors.Success, PosColors.SuccessSoft, PosPolicies.ViewFinancialReports),
        new("intelligence", "Visual Analytics & Intelligence", "AI Stock Intelligence & Reordering", "Reorder urgency, GMROI, stockout risks & demand forecasts.", "⚡", PosColors.Primary, PosColors.PrimarySoft, PosPolicies.ManageInventory),
        new("velocity", "Visual Analytics & Intelligence", "Dead Stock & Inventory Velocity", "Stagnant capital (30/60/90+ days idle) vs fast turnover SKUs.", "⏳", PosColors.Danger, PosColors.DangerSoft, PosPolicies.ViewFinancialReports),
        new("salestiming", "Visual Analytics & Intelligence", "Sales Timing (Weekday & Hour)", "Compare peak sales volume and returns by day of week and hour.", "◔", PosColors.Info, PosColors.InfoSoft, PosPolicies.ViewFinancialReports),

        // 2. Trading & Inventory
        new("sales", "Trading & Inventory", "Sales Bills & Gross Profit", "Invoices, collected totals, gross profit & click-to-print PDF bills.", "🧾", PosColors.Success, PosColors.SuccessSoft, PosPolicies.MakeSales),
        new("products", "Trading & Inventory", "Item Sales & Returns", "Net quantities, exact realized COGS, discounts & SKU profit.", "◫", PosColors.Primary, PosColors.PrimarySoft, PosPolicies.ManageInventory),
        new("receiving", "Trading & Inventory", "Receiving & Supplier Bills", "Vendor purchases, stock receipts, supplier returns & unpaid balances.", "↓", PosColors.Warning, PosColors.WarningSoft, PosPolicies.ManageInventory),
        new("servicing", "Trading & Inventory", "Mobile Servicing Report", "Technician jobs, collections, parts costs, commissions & shop profit.", "⚙", PosColors.Info, PosColors.InfoSoft, PosPolicies.MakeSales),
        new("valuation", "Trading & Inventory", "Inventory Valuation", "Current cost valuation & stock totals across branches and suppliers.", "৳", PosColors.Info, PosColors.InfoSoft, PosPolicies.ManageInventory),
        new("loss", "Trading & Inventory", "Stock Loss & Waste", "Damaged goods, expired products, promo samples & shrinkage.", "⚠", PosColors.Danger, PosColors.DangerSoft, PosPolicies.ViewFinancialReports),
        new("stockstmt", "Trading & Inventory", "Stock Movement Ledger", "Per-product chronological stock in/out & running inventory balance.", "⇄", PosColors.Primary, PosColors.PrimarySoft, PosPolicies.ManageInventory),

        // 3. Finance & Reconciliation
        new("profit", "Finance & Reconciliation", "Profit & Loss Statement", "Revenue, COGS, expenses, payroll, servicing & net store profit.", "৳", PosColors.Success, PosColors.SuccessSoft, PosPolicies.ViewFinancialReports),
        new("yearprofit", "Finance & Reconciliation", "Year Profit & Loss", "Full-year revenue, operating expenses & net earnings summary.", "৳", PosColors.Success, PosColors.SuccessSoft, PosPolicies.ViewFinancialReports),
        new("expenses", "Finance & Reconciliation", "Expense Analysis & Comparison", "Store location comparison, category spending & card processing fees.", "≡", PosColors.Warning, PosColors.WarningSoft, PosPolicies.ViewFinancialReports),
        new("cashstmt", "Finance & Reconciliation", "Cash Drawer Statement", "Opening balance, cash inflows/outflows & running drawer balance.", "💵", PosColors.Info, PosColors.InfoSoft, PosPolicies.ViewFinancialReports),
        new("bankstmt", "Finance & Reconciliation", "Bank & Digital Statement", "Deposits, payouts, owner transfers & running digital balance.", "🏦", PosColors.Primary, PosColors.PrimarySoft, PosPolicies.ViewFinancialReports),
        new("outstanding", "Finance & Reconciliation", "Outstanding Accounts", "Prioritized customer collections & supplier payables / credits.", "☺", PosColors.Warning, PosColors.WarningSoft, PosPolicies.ViewFinancialReports),
        new("monthrange", "Finance & Reconciliation", "Monthly Finance Trend (+Excel)", "Multi-month revenue, COGS, expenses, payroll & net profit comparison.", "📊", PosColors.Primary, PosColors.PrimarySoft, PosPolicies.ViewFinancialReports),
        new("deliverymargin", "Finance & Reconciliation", "COD & Delivery Margin", "Courier breakdown, shipping charged vs actual courier costs & fines.", "🚚", PosColors.Warning, PosColors.WarningSoft, PosPolicies.ManagePaymentClearing),
    ];

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading reports…"), "Reports & Analytics", _isCompact);
        }

        var api = _api;
        var printService = _printService;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;

        var visibleReports = AllReports
            .Where(r => string.IsNullOrEmpty(r.Policy) || user.HasPolicy(r.Policy))
            .ToArray();

        var normalizedInitial = !string.IsNullOrWhiteSpace(_initialReport)
            && visibleReports.Any(r => r.Key == _initialReport)
            ? _initialReport
            : null;

        var (selectedReport, setSelectedReport) = UseState<string?>(normalizedInitial);
        var (hubCategory, setHubCategory) = UseState("All");
        var (hubSearch, setHubSearch) = UseState("");

        var (period, setPeriod) = UseState("month");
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

        // Extra report-specific filters
        var (custSegment, setCustSegment) = UseState("all");
        var (velDays, setVelDays) = UseState(60);
        var (matrixFilter, setMatrixFilter) = UseState("all");
        var (outSuppliers, setOutSuppliers) = UseState(false);
        var (outCredits, setOutCredits) = UseState(false);
        var (stmtProductId, setStmtProductId) = UseState<int?>(null);

        // Report data states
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
        var (custAnalytics, setCustAnalytics) = UseState<CustomerAnalyticsReport?>(null);
        var (marginMatrix, setMarginMatrix) = UseState<MarginMatrixReportData?>(null);
        var (intelReport, setIntelReport) = UseState<StockIntelligenceReportData?>(null);
        var (timingReport, setTimingReport) = UseState<SalesTimingReport?>(null);
        var (servicingReport, setServicingReport) = UseState<ServicingReportData?>(null);
        var (valuationReport, setValuationReport) = UseState<InventoryValueReport?>(null);
        var (stockStmt, setStockStmt) = UseState<StockStatement?>(null);
        var (outstandingReport, setOutstandingReport) = UseState<OutstandingAccountsReport?>(null);
        var (monthRange, setMonthRange) = UseState<FinancialMonthRange?>(null);
        var (deliveryMargin, setDeliveryMargin) = UseState<DeliveryMarginReportDto?>(null);

        var (loading, setLoading) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        UseEffect(() =>
        {
            var pending = _session.Value.PendingReportKey;
            if (!string.IsNullOrWhiteSpace(pending) && visibleReports.Any(r => r.Key == pending))
            {
                _session.Value.PendingReportKey = null;
                setSelectedReport(pending);
                setPage(1);
                setPeriod(pending == "sales" ? "today" : pending == "yearprofit" ? "year" : "month");
            }
        }, _session.Value.PendingReportKey);

        Hooks.UseAsyncEffect(ct => LoadLookupsAsync(api, setLocations, setCategories, setSuppliers, ct), []);

        UseEffect(() =>
        {
            if (string.IsNullOrWhiteSpace(selectedReport))
            {
                setLoading(false);
                return () => { };
            }
            var cts = new CancellationTokenSource();
            _ = LoadReportAsync(
                api, selectedReport, period, customStart, customEnd,
                locationId, categoryId, supplierId, search, sortBy, page,
                custSegment, velDays, outSuppliers, outCredits, stmtProductId,
                setSalesReport, setProfitReport, setProductsReport, setReceivingReport,
                setExpenseReport, setLossReport, setStatementReport,
                setCatAnalytics, setSupAnalytics, setVelAnalytics,
                setCustAnalytics, setMarginMatrix, setIntelReport, setTimingReport,
                setServicingReport, setValuationReport, setStockStmt, setOutstandingReport,
                setMonthRange, setDeliveryMargin,
                setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, selectedReport, period, customStart, customEnd, locationId, categoryId, supplierId, search, sortBy, page, custSegment, velDays, outSuppliers, outCredits, stmtProductId, tick);

        var padH = isCompact ? 14 : 20;

        if (string.IsNullOrWhiteSpace(selectedReport))
        {
            return PosUi.HostPage(RenderCategoryHub(
                visibleReports,
                hubCategory,
                hubSearch,
                setHubCategory,
                setHubSearch,
                key =>
                {
                    setError(null);
                    setNotice(null);
                    setPage(1);
                    setPeriod(key == "sales" ? "today" : key == "yearprofit" ? "year" : "month");
                    setCustomStart(null);
                    setCustomEnd(null);
                    setSelectedReport(key);
                },
                padH,
                isCompact), "Reports & Analytics", isCompact);
        }

        void OpenBill(int id, string fmt)
        {
            _billArgs.Set(args =>
            {
                args.BillId = id;
                args.Currency = currency;
                args.InitialFormat = fmt;
                args.OnVoided = _ => setTick(tick + 1);
                args.OnExchange = null;
            });
            _ = (CurrentShell is not null
                ? CurrentShell.GoToAsync<BillViewerPage>()
                : (Navigation?.PushAsync<BillViewerPage>() ?? Task.CompletedTask));
        }

        var currentMeta = visibleReports.FirstOrDefault(r => r.Key == selectedReport) ?? visibleReports.First();
        var locLabel = locationId is null ? "All Branches" : locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "Branch";
        var catLabel = categoryId is null ? "All Categories" : categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "Category";
        var supLabel = supplierId is null ? "All Suppliers" : suppliers.FirstOrDefault(s => s.Id == supplierId)?.Name ?? "Supplier";

        var showDateFilter = selectedReport is not ("intelligence" or "velocity" or "valuation" or "outstanding" or "yearprofit" or "monthrange");
        var showEntityFilters = selectedReport is not ("profit" or "yearprofit" or "monthrange");

        return PosUi.HostPage(Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    HStack(
                        PosUi.SecondaryButton("← Reports Hub", () => { setSelectedReport(null); setError(null); setNotice(null); }),
                        VStack(
                            Label(currentMeta.Category.ToUpperInvariant()).FontSize(10).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary),
                            Label(currentMeta.Title).FontSize(isCompact ? 17 : 21).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary)
                        ).Spacing(1)
                    ).Spacing(10).GridColumn(0),
                    FlexLayout(
                        PosUi.SecondaryButton("Switch Report", () => setPickerMode("report")).Margin(0, 0, 6, 4),
                        selectedReport == "monthrange"
                            ? PosUi.SecondaryButton("Export Excel", () => _ = ExportMonthExcelAsync(api, printService, monthRange, locationId, setError, setNotice)).Margin(0, 0, 6, 4)
                            : selectedReport is "sales" or "products" or "receiving" or "valuation" or "stockstmt"
                                ? PosUi.SecondaryButton("Export CSV", () => _ = ExportCsvAsync(api, printService, selectedReport, period, customStart, customEnd, locationId, search, sortBy, setError, setNotice)).Margin(0, 0, 6, 4)
                                : BoxView().WidthRequest(0),
                        PosUi.SecondaryButton("Refresh", () => setTick(tick + 1), !loading).Margin(0, 0, 0, 4)
                    ).Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap).GridColumn(1)
                ),

                showDateFilter
                    ? DateFilterBar.Render(period, customStart, customEnd, (nextPeriod, s, e) =>
                    {
                        setPeriod(nextPeriod);
                        setCustomStart(s);
                        setCustomEnd(e);
                        setPage(1);
                    })
                    : BoxView().HeightRequest(0),

                showEntityFilters
                    ? ScrollView(
                        HStack(
                            PosUi.SearchInput(search, v => { setSearch(v); setPage(1); }, "Filter by keyword, invoice, SKU, party…").WidthRequest(isCompact ? 170 : 230),
                            PosUi.ChipButton($"📍 {locLabel}", locationId.HasValue, () => setPickerMode("location")),
                            PosUi.ChipButton($"Tag: {catLabel}", categoryId.HasValue, () => setPickerMode("category")),
                            PosUi.ChipButton($"Sup: {supLabel}", supplierId.HasValue, () => setPickerMode("supplier")),
                            selectedReport is "sales" or "products" or "receiving"
                                ? PosUi.ChipButton($"Sort: {SortLabel(sortBy)}", sortBy != "date_desc", () => setPickerMode("sort"))
                                : BoxView().WidthRequest(0),
                            selectedReport == "stockstmt" && stockStmt is not null
                                ? PosUi.ChipButton($"Item: {stockStmt.ProductName}", true, () => setPickerMode("stockproduct"), PosColors.Info)
                                : BoxView().WidthRequest(0)
                        ).Spacing(6)
                    ).Orientation(ScrollOrientation.Horizontal)
                    : BoxView().HeightRequest(0)
            ).Spacing(8).GridRow(0).Margin(padH, 12, padH, 8),

            (error is not null || notice is not null)
                ? VStack(
                    error is not null ? PosUi.Banner(error, true, () => setError(null)) : BoxView().HeightRequest(0),
                    notice is not null ? PosUi.Banner(notice, false, () => setNotice(null)) : BoxView().HeightRequest(0)
                  ).Spacing(6).GridRow(1).Margin(padH, 0, padH, 8)
                : (VisualNode)BoxView().HeightRequest(0).GridRow(1),

            ScrollView(
                loading
                    ? PosUi.LoadingBox($"Generating {currentMeta.Title}…")
                    : selectedReport switch
                    {
                        "custanalytics" => RenderCustomerAnalytics(custAnalytics, custSegment, s => setCustSegment(s), currency),
                        "categories" => RenderCategoryAnalytics(catAnalytics, currency),
                        "suppliers" => RenderSupplierAnalytics(supAnalytics, currency),
                        "marginmatrix" => RenderMarginMatrix(marginMatrix, matrixFilter, setMatrixFilter, currency),
                        "intelligence" => RenderIntelligence(intelReport, currency),
                        "velocity" => RenderVelocityAnalytics(velAnalytics, velDays, setVelDays, currency),
                        "salestiming" => RenderSalesTiming(timingReport, currency),
                        "products" => RenderProductSales(productsReport, currency, page, setPage, isCompact),
                        "receiving" => RenderReceiving(receivingReport, currency, page, setPage, isCompact),
                        "servicing" => RenderServicingReport(servicingReport, currency),
                        "valuation" => RenderValuation(valuationReport, currency, page, setPage, isCompact),
                        "loss" => RenderStockLoss(lossReport, currency, page, setPage, isCompact),
                        "stockstmt" => RenderStockStatement(stockStmt, currency, page, setPage, isCompact),
                        "profit" or "yearprofit" => RenderProfit(profitReport, currency, selectedReport == "yearprofit"),
                        "expenses" => RenderExpenseReport(expenseReport, currency),
                        "cashstmt" or "bankstmt" => RenderStatement(statementReport, selectedReport == "bankstmt" ? "bank" : "cash", currency, page, setPage, isCompact),
                        "outstanding" => RenderOutstanding(outstandingReport, outSuppliers, outCredits, setOutSuppliers, setOutCredits, currency, page, setPage, isCompact),
                        "monthrange" => RenderMonthRange(monthRange, currency),
                        "deliverymargin" => RenderDeliveryMargin(deliveryMargin, currency),
                        _ => RenderSales(salesReport, currency, page, setPage, isCompact, OpenBill)
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14),

            RenderPickerOverlay(
                pickerMode, visibleReports, locations, categories, suppliers, stockStmt?.AvailableProducts ?? [],
                selectedReport, locationId, categoryId, supplierId, stmtProductId, sortBy,
                key => { setSelectedReport(key); setPage(1); },
                v => { setLocationId(v); setPage(1); },
                v => { setCategoryId(v); setPage(1); },
                v => { setSupplierId(v); setPage(1); },
                v => { setStmtProductId(v); setPage(1); },
                v => { setSortBy(v); setPage(1); },
                () => setPickerMode(null))
                .GridRowSpan(3)
        ), currentMeta.Title, isCompact);
    }

    // ── Step 1: Categorized Reports Hub ───────────────────────────────────────

    private static VisualNode RenderCategoryHub(
        ReportCatalogEntry[] reports,
        string selectedCategory,
        string query,
        Action<string> setCategory,
        Action<string> setQuery,
        Action<string> onSelectReport,
        int padH,
        bool isCompact)
    {
        var categoryNames = reports.Select(r => r.Category).Distinct().ToArray();
        var filtered = reports.Where(r =>
            (selectedCategory == "All" || r.Category == selectedCategory) &&
            (string.IsNullOrWhiteSpace(query)
                || r.Title.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)
                || r.Description.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)
                || r.Category.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        var catPills = new MauiReactor.HStack
        {
            PosUi.ChipButton($"All ({reports.Length})", selectedCategory == "All", () => setCategory("All"))
        }.Spacing(6);

        foreach (var cat in categoryNames)
        {
            var cap = cat;
            var count = reports.Count(r => r.Category == cap);
            catPills.Add(PosUi.ChipButton($"{cap} ({count})", selectedCategory == cap, () => setCategory(cap)));
        }

        var contentStack = new MauiReactor.VStack().Spacing(14);
        var groups = filtered.GroupBy(r => r.Category);
        foreach (var grp in groups)
        {
            var grpItems = grp.ToArray();
            var grpStack = new MauiReactor.VStack
            {
                HStack(
                    Label(grp.Key).FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    PosUi.Pill($"{grpItems.Length} reports", PosColors.PrimarySoft, PosColors.Primary)
                ).Spacing(8)
            }.Spacing(8);

            if (isCompact)
            {
                foreach (var entry in grpItems)
                {
                    grpStack.Add(RenderReportHubCard(entry, onSelectReport));
                }
            }
            else
            {
                for (var i = 0; i < grpItems.Length; i += 2)
                {
                    var left = RenderReportHubCard(grpItems[i], onSelectReport).GridColumn(0).Margin(0, 0, 6, 0);
                    var right = i + 1 < grpItems.Length
                        ? RenderReportHubCard(grpItems[i + 1], onSelectReport).GridColumn(1).Margin(6, 0, 0, 0)
                        : (MauiReactor.IView)BoxView().WidthRequest(0).GridColumn(1);
                    grpStack.Add(Grid("Auto", "*,*", left, right));
                }
            }

            contentStack.Add(grpStack);
        }

        if (filtered.Length == 0)
        {
            contentStack.Add(PosUi.EmptyCard("No matching reports", "Try clearing your search filter or picking All Categories."));
        }

        return Grid("Auto,*", "*",
            VStack(
                VStack(
                    Label("BUSINESS INTELLIGENCE & REPORTS").FontSize(10).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary),
                    Label("Select a Report Category").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    Label("Choose a report category below to drill into interactive analytics, PDF bills, statements & exports.")
                        .FontSize(12).TextColor(PosColors.TextSecondary)
                ).Spacing(2),
                PosUi.SearchInput(query, setQuery, "Search reports (e.g. customer, profit, timing, stock, ledger…)"),
                ScrollView(catPills).Orientation(ScrollOrientation.Horizontal)
            ).Spacing(8).GridRow(0).Margin(padH, 14, padH, 8),

            ScrollView(contentStack).GridRow(1).Margin(padH, 0, padH, 16)
        );
    }

    private static MauiReactor.Border RenderReportHubCard(ReportCatalogEntry entry, Action<string> onSelect) =>
        PosUi.ClickableCard(
            Grid("Auto", "Auto,*,Auto",
                Border(
                    Label(entry.Icon).FontSize(17).TextColor(entry.Accent).HCenter().VCenter()
                )
                .StrokeShape(new RoundRectangle().CornerRadius(10))
                .BackgroundColor(entry.SoftBg)
                .HeightRequest(38)
                .WidthRequest(38)
                .GridColumn(0),

                VStack(
                    Label(entry.Title).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    Label(entry.Description).FontSize(11).TextColor(PosColors.TextSecondary).LineBreakMode(LineBreakMode.WordWrap)
                ).Spacing(2).Margin(10, 0, 8, 0).GridColumn(1),

                Label("›").FontSize(18).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextMuted).VCenter().GridColumn(2)
            ),
            () => onSelect(entry.Key),
            padding: new Thickness(12));

    // ── Step 2: Report Renderers ──────────────────────────────────────────────

    private static VisualNode RenderSales(ReportPage? r, string currency, int page, Action<int> setPage, bool isCompact, Action<int, string> onOpenBill)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No sales in this period", "Change dates, branch, or search filters.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Sales Total", PosFormat.Money(r.Total, currency), $"{r.Count} invoices · Paid {PosFormat.Money(r.Paid, currency)}", $"{r.Range.Start:MM-dd}→{r.Range.End:MM-dd}", PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Gross Profit", r.Profit.HasValue ? PosFormat.Money(r.Profit.Value, currency) : "—", r.Cost.HasValue ? $"COGS: {PosFormat.Money(r.Cost.Value, currency)}" : "Permission hidden", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),

            PosShinyWidgets.DataGrid<ReportRow>(
                r.Rows,
                () =>
                [
                    new DataGridColumn { Title = "Invoice #", Width = new GridLength(1.1, GridUnitType.Star), Sortable = true, ValueGetter = o => ((ReportRow)o).Number },
                    new DataGridColumn { Title = "Customer", Width = new GridLength(1.5, GridUnitType.Star), Sortable = true, ValueGetter = o => ((ReportRow)o).Party },
                    new DataGridColumn { Title = "Date", Width = new GridLength(1.15, GridUnitType.Star), Sortable = true, ValueGetter = o => ((ReportRow)o).At.ToLocalTime(), TextFormatter = v => v is DateTimeOffset dt ? dt.ToString("yyyy-MM-dd HH:mm") : "" },
                    new DataGridColumn { Title = "Paid", Width = new GridLength(0.95, GridUnitType.Star), Sortable = true, Alignment = DataGridCellAlignment.End, ValueGetter = o => ((ReportRow)o).Paid, TextFormatter = v => v is decimal d ? PosFormat.Money(d, currency) : "" },
                    new DataGridColumn { Title = "Total", Width = new GridLength(1.0, GridUnitType.Star), Sortable = true, Alignment = DataGridCellAlignment.End, ValueGetter = o => ((ReportRow)o).Total, TextFormatter = v => v is decimal d ? PosFormat.Money(d, currency) : "" }
                ],
                onRowSelected: row => onOpenBill(row.Id, "a4"),
                isCompact: isCompact,
                emptyText: "No sales in this period",
                heightRequest: isCompact ? 380 : 460,
                key: $"sales-report-dg-{isCompact}"),

            PosUi.PaginationBar(page, 30, r.Count, setPage, isCompact: isCompact)
        }.Spacing(8);
        return stack;
    }

    private static VisualNode RenderCustomerAnalytics(CustomerAnalyticsReport? r, string segment, Action<string> setSegment, string currency)
    {
        if (r is null) return PosUi.EmptyCard("No customer analytics", "Try widening the date range.");
        var segBar = new MauiReactor.HStack
        {
            PosUi.ChipButton("All Segments", segment == "all", () => setSegment("all"))
        }.Spacing(6);
        foreach (var s in r.Segments)
        {
            var val = s.Segment.ToString().ToLowerInvariant();
            segBar.Add(PosUi.ChipButton($"{s.Label} ({s.CustomerCount})", string.Equals(segment, val, StringComparison.OrdinalIgnoreCase), () => setSegment(val)));
        }

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Active Buyers", $"{r.ActiveCustomers} / {r.TotalCustomers}", $"{r.RepeatCustomers} repeat buyers ({r.RepeatBuyerRatePercent:N1}%)", "Retention", PosColors.Success, PosColors.SuccessSoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Walk-In vs Named", PosFormat.Money(r.NamedCustomerSales, currency), $"Walk-in: {PosFormat.Money(r.WalkInSales, currency)} ({r.WalkInSharePercent:N1}%)", $"LTV {PosFormat.Money(r.AverageCustomerLifetimeValue, currency)}", PosColors.Primary, PosColors.PrimarySoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),
            new MauiReactor.ScrollView(segBar).Orientation(ScrollOrientation.Horizontal)
        }.Spacing(8);

        foreach (var seg in r.Segments.Where(s => s.CustomerCount > 0))
        {
            var share = Math.Clamp((double)(seg.SharePercent / 100m), 0.0, 1.0);
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label($"{seg.Label} ({seg.CustomerCount} customers)").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                    new MauiReactor.Label($"{PosFormat.Money(seg.TotalSpend, currency)} ({seg.SharePercent:N1}%)").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.ProgressBar().Progress(share).ProgressColor(PosColors.Primary).HeightRequest(6)
            }.Spacing(4), padding: new Thickness(10)));
        }

        var custRows = r.Customers.Take(60).ToArray();
        stack.Add(PosShinyWidgets.DataGrid<CustomerAnalyticsRow>(
            custRows,
            () =>
            [
                new DataGridColumn { Title = "Customer", Width = new GridLength(1.6, GridUnitType.Star), Sortable = true, ValueGetter = o => ((CustomerAnalyticsRow)o).Name },
                new DataGridColumn { Title = "Segment", Width = new GridLength(0.95, GridUnitType.Star), Sortable = true, ValueGetter = o => ((CustomerAnalyticsRow)o).Segment.ToString() },
                new DataGridColumn { Title = "Orders", Width = new GridLength(0.7, GridUnitType.Star), Sortable = true, Alignment = DataGridCellAlignment.End, ValueGetter = o => ((CustomerAnalyticsRow)o).OrderCount },
                new DataGridColumn { Title = "Avg Order", Width = new GridLength(1.0, GridUnitType.Star), Sortable = true, Alignment = DataGridCellAlignment.End, ValueGetter = o => ((CustomerAnalyticsRow)o).AverageOrderValue, TextFormatter = v => v is decimal d ? PosFormat.Money(d, currency) : "" },
                new DataGridColumn { Title = "Due", Width = new GridLength(0.95, GridUnitType.Star), Sortable = true, Alignment = DataGridCellAlignment.End, ValueGetter = o => ((CustomerAnalyticsRow)o).CurrentBalance, TextFormatter = v => v is decimal d ? PosFormat.Money(d, currency) : "" },
                new DataGridColumn { Title = "Total Spend", Width = new GridLength(1.1, GridUnitType.Star), Sortable = true, Alignment = DataGridCellAlignment.End, ValueGetter = o => ((CustomerAnalyticsRow)o).TotalSpend, TextFormatter = v => v is decimal d ? PosFormat.Money(d, currency) : "" }
            ],
            emptyText: "No customer rows",
            heightRequest: 400,
            key: "cust-analytics-dg"));
        return stack;
    }

    private static VisualNode RenderMarginMatrix(MarginMatrixReportData? m, string filter, Action<string> setFilter, string currency)
    {
        if (m is null) return PosUi.EmptyCard("No margin matrix data", "Adjust dates or branch filters.");
        var chips = new MauiReactor.HStack
        {
            PosUi.ChipButton($"All ({m.Items.Count})", filter == "all", () => setFilter("all")),
            PosUi.ChipButton($"Stars ({m.StarsCount})", filter == "star", () => setFilter("star"), PosColors.Success),
            PosUi.ChipButton($"Cash Cows ({m.CashCowsCount})", filter == "cashcow", () => setFilter("cashcow"), PosColors.Info),
            PosUi.ChipButton($"Opportunities ({m.OpportunitiesCount})", filter == "opportunity", () => setFilter("opportunity"), PosColors.Primary),
            PosUi.ChipButton($"Laggards ({m.LaggardsCount})", filter == "laggard", () => setFilter("laggard"), PosColors.Danger)
        }.Spacing(6);

        var items = m.Items.Where(i => filter == "all" || i.Quadrant.ToString().Equals(filter, StringComparison.OrdinalIgnoreCase)).Take(80).ToArray();
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Portfolio Quadrants", $"{m.StarsCount} Stars · {m.CashCowsCount} Cash Cows", $"Median Margin {m.MedianMargin:N1}% · Median Vol {m.MedianVolume:0.##}", m.IsMlPowered ? "ML Portfolio" : "Matrix", PosColors.Primary, PosColors.PrimarySoft),
            new MauiReactor.ScrollView(chips).Orientation(ScrollOrientation.Horizontal)
        }.Spacing(8);

        foreach (var row in items)
        {
            var badgeBg = row.Quadrant switch
            {
                MarginQuadrant.Star => PosColors.SuccessSoft,
                MarginQuadrant.CashCow => PosColors.InfoSoft,
                MarginQuadrant.Opportunity => PosColors.PrimarySoft,
                _ => PosColors.DangerSoft
            };
            var badgeFg = row.Quadrant switch
            {
                MarginQuadrant.Star => PosColors.SuccessText,
                MarginQuadrant.CashCow => PosColors.InfoText,
                MarginQuadrant.Opportunity => PosColors.Primary,
                _ => PosColors.DangerText
            };
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{row.ProductName} · {row.CategoryName}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Sold {row.UnitsSold:0.##} · Rev {PosFormat.Money(row.TotalRevenue, currency)} · Margin {row.MarginPercent:N1}%").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill($"{row.Quadrant} ({PosFormat.Money(row.TotalProfit, currency)})", badgeBg, badgeFg).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderIntelligence(StockIntelligenceReportData? d, string currency)
    {
        if (d is null) return PosUi.EmptyCard("No stock intelligence available", "Try refreshing.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Urgent Reorder Value", PosFormat.Money(d.UrgentReorderValue, currency), $"{d.UrgentReorderSkuCount} critical SKUs · Anchor {d.CashFlowAnchorCount}", "AI Forecast", PosColors.Warning, PosColors.WarningSoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Trapped Dead Stock", PosFormat.Money(d.TrappedDeadStockValue, currency), $"{d.DeadStockSkuCount} dead SKUs · Total Inv {PosFormat.Money(d.TotalInventoryInvestment, currency)}", null, PosColors.Danger, PosColors.DangerSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

        foreach (var item in d.Items.OrderBy(i => i.ReorderUrgency).Take(60))
        {
            var isUrgent = item.ReorderUrgency <= StockReorderUrgency.OrderSoon;
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{item.ProductName} ({item.ReorderUrgency})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Stock {item.CurrentStock:0.##} · {item.DaysOfSupply:0.#}d supply · GMROI {item.Gmroi:N2} · Rec Order: {item.RecommendedOrderQty:0.##}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(item.TiedUpCapital, currency), isUrgent ? PosColors.WarningSoft : PosColors.SurfaceMuted, isUrgent ? PosColors.WarningText : PosColors.TextPrimary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderSalesTiming(SalesTimingReport? r, string currency)
    {
        if (r is null) return PosUi.EmptyCard("No timing data", "Try widening date range.");
        string[] dayNames = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
        var maxDay = Math.Max(1m, r.Weekdays.Select(w => w.NetSales).DefaultIfEmpty(1m).Max());
        var maxHour = Math.Max(1m, r.Hours.Select(h => h.NetSales).DefaultIfEmpty(1m).Max());

        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Sales Timing", r.TimeZone, $"{r.Range.Start:yyyy-MM-dd} → {r.Range.End:yyyy-MM-dd}", "Heatmap", PosColors.Info, PosColors.InfoSoft),
            new MauiReactor.Label("By Day of Week").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary)
        }.Spacing(8);

        for (var i = 0; i < Math.Min(7, r.Weekdays.Count); i++)
        {
            var b = r.Weekdays[i];
            var progress = Math.Clamp((double)(b.NetSales / maxDay), 0.0, 1.0);
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label($"{dayNames[i]} · {b.Sales} sales / {b.Returns} returns").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                    new MauiReactor.Label(PosFormat.Money(b.NetSales, currency)).FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.ProgressBar().Progress(progress).ProgressColor(PosColors.Primary).HeightRequest(6)
            }.Spacing(4), padding: new Thickness(10)));
        }

        stack.Add(new MauiReactor.Label("By Hour of Day").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).Margin(0, 6, 0, 0));
        for (var h = 0; h < Math.Min(24, r.Hours.Count); h++)
        {
            var b = r.Hours[h];
            if (b.Sales == 0 && b.Returns == 0 && b.NetSales == 0) continue;
            var progress = Math.Clamp((double)(b.NetSales / maxHour), 0.0, 1.0);
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label($"{h:00}:00–{h:00}:59 · {b.Sales} sales").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                    new MauiReactor.Label(PosFormat.Money(b.NetSales, currency)).FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.SuccessText).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.ProgressBar().Progress(progress).ProgressColor(PosColors.Success).HeightRequest(6)
            }.Spacing(4), padding: new Thickness(8)));
        }
        return stack;
    }

    private static VisualNode RenderServicingReport(ServicingReportData? r, string currency)
    {
        if (r is null) return PosUi.EmptyCard("No servicing activity", "Try another date range.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Servicing Revenue", PosFormat.Money(r.Summary.TotalServicingAmount, currency), $"Shop Profit: {PosFormat.Money(r.Summary.TotalShopProfit, currency)}", "Servicing", PosColors.Info, PosColors.InfoSoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Technician Cuts", PosFormat.Money(r.Summary.TotalTechnicianCut, currency), $"Parts Cost: {PosFormat.Money(r.Summary.TotalCost, currency)}", null, PosColors.Primary, PosColors.PrimarySoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

        foreach (var t in r.TechnicianSummaries)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{t.TechnicianName} · {t.LocationName}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{t.DaysWorked}d · {t.CommissionRate:0.#}% cut · Tech {PosFormat.Money(t.TechnicianCut, currency)} · Shop {PosFormat.Money(t.ShopProfit, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(t.TotalServicing, currency), PosColors.InfoSoft, PosColors.InfoText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderValuation(InventoryValueReport? r, string currency, int page, Action<int> setPage, bool isCompact)
    {
        if (r is null || r.Rows.Count == 0) return PosUi.EmptyCard("No inventory valuation rows", "Change branch/supplier filters.");
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Total Stock Value", PosFormat.Money(r.TotalValue, currency), $"{r.Count} products evaluated", "Cost Basis", PosColors.Info, PosColors.InfoSoft)
        }.Spacing(8);

        foreach (var row in r.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{row.Name} ({row.Quantity:0.##} {row.Unit})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{row.Supplier} · Unit Cost {PosFormat.Money(row.UnitCost, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(row.Value, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        stack.Add(PosUi.PaginationBar(page, 30, r.Count, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderStockStatement(StockStatement? s, string currency, int page, Action<int> setPage, bool isCompact)
    {
        if (s is null) return PosUi.EmptyCard("No stock statement", "Select an item to view its ledger.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard($"{s.ProductName}", $"{s.ClosingQuantity:0.##} {s.Unit}", $"Open {s.OpeningQuantity:0.##} · In +{s.InQuantity:0.##} · Out -{s.OutQuantity:0.##}", "Closing Qty", PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Closing Value", PosFormat.Money(s.ClosingValue, currency), $"Unit Cost {PosFormat.Money(s.CurrentCostPrice, currency)}", s.LocationName ?? "All", PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

        foreach (var row in s.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{row.Type} · {row.OccurredAt.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{row.LocationName} · {row.Reference} · Bal {row.RunningBalance:0.##} {s.Unit}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(row.QuantityChange >= 0 ? $"+{row.QuantityChange:0.##}" : $"{row.QuantityChange:0.##}",
                    row.QuantityChange >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft,
                    row.QuantityChange >= 0 ? PosColors.SuccessText : PosColors.DangerText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        if (s.TotalCount > 0) stack.Add(PosUi.PaginationBar(page, 50, s.TotalCount, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderOutstanding(
        OutstandingAccountsReport? r,
        bool suppliers,
        bool credits,
        Action<bool> setSuppliers,
        Action<bool> setCredits,
        string currency,
        int page,
        Action<int> setPage,
        bool isCompact)
    {
        var toggles = new MauiReactor.HStack
        {
            PosUi.ChipButton("Customers", !suppliers, () => { setSuppliers(false); setPage(1); }),
            PosUi.ChipButton("Suppliers", suppliers, () => { setSuppliers(true); setPage(1); }),
            PosUi.ChipButton("Dues / Payables", !credits, () => { setCredits(false); setPage(1); }, PosColors.Warning),
            PosUi.ChipButton("Advance Credits", credits, () => { setCredits(true); setPage(1); }, PosColors.Success)
        }.Spacing(6);

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(toggles).Orientation(ScrollOrientation.Horizontal)
        }.Spacing(8);

        if (r is null)
        {
            stack.Add(PosUi.EmptyCard("No balances", "Adjust filters."));
            return stack;
        }

        stack.Add(new MauiReactor.Grid
        {
            PosUi.KpiCard("Total Dues", PosFormat.Money(r.Due, currency), suppliers ? "Owed to suppliers" : "Owed by customers", null, PosColors.Warning, PosColors.WarningSoft).GridColumn(0).Margin(0, 0, 6, 0),
            PosUi.KpiCard("Total Credits", PosFormat.Money(r.Credit, currency), "Advance / overpaid", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
        }.Rows("Auto").Columns("*,*"));

        foreach (var row in r.Rows.Items)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.Label(row.Name).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter().GridColumn(0),
                PosUi.Pill(PosFormat.Money(Math.Abs(row.Balance), currency), row.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft, row.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        stack.Add(PosUi.PaginationBar(page, r.Rows.Pagination.Size, r.Rows.Pagination.Total, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderMonthRange(FinancialMonthRange? r, string currency)
    {
        if (r is null || r.Months.Count == 0) return PosUi.EmptyCard("No monthly history", "Try refreshing.");
        var a = r.Actual;
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Period Revenue", PosFormat.Money(a.Sales, currency), $"Gross Profit {PosFormat.Money(a.GrossProfit, currency)}", $"{r.First:yyyy-MM}→{r.Last:yyyy-MM}", PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Period Net Profit", PosFormat.Money(a.NetProfit, currency), $"Exp {PosFormat.Money(a.Expenses, currency)} · Pay {PosFormat.Money(a.Payroll, currency)}", r.LocationName, a.NetProfit >= 0 ? PosColors.Success : PosColors.Danger, a.NetProfit >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

        foreach (var m in r.Months)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{m.Month:yyyy MMM}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Sales {PosFormat.Money(m.Actual.Sales, currency)} · Gross {PosFormat.Money(m.Actual.GrossProfit, currency)} · Exp {PosFormat.Money(m.Actual.Expenses, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(m.Actual.NetProfit, currency), m.Actual.NetProfit >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft, m.Actual.NetProfit >= 0 ? PosColors.SuccessText : PosColors.DangerText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderDeliveryMargin(DeliveryMarginReportDto? r, string currency)
    {
        if (r is null) return PosUi.EmptyCard("No delivery margin data", "Adjust dates or branch.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Delivery Charged", PosFormat.Money(r.TotalDeliveryChargedAllOrders, currency), $"Actual Courier Cost: {PosFormat.Money(r.TotalActualDeliveryCostOnOrders, currency)}", "COD", PosColors.Info, PosColors.InfoSoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Net Delivery Margin", PosFormat.Money(r.TotalOrderMargin, currency), $"Returned: {r.ReturnedOrderCount} · Fines {PosFormat.Money(r.TotalDeliveryFines, currency)}", null, r.TotalOrderMargin >= 0 ? PosColors.Success : PosColors.Danger, r.TotalOrderMargin >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

        foreach (var c in r.ByCourier)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{c.Courier} ({c.OrderCount} orders)").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"COD {PosFormat.Money(c.TotalCodAmount, currency)} · Charged {PosFormat.Money(c.TotalDeliveryCharged, currency)} · Cost {PosFormat.Money(c.TotalActualCost, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(c.TotalMargin, currency), c.TotalMargin >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft, c.TotalMargin >= 0 ? PosColors.SuccessText : PosColors.DangerText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderProfit(ProfitReport? p, string currency, bool isYear)
    {
        if (p is null) return PosUi.EmptyCard("No profit data", "Try another date range.");
        var net = p.Revenue - p.Cogs - p.Expenses - p.Salaries + p.ServicingProfit + p.DeliveryIncome + p.DeliveryFines + p.StockVariance;
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard(isYear ? "Annual Net Profit" : "Net Profit", PosFormat.Money(net, currency), $"Revenue {PosFormat.Money(p.Revenue, currency)} · COGS {PosFormat.Money(p.Cogs, currency)}", isYear ? "Full Year" : "P&L", net >= 0 ? PosColors.Success : PosColors.Danger, net >= 0 ? PosColors.SuccessSoft : PosColors.DangerSoft),
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Gross Sales: {PosFormat.Money(p.GrossSales, currency)} · Returns: {PosFormat.Money(p.Returns, currency)} · Discounts: {PosFormat.Money(p.Discount, currency)}").FontSize(12).TextColor(PosColors.TextPrimary),
                new MauiReactor.Label($"Expenses: {PosFormat.Money(p.Expenses, currency)} · Salaries: {PosFormat.Money(p.Salaries, currency)}").FontSize(12).TextColor(PosColors.TextSecondary),
                new MauiReactor.Label($"Servicing Profit: {PosFormat.Money(p.ServicingProfit, currency)} · Delivery: {PosFormat.Money(p.DeliveryIncome + p.DeliveryFines, currency)} · Stock Variance: {PosFormat.Money(p.StockVariance, currency)}").FontSize(12).TextColor(PosColors.SuccessText)
            }.Spacing(4))
        }.Spacing(8);

        foreach (var row in p.Periods)
        {
            var rowNet = row.Revenue - row.Cogs - row.Expenses - row.Salaries + row.ServicingProfit + row.DeliveryIncome + row.DeliveryFines + row.StockVariance;
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(row.Label).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Rev: {PosFormat.Money(row.Revenue, currency)} · COGS: {PosFormat.Money(row.Cogs, currency)} · Exp: {PosFormat.Money(row.Expenses, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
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
            PosUi.KpiCard("Total Expenses", PosFormat.Money(r.TotalExpenses, currency), $"Top: {r.TopCategoryName ?? "—"} ({PosFormat.Money(r.TopCategoryAmount, currency)}) · Fees: {PosFormat.Money(r.ProcessingFeesTotal, currency)}", null, PosColors.Warning, PosColors.WarningSoft)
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

    private static VisualNode RenderStockLoss(StockLossReportPage? r, string currency, int page, Action<int> setPage, bool isCompact)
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
                PosUi.Pill(PosFormat.Money(row.TotalLoss, currency), PosColors.DangerSoft, PosColors.DangerText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        if (r.Pagination is not null) stack.Add(PosUi.PaginationBar(page, r.Pagination.Size, r.Pagination.Total, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderStatement(BalanceStatement? s, string account, string currency, int page, Action<int> setPage, bool isCompact)
    {
        if (s is null) return PosUi.EmptyCard("No statement entries", "Adjust date range or branch.");
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Opening → Closing", PosFormat.Money(s.Closing, currency), $"Opening: {PosFormat.Money(s.Opening, currency)}", account.ToUpperInvariant(), PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("In / Out Movement", $"+{PosFormat.Money(s.MoneyIn, currency)}", $"Out: -{PosFormat.Money(s.MoneyOut, currency)}", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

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
        if (s.Count > 0) stack.Add(PosUi.PaginationBar(page, 30, s.Count, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderCategoryAnalytics(CategoryPerformanceReportData? cat, string currency)
    {
        if (cat is null || cat.Categories.Count == 0) return PosUi.EmptyCard("No category analytics data", "Need sales data in selected period.");
        var maxRev = Math.Max(1m, cat.Categories.Select(c => c.TotalRevenue).DefaultIfEmpty(1m).Max());
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Category Performance", PosFormat.Money(cat.TotalRevenue, currency), $"Profit {PosFormat.Money(cat.TotalProfit, currency)} · Margin {cat.OverallMarginPercent:N1}%", "Categories", PosColors.Primary, PosColors.PrimarySoft)
        }.Spacing(8);

        foreach (var row in cat.Categories)
        {
            var share = Math.Clamp((double)(row.TotalRevenue / maxRev), 0.0, 1.0);
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label(row.CategoryName).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Units: {row.UnitsSold:0.##} · Share: {row.RevenueSharePercent:N1}% · Margin: {row.MarginPercent:N1}%").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(PosFormat.Money(row.TotalRevenue, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.ProgressBar().Progress(share).ProgressColor(PosColors.Primary).HeightRequest(6)
            }.Spacing(6), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderSupplierAnalytics(SupplierSalesPerformanceReportData? sup, string currency)
    {
        if (sup is null || sup.Suppliers.Count == 0) return PosUi.EmptyCard("No supplier analytics", "Adjust dates or filters.");
        var maxRev = Math.Max(1m, sup.Suppliers.Select(s => s.TotalRevenue).DefaultIfEmpty(1m).Max());
        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Supplier Sales", PosFormat.Money(sup.TotalRevenue, currency), $"Profit: {PosFormat.Money(sup.TotalProfit, currency)} · Stock Value: {PosFormat.Money(sup.TotalStockValue, currency)}", "Suppliers", PosColors.Primary, PosColors.PrimarySoft)
        }.Spacing(8);

        foreach (var r in sup.Suppliers.Take(50))
        {
            var share = Math.Clamp((double)(r.TotalRevenue / maxRev), 0.0, 1.0);
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label(r.SupplierName).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Units: {r.UnitsSold:0.##} · Margin: {r.MarginPercent:N1}% · Stock: {PosFormat.Money(r.CurrentStockValue, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(PosFormat.Money(r.TotalRevenue, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.ProgressBar().Progress(share).ProgressColor(PosColors.Info).HeightRequest(6)
            }.Spacing(6), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderVelocityAnalytics(InventoryVelocityReportData? vel, int daysThreshold, Action<int> setDays, string currency)
    {
        var dayChips = new MauiReactor.HStack
        {
            PosUi.ChipButton("30+ Days", daysThreshold == 30, () => setDays(30)),
            PosUi.ChipButton("60+ Days", daysThreshold == 60, () => setDays(60)),
            PosUi.ChipButton("90+ Days", daysThreshold == 90, () => setDays(90)),
            PosUi.ChipButton("180+ Days", daysThreshold == 180, () => setDays(180))
        }.Spacing(6);

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(dayChips).Orientation(ScrollOrientation.Horizontal)
        }.Spacing(8);

        if (vel is null || vel.Items.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No inventory velocity rows", "Adjust branch/category filters."));
            return stack;
        }
        stack.Add(PosUi.KpiCard("Dead Stock Capital", PosFormat.Money(vel.TotalDeadStockCapital, currency), $"{vel.DeadStockItemsCount} dead SKUs · {vel.FastMoversCount} fast movers", $"{vel.DaysThreshold}d", PosColors.Danger, PosColors.DangerSoft));
        foreach (var r in vel.Items.Take(60))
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

    private static VisualNode RenderPickerOverlay(
        string? mode,
        ReportCatalogEntry[] reports,
        IReadOnlyList<Lookup> locs,
        IReadOnlyList<Lookup> cats,
        IReadOnlyList<Lookup> sups,
        IReadOnlyList<Lookup> stockProducts,
        string? currentReport,
        int? locId,
        int? catId,
        int? supId,
        int? stockProdId,
        string sortBy,
        Action<string> onPickReport,
        Action<int?> setLoc,
        Action<int?> setCat,
        Action<int?> setSup,
        Action<int?> setStockProd,
        Action<string> setSort,
        Action onClose)
    {
        if (mode is null) return new MauiReactor.BoxView().HeightRequest(0);
        return mode switch
        {
            "report" => new SearchablePickerModal()
                .Title("Switch Report")
                .StaticItems(reports.Select((r, idx) => new PickerOption(idx + 1, r.Title, r.Category)).ToArray())
                .SelectedId(Array.FindIndex(reports, r => r.Key == currentReport) + 1)
                .OnSelect(o =>
                {
                    if (o is not null && o.Id >= 1 && o.Id <= reports.Length)
                        onPickReport(reports[o.Id - 1].Key);
                })
                .OnClose(onClose),
            "location" => new SearchablePickerModal()
                .Title("Filter Branch")
                .StaticItems(locs.Select(x => new PickerOption(x.Id, x.Name)).ToArray())
                .SelectedId(locId)
                .OnSelect(o => setLoc(o?.Id))
                .OnClose(onClose)
                .AllowClear(true)
                .ClearLabel("All Branches"),
            "category" => new SearchablePickerModal()
                .Title("Filter Category")
                .StaticItems(cats.Select(x => new PickerOption(x.Id, x.Name)).ToArray())
                .SelectedId(catId)
                .OnSelect(o => setCat(o?.Id))
                .OnClose(onClose)
                .AllowClear(true)
                .ClearLabel("All Categories"),
            "supplier" => new SearchablePickerModal()
                .Title("Filter Supplier")
                .StaticItems(sups.Select(x => new PickerOption(x.Id, x.Name)).ToArray())
                .SelectedId(supId)
                .OnSelect(o => setSup(o?.Id))
                .OnClose(onClose)
                .AllowClear(true)
                .ClearLabel("All Suppliers"),
            "stockproduct" => new SearchablePickerModal()
                .Title("Select Stock Item")
                .StaticItems(stockProducts.Select(x => new PickerOption(x.Id, x.Name)).ToArray())
                .SelectedId(stockProdId)
                .OnSelect(o => setStockProd(o?.Id))
                .OnClose(onClose),
            "sort" => new SearchablePickerModal()
                .Title("Sort Report")
                .StaticItems([
                    new PickerOption(1, "Newest First", "Date descending"),
                    new PickerOption(2, "Oldest First", "Date ascending"),
                    new PickerOption(3, "Highest Amount", "Value descending"),
                    new PickerOption(4, "Lowest Amount", "Value ascending")
                ])
                .SelectedId(sortBy switch { "date_asc" => 2, "total_desc" => 3, "total_asc" => 4, _ => 1 })
                .OnSelect(o => setSort(o?.Id switch { 2 => "date_asc", 3 => "total_desc", 4 => "total_asc", _ => "date_desc" }))
                .OnClose(onClose),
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
        PosApiClient api, string report, string period, DateOnly? customStart, DateOnly? customEnd,
        int? locationId, int? categoryId, int? supplierId, string search, string sortBy, int page,
        string custSegment, int velDays, bool outSuppliers, bool outCredits, int? stmtProductId,
        Action<ReportPage?> setSales, Action<ProfitReport?> setProfit, Action<ProductSalesReport?> setProducts,
        Action<ReceivingActivityReport?> setReceiving, Action<ExpenseReportDto?> setExpenses,
        Action<StockLossReportPage?> setLoss, Action<BalanceStatement?> setStatement,
        Action<CategoryPerformanceReportData?> setCat, Action<SupplierSalesPerformanceReportData?> setSup,
        Action<InventoryVelocityReportData?> setVel, Action<CustomerAnalyticsReport?> setCust,
        Action<MarginMatrixReportData?> setMatrix, Action<StockIntelligenceReportData?> setIntel,
        Action<SalesTimingReport?> setTiming, Action<ServicingReportData?> setServicing,
        Action<InventoryValueReport?> setValuation, Action<StockStatement?> setStockStmt,
        Action<OutstandingAccountsReport?> setOutstanding, Action<FinancialMonthRange?> setMonthRange,
        Action<DeliveryMarginReportDto?> setDeliveryMargin,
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
            switch (report)
            {
                case "custanalytics":
                    setCust(await api.GetCustomerAnalyticsAsync(apiPeriod is "30d" or "90d" or "year" ? apiPeriod : "all", customStart, customEnd, custSegment, search, "spend", ct).ConfigureAwait(false));
                    break;
                case "categories":
                    setCat(await api.GetCategoryAnalyticsAsync(customStart, customEnd, locationId, supplierId, search, ct).ConfigureAwait(false));
                    break;
                case "suppliers":
                    setSup(await api.GetSupplierAnalyticsAsync(customStart, customEnd, locationId, categoryId, search, ct).ConfigureAwait(false));
                    break;
                case "marginmatrix":
                    setMatrix(await api.GetMarginMatrixAsync(customStart, customEnd, locationId, categoryId, supplierId, search, "ai", ct).ConfigureAwait(false));
                    break;
                case "intelligence":
                    setIntel(await api.GetStockIntelligenceAsync(locationId, false, ct).ConfigureAwait(false));
                    break;
                case "velocity":
                    setVel(await api.GetVelocityAnalyticsAsync(velDays, locationId, categoryId, supplierId, search, ct).ConfigureAwait(false));
                    break;
                case "salestiming":
                    setTiming(await api.GetSalesTimingAsync(customStart, customEnd, locationId, ct).ConfigureAwait(false));
                    break;
                case "products":
                    setProducts(await api.GetProductSalesReportAsync(apiPeriod, customStart, customEnd, locationId, supplierId, categoryId, search, sortBy, page, 30, ct).ConfigureAwait(false));
                    break;
                case "receiving":
                    setReceiving(await api.GetReceivingReportAsync(apiPeriod, customStart, customEnd, locationId, supplierId, categoryId, search, sortBy, page, 30, ct).ConfigureAwait(false));
                    break;
                case "servicing":
                    setServicing(await api.GetServicingReportAsync(customStart, customEnd, locationId, null, search, ct).ConfigureAwait(false));
                    break;
                case "valuation":
                    setValuation(await api.GetInventoryValuationAsync(locationId, supplierId, categoryId, search, page, 30, ct).ConfigureAwait(false));
                    break;
                case "loss":
                    setLoss(await api.GetStockLossReportAsync(apiPeriod, customStart, customEnd, locationId, supplierId, categoryId, search, page, 30, ct).ConfigureAwait(false));
                    break;
                case "stockstmt":
                    setStockStmt(await api.GetStockStatementAsync(stmtProductId, locationId, apiPeriod, customStart, customEnd, page, ct).ConfigureAwait(false));
                    break;
                case "profit":
                    setProfit(await api.GetProfitReportAsync(apiPeriod, customStart, customEnd, null, ct).ConfigureAwait(false));
                    break;
                case "yearprofit":
                    setProfit(await api.GetProfitReportAsync("year", null, null, null, ct).ConfigureAwait(false));
                    break;
                case "expenses":
                    setExpenses(await api.GetExpenseReportAsync(apiPeriod, customStart, customEnd, locationId, categoryId, search, ct).ConfigureAwait(false));
                    break;
                case "cashstmt":
                    setStatement(await api.GetStatementAsync("cash", apiPeriod, customStart, customEnd, locationId, page, 30, ct).ConfigureAwait(false));
                    break;
                case "bankstmt":
                    setStatement(await api.GetStatementAsync("bank", apiPeriod, customStart, customEnd, null, page, 30, ct).ConfigureAwait(false));
                    break;
                case "outstanding":
                    setOutstanding(await api.GetOutstandingAccountsAsync(outSuppliers, outCredits, search, page, ct).ConfigureAwait(false));
                    break;
                case "monthrange":
                    setMonthRange(await api.GetMonthRangeAsync(null, null, locationId, ct).ConfigureAwait(false));
                    break;
                case "deliverymargin":
                    setDeliveryMargin(await api.GetDeliveryMarginReportAsync(customStart, customEnd, locationId, ct).ConfigureAwait(false));
                    break;
                default:
                    setSales(await api.GetSalesReportAsync(apiPeriod, customStart, customEnd, search, page, 30, locationId, categoryId, supplierId, sortBy, ct).ConfigureAwait(false));
                    break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task ExportCsvAsync(
        PosApiClient api, ReceiptPrintService ps, string report, string period, DateOnly? start, DateOnly? end,
        int? locId, string search, string sort, Action<string?> setError, Action<string?> setNotice)
    {
        var kind = report switch
        {
            "products" or "valuation" or "stockstmt" => "products",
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

    private static async Task ExportMonthExcelAsync(
        PosApiClient api, ReceiptPrintService ps, FinancialMonthRange? range, int? locId,
        Action<string?> setError, Action<string?> setNotice)
    {
        if (range is null) return;
        try
        {
            var from = range.First.ToString("yyyy-MM");
            var to = range.Last.ToString("yyyy-MM");
            var bytes = await api.DownloadMonthRangeExcelAsync(from, to, locId);
            await ps.ShareBinaryFileAsync($"JAS_Finance_{from}_to_{to}.xlsx", bytes, "Monthly Finance Report");
            setNotice($"Exported JAS_Finance_{from}_to_{to}.xlsx.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }
}
