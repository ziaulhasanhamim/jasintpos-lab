using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;

namespace JASIntStoreManagement.Maui.Pages;

public sealed record ReceivingCartLine(ItemRow Product, decimal Quantity, decimal UnitCost, string UnitCostText)
{
    public decimal LineTotal => decimal.Round(Quantity * UnitCost, 2, MidpointRounding.AwayFromZero);
}

public sealed partial class ReceivingPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Param] private readonly IParameter<PosAppSession> _session;

    [Prop] private AuthUserResponse? _user;
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading receiving…"), "Receiving", _isCompact);
        }

        var api = _api;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;

        var (options, setOptions) = UseState<ReceivingOptions?>(null);
        var (categories, setCategories) = UseState<IReadOnlyList<Lookup>>([]);
        var (drawers, setDrawers) = UseState<IReadOnlyList<CashLocationRow>>([]);
        var (supplierId, setSupplierId) = UseState(0);
        var (supplierLabel, setSupplierLabel) = UseState<string?>(null);
        var (supplierBalance, setSupplierBalance) = UseState(0m);
        var (locationId, setLocationId) = UseState(0);
        var (cashLocationId, setCashLocationId) = UseState(0);

        var (search, setSearch) = UseState("");
        var (categoryId, setCategoryId) = UseState<int?>(null);
        var (onlySupplierItems, setOnlySupplierItems) = UseState(false);
        var (sortBy, setSortBy) = UseState("name");
        var (page, setPage) = UseState(1);
        var (pageSize, setPageSize) = UseState(15);
        var (totalCount, setTotalCount) = UseState(0);
        var (items, setItems) = UseState<IReadOnlyList<ItemRow>>([]);

        var (lines, updateLines) = UseReducer<IReadOnlyList<ReceivingCartLine>>([]);
        var (requestId, setRequestId) = UseState(Guid.NewGuid());
        var (paymentMethod, setPaymentMethod) = UseState(PaymentMethod.Cash);
        var (paymentText, setPaymentText) = UseState("");
        var (invoice, setInvoice) = UseState("");
        var (notes, setNotes) = UseState("");
        var (returnMode, setReturnMode) = UseState(false);

        var (loading, setLoading) = UseState(true);
        var (searching, setSearching) = UseState(false);
        var (submitting, setSubmitting) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (completed, setCompleted) = UseState<ReceiveResult?>(null);
        var (reloadTick, setReloadTick) = UseState(0);
        var (compactPane, setCompactPane) = UseState("catalog");
        var (recTab, setRecTab) = UseState("entry");
        var (histPeriod, setHistPeriod) = UseState("month");
        var (histStart, setHistStart) = UseState<DateOnly?>(null);
        var (histEnd, setHistEnd) = UseState<DateOnly?>(null);
        var (histPage, setHistPage) = UseState(1);
        var (histSearch, setHistSearch) = UseState("");
        var (histReport, setHistReport) = UseState<ReceivingActivityReport?>(null);
        var (histLoading, setHistLoading) = UseState(false);

        var (pickerMode, setPickerMode) = UseState<string?>(null);
        var (showCreateSupplier, setShowCreateSupplier) = UseState(false);
        var (newSupName, setNewSupName) = UseState("");
        var (newSupPhone, setNewSupPhone) = UseState("");
        var (newSupOpeningDue, setNewSupOpeningDue) = UseState("");
        var (savingSupplier, setSavingSupplier) = UseState(false);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadOptionsAsync(
                api, supplierId, locationId, cashLocationId,
                setOptions, setCategories, setDrawers,
                setSupplierId, setSupplierLabel, setSupplierBalance,
                setLocationId, setCashLocationId, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, reloadTick);

        UseEffect(() =>
        {
            if (locationId <= 0) return () => { };
            var cts = new CancellationTokenSource();
            _ = LoadItemsAsync(
                api, locationId, search, categoryId, onlySupplierItems, supplierId, sortBy, page, pageSize,
                setItems, setTotalCount, setSearching, setError, cts.Token);
            return () => cts.Cancel();
        }, locationId, search, categoryId, onlySupplierItems, supplierId, sortBy, page, pageSize, reloadTick);

        UseEffect(() =>
        {
            if (recTab != "history") return () => { };
            var cts = new CancellationTokenSource();
            _ = LoadHistoryAsync(api, histPeriod, histStart, histEnd, locationId > 0 ? locationId : null, supplierId > 0 ? supplierId : null, histSearch, histPage, setHistReport, setHistLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, recTab, histPeriod, histStart, histEnd, locationId, supplierId, histSearch, histPage, reloadTick);

        var total = UseMemo(() => lines.Sum(l => l.LineTotal), lines);
        var paidAmount = UseMemo(() =>
            string.IsNullOrWhiteSpace(paymentText)
                ? Math.Max(0m, total)
                : (decimal.TryParse(paymentText, NumberStyles.Number, CultureInfo.InvariantCulture, out var p) && p >= 0 ? p : 0m),
            paymentText, total);

        var selectedSupplierOpt = options?.Suppliers.FirstOrDefault(s => s.Id == supplierId);
        var effectiveSupplierName = supplierLabel ?? selectedSupplierOpt?.Name ?? "Choose Supplier…";
        var effectiveSupplierBal = selectedSupplierOpt?.Balance ?? supplierBalance;
        var selectedLocationName = options?.Locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "Choose Location…";
        var selectedDrawer = drawers.FirstOrDefault(d => d.Id == cashLocationId);
        var selectedCategoryName = categoryId is null
            ? "All Categories"
            : categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "Category";
        var qtyByProduct = lines.GroupBy(l => l.Product.Id).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

        var headerActions = HStack(
            PosUi.ChipButton(recTab == "history" ? "← Back to Receiving" : "Receipt History", recTab == "history", () => setRecTab(recTab == "history" ? "entry" : "history")),
            PosUi.ChipButton(returnMode ? "Mode: Return" : "Mode: Receive", returnMode, () => setReturnMode(!returnMode), PosColors.Warning),
            PosUi.SecondaryButton("+ New Supplier", () => setShowCreateSupplier(true)),
            PosUi.SecondaryButton("Clear", () => ResetReceipt(
                updateLines, setRequestId, setPaymentText, setInvoice, setNotes, setReturnMode, setError), lines.Count > 0)
        ).Spacing(6);

        var locationSelector = PosUi.SelectorField(
            "Destination Stock Location",
            selectedLocationName,
            "Where received stock is added",
            () => setPickerMode("location"));

        var supplierSelector = PosUi.SelectorField(
            "Supplier",
            effectiveSupplierName,
            supplierId > 0 ? $"Current Balance: {PosFormat.Money(effectiveSupplierBal, currency)}" : "Tap to search & choose supplier",
            () => setPickerMode("supplier"));

        var headerCard = PosUi.Card(
            VStack(
                isCompact
                    ? (VisualNode)VStack(
                        VStack(
                            Label("Stock Receiving")
                                .FontSize(18)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary),
                            Label("Receive supplier stock into any location and pay from cash drawer or bank.")
                                .FontSize(12)
                                .TextColor(PosColors.TextSecondary)
                        ),
                        ScrollView(headerActions).Orientation(ScrollOrientation.Horizontal)
                      ).Spacing(8)
                    : Grid("Auto", "*,Auto",
                        VStack(
                            Label("Stock Receiving")
                                .FontSize(18)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary),
                            Label("Receive supplier stock into any location and pay from a selected cash drawer or bank.")
                                .FontSize(12)
                                .TextColor(PosColors.TextSecondary)
                        ).GridColumn(0),
                        headerActions.GridColumn(1)
                      ),

                isCompact
                    ? (VisualNode)VStack(locationSelector, supplierSelector).Spacing(8)
                    : Grid("Auto", "*,*",
                        locationSelector.GridColumn(0).Margin(0, 0, 6, 0),
                        supplierSelector.GridColumn(1).Margin(6, 0, 0, 0)
                      )
            ).Spacing(10),
            padding: new Thickness(isCompact ? 12 : 14, isCompact ? 10 : 12)
        );

        var alerts = (error is not null || notice is not null)
            ? VStack(
                error is not null ? PosUi.Banner(error, isError: true, () => setError(null)) : BoxView().HeightRequest(0),
                notice is not null ? PosUi.Banner(notice, isError: false, () => setNotice(null)) : BoxView().HeightRequest(0)
              ).Spacing(6)
            : VStack();

        var catalogSearchRow = Grid("Auto", "*,Auto",
            PosUi.SearchInput(search, v => { setSearch(v); setPage(1); }, "Search item name, barcode, or ID to receive…").GridColumn(0),
            searching
                ? ActivityIndicator().IsRunning(true).HeightRequest(20).WidthRequest(20).VCenter().GridColumn(1).Margin(8, 0, 0, 0)
                : BoxView().WidthRequest(0).GridColumn(1)
        );
        var catalogCatField = PosUi.SelectorField(
            "Category",
            selectedCategoryName,
            null,
            () => setPickerMode("category"),
            categoryId is not null ? () => { setCategoryId(null); setPage(1); } : null,
            categoryId is not null);

        var catalogPane = Grid("Auto,Auto,*,Auto", "*",
            isCompact
                ? (VisualNode)VStack(catalogSearchRow, catalogCatField).Spacing(6).GridRow(0).Margin(0, 0, 0, 8)
                : Grid("Auto", "*,200",
                    catalogSearchRow.GridColumn(0).Margin(0, 0, 8, 0),
                    catalogCatField.GridColumn(1)
                  ).GridRow(0).Margin(0, 0, 0, 8),

            ScrollView(
                HStack(
                    PosUi.ChipButton("From Selected Supplier Only", onlySupplierItems, () => { setOnlySupplierItems(!onlySupplierItems); setPage(1); }, PosColors.Info),
                    BoxView().WidthRequest(1).HeightRequest(20).Color(PosColors.BorderStrong).Margin(2, 0),
                    PosUi.ChipButton("Name A–Z", sortBy == "name", () => { setSortBy("name"); setPage(1); }),
                    PosUi.ChipButton("Stock ↑", sortBy == "quantity", () => { setSortBy("quantity"); setPage(1); }),
                    PosUi.ChipButton("Stock ↓", sortBy == "quantity-desc", () => { setSortBy("quantity-desc"); setPage(1); }),
                    PosUi.ChipButton("Cost ↓", sortBy == "cost-desc", () => { setSortBy("cost-desc"); setPage(1); }),
                    PosUi.ChipButton("Newest", sortBy == "id-desc", () => { setSortBy("id-desc"); setPage(1); })
                ).Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal).GridRow(1).Margin(0, 0, 0, 8),

            (loading && options is null
                ? PosUi.LoadingBox("Loading receiving catalog…")
                : ScrollView(
                    items.Count == 0
                        ? PosUi.EmptyCard("No matching items", "Try clearing filters or search keywords.")
                        : VStack(
                            items.Select(item =>
                            {
                                qtyByProduct.TryGetValue(item.Id, out var inReceiptQty);
                                return RenderCatalogRow(item, inReceiptQty, returnMode, currency, () =>
                                    AddItem(item, returnMode, updateLines, setError));
                            }).ToArray()
                          ).Spacing(8).Padding(0, 0, 0, 12)
                  )).GridRow(2),

            PosUi.PaginationBar(
                page, pageSize, totalCount, setPage,
                newSize => { setPageSize(newSize); setPage(1); },
                [15, 30, 50],
                isCompact)
                .GridRow(3).Margin(0, 8, 0, 0)
        );

        var receiptHeader = VStack(
            Label($"RECEIPT SUMMARY · {effectiveSupplierName.ToUpperInvariant()}")
                .FontSize(11).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextMuted),
            BoxView().HeightRequest(1).Color(PosColors.Border)
        ).Spacing(8);

        var receiptLinesList = lines.Count == 0
            ? VStack(
                Label("No items in receipt")
                    .FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary).HCenter(),
                Label("Tap items on the left to add them to this receiving.")
                    .FontSize(12).TextColor(PosColors.TextMuted).HCenter()
              ).Spacing(4).VCenter().Padding(16, isCompact ? 20 : 42)
            : VStack(
                lines.Select(line => RenderReceiptLine(
                    line, currency,
                    delta => AdjustQty(line.Product.Id, line.Quantity < 0, delta, updateLines),
                    v => UpdateCost(line.Product.Id, line.Quantity < 0, v, updateLines),
                    () => RemoveLine(line.Product.Id, line.Quantity < 0, updateLines))).ToArray()
              ).Spacing(8).Padding(0, 4);

        var receiptInputs = VStack(
            BoxView().HeightRequest(1).Color(PosColors.Border),

            ScrollView(
                HStack(
                    new[]
                    {
                        PaymentMethod.Cash,
                        PaymentMethod.BankTransfer,
                        PaymentMethod.Card,
                        PaymentMethod.MobileWallet
                    }.Select(m => PosUi.ChipButton(PosFormat.PaymentMethodLabel(m), paymentMethod == m, () => setPaymentMethod(m))).ToArray()
                ).Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal),

            paymentMethod == PaymentMethod.Cash && drawers.Count > 0
                ? PosUi.SelectorField(
                    "Paying Cash Drawer",
                    selectedDrawer?.Name ?? "Choose paying drawer…",
                    selectedDrawer is not null ? $"Held: {PosFormat.Money(selectedDrawer.Balance, currency)}" : null,
                    () => setPickerMode("drawer"))
                : BoxView().HeightRequest(0),

            Grid("Auto", "*,*",
                PosUi.InputField("Payment Amount", paymentText, setPaymentText, $"{Math.Max(0m, total):0.##}", keyboard: Keyboard.Numeric)
                    .GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.InputField("Supplier Invoice #", invoice, setInvoice, "Optional")
                    .GridColumn(1).Margin(6, 0, 0, 0)
            ),

            total > 0
                ? HStack(
                    PosUi.ChipButton("Full", string.IsNullOrWhiteSpace(paymentText) || paidAmount == total, () => setPaymentText("")),
                    PosUi.ChipButton("50%", false, () => setPaymentText((decimal.Round(total * 0.5m, 2)).ToString("0.##", CultureInfo.InvariantCulture))),
                    PosUi.ChipButton("Credit (0 Paid)", paidAmount == 0 && !string.IsNullOrWhiteSpace(paymentText), () => setPaymentText("0"))
                  ).Spacing(6)
                : BoxView().HeightRequest(0),

            PosUi.InputField("Notes", notes, setNotes, "Delivery or payment notes (optional)")
        ).Spacing(8);

        var receiptFooterCta = VStack(
            Grid("Auto", "*,Auto",
                Label("Receipt Total").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                Label(PosFormat.Money(total, currency)).FontSize(16).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).GridColumn(1)
            ),

            PosUi.PrimaryButton(
                submitting ? "Recording…" : $"Record Receiving · {PosFormat.Money(total, currency)}",
                () => _ = SubmitReceiveAsync(
                    api, options, supplierId, locationId, cashLocationId, lines,
                    requestId, paymentMethod, paidAmount, invoice, notes,
                    submitting, reloadTick,
                    setSubmitting, setError, setNotice, setCompleted, setReloadTick,
                    () => ResetReceipt(updateLines, setRequestId, setPaymentText, setInvoice, setNotes, setReturnMode, setError)),
                !submitting && lines.Count > 0,
                PosColors.Success)
        ).Spacing(8);

        var receiptPane = PosUi.Card(
            isCompact
                ? Grid("*,Auto", "*",
                    ScrollView(
                        VStack(
                            receiptHeader,
                            receiptLinesList,
                            receiptInputs
                        ).Spacing(10).Padding(0, 0, 0, 8)
                    ).GridRow(0),
                    VStack(
                        BoxView().HeightRequest(1).Color(PosColors.Border),
                        receiptFooterCta
                    ).Spacing(8).GridRow(1)
                  )
                : Grid("Auto,*,Auto", "*",
                    receiptHeader.GridRow(0),
                    ScrollView(receiptLinesList).GridRow(1),
                    VStack(receiptInputs, receiptFooterCta).Spacing(8).GridRow(2)
                  ),
            padding: new Thickness(isCompact ? 12 : 16)
        );

        VisualNode workspace = recTab == "history"
            ? Grid("Auto,Auto,*", "*",
                headerCard.GridRow(0).Margin(isCompact ? 14 : 16, 12, isCompact ? 14 : 16, 8),
                alerts.GridRow(1).Margin(isCompact ? 14 : 16, 0, isCompact ? 14 : 16, 6),
                ScrollView(
                    RenderHistoryView(
                        histReport, histLoading, histPeriod, histStart, histEnd, histSearch, histPage, currency, isCompact,
                        (p, s, e) => { setHistPeriod(p); setHistStart(s); setHistEnd(e); setHistPage(1); },
                        v => { setHistSearch(v); setHistPage(1); },
                        setHistPage)
                ).GridRow(2).Margin(isCompact ? 14 : 16, 0, isCompact ? 14 : 16, 14)
              )
            : isCompact
            ? Grid("Auto,Auto,Auto,*", "*",
                headerCard.GridRow(0).Margin(14, 12, 14, 8),
                alerts.GridRow(1).Margin(14, 0, 14, 6),
                HStack(
                    PosUi.ChipButton("Items", compactPane == "catalog", () => setCompactPane("catalog")),
                    PosUi.ChipButton($"Receipt ({lines.Count}) · {PosFormat.Money(total, currency)}", compactPane == "receipt", () => setCompactPane("receipt"), PosColors.Success)
                ).Spacing(8).GridRow(2).Margin(14, 0, 14, 8),
                compactPane == "receipt"
                    ? (VisualNode)receiptPane.GridRow(3).Margin(14, 0, 14, 14)
                    : catalogPane.GridRow(3).Margin(14, 0, 14, 14)
              )
            : Grid("Auto,Auto,*", "*,405",
                headerCard.GridRow(0).GridColumnSpan(2).Margin(16, 14, 16, 8),
                alerts.GridRow(1).GridColumnSpan(2).Margin(16, 0, 16, 8),
                catalogPane.GridRow(2).GridColumn(0).Margin(16, 0, 8, 16),
                receiptPane.GridRow(2).GridColumn(1).Margin(8, 0, 16, 16)
              );

        return PosUi.HostPage(Grid("*", "*",
            workspace,

            completed is not null
                ? RenderCompletedModal(completed, currency, () => setCompleted(null), isCompact)
                : BoxView().WidthRequest(0),

            showCreateSupplier
                ? RenderCreateSupplierModal(
                    newSupName, setNewSupName, newSupPhone, setNewSupPhone,
                    newSupOpeningDue, setNewSupOpeningDue, savingSupplier,
                    () => _ = CreateSupplierAsync(
                        api, reloadTick, savingSupplier, newSupName, newSupPhone, newSupOpeningDue,
                        setSavingSupplier, setError, setShowCreateSupplier,
                        setNewSupName, setNewSupPhone, setNewSupOpeningDue,
                        setSupplierId, setSupplierLabel, setSupplierBalance, setNotice, setReloadTick),
                    () => setShowCreateSupplier(false),
                    isCompact)
                : BoxView().WidthRequest(0),

            RenderPickerOverlay(
                api, currency, pickerMode, options, categories, drawers,
                locationId, supplierId, cashLocationId, categoryId,
                setLocationId, setSupplierId, setSupplierLabel, setSupplierBalance,
                setCashLocationId, setCategoryId, setPage, setPickerMode, setShowCreateSupplier)
        ), "Receiving", isCompact);
    }

    private static async Task LoadOptionsAsync(
        PosApiClient api,
        int supplierId,
        int locationId,
        int cashLocationId,
        Action<ReceivingOptions?> setOptions,
        Action<IReadOnlyList<Lookup>> setCategories,
        Action<IReadOnlyList<CashLocationRow>> setDrawers,
        Action<int> setSupplierId,
        Action<string?> setSupplierLabel,
        Action<decimal> setSupplierBalance,
        Action<int> setLocationId,
        Action<int> setCashLocationId,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            var opt = await api.GetReceivingOptionsAsync(ct);
            var cats = await api.GetCategoriesAsync(ct);
            var drawerPage = await api.GetCashDrawerAsync(ct: ct);
            if (ct.IsCancellationRequested) return;
            setOptions(opt);
            setCategories(cats);
            setDrawers(drawerPage.Locations);

            if (supplierId == 0 && opt.Suppliers.Count > 0)
            {
                var preferred = opt.Suppliers.FirstOrDefault(s => s.Name.Contains("Demo", StringComparison.OrdinalIgnoreCase)) ?? opt.Suppliers[0];
                setSupplierId(preferred.Id);
                setSupplierLabel(preferred.Name);
                setSupplierBalance(preferred.Balance);
            }
            else if (supplierId > 0)
            {
                var match = opt.Suppliers.FirstOrDefault(s => s.Id == supplierId);
                if (match is not null)
                {
                    setSupplierLabel(match.Name);
                    setSupplierBalance(match.Balance);
                }
            }

            if (locationId == 0 && opt.Locations.Count > 0)
            {
                var openDrawerLocId = drawerPage.Locations.FirstOrDefault(d => d.SessionId is not null)?.Id;
                var defaultLoc = opt.Locations.FirstOrDefault(l => l.Id == drawerPage.SelectedLocationId)?.Id
                    ?? opt.Locations.FirstOrDefault(l => l.Id == openDrawerLocId)?.Id
                    ?? opt.Locations[0].Id;
                setLocationId(defaultLoc);
            }
            if (cashLocationId == 0 && drawerPage.Locations.Count > 0)
            {
                var openDrawerId = drawerPage.Locations.FirstOrDefault(d => d.SessionId is not null)?.Id;
                setCashLocationId(drawerPage.SelectedLocationId ?? openDrawerId ?? drawerPage.Locations[0].Id);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) setError(ex.Message);
        }
        finally
        {
            if (!ct.IsCancellationRequested) setLoading(false);
        }
    }

    private static async Task LoadItemsAsync(
        PosApiClient api,
        int locationId,
        string search,
        int? categoryId,
        bool onlySupplierItems,
        int supplierId,
        string sortBy,
        int page,
        int pageSize,
        Action<IReadOnlyList<ItemRow>> setItems,
        Action<int> setTotalCount,
        Action<bool> setSearching,
        Action<string?> setError,
        CancellationToken ct)
    {
        setSearching(true);
        try
        {
            await Task.Delay(120, ct);
            var paged = await api.GetCatalogAsync(
                search,
                locationId,
                categoryId,
                onlySupplierItems && supplierId > 0 ? supplierId : null,
                stockedOnly: true,
                sort: sortBy,
                page: page,
                pageSize: pageSize,
                ct: ct);
            if (!ct.IsCancellationRequested)
            {
                setItems(paged.Items);
                setTotalCount(paged.Pagination.Total);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) setError(ex.Message);
        }
        finally
        {
            if (!ct.IsCancellationRequested) setSearching(false);
        }
    }

    private static VisualNode RenderHistoryView(
        ReceivingActivityReport? r, bool loading, string period, DateOnly? start, DateOnly? end, string search, int page,
        string currency, bool isCompact, Action<string, DateOnly?, DateOnly?> onRange, Action<string> onSearch, Action<int> setPage)
    {
        var stack = new MauiReactor.VStack
        {
            DateFilterBar.Render(period, start, end, onRange),
            PosUi.SearchInput(search, onSearch, "Search supplier, item, or receipt #…")
        }.Spacing(10);

        if (loading && r is null)
        {
            stack.Add(PosUi.LoadingBox("Loading receiving history…"));
            return stack;
        }
        if (r is null || r.Rows.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No receiving history", "Adjust dates, location, or supplier filters."));
            return stack;
        }

        stack.Add(PosUi.KpiCard("Receiving Total", PosFormat.Money(r.PurchaseValue, currency), $"Paid: {PosFormat.Money(r.SupplierPaid, currency)} · Unpaid: {PosFormat.Money(r.SupplierUnpaid, currency)}", $"{r.Count} lines", PosColors.Info, PosColors.InfoSoft));
        foreach (var row in r.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{row.Product} (×{row.Quantity:0.##})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{row.Source} → {row.Destination} · {row.At.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(PosFormat.Money(row.Value, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12)));
        }
        stack.Add(PosUi.PaginationBar(page, 30, r.Count, setPage, isCompact: isCompact));
        return stack;
    }

    private static async Task LoadHistoryAsync(
        PosApiClient api, string period, DateOnly? start, DateOnly? end, int? locId, int? supId, string search, int page,
        Action<ReceivingActivityReport?> setReport, Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            if (!string.IsNullOrWhiteSpace(search)) await Task.Delay(180, ct).ConfigureAwait(false);
            var apiPeriod = period == "yesterday" ? "custom" : period;
            var res = await api.GetReceivingReportAsync(apiPeriod, start, end, locId, supId, null, search, null, page, 30, ct).ConfigureAwait(false);
            if (!ct.IsCancellationRequested) setReport(res);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!ct.IsCancellationRequested) setError(ex.Message); }
        finally { if (!ct.IsCancellationRequested) setLoading(false); }
    }

    private static void AddItem(
        ItemRow item,
        bool returnMode,
        Action<Func<IReadOnlyList<ReceivingCartLine>, IReadOnlyList<ReceivingCartLine>>> updateLines,
        Action<string?> setError)
    {
        if (item.IsNonStocked)
        {
            setError($"'{item.Name}' is non-stocked and cannot be received.");
            return;
        }
        setError(null);
        var delta = returnMode ? -1m : 1m;
        var defaultCost = item.Cost ?? 0m;
        updateLines(current =>
        {
            var list = current.ToList();
            var idx = list.FindIndex(l => l.Product.Id == item.Id && (l.Quantity < 0) == returnMode);
            if (idx >= 0)
            {
                var existing = list[idx];
                list[idx] = existing with { Quantity = existing.Quantity + delta };
                return list;
            }
            return [.. list, new ReceivingCartLine(item, delta, defaultCost, defaultCost.ToString("0.##", CultureInfo.InvariantCulture))];
        });
    }

    private static void AdjustQty(
        int productId,
        bool isReturn,
        decimal delta,
        Action<Func<IReadOnlyList<ReceivingCartLine>, IReadOnlyList<ReceivingCartLine>>> updateLines)
    {
        updateLines(current =>
        {
            var list = current.ToList();
            var idx = list.FindIndex(l => l.Product.Id == productId && (l.Quantity < 0) == isReturn);
            if (idx < 0) return current;
            var nextQty = list[idx].Quantity + delta;
            if (nextQty == 0)
            {
                list.RemoveAt(idx);
                return list;
            }
            list[idx] = list[idx] with { Quantity = nextQty };
            return list;
        });
    }

    private static void RemoveLine(
        int productId,
        bool isReturn,
        Action<Func<IReadOnlyList<ReceivingCartLine>, IReadOnlyList<ReceivingCartLine>>> updateLines) =>
        updateLines(current => current.Where(l => !(l.Product.Id == productId && (l.Quantity < 0) == isReturn)).ToList());

    private static void UpdateCost(
        int productId,
        bool isReturn,
        string rawCost,
        Action<Func<IReadOnlyList<ReceivingCartLine>, IReadOnlyList<ReceivingCartLine>>> updateLines)
    {
        var parsed = decimal.TryParse(rawCost, NumberStyles.Number, CultureInfo.InvariantCulture, out var cost) && cost >= 0
            ? cost
            : 0m;
        updateLines(current =>
        {
            var list = current.ToList();
            var idx = list.FindIndex(l => l.Product.Id == productId && (l.Quantity < 0) == isReturn);
            if (idx < 0) return current;
            list[idx] = list[idx] with { UnitCostText = rawCost, UnitCost = parsed };
            return list;
        });
    }

    private static void ResetReceipt(
        Action<Func<IReadOnlyList<ReceivingCartLine>, IReadOnlyList<ReceivingCartLine>>> updateLines,
        Action<Guid> setRequestId,
        Action<string> setPaymentText,
        Action<string> setInvoice,
        Action<string> setNotes,
        Action<bool> setReturnMode,
        Action<string?> setError)
    {
        updateLines(_ => []);
        setRequestId(Guid.NewGuid());
        setPaymentText("");
        setInvoice("");
        setNotes("");
        setReturnMode(false);
        setError(null);
    }

    private static async Task CreateSupplierAsync(
        PosApiClient api,
        int reloadTick,
        bool savingSupplier,
        string newSupName,
        string newSupPhone,
        string newSupOpeningDue,
        Action<bool> setSavingSupplier,
        Action<string?> setError,
        Action<bool> setShowCreateSupplier,
        Action<string> setNewSupName,
        Action<string> setNewSupPhone,
        Action<string> setNewSupOpeningDue,
        Action<int> setSupplierId,
        Action<string?> setSupplierLabel,
        Action<decimal> setSupplierBalance,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (savingSupplier) return;
        if (string.IsNullOrWhiteSpace(newSupName))
        {
            setError("Supplier name is required.");
            return;
        }
        decimal.TryParse(newSupOpeningDue, NumberStyles.Number, CultureInfo.InvariantCulture, out var openingDue);
        setSavingSupplier(true);
        setError(null);
        try
        {
            var cleanName = newSupName.Trim();
            var newId = await api.CreateSupplierAsync(new SupplierInput(
                cleanName,
                string.IsNullOrWhiteSpace(newSupPhone) ? null : newSupPhone.Trim(),
                openingDue));
            setShowCreateSupplier(false);
            setNewSupName("");
            setNewSupPhone("");
            setNewSupOpeningDue("");
            setSupplierId(newId);
            setSupplierLabel(cleanName);
            setSupplierBalance(openingDue);
            setNotice($"Supplier '{cleanName}' created and selected.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setSavingSupplier(false);
        }
    }

    private static async Task SubmitReceiveAsync(
        PosApiClient api,
        ReceivingOptions? options,
        int supplierId,
        int locationId,
        int cashLocationId,
        IReadOnlyList<ReceivingCartLine> lines,
        Guid requestId,
        PaymentMethod paymentMethod,
        decimal paidAmount,
        string invoice,
        string notes,
        bool submitting,
        int reloadTick,
        Action<bool> setSubmitting,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<ReceiveResult?> setCompleted,
        Action<int> setReloadTick,
        Action resetReceipt)
    {
        if (submitting) return;
        if (supplierId <= 0)
        {
            setError("Choose a supplier.");
            return;
        }
        if (locationId <= 0)
        {
            setError("Choose a destination stock location.");
            return;
        }
        if (lines.Count == 0)
        {
            setError("Add at least one item to receive.");
            return;
        }
        if (paymentMethod == PaymentMethod.Cash && paidAmount > 0 && cashLocationId <= 0)
        {
            setError("Choose a paying cash drawer for the cash payment.");
            return;
        }

        setSubmitting(true);
        setError(null);
        setNotice(null);
        try
        {
            var cmd = new ReceiveCommand(
                requestId,
                supplierId,
                locationId,
                lines.Select(l => new ReceiveLine(l.Product.Id, l.Quantity, l.UnitCost)).ToArray(),
                paidAmount,
                paymentMethod,
                string.IsNullOrWhiteSpace(invoice) ? null : invoice.Trim(),
                string.IsNullOrWhiteSpace(notes) ? null : notes.Trim())
            {
                WorkingDate = options?.WorkingDate,
                Payments = paidAmount > 0 ? [new PaymentInput(paymentMethod, paidAmount)] : [],
                CashLocationId = paymentMethod == PaymentMethod.Cash && cashLocationId > 0 ? cashLocationId : null
            };

            var result = await api.ReceiveStockAsync(cmd);
            resetReceipt();
            setCompleted(result);
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setSubmitting(false);
        }
    }

    private static async Task<PagedResult<PickerOption>> LoadSuppliersPickerPageAsync(
        PosApiClient api,
        string currency,
        string q,
        int p,
        int size,
        CancellationToken ct)
    {
        var res = await api.GetSuppliersPagedAsync(q, null, "name", p, size, ct);
        var mapped = res.Items.Select(s => new PickerOption(
            s.Id,
            s.Name,
            string.IsNullOrWhiteSpace(s.Phone) ? $"Stock val: {PosFormat.Money(s.StockValue, currency)}" : s.Phone,
            s.Balance == 0 ? "Settled" : (s.Balance > 0 ? $"Payable {PosFormat.Money(s.Balance, currency)}" : $"Advance {PosFormat.Money(-s.Balance, currency)}"),
            s.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
            s.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText)).ToArray();
        return new PagedResult<PickerOption>(mapped, res.Pagination);
    }

    private static MauiReactor.Border RenderCatalogRow(
        ItemRow item,
        decimal inReceiptQty,
        bool returnMode,
        string currency,
        Action onTap) =>
        PosUi.ClickableCard(
            new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.HStack
                    {
                        new MauiReactor.Label(item.Name).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        inReceiptQty != 0
                            ? PosUi.Pill($"{inReceiptQty:0.##} added", PosColors.Primary, Colors.White, fontSize: 10)
                            : new MauiReactor.BoxView().WidthRequest(0)
                    }.Spacing(8),
                    new MauiReactor.Label($"{item.Supplier}{(string.IsNullOrWhiteSpace(item.Barcode) ? "" : $" · {item.Barcode}")} · Stock: {item.Stock:0.##} {item.Unit}")
                        .FontSize(12).TextColor(PosColors.TextSecondary)
                }.Spacing(2).GridColumn(0),
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(item.Cost is not null ? $"Cost {PosFormat.Money(item.Cost.Value, currency)}" : "No cost")
                        .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).HEnd(),
                    new MauiReactor.Label(returnMode ? "Tap to return" : "Tap to add")
                        .FontSize(11).TextColor(PosColors.TextMuted).HEnd()
                }.VCenter().GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"),
            onTap,
            padding: new Thickness(12, 10),
            background: inReceiptQty != 0 ? PosColors.PrimarySoft : PosColors.Surface,
            stroke: inReceiptQty != 0 ? PosColors.PrimaryBorder : PosColors.Border
        );

    private static MauiReactor.Border RenderReceiptLine(
        ReceivingCartLine line,
        string currency,
        Action<decimal> onAdjustQty,
        Action<string> onUpdateCost,
        Action onRemove)
    {
        var isRet = line.Quantity < 0;
        return new MauiReactor.Border(
            new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label($"{line.Product.Name}{(isRet ? " (RETURN)" : "")}")
                        .FontSize(13).FontAttributes(FontAttributes.Bold)
                        .TextColor(isRet ? PosColors.DangerText : PosColors.TextPrimary).GridColumn(0),
                    new MauiReactor.Label(PosFormat.Money(line.LineTotal, currency))
                        .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter().GridColumn(1).Margin(6, 0),
                    new MauiReactor.Label("✕")
                        .FontSize(13).TextColor(PosColors.Danger).Padding(6, 2)
                        .OnClickableTap(onRemove)
                        .GridColumn(2)
                }.Rows("Auto").Columns("*,Auto,Auto"),
                new MauiReactor.Grid
                {
                    new MauiReactor.HStack
                    {
                        PosUi.SecondaryButton("−", () => onAdjustQty(-1)),
                        new MauiReactor.Label($"{line.Quantity:0.##}").FontSize(13).FontAttributes(FontAttributes.Bold).VCenter().WidthRequest(32).HorizontalTextAlignment(TextAlignment.Center),
                        PosUi.SecondaryButton("+", () => onAdjustQty(1))
                    }.Spacing(4).GridColumn(0).VEnd(),

                    PosUi.InputField("Unit Cost", line.UnitCostText, onUpdateCost, "0.00", keyboard: Keyboard.Numeric)
                        .GridColumn(1).Margin(10, 0, 0, 0)
                }.Rows("Auto").Columns("Auto,*")
            }.Spacing(6)
        )
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .Stroke(PosColors.Border)
        .BackgroundColor(PosColors.Background)
        .Padding(10, 8);
    }

    private static VisualNode RenderCompletedModal(ReceiveResult completed, string currency, Action onClose, bool isCompact) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                new MauiReactor.HStack
                {
                    PosUi.Pill("RECEIVED", PosColors.SuccessSoft, PosColors.SuccessText),
                    new MauiReactor.Label(completed.Number).FontSize(17).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter()
                }.Spacing(10),
                new MauiReactor.Label($"Total: {PosFormat.Money(completed.Total, currency)} · Paid: {PosFormat.Money(completed.Paid, currency)}")
                    .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                new MauiReactor.Label($"Updated Supplier Balance: {PosFormat.Money(completed.SupplierDue, currency)}")
                    .FontSize(13).TextColor(PosColors.TextSecondary),
                PosUi.PrimaryButton("Done", onClose, bg: PosColors.Success)
            }.Spacing(12),
            onClose,
            title: "Receiving Recorded",
            isCompact: isCompact);

    private static VisualNode RenderCreateSupplierModal(
        string newSupName, Action<string> setNewSupName,
        string newSupPhone, Action<string> setNewSupPhone,
        string newSupOpeningDue, Action<string> setNewSupOpeningDue,
        bool savingSupplier,
        Action onCreate,
        Action onClose,
        bool isCompact) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Supplier Name", newSupName, setNewSupName, "Company or distributor name"),
                new MauiReactor.Grid
                {
                    PosUi.InputField("Phone (Optional)", newSupPhone, setNewSupPhone, "+880 1...", keyboard: Keyboard.Telephone)
                        .GridColumn(0).Margin(0, 0, 6, 0),
                    PosUi.InputField("Opening Payable", newSupOpeningDue, setNewSupOpeningDue, "0.00", keyboard: Keyboard.Numeric)
                        .GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*"),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onClose),
                    PosUi.PrimaryButton(savingSupplier ? "Saving…" : "Create Supplier", onCreate, !savingSupplier, PosColors.Success)
                }.Spacing(10).HEnd()
            }.Spacing(12),
            onClose,
            title: "New Supplier",
            isCompact: isCompact);

    private static VisualNode RenderPickerOverlay(
        PosApiClient api,
        string currency,
        string? pickerMode,
        ReceivingOptions? options,
        IReadOnlyList<Lookup> categories,
        IReadOnlyList<CashLocationRow> drawers,
        int locationId,
        int supplierId,
        int cashLocationId,
        int? categoryId,
        Action<int> setLocationId,
        Action<int> setSupplierId,
        Action<string?> setSupplierLabel,
        Action<decimal> setSupplierBalance,
        Action<int> setCashLocationId,
        Action<int?> setCategoryId,
        Action<int> setPage,
        Action<string?> setPickerMode,
        Action<bool> setShowCreateSupplier) =>
        pickerMode switch
        {
            "location" => new SearchablePickerModal()
                .Title("Destination Stock Location")
                .StaticItems((options?.Locations ?? []).Select(l => new PickerOption(l.Id, l.Name)).ToArray())
                .SelectedId(locationId)
                .OnSelect(opt => { if (opt is not null) { setLocationId(opt.Id); setPage(1); } })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search stock location…"),

            "supplier" => new SearchablePickerModal()
                .Title("Select Supplier")
                .SelectedId(supplierId)
                .OnSelect(opt =>
                {
                    if (opt is not null)
                    {
                        setSupplierId(opt.Id);
                        setSupplierLabel(opt.Title);
                        var found = options?.Suppliers.FirstOrDefault(s => s.Id == opt.Id);
                        setSupplierBalance(found?.Balance ?? 0m);
                        setPage(1);
                    }
                })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search supplier name or phone…")
                .LoadPageAsync((q, p, s, ct) => LoadSuppliersPickerPageAsync(api, currency, q, p, s, ct))
                .CreateButtonLabel("+ New")
                .OnCreateRequested(() => { setPickerMode(null); setShowCreateSupplier(true); }),

            "drawer" => new SearchablePickerModal()
                .Title("Paying Cash Drawer")
                .StaticItems(drawers.Select(d => new PickerOption(
                    d.Id,
                    d.Name,
                    d.LastCountedAt is not null ? $"Last count: {d.LastCountedAt.Value.LocalDateTime:dd MMM HH:mm}" : "Continuous drawer",
                    PosFormat.Money(d.Balance, currency),
                    PosColors.SuccessSoft,
                    PosColors.SuccessText)).ToArray())
                .SelectedId(cashLocationId)
                .OnSelect(opt => { if (opt is not null) setCashLocationId(opt.Id); })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search drawer location…"),

            "category" => new SearchablePickerModal()
                .Title("Filter Items by Category")
                .StaticItems(categories.Select(c => new PickerOption(c.Id, c.Name)).ToArray())
                .SelectedId(categoryId)
                .OnSelect(opt => { setCategoryId(opt?.Id); setPage(1); })
                .OnClose(() => setPickerMode(null))
                .AllowClear(true)
                .ClearLabel("All Categories")
                .SearchPlaceholder("Search category…"),

            _ => new MauiReactor.BoxView().WidthRequest(0)
        };
}
