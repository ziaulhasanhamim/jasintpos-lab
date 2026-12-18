using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed record PosCartLine(SalesProduct Product, decimal Quantity, decimal UnitPrice)
{
    public decimal LineTotal => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
}

public sealed class PosPage(AuthUserResponse user, bool isCompact = false) : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var currency = user.CurrencyCode;

        var (options, setOptions) = UseState<SalesOptions?>(null);
        var (categories, setCategories) = UseState<IReadOnlyList<Lookup>>([]);
        var (locationId, setLocationId) = UseState(0);
        var (customerId, setCustomerId) = UseState<int?>(null);
        var (customerSummary, setCustomerSummary) = UseState<CustomerOption?>(null);

        var (search, setSearch) = UseState("");
        var (categoryId, setCategoryId) = UseState<int?>(null);
        var (inStockOnly, setInStockOnly) = UseState(false);
        var (sortBy, setSortBy) = UseState("name");
        var (page, setPage) = UseState(1);
        var (pageSize, setPageSize) = UseState(18);
        var (totalCount, setTotalCount) = UseState(0);
        var (products, setProducts) = UseState<IReadOnlyList<SalesProduct>>([]);

        var (cart, updateCart) = UseReducer<IReadOnlyList<PosCartLine>>([]);
        var (requestId, setRequestId) = UseState(Guid.NewGuid());
        var (discountText, setDiscountText) = UseState("");
        var (paymentMethod, setPaymentMethod) = UseState(PaymentMethod.Cash);
        var (tenderedText, setTenderedText) = UseState("");
        var (notes, setNotes) = UseState("");

        var (loading, setLoading) = UseState(true);
        var (searching, setSearching) = UseState(false);
        var (submitting, setSubmitting) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (optionsTick, setOptionsTick) = UseState(0);

        var (completedBill, setCompletedBill) = UseState<SaleBill?>(null);
        var (showCustomerModal, setShowCustomerModal) = UseState(false);
        var (newCustomerName, setNewCustomerName) = UseState("");
        var (newCustomerPhone, setNewCustomerPhone) = UseState("");
        var (savingCustomer, setSavingCustomer) = UseState(false);
        var (showDraftsModal, setShowDraftsModal) = UseState(false);
        var (showReceiptLookupModal, setShowReceiptLookupModal) = UseState(false);
        var (receiptLookupText, setReceiptLookupText) = UseState("");
        var (lookingUpReceipt, setLookingUpReceipt) = UseState(false);
        var (pickerMode, setPickerMode) = UseState<string?>(null);
        var (compactPane, setCompactPane) = UseState("catalog");

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadOptionsAsync(api, locationId, setOptions, setCategories, setLocationId, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, optionsTick);

        UseEffect(() =>
        {
            if (locationId <= 0) return () => { };
            var cts = new CancellationTokenSource();
            _ = LoadCatalogAsync(api, locationId, search, categoryId, inStockOnly, sortBy, page, pageSize, setProducts, setTotalCount, setSearching, setError, cts.Token);
            return () => cts.Cancel();
        }, locationId, search, categoryId, inStockOnly, sortBy, page, pageSize, optionsTick);

        var subtotal = UseMemo(() => cart.Sum(l => l.LineTotal), cart);
        var discount = UseMemo(() =>
            decimal.TryParse(discountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) && d >= 0 ? d : 0m,
            discountText);
        var netTotal = UseMemo(() => Math.Max(0m, subtotal - discount), subtotal, discount);
        var tendered = UseMemo(() =>
            string.IsNullOrWhiteSpace(tenderedText)
                ? netTotal
                : (decimal.TryParse(tenderedText, NumberStyles.Number, CultureInfo.InvariantCulture, out var t) && t >= 0 ? t : 0m),
            tenderedText, netTotal);
        var changeDue = Math.Max(0m, tendered - netTotal);
        var balanceDue = Math.Max(0m, netTotal - tendered);

        var selectedCustomer = customerSummary ?? options?.Customers.FirstOrDefault(c => c.Id == customerId);
        var selectedLocation = options?.Locations.FirstOrDefault(l => l.Id == locationId);
        var selectedLocationOpen = options?.OpenLocationIds.Contains(locationId) == true;
        var selectedCategoryName = categoryId is null
            ? "All Categories"
            : categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "Category";
        var canComplete = !submitting && cart.Count > 0;
        var cartByProductId = cart.ToDictionary(l => l.Product.Id, l => l.Quantity);

        var registerField = PosUi.SelectorField(
            "Store Register / Location",
            selectedLocation?.Name ?? "Select location…",
            locationId <= 0 ? null : (selectedLocationOpen ? "Cash drawer active" : "Cash drawer closed — check Operations"),
            () => setPickerMode("location"),
            isActiveFilter: !selectedLocationOpen && locationId > 0);

        var topButtons = HStack(
            PosUi.SecondaryButton("Find Receipt", () => setShowReceiptLookupModal(true)),
            options is not null && options.Drafts.Length > 0
                ? PosUi.SecondaryButton($"Drafts ({options.Drafts.Length})", () => setShowDraftsModal(true))
                : BoxView().WidthRequest(0),
            PosUi.SecondaryButton("Clear", () => ResetSale(
                updateCart, setRequestId, setCustomerId, setCustomerSummary,
                setDiscountText, setTenderedText, setNotes, setPaymentMethod, setError), cart.Count > 0)
        ).Spacing(6);

        var topBar = PosUi.Card(
            isCompact
                ? (VisualNode)VStack(
                    registerField,
                    ScrollView(topButtons).Orientation(ScrollOrientation.Horizontal)
                  ).Spacing(8)
                : Grid("Auto", "*,Auto",
                    registerField.GridColumn(0).Margin(0, 0, 10, 0),
                    topButtons.VCenter().GridColumn(1)
                  ),
            padding: new Thickness(isCompact ? 10 : 12, isCompact ? 8 : 10)
        );

        var openAltId = options?.OpenLocationIds.FirstOrDefault(id => id != locationId && options.Locations.Any(l => l.Id == id)) ?? 0;
        var openAltName = options?.Locations.FirstOrDefault(l => l.Id == openAltId)?.Name;

        var alertsBlock = VStack(
            locationId > 0 && options is not null && !selectedLocationOpen
                ? PosUi.Card(
                    Grid("Auto", "*,Auto",
                        VStack(
                            Label($"Cash drawer is closed at {selectedLocation?.Name ?? "this location"}.")
                                .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.WarningText),
                            Label("Cash sales require an active drawer or select a location with an open drawer.")
                                .FontSize(12).TextColor(PosColors.TextSecondary)
                        ).GridColumn(0),
                        openAltId > 0 && openAltName is not null
                            ? PosUi.PrimaryButton($"Switch to {openAltName}", () => { setLocationId(openAltId); setPage(1); }, bg: PosColors.Warning)
                                .GridColumn(1).Margin(10, 0, 0, 0)
                            : BoxView().WidthRequest(0).GridColumn(1)
                    ),
                    padding: new Thickness(12, 8),
                    background: PosColors.WarningSoft,
                    stroke: PosColors.WarningBorder)
                : BoxView().HeightRequest(0),
            error is not null ? PosUi.Banner(error, isError: true, () => setError(null)) : BoxView().HeightRequest(0),
            notice is not null ? PosUi.Banner(notice, isError: false, () => setNotice(null)) : BoxView().HeightRequest(0)
        ).Spacing(6);

        var searchBarRow = Grid("Auto", "*,Auto",
            PosUi.SearchInput(
                search,
                v => { setSearch(v); setPage(1); },
                isCompact ? "Search or scan barcode…" : "Search product, SKU, or scan barcode (Enter to add)…",
                () => _ = HandleBarcodeOrSearchEnterAsync(
                    api, locationId, search, products,
                    p => AddProductToCart(p, updateCart, setError),
                    setSearch, setPage, setError)).GridColumn(0),
            searching
                ? ActivityIndicator().IsRunning(true).HeightRequest(20).WidthRequest(20).VCenter().GridColumn(1).Margin(8, 0, 0, 0)
                : BoxView().WidthRequest(0).GridColumn(1)
        );
        var categoryFilterField = PosUi.SelectorField(
            "Category",
            selectedCategoryName,
            null,
            () => setPickerMode("category"),
            categoryId is not null ? () => { setCategoryId(null); setPage(1); } : null,
            categoryId is not null);

        var catalogPane = Grid("Auto,Auto,*,Auto", "*",
            isCompact
                ? (VisualNode)VStack(searchBarRow, categoryFilterField).Spacing(6).GridRow(0).Margin(0, 0, 0, 8)
                : Grid("Auto", "*,210",
                    searchBarRow.GridColumn(0).Margin(0, 0, 8, 0),
                    categoryFilterField.GridColumn(1)
                  ).GridRow(0).Margin(0, 0, 0, 8),

            ScrollView(
                HStack(
                    PosUi.ChipButton("In Stock Only", inStockOnly, () => { setInStockOnly(!inStockOnly); setPage(1); }, PosColors.Success),
                    BoxView().WidthRequest(1).HeightRequest(20).Color(PosColors.BorderStrong).Margin(2, 0),
                    PosUi.ChipButton("Name A–Z", sortBy == "name", () => { setSortBy("name"); setPage(1); }),
                    PosUi.ChipButton("Price ↑", sortBy == "price", () => { setSortBy("price"); setPage(1); }),
                    PosUi.ChipButton("Price ↓", sortBy == "price-desc", () => { setSortBy("price-desc"); setPage(1); }),
                    PosUi.ChipButton("Stock ↓", sortBy == "stock-desc", () => { setSortBy("stock-desc"); setPage(1); })
                ).Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal).GridRow(1).Margin(0, 0, 0, 8),

            (loading && options is null
                ? PosUi.LoadingBox("Loading POS catalog…")
                : ScrollView(
                    products.Count == 0
                        ? PosUi.EmptyCard("No matching products", "Try another search keyword, category, or turn off 'In Stock Only'.")
                        : RenderProductGrid(products, cartByProductId, currency, isCompact, p => AddProductToCart(p, updateCart, setError))
                  )).GridRow(2),

            PosUi.PaginationBar(
                page, pageSize, totalCount, setPage,
                newSize => { setPageSize(newSize); setPage(1); },
                [12, 18, 30],
                isCompact)
                .GridRow(3).Margin(0, 8, 0, 0)
        );

        var customerBlock = VStack(
            PosUi.SelectorField(
                "Customer",
                selectedCustomer is null ? "Walk-in Customer" : selectedCustomer.Name,
                selectedCustomer is null
                    ? "Tap to search & pick a customer account"
                    : $"{selectedCustomer.Phone ?? "No phone"} · Bal: {PosFormat.Money(selectedCustomer.Balance, currency)}",
                () => setPickerMode("customer"),
                selectedCustomer is not null ? () => { setCustomerId(null); setCustomerSummary(null); } : null,
                selectedCustomer is not null),

            PosUi.SecondaryButton("+ New Customer", () => setShowCustomerModal(true)).HStart(),
            BoxView().HeightRequest(1).Color(PosColors.Border)
        ).Spacing(8);

        var cartItemsBlock = cart.Count == 0
            ? VStack(
                Label("Cart is empty")
                    .FontSize(15)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextSecondary)
                    .HCenter(),
                Label("Tap a product on the left or scan a barcode.")
                    .FontSize(12)
                    .TextColor(PosColors.TextMuted)
                    .HCenter()
                    .HorizontalTextAlignment(TextAlignment.Center)
              ).Spacing(4).VCenter().Padding(16, isCompact ? 24 : 48)
            : VStack(
                cart.Select(line => RenderCartLine(
                    line,
                    currency,
                    delta => UpdateLineQty(line.Product.Id, delta, updateCart, setError),
                    () => RemoveLine(line.Product.Id, updateCart))).ToArray()
              ).Spacing(8).Padding(0, 4);

        var paymentControlsBlock = VStack(
            BoxView().HeightRequest(1).Color(PosColors.Border),

            ScrollView(
                HStack(
                    new[]
                    {
                        PaymentMethod.Cash,
                        PaymentMethod.Card,
                        PaymentMethod.MobileWallet,
                        PaymentMethod.BankTransfer
                    }.Select(m => PosUi.ChipButton(
                        PosFormat.PaymentMethodLabel(m),
                        paymentMethod == m,
                        () => setPaymentMethod(m))).ToArray()
                ).Spacing(6)
            ).Orientation(ScrollOrientation.Horizontal),

            Grid("Auto", "*,*",
                PosUi.InputField("Discount", discountText, setDiscountText, "0.00", keyboard: Keyboard.Numeric)
                    .GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.InputField("Paid / Tendered", tenderedText, setTenderedText, $"{netTotal:0.##}", keyboard: Keyboard.Numeric)
                    .GridColumn(1).Margin(6, 0, 0, 0)
            ),

            cart.Count > 0 && paymentMethod == PaymentMethod.Cash
                ? ScrollView(
                    HStack(
                        PosUi.ChipButton("Exact", string.IsNullOrWhiteSpace(tenderedText) || tendered == netTotal, () => setTenderedText("")),
                        PosUi.ChipButton("+100", false, () => setTenderedText((tendered + 100m).ToString("0.##", CultureInfo.InvariantCulture))),
                        PosUi.ChipButton("+500", false, () => setTenderedText((tendered + 500m).ToString("0.##", CultureInfo.InvariantCulture))),
                        PosUi.ChipButton("+1000", false, () => setTenderedText((tendered + 1000m).ToString("0.##", CultureInfo.InvariantCulture))),
                        PosUi.ChipButton("Due (0 Paid)", tendered == 0 && !string.IsNullOrWhiteSpace(tenderedText), () => setTenderedText("0"))
                    ).Spacing(6)
                  ).Orientation(ScrollOrientation.Horizontal)
                : BoxView().HeightRequest(0),

            PosUi.InputField("Sale Note (Optional)", notes, setNotes, "Optional customer note or reference")
        ).Spacing(8);

        var checkoutActionBlock = VStack(
            VStack(
                SummaryRow("Subtotal", PosFormat.Money(subtotal, currency)),
                discount > 0 ? SummaryRow("Discount", $"-{PosFormat.Money(discount, currency)}", PosColors.Danger) : BoxView().HeightRequest(0),
                SummaryRow("Total", PosFormat.Money(netTotal, currency), PosColors.TextPrimary, bold: true, fontSize: 16),
                changeDue > 0 ? SummaryRow("Change", PosFormat.Money(changeDue, currency), PosColors.Success) : BoxView().HeightRequest(0),
                balanceDue > 0 ? SummaryRow("Customer Due", PosFormat.Money(balanceDue, currency), PosColors.Warning) : BoxView().HeightRequest(0)
            ).Spacing(4),

            Grid("Auto", "Auto,*",
                PosUi.SecondaryButton("Hold", () => _ = SubmitSaleAsync(
                    api, user, options, requestId, locationId, customerId, cart,
                    discount, tendered, paymentMethod, notes, false, submitting, optionsTick, currency,
                    setSubmitting, setError, setNotice, setCompletedBill, setOptionsTick,
                    () => ResetSale(updateCart, setRequestId, setCustomerId, setCustomerSummary,
                        setDiscountText, setTenderedText, setNotes, setPaymentMethod, setError)), !submitting && cart.Count > 0)
                    .GridColumn(0).Margin(0, 0, 8, 0),
                PosUi.PrimaryButton(
                    submitting ? "Processing…" : $"Complete · {PosFormat.Money(netTotal, currency)}",
                    () => _ = SubmitSaleAsync(
                        api, user, options, requestId, locationId, customerId, cart,
                        discount, tendered, paymentMethod, notes, true, submitting, optionsTick, currency,
                        setSubmitting, setError, setNotice, setCompletedBill, setOptionsTick,
                        () => ResetSale(updateCart, setRequestId, setCustomerId, setCustomerSummary,
                            setDiscountText, setTenderedText, setNotes, setPaymentMethod, setError)),
                    canComplete,
                    PosColors.Success)
                    .GridColumn(1)
            )
        ).Spacing(8);

        var cartPane = PosUi.Card(
            isCompact
                ? Grid("*,Auto", "*",
                    ScrollView(
                        VStack(
                            customerBlock,
                            cartItemsBlock,
                            paymentControlsBlock
                        ).Spacing(10).Padding(0, 0, 0, 8)
                    ).GridRow(0),
                    VStack(
                        BoxView().HeightRequest(1).Color(PosColors.Border),
                        checkoutActionBlock
                    ).Spacing(8).GridRow(1)
                  )
                : Grid("Auto,*,Auto", "*",
                    customerBlock.GridRow(0),
                    ScrollView(cartItemsBlock).GridRow(1),
                    VStack(paymentControlsBlock, checkoutActionBlock).Spacing(8).GridRow(2)
                  ),
            padding: new Thickness(isCompact ? 12 : 14)
        );

        VisualNode workspace = isCompact
            ? Grid("Auto,Auto,Auto,*", "*",
                topBar.GridRow(0).Margin(14, 12, 14, 8),
                alertsBlock.GridRow(1).Margin(14, 0, 14, 6),
                HStack(
                    PosUi.ChipButton("Catalog", compactPane == "catalog", () => setCompactPane("catalog")),
                    PosUi.ChipButton($"Cart ({cart.Count}) · {PosFormat.Money(netTotal, currency)}", compactPane == "cart", () => setCompactPane("cart"), PosColors.Success)
                ).Spacing(8).GridRow(2).Margin(14, 0, 14, 8),
                compactPane == "cart"
                    ? (VisualNode)cartPane.GridRow(3).Margin(14, 0, 14, 14)
                    : catalogPane.GridRow(3).Margin(14, 0, 14, 14)
              )
            : Grid("Auto,Auto,*", "*,395",
                topBar.GridRow(0).GridColumnSpan(2).Margin(16, 14, 16, 8),
                alertsBlock.GridRow(1).GridColumnSpan(2).Margin(16, 0, 16, 8),
                catalogPane.GridRow(2).GridColumn(0).Margin(16, 0, 8, 16),
                cartPane.GridRow(2).GridColumn(1).Margin(8, 0, 16, 16)
              );

        return Grid("*", "*",
            workspace,

            completedBill is not null
                ? PosUi.ModalOverlay(
                    RenderBillModal(completedBill, currency, () => setCompletedBill(null)),
                    () => setCompletedBill(null),
                    title: $"Receipt {completedBill.Number}")
                : BoxView().WidthRequest(0),

            showReceiptLookupModal
                ? RenderReceiptLookupModal(
                    receiptLookupText, setReceiptLookupText, lookingUpReceipt,
                    () => _ = LookupReceiptAsync(api, receiptLookupText, lookingUpReceipt,
                        setLookingUpReceipt, setError, setShowReceiptLookupModal, setReceiptLookupText, setCompletedBill),
                    () => setShowReceiptLookupModal(false))
                : BoxView().WidthRequest(0),

            showCustomerModal
                ? RenderNewCustomerModal(
                    newCustomerName, setNewCustomerName, newCustomerPhone, setNewCustomerPhone, savingCustomer,
                    () => _ = CreateQuickCustomerAsync(api, optionsTick, savingCustomer, newCustomerName, newCustomerPhone,
                        setSavingCustomer, setError, setShowCustomerModal, setNewCustomerName, setNewCustomerPhone,
                        setCustomerId, setCustomerSummary, setOptionsTick, setNotice),
                    () => setShowCustomerModal(false))
                : BoxView().WidthRequest(0),

            showDraftsModal && options is not null
                ? RenderDraftsModal(
                    options, currency,
                    draftId => _ = LoadDraftAsync(api, options, draftId, setShowDraftsModal, setError, setRequestId,
                        setLocationId, setCustomerId, setCustomerSummary, setDiscountText, setNotes,
                        setPaymentMethod, setTenderedText, updateCart, setNotice),
                    draftId => _ = DiscardDraftAsync(api, optionsTick, draftId, setError, setNotice, setOptionsTick),
                    () => setShowDraftsModal(false))
                : BoxView().WidthRequest(0),

            RenderPickerOverlay(
                api, currency, pickerMode, options, categories, locationId, categoryId, customerId,
                setLocationId, setCategoryId, setCustomerId, setCustomerSummary,
                setPage, setPickerMode, setShowCustomerModal)
        );
    }

    private static async Task LoadOptionsAsync(
        PosApiClient api,
        int locationId,
        Action<SalesOptions?> setOptions,
        Action<IReadOnlyList<Lookup>> setCategories,
        Action<int> setLocationId,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            var loaded = await api.GetSalesOptionsAsync(ct);
            var cats = await api.GetCategoriesAsync(ct);
            if (ct.IsCancellationRequested) return;
            setOptions(loaded);
            setCategories(cats);

            if (locationId == 0 || !loaded.Locations.Any(l => l.Id == locationId))
            {
                var defaultIsOpen = loaded.DefaultLocationId.HasValue
                    && loaded.OpenLocationIds.Contains(loaded.DefaultLocationId.Value);
                var initialLoc = defaultIsOpen
                    ? loaded.DefaultLocationId!.Value
                    : loaded.OpenLocationIds.FirstOrDefault(id => loaded.Locations.Any(l => l.Id == id));
                if (initialLoc == 0)
                {
                    initialLoc = loaded.DefaultLocationId ?? loaded.Locations.FirstOrDefault()?.Id ?? 0;
                }
                setLocationId(initialLoc);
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

    private static async Task LoadCatalogAsync(
        PosApiClient api,
        int locationId,
        string search,
        int? categoryId,
        bool inStockOnly,
        string sortBy,
        int page,
        int pageSize,
        Action<IReadOnlyList<SalesProduct>> setProducts,
        Action<int> setTotalCount,
        Action<bool> setSearching,
        Action<string?> setError,
        CancellationToken ct)
    {
        setSearching(true);
        try
        {
            await Task.Delay(120, ct);
            var res = await api.GetSalesCatalogAsync(locationId, search, categoryId, inStockOnly, sortBy, page, pageSize, ct);
            if (!ct.IsCancellationRequested)
            {
                setProducts(res.Items);
                setTotalCount(res.Pagination.Total);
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

    private static void AddProductToCart(
        SalesProduct product,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action<string?> setError)
    {
        if (!product.IsNonStocked && product.Available <= 0)
        {
            setError($"'{product.Name}' is out of stock at this location.");
            return;
        }
        setError(null);
        updateCart(current =>
        {
            var idx = -1;
            for (var i = 0; i < current.Count; i++)
            {
                if (current[i].Product.Id == product.Id)
                {
                    idx = i;
                    break;
                }
            }
            if (idx >= 0)
            {
                var existing = current[idx];
                var nextQty = existing.Quantity + 1;
                if (!product.IsNonStocked && nextQty > product.Available)
                {
                    setError($"Only {product.Available:N0} {product.Unit} available for {product.Name}.");
                    return current;
                }
                var copy = current.ToList();
                copy[idx] = existing with { Quantity = nextQty };
                return copy;
            }
            return [.. current, new PosCartLine(product, 1m, product.Price)];
        });
    }

    private static void UpdateLineQty(
        int productId,
        decimal delta,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action<string?> setError)
    {
        updateCart(current =>
        {
            var list = current.ToList();
            var idx = list.FindIndex(l => l.Product.Id == productId);
            if (idx < 0) return current;
            var line = list[idx];
            var nextQty = line.Quantity + delta;
            if (nextQty <= 0)
            {
                list.RemoveAt(idx);
                return list;
            }
            if (!line.Product.IsNonStocked && nextQty > line.Product.Available)
            {
                setError($"Max available stock for {line.Product.Name} is {line.Product.Available:0.##}.");
                return current;
            }
            list[idx] = line with { Quantity = nextQty };
            return list;
        });
    }

    private static void RemoveLine(
        int productId,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart) =>
        updateCart(current => current.Where(l => l.Product.Id != productId).ToList());

    private static void ResetSale(
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action<Guid> setRequestId,
        Action<int?> setCustomerId,
        Action<CustomerOption?> setCustomerSummary,
        Action<string> setDiscountText,
        Action<string> setTenderedText,
        Action<string> setNotes,
        Action<PaymentMethod> setPaymentMethod,
        Action<string?> setError)
    {
        updateCart(_ => []);
        setRequestId(Guid.NewGuid());
        setCustomerId(null);
        setCustomerSummary(null);
        setDiscountText("");
        setTenderedText("");
        setNotes("");
        setPaymentMethod(PaymentMethod.Cash);
        setError(null);
    }

    private static async Task HandleBarcodeOrSearchEnterAsync(
        PosApiClient api,
        int locationId,
        string search,
        IReadOnlyList<SalesProduct> products,
        Action<SalesProduct> addProduct,
        Action<string> setSearch,
        Action<int> setPage,
        Action<string?> setError)
    {
        var term = search.Trim();
        if (string.IsNullOrWhiteSpace(term) || locationId <= 0) return;

        var matches = products;
        var exact = matches.FirstOrDefault(p => string.Equals(p.Barcode, term, StringComparison.OrdinalIgnoreCase));
        if (exact is null)
        {
            try
            {
                matches = await api.SearchSalesItemsAsync(locationId, term);
                exact = matches.FirstOrDefault(p => string.Equals(p.Barcode, term, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                setError(ex.Message);
                return;
            }
        }

        if (exact is not null)
        {
            addProduct(exact);
            setSearch("");
            setPage(1);
            return;
        }
        if (matches.Count == 1)
        {
            addProduct(matches[0]);
            setSearch("");
            setPage(1);
        }
    }

    private static async Task SubmitSaleAsync(
        PosApiClient api,
        AuthUserResponse user,
        SalesOptions? options,
        Guid requestId,
        int locationId,
        int? customerId,
        IReadOnlyList<PosCartLine> cart,
        decimal discount,
        decimal tendered,
        PaymentMethod paymentMethod,
        string notes,
        bool complete,
        bool submitting,
        int optionsTick,
        string currency,
        Action<bool> setSubmitting,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<SaleBill?> setCompletedBill,
        Action<int> setOptionsTick,
        Action resetSale)
    {
        if (submitting) return;
        if (locationId <= 0)
        {
            setError("Select a store location first.");
            return;
        }
        if (cart.Count == 0)
        {
            setError("Add at least one item to the cart.");
            return;
        }
        if (discount > 0 && !user.HasPolicy(PosPolicies.ApplyDiscount))
        {
            setError("Your account does not have permission to apply discounts.");
            return;
        }

        setSubmitting(true);
        setError(null);
        setNotice(null);
        try
        {
            var command = new SalesCommand(
                requestId,
                locationId,
                customerId,
                cart.Select(l => new SalesLine(l.Product.Id, l.Quantity, l.UnitPrice)).ToArray(),
                discount,
                tendered,
                paymentMethod,
                string.IsNullOrWhiteSpace(notes) ? null : notes.Trim())
            {
                WorkingDate = options?.WorkingDate,
                Payments = tendered > 0 ? [new PaymentInput(paymentMethod, tendered)] : []
            };

            var result = complete
                ? await api.CompleteSaleAsync(command)
                : await api.SaveDraftAsync(command);

            if (complete)
            {
                var bill = await api.GetBillAsync(result.Id);
                resetSale();
                setOptionsTick(optionsTick + 1);
                if (bill is not null)
                {
                    setCompletedBill(bill);
                }
                else
                {
                    setNotice($"Sale #{result.Number} completed ({PosFormat.Money(result.Total, currency)}).");
                }
            }
            else
            {
                setNotice($"Draft {result.Number} saved.");
                resetSale();
                setOptionsTick(optionsTick + 1);
            }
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

    private static async Task LoadDraftAsync(
        PosApiClient api,
        SalesOptions? options,
        Guid draftRequestId,
        Action<bool> setShowDraftsModal,
        Action<string?> setError,
        Action<Guid> setRequestId,
        Action<int> setLocationId,
        Action<int?> setCustomerId,
        Action<CustomerOption?> setCustomerSummary,
        Action<string> setDiscountText,
        Action<string> setNotes,
        Action<PaymentMethod> setPaymentMethod,
        Action<string> setTenderedText,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action<string?> setNotice)
    {
        setShowDraftsModal(false);
        setError(null);
        try
        {
            var draft = await api.GetDraftAsync(draftRequestId);
            if (draft is null)
            {
                setError("Draft could not be found.");
                return;
            }
            setRequestId(draft.RequestId);
            setLocationId(draft.LocationId);
            setCustomerId(draft.CustomerId);
            setCustomerSummary(options?.Customers.FirstOrDefault(c => c.Id == draft.CustomerId));
            setDiscountText(draft.Discount > 0 ? draft.Discount.ToString("0.##", CultureInfo.InvariantCulture) : "");
            setNotes(draft.Notes ?? "");
            setPaymentMethod(draft.Method);
            setTenderedText(draft.Payment > 0 ? draft.Payment.ToString("0.##", CultureInfo.InvariantCulture) : "");
            updateCart(_ => draft.Lines.Select(l => new PosCartLine(l.Product, l.Quantity, l.UnitPrice)).ToList());
            setNotice("Held draft loaded into cart.");
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
    }

    private static async Task DiscardDraftAsync(
        PosApiClient api,
        int optionsTick,
        Guid draftRequestId,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<int> setOptionsTick)
    {
        setError(null);
        try
        {
            await api.DiscardDraftAsync(draftRequestId);
            setNotice("Draft discarded.");
            setOptionsTick(optionsTick + 1);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
    }

    private static async Task LookupReceiptAsync(
        PosApiClient api,
        string receiptLookupText,
        bool lookingUpReceipt,
        Action<bool> setLookingUpReceipt,
        Action<string?> setError,
        Action<bool> setShowReceiptLookupModal,
        Action<string> setReceiptLookupText,
        Action<SaleBill?> setCompletedBill)
    {
        var term = receiptLookupText.Trim();
        if (string.IsNullOrWhiteSpace(term) || lookingUpReceipt) return;
        setLookingUpReceipt(true);
        setError(null);
        try
        {
            var bill = await api.FindReceiptAsync(term);
            if (bill is null)
            {
                setError($"No receipt found matching '{term}'.");
                return;
            }
            setShowReceiptLookupModal(false);
            setReceiptLookupText("");
            setCompletedBill(bill);
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setLookingUpReceipt(false);
        }
    }

    private static async Task CreateQuickCustomerAsync(
        PosApiClient api,
        int optionsTick,
        bool savingCustomer,
        string newCustomerName,
        string newCustomerPhone,
        Action<bool> setSavingCustomer,
        Action<string?> setError,
        Action<bool> setShowCustomerModal,
        Action<string> setNewCustomerName,
        Action<string> setNewCustomerPhone,
        Action<int?> setCustomerId,
        Action<CustomerOption?> setCustomerSummary,
        Action<int> setOptionsTick,
        Action<string?> setNotice)
    {
        if (savingCustomer) return;
        if (string.IsNullOrWhiteSpace(newCustomerName))
        {
            setError("Customer name is required.");
            return;
        }
        setSavingCustomer(true);
        try
        {
            var cleanName = newCustomerName.Trim();
            var cleanPhone = string.IsNullOrWhiteSpace(newCustomerPhone) ? null : newCustomerPhone.Trim();
            var newId = await api.AddCustomerAsync(new CustomerInput(cleanName, cleanPhone, 0m));
            setShowCustomerModal(false);
            setNewCustomerName("");
            setNewCustomerPhone("");
            setCustomerId(newId);
            setCustomerSummary(new CustomerOption(newId, cleanName, 0m) { Phone = cleanPhone });
            setOptionsTick(optionsTick + 1);
            setNotice($"Customer '{cleanName}' added and selected.");
        }
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setSavingCustomer(false);
        }
    }

    private static async Task<PagedResult<PickerOption>> LoadCustomersPickerPageAsync(
        PosApiClient api,
        string currency,
        string q,
        int p,
        int size,
        CancellationToken ct)
    {
        var dir = await api.GetCustomersAsync(q, p, size, null, "name", ct);
        var mapped = dir.Listing.Items.Select(c => new PickerOption(
            c.Id,
            c.Name,
            string.IsNullOrWhiteSpace(c.Phone) ? "No phone recorded" : c.Phone,
            c.Balance == 0 ? "Settled" : (c.Balance > 0 ? $"Due {PosFormat.Money(c.Balance, currency)}" : $"Credit {PosFormat.Money(-c.Balance, currency)}"),
            c.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
            c.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText)).ToArray();
        return new PagedResult<PickerOption>(mapped, dir.Listing.Pagination);
    }

    private static MauiReactor.Border RenderCartLine(PosCartLine line, string currency, Action<decimal> onAdjustQty, Action onRemove) =>
        new MauiReactor.Border(
            new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(line.Product.Name)
                        .FontSize(13)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{PosFormat.Money(line.UnitPrice, currency)} / {line.Product.Unit}")
                        .FontSize(11)
                        .TextColor(PosColors.TextSecondary)
                }.Spacing(2).GridRow(0).GridColumn(0),

                new MauiReactor.Label("✕")
                    .FontSize(13)
                    .TextColor(PosColors.Danger)
                    .Padding(6, 2)
                    .OnClickableTap(onRemove)
                    .GridRow(0).GridColumn(1),

                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("−", () => onAdjustQty(-1)),
                    new MauiReactor.Label($"{line.Quantity:0.##}")
                        .FontSize(14)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .VCenter()
                        .WidthRequest(32)
                        .HorizontalTextAlignment(TextAlignment.Center),
                    PosUi.SecondaryButton("+", () => onAdjustQty(1))
                }.Spacing(4).GridRow(1).GridColumn(0).Margin(0, 6, 0, 0),

                new MauiReactor.Label(PosFormat.Money(line.LineTotal, currency))
                    .FontSize(14)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextPrimary)
                    .VCenter()
                    .GridRow(1).GridColumn(1)
            }.Rows("Auto,Auto").Columns("*,Auto")
        )
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .Stroke(PosColors.Border)
        .StrokeThickness(1)
        .BackgroundColor(PosColors.Background)
        .Padding(10, 8);

    private static VisualNode RenderReceiptLookupModal(
        string receiptLookupText,
        Action<string> setReceiptLookupText,
        bool lookingUpReceipt,
        Action onLookup,
        Action onClose) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Receipt Number", receiptLookupText, setReceiptLookupText, "e.g. REC-20261218-0001", onCompleted: onLookup),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onClose),
                    PosUi.PrimaryButton(lookingUpReceipt ? "Searching…" : "Find Receipt", onLookup, !lookingUpReceipt)
                }.Spacing(10).HEnd()
            }.Spacing(12),
            onClose,
            title: "Find Past Receipt");

    private static VisualNode RenderNewCustomerModal(
        string newCustomerName, Action<string> setNewCustomerName,
        string newCustomerPhone, Action<string> setNewCustomerPhone,
        bool savingCustomer,
        Action onCreate,
        Action onClose) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Customer Name", newCustomerName, setNewCustomerName, "Full name"),
                PosUi.InputField("Phone (Optional)", newCustomerPhone, setNewCustomerPhone, "e.g. 017XXXXXXXX", keyboard: Keyboard.Telephone),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onClose),
                    PosUi.PrimaryButton(savingCustomer ? "Saving…" : "Save & Select", onCreate, !savingCustomer)
                }.Spacing(10).HEnd()
            }.Spacing(12),
            onClose,
            title: "New Customer");

    private static VisualNode RenderDraftsModal(
        SalesOptions options,
        string currency,
        Action<Guid> onLoad,
        Action<Guid> onDiscard,
        Action onClose) =>
        PosUi.ModalOverlay(
            VStack(
                options.Drafts.Select(d =>
                    PosUi.Card(
                        new MauiReactor.Grid
                        {
                            new MauiReactor.VStack
                            {
                                new MauiReactor.Label(d.Number).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                                new MauiReactor.Label($"{d.Customer ?? "Walk-in"} · {PosFormat.Money(d.Total, currency)}")
                                    .FontSize(12).TextColor(PosColors.TextSecondary)
                            }.GridColumn(0).OnClickableTap(() => onLoad(d.RequestId)),

                            PosUi.SecondaryButton("Load", () => onLoad(d.RequestId))
                                .VCenter().GridColumn(1).Margin(8, 0, 6, 0),

                            PosUi.SecondaryButton("Discard", () => onDiscard(d.RequestId))
                                .VCenter().GridColumn(2)
                        }.Rows("Auto").Columns("*,Auto,Auto"),
                        padding: new Thickness(12, 10),
                        background: PosColors.Background
                    )
                ).ToArray()
            ).Spacing(8),
            onClose,
            title: "Held Sale Drafts");

    private static VisualNode RenderPickerOverlay(
        PosApiClient api,
        string currency,
        string? pickerMode,
        SalesOptions? options,
        IReadOnlyList<Lookup> categories,
        int locationId,
        int? categoryId,
        int? customerId,
        Action<int> setLocationId,
        Action<int?> setCategoryId,
        Action<int?> setCustomerId,
        Action<CustomerOption?> setCustomerSummary,
        Action<int> setPage,
        Action<string?> setPickerMode,
        Action<bool> setShowCustomerModal) =>
        pickerMode switch
        {
            "location" => new SearchablePickerModal(
                "Choose Store Location",
                (options?.Locations ?? []).Select(l =>
                {
                    var open = options?.OpenLocationIds.Contains(l.Id) == true;
                    return new PickerOption(
                        l.Id,
                        l.Name,
                        null,
                        open ? "Drawer Open" : "Drawer Closed",
                        open ? PosColors.SuccessSoft : PosColors.WarningSoft,
                        open ? PosColors.SuccessText : PosColors.WarningText);
                }).ToArray(),
                locationId,
                opt => { if (opt is not null) { setLocationId(opt.Id); setPage(1); } },
                () => setPickerMode(null),
                searchPlaceholder: "Search store location…"),

            "category" => new SearchablePickerModal(
                "Filter by Category",
                categories.Select(c => new PickerOption(c.Id, c.Name)).ToArray(),
                categoryId,
                opt => { setCategoryId(opt?.Id); setPage(1); },
                () => setPickerMode(null),
                allowClear: true,
                clearLabel: "All Categories",
                searchPlaceholder: "Search category…"),

            "customer" => new SearchablePickerModal(
                "Select Customer",
                [],
                customerId,
                opt =>
                {
                    if (opt is null)
                    {
                        setCustomerId(null);
                        setCustomerSummary(null);
                    }
                    else
                    {
                        setCustomerId(opt.Id);
                        setCustomerSummary(new CustomerOption(opt.Id, opt.Title, 0m) { Phone = opt.Subtitle });
                    }
                },
                () => setPickerMode(null),
                allowClear: true,
                clearLabel: "Walk-in Customer (No Account)",
                searchPlaceholder: "Search customer name or phone…",
                loadPageAsync: (q, p, s, ct) => LoadCustomersPickerPageAsync(api, currency, q, p, s, ct),
                createButtonLabel: "+ New",
                onCreateRequested: () => { setPickerMode(null); setShowCustomerModal(true); }),

            _ => new MauiReactor.BoxView().WidthRequest(0)
        };

    private static VisualNode RenderProductGrid(
        IReadOnlyList<SalesProduct> products,
        IReadOnlyDictionary<int, decimal> cartQuantities,
        string currency,
        bool isCompact,
        Action<SalesProduct> onSelect)
    {
        var rows = new List<VisualNode>();
        for (var i = 0; i < products.Count; i += 2)
        {
            var leftItem = products[i];
            cartQuantities.TryGetValue(leftItem.Id, out var leftQty);
            var left = RenderProductCard(leftItem, leftQty, currency, isCompact, onSelect).GridColumn(0).Margin(0, 0, isCompact ? 4 : 5, 0);

            VisualNode right;
            if (i + 1 < products.Count)
            {
                var rightItem = products[i + 1];
                cartQuantities.TryGetValue(rightItem.Id, out var rightQty);
                right = RenderProductCard(rightItem, rightQty, currency, isCompact, onSelect).GridColumn(1).Margin(isCompact ? 4 : 5, 0, 0, 0);
            }
            else
            {
                right = new MauiReactor.BoxView().WidthRequest(0).GridColumn(1);
            }

            rows.Add(new MauiReactor.Grid { left, right }.Rows("Auto").Columns("*,*"));
        }
        return new MauiReactor.VStack { rows.ToArray() }.Spacing(isCompact ? 8 : 10).Padding(0, 0, 0, 12);
    }

    private static MauiReactor.Border RenderProductCard(SalesProduct item, decimal inCartQty, string currency, bool isCompact, Action<SalesProduct> onSelect)
    {
        var inStock = item.IsNonStocked || item.Available > 0;
        var stockLabel = item.IsNonStocked ? "Service" : $"{item.Available:0.##} {item.Unit}";
        return PosUi.ClickableCard(
            new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label(item.Name)
                        .FontSize(isCompact ? 13 : 14)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .MaxLines(2)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                        .GridColumn(0),
                    PosUi.Pill(
                        stockLabel,
                        inStock ? PosColors.SuccessSoft : PosColors.DangerSoft,
                        inStock ? PosColors.SuccessText : PosColors.DangerText,
                        fontSize: 10)
                        .GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),

                new MauiReactor.Label(string.IsNullOrWhiteSpace(item.Barcode) ? $"ID #{item.Id}" : item.Barcode)
                    .FontSize(11)
                    .TextColor(PosColors.TextMuted)
                    .LineBreakMode(LineBreakMode.TailTruncation),

                new MauiReactor.Grid
                {
                    new MauiReactor.Label(PosFormat.Money(item.Price, currency))
                        .FontSize(isCompact ? 14 : 16)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.Primary)
                        .VCenter()
                        .GridColumn(0),

                    inCartQty > 0
                        ? PosUi.Pill($"{inCartQty:0.##} in cart", PosColors.Primary, Colors.White, fontSize: 10).GridColumn(1)
                        : new MauiReactor.Label("").GridColumn(1)
                }.Rows("Auto").Columns("*,Auto")
            }.Spacing(isCompact ? 5 : 6),
            () => onSelect(item),
            padding: new Thickness(isCompact ? 10 : 12),
            background: inCartQty > 0 ? PosColors.PrimarySoft : (inStock ? PosColors.Surface : PosColors.SurfaceMuted),
            stroke: inCartQty > 0 ? PosColors.PrimaryBorder : PosColors.Border
        );
    }

    private static VisualNode SummaryRow(string label, string value, Color? valueColor = null, bool bold = false, double fontSize = 13) =>
        new MauiReactor.Grid
        {
            new MauiReactor.Label(label)
                .FontSize(fontSize)
                .FontAttributes(bold ? FontAttributes.Bold : FontAttributes.None)
                .TextColor(bold ? PosColors.TextPrimary : PosColors.TextSecondary)
                .GridColumn(0),
            new MauiReactor.Label(value)
                .FontSize(fontSize)
                .FontAttributes(bold ? FontAttributes.Bold : FontAttributes.None)
                .TextColor(valueColor ?? PosColors.TextPrimary)
                .GridColumn(1)
        }.Rows("Auto").Columns("*,Auto");

    private static VisualNode RenderBillModal(SaleBill bill, string currency, Action onClose) =>
        new MauiReactor.VStack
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

            bill.Customer is not null
                ? new MauiReactor.Label($"Customer: {bill.Customer}")
                    .FontSize(13)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextPrimary)
                : new MauiReactor.BoxView().HeightRequest(0),

            new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

            new MauiReactor.VStack
            {
                bill.Lines.Select(line =>
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label(line.Name).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label($"{line.Quantity:0.##} {line.Unit} × {PosFormat.Money(line.UnitPrice, currency)}")
                                .FontSize(11).TextColor(PosColors.TextSecondary)
                        }.GridColumn(0),
                        new MauiReactor.Label(PosFormat.Money(line.Total, currency))
                            .FontSize(13).FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary).VCenter().GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto")
                ).ToArray()
            }.Spacing(8),

            new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

            new MauiReactor.VStack
            {
                SummaryRow("Subtotal", PosFormat.Money(bill.Subtotal, currency)),
                bill.Discount > 0 ? SummaryRow("Discount", $"-{PosFormat.Money(bill.Discount, currency)}", PosColors.Danger) : new MauiReactor.BoxView().HeightRequest(0),
                SummaryRow("Total", PosFormat.Money(bill.Total, currency), PosColors.TextPrimary, bold: true, fontSize: 16),
                SummaryRow("Paid", PosFormat.Money(bill.Paid, currency), PosColors.SuccessText)
            }.Spacing(4),

            PosUi.PrimaryButton("Done / Next Sale", onClose, bg: PosColors.Success)
        }.Spacing(12);
}
