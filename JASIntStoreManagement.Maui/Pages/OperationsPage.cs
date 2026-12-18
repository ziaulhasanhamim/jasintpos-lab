using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed class OperationsPage(AuthUserResponse user, string initialSection = "drawer", bool isCompact = false) : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var currency = user.CurrencyCode;
        var canManageInventory = user.HasPolicy(PosPolicies.ManageInventory);

        var (section, setSection) = UseState(initialSection);
        var (reloadTick, setReloadTick) = UseState(0);
        var (loading, setLoading) = UseState(true);
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (pickerMode, setPickerMode) = UseState<string?>(null);

        // Cash Drawer & Physical Count state
        var (drawer, setDrawer) = UseState<CashDrawerPage?>(null);
        var (countsPage, setCountsPage) = UseState(1);
        var (countedText, setCountedText) = UseState("");
        var (countNotes, setCountNotes) = UseState("");
        var (openDrawerCashText, setOpenDrawerCashText) = UseState("0");
        var (adjustPayout, setAdjustPayout) = UseState(false);
        var (adjustAmountText, setAdjustAmountText) = UseState("");
        var (adjustNotes, setAdjustNotes) = UseState("");
        var (transferTargetId, setTransferTargetId) = UseState(0);
        var (transferAmount, setTransferAmount) = UseState("");
        var (transferNotes, setTransferNotes) = UseState("");

        // Sales History + Filters + Pagination + Instant Bill Modal state
        var (salesPeriod, setSalesPeriod) = UseState("today");
        var (salesSearch, setSalesSearch) = UseState("");
        var (salesLocationId, setSalesLocationId) = UseState<int?>(null);
        var (salesCategoryId, setSalesCategoryId) = UseState<int?>(null);
        var (salesSort, setSalesSort) = UseState("id-desc");
        var (salesPage, setSalesPage) = UseState(1);
        var (salesPageSize, setSalesPageSize) = UseState(20);
        var (salesCategories, setSalesCategories) = UseState<IReadOnlyList<Lookup>>([]);
        var (salesReport, setSalesReport) = UseState<ReportPage?>(null);
        var (billModalOpen, setBillModalOpen) = UseState(false);
        var (billLoading, setBillLoading) = UseState(false);
        var (billPreview, setBillPreview) = UseState<ReportRow?>(null);
        var (selectedBill, setSelectedBill) = UseState<SaleBill?>(null);
        var (voidReason, setVoidReason) = UseState("");

        // Customers + Filters + Pagination + Collect Payment + Instant Modal state
        var (customerSearch, setCustomerSearch) = UseState("");
        var (customerBalanceFilter, setCustomerBalanceFilter) = UseState("all");
        var (customerSort, setCustomerSort) = UseState("name");
        var (customerPage, setCustomerPage) = UseState(1);
        var (customerPageSize, setCustomerPageSize) = UseState(20);
        var (customers, setCustomers) = UseState<CustomerDirectory?>(null);
        var (customerModalOpen, setCustomerModalOpen) = UseState(false);
        var (customerLoading, setCustomerLoading) = UseState(false);
        var (customerPreview, setCustomerPreview) = UseState<CustomerRow?>(null);
        var (selectedCustomer, setSelectedCustomer) = UseState<CustomerAccount?>(null);
        var (showNewCustomerModal, setShowNewCustomerModal) = UseState(false);
        var (newCustName, setNewCustName) = UseState("");
        var (newCustPhone, setNewCustPhone) = UseState("");
        var (custPayAmount, setCustPayAmount) = UseState("");
        var (custPayMethod, setCustPayMethod) = UseState(PaymentMethod.Cash);
        var (custPayNotes, setCustPayNotes) = UseState("");

        // Suppliers + Filters + Pagination + Pay Supplier + Instant Modal state
        var (supplierSearch, setSupplierSearch) = UseState("");
        var (supplierBalanceFilter, setSupplierBalanceFilter) = UseState("all");
        var (supplierSort, setSupplierSort) = UseState("name");
        var (supplierPage, setSupplierPage) = UseState(1);
        var (supplierPageSize, setSupplierPageSize) = UseState(20);
        var (suppliers, setSuppliers) = UseState<PagedResult<SupplierRow>?>(null);
        var (supplierModalOpen, setSupplierModalOpen) = UseState(false);
        var (supplierLoading, setSupplierLoading) = UseState(false);
        var (supplierPreview, setSupplierPreview) = UseState<SupplierRow?>(null);
        var (selectedSupplier, setSelectedSupplier) = UseState<SupplierDetail?>(null);
        var (showNewSupplierModal, setShowNewSupplierModal) = UseState(false);
        var (newSupName, setNewSupName) = UseState("");
        var (newSupPhone, setNewSupPhone) = UseState("");
        var (newSupOpeningDue, setNewSupOpeningDue) = UseState("");
        var (supPayAmount, setSupPayAmount) = UseState("");
        var (supPayMethod, setSupPayMethod) = UseState(PaymentMethod.Cash);
        var (supPayNotes, setSupPayNotes) = UseState("");

        UseEffect(() =>
        {
            setSection(initialSection);
        }, initialSection);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadMetaAsync(api, setSalesCategories, cts.Token);
            return () => cts.Cancel();
        }, 0);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadSectionAsync(
                api, section, countsPage, transferTargetId,
                salesPeriod, salesSearch, salesPage, salesPageSize, salesLocationId, salesCategoryId, salesSort,
                customerSearch, customerPage, customerPageSize, customerBalanceFilter, customerSort,
                supplierSearch, supplierBalanceFilter, supplierSort, supplierPage, supplierPageSize,
                setDrawer, setTransferTargetId, setSalesReport, setCustomers, setSuppliers,
                setLoading, setError, cts.Token);
            return () => cts.Cancel();
        },
        section,
        countsPage,
        salesPeriod, salesSearch, salesLocationId, salesCategoryId, salesSort, salesPage, salesPageSize,
        customerSearch, customerBalanceFilter, customerSort, customerPage, customerPageSize,
        supplierSearch, supplierBalanceFilter, supplierSort, supplierPage, supplierPageSize,
        reloadTick);

        var salesLocations = salesReport?.Locations ?? [];
        var selectedSalesLocName = salesLocationId is null
            ? "All Locations"
            : salesLocations.FirstOrDefault(l => l.Id == salesLocationId)?.Name ?? "Selected Location";
        var selectedSalesCatName = salesCategoryId is null
            ? "All Categories"
            : salesCategories.FirstOrDefault(c => c.Id == salesCategoryId)?.Name ?? "Selected Category";

        var padH = isCompact ? 14 : 20;

        return Grid("*", "*",
            Grid("Auto,Auto,Auto,*", "*",
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Store Operations")
                            .FontSize(isCompact ? 20 : 22)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary),
                        Label("Continuous cash drawers & counts, sales receipts, customer dues, and suppliers.")
                            .FontSize(12)
                            .TextColor(PosColors.TextSecondary)
                            .LineBreakMode(LineBreakMode.TailTruncation)
                    ).GridColumn(0),

                    PosUi.SecondaryButton("Refresh", () => setReloadTick(reloadTick + 1), !loading)
                        .GridColumn(1).Margin(8, 0, 0, 0)
                ).GridRow(0).Margin(padH, isCompact ? 12 : 18, padH, 10),

                ScrollView(
                    HStack(
                        new VisualNode[]
                        {
                            PosUi.ChipButton("Cash Drawer & Counts", section == "drawer", () => setSection("drawer")),
                            PosUi.ChipButton("Sales & Receipts", section == "sales", () => setSection("sales")),
                            PosUi.ChipButton("Customers", section == "customers", () => setSection("customers"))
                        }.Concat(canManageInventory
                            ? [PosUi.ChipButton("Suppliers", section == "suppliers", () => setSection("suppliers"))]
                            : Array.Empty<VisualNode>())
                        .ToArray()
                    ).Spacing(8)
                ).Orientation(ScrollOrientation.Horizontal).GridRow(1).Margin(padH, 0, padH, 10),

                (error is not null || notice is not null)
                    ? (VisualNode)VStack(
                        error is not null ? PosUi.Banner(error, isError: true, () => setError(null)) : BoxView().HeightRequest(0),
                        notice is not null ? PosUi.Banner(notice, isError: false, () => setNotice(null)) : BoxView().HeightRequest(0)
                      ).Spacing(6).GridRow(2).Margin(padH, 0, padH, 8)
                    : BoxView().HeightRequest(0).GridRow(2),

                ScrollView(
                    loading && ((section == "drawer" && drawer is null)
                                || (section == "sales" && salesReport is null)
                                || (section == "customers" && customers is null)
                                || (section == "suppliers" && suppliers is null))
                        ? PosUi.LoadingBox("Loading store operations…")
                        : section switch
                        {
                            "sales" => RenderSalesSection(
                                salesReport, currency, isCompact, salesPeriod,
                                p => { setSalesPeriod(p); setSalesPage(1); },
                                salesSearch, s => { setSalesSearch(s); setSalesPage(1); },
                                selectedSalesLocName, salesLocationId.HasValue,
                                () => setPickerMode("sales-loc"),
                                salesLocationId.HasValue ? () => { setSalesLocationId(null); setSalesPage(1); } : null,
                                selectedSalesCatName, salesCategoryId.HasValue,
                                () => setPickerMode("sales-cat"),
                                salesCategoryId.HasValue ? () => { setSalesCategoryId(null); setSalesPage(1); } : null,
                                salesSort, s => { setSalesSort(s); setSalesPage(1); },
                                salesPage, setSalesPage, salesPageSize,
                                sz => { setSalesPageSize(sz); setSalesPage(1); },
                                row => _ = OpenBillAsync(api, row, setBillPreview, setSelectedBill, setBillLoading, setBillModalOpen, setError)),

                            "customers" => RenderCustomersSection(
                                customers, currency, isCompact,
                                customerSearch, s => { setCustomerSearch(s); setCustomerPage(1); },
                                customerBalanceFilter, f => { setCustomerBalanceFilter(f); setCustomerPage(1); },
                                customerSort, s => { setCustomerSort(s); setCustomerPage(1); },
                                customerPage, setCustomerPage, customerPageSize,
                                sz => { setCustomerPageSize(sz); setCustomerPage(1); },
                                () => setShowNewCustomerModal(true),
                                row => _ = OpenCustomerAsync(api, row, setCustomerPreview, setSelectedCustomer,
                                    setCustomerLoading, setCustomerModalOpen, setCustPayAmount, setCustPayNotes, setError)),

                            "suppliers" => RenderSuppliersSection(
                                suppliers, currency, isCompact,
                                supplierSearch, s => { setSupplierSearch(s); setSupplierPage(1); },
                                supplierBalanceFilter, f => { setSupplierBalanceFilter(f); setSupplierPage(1); },
                                supplierSort, s => { setSupplierSort(s); setSupplierPage(1); },
                                supplierPage, setSupplierPage, supplierPageSize,
                                sz => { setSupplierPageSize(sz); setSupplierPage(1); },
                                () => setShowNewSupplierModal(true),
                                row => _ = OpenSupplierAsync(api, row, setSupplierPreview, setSelectedSupplier,
                                    setSupplierLoading, setSupplierModalOpen, setSupPayAmount, setSupPayNotes, setError)),

                            _ => RenderDrawerSection(
                                drawer, currency, isCompact, user.HasPolicy(PosPolicies.ManageDrawer), busy,
                                countsPage, setCountsPage,
                                countedText, setCountedText, countNotes, setCountNotes,
                                openDrawerCashText, setOpenDrawerCashText,
                                () => _ = OpenDrawerAtLocationAsync(api, drawer, busy, openDrawerCashText, reloadTick,
                                    setBusy, setError, setNotice, setOpenDrawerCashText, setReloadTick),
                                adjustPayout, setAdjustPayout, adjustAmountText, setAdjustAmountText,
                                adjustNotes, setAdjustNotes,
                                () => _ = SubmitCashAdjustmentAsync(api, drawer, busy, adjustPayout, adjustAmountText, adjustNotes, reloadTick,
                                    setBusy, setError, setNotice, setAdjustAmountText, setAdjustNotes, setReloadTick),
                                transferTargetId, () => setPickerMode("transfer-target"),
                                transferAmount, setTransferAmount, transferNotes, setTransferNotes,
                                () => setPickerMode("drawer-loc"),
                                () => _ = SubmitCountAsync(api, drawer, busy, countedText, countNotes, reloadTick,
                                    setBusy, setError, setNotice, setCountedText, setCountNotes, setReloadTick),
                                () => _ = AcceptPendingVarianceAsync(api, drawer, busy, reloadTick,
                                    setBusy, setError, setNotice, setReloadTick),
                                id => _ = DeleteCountAsync(api, id, busy, reloadTick, setBusy, setError, setNotice, setReloadTick),
                                () => _ = TransferCashAsync(api, drawer, busy, transferTargetId, transferAmount, transferNotes, currency, reloadTick,
                                    setBusy, setError, setNotice, setTransferAmount, setTransferNotes, setReloadTick))
                        }
                ).GridRow(3).Margin(padH, 0, padH, isCompact ? 10 : 16)
            ),

            billModalOpen
                ? PosUi.ModalOverlay(
                    RenderBillDetailModal(billPreview, selectedBill, billLoading, currency, busy,
                        voidReason, setVoidReason,
                        () => _ = VoidSelectedBillAsync(api, selectedBill, voidReason, busy, reloadTick,
                            setBusy, setError, setSelectedBill, setVoidReason, setNotice, setReloadTick),
                        () => setBillModalOpen(false)),
                    () => setBillModalOpen(false),
                    title: selectedBill is not null ? $"Invoice {selectedBill.Number}" : $"Invoice {billPreview?.Number ?? ""}")
                : BoxView().WidthRequest(0),

            customerModalOpen
                ? PosUi.ModalOverlay(
                    RenderCustomerModal(customerPreview, selectedCustomer, customerLoading, currency, busy,
                        custPayAmount, setCustPayAmount, custPayMethod, setCustPayMethod, custPayNotes, setCustPayNotes,
                        () => _ = CollectCustomerPaymentAsync(api, customerPreview, selectedCustomer,
                            custPayAmount, custPayMethod, custPayNotes, busy, reloadTick, currency,
                            setBusy, setError, setSelectedCustomer, setCustomerPreview,
                            setCustPayAmount, setCustPayNotes, setNotice, setReloadTick),
                        () => setCustomerModalOpen(false)),
                    () => setCustomerModalOpen(false),
                    title: selectedCustomer?.Customer.Name ?? customerPreview?.Name ?? "Customer Ledger")
                : BoxView().WidthRequest(0),

            supplierModalOpen
                ? PosUi.ModalOverlay(
                    RenderSupplierModal(supplierPreview, selectedSupplier, supplierLoading, currency, busy,
                        supPayAmount, setSupPayAmount, supPayMethod, setSupPayMethod, supPayNotes, setSupPayNotes,
                        () => _ = PaySupplierAsync(api, supplierPreview, selectedSupplier,
                            supPayAmount, supPayMethod, supPayNotes, busy, reloadTick, currency,
                            setBusy, setError, setSelectedSupplier, setSupplierPreview,
                            setSupPayAmount, setSupPayNotes, setNotice, setReloadTick),
                        () => setSupplierModalOpen(false)),
                    () => setSupplierModalOpen(false),
                    title: selectedSupplier?.Supplier.Name ?? supplierPreview?.Name ?? "Supplier Ledger")
                : BoxView().WidthRequest(0),

            showNewCustomerModal
                ? RenderNewCustomerModal(
                    newCustName, setNewCustName, newCustPhone, setNewCustPhone, busy,
                    () => _ = CreateCustomerAsync(api, newCustName, newCustPhone, busy, reloadTick,
                        setBusy, setError, setShowNewCustomerModal, setNewCustName, setNewCustPhone, setNotice, setReloadTick),
                    () => setShowNewCustomerModal(false))
                : BoxView().WidthRequest(0),

            showNewSupplierModal
                ? RenderNewSupplierModal(
                    newSupName, setNewSupName, newSupPhone, setNewSupPhone, newSupOpeningDue, setNewSupOpeningDue, busy,
                    () => _ = CreateSupplierAsync(api, newSupName, newSupPhone, newSupOpeningDue, busy, reloadTick,
                        setBusy, setError, setShowNewSupplierModal, setNewSupName, setNewSupPhone, setNewSupOpeningDue, setNotice, setReloadTick),
                    () => setShowNewSupplierModal(false))
                : BoxView().WidthRequest(0),

            RenderPickerOverlay(
                api, currency, pickerMode, drawer, transferTargetId,
                salesLocations, salesCategories, salesLocationId, salesCategoryId,
                busy, reloadTick,
                locId => _ = SelectDrawerLocationAsync(api, locId, reloadTick, setBusy, setError, setNotice, setCountsPage, setReloadTick),
                setTransferTargetId, setSalesLocationId, setSalesCategoryId, setSalesPage, setPickerMode)
        );
    }

    private static async Task LoadMetaAsync(
        PosApiClient api,
        Action<IReadOnlyList<Lookup>> setSalesCategories,
        CancellationToken ct)
    {
        try
        {
            var cats = await api.GetCategoriesAsync(ct);
            if (!ct.IsCancellationRequested) setSalesCategories(cats);
        }
        catch
        {
            // Optional filter metadata.
        }
    }

    private static async Task LoadSectionAsync(
        PosApiClient api,
        string section,
        int countsPage,
        int transferTargetId,
        string salesPeriod,
        string salesSearch,
        int salesPage,
        int salesPageSize,
        int? salesLocationId,
        int? salesCategoryId,
        string salesSort,
        string customerSearch,
        int customerPage,
        int customerPageSize,
        string customerBalanceFilter,
        string customerSort,
        string supplierSearch,
        string supplierBalanceFilter,
        string supplierSort,
        int supplierPage,
        int supplierPageSize,
        Action<CashDrawerPage?> setDrawer,
        Action<int> setTransferTargetId,
        Action<ReportPage?> setSalesReport,
        Action<CustomerDirectory?> setCustomers,
        Action<PagedResult<SupplierRow>?> setSuppliers,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            if (section == "drawer")
            {
                var pageData = await api.GetCashDrawerAsync(countsPage: countsPage, ct: ct);
                if (!ct.IsCancellationRequested)
                {
                    setDrawer(pageData);
                    var otherLoc = pageData.Locations.FirstOrDefault(l => l.Id != pageData.SelectedLocationId);
                    if (otherLoc is not null && (transferTargetId == 0 || transferTargetId == pageData.SelectedLocationId))
                    {
                        setTransferTargetId(otherLoc.Id);
                    }
                }
            }
            else if (section == "sales")
            {
                await Task.Delay(120, ct);
                var rep = await api.GetSalesReportAsync(
                    salesPeriod, salesSearch, salesPage, salesPageSize,
                    salesLocationId, salesCategoryId, sort: salesSort, ct: ct);
                if (!ct.IsCancellationRequested) setSalesReport(rep);
            }
            else if (section == "suppliers")
            {
                await Task.Delay(120, ct);
                var supPage = await api.GetSuppliersPagedAsync(
                    supplierSearch, supplierBalanceFilter, supplierSort, supplierPage, supplierPageSize, ct);
                if (!ct.IsCancellationRequested) setSuppliers(supPage);
            }
            else
            {
                await Task.Delay(120, ct);
                var dir = await api.GetCustomersAsync(
                    customerSearch, customerPage, customerPageSize, customerBalanceFilter, customerSort, ct);
                if (!ct.IsCancellationRequested) setCustomers(dir);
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

    private static async Task SelectDrawerLocationAsync(
        PosApiClient api,
        int locId,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<int> setCountsPage,
        Action<int> setReloadTick)
    {
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await api.SelectDrawerLocationAsync(locId);
            setCountsPage(1);
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task OpenDrawerAtLocationAsync(
        PosApiClient api,
        CashDrawerPage? drawer,
        bool busy,
        string openDrawerCashText,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<string> setOpenDrawerCashText,
        Action<int> setReloadTick)
    {
        if (busy || drawer?.SelectedLocationId is null) return;
        if (!decimal.TryParse(openDrawerCashText, NumberStyles.Number, CultureInfo.InvariantCulture, out var openingCash) || openingCash < 0)
        {
            setError("Enter a valid non-negative opening cash amount.");
            return;
        }
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await api.OpenDrawerAsync(new OpenCashInput
            {
                RequestId = Guid.NewGuid(),
                StockLocationId = drawer.SelectedLocationId.Value,
                OpeningCash = openingCash
            });
            setOpenDrawerCashText("0");
            setNotice("Cash drawer opened and ready for sales.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task SubmitCashAdjustmentAsync(
        PosApiClient api,
        CashDrawerPage? drawer,
        bool busy,
        bool adjustPayout,
        string adjustAmountText,
        string adjustNotes,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<string> setAdjustAmountText,
        Action<string> setAdjustNotes,
        Action<int> setReloadTick)
    {
        if (busy || drawer?.SelectedLocationId is null) return;
        if (!decimal.TryParse(adjustAmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0)
        {
            setError("Enter a positive amount.");
            return;
        }
        if (string.IsNullOrWhiteSpace(adjustNotes))
        {
            setError("Enter a reason for the cash adjustment.");
            return;
        }
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await api.AdjustCashAsync(new CashAdjustmentInput
            {
                RequestId = Guid.NewGuid(),
                LocationId = drawer.SelectedLocationId.Value,
                SessionId = drawer.Current?.Id,
                Payout = adjustPayout,
                Amount = amt,
                Notes = adjustNotes.Trim()
            });
            setAdjustAmountText("");
            setAdjustNotes("");
            setNotice($"{(adjustPayout ? "Cash payout" : "Cash in")} of {amt:N2} recorded.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task SubmitCountAsync(
        PosApiClient api,
        CashDrawerPage? drawer,
        bool busy,
        string countedText,
        string countNotes,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<string> setCountedText,
        Action<string> setCountNotes,
        Action<int> setReloadTick)
    {
        if (busy || drawer is null || drawer.SelectedLocationId is null) return;
        if (!decimal.TryParse(countedText, NumberStyles.Number, CultureInfo.InvariantCulture, out var counted) || counted < 0)
        {
            setError("Enter a valid physically counted cash amount.");
            return;
        }

        var variance = decimal.Round(counted - drawer.CurrentCash, 2, MidpointRounding.AwayFromZero);
        if (variance != 0 && string.IsNullOrWhiteSpace(countNotes))
        {
            setError("Notes are required when counted cash differs from book balance.");
            return;
        }

        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await api.SubmitCashCountAsync(new CashCountInput
            {
                RequestId = Guid.NewGuid(),
                LocationId = drawer.SelectedLocationId.Value,
                CashDrawerId = drawer.Current?.DrawerId ?? 0,
                CountedCash = counted,
                ExpectedCash = drawer.CurrentCash,
                Notes = string.IsNullOrWhiteSpace(countNotes) ? null : countNotes.Trim()
            });
            setCountedText("");
            setCountNotes("");
            setNotice(variance == 0
                ? "Physical cash count balanced and recorded."
                : "Physical cash count submitted for variance approval.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task AcceptPendingVarianceAsync(
        PosApiClient api,
        CashDrawerPage? drawer,
        bool busy,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (busy || drawer?.PendingCount is null) return;
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await api.AcceptVarianceAsync(new AcceptVarianceInput
            {
                CountId = drawer.PendingCount.Id,
                Confirmed = true,
                Notes = drawer.PendingCount.Notes
            });
            setNotice($"Variance on count #{drawer.PendingCount.Id} accepted and anchored.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task DeleteCountAsync(
        PosApiClient api,
        int countId,
        bool busy,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (busy) return;
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await api.DeleteCashCountAsync(countId);
            setNotice($"Cash count #{countId} deleted.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task TransferCashAsync(
        PosApiClient api,
        CashDrawerPage? drawer,
        bool busy,
        int transferTargetId,
        string transferAmount,
        string transferNotes,
        string currency,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<string> setTransferAmount,
        Action<string> setTransferNotes,
        Action<int> setReloadTick)
    {
        if (busy || drawer?.SelectedLocationId is null) return;
        if (transferTargetId <= 0 || transferTargetId == drawer.SelectedLocationId.Value)
        {
            setError("Choose a different destination location.");
            return;
        }
        if (!decimal.TryParse(transferAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0)
        {
            setError("Enter a positive transfer amount.");
            return;
        }
        if (string.IsNullOrWhiteSpace(transferNotes))
        {
            setError("Enter a reference or reason for the cash transfer.");
            return;
        }

        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await api.TransferCashAsync(new CashTransferInput
            {
                RequestId = Guid.NewGuid(),
                SourceLocationId = drawer.SelectedLocationId.Value,
                DestinationLocationId = transferTargetId,
                Amount = amt,
                Notes = transferNotes.Trim()
            });
            setTransferAmount("");
            setTransferNotes("");
            setNotice($"Transferred {PosFormat.Money(amt, currency)}.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task OpenBillAsync(
        PosApiClient api,
        ReportRow row,
        Action<ReportRow?> setBillPreview,
        Action<SaleBill?> setSelectedBill,
        Action<bool> setBillLoading,
        Action<bool> setBillModalOpen,
        Action<string?> setError)
    {
        setBillPreview(row);
        setSelectedBill(null);
        setBillLoading(true);
        setBillModalOpen(true);
        setError(null);
        try
        {
            var bill = await api.GetBillAsync(row.Id);
            setSelectedBill(bill);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            setBillModalOpen(false);
        }
        finally
        {
            setBillLoading(false);
        }
    }

    private static async Task VoidSelectedBillAsync(
        PosApiClient api,
        SaleBill? selectedBill,
        string voidReason,
        bool busy,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<SaleBill?> setSelectedBill,
        Action<string> setVoidReason,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (busy || selectedBill is null) return;
        setBusy(true);
        setError(null);
        try
        {
            var updated = await api.VoidSaleAsync(selectedBill.Id, new VoidSaleRequest(
                string.IsNullOrWhiteSpace(voidReason) ? "Voided from POS" : voidReason.Trim(),
                selectedBill.Revision));
            setSelectedBill(updated);
            setVoidReason("");
            setNotice($"Invoice {updated.Number} voided.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task OpenCustomerAsync(
        PosApiClient api,
        CustomerRow row,
        Action<CustomerRow?> setCustomerPreview,
        Action<CustomerAccount?> setSelectedCustomer,
        Action<bool> setCustomerLoading,
        Action<bool> setCustomerModalOpen,
        Action<string> setCustPayAmount,
        Action<string> setCustPayNotes,
        Action<string?> setError)
    {
        setCustomerPreview(row);
        setSelectedCustomer(null);
        setCustomerLoading(true);
        setCustomerModalOpen(true);
        setCustPayAmount(row.Balance > 0 ? row.Balance.ToString("0.##", CultureInfo.InvariantCulture) : "");
        setCustPayNotes("");
        setError(null);
        try
        {
            var acc = await api.GetCustomerAsync(row.Id);
            setSelectedCustomer(acc);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            setCustomerModalOpen(false);
        }
        finally
        {
            setCustomerLoading(false);
        }
    }

    private static async Task CollectCustomerPaymentAsync(
        PosApiClient api,
        CustomerRow? customerPreview,
        CustomerAccount? selectedCustomer,
        string custPayAmount,
        PaymentMethod custPayMethod,
        string custPayNotes,
        bool busy,
        int reloadTick,
        string currency,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<CustomerAccount?> setSelectedCustomer,
        Action<CustomerRow?> setCustomerPreview,
        Action<string> setCustPayAmount,
        Action<string> setCustPayNotes,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        var cust = selectedCustomer?.Customer ?? customerPreview;
        if (busy || cust is null) return;
        if (!decimal.TryParse(custPayAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0)
        {
            setError("Enter a positive payment amount.");
            return;
        }
        setBusy(true);
        setError(null);
        try
        {
            await api.RecordCustomerPaymentAsync(new MoneyEntryCommand(
                Guid.NewGuid(),
                DateOnly.FromDateTime(DateTime.Now),
                [
                    new MoneyEntryInput
                    {
                        RequestId = Guid.NewGuid(),
                        PartyId = cust.Id,
                        Amount = amt,
                        Method = custPayMethod,
                        Notes = string.IsNullOrWhiteSpace(custPayNotes) ? "Customer due collection" : custPayNotes.Trim()
                    }
                ]));
            var refreshed = await api.GetCustomerAsync(cust.Id);
            setSelectedCustomer(refreshed);
            if (refreshed is not null) setCustomerPreview(refreshed.Customer);
            setCustPayAmount("");
            setCustPayNotes("");
            setNotice($"Collected {PosFormat.Money(amt, currency)} from {cust.Name}.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task CreateCustomerAsync(
        PosApiClient api,
        string newCustName,
        string newCustPhone,
        bool busy,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<bool> setShowNewCustomerModal,
        Action<string> setNewCustName,
        Action<string> setNewCustPhone,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (busy) return;
        if (string.IsNullOrWhiteSpace(newCustName))
        {
            setError("Customer name is required.");
            return;
        }
        setBusy(true);
        setError(null);
        try
        {
            await api.AddCustomerAsync(new CustomerInput(
                newCustName.Trim(),
                string.IsNullOrWhiteSpace(newCustPhone) ? null : newCustPhone.Trim(),
                0m));
            setShowNewCustomerModal(false);
            setNewCustName("");
            setNewCustPhone("");
            setNotice("Customer added.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task OpenSupplierAsync(
        PosApiClient api,
        SupplierRow row,
        Action<SupplierRow?> setSupplierPreview,
        Action<SupplierDetail?> setSelectedSupplier,
        Action<bool> setSupplierLoading,
        Action<bool> setSupplierModalOpen,
        Action<string> setSupPayAmount,
        Action<string> setSupPayNotes,
        Action<string?> setError)
    {
        setSupplierPreview(row);
        setSelectedSupplier(null);
        setSupplierLoading(true);
        setSupplierModalOpen(true);
        setSupPayAmount(row.Balance > 0 ? row.Balance.ToString("0.##", CultureInfo.InvariantCulture) : "");
        setSupPayNotes("");
        setError(null);
        try
        {
            var detail = await api.GetSupplierDetailAsync(row.Id);
            setSelectedSupplier(detail);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            setSupplierModalOpen(false);
        }
        finally
        {
            setSupplierLoading(false);
        }
    }

    private static async Task PaySupplierAsync(
        PosApiClient api,
        SupplierRow? supplierPreview,
        SupplierDetail? selectedSupplier,
        string supPayAmount,
        PaymentMethod supPayMethod,
        string supPayNotes,
        bool busy,
        int reloadTick,
        string currency,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<SupplierDetail?> setSelectedSupplier,
        Action<SupplierRow?> setSupplierPreview,
        Action<string> setSupPayAmount,
        Action<string> setSupPayNotes,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        var sup = selectedSupplier?.Supplier ?? supplierPreview;
        if (busy || sup is null) return;
        if (!decimal.TryParse(supPayAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0)
        {
            setError("Enter a positive payment amount.");
            return;
        }
        setBusy(true);
        setError(null);
        try
        {
            await api.PaySupplierAsync(new SupplierPaymentInput
            {
                RequestId = Guid.NewGuid(),
                SupplierId = sup.Id,
                Amount = amt,
                Method = supPayMethod,
                Notes = string.IsNullOrWhiteSpace(supPayNotes) ? "Supplier balance payment" : supPayNotes.Trim()
            });
            var refreshed = await api.GetSupplierDetailAsync(sup.Id);
            setSelectedSupplier(refreshed);
            if (refreshed is not null) setSupplierPreview(refreshed.Supplier);
            setSupPayAmount("");
            setSupPayNotes("");
            setNotice($"Paid {PosFormat.Money(amt, currency)} to {sup.Name}.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static async Task CreateSupplierAsync(
        PosApiClient api,
        string newSupName,
        string newSupPhone,
        string newSupOpeningDue,
        bool busy,
        int reloadTick,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<bool> setShowNewSupplierModal,
        Action<string> setNewSupName,
        Action<string> setNewSupPhone,
        Action<string> setNewSupOpeningDue,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (busy) return;
        if (string.IsNullOrWhiteSpace(newSupName))
        {
            setError("Supplier name is required.");
            return;
        }
        decimal.TryParse(newSupOpeningDue, NumberStyles.Number, CultureInfo.InvariantCulture, out var openingDue);
        setBusy(true);
        setError(null);
        try
        {
            await api.CreateSupplierAsync(new SupplierInput(
                newSupName.Trim(),
                string.IsNullOrWhiteSpace(newSupPhone) ? null : newSupPhone.Trim(),
                openingDue));
            setShowNewSupplierModal(false);
            setNewSupName("");
            setNewSupPhone("");
            setNewSupOpeningDue("");
            setNotice("Supplier created.");
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private static VisualNode RenderNewCustomerModal(
        string newCustName, Action<string> setNewCustName,
        string newCustPhone, Action<string> setNewCustPhone,
        bool busy,
        Action onCreate,
        Action onClose) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Customer Name", newCustName, setNewCustName, "Full name"),
                PosUi.InputField("Phone (Optional)", newCustPhone, setNewCustPhone, "+880 1...", keyboard: Keyboard.Telephone),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onClose),
                    PosUi.PrimaryButton(busy ? "Saving…" : "Create Customer", onCreate, !busy, PosColors.Success)
                }.Spacing(10).HEnd()
            }.Spacing(12),
            onClose,
            title: "New Customer");

    private static VisualNode RenderNewSupplierModal(
        string newSupName, Action<string> setNewSupName,
        string newSupPhone, Action<string> setNewSupPhone,
        string newSupOpeningDue, Action<string> setNewSupOpeningDue,
        bool busy,
        Action onCreate,
        Action onClose) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Supplier Name", newSupName, setNewSupName, "Distributor or company name"),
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
                    PosUi.PrimaryButton(busy ? "Saving…" : "Create Supplier", onCreate, !busy, PosColors.Success)
                }.Spacing(10).HEnd()
            }.Spacing(12),
            onClose,
            title: "New Supplier");

    private static VisualNode RenderPickerOverlay(
        PosApiClient api,
        string currency,
        string? pickerMode,
        CashDrawerPage? drawer,
        int transferTargetId,
        IReadOnlyList<Lookup> salesLocations,
        IReadOnlyList<Lookup> salesCategories,
        int? salesLocationId,
        int? salesCategoryId,
        bool busy,
        int reloadTick,
        Action<int> onSelectDrawerLocation,
        Action<int> setTransferTargetId,
        Action<int?> setSalesLocationId,
        Action<int?> setSalesCategoryId,
        Action<int> setSalesPage,
        Action<string?> setPickerMode) =>
        pickerMode switch
        {
            "drawer-loc" => new SearchablePickerModal(
                "Choose Cash Drawer Location",
                (drawer?.Locations ?? []).Select(l => new PickerOption(
                    l.Id,
                    l.Name,
                    l.SessionId is not null ? "Drawer Open" : "Drawer Closed",
                    PosFormat.Money(l.Balance, currency),
                    l.SessionId is not null ? PosColors.SuccessSoft : PosColors.WarningSoft,
                    l.SessionId is not null ? PosColors.SuccessText : PosColors.WarningText)).ToArray(),
                drawer?.SelectedLocationId,
                opt => { if (opt is not null) onSelectDrawerLocation(opt.Id); },
                () => setPickerMode(null),
                searchPlaceholder: "Search cash drawer…"),

            "transfer-target" => new SearchablePickerModal(
                "Transfer Destination Drawer",
                (drawer?.Locations ?? []).Where(l => l.Id != drawer?.SelectedLocationId).Select(l => new PickerOption(
                    l.Id,
                    l.Name,
                    l.SessionId is not null ? "Drawer Open" : "Drawer Closed",
                    PosFormat.Money(l.Balance, currency))).ToArray(),
                transferTargetId,
                opt => { if (opt is not null) setTransferTargetId(opt.Id); },
                () => setPickerMode(null),
                searchPlaceholder: "Search destination location…"),

            "sales-loc" => new SearchablePickerModal(
                "Filter Sales by Location",
                salesLocations.Select(l => new PickerOption(l.Id, l.Name)).ToArray(),
                salesLocationId,
                opt => { setSalesLocationId(opt?.Id); setSalesPage(1); },
                () => setPickerMode(null),
                allowClear: true,
                clearLabel: "All Locations",
                searchPlaceholder: "Search location…"),

            "sales-cat" => new SearchablePickerModal(
                "Filter Sales by Category",
                salesCategories.Select(c => new PickerOption(c.Id, c.Name)).ToArray(),
                salesCategoryId,
                opt => { setSalesCategoryId(opt?.Id); setSalesPage(1); },
                () => setPickerMode(null),
                allowClear: true,
                clearLabel: "All Categories",
                searchPlaceholder: "Search category…"),

            _ => new MauiReactor.BoxView().WidthRequest(0)
        };

    private static VisualNode RenderDrawerSection(
        CashDrawerPage? drawer,
        string currency,
        bool isCompact,
        bool canManageDrawer,
        bool busy,
        int countsPage,
        Action<int> setCountsPage,
        string countedText,
        Action<string> setCountedText,
        string countNotes,
        Action<string> setCountNotes,
        string openDrawerCashText,
        Action<string> setOpenDrawerCashText,
        Action onOpenDrawer,
        bool adjustPayout,
        Action<bool> setAdjustPayout,
        string adjustAmountText,
        Action<string> setAdjustAmountText,
        string adjustNotes,
        Action<string> setAdjustNotes,
        Action onSubmitAdjustment,
        int transferTargetId,
        Action onPickTransferTarget,
        string transferAmount,
        Action<string> setTransferAmount,
        string transferNotes,
        Action<string> setTransferNotes,
        Action onPickDrawerLoc,
        Action onSubmitCount,
        Action onAcceptVariance,
        Action<int> onDeleteCount,
        Action onTransferCash)
    {
        if (drawer is null)
        {
            return PosUi.EmptyCard("Cash drawer unavailable", "Could not load cash drawer state.");
        }

        var selectedLoc = drawer.Locations.FirstOrDefault(l => l.Id == drawer.SelectedLocationId);
        var transferDest = drawer.Locations.FirstOrDefault(l => l.Id == transferTargetId);
        var isDrawerOpen = drawer.Current is not null || selectedLoc?.SessionId is not null;
        var hasCountInput = decimal.TryParse(countedText, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedCount) && parsedCount >= 0;
        var previewVariance = hasCountInput ? decimal.Round(parsedCount - drawer.CurrentCash, 2, MidpointRounding.AwayFromZero) : 0m;

        var lastCountAge = drawer.LastCount is null
            ? "Never counted"
            : ((DateTimeOffset.UtcNow - drawer.LastCount.CountedAt).TotalHours < 24
                ? $"Today · {drawer.LastCount.CountedAt.LocalDateTime:HH:mm}"
                : drawer.LastCount.CountedAt.LocalDateTime.ToString("dd MMM HH:mm"));

        var pending = drawer.PendingCount;
        var canApprove = drawer.CanManageCashTransfers || drawer.Admin;
        var totalCounts = drawer.CountsPagination?.Total ?? drawer.CountHistory.Count;
        var countPageSize = drawer.CountsPagination?.Size ?? 30;

        return new MauiReactor.VStack
        {
            drawer.Locations.Count > 0
                ? PosUi.SelectorField(
                    "Active Cash Drawer Location (Used for POS, Receiving & Payments)",
                    selectedLoc?.Name ?? "Choose cash drawer location…",
                    isDrawerOpen
                        ? $"Drawer OPEN · Book Cash: {PosFormat.Money(drawer.CurrentCash, currency)}"
                        : "Drawer CLOSED · Open drawer below to accept cash sales",
                    onPickDrawerLoc,
                    isActiveFilter: !isDrawerOpen)
                : new MauiReactor.BoxView().HeightRequest(0),

            canManageDrawer && drawer.SelectedLocationId is not null && !isDrawerOpen
                ? PosUi.Card(
                    new MauiReactor.VStack
                    {
                        new MauiReactor.HStack
                        {
                            PosUi.Pill("DRAWER CLOSED", PosColors.WarningSoft, PosColors.WarningText),
                            new MauiReactor.Label($"Open drawer at {selectedLoc?.Name ?? "selected location"}")
                                .FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary)
                        }.Spacing(10),
                        PosUi.InputField($"Opening Cash ({currency})", openDrawerCashText, setOpenDrawerCashText, "0.00", keyboard: Keyboard.Numeric),
                        PosUi.PrimaryButton(busy ? "Opening…" : "Open Cash Drawer", onOpenDrawer, !busy, PosColors.Success).HStart()
                    }.Spacing(10),
                    background: PosColors.WarningSoft,
                    stroke: PosColors.WarningBorder)
                : new MauiReactor.BoxView().HeightRequest(0),

            isCompact
                ? (VisualNode)new MauiReactor.Grid
                {
                    PosUi.KpiCard(
                        "BOOK CASH",
                        PosFormat.Money(drawer.CurrentCash, currency),
                        selectedLoc?.Name ?? "Continuous drawer",
                        isDrawerOpen ? "OPEN" : "CLOSED",
                        isDrawerOpen ? PosColors.Primary : PosColors.WarningText,
                        isDrawerOpen ? PosColors.PrimarySoft : PosColors.WarningSoft)
                        .GridRow(0).GridColumn(0).Margin(0, 0, 4, 6),

                    PosUi.KpiCard(
                        "LAST COUNTED",
                        drawer.LastCount is not null ? PosFormat.Money(drawer.LastCount.CountedCash, currency) : "—",
                        lastCountAge,
                        drawer.LastCount?.CountedBy,
                        PosColors.SuccessText,
                        PosColors.SuccessSoft)
                        .GridRow(0).GridColumn(1).Margin(4, 0, 0, 6),

                    PosUi.KpiCard(
                        "PENDING VARIANCE",
                        pending is null
                            ? PosFormat.Money(0m, currency)
                            : (pending.Variance < 0
                                ? $"-{PosFormat.Money(Math.Abs(pending.Variance), currency)}"
                                : PosFormat.Money(pending.Variance, currency)),
                        pending is null ? "No pending review" : $"Count #{pending.Id} awaiting review",
                        pending is null ? "CLEAR" : "REVIEW",
                        pending is null ? PosColors.SuccessText : PosColors.WarningText,
                        pending is null ? PosColors.SuccessSoft : PosColors.WarningSoft)
                        .GridRow(1).GridColumnSpan(2)
                }.Rows("Auto,Auto").Columns("*,*")
                : new MauiReactor.Grid
                {
                    PosUi.KpiCard(
                        "BOOK CASH",
                        PosFormat.Money(drawer.CurrentCash, currency),
                        selectedLoc?.Name ?? "Continuous drawer",
                        isDrawerOpen ? "OPEN" : "CLOSED",
                        isDrawerOpen ? PosColors.Primary : PosColors.WarningText,
                        isDrawerOpen ? PosColors.PrimarySoft : PosColors.WarningSoft)
                        .GridColumn(0).Margin(0, 0, 6, 0),

                    PosUi.KpiCard(
                        "LAST COUNTED",
                        drawer.LastCount is not null ? PosFormat.Money(drawer.LastCount.CountedCash, currency) : "—",
                        lastCountAge,
                        drawer.LastCount?.CountedBy,
                        PosColors.SuccessText,
                        PosColors.SuccessSoft)
                        .GridColumn(1).Margin(3, 0, 3, 0),

                    PosUi.KpiCard(
                        "PENDING VARIANCE",
                        pending is null
                            ? PosFormat.Money(0m, currency)
                            : (pending.Variance < 0
                                ? $"-{PosFormat.Money(Math.Abs(pending.Variance), currency)}"
                                : PosFormat.Money(pending.Variance, currency)),
                        pending is null ? "No pending review" : $"Count #{pending.Id} awaiting review",
                        pending is null ? "CLEAR" : "REVIEW",
                        pending is null ? PosColors.SuccessText : PosColors.WarningText,
                        pending is null ? PosColors.SuccessSoft : PosColors.WarningSoft)
                        .GridColumn(2).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*,*"),

            pending is not null
                ? PosUi.Card(
                    new MauiReactor.VStack
                    {
                        new MauiReactor.HStack
                        {
                            PosUi.Pill("PENDING REVIEW", PosColors.WarningSoft, PosColors.WarningText),
                            new MauiReactor.Label(pending.Variance < 0
                                ? $"Cash Shortage: {PosFormat.Money(Math.Abs(pending.Variance), currency)}"
                                : pending.Variance > 0
                                    ? $"Cash Over: {PosFormat.Money(pending.Variance, currency)}"
                                    : "Cash Count Balanced")
                                .FontSize(15)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary)
                                .VCenter()
                        }.Spacing(10),

                        new MauiReactor.Label($"Counted by {pending.CountedBy} · Expected {PosFormat.Money(pending.ExpectedCash, currency)} · Counted {PosFormat.Money(pending.CountedCash, currency)}")
                            .FontSize(12)
                            .TextColor(PosColors.TextSecondary),

                        !string.IsNullOrWhiteSpace(pending.Notes)
                            ? new MauiReactor.Label($"Note: {pending.Notes}").FontSize(12).TextColor(PosColors.TextPrimary)
                            : new MauiReactor.BoxView().HeightRequest(0),

                        canApprove
                            ? new MauiReactor.HStack
                            {
                                PosUi.PrimaryButton(busy ? "Accepting…" : "Accept Variance (Set Anchor)", onAcceptVariance, !busy && drawer.UndepositedServicingProfit <= 0, PosColors.Primary),
                                drawer.Admin
                                    ? PosUi.SecondaryButton("Delete Count", () => onDeleteCount(pending.Id), !busy)
                                    : new MauiReactor.BoxView().WidthRequest(0)
                            }.Spacing(10)
                            : new MauiReactor.BoxView().HeightRequest(0)
                    }.Spacing(10),
                    background: PosColors.WarningSoft,
                    stroke: PosColors.WarningBorder
                  )
                : new MauiReactor.BoxView().HeightRequest(0),

            canManageDrawer && drawer.SelectedLocationId is not null
                ? PosUi.Card(
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Grid
                        {
                            new MauiReactor.VStack
                            {
                                new MauiReactor.Label("Submit Physical Cash Count")
                                    .FontSize(16)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(PosColors.TextPrimary),
                                new MauiReactor.Label("Verify physical cash in the drawer at any time to create an immutable checkpoint.")
                                    .FontSize(12)
                                    .TextColor(PosColors.TextSecondary)
                            }.GridColumn(0),
                            PosUi.SecondaryButton("Match Book", () => setCountedText(drawer.CurrentCash.ToString("0.00", CultureInfo.InvariantCulture)))
                                .GridColumn(1)
                        }.Rows("Auto").Columns("*,Auto"),

                        isCompact
                            ? (VisualNode)new MauiReactor.VStack
                            {
                                PosUi.InputField($"Counted Cash ({currency})", countedText, setCountedText, $"{drawer.CurrentCash:0.##}", keyboard: Keyboard.Numeric),
                                PosUi.InputField("Count Notes (required if variance)", countNotes, setCountNotes, "e.g. End of day physical count")
                            }.Spacing(10)
                            : new MauiReactor.Grid
                            {
                                PosUi.InputField($"Counted Cash ({currency})", countedText, setCountedText, $"{drawer.CurrentCash:0.##}", keyboard: Keyboard.Numeric)
                                    .GridColumn(0).Margin(0, 0, 6, 0),
                                PosUi.InputField("Count Notes (required if variance)", countNotes, setCountNotes, "e.g. End of day physical count")
                                    .GridColumn(1).Margin(6, 0, 0, 0)
                            }.Rows("Auto").Columns("*,*"),

                        hasCountInput
                            ? PosUi.Pill(
                                previewVariance == 0
                                    ? "Balanced — matches book cash"
                                    : previewVariance < 0
                                        ? $"Shortage of {PosFormat.Money(Math.Abs(previewVariance), currency)}"
                                        : $"Over by {PosFormat.Money(previewVariance, currency)}",
                                previewVariance == 0 ? PosColors.SuccessSoft : (previewVariance < 0 ? PosColors.DangerSoft : PosColors.InfoSoft),
                                previewVariance == 0 ? PosColors.SuccessText : (previewVariance < 0 ? PosColors.DangerText : PosColors.InfoText))
                            : new MauiReactor.BoxView().HeightRequest(0),

                        PosUi.PrimaryButton(busy ? "Submitting…" : "Submit Physical Count", onSubmitCount, !busy, PosColors.Success).HStart()
                    }.Spacing(12)
                  )
                : new MauiReactor.BoxView().HeightRequest(0),

            canApprove && drawer.SelectedLocationId is not null
                ? PosUi.Card(
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Grid
                        {
                            new MauiReactor.Label("Quick Drawer Cash In / Payout")
                                .FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                            new MauiReactor.HStack
                            {
                                PosUi.ChipButton("Cash In (+)", !adjustPayout, () => setAdjustPayout(false), PosColors.Success),
                                PosUi.ChipButton("Payout (−)", adjustPayout, () => setAdjustPayout(true), PosColors.Danger)
                            }.Spacing(6).GridColumn(1)
                        }.Rows("Auto").Columns("*,Auto"),
                        isCompact
                            ? (VisualNode)new MauiReactor.VStack
                            {
                                PosUi.InputField("Amount", adjustAmountText, setAdjustAmountText, "0.00", keyboard: Keyboard.Numeric),
                                PosUi.InputField("Reason", adjustNotes, setAdjustNotes, "e.g. Petty cash float or office supplies")
                            }.Spacing(10)
                            : new MauiReactor.Grid
                            {
                                PosUi.InputField("Amount", adjustAmountText, setAdjustAmountText, "0.00", keyboard: Keyboard.Numeric)
                                    .GridColumn(0).Margin(0, 0, 6, 0),
                                PosUi.InputField("Reason", adjustNotes, setAdjustNotes, "e.g. Petty cash float or office supplies")
                                    .GridColumn(1).Margin(6, 0, 0, 0)
                            }.Rows("Auto").Columns("*,*"),
                        PosUi.SecondaryButton(busy ? "Saving…" : (adjustPayout ? "Record Cash Payout" : "Record Cash In"), onSubmitAdjustment, !busy).HStart()
                    }.Spacing(10)
                  )
                : new MauiReactor.BoxView().HeightRequest(0),

            canApprove && drawer.Locations.Count > 1
                ? PosUi.Card(
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label("Transfer Cash Between Drawers")
                            .FontSize(15)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary),
                        PosUi.SelectorField(
                            "Destination Drawer",
                            transferDest?.Name ?? "Choose destination drawer…",
                            transferDest is not null ? $"Current Balance: {PosFormat.Money(transferDest.Balance, currency)}" : null,
                            onPickTransferTarget),
                        isCompact
                            ? (VisualNode)new MauiReactor.VStack
                            {
                                PosUi.InputField("Transfer Amount", transferAmount, setTransferAmount, "0.00", keyboard: Keyboard.Numeric),
                                PosUi.InputField("Reason / Reference", transferNotes, setTransferNotes, "e.g. Cash transfer to branch")
                            }.Spacing(10)
                            : new MauiReactor.Grid
                            {
                                PosUi.InputField("Transfer Amount", transferAmount, setTransferAmount, "0.00", keyboard: Keyboard.Numeric)
                                    .GridColumn(0).Margin(0, 0, 6, 0),
                                PosUi.InputField("Reason / Reference", transferNotes, setTransferNotes, "e.g. Cash transfer to branch")
                                    .GridColumn(1).Margin(6, 0, 0, 0)
                            }.Rows("Auto").Columns("*,*"),
                        PosUi.SecondaryButton(busy ? "Transferring…" : "Transfer Cash", onTransferCash, !busy).HStart()
                    }.Spacing(10)
                  )
                : new MauiReactor.BoxView().HeightRequest(0),

            PosUi.Card(
                new MauiReactor.VStack
                {
                    new MauiReactor.Label("Physical Count Checkpoints")
                        .FontSize(15)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary),
                    drawer.CountHistory.Count == 0
                        ? new MauiReactor.Label("No physical cash counts recorded yet.").FontSize(13).TextColor(PosColors.TextMuted)
                        : new MauiReactor.VStack
                        {
                            drawer.CountHistory.Select(c =>
                                new MauiReactor.Grid
                                {
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.HStack
                                        {
                                            new MauiReactor.Label($"#{c.Id} · {c.Location}")
                                                .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                                            PosUi.Pill(
                                                c.Status.ToString(),
                                                c.Status == CashCountStatus.PendingReview ? PosColors.WarningSoft : PosColors.SuccessSoft,
                                                c.Status == CashCountStatus.PendingReview ? PosColors.WarningText : PosColors.SuccessText,
                                                fontSize: 10)
                                        }.Spacing(8),
                                        new MauiReactor.Label($"{c.CountedBy} · {c.CountedAt.LocalDateTime:dd MMM yyyy HH:mm}{(c.Notes is not null ? $" · {c.Notes}" : "")}")
                                            .FontSize(12).TextColor(PosColors.TextSecondary)
                                    }.Spacing(2).GridColumn(0),

                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label(PosFormat.Money(c.CountedCash, currency))
                                            .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).HEnd(),
                                        new MauiReactor.Label(c.Variance == 0 ? "Balanced" : (c.Variance < 0 ? $"-{PosFormat.Money(Math.Abs(c.Variance), currency)}" : $"+{PosFormat.Money(c.Variance, currency)}"))
                                            .FontSize(11)
                                            .TextColor(c.Variance == 0 ? PosColors.SuccessText : (c.Variance < 0 ? PosColors.DangerText : PosColors.InfoText))
                                            .HEnd()
                                    }.VCenter().GridColumn(1)
                                }.Rows("Auto").Columns("*,Auto")
                            ).ToArray()
                        }.Spacing(10),

                    totalCounts > countPageSize
                        ? PosUi.PaginationBar(countsPage, countPageSize, totalCounts, setCountsPage, isCompact: isCompact)
                        : new MauiReactor.BoxView().HeightRequest(0)
                }.Spacing(10)
            ),

            PosUi.Card(
                new MauiReactor.VStack
                {
                    new MauiReactor.Label("Recent Drawer Movements")
                        .FontSize(15)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary),
                    drawer.Movements.Count == 0
                        ? new MauiReactor.Label("No movements recorded yet.").FontSize(13).TextColor(PosColors.TextMuted)
                        : new MauiReactor.VStack
                        {
                            drawer.Movements.Take(20).Select(m =>
                                new MauiReactor.Grid
                                {
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label(m.Kind.ToString()).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                                        new MauiReactor.Label($"{m.At.LocalDateTime:dd MMM HH:mm} · {m.Notes}").FontSize(12).TextColor(PosColors.TextSecondary)
                                    }.GridColumn(0),
                                    new MauiReactor.Label(m.Amount >= 0 ? $"+{PosFormat.Money(m.Amount, currency)}" : PosFormat.Money(m.Amount, currency))
                                        .FontSize(13)
                                        .FontAttributes(FontAttributes.Bold)
                                        .TextColor(m.Amount >= 0 ? PosColors.SuccessText : PosColors.DangerText)
                                        .VCenter().GridColumn(1)
                                }.Rows("Auto").Columns("*,Auto")
                            ).ToArray()
                        }.Spacing(10)
                }.Spacing(10)
            )
        }.Spacing(14);
    }

    private static VisualNode RenderSalesSection(
        ReportPage? report,
        string currency,
        bool isCompact,
        string period,
        Action<string> setPeriod,
        string search,
        Action<string> setSearch,
        string locName,
        bool hasLocFilter,
        Action onPickLoc,
        Action? onClearLoc,
        string catName,
        bool hasCatFilter,
        Action onPickCat,
        Action? onClearCat,
        string sort,
        Action<string> setSort,
        int page,
        Action<int> setPage,
        int pageSize,
        Action<int> setPageSize,
        Action<ReportRow> onOpenBill)
    {
        return new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(
                new MauiReactor.HStack
                {
                    new[] { ("today", "Today"), ("yesterday", "Yesterday"), ("week", "7 Days"), ("month", "Month"), ("lastmonth", "Last Month"), ("year", "Year") }
                        .Select(p => PosUi.ChipButton(p.Item2, period == p.Item1, () => setPeriod(p.Item1))).ToArray()
                }.Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal),

            PosUi.SearchInput(search, setSearch, "Search receipt #, customer, cashier, or product…"),

            isCompact
                ? (VisualNode)new MauiReactor.VStack
                {
                    PosUi.SelectorField("Location", locName, null, onPickLoc, onClearLoc, hasLocFilter),
                    PosUi.SelectorField("Category", catName, null, onPickCat, onClearCat, hasCatFilter)
                }.Spacing(6)
                : new MauiReactor.Grid
                {
                    PosUi.SelectorField("Location", locName, null, onPickLoc, onClearLoc, hasLocFilter)
                        .GridColumn(0).Margin(0, 0, 6, 0),
                    PosUi.SelectorField("Category", catName, null, onPickCat, onClearCat, hasCatFilter)
                        .GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*"),

            new MauiReactor.ScrollView(
                new MauiReactor.HStack
                {
                    new[]
                    {
                        ("id-desc", "Newest"),
                        ("total-desc", "Total ↓"),
                        ("total", "Total ↑"),
                        ("due-desc", "Highest Due"),
                        ("paid-desc", "Paid ↓")
                    }.Select(s => PosUi.ChipButton(s.Item2, sort == s.Item1, () => setSort(s.Item1))).ToArray()
                }.Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal),

            report is not null
                ? new MauiReactor.Grid
                {
                    PosUi.KpiCard("SALES TOTAL", PosFormat.Money(report.Total, currency), $"{report.Count} invoices", null, PosColors.Primary, PosColors.PrimarySoft)
                        .GridColumn(0).Margin(0, 0, 6, 0),
                    PosUi.KpiCard("COLLECTED", PosFormat.Money(report.Paid, currency), $"Due: {PosFormat.Money(Math.Max(0m, report.Total - report.Paid), currency)}", null, PosColors.SuccessText, PosColors.SuccessSoft)
                        .GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*")
                : new MauiReactor.BoxView().HeightRequest(0),

            report is null || report.Rows.Count == 0
                ? PosUi.EmptyCard("No sales in this range", "Completed sales will appear here.")
                : new MauiReactor.VStack
                {
                    report.Rows.Select(row =>
                        PosUi.ClickableCard(
                            new MauiReactor.Grid
                            {
                                new MauiReactor.VStack
                                {
                                    new MauiReactor.Label(row.Number)
                                        .FontSize(14)
                                        .FontAttributes(FontAttributes.Bold)
                                        .TextColor(PosColors.TextPrimary),
                                    new MauiReactor.Label($"{row.Party} · {row.At.LocalDateTime:dd MMM yyyy HH:mm}")
                                        .FontSize(12)
                                        .TextColor(PosColors.TextSecondary)
                                }.Spacing(2).GridColumn(0),
                                new MauiReactor.VStack
                                {
                                    new MauiReactor.Label(PosFormat.Money(row.Total, currency))
                                        .FontSize(15)
                                        .FontAttributes(FontAttributes.Bold)
                                        .TextColor(PosColors.SuccessText)
                                        .HEnd(),
                                    new MauiReactor.Label($"Paid {PosFormat.Money(row.Paid, currency)}")
                                        .FontSize(11)
                                        .TextColor(PosColors.TextMuted)
                                        .HEnd()
                                }.VCenter().GridColumn(1)
                            }.Rows("Auto").Columns("*,Auto"),
                            () => onOpenBill(row),
                            padding: new Thickness(14, 12)
                        )
                    ).ToArray()
                }.Spacing(8),

            PosUi.PaginationBar(page, pageSize, report?.Count ?? 0, setPage, setPageSize, [15, 20, 40], isCompact)
        }.Spacing(10);
    }

    private static VisualNode RenderCustomersSection(
        CustomerDirectory? dir,
        string currency,
        bool isCompact,
        string search,
        Action<string> setSearch,
        string balanceFilter,
        Action<string> setBalanceFilter,
        string sort,
        Action<string> setSort,
        int page,
        Action<int> setPage,
        int pageSize,
        Action<int> setPageSize,
        Action onCreateNew,
        Action<CustomerRow> onOpenCustomer)
    {
        return new MauiReactor.VStack
        {
            isCompact
                ? (VisualNode)new MauiReactor.VStack
                {
                    PosUi.SearchInput(search, setSearch, "Search customer name or phone…"),
                    PosUi.PrimaryButton("+ New Customer", onCreateNew, bg: PosColors.Success)
                }.Spacing(8)
                : new MauiReactor.Grid
                {
                    PosUi.SearchInput(search, setSearch, "Search customer name or phone…").GridColumn(0).Margin(0, 0, 8, 0),
                    PosUi.PrimaryButton("+ New Customer", onCreateNew, bg: PosColors.Success).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),

            new MauiReactor.ScrollView(
                new MauiReactor.HStack
                {
                    new[]
                    {
                        ("all", "All Balances", PosColors.Primary),
                        ("due", "Has Due", PosColors.Warning),
                        ("credit", "Has Credit", PosColors.Info),
                        ("settled", "Settled", PosColors.Success)
                    }.Select<(string, string, Color), VisualNode>(f => PosUi.ChipButton(f.Item2, balanceFilter == f.Item1, () => setBalanceFilter(f.Item1), f.Item3))
                    .Concat([
                        new MauiReactor.BoxView().WidthRequest(1).HeightRequest(20).Color(PosColors.BorderStrong).Margin(2, 0),
                        PosUi.ChipButton("Name A–Z", sort == "name", () => setSort("name")),
                        PosUi.ChipButton("Highest Due", sort == "balance-desc", () => setSort("balance-desc")),
                        PosUi.ChipButton("Lowest Bal", sort == "balance", () => setSort("balance")),
                        PosUi.ChipButton("Newest", sort == "id-desc", () => setSort("id-desc"))
                    ]).ToArray()
                }.Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal),

            dir is not null
                ? new MauiReactor.Grid
                {
                    PosUi.KpiCard("RECEIVABLE DUE", PosFormat.Money(dir.Due, currency), "Filtered customer dues", null, PosColors.WarningText, PosColors.WarningSoft)
                        .GridColumn(0).Margin(0, 0, 6, 0),
                    PosUi.KpiCard("CUSTOMER CREDIT", PosFormat.Money(dir.Credit, currency), $"{dir.Listing.Pagination.Total} matching customers", null, PosColors.SuccessText, PosColors.SuccessSoft)
                        .GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*")
                : new MauiReactor.BoxView().HeightRequest(0),

            dir is null || dir.Listing.Items.Count == 0
                ? PosUi.EmptyCard("No customers found", "Add a customer or adjust your balance/search filters.")
                : new MauiReactor.VStack
                {
                    dir.Listing.Items.Select(c =>
                        PosUi.ClickableCard(
                            new MauiReactor.Grid
                            {
                                new MauiReactor.VStack
                                {
                                    new MauiReactor.Label(c.Name)
                                        .FontSize(14)
                                        .FontAttributes(FontAttributes.Bold)
                                        .TextColor(PosColors.TextPrimary),
                                    new MauiReactor.Label(c.Phone ?? "No phone recorded")
                                        .FontSize(12)
                                        .TextColor(PosColors.TextSecondary)
                                }.Spacing(2).GridColumn(0),
                                PosUi.Pill(
                                    c.Balance > 0 ? $"Due {PosFormat.Money(c.Balance, currency)}" : (c.Balance < 0 ? $"Credit {PosFormat.Money(-c.Balance, currency)}" : "Settled"),
                                    c.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
                                    c.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText)
                                .VCenter().GridColumn(1)
                            }.Rows("Auto").Columns("*,Auto"),
                            () => onOpenCustomer(c),
                            padding: new Thickness(14, 12)
                        )
                    ).ToArray()
                }.Spacing(8),

            PosUi.PaginationBar(page, pageSize, dir?.Listing.Pagination.Total ?? 0, setPage, setPageSize, [15, 20, 40], isCompact)
        }.Spacing(10);
    }

    private static VisualNode RenderSuppliersSection(
        PagedResult<SupplierRow>? suppliers,
        string currency,
        bool isCompact,
        string search,
        Action<string> setSearch,
        string balanceFilter,
        Action<string> setBalanceFilter,
        string sort,
        Action<string> setSort,
        int page,
        Action<int> setPage,
        int pageSize,
        Action<int> setPageSize,
        Action onCreateNew,
        Action<SupplierRow> onOpenSupplier)
    {
        return new MauiReactor.VStack
        {
            isCompact
                ? (VisualNode)new MauiReactor.VStack
                {
                    PosUi.SearchInput(search, setSearch, "Search supplier name or phone…"),
                    PosUi.PrimaryButton("+ New Supplier", onCreateNew, bg: PosColors.Success)
                }.Spacing(8)
                : new MauiReactor.Grid
                {
                    PosUi.SearchInput(search, setSearch, "Search supplier name or phone…").GridColumn(0).Margin(0, 0, 8, 0),
                    PosUi.PrimaryButton("+ New Supplier", onCreateNew, bg: PosColors.Success).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),

            new MauiReactor.ScrollView(
                new MauiReactor.HStack
                {
                    new[]
                    {
                        ("all", "All Suppliers", PosColors.Primary),
                        ("due", "Payable Due", PosColors.Warning),
                        ("credit", "Advance", PosColors.Info),
                        ("settled", "Settled", PosColors.Success)
                    }.Select<(string, string, Color), VisualNode>(f => PosUi.ChipButton(f.Item2, balanceFilter == f.Item1, () => setBalanceFilter(f.Item1), f.Item3))
                    .Concat([
                        new MauiReactor.BoxView().WidthRequest(1).HeightRequest(20).Color(PosColors.BorderStrong).Margin(2, 0),
                        PosUi.ChipButton("Name A–Z", sort == "name", () => setSort("name")),
                        PosUi.ChipButton("Highest Payable", sort == "balance-desc", () => setSort("balance-desc")),
                        PosUi.ChipButton("Lowest Bal", sort == "balance", () => setSort("balance")),
                        PosUi.ChipButton("Newest", sort == "id-desc", () => setSort("id-desc"))
                    ]).ToArray()
                }.Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal),

            suppliers is null || suppliers.Items.Count == 0
                ? PosUi.EmptyCard("No suppliers found", "Add a supplier or adjust your balance/search filters.")
                : new MauiReactor.VStack
                {
                    suppliers.Items.Select(s =>
                        PosUi.ClickableCard(
                            new MauiReactor.Grid
                            {
                                new MauiReactor.VStack
                                {
                                    new MauiReactor.Label(s.Name)
                                        .FontSize(14)
                                        .FontAttributes(FontAttributes.Bold)
                                        .TextColor(PosColors.TextPrimary),
                                    new MauiReactor.Label($"{(string.IsNullOrWhiteSpace(s.Phone) ? "No phone" : s.Phone)} · Stock val: {PosFormat.Money(s.StockValue, currency)}")
                                        .FontSize(12)
                                        .TextColor(PosColors.TextSecondary)
                                }.Spacing(2).GridColumn(0),
                                PosUi.Pill(
                                    s.Balance > 0 ? $"Payable {PosFormat.Money(s.Balance, currency)}" : (s.Balance < 0 ? $"Advance {PosFormat.Money(-s.Balance, currency)}" : "Settled"),
                                    s.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
                                    s.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText)
                                .VCenter().GridColumn(1)
                            }.Rows("Auto").Columns("*,Auto"),
                            () => onOpenSupplier(s),
                            padding: new Thickness(14, 12)
                        )
                    ).ToArray()
                }.Spacing(8),

            PosUi.PaginationBar(page, pageSize, suppliers?.Pagination.Total ?? 0, setPage, setPageSize, [15, 20, 40], isCompact)
        }.Spacing(10);
    }

    private static VisualNode RenderBillDetailModal(
        ReportRow? preview,
        SaleBill? bill,
        bool loading,
        string currency,
        bool busy,
        string voidReason,
        Action<string> setVoidReason,
        Action onVoid,
        Action onClose)
    {
        if (loading || bill is null)
        {
            return new MauiReactor.VStack
            {
                preview is not null
                    ? new MauiReactor.Label($"{preview.Party} · {preview.At.LocalDateTime:dd MMM yyyy HH:mm} · {PosFormat.Money(preview.Total, currency)}")
                        .FontSize(13)
                        .TextColor(PosColors.TextSecondary)
                    : new MauiReactor.BoxView().HeightRequest(0),
                loading ? PosUi.LoadingBox("Loading invoice details…") : PosUi.EmptyCard("Invoice unavailable", "Could not load invoice details.")
            }.Spacing(10);
        }

        return new MauiReactor.VStack
        {
            new MauiReactor.HStack
            {
                PosUi.Pill(
                    bill.IsVoided ? "VOIDED" : "COMPLETED",
                    bill.IsVoided ? PosColors.DangerSoft : PosColors.SuccessSoft,
                    bill.IsVoided ? PosColors.DangerText : PosColors.SuccessText),
                new MauiReactor.Label($"{bill.Location} · {bill.Cashier} · {bill.At.LocalDateTime:dd MMM yyyy HH:mm}")
                    .FontSize(12)
                    .TextColor(PosColors.TextSecondary)
                    .VCenter()
            }.Spacing(10),

            new MauiReactor.VStack
            {
                bill.Lines.Select(l =>
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label(l.Name).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label($"{l.Quantity:0.##} {l.Unit} × {PosFormat.Money(l.UnitPrice, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                        }.GridColumn(0),
                        new MauiReactor.Label(PosFormat.Money(l.Total, currency)).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter().GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto")
                ).ToArray()
            }.Spacing(8),

            new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

            new MauiReactor.Grid
            {
                new MauiReactor.Label("Total / Paid").FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                new MauiReactor.Label($"{PosFormat.Money(bill.Total, currency)} / {PosFormat.Money(bill.Paid, currency)}")
                    .FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"),

            bill.CanVoid
                ? new MauiReactor.VStack
                {
                    PosUi.InputField("Void Reason", voidReason, setVoidReason, "Reason for voiding this sale"),
                    PosUi.PrimaryButton(busy ? "Voiding…" : "Void Sale", onVoid, !busy, PosColors.Danger)
                }.Spacing(8)
                : new MauiReactor.BoxView().HeightRequest(0),

            PosUi.SecondaryButton("Close", onClose).HEnd()
        }.Spacing(10);
    }

    private static VisualNode RenderCustomerModal(
        CustomerRow? preview,
        CustomerAccount? account,
        bool loading,
        string currency,
        bool busy,
        string payAmount,
        Action<string> setPayAmount,
        PaymentMethod payMethod,
        Action<PaymentMethod> setPayMethod,
        string payNotes,
        Action<string> setPayNotes,
        Action onCollectPayment,
        Action onClose)
    {
        var customer = account?.Customer ?? preview;
        return new MauiReactor.VStack
        {
            customer is not null
                ? new MauiReactor.Label($"{customer.Phone ?? "No phone"} · Current Balance: {PosFormat.Money(customer.Balance, currency)}")
                    .FontSize(13)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextSecondary)
                : new MauiReactor.BoxView().HeightRequest(0),

            new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

            PosUi.Card(
                new MauiReactor.VStack
                {
                    new MauiReactor.Label("Collect Payment / Advance")
                        .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.ScrollView(
                        new MauiReactor.HStack
                        {
                            new[] { PaymentMethod.Cash, PaymentMethod.Card, PaymentMethod.MobileWallet, PaymentMethod.BankTransfer }
                                .Select(m => PosUi.ChipButton(PosFormat.PaymentMethodLabel(m), payMethod == m, () => setPayMethod(m))).ToArray()
                        }.Spacing(6)
                    ).Orientation(ScrollOrientation.Horizontal),
                    new MauiReactor.Grid
                    {
                        PosUi.InputField("Amount", payAmount, setPayAmount, "0.00", keyboard: Keyboard.Numeric)
                            .GridColumn(0).Margin(0, 0, 6, 0),
                        PosUi.InputField("Notes", payNotes, setPayNotes, "Receipt or reference")
                            .GridColumn(1).Margin(6, 0, 0, 0)
                    }.Rows("Auto").Columns("*,*"),
                    PosUi.PrimaryButton(busy ? "Recording…" : "Record Payment", onCollectPayment, !busy, PosColors.Success).HStart()
                }.Spacing(8),
                padding: new Thickness(12),
                background: PosColors.Background),

            loading
                ? PosUi.LoadingBox("Loading customer balance history…")
                : account is null || account.History.Count == 0
                    ? new MauiReactor.Label("No balance entries recorded.").FontSize(13).TextColor(PosColors.TextMuted)
                    : new MauiReactor.VStack
                    {
                        new MauiReactor.Label("Balance Ledger").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary),
                        new MauiReactor.VStack
                        {
                            account.History.Take(15).Select(h =>
                                new MauiReactor.Grid
                                {
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label(h.Type).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                                        new MauiReactor.Label($"{h.At.LocalDateTime:dd MMM yyyy HH:mm}{(h.Notes is not null ? $" · {h.Notes}" : "")}")
                                            .FontSize(11).TextColor(PosColors.TextMuted)
                                    }.GridColumn(0),
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label(PosFormat.Money(h.Amount, currency)).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).HEnd(),
                                        new MauiReactor.Label($"Bal: {PosFormat.Money(h.BalanceAfter, currency)}").FontSize(11).TextColor(PosColors.TextSecondary).HEnd()
                                    }.VCenter().GridColumn(1)
                                }.Rows("Auto").Columns("*,Auto")
                            ).ToArray()
                        }.Spacing(8)
                    }.Spacing(8),

            PosUi.SecondaryButton("Close", onClose).HEnd()
        }.Spacing(10);
    }

    private static VisualNode RenderSupplierModal(
        SupplierRow? preview,
        SupplierDetail? detail,
        bool loading,
        string currency,
        bool busy,
        string payAmount,
        Action<string> setPayAmount,
        PaymentMethod payMethod,
        Action<PaymentMethod> setPayMethod,
        string payNotes,
        Action<string> setPayNotes,
        Action onPaySupplier,
        Action onClose)
    {
        var sup = detail?.Supplier ?? preview;
        return new MauiReactor.VStack
        {
            sup is not null
                ? new MauiReactor.Label($"{sup.Phone ?? "No phone"} · Current Payable: {PosFormat.Money(sup.Balance, currency)} · Stock Value: {PosFormat.Money(sup.StockValue, currency)}")
                    .FontSize(13)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextSecondary)
                : new MauiReactor.BoxView().HeightRequest(0),

            new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

            PosUi.Card(
                new MauiReactor.VStack
                {
                    new MauiReactor.Label("Pay Supplier Balance")
                        .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.ScrollView(
                        new MauiReactor.HStack
                        {
                            new[] { PaymentMethod.Cash, PaymentMethod.BankTransfer, PaymentMethod.Card, PaymentMethod.MobileWallet }
                                .Select(m => PosUi.ChipButton(PosFormat.PaymentMethodLabel(m), payMethod == m, () => setPayMethod(m))).ToArray()
                        }.Spacing(6)
                    ).Orientation(ScrollOrientation.Horizontal),
                    new MauiReactor.Grid
                    {
                        PosUi.InputField("Amount", payAmount, setPayAmount, "0.00", keyboard: Keyboard.Numeric)
                            .GridColumn(0).Margin(0, 0, 6, 0),
                        PosUi.InputField("Notes", payNotes, setPayNotes, "Payment reference")
                            .GridColumn(1).Margin(6, 0, 0, 0)
                    }.Rows("Auto").Columns("*,*"),
                    PosUi.PrimaryButton(busy ? "Paying…" : "Pay Supplier", onPaySupplier, !busy, PosColors.Success).HStart()
                }.Spacing(8),
                padding: new Thickness(12),
                background: PosColors.Background),

            loading
                ? PosUi.LoadingBox("Loading supplier balance ledger…")
                : detail is null || detail.Entries.Count == 0
                    ? new MauiReactor.Label("No ledger entries recorded.").FontSize(13).TextColor(PosColors.TextMuted)
                    : new MauiReactor.VStack
                    {
                        new MauiReactor.Label("Supplier Ledger").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary),
                        new MauiReactor.VStack
                        {
                            detail.Entries.Take(15).Select(h =>
                                new MauiReactor.Grid
                                {
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label(h.Type).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                                        new MauiReactor.Label($"{h.At.LocalDateTime:dd MMM yyyy HH:mm}{(h.Notes is not null ? $" · {h.Notes}" : "")}")
                                            .FontSize(11).TextColor(PosColors.TextMuted)
                                    }.GridColumn(0),
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label(PosFormat.Money(h.Amount, currency)).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).HEnd(),
                                        new MauiReactor.Label($"Bal: {PosFormat.Money(h.BalanceAfter, currency)}").FontSize(11).TextColor(PosColors.TextSecondary).HEnd()
                                    }.VCenter().GridColumn(1)
                                }.Rows("Auto").Columns("*,Auto")
                            ).ToArray()
                        }.Spacing(8)
                    }.Spacing(8),

            PosUi.SecondaryButton("Close", onClose).HEnd()
        }.Spacing(10);
    }
}
