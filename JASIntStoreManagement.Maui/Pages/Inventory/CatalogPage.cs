using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.DataGrid;
using Shiny.Maui.Controls.Toast;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class CatalogPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Inject] private readonly ReceiptPrintService _printService;
    [Inject] private readonly IToaster _toaster;
    [Inject] private readonly IProgressLineService _progress;
    [Param] private readonly IParameter<PosAppSession> _session;

    [Prop] private AuthUserResponse? _user;
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading catalog…"), "Catalog & Intel", _isCompact);
        }

        var api = _api;
        var realtime = _realtime;
        var printService = _printService;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;
        var canManage = user.HasPolicy(PosPolicies.ManageInventory);
        var canAdjust = user.HasPolicy(PosPolicies.ManageStockAdjustment);

        var (catalogTab, setCatalogTab) = UseState("products");
        var (viewMode, setViewMode) = UseState(isCompact ? "cards" : "grid");
        var (items, setItems) = UseState<IReadOnlyList<ItemRow>>([]);
        var (totalCount, setTotalCount) = UseState(0);
        var (locations, setLocations) = UseState<IReadOnlyList<Lookup>>([]);
        var (categories, setCategories) = UseState<IReadOnlyList<Lookup>>([]);
        var (suppliers, setSuppliers) = UseState<IReadOnlyList<Lookup>>([]);

        var (selectedLocationId, setSelectedLocationId) = UseState<int?>(null);
        var (selectedCategoryId, setSelectedCategoryId) = UseState<int?>(null);
        var (selectedSupplierId, setSelectedSupplierId) = UseState<int?>(null);
        var (selectedSupplierLabel, setSelectedSupplierLabel) = UseState<string?>(null);
        var (stockFilter, setStockFilter) = UseState("all");
        var (sortBy, setSortBy) = UseState("name");
        var (pageSize, setPageSize) = UseState(15);

        var (search, setSearch) = UseState("");
        var (page, setPage) = UseState(1);
        var (reloadTick, refresh) = Hooks.UseRealtimeRefresh(realtime, catalog: true, stock: true);
        Action<int> setReloadTick = _ => refresh();

        var (loading, setLoading) = UseState(true);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (pickerMode, setPickerMode) = UseState<string?>(null);

        // Instant-open Item Detail + Edit + Quick Stock Adjust Modal state
        var (detailModalOpen, setDetailModalOpen) = UseState(false);
        var (detailLoading, setDetailLoading) = UseState(false);
        var (detailPreview, setDetailPreview) = UseState<ItemRow?>(null);
        var (detail, setDetail) = UseState<ItemDetail?>(null);
        var (detailMode, setDetailMode) = UseState("view");
        var (editName, setEditName) = UseState("");
        var (editBarcode, setEditBarcode) = UseState("");
        var (editPrice, setEditPrice) = UseState("");
        var (editCost, setEditCost) = UseState("");
        var (editReorder, setEditReorder) = UseState("");
        var (editDescription, setEditDescription) = UseState("");
        var (editCategoryId, setEditCategoryId) = UseState(0);
        var (editSupplierId, setEditSupplierId) = UseState(0);
        var (editSupplierLabel, setEditSupplierLabel) = UseState("");
        var (savingEdit, setSavingEdit) = UseState(false);

        // Stock Adjustment state inside Detail Modal
        var (adjustLocationId, setAdjustLocationId) = UseState(0);
        var (adjustQtyText, setAdjustQtyText) = UseState("");
        var (adjustReason, setAdjustReason) = UseState(StockAdjustmentReason.OpeningOrFound);
        var (adjustNotes, setAdjustNotes) = UseState("");
        var (savingAdjust, setSavingAdjust) = UseState(false);

        // Create Item Modal state
        var (showCreateModal, setShowCreateModal) = UseState(false);
        var (newName, setNewName) = UseState("");
        var (newBarcode, setNewBarcode) = UseState("");
        var (newUnit, setNewUnit) = UseState("piece");
        var (newPrice, setNewPrice) = UseState("");
        var (newCost, setNewCost) = UseState("");
        var (newReorder, setNewReorder) = UseState("5");
        var (newDescription, setNewDescription) = UseState("");
        var (newAllowFraction, setNewAllowFraction) = UseState(false);
        var (newIsNonStocked, setNewIsNonStocked) = UseState(false);
        var (newCategoryId, setNewCategoryId) = UseState(0);
        var (newSupplierId, setNewSupplierId) = UseState(0);
        var (newSupplierLabel, setNewSupplierLabel) = UseState("");
        var (saving, setSaving) = UseState(false);

        // Categories, Attributes, Bulk Edit, Intelligence & Valuation state
        var (newCategoryName, setNewCategoryName) = UseState("");
        var (attributes, setAttributes) = UseState<IReadOnlyList<ProductAttributeDefinitionOption>>([]);
        var (newAttrName, setNewAttrName) = UseState("");
        var (selectedIds, setSelectedIds) = UseState<HashSet<int>>([]);
        var (bulkCatId, setBulkCatId) = UseState<int?>(null);
        var (bulkSupId, setBulkSupId) = UseState<int?>(null);
        var (intelData, setIntelData) = UseState<StockIntelligenceReportData?>(null);
        var (valData, setValData) = UseState<InventoryValueReport?>(null);
        var (extraLoading, setExtraLoading) = UseState(false);
        var (labelSize, setLabelSize) = UseState("40x25");
        var (labelCopies, setLabelCopies) = UseState("1");
        var (printingLabels, setPrintingLabels) = UseState(false);
        var (importJobs, setImportJobs) = UseState<IReadOnlyList<ImportStatus>>([]);
        var (importFileName, setImportFileName) = UseState("products.json");
        var (importJson, setImportJson) = UseState("");
        var (importNotes, setImportNotes) = UseState("");
        var (showMobileFilters, setShowMobileFilters) = UseState(false);

        UseEffect(() =>
        {
            if (catalogTab == "attributes")
            {
                var cts = new CancellationTokenSource();
                _ = LoadAttributesAsync(api, setAttributes, setError, cts.Token);
                return () => cts.Cancel();
            }
            if (catalogTab == "intelligence")
            {
                var cts = new CancellationTokenSource();
                _ = LoadIntelligenceAsync(api, selectedLocationId, setIntelData, setExtraLoading, setError, cts.Token);
                return () => cts.Cancel();
            }
            if (catalogTab == "valuation")
            {
                var cts = new CancellationTokenSource();
                _ = LoadValuationAsync(api, selectedLocationId, selectedSupplierId, selectedCategoryId, search, page, setValData, setExtraLoading, setError, cts.Token);
                return () => cts.Cancel();
            }
            if (catalogTab == "import")
            {
                var cts = new CancellationTokenSource();
                _ = LoadImportsAsync(api, setImportJobs, setExtraLoading, setError, cts.Token);
                return () => cts.Cancel();
            }
            return () => { };
        }, catalogTab, selectedLocationId, selectedSupplierId, selectedCategoryId, search, page, reloadTick);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadFiltersAsync(
                api, newCategoryId, newSupplierId, adjustLocationId,
                setLocations, setCategories, setSuppliers,
                setNewCategoryId, setNewSupplierId, setNewSupplierLabel, setAdjustLocationId,
                cts.Token);
            return () => cts.Cancel();
        }, []);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadItemsAsync(
                api, search, selectedLocationId, selectedCategoryId, selectedSupplierId,
                stockFilter, sortBy, page, pageSize,
                setItems, setTotalCount, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, search, selectedLocationId, selectedCategoryId, selectedSupplierId, stockFilter, sortBy, page, pageSize, reloadTick);

        var selectedLocName = selectedLocationId is null
            ? "All Locations"
            : locations.FirstOrDefault(l => l.Id == selectedLocationId)?.Name ?? "Selected Location";
        var selectedCatName = selectedCategoryId is null
            ? "All Categories"
            : categories.FirstOrDefault(c => c.Id == selectedCategoryId)?.Name ?? "Selected Category";
        var selectedSupName = selectedSupplierId is null
            ? "All Suppliers"
            : selectedSupplierLabel ?? suppliers.FirstOrDefault(s => s.Id == selectedSupplierId)?.Name ?? "Selected Supplier";

        var activeFilterCount = (selectedLocationId is not null ? 1 : 0)
            + (selectedCategoryId is not null ? 1 : 0)
            + (selectedSupplierId is not null ? 1 : 0)
            + (stockFilter != "all" ? 1 : 0)
            + (sortBy != "name" ? 1 : 0);
        var hasActiveFilters = !string.IsNullOrWhiteSpace(search) || activeFilterCount > 0;

        var createCategoryName = categories.FirstOrDefault(c => c.Id == newCategoryId)?.Name ?? "Select category";
        var createSupplierName = string.IsNullOrWhiteSpace(newSupplierLabel)
            ? (suppliers.FirstOrDefault(s => s.Id == newSupplierId)?.Name ?? "Select supplier")
            : newSupplierLabel;
        var editCategoryName = categories.FirstOrDefault(c => c.Id == editCategoryId)?.Name ?? "Select category";
        var editSupplierName = string.IsNullOrWhiteSpace(editSupplierLabel)
            ? (suppliers.FirstOrDefault(s => s.Id == editSupplierId)?.Name ?? "Select supplier")
            : editSupplierLabel;
        var adjustLocationName = locations.FirstOrDefault(l => l.Id == adjustLocationId)?.Name ?? "Select location";

        var padH = isCompact ? 10 : 20;
        var tabStrip = ScrollView(
            HStack(
                PosUi.ChipButton("Products", catalogTab == "products", () => setCatalogTab("products")),
                PosUi.ChipButton("Categories", catalogTab == "categories", () => setCatalogTab("categories")),
                canManage ? PosUi.ChipButton("Attributes", catalogTab == "attributes", () => setCatalogTab("attributes")) : BoxView().WidthRequest(0),
                canManage ? PosUi.ChipButton($"Bulk & Labels ({selectedIds.Count})", catalogTab == "bulk", () => setCatalogTab("bulk")) : BoxView().WidthRequest(0),
                canManage ? PosUi.ChipButton("JSON Import", catalogTab == "import", () => setCatalogTab("import")) : BoxView().WidthRequest(0),
                PosUi.ChipButton("Stock Intelligence", catalogTab == "intelligence", () => setCatalogTab("intelligence")),
                PosUi.ChipButton("Valuation", catalogTab == "valuation", () => setCatalogTab("valuation"))
            ).Spacing(6).Padding(0, 2)
        ).Orientation(ScrollOrientation.Horizontal);

        var headerTitle = isCompact
            ? VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label($"Catalog · {totalCount}")
                            .FontSize(18)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary),
                        Label($"{selectedLocName} · {SortLabel(sortBy)}")
                            .FontSize(11)
                            .TextColor(PosColors.TextMuted)
                            .LineBreakMode(LineBreakMode.TailTruncation)
                    ).Spacing(1).VCenter().GridColumn(0),
                    HStack(
                        PosUi.SecondaryButton("↻", () => setReloadTick(reloadTick + 1), !loading),
                        canManage
                            ? PosUi.PrimaryButton("+ New", () => setShowCreateModal(true))
                            : BoxView().WidthRequest(0)
                    ).Spacing(6).VCenter().GridColumn(1)
                ),
                tabStrip
              ).Spacing(6)
            : VStack(
                Label("Inventory Catalog")
                    .FontSize(22)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextPrimary),
                Label($"{totalCount} {(totalCount == 1 ? "product" : "products")} · {selectedLocName} · sorted by {SortLabel(sortBy)}")
                    .FontSize(12)
                    .TextColor(PosColors.TextSecondary)
                    .LineBreakMode(LineBreakMode.TailTruncation),
                tabStrip
              ).Spacing(2);
        var headerActions = HStack(
            PosUi.SecondaryButton("Refresh", () => setReloadTick(reloadTick + 1), !loading),
            canManage
                ? PosUi.PrimaryButton("+ New Item", () => setShowCreateModal(true))
                : BoxView().WidthRequest(0)
        ).Spacing(8);

        var showExpandedFilters = !isCompact || showMobileFilters;

        return PosUi.HostPage(Grid("*", "*",
            Grid("Auto,Auto,Auto,Auto,Auto,*,Auto", "*",
                (isCompact
                    ? (VisualNode)headerTitle.GridRow(0).Margin(padH, 6, padH, 4)
                    : Grid("Auto", "*,Auto",
                        headerTitle.GridColumn(0),
                        headerActions.GridColumn(1)
                      ).GridRow(0).Margin(padH, 18, padH, 10)),

                (error is not null || notice is not null)
                    ? (VisualNode)VStack(
                        error is not null ? PosUi.Banner(error, isError: true, () => setError(null)) : BoxView().HeightRequest(0),
                        notice is not null ? PosUi.Banner(notice, isError: false, () => setNotice(null)) : BoxView().HeightRequest(0)
                      ).Spacing(6).GridRow(1).Margin(padH, 0, padH, 6)
                    : BoxView().HeightRequest(0).GridRow(1),

                VStack(
                    Grid("Auto", isCompact ? "*,Auto,Auto" : "*,Auto",
                        PosUi.SearchInput(search, v => { setSearch(v); setPage(1); },
                            isCompact ? "Search name, barcode, ID…" : "Search item name, barcode, category, supplier, or ID…").GridColumn(0),

                        isCompact
                            ? PosUi.ChipButton(
                                    activeFilterCount > 0
                                        ? $"Filters ({activeFilterCount}) {(showMobileFilters ? "▴" : "▾")}"
                                        : $"Filters {(showMobileFilters ? "▴" : "▾")}",
                                    showMobileFilters || activeFilterCount > 0,
                                    () => setShowMobileFilters(!showMobileFilters))
                                .VCenter()
                                .Margin(6, 0, 0, 0)
                                .GridColumn(1)
                            : BoxView().WidthRequest(0),

                        hasActiveFilters
                            ? PosUi.SecondaryButton("Reset", () => ClearAllFilters(
                                setSearch, setSelectedLocationId, setSelectedCategoryId,
                                setSelectedSupplierId, setSelectedSupplierLabel, setStockFilter, setSortBy, setPage))
                                .GridColumn(isCompact ? 2 : 1).Margin(6, 0, 0, 0)
                            : BoxView().WidthRequest(0).GridColumn(isCompact ? 2 : 1)
                    ),

                    showExpandedFilters
                        ? (isCompact
                            ? VStack(
                                Grid("Auto", "*,*",
                                    PosUi.SelectorField(
                                        "Location",
                                        selectedLocName,
                                        null,
                                        () => setPickerMode("filter-location"),
                                        selectedLocationId is not null ? () => { setSelectedLocationId(null); setPage(1); } : null,
                                        selectedLocationId is not null)
                                        .GridColumn(0).Margin(0, 0, 4, 0),

                                    PosUi.SelectorField(
                                        "Category",
                                        selectedCatName,
                                        null,
                                        () => setPickerMode("filter-category"),
                                        selectedCategoryId is not null ? () => { setSelectedCategoryId(null); setPage(1); } : null,
                                        selectedCategoryId is not null)
                                        .GridColumn(1).Margin(4, 0, 0, 0)
                                ),
                                PosUi.SelectorField(
                                    "Supplier",
                                    selectedSupName,
                                    null,
                                    () => setPickerMode("filter-supplier"),
                                    selectedSupplierId is not null ? () => { setSelectedSupplierId(null); setSelectedSupplierLabel(null); setPage(1); } : null,
                                    selectedSupplierId is not null)
                              ).Spacing(6)
                            : Grid("Auto", "*,*,*",
                                PosUi.SelectorField(
                                    "Location",
                                    selectedLocName,
                                    null,
                                    () => setPickerMode("filter-location"),
                                    selectedLocationId is not null ? () => { setSelectedLocationId(null); setPage(1); } : null,
                                    selectedLocationId is not null)
                                    .GridColumn(0).Margin(0, 0, 5, 0),

                                PosUi.SelectorField(
                                    "Category",
                                    selectedCatName,
                                    null,
                                    () => setPickerMode("filter-category"),
                                    selectedCategoryId is not null ? () => { setSelectedCategoryId(null); setPage(1); } : null,
                                    selectedCategoryId is not null)
                                    .GridColumn(1).Margin(3, 0, 3, 0),

                                PosUi.SelectorField(
                                    "Supplier",
                                    selectedSupName,
                                    null,
                                    () => setPickerMode("filter-supplier"),
                                    selectedSupplierId is not null ? () => { setSelectedSupplierId(null); setSelectedSupplierLabel(null); setPage(1); } : null,
                                    selectedSupplierId is not null)
                                    .GridColumn(2).Margin(5, 0, 0, 0)
                            ))
                        : BoxView().HeightRequest(0)
                ).Spacing(6).GridRow(2).Margin(padH, 0, padH, isCompact ? 4 : 8),

                showExpandedFilters
                    ? ScrollView(
                        HStack(
                            new[]
                            {
                                ("all", "All Stock", PosColors.Primary),
                                ("in-stock", "In Stock", PosColors.Success),
                                ("low-stock", "Low Stock", PosColors.Warning),
                                ("out-of-stock", "Out of Stock", PosColors.Danger),
                                ("non-stocked", "Services", PosColors.Info)
                            }.Select(f => PosUi.ChipButton(f.Item2, stockFilter == f.Item1, () =>
                            {
                                setStockFilter(f.Item1);
                                setPage(1);
                            }, f.Item3)).ToArray()
                        ).Spacing(6).Padding(0, 2)
                      ).Orientation(ScrollOrientation.Horizontal).GridRow(3).Margin(padH, 0, padH, 6)
                    : BoxView().HeightRequest(0).GridRow(3),

                showExpandedFilters
                    ? ScrollView(
                        HStack(
                            new[]
                            {
                                ("name", "Name A–Z"),
                                ("name-desc", "Name Z–A"),
                                ("price", "Price ↑"),
                                ("price-desc", "Price ↓"),
                                ("quantity", "Stock ↑"),
                                ("quantity-desc", "Stock ↓"),
                                ("id-desc", "Newest")
                            }.Select(s => PosUi.ChipButton(s.Item2, sortBy == s.Item1, () =>
                            {
                                setSortBy(s.Item1);
                                setPage(1);
                            }))
                            .Prepend(PosUi.ChipButton(viewMode == "grid" ? "View: DataGrid" : "View: Cards", viewMode == "grid", () =>
                                setViewMode(viewMode == "grid" ? "cards" : "grid"), PosColors.Info))
                            .ToArray()
                        ).Spacing(6).Padding(0, 2)
                      ).Orientation(ScrollOrientation.Horizontal).GridRow(4).Margin(padH, 0, padH, 6)
                    : BoxView().HeightRequest(0).GridRow(4),

                catalogTab == "products"
                    ? (loading && items.Count == 0
                        ? VStack(PosUi.LoadingBox("Loading catalog items…")).VCenter().Margin(padH, 0).GridRow(5)
                        : items.Count == 0
                            ? PosUi.EmptyCard("No matching items", "Try clearing filters or selecting All Locations.").VStart().Margin(padH, 0).GridRow(5)
                            : viewMode == "grid"
                                ? PosShinyWidgets.DataGrid<ItemRow>(
                                    items,
                                    () =>
                                    [
                                        new DataGridColumn { Title = "Product", Width = new GridLength(2.0, GridUnitType.Star), Sortable = true, ValueGetter = o => ((ItemRow)o).Name },
                                        new DataGridColumn { Title = "SKU / Barcode", Width = new GridLength(1.1, GridUnitType.Star), Sortable = true, ValueGetter = o => { var r = (ItemRow)o; return string.IsNullOrWhiteSpace(r.Barcode) ? $"#{r.Id}" : r.Barcode; } },
                                        new DataGridColumn { Title = "Category", Width = new GridLength(1.0, GridUnitType.Star), Sortable = true, ValueGetter = o => ((ItemRow)o).Category ?? "—" },
                                        new DataGridColumn { Title = "Price", Width = new GridLength(1.0, GridUnitType.Star), Sortable = true, Alignment = DataGridCellAlignment.End, ValueGetter = o => ((ItemRow)o).Price, TextFormatter = v => v is decimal d ? PosFormat.Money(d, currency) : "" },
                                        new DataGridColumn
                                        {
                                            Title = "Stock",
                                            Width = new GridLength(0.9, GridUnitType.Star),
                                            Sortable = true,
                                            Alignment = DataGridCellAlignment.End,
                                            ValueGetter = o => { var r = (ItemRow)o; return r.IsNonStocked ? (object)"Service" : r.Stock; },
                                            CellStyle = o =>
                                            {
                                                if (o is not ItemRow r || r.IsNonStocked) return new DataGridCellStyle { TextColor = PosColors.InfoText };
                                                if (r.Stock <= 0) return new DataGridCellStyle { TextColor = PosColors.DangerText, FontAttributes = FontAttributes.Bold };
                                                if (r.ReorderLevel > 0 && r.Stock <= r.ReorderLevel) return new DataGridCellStyle { TextColor = PosColors.WarningText, FontAttributes = FontAttributes.Bold };
                                                return new DataGridCellStyle { TextColor = PosColors.SuccessText };
                                            }
                                        }
                                    ],
                                    onRowSelected: item => _ = OpenDetailAsync(
                                        api, item, selectedLocationId, locations, adjustLocationId,
                                        setDetailPreview, setDetail, setDetailMode, setDetailLoading, setDetailModalOpen,
                                        setEditName, setEditBarcode, setEditPrice, setEditCost, setEditReorder, setEditDescription,
                                        setEditCategoryId, setEditSupplierId, setEditSupplierLabel,
                                        setAdjustLocationId, setAdjustQtyText, setAdjustNotes, setError),
                                    isCompact: isCompact,
                                    emptyText: "No matching items",
                                    key: $"catalog-dg-{isCompact}")
                                    .Margin(padH, 0, padH, 4)
                                    .GridRow(5)
                                : CollectionView()
                                    .ItemSizingStrategy(ItemSizingStrategy.MeasureFirstItem)
                                    .ItemsSource(items, item => RenderItemRow(item, currency, isCompact, () =>
                                        _ = OpenDetailAsync(
                                            api, item, selectedLocationId, locations, adjustLocationId,
                                            setDetailPreview, setDetail, setDetailMode, setDetailLoading, setDetailModalOpen,
                                            setEditName, setEditBarcode, setEditPrice, setEditCost, setEditReorder, setEditDescription,
                                            setEditCategoryId, setEditSupplierId, setEditSupplierLabel,
                                            setAdjustLocationId, setAdjustQtyText, setAdjustNotes, setError)))
                                    .ItemsLayout(new MauiReactor.VerticalLinearItemsLayout().ItemSpacing(6))
                                    .Margin(padH, 0, padH, 4)
                                    .GridRow(5))
                    : ScrollView(
                        catalogTab switch
                        {
                            "categories" => RenderCategoriesTab(categories, newCategoryName, canManage, setNewCategoryName,
                                () => _ = CreateCategoryAsync(api, newCategoryName, setNewCategoryName, setCategories, setError, setNotice)),
                            "attributes" => RenderAttributesTab(attributes, newAttrName, canManage, setNewAttrName,
                                () => _ = CreateAttributeAsync(api, newAttrName, setNewAttrName, setAttributes, setError, setNotice)),
                            "bulk" => RenderBulkEditTab(items, selectedIds, categories, suppliers, bulkCatId, bulkSupId,
                                labelSize, labelCopies, printingLabels,
                                id =>
                                {
                                    var next = new HashSet<int>(selectedIds);
                                    if (!next.Add(id)) next.Remove(id);
                                    setSelectedIds(next);
                                },
                                () => setSelectedIds(items.Select(i => i.Id).ToHashSet()),
                                () => setSelectedIds([]),
                                setBulkCatId, setBulkSupId, setLabelSize, setLabelCopies,
                                () => _ = ApplyBulkEditAsync(api, selectedIds, bulkCatId, bulkSupId, setSelectedIds, setReloadTick, reloadTick, setError, setNotice),
                                action => _ = PrintBarcodeLabelsAsync(printService, selectedIds, labelCopies, labelSize, action, setPrintingLabels, setError, setNotice)),
                            "import" => RenderImportTab(importJobs, importFileName, importJson, importNotes, extraLoading,
                                setImportFileName, setImportJson, setImportNotes,
                                () => _ = PickImportFileAsync(setImportFileName, setImportJson, setError),
                                () => _ = EnqueueImportAsync(api, importFileName, importJson, importNotes, setImportJson, setImportNotes, setImportJobs, setExtraLoading, setError, setNotice),
                                () => _ = LoadImportsAsync(api, setImportJobs, setExtraLoading, setError, CancellationToken.None)),
                            "intelligence" => RenderIntelligenceTab(intelData, extraLoading, currency,
                                () => _ = LoadIntelligenceAsync(api, selectedLocationId, setIntelData, setExtraLoading, setError, CancellationToken.None, true)),
                            _ => RenderValuationTab(valData, extraLoading, currency)
                        }
                    ).GridRow(5).Margin(padH, 0, padH, 0),

                PosUi.PaginationBar(
                    page,
                    pageSize,
                    totalCount,
                    setPage,
                    newSize => { setPageSize(newSize); setPage(1); },
                    [15, 30, 50],
                    isCompact)
                    .GridRow(6).Margin(padH, 4, padH, isCompact ? 6 : 14)
            ),

            detailModalOpen
                ? PosUi.ModalOverlay(
                    RenderDetailModal(
                        detailPreview, detail, detailLoading, currency, canManage, canAdjust,
                        detailMode, setDetailMode,
                        editName, setEditName, editBarcode, setEditBarcode,
                        editPrice, setEditPrice, editCost, setEditCost,
                        editReorder, setEditReorder, editDescription, setEditDescription,
                        editCategoryName, editSupplierName,
                        () => setPickerMode("edit-category"), () => setPickerMode("edit-supplier"),
                        savingEdit,
                        () => _ = SaveItemEditAsync(
                            api, _toaster, _progress, detail, selectedLocationId, reloadTick, savingEdit,
                            editName, editBarcode, editPrice, editCost, editReorder, editDescription,
                            editCategoryId, editSupplierId,
                            setSavingEdit, setError, setDetail, setDetailPreview, setDetailMode, setNotice, setReloadTick),
                        adjustLocationName, () => setPickerMode("adjust-location"),
                        adjustQtyText, setAdjustQtyText, adjustReason, setAdjustReason,
                        adjustNotes, setAdjustNotes, savingAdjust,
                        () => _ = ApplyStockAdjustmentAsync(
                            api, _toaster, _progress, detail, selectedLocationId, reloadTick, savingAdjust,
                            adjustLocationId, adjustQtyText, adjustReason, adjustNotes,
                            setSavingAdjust, setError, setDetail, setDetailPreview,
                            setAdjustQtyText, setAdjustNotes, setDetailMode, setNotice, setReloadTick),
                        () => setDetailModalOpen(false)),
                    () => setDetailModalOpen(false),
                    title: detail?.Item.Name ?? detailPreview?.Name ?? "Product Details",
                    isCompact: isCompact)
                : BoxView().WidthRequest(0),

            showCreateModal
                ? RenderCreateModal(
                    newName, setNewName, newBarcode, setNewBarcode, newUnit, setNewUnit,
                    newPrice, setNewPrice, newCost, setNewCost, newReorder, setNewReorder,
                    newAllowFraction, setNewAllowFraction, newIsNonStocked, setNewIsNonStocked,
                    createCategoryName, createSupplierName, newDescription, setNewDescription,
                    saving, isCompact,
                    () => setPickerMode("create-category"),
                    () => setPickerMode("create-supplier"),
                    () => _ = CreateProductAsync(
                        api, _toaster, _progress, reloadTick, saving, newName, newBarcode, newUnit,
                        newPrice, newCost, newReorder, newDescription, newAllowFraction, newIsNonStocked,
                        newCategoryId, newSupplierId,
                        setSaving, setError, setShowCreateModal, setNewName, setNewBarcode,
                        setNewPrice, setNewCost, setNewDescription, setNotice, setReloadTick),
                    () => setShowCreateModal(false))
                : BoxView().WidthRequest(0),

            RenderPickerOverlay(
                api, currency, pickerMode, locations, categories,
                selectedLocationId, selectedCategoryId, selectedSupplierId,
                newCategoryId, newSupplierId, editCategoryId, editSupplierId, adjustLocationId,
                setSelectedLocationId, setSelectedCategoryId, setSelectedSupplierId, setSelectedSupplierLabel,
                setNewCategoryId, setNewSupplierId, setNewSupplierLabel,
                setEditCategoryId, setEditSupplierId, setEditSupplierLabel,
                setAdjustLocationId, setPage, setPickerMode)
        ), "Catalog & Intel", isCompact);
    }

    private static async Task LoadFiltersAsync(
        PosApiClient api,
        int newCategoryId,
        int newSupplierId,
        int adjustLocationId,
        Action<IReadOnlyList<Lookup>> setLocations,
        Action<IReadOnlyList<Lookup>> setCategories,
        Action<IReadOnlyList<Lookup>> setSuppliers,
        Action<int> setNewCategoryId,
        Action<int> setNewSupplierId,
        Action<string> setNewSupplierLabel,
        Action<int> setAdjustLocationId,
        CancellationToken ct)
    {
        try
        {
            var locs = await api.GetLocationsAsync(ct);
            var cats = await api.GetCategoriesAsync(ct);
            var sups = await api.GetSuppliersAsync(ct);
            if (ct.IsCancellationRequested) return;
            setLocations(locs.Locations);
            setCategories(cats);
            setSuppliers(sups);
            if (cats.Count > 0 && newCategoryId == 0) setNewCategoryId(cats[0].Id);
            if (sups.Count > 0 && newSupplierId == 0)
            {
                setNewSupplierId(sups[0].Id);
                setNewSupplierLabel(sups[0].Name);
            }
            if (locs.Locations.Count > 0 && adjustLocationId == 0)
            {
                setAdjustLocationId(locs.SelectedLocationId ?? locs.Locations[0].Id);
            }
        }
        catch
        {
            // Filter metadata is optional if catalog list still loads.
        }
    }

    private static async Task LoadItemsAsync(
        PosApiClient api,
        string search,
        int? selectedLocationId,
        int? selectedCategoryId,
        int? selectedSupplierId,
        string stockFilter,
        string sortBy,
        int page,
        int pageSize,
        Action<IReadOnlyList<ItemRow>> setItems,
        Action<int> setTotalCount,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            if (!string.IsNullOrWhiteSpace(search))
            {
                await Task.Delay(180, ct).ConfigureAwait(false);
            }
            decimal? minStock = stockFilter == "in-stock" ? 0.001m : null;
            decimal? maxStock = stockFilter == "out-of-stock" ? 0m : null;
            bool? stockedOnly = stockFilter is "in-stock" or "out-of-stock" ? true : null;
            bool? lowStockOnly = stockFilter == "low-stock" ? true : null;
            bool? nonStockedOnly = stockFilter == "non-stocked" ? true : null;

            var result = await api.GetCatalogAsync(
                search, selectedLocationId, selectedCategoryId, selectedSupplierId,
                minStock, maxStock, stockedOnly, lowStockOnly, nonStockedOnly, sortBy, page, pageSize, ct);
            if (ct.IsCancellationRequested) return;
            setItems(result.Items);
            setTotalCount(result.Pagination.Total);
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

    private static async Task OpenDetailAsync(
        PosApiClient api,
        ItemRow preview,
        int? selectedLocationId,
        IReadOnlyList<Lookup> locations,
        int adjustLocationId,
        Action<ItemRow?> setDetailPreview,
        Action<ItemDetail?> setDetail,
        Action<string> setDetailMode,
        Action<bool> setDetailLoading,
        Action<bool> setDetailModalOpen,
        Action<string> setEditName,
        Action<string> setEditBarcode,
        Action<string> setEditPrice,
        Action<string> setEditCost,
        Action<string> setEditReorder,
        Action<string> setEditDescription,
        Action<int> setEditCategoryId,
        Action<int> setEditSupplierId,
        Action<string> setEditSupplierLabel,
        Action<int> setAdjustLocationId,
        Action<string> setAdjustQtyText,
        Action<string> setAdjustNotes,
        Action<string?> setError)
    {
        setDetailPreview(preview);
        setDetail(null);
        setDetailMode("view");
        setDetailLoading(true);
        setDetailModalOpen(true);
        try
        {
            var found = await api.GetItemDetailAsync(preview.Id, selectedLocationId);
            setDetail(found);
            if (found is not null)
            {
                setEditName(found.Item.Name);
                setEditBarcode(found.Item.Barcode ?? "");
                setEditPrice(found.Item.Price.ToString("0.##", CultureInfo.InvariantCulture));
                setEditCost((found.Item.Cost ?? 0m).ToString("0.##", CultureInfo.InvariantCulture));
                setEditReorder(found.Item.ReorderLevel.ToString(CultureInfo.InvariantCulture));
                setEditDescription(found.Description ?? "");
                setEditCategoryId(found.CategoryId);
                setEditSupplierId(found.Item.SupplierId);
                setEditSupplierLabel(found.Item.Supplier);
                if (selectedLocationId.HasValue)
                {
                    setAdjustLocationId(selectedLocationId.Value);
                }
                else if (adjustLocationId == 0 && locations.Count > 0)
                {
                    setAdjustLocationId(locations[0].Id);
                }
                setAdjustQtyText("");
                setAdjustNotes("");
            }
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            setDetailModalOpen(false);
        }
        finally
        {
            setDetailLoading(false);
        }
    }

    private static async Task SaveItemEditAsync(
        PosApiClient api,
        IToaster toaster,
        IProgressLineService progress,
        ItemDetail? detail,
        int? selectedLocationId,
        int reloadTick,
        bool savingEdit,
        string editName,
        string editBarcode,
        string editPrice,
        string editCost,
        string editReorder,
        string editDescription,
        int editCategoryId,
        int editSupplierId,
        Action<bool> setSavingEdit,
        Action<string?> setError,
        Action<ItemDetail?> setDetail,
        Action<ItemRow?> setDetailPreview,
        Action<string> setDetailMode,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (savingEdit || detail is null) return;
        if (string.IsNullOrWhiteSpace(editName))
        {
            setError("Item name is required.");
            return;
        }
        if (!decimal.TryParse(editPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            setError("Enter a valid selling price.");
            return;
        }
        decimal.TryParse(editCost, NumberStyles.Number, CultureInfo.InvariantCulture, out var cost);
        int.TryParse(editReorder, NumberStyles.Integer, CultureInfo.InvariantCulture, out var reorder);

        setSavingEdit(true);
        setError(null);
        try
        {
            var updated = await api.UpdateItemAsync(detail.Item.Id, new ProductInput
            {
                Name = editName.Trim(),
                Barcode = string.IsNullOrWhiteSpace(editBarcode) ? null : editBarcode.Trim(),
                GenerateBarcodeWhenEmpty = false,
                Unit = detail.Item.Unit,
                AllowFractionUnit = detail.Item.AllowFractionUnit,
                IsNonStocked = detail.Item.IsNonStocked,
                SellingPrice = price,
                CostPrice = Math.Max(0m, cost),
                ReorderLevel = Math.Max(0, reorder),
                Description = string.IsNullOrWhiteSpace(editDescription) ? null : editDescription.Trim(),
                CategoryId = editCategoryId > 0 ? editCategoryId : detail.CategoryId,
                SupplierId = editSupplierId > 0 ? editSupplierId : detail.Item.SupplierId
            });
            var refreshed = await api.GetItemDetailAsync(updated.Id, selectedLocationId);
            setDetail(refreshed ?? detail with { Item = updated });
            setDetailPreview(updated);
            setDetailMode("view");
            var msg = $"Updated '{updated.Name}'.";
            setNotice(msg);
            _ = toaster.SuccessAsync(msg);
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            _ = toaster.DangerAsync(ex.Message);
        }
        finally
        {
            setSavingEdit(false);
        }
    }

    private static async Task ApplyStockAdjustmentAsync(
        PosApiClient api,
        IToaster toaster,
        IProgressLineService progress,
        ItemDetail? detail,
        int? selectedLocationId,
        int reloadTick,
        bool savingAdjust,
        int adjustLocationId,
        string adjustQtyText,
        StockAdjustmentReason adjustReason,
        string adjustNotes,
        Action<bool> setSavingAdjust,
        Action<string?> setError,
        Action<ItemDetail?> setDetail,
        Action<ItemRow?> setDetailPreview,
        Action<string> setAdjustQtyText,
        Action<string> setAdjustNotes,
        Action<string> setDetailMode,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (savingAdjust || detail is null) return;
        if (adjustLocationId <= 0)
        {
            setError("Choose a stock location for adjustment.");
            return;
        }
        if (!decimal.TryParse(adjustQtyText, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var qtyDelta) || qtyDelta == 0)
        {
            setError("Enter a non-zero quantity change (e.g. 5 or -2).");
            return;
        }
        if (string.IsNullOrWhiteSpace(adjustNotes))
        {
            setError("Enter a brief note for the stock adjustment.");
            return;
        }

        setSavingAdjust(true);
        setError(null);
        try
        {
            await api.CreateStockAdjustmentAsync(new StockAdjustmentCommand(
                Guid.NewGuid(),
                adjustLocationId,
                DateOnly.FromDateTime(DateTime.Now),
                adjustNotes.Trim(),
                [
                    new StockAdjustmentEntry(detail.Item.Id, qtyDelta, detail.Item.Cost ?? 0m)
                    {
                        Reason = adjustReason
                    }
                ])
            {
                Reason = adjustReason
            });

            var refreshed = await api.GetItemDetailAsync(detail.Item.Id, selectedLocationId);
            setDetail(refreshed);
            if (refreshed is not null) setDetailPreview(refreshed.Item);
            setAdjustQtyText("");
            setAdjustNotes("");
            setDetailMode("view");
            var msg = $"Adjusted stock for '{detail.Item.Name}' by {(qtyDelta > 0 ? "+" : "")}{qtyDelta:0.##}.";
            setNotice(msg);
            _ = toaster.SuccessAsync(msg);
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            _ = toaster.DangerAsync(ex.Message);
        }
        finally
        {
            setSavingAdjust(false);
        }
    }

    private static async Task CreateProductAsync(
        PosApiClient api,
        IToaster toaster,
        IProgressLineService progress,
        int reloadTick,
        bool saving,
        string newName,
        string newBarcode,
        string newUnit,
        string newPrice,
        string newCost,
        string newReorder,
        string newDescription,
        bool newAllowFraction,
        bool newIsNonStocked,
        int newCategoryId,
        int newSupplierId,
        Action<bool> setSaving,
        Action<string?> setError,
        Action<bool> setShowCreateModal,
        Action<string> setNewName,
        Action<string> setNewBarcode,
        Action<string> setNewPrice,
        Action<string> setNewCost,
        Action<string> setNewDescription,
        Action<string?> setNotice,
        Action<int> setReloadTick)
    {
        if (saving) return;
        if (string.IsNullOrWhiteSpace(newName))
        {
            setError("Product name is required.");
            return;
        }
        if (!decimal.TryParse(newPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            setError("Enter a valid selling price.");
            return;
        }
        decimal.TryParse(newCost, NumberStyles.Number, CultureInfo.InvariantCulture, out var cost);
        int.TryParse(newReorder, NumberStyles.Integer, CultureInfo.InvariantCulture, out var reorder);

        setSaving(true);
        setError(null);
        try
        {
            var created = await api.CreateItemAsync(new ProductInput
            {
                Name = newName.Trim(),
                Barcode = string.IsNullOrWhiteSpace(newBarcode) ? null : newBarcode.Trim(),
                Unit = string.IsNullOrWhiteSpace(newUnit) ? "piece" : newUnit.Trim(),
                AllowFractionUnit = newAllowFraction,
                IsNonStocked = newIsNonStocked,
                SellingPrice = price,
                CostPrice = newIsNonStocked ? 0m : Math.Max(0m, cost),
                ReorderLevel = newIsNonStocked ? 0 : Math.Max(0, reorder),
                Description = string.IsNullOrWhiteSpace(newDescription) ? null : newDescription.Trim(),
                CategoryId = newCategoryId,
                SupplierId = newSupplierId
            });
            setShowCreateModal(false);
            setNewName("");
            setNewBarcode("");
            setNewPrice("");
            setNewCost("");
            setNewDescription("");
            var msg = $"Added '{created.Name}' to catalog.";
            setNotice(msg);
            _ = toaster.SuccessAsync(msg);
            setReloadTick(reloadTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            _ = toaster.DangerAsync(ex.Message);
        }
        finally
        {
            setSaving(false);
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
            string.IsNullOrWhiteSpace(s.Phone) ? $"Stock value: {PosFormat.Money(s.StockValue, currency)}" : s.Phone,
            s.Balance == 0 ? "Settled" : (s.Balance > 0 ? $"Payable {PosFormat.Money(s.Balance, currency)}" : $"Advance {PosFormat.Money(-s.Balance, currency)}"),
            s.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
            s.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText)).ToArray();
        return new PagedResult<PickerOption>(mapped, res.Pagination);
    }

    private static void ClearAllFilters(
        Action<string> setSearch,
        Action<int?> setSelectedLocationId,
        Action<int?> setSelectedCategoryId,
        Action<int?> setSelectedSupplierId,
        Action<string?> setSelectedSupplierLabel,
        Action<string> setStockFilter,
        Action<string> setSortBy,
        Action<int> setPage)
    {
        setSearch("");
        setSelectedLocationId(null);
        setSelectedCategoryId(null);
        setSelectedSupplierId(null);
        setSelectedSupplierLabel(null);
        setStockFilter("all");
        setSortBy("name");
        setPage(1);
    }

    private static VisualNode RenderCategoriesTab(
        IReadOnlyList<Lookup> categories,
        string newName,
        bool canManage,
        Action<string> setNewName,
        Action onCreate)
    {
        var stack = new MauiReactor.VStack().Spacing(10);
        if (canManage)
        {
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                PosUi.InputField("New Category Name", newName, setNewName, "e.g. Cables & Adapters"),
                PosUi.PrimaryButton("+ Add Category", onCreate)
            }.Spacing(10)));
        }
        foreach (var cat in categories)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.Label(cat.Name).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                PosUi.Pill($"ID #{cat.Id}", PosColors.SurfaceMuted, PosColors.TextSecondary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12)));
        }
        return stack;
    }

    private static VisualNode RenderAttributesTab(
        IReadOnlyList<ProductAttributeDefinitionOption> attrs, string newName, bool canManage,
        Action<string> setNewName, Action onCreate)
    {
        var stack = new MauiReactor.VStack().Spacing(10);
        if (canManage)
        {
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Product Attributes (Size, Color, Storage, Voltage…)").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField("New Attribute Name", newName, setNewName, "e.g. Color / Storage"),
                PosUi.PrimaryButton("+ Add Attribute", onCreate)
            }.Spacing(10)));
        }
        foreach (var attr in attrs)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(attr.DisplayName).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{attr.Key} · {attr.Kind}").FontSize(11).TextColor(PosColors.TextMuted)
                }.GridColumn(0),
                PosUi.Pill(attr.Kind, PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12)));
        }
        return stack;
    }

    private static async Task LoadAttributesAsync(PosApiClient api, Action<IReadOnlyList<ProductAttributeDefinitionOption>> setAttrs, Action<string?> setError, CancellationToken ct)
    {
        try { setAttrs(await api.GetAttributesAsync(ct).ConfigureAwait(false)); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task CreateAttributeAsync(PosApiClient api, string name, Action<string> setName, Action<IReadOnlyList<ProductAttributeDefinitionOption>> setAttrs, Action<string?> setError, Action<string?> setNotice)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Enter an attribute name."); return; }
        try
        {
            var displayName = name.Trim();
            var key = new string(displayName.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray()).Trim('_');
            await api.SaveAttributeAsync(new ProductAttributeDefinitionInput { Key = string.IsNullOrWhiteSpace(key) ? "attr" : key, DisplayName = displayName });
            setAttrs(await api.GetAttributesAsync());
            setName("");
            setNotice($"Attribute '{name.Trim()}' saved.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static VisualNode RenderBulkEditTab(
        IReadOnlyList<ItemRow> items,
        HashSet<int> selectedIds,
        IReadOnlyList<Lookup> categories,
        IReadOnlyList<Lookup> suppliers,
        int? targetCatId,
        int? targetSupId,
        string labelSize,
        string labelCopies,
        bool printingLabels,
        Action<int> onToggle,
        Action onSelectAll,
        Action onClearAll,
        Action<int?> setTargetCatId,
        Action<int?> setTargetSupId,
        Action<string> setLabelSize,
        Action<string> setLabelCopies,
        Action onApply,
        Action<string> onLabelsAction)
    {
        var stack = new MauiReactor.VStack().Spacing(10);
        var catChips = new MauiReactor.HStack { PosUi.ChipButton("No Change", targetCatId is null, () => setTargetCatId(null)) }.Spacing(6);
        foreach (var c in categories.Take(12))
        {
            var cap = c;
            catChips.Add(PosUi.ChipButton(cap.Name, targetCatId == cap.Id, () => setTargetCatId(cap.Id)));
        }
        var supChips = new MauiReactor.HStack { PosUi.ChipButton("No Change", targetSupId is null, () => setTargetSupId(null)) }.Spacing(6);
        foreach (var s in suppliers.Take(12))
        {
            var cap = s;
            supChips.Add(PosUi.ChipButton(cap.Name, targetSupId == cap.Id, () => setTargetSupId(cap.Id)));
        }

        stack.Add(PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label($"Bulk Edit & Barcode Labels ({selectedIds.Count} selected)").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            new MauiReactor.HStack
            {
                PosUi.SecondaryButton("Select Page", onSelectAll),
                PosUi.SecondaryButton("Clear", onClearAll),
                PosUi.PrimaryButton("Apply Bulk Update", onApply, selectedIds.Count > 0 && (targetCatId.HasValue || targetSupId.HasValue))
            }.Spacing(8),
            new MauiReactor.Label("Target Category:").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary),
            new MauiReactor.ScrollView(catChips).Orientation(ScrollOrientation.Horizontal),
            new MauiReactor.Label("Target Supplier:").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary),
            new MauiReactor.ScrollView(supChips).Orientation(ScrollOrientation.Horizontal),

            new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),
            new MauiReactor.Label("Printable Barcode Label Roll (PDF)").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            new MauiReactor.ScrollView(new MauiReactor.HStack
            {
                PosUi.ChipButton("30×20mm Roll", labelSize == "30x20", () => setLabelSize("30x20")),
                PosUi.ChipButton("40×25mm Roll", labelSize == "40x25", () => setLabelSize("40x25")),
                PosUi.ChipButton("50×30mm Roll", labelSize == "50x30", () => setLabelSize("50x30")),
                PosUi.ChipButton("A4 Sheet", labelSize == "a4", () => setLabelSize("a4"))
            }.Spacing(6)).Orientation(ScrollOrientation.Horizontal),
            PosUi.InputField("Copies per Item", labelCopies, setLabelCopies, "1", keyboard: Keyboard.Numeric),
            new MauiReactor.FlexLayout
            {
                PosUi.PrimaryButton(printingLabels ? "Generating…" : "Print Labels (PDF)", () => onLabelsAction("print"), selectedIds.Count > 0 && !printingLabels, PosColors.Success).Margin(0, 0, 8, 6),
                PosUi.SecondaryButton("Open PDF", () => onLabelsAction("open"), selectedIds.Count > 0 && !printingLabels).Margin(0, 0, 8, 6),
                PosUi.SecondaryButton("Share PDF", () => onLabelsAction("share"), selectedIds.Count > 0 && !printingLabels).Margin(0, 0, 8, 6)
            }.Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap)
        }.Spacing(8)));

        foreach (var item in items)
        {
            var cap = item;
            var sel = selectedIds.Contains(cap.Id);
            stack.Add(PosUi.ClickableCard(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(cap.Name).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{cap.Category ?? "Uncategorized"} · {cap.Supplier} · Barcode: {cap.Barcode ?? "Auto"}").FontSize(11).TextColor(PosColors.TextMuted)
                }.GridColumn(0),
                PosUi.Pill(sel ? "Selected" : "Tap to select", sel ? PosColors.Primary : PosColors.SurfaceMuted, sel ? Colors.White : PosColors.TextSecondary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), () => onToggle(cap.Id), padding: new Thickness(10),
            background: sel ? PosColors.PrimarySoft : PosColors.Surface));
        }
        return stack;
    }

    private static VisualNode RenderImportTab(
        IReadOnlyList<ImportStatus> jobs,
        string fileName,
        string json,
        string notes,
        bool busy,
        Action<string> setFileName,
        Action<string> setJson,
        Action<string> setNotes,
        Action onPickFile,
        Action onEnqueue,
        Action onRefresh)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Bulk JSON Product Import").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                new MauiReactor.Label("Choose a .json file or paste product array JSON to queue background server import.").FontSize(12).TextColor(PosColors.TextSecondary),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Pick .json File", onPickFile, !busy),
                    PosUi.SecondaryButton("Refresh Status", onRefresh, !busy)
                }.Spacing(8),
                PosUi.InputField("File Name", fileName, setFileName, "products.json"),
                PosUi.InputField("JSON Payload", json, setJson, "[{\"name\":\"...\",\"category\":\"...\",\"supplier\":\"...\",\"sellingPrice\":500}]"),
                PosUi.InputField("Import Notes", notes, setNotes, "Optional batch note"),
                PosUi.PrimaryButton(busy ? "Queueing…" : "Queue Product Import", onEnqueue, !busy && !string.IsNullOrWhiteSpace(json))
            }.Spacing(8))
        }.Spacing(10);

        if (jobs.Count > 0)
        {
            stack.Add(new MauiReactor.Label("Recent Import Jobs").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
            foreach (var job in jobs)
            {
                var bg = job.Status == "Completed" ? PosColors.SuccessSoft : (job.Status == "Failed" ? PosColors.DangerSoft : PosColors.InfoSoft);
                var fg = job.Status == "Completed" ? PosColors.SuccessText : (job.Status == "Failed" ? PosColors.DangerText : PosColors.InfoText);
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{job.FileName} · {job.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label(job.Message ?? "Pending worker pickup").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(job.Status, bg, fg).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
        }
        return stack;
    }

    private static VisualNode RenderIntelligenceTab(StockIntelligenceReportData? data, bool loading, string currency, Action onRefresh)
    {
        if (loading && data is null) return PosUi.LoadingBox("Analyzing stock velocity & reorder needs…");
        if (data is null) return PosUi.EmptyCard("No intelligence data", "Tap refresh to compute reorder insights.");

        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"Investment: {PosFormat.Money(data.TotalInventoryInvestment, currency)}").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Urgent Reorders: {data.UrgentReorderSkuCount} SKUs ({PosFormat.Money(data.UrgentReorderValue, currency)}) · Dead Stock: {data.DeadStockSkuCount} SKUs")
                        .FontSize(12).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.SecondaryButton("Recalculate", onRefresh).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"))
        }.Spacing(8);

        foreach (var row in data.Items.Take(50))
        {
            var urgentColor = row.ReorderUrgency is StockReorderUrgency.Critical or StockReorderUrgency.Liquidate
                ? PosColors.DangerSoft
                : (row.ReorderUrgency == StockReorderUrgency.OrderSoon ? PosColors.WarningSoft : PosColors.SuccessSoft);
            var urgentText = row.ReorderUrgency is StockReorderUrgency.Critical or StockReorderUrgency.Liquidate
                ? PosColors.DangerText
                : (row.ReorderUrgency == StockReorderUrgency.OrderSoon ? PosColors.WarningText : PosColors.SuccessText);

            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(row.ProductName).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{row.SupplierName} · Stock: {row.CurrentStock:0.##} · 30d Sold: {row.UnitsSoldLast30Days:0.##} · Rec Order: {row.RecommendedOrderQty:0.##}")
                        .FontSize(12).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill($"{row.ReorderUrgency}", urgentColor, urgentText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12)));
        }
        return stack;
    }

    private static VisualNode RenderValuationTab(InventoryValueReport? report, bool loading, string currency)
    {
        if (loading && report is null) return PosUi.LoadingBox("Calculating stock valuation…");
        if (report is null) return PosUi.EmptyCard("No valuation report", "Try refreshing.");

        var stack = new MauiReactor.VStack
        {
            PosUi.KpiCard("Total Stock Value", PosFormat.Money(report.TotalValue, currency), $"{report.Count} active SKUs valued at cost", "Valuation", PosColors.Primary, PosColors.PrimarySoft)
        }.Spacing(8);

        foreach (var r in report.Rows)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(r.Name).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{r.Supplier} · {r.Quantity:0.##} {r.Unit} @ {PosFormat.Money(r.UnitCost, currency)}").FontSize(11).TextColor(PosColors.TextMuted)
                }.GridColumn(0),
                new MauiReactor.Label(PosFormat.Money(r.Value, currency)).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).VCenter().GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static async Task CreateCategoryAsync(PosApiClient api, string name, Action<string> setName, Action<IReadOnlyList<Lookup>> setCategories, Action<string?> setError, Action<string?> setNotice)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Enter a category name."); return; }
        try
        {
            await api.SaveCategoryAsync(new CategoryInput { Name = name.Trim() });
            setCategories(await api.GetCategoriesAsync());
            setName("");
            setNotice($"Category '{name.Trim()}' saved.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task ApplyBulkEditAsync(
        PosApiClient api, HashSet<int> selectedIds, int? catId, int? supId,
        Action<HashSet<int>> setSelectedIds, Action<int> setReloadTick, int tick,
        Action<string?> setError, Action<string?> setNotice)
    {
        try
        {
            var res = await api.BulkEditProductsAsync(new BulkEditInput
            {
                ProductIds = selectedIds.ToList(),
                TargetCategoryId = catId,
                TargetSupplierId = supId
            });
            setSelectedIds([]);
            setReloadTick(tick + 1);
            setNotice($"Updated {res.Updated} products.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task LoadIntelligenceAsync(PosApiClient api, int? locationId, Action<StockIntelligenceReportData?> setIntel, Action<bool> setLoading, Action<string?> setError, CancellationToken ct, bool force = false)
    {
        setLoading(true);
        try { setIntel(await api.GetStockIntelligenceAsync(locationId, force, ct)); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task LoadValuationAsync(PosApiClient api, int? locationId, int? supplierId, int? categoryId, string search, int page, Action<InventoryValueReport?> setVal, Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try { setVal(await api.GetInventoryValuationAsync(locationId, supplierId, categoryId, search, page, 30, ct)); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task PrintBarcodeLabelsAsync(
        ReceiptPrintService ps, HashSet<int> selectedIds, string copiesText, string size, string action,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice)
    {
        if (selectedIds.Count == 0) { setError("Select at least one product first."); return; }
        if (!int.TryParse(copiesText, out var copies) || copies < 1) copies = 1;
        setBusy(true);
        setError(null);
        try
        {
            var pdf = await ps.LoadBarcodeLabelsPdfFileAsync(selectedIds.ToList(), Math.Clamp(copies, 1, 100), size);
            if (action == "share")
            {
                await ps.ShareFileAsync(pdf, "Barcode Labels.pdf");
                setNotice("Ready to share barcode labels PDF.");
            }
            else if (action == "open")
            {
                await ps.OpenFileAsync(pdf, "Barcode Labels");
                setNotice($"Opened {System.IO.Path.GetFileName(pdf)}.");
            }
            else
            {
                await ps.PrintPdfAsync(pdf, "JAS Barcode Labels");
                setNotice($"Opened print dialog for {selectedIds.Count} item(s) ({size}).");
            }
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task LoadImportsAsync(
        PosApiClient api, Action<IReadOnlyList<ImportStatus>> setJobs, Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try { setJobs(await api.GetImportsAsync("products", ct)); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task PickImportFileAsync(Action<string> setFileName, Action<string> setJson, Action<string?> setError)
    {
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose Products JSON File" });
            if (file is null) return;
            using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            setFileName(file.FileName);
            setJson(await reader.ReadToEndAsync());
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task EnqueueImportAsync(
        PosApiClient api, string fileName, string json, string notes,
        Action<string> setJson, Action<string> setNotes, Action<IReadOnlyList<ImportStatus>> setJobs,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice)
    {
        if (string.IsNullOrWhiteSpace(json)) { setError("Select or paste JSON first."); return; }
        setBusy(true);
        setError(null);
        try
        {
            await api.EnqueueImportAsync("products", new ImportInput(Guid.NewGuid(), string.IsNullOrWhiteSpace(fileName) ? "products.json" : fileName.Trim(), json, Notes: notes.Trim()));
            setJson("");
            setNotes("");
            setJobs(await api.GetImportsAsync("products"));
            setNotice("Product import queued for background processing.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static VisualNode RenderCreateModal(
        string newName, Action<string> setNewName,
        string newBarcode, Action<string> setNewBarcode,
        string newUnit, Action<string> setNewUnit,
        string newPrice, Action<string> setNewPrice,
        string newCost, Action<string> setNewCost,
        string newReorder, Action<string> setNewReorder,
        bool newAllowFraction, Action<bool> setNewAllowFraction,
        bool newIsNonStocked, Action<bool> setNewIsNonStocked,
        string createCategoryName,
        string createSupplierName,
        string newDescription, Action<string> setNewDescription,
        bool saving,
        bool isCompact,
        Action onPickCategory,
        Action onPickSupplier,
        Action onCreate,
        Action onClose) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Item Name", newName, setNewName, "e.g. Wireless Earbuds Pro"),
                new MauiReactor.Grid
                {
                    PosUi.InputField("Barcode (optional)", newBarcode, setNewBarcode, "Auto-generated if empty")
                        .GridColumn(0).Margin(0, 0, 6, 0),
                    PosUi.InputField("Unit", newUnit, setNewUnit, "piece")
                        .GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*"),
                isCompact
                    ? (VisualNode)new MauiReactor.VStack
                    {
                        new MauiReactor.Grid
                        {
                            PosUi.InputField("Selling Price", newPrice, setNewPrice, "0.00", keyboard: Keyboard.Numeric)
                                .GridColumn(0).Margin(0, 0, 6, 0),
                            PosUi.InputField("Cost Price", newCost, setNewCost, "0.00", keyboard: Keyboard.Numeric)
                                .GridColumn(1).Margin(6, 0, 0, 0)
                        }.Rows("Auto").Columns("*,*"),
                        PosUi.InputField("Reorder Level", newReorder, setNewReorder, "5", keyboard: Keyboard.Numeric)
                    }.Spacing(10)
                    : new MauiReactor.Grid
                    {
                        PosUi.InputField("Selling Price", newPrice, setNewPrice, "0.00", keyboard: Keyboard.Numeric)
                            .GridColumn(0).Margin(0, 0, 4, 0),
                        PosUi.InputField("Cost Price", newCost, setNewCost, "0.00", keyboard: Keyboard.Numeric)
                            .GridColumn(1).Margin(4, 0, 4, 0),
                        PosUi.InputField("Reorder Level", newReorder, setNewReorder, "5", keyboard: Keyboard.Numeric)
                            .GridColumn(2).Margin(4, 0, 0, 0)
                    }.Rows("Auto").Columns("*,*,*"),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Allow Fractional Qty", newAllowFraction, () => setNewAllowFraction(!newAllowFraction)),
                    PosUi.ChipButton("Service / Non-Stocked", newIsNonStocked, () => setNewIsNonStocked(!newIsNonStocked), PosColors.Info)
                }.Spacing(8),
                new MauiReactor.Grid
                {
                    PosUi.SelectorField("Category", createCategoryName, null, onPickCategory)
                        .GridColumn(0).Margin(0, 0, 6, 0),
                    PosUi.SelectorField("Default Supplier", createSupplierName, null, onPickSupplier)
                        .GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*"),
                PosUi.InputField("Description (optional)", newDescription, setNewDescription, "Short specs or notes"),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onClose),
                    PosUi.PrimaryButton(saving ? "Saving…" : "Create Item", onCreate, !saving)
                }.Spacing(10).HEnd()
            }.Spacing(12),
            onClose,
            title: "Add Catalog Item",
            isCompact: isCompact);

    private static VisualNode RenderPickerOverlay(
        PosApiClient api,
        string currency,
        string? pickerMode,
        IReadOnlyList<Lookup> locations,
        IReadOnlyList<Lookup> categories,
        int? selectedLocationId,
        int? selectedCategoryId,
        int? selectedSupplierId,
        int newCategoryId,
        int newSupplierId,
        int editCategoryId,
        int editSupplierId,
        int adjustLocationId,
        Action<int?> setSelectedLocationId,
        Action<int?> setSelectedCategoryId,
        Action<int?> setSelectedSupplierId,
        Action<string?> setSelectedSupplierLabel,
        Action<int> setNewCategoryId,
        Action<int> setNewSupplierId,
        Action<string> setNewSupplierLabel,
        Action<int> setEditCategoryId,
        Action<int> setEditSupplierId,
        Action<string> setEditSupplierLabel,
        Action<int> setAdjustLocationId,
        Action<int> setPage,
        Action<string?> setPickerMode) =>
        pickerMode switch
        {
            "filter-location" => new SearchablePickerModal()
                .Title("Filter by Location")
                .StaticItems(locations.Select(l => new PickerOption(l.Id, l.Name)).ToArray())
                .SelectedId(selectedLocationId)
                .OnSelect(opt => { setSelectedLocationId(opt?.Id); setPage(1); })
                .OnClose(() => setPickerMode(null))
                .AllowClear(true)
                .ClearLabel("All Locations")
                .SearchPlaceholder("Search location…"),

            "filter-category" => new SearchablePickerModal()
                .Title("Filter by Category")
                .StaticItems(categories.Select(c => new PickerOption(c.Id, c.Name)).ToArray())
                .SelectedId(selectedCategoryId)
                .OnSelect(opt => { setSelectedCategoryId(opt?.Id); setPage(1); })
                .OnClose(() => setPickerMode(null))
                .AllowClear(true)
                .ClearLabel("All Categories")
                .SearchPlaceholder("Search category…"),

            "filter-supplier" => new SearchablePickerModal()
                .Title("Filter by Supplier")
                .SelectedId(selectedSupplierId)
                .OnSelect(opt =>
                {
                    setSelectedSupplierId(opt?.Id);
                    setSelectedSupplierLabel(opt?.Title);
                    setPage(1);
                })
                .OnClose(() => setPickerMode(null))
                .AllowClear(true)
                .ClearLabel("All Suppliers")
                .SearchPlaceholder("Search supplier name or phone…")
                .LoadPageAsync((q, p, s, ct) => LoadSuppliersPickerPageAsync(api, currency, q, p, s, ct)),

            "create-category" => new SearchablePickerModal()
                .Title("Choose Category")
                .StaticItems(categories.Select(c => new PickerOption(c.Id, c.Name)).ToArray())
                .SelectedId(newCategoryId)
                .OnSelect(opt => { if (opt is not null) setNewCategoryId(opt.Id); })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search category…"),

            "create-supplier" => new SearchablePickerModal()
                .Title("Choose Default Supplier")
                .SelectedId(newSupplierId)
                .OnSelect(opt =>
                {
                    if (opt is not null)
                    {
                        setNewSupplierId(opt.Id);
                        setNewSupplierLabel(opt.Title);
                    }
                })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search supplier name or phone…")
                .LoadPageAsync((q, p, s, ct) => LoadSuppliersPickerPageAsync(api, currency, q, p, s, ct)),

            "edit-category" => new SearchablePickerModal()
                .Title("Choose Category")
                .StaticItems(categories.Select(c => new PickerOption(c.Id, c.Name)).ToArray())
                .SelectedId(editCategoryId)
                .OnSelect(opt => { if (opt is not null) setEditCategoryId(opt.Id); })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search category…"),

            "edit-supplier" => new SearchablePickerModal()
                .Title("Choose Default Supplier")
                .SelectedId(editSupplierId)
                .OnSelect(opt =>
                {
                    if (opt is not null)
                    {
                        setEditSupplierId(opt.Id);
                        setEditSupplierLabel(opt.Title);
                    }
                })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search supplier name or phone…")
                .LoadPageAsync((q, p, s, ct) => LoadSuppliersPickerPageAsync(api, currency, q, p, s, ct)),

            "adjust-location" => new SearchablePickerModal()
                .Title("Adjustment Location")
                .StaticItems(locations.Select(l => new PickerOption(l.Id, l.Name)).ToArray())
                .SelectedId(adjustLocationId)
                .OnSelect(opt => { if (opt is not null) setAdjustLocationId(opt.Id); })
                .OnClose(() => setPickerMode(null))
                .SearchPlaceholder("Search location…"),

            _ => new MauiReactor.BoxView().WidthRequest(0)
        };

    private static string SortLabel(string sort) => sort switch
    {
        "name-desc" => "Name Z–A",
        "price" => "Price ↑",
        "price-desc" => "Price ↓",
        "quantity" => "Stock ↑",
        "quantity-desc" => "Stock ↓",
        "id-desc" => "Newest",
        _ => "Name A–Z"
    };

    private static MauiReactor.Border RenderItemRow(ItemRow item, string currency, bool isCompact, Action onTap)
    {
        var isZero = !item.IsNonStocked && item.Stock <= 0;
        var isLow = !item.IsNonStocked && !isZero && item.ReorderLevel > 0 && item.Stock <= item.ReorderLevel;
        var stockBg = item.IsNonStocked ? PosColors.InfoSoft : (isZero ? PosColors.DangerSoft : (isLow ? PosColors.WarningSoft : PosColors.SuccessSoft));
        var stockFg = item.IsNonStocked ? PosColors.InfoText : (isZero ? PosColors.DangerText : (isLow ? PosColors.WarningText : PosColors.SuccessText));
        var stockText = item.IsNonStocked ? "Service" : $"{item.Stock:0.##} {item.Unit}";
        var metaText = $"{item.Category ?? "General"} · {item.Supplier} · {(string.IsNullOrWhiteSpace(item.Barcode) ? $"#{item.Id}" : item.Barcode)}";

        if (isCompact)
        {
            return PosUi.ClickableCard(
                new MauiReactor.Grid
                {
                    new MauiReactor.Label(item.Name)
                        .FontSize(14)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                        .VCenter()
                        .GridRow(0)
                        .GridColumn(0),

                    new MauiReactor.Label(PosFormat.Money(item.Price, currency))
                        .FontSize(14)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.Primary)
                        .VCenter()
                        .Margin(8, 0, 0, 0)
                        .GridRow(0)
                        .GridColumn(1),

                    new MauiReactor.Label(metaText)
                        .FontSize(11)
                        .TextColor(PosColors.TextSecondary)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                        .VCenter()
                        .GridRow(1)
                        .GridColumn(0),

                    new MauiReactor.Label(stockText)
                        .FontSize(10)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(stockFg)
                        .BackgroundColor(stockBg)
                        .Padding(7, 3)
                        .VCenter()
                        .Margin(8, 0, 0, 0)
                        .GridRow(1)
                        .GridColumn(1)
                }.Rows("Auto,Auto").Columns("*,Auto").RowSpacing(4),
                onTap,
                padding: new Thickness(12, 9),
                cornerRadius: 12
            ).HeightRequest(66);
        }

        return PosUi.ClickableCard(
            new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.HStack
                    {
                        new MauiReactor.Label(item.Name)
                            .FontSize(14)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary)
                            .LineBreakMode(LineBreakMode.TailTruncation),
                        item.Category is not null
                            ? new MauiReactor.Label(item.Category)
                                .FontSize(11)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextSecondary)
                                .BackgroundColor(PosColors.SurfaceMuted)
                                .Padding(7, 2)
                            : new MauiReactor.BoxView().WidthRequest(0),
                        isLow
                            ? new MauiReactor.Label("LOW")
                                .FontSize(10)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.WarningText)
                                .BackgroundColor(PosColors.WarningSoft)
                                .Padding(6, 2)
                            : new MauiReactor.BoxView().WidthRequest(0)
                    }.Spacing(8),
                    new MauiReactor.Label($"{item.Supplier}{(string.IsNullOrWhiteSpace(item.Barcode) ? $" · #{item.Id}" : $" · {item.Barcode} · #{item.Id}")}")
                        .FontSize(12)
                        .TextColor(PosColors.TextSecondary)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                }.Spacing(3).VCenter().GridColumn(0),

                new MauiReactor.VStack
                {
                    new MauiReactor.Label(PosFormat.Money(item.Price, currency))
                        .FontSize(15)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .HEnd(),
                    item.Cost is not null
                        ? new MauiReactor.Label($"Cost {PosFormat.Money(item.Cost.Value, currency)}")
                            .FontSize(11)
                            .TextColor(PosColors.TextMuted)
                            .HEnd()
                        : new MauiReactor.BoxView().HeightRequest(0)
                }.VCenter().GridColumn(1).Margin(12, 0),

                new MauiReactor.Label(stockText)
                    .FontSize(11)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(stockFg)
                    .BackgroundColor(stockBg)
                    .Padding(9, 4)
                    .VCenter()
                    .GridColumn(2)
            }.Rows("Auto").Columns("*,Auto,Auto"),
            onTap,
            padding: new Thickness(14, 10),
            cornerRadius: 12
        ).HeightRequest(68);
    }

    private static VisualNode RenderDetailModal(
        ItemRow? preview,
        ItemDetail? detail,
        bool loading,
        string currency,
        bool canManage,
        bool canAdjust,
        string detailMode,
        Action<string> setDetailMode,
        string editName,
        Action<string> setEditName,
        string editBarcode,
        Action<string> setEditBarcode,
        string editPrice,
        Action<string> setEditPrice,
        string editCost,
        Action<string> setEditCost,
        string editReorder,
        Action<string> setEditReorder,
        string editDescription,
        Action<string> setEditDescription,
        string editCategoryName,
        string editSupplierName,
        Action onPickEditCategory,
        Action onPickEditSupplier,
        bool savingEdit,
        Action onSaveEdit,
        string adjustLocationName,
        Action onPickAdjustLocation,
        string adjustQtyText,
        Action<string> setAdjustQtyText,
        StockAdjustmentReason adjustReason,
        Action<StockAdjustmentReason> setAdjustReason,
        string adjustNotes,
        Action<string> setAdjustNotes,
        bool savingAdjust,
        Action onApplyAdjust,
        Action onClose)
    {
        var item = detail?.Item ?? preview;
        if (item is null)
        {
            return PosUi.LoadingBox("Loading product details…");
        }

        return new MauiReactor.VStack
        {
            new MauiReactor.Label($"{item.Category ?? "Uncategorized"} · {item.Supplier} · {item.Barcode ?? "No barcode"}")
                .FontSize(12)
                .TextColor(PosColors.TextSecondary),

            new MauiReactor.HStack
            {
                PosUi.Pill($"Price: {PosFormat.Money(item.Price, currency)}", PosColors.PrimarySoft, PosColors.Primary),
                item.Cost is not null
                    ? PosUi.Pill($"Cost: {PosFormat.Money(item.Cost.Value, currency)}", PosColors.SurfaceMuted, PosColors.TextSecondary)
                    : new MauiReactor.BoxView().WidthRequest(0),
                PosUi.Pill($"Stock: {item.Stock:0.##} {item.Unit}", PosColors.SuccessSoft, PosColors.SuccessText)
            }.Spacing(8),

            loading
                ? PosUi.LoadingBox("Loading locations and movement history…")
                : detail is null
                    ? new MauiReactor.BoxView().HeightRequest(0)
                    : new MauiReactor.VStack
                    {
                        detailMode == "edit"
                            ? PosUi.Card(
                                new MauiReactor.VStack
                                {
                                    PosUi.InputField("Item Name", editName, setEditName),
                                    new MauiReactor.Grid
                                    {
                                        PosUi.InputField("Barcode", editBarcode, setEditBarcode)
                                            .GridColumn(0).Margin(0, 0, 6, 0),
                                        PosUi.InputField("Reorder Level", editReorder, setEditReorder, "0", keyboard: Keyboard.Numeric)
                                            .GridColumn(1).Margin(6, 0, 0, 0)
                                    }.Rows("Auto").Columns("*,*"),
                                    new MauiReactor.Grid
                                    {
                                        PosUi.InputField("Selling Price", editPrice, setEditPrice, "0.00", keyboard: Keyboard.Numeric)
                                            .GridColumn(0).Margin(0, 0, 6, 0),
                                        PosUi.InputField("Cost Price", editCost, setEditCost, "0.00", keyboard: Keyboard.Numeric)
                                            .GridColumn(1).Margin(6, 0, 0, 0)
                                    }.Rows("Auto").Columns("*,*"),
                                    new MauiReactor.Grid
                                    {
                                        PosUi.SelectorField("Category", editCategoryName, null, onPickEditCategory)
                                            .GridColumn(0).Margin(0, 0, 6, 0),
                                        PosUi.SelectorField("Default Supplier", editSupplierName, null, onPickEditSupplier)
                                            .GridColumn(1).Margin(6, 0, 0, 0)
                                    }.Rows("Auto").Columns("*,*"),
                                    PosUi.InputField("Description", editDescription, setEditDescription, "Product description"),
                                    new MauiReactor.HStack
                                    {
                                        PosUi.SecondaryButton("Cancel", () => setDetailMode("view")),
                                        PosUi.PrimaryButton(savingEdit ? "Saving…" : "Save Changes", onSaveEdit, !savingEdit, PosColors.Success)
                                    }.Spacing(8).HEnd()
                                }.Spacing(10),
                                background: PosColors.Background
                              )
                            : detailMode == "adjust"
                                ? PosUi.Card(
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label("Quick Stock Adjustment")
                                            .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                                        PosUi.SelectorField("Location", adjustLocationName, null, onPickAdjustLocation),
                                        new MauiReactor.Grid
                                        {
                                            PosUi.InputField("Quantity Change (+/-)", adjustQtyText, setAdjustQtyText, "e.g. +10 or -2", keyboard: Keyboard.Numeric)
                                                .GridColumn(0).Margin(0, 0, 8, 0),
                                            new MauiReactor.HStack
                                            {
                                                PosUi.ChipButton("+1", false, () => setAdjustQtyText("1")),
                                                PosUi.ChipButton("+5", false, () => setAdjustQtyText("5")),
                                                PosUi.ChipButton("-1", false, () => setAdjustQtyText("-1"))
                                            }.Spacing(4).VEnd().GridColumn(1)
                                        }.Rows("Auto").Columns("*,Auto"),
                                        new MauiReactor.Label("REASON").FontSize(10).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextMuted),
                                        new MauiReactor.ScrollView(
                                            HStack(
                                                new[]
                                                {
                                                    (StockAdjustmentReason.OpeningOrFound, "Found / Opening"),
                                                    (StockAdjustmentReason.Damaged, "Damaged"),
                                                    (StockAdjustmentReason.Expired, "Expired"),
                                                    (StockAdjustmentReason.LossShrinkage, "Shrinkage"),
                                                    (StockAdjustmentReason.StoreUse, "Store Use"),
                                                    (StockAdjustmentReason.PromotionalGift, "Promo Gift")
                                                }.Select(r => PosUi.ChipButton(r.Item2, adjustReason == r.Item1, () => setAdjustReason(r.Item1))).ToArray()
                                            ).Spacing(6)
                                        ).Orientation(ScrollOrientation.Horizontal),
                                        PosUi.InputField("Notes (required)", adjustNotes, setAdjustNotes, "Reason for stock count correction"),
                                        new MauiReactor.HStack
                                        {
                                            PosUi.SecondaryButton("Cancel", () => setDetailMode("view")),
                                            PosUi.PrimaryButton(savingAdjust ? "Applying…" : "Apply Adjustment", onApplyAdjust, !savingAdjust, PosColors.Warning)
                                        }.Spacing(8).HEnd()
                                    }.Spacing(10),
                                    background: PosColors.Background
                                  )
                                : new MauiReactor.VStack
                                {
                                    !string.IsNullOrWhiteSpace(detail.Item.Barcode)
                                        ? PosShinyWidgets.ProductBarcode(detail.Item.Barcode)
                                        : new MauiReactor.BoxView().HeightRequest(0),

                                    !string.IsNullOrWhiteSpace(detail.Description)
                                        ? new MauiReactor.Label(detail.Description).FontSize(13).TextColor(PosColors.TextSecondary)
                                        : new MauiReactor.BoxView().HeightRequest(0),

                                    detail.Locations.Count > 0
                                        ? new MauiReactor.VStack
                                        {
                                            new MauiReactor.Label("Stock by Location")
                                                .FontSize(12)
                                                .FontAttributes(FontAttributes.Bold)
                                                .TextColor(PosColors.TextSecondary),
                                            VStack(
                                                detail.Locations.Select(loc =>
                                                    new MauiReactor.Grid
                                                    {
                                                        new MauiReactor.Label(loc.Name).FontSize(13).TextColor(PosColors.TextPrimary).GridColumn(0),
                                                        new MauiReactor.Label($"{loc.Quantity:0.##} {detail.Item.Unit}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(1)
                                                    }.Rows("Auto").Columns("*,Auto")
                                                ).ToArray()
                                            ).Spacing(4)
                                          }.Spacing(6)
                                        : new MauiReactor.BoxView().HeightRequest(0),

                                    detail.History.Count > 0
                                        ? new MauiReactor.VStack
                                        {
                                            new MauiReactor.Label("Recent Stock Movements")
                                                .FontSize(12)
                                                .FontAttributes(FontAttributes.Bold)
                                                .TextColor(PosColors.TextSecondary),
                                            VStack(
                                                detail.History.Take(10).Select(ev =>
                                                    new MauiReactor.Grid
                                                    {
                                                        new MauiReactor.VStack
                                                        {
                                                            new MauiReactor.Label($"{PosFormat.MovementLabel(ev.Type)} · {ev.Location}")
                                                                .FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                                                            new MauiReactor.Label(ev.At.LocalDateTime.ToString("dd MMM HH:mm") + (ev.Notes is not null ? $" · {ev.Notes}" : ""))
                                                                .FontSize(11).TextColor(PosColors.TextMuted)
                                                        }.GridColumn(0),
                                                        new MauiReactor.Label(ev.Quantity >= 0 ? $"+{ev.Quantity:0.##}" : $"{ev.Quantity:0.##}")
                                                            .FontSize(13)
                                                            .FontAttributes(FontAttributes.Bold)
                                                            .TextColor(ev.Quantity >= 0 ? PosColors.SuccessText : PosColors.DangerText)
                                                            .VCenter().GridColumn(1)
                                                    }.Rows("Auto").Columns("*,Auto")
                                                ).ToArray()
                                            ).Spacing(6)
                                          }.Spacing(6)
                                        : new MauiReactor.Label("No movement history recorded yet.").FontSize(12).TextColor(PosColors.TextMuted)
                                  }.Spacing(10),

                        new MauiReactor.HStack
                        {
                            canAdjust && !detail.Item.IsNonStocked && detailMode == "view"
                                ? PosUi.SecondaryButton("Adjust Stock", () => setDetailMode("adjust"))
                                : new MauiReactor.BoxView().WidthRequest(0),
                            canManage && detailMode == "view"
                                ? PosUi.SecondaryButton("Edit Item", () => setDetailMode("edit"))
                                : new MauiReactor.BoxView().WidthRequest(0),
                            PosUi.SecondaryButton("Close", onClose)
                        }.Spacing(8).HEnd()
                      }.Spacing(12)
        }.Spacing(12);
    }
}
