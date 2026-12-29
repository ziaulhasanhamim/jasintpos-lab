using System.Globalization;
using System.Runtime.CompilerServices;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Toast;

namespace JASIntStoreManagement.Maui.Pages;

public sealed record PosCartLine(SalesProduct Product, decimal Quantity, decimal UnitPrice, decimal OriginalPrice = 0m)
{
    public decimal BasePrice => OriginalPrice > 0 ? OriginalPrice : Product.Price;
    public decimal LineTotal => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
}

public sealed record PosPaymentRow(PaymentMethod Method, string AmountText)
{
    public decimal Amount => decimal.TryParse(AmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 0m;
}

public sealed record PosHeldTab(
    Guid TabId,
    string Label,
    Guid RequestId,
    int? CustomerId,
    CustomerOption? CustomerSummary,
    IReadOnlyList<PosCartLine> Cart,
    string DiscountText,
    bool DiscountPercent,
    IReadOnlyList<PosPaymentRow> Payments,
    string Notes,
    bool RequiresDelivery,
    string DeliveryChargeText,
    string DeliveryCourier,
    string TrackingNumber,
    int? OriginalSaleId);

internal sealed class PosCartBadgeTracker
{
    private sealed class BindingEntry(int productId, Action<decimal> apply)
    {
        public int ProductId { get; } = productId;
        public Action<decimal> Apply { get; } = apply;
    }

    private Dictionary<int, decimal> _qty = [];
    private readonly Dictionary<int, HashSet<Action<decimal>>> _listeners = [];
    private readonly ConditionalWeakTable<MauiControls.Border, BindingEntry> _bound = new();

    public decimal GetQty(int productId) => _qty.TryGetValue(productId, out var q) ? q : 0m;

    public void Bind(MauiControls.Border border, int productId, Action<decimal> apply)
    {
        Unbind(border);
        var entry = new BindingEntry(productId, apply);
        _bound.Add(border, entry);
        if (!_listeners.TryGetValue(productId, out var set))
        {
            set = [];
            _listeners[productId] = set;
        }
        set.Add(apply);
        apply(GetQty(productId));
    }

    public void Unbind(MauiControls.Border border)
    {
        if (!_bound.TryGetValue(border, out var existing)) return;
        _bound.Remove(border);
        if (_listeners.TryGetValue(existing.ProductId, out var set))
        {
            set.Remove(existing.Apply);
            if (set.Count == 0) _listeners.Remove(existing.ProductId);
        }
    }

    public void Sync(IReadOnlyList<PosCartLine> cart)
    {
        Dictionary<int, decimal> next = [];
        for (var i = 0; i < cart.Count; i++)
        {
            var line = cart[i];
            var id = line.Product.Id;
            next[id] = next.TryGetValue(id, out var existing) ? existing + line.Quantity : line.Quantity;
        }

        var prev = _qty;
        _qty = next;

        foreach (var (id, qty) in next)
        {
            if (!prev.TryGetValue(id, out var oldQty) || oldQty != qty)
            {
                Notify(id, qty);
            }
        }

        foreach (var (id, oldQty) in prev)
        {
            if (oldQty != 0m && !next.ContainsKey(id))
            {
                Notify(id, 0m);
            }
        }
    }

    private void Notify(int productId, decimal qty)
    {
        if (!_listeners.TryGetValue(productId, out var set) || set.Count == 0) return;
        foreach (var callback in set.ToArray())
        {
            callback(qty);
        }
    }
}

public sealed partial class PosPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Inject] private readonly ReceiptPrintService _printService;
    [Inject] private readonly IToaster _toaster;
    [Inject] private readonly IConfettiService _confetti;
    [Inject] private readonly IProgressLineService _progress;
    [Param] private readonly IParameter<PosAppSession> _session;
    [Param] private readonly IParameter<BillNavigationArgs> _billArgs;

    [Prop] private AuthUserResponse? _user;
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading POS register…"), "POS Register", _isCompact);
        }

        var api = _api;
        var realtime = _realtime;
        var printService = _printService;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;

        var (options, setOptions) = UseState<SalesOptions?>(null);
        var (categories, setCategories) = UseState<IReadOnlyList<Lookup>>([]);
        var (drawerBalance, setDrawerBalance) = UseState<decimal?>(null);
        var (liveState, setLiveState) = UseState(realtime.State);
        var (locationId, setLocationId) = UseState(0);
        var (customerId, setCustomerId) = UseState<int?>(null);
        var (customerSummary, setCustomerSummary) = UseState<CustomerOption?>(null);

        var (search, setSearch) = UseState("");
        var (categoryId, setCategoryId) = UseState<int?>(null);
        var (inStockOnly, setInStockOnly) = UseState(false);
        var (sortBy, setSortBy) = UseState("name");
        var (tableView, setTableView) = UseState(false);
        var (page, setPage) = UseState(1);
        var (pageSize, setPageSize) = UseState(isCompact ? 12 : 18);
        var (totalCount, setTotalCount) = UseState(0);
        var (products, setProducts) = UseState<IReadOnlyList<SalesProduct>>([]);

        var (cart, updateCart) = UseReducer<IReadOnlyList<PosCartLine>>([]);
        var (requestId, setRequestId) = UseState(Guid.NewGuid());
        var (originalSaleId, setOriginalSaleId) = UseState<int?>(null);
        var (discountText, setDiscountText) = UseState("");
        var (discountPercent, setDiscountPercent) = UseState(false);
        var (payments, setPayments) = UseState<IReadOnlyList<PosPaymentRow>>([new PosPaymentRow(PaymentMethod.Cash, "")]);
        var (activePayIdx, setActivePayIdx) = UseState(0);
        var (notes, setNotes) = UseState("");

        // Delivery / COD
        var (requiresDelivery, setRequiresDelivery) = UseState(false);
        var (deliveryChargeText, setDeliveryChargeText) = UseState("");
        var (deliveryCourier, setDeliveryCourier) = UseState("");
        var (trackingNumber, setTrackingNumber) = UseState("");

        // Parked local tabs + UI state
        var (heldTabs, setHeldTabs) = UseState<IReadOnlyList<PosHeldTab>>([]);
        var (tabCounter, setTabCounter) = UseState(1);
        var (showNumpad, setShowNumpad) = UseState(!isCompact);
        var (loading, setLoading) = UseState(true);
        var (searching, setSearching) = UseState(false);
        var (submitting, setSubmitting) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (optionsTick, setOptionsTick) = UseState(0);
        var (catalogTick, setCatalogTick) = UseState(0);

        // Modals
        var (receiptWidthMm, setReceiptWidthMm) = UseState(80);
        var (receiptText, setReceiptText) = UseState<string?>(null);
        var (receiptLoading, setReceiptLoading) = UseState(false);

        var (editingLine, setEditingLine) = UseState<PosCartLine?>(null);
        var (editQtyText, setEditQtyText) = UseState("");
        var (editPriceText, setEditPriceText) = UseState("");
        var (editLineDiscText, setEditLineDiscText) = UseState("");

        var (showCustomerModal, setShowCustomerModal) = UseState(false);
        var (newCustomerName, setNewCustomerName) = UseState("");
        var (newCustomerPhone, setNewCustomerPhone) = UseState("");
        var (savingCustomer, setSavingCustomer) = UseState(false);
        var (showDraftsModal, setShowDraftsModal) = UseState(false);
        var (showReceiptLookupModal, setShowReceiptLookupModal) = UseState(false);
        var (receiptLookupText, setReceiptLookupText) = UseState("");
        var (lookingUpReceipt, setLookingUpReceipt) = UseState(false);
        var (showCheckoutSheet, setShowCheckoutSheet) = UseState(false);
        var (showMobileFilters, setShowMobileFilters) = UseState(false);
        var (pickerMode, setPickerMode) = UseState<string?>(null);

        UseEffect(() =>
        {
            void HandleState(RealtimeConnectionState st) => setLiveState(st);
            void HandleStock(PosStockUpdatedEvent evt)
            {
                if (evt.LocationId is null || evt.LocationId == locationId)
                {
                    setCatalogTick(catalogTick + 1);
                }
            }
            void HandleDrawer(PosCashDrawerUpdatedEvent _) => setOptionsTick(optionsTick + 1);

            realtime.StateChanged += HandleState;
            realtime.StockUpdated += HandleStock;
            realtime.CashDrawerUpdated += HandleDrawer;

            return () =>
            {
                realtime.StateChanged -= HandleState;
                realtime.StockUpdated -= HandleStock;
                realtime.CashDrawerUpdated -= HandleDrawer;
            };
        }, locationId, optionsTick, catalogTick);

        var badgeTracker = UseRef(new PosCartBadgeTracker());
        var shortcutHandlerRef = UseRef<Action<PosShortcutAction>?>(null);
        shortcutHandlerRef.Current = action =>
        {
            switch (action)
            {
                case PosShortcutAction.CustomerPicker:
                    setPickerMode("customer");
                    break;
                case PosShortcutAction.HoldBill:
                    ParkCurrentBill(
                        cart, heldTabs, tabCounter, requestId, customerId, customerSummary,
                        discountText, discountPercent, payments, notes, requiresDelivery, deliveryChargeText,
                        deliveryCourier, trackingNumber, originalSaleId,
                        setHeldTabs, setTabCounter, () =>
                        {
                            updateCart(_ => []);
                            setRequestId(Guid.NewGuid());
                            setOriginalSaleId(null);
                            setCustomerId(null);
                            setCustomerSummary(null);
                            setDiscountText("");
                            setDiscountPercent(false);
                            setPayments([new PosPaymentRow(PaymentMethod.Cash, "")]);
                            setActivePayIdx(0);
                            setNotes("");
                            setRequiresDelivery(false);
                            setDeliveryChargeText("");
                            setDeliveryCourier("");
                            setTrackingNumber("");
                            setShowCheckoutSheet(false);
                        }, setNotice, setError);
                    break;
                case PosShortcutAction.Escape:
                    setEditingLine(null);
                    setShowCustomerModal(false);
                    setShowDraftsModal(false);
                    setShowReceiptLookupModal(false);
                    setShowCheckoutSheet(false);
                    setPickerMode(null);
                    break;
            }
        };

        UseEffect(() =>
        {
            void OnShortcut(PosShortcutAction action) => shortcutHandlerRef.Current?.Invoke(action);
            KeyboardShortcutHelper.ShortcutTriggered += OnShortcut;
            return () => KeyboardShortcutHelper.ShortcutTriggered -= OnShortcut;
        }, []);

        UseEffect(() =>
        {
            badgeTracker.Current.Sync(cart);
        }, cart);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadInitialAsync(api, realtime, locationId, setOptions, setCategories, setDrawerBalance, setLocationId, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, optionsTick);

        UseEffect(() =>
        {
            if (locationId <= 0) return () => { };
            var cts = new CancellationTokenSource();
            _ = LoadCatalogDebouncedAsync(api, locationId, search, categoryId, inStockOnly, sortBy, page, pageSize, setProducts, setTotalCount, setSearching, setError, cts.Token);
            return () => cts.Cancel();
        }, locationId, search, categoryId, inStockOnly, sortBy, page, pageSize, catalogTick);

        var subtotal = UseMemo(() => cart.Sum(l => l.LineTotal), cart);
        var discount = UseMemo(() =>
        {
            if (!decimal.TryParse(discountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var raw) || raw <= 0)
                return 0m;
            return discountPercent
                ? decimal.Round(subtotal * Math.Min(100m, raw) / 100m, 2, MidpointRounding.AwayFromZero)
                : Math.Min(subtotal, raw);
        }, discountText, discountPercent, subtotal);

        var deliveryCharge = UseMemo(() =>
            requiresDelivery && decimal.TryParse(deliveryChargeText, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) && d > 0 ? d : 0m,
            requiresDelivery, deliveryChargeText);

        var total = subtotal - discount + deliveryCharge;
        var hasExplicitPayments = payments.Any(p => !string.IsNullOrWhiteSpace(p.AmountText));
        var tendered = hasExplicitPayments ? payments.Sum(p => p.Amount) : Math.Max(0m, total);
        var changeDue = Math.Max(0m, tendered - total);
        var balanceDue = Math.Max(0m, total - tendered);

        var locationName = options?.Locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "Select Branch";
        var locationOpen = locationId > 0;
        var customerName = customerSummary?.Name ?? options?.Customers.FirstOrDefault(c => c.Id == customerId)?.Name ?? "Walk-in Customer";
        var customerBal = customerSummary?.Balance ?? options?.Customers.FirstOrDefault(c => c.Id == customerId)?.Balance ?? 0m;
        var categoryName = categoryId is null ? "All Categories" : categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "Category";
        Action clearError = () => { if (error is not null) setError(null); };

        Action resetSale = () =>
        {
            updateCart(_ => []);
            setRequestId(Guid.NewGuid());
            setOriginalSaleId(null);
            setCustomerId(null);
            setCustomerSummary(null);
            setDiscountText("");
            setDiscountPercent(false);
            setPayments([new PosPaymentRow(PaymentMethod.Cash, "")]);
            setActivePayIdx(0);
            setNotes("");
            setRequiresDelivery(false);
            setDeliveryChargeText("");
            setDeliveryCourier("");
            setTrackingNumber("");
            setShowCheckoutSheet(false);
        };

        var topBar = RenderTopBar(
            locationName,
            locationOpen,
            drawerBalance,
            liveState,
            currency,
            heldTabs,
            cart.Count,
            options?.Drafts.Length ?? 0,
            originalSaleId,
            isCompact,
            () => setPickerMode("location"),
            () => ParkCurrentBill(
                cart, heldTabs, tabCounter, requestId, customerId, customerSummary,
                discountText, discountPercent, payments, notes, requiresDelivery, deliveryChargeText,
                deliveryCourier, trackingNumber, originalSaleId,
                setHeldTabs, setTabCounter, resetSale, setNotice, setError),
            tab => ResumeParkedTab(
                tab, heldTabs, setHeldTabs, setRequestId, setCustomerId, setCustomerSummary,
                updateCart, setDiscountText, setDiscountPercent, setPayments, setActivePayIdx,
                setNotes, setRequiresDelivery, setDeliveryChargeText, setDeliveryCourier,
                setTrackingNumber, setOriginalSaleId, setNotice),
            () => setShowDraftsModal(true),
            () => setShowReceiptLookupModal(true),
            () => setOriginalSaleId(null));

        var catalogPanel = RenderCatalogPanel(
            search, setSearch,
            () => _ = QuickBarcodeScanAsync(api, locationId, search, products, p => AddProductToCart(p, updateCart, clearError), setSearch, setPage, setError),
            categories, categoryId, categoryName, inStockOnly, sortBy, tableView,
            products, badgeTracker.Current, currency, loading, searching, page, pageSize, totalCount, isCompact,
            showMobileFilters, () => setShowMobileFilters(!showMobileFilters),
            catId => { setCategoryId(catId); setPage(1); },
            () => { setInStockOnly(!inStockOnly); setPage(1); },
            () => setPickerMode("sort"),
            () => setTableView(!tableView),
            newPage => setPage(newPage),
            newSize => { setPageSize(newSize); setPage(1); },
            p => AddProductToCart(p, updateCart, clearError));

        void OpenBillPage(SaleBill? bill)
        {
            if (bill is null) return;
            _billArgs.Set(args =>
            {
                args.BillId = bill.Id;
                args.Currency = currency;
                args.InitialFormat = "a4";
                args.OnVoided = _ =>
                {
                    setOptionsTick(optionsTick + 1);
                    setCatalogTick(catalogTick + 1);
                };
                args.OnExchange = b => StartExchangeFromBill(
                    b, options, setOriginalSaleId, setCustomerId, setCustomerSummary,
                    updateCart, _ => { }, setNotice);
            });
            _ = (CurrentShell is not null
                ? CurrentShell.GoToAsync<BillViewerPage>()
                : (Navigation?.PushAsync<BillViewerPage>() ?? Task.CompletedTask));
        }

        var checkoutRegister = RenderCheckoutRegister(
            user, currency, customerId, customerName, customerBal,
            cart, subtotal, discount, discountText, discountPercent,
            options?.OnlineDeliveryEnabled ?? true, requiresDelivery, deliveryCharge, deliveryChargeText, deliveryCourier, trackingNumber,
            total, tendered, changeDue, balanceDue, payments, activePayIdx, notes,
            showNumpad, submitting, locationOpen, originalSaleId, isCompact,
            () => setPickerMode("customer"),
            () => { setCustomerId(null); setCustomerSummary(null); },
            () => setShowCustomerModal(true),
            line => OpenLineEditor(line, setEditingLine, setEditQtyText, setEditPriceText, setEditLineDiscText),
            (prodId, delta) => AdjustCartQty(prodId, delta, updateCart, clearError),
            prodId => updateCart(prev => prev.Where(l => l.Product.Id != prodId).ToList()),
            setDiscountText,
            () => setDiscountPercent(!discountPercent),
            () => setRequiresDelivery(!requiresDelivery),
            setDeliveryChargeText,
            setDeliveryCourier,
            setTrackingNumber,
            setActivePayIdx,
            (idx, method, amtText) => UpdatePaymentRow(idx, method, amtText, payments, setPayments),
            idx => RemovePaymentRow(idx, payments, activePayIdx, setPayments, setActivePayIdx),
            method => AddPaymentRow(method, balanceDue, payments, setPayments, setActivePayIdx),
            amt => ApplyDenomination(amt, total, activePayIdx, payments, setPayments),
            key => ApplyNumpadKey(key, activePayIdx, payments, setPayments),
            () => setShowNumpad(!showNumpad),
            setNotes,
            () => _ = SubmitSaleAsync(
                api, user, options, requestId, locationId, customerId, cart, discount, tendered,
                payments, notes, requiresDelivery, deliveryCharge, deliveryCourier, trackingNumber,
                originalSaleId, complete: false, submitting, optionsTick, currency,
                _toaster, _confetti, _progress,
                setSubmitting, setError, setNotice, OpenBillPage, setOptionsTick, setCatalogTick, catalogTick, resetSale),
            () => _ = SubmitSaleAsync(
                api, user, options, requestId, locationId, customerId, cart, discount, tendered,
                payments, notes, requiresDelivery, deliveryCharge, deliveryCourier, trackingNumber,
                originalSaleId, complete: true, submitting, optionsTick, currency,
                _toaster, _confetti, _progress,
                setSubmitting, setError, setNotice, OpenBillPage, setOptionsTick, setCatalogTick, catalogTick, resetSale),
            resetSale);

        var pad = isCompact ? 8 : 16;
        var mainWorkspace = isCompact
            ? (VisualNode)Grid("*,Auto", "*",
                catalogPanel.GridRow(0),
                RenderMobileCheckoutBar(cart, total, currency, submitting, () => setShowCheckoutSheet(true))
                    .GridRow(1)
                    .Margin(0, 6, 0, 0))
                .GridRow(2)
                .Margin(pad, 0, pad, 6)
            : Grid("*", "1.35*,1*",
                catalogPanel.GridColumn(0).Margin(0, 0, 12, 0),
                checkoutRegister.GridColumn(1))
                .GridRow(2)
                .Margin(pad, 0, pad, 12);

        return PosUi.HostPage(Grid("Auto,Auto,*", "*",
            topBar.GridRow(0).Margin(pad, isCompact ? 4 : 12, pad, isCompact ? 4 : 6),

            (error is not null || notice is not null)
                ? VStack(
                    error is not null ? PosUi.Banner(error, isError: true, () => setError(null)) : BoxView().HeightRequest(0),
                    notice is not null ? PosUi.Banner(notice, isError: false, () => setNotice(null)) : BoxView().HeightRequest(0)
                  ).Spacing(6).GridRow(1).Margin(pad, 0, pad, 6)
                : (VisualNode)BoxView().HeightRequest(0).GridRow(1),

            mainWorkspace,

            // Mobile Checkout Sheet
            (isCompact && showCheckoutSheet)
                ? PosUi.ModalOverlay(checkoutRegister, () => setShowCheckoutSheet(false), $"Checkout · {PosFormat.Money(total, currency)}", true)
                    .GridRowSpan(3)
                : (VisualNode)BoxView().HeightRequest(0),

            // Line Override / Discount Modal
            editingLine is not null
                ? RenderLineEditModal(
                    editingLine, currency, editQtyText, editPriceText, editLineDiscText,
                    setEditQtyText, setEditPriceText, setEditLineDiscText,
                    () => ApplyLineEdit(editingLine, editQtyText, editPriceText, editLineDiscText, updateCart, () => setEditingLine(null), setError),
                    () => setEditingLine(null),
                    isCompact)
                    .GridRowSpan(3)
                : (VisualNode)BoxView().HeightRequest(0),

            // Receipt Lookup Modal
            showReceiptLookupModal
                ? RenderReceiptLookupModal(
                    receiptLookupText, lookingUpReceipt, setReceiptLookupText,
                    () => _ = LookupReceiptAsync(api, receiptLookupText, lookingUpReceipt, setLookingUpReceipt, setError, setShowReceiptLookupModal, setReceiptLookupText, OpenBillPage),
                    () => setShowReceiptLookupModal(false), isCompact)
                    .GridRowSpan(3)
                : (VisualNode)BoxView().HeightRequest(0),

            // New Customer Modal
            showCustomerModal
                ? RenderNewCustomerModal(
                    newCustomerName, newCustomerPhone, savingCustomer,
                    setNewCustomerName, setNewCustomerPhone,
                    () => _ = CreateQuickCustomerAsync(api, optionsTick, savingCustomer, newCustomerName, newCustomerPhone, _toaster, setSavingCustomer, setError, setShowCustomerModal, setNewCustomerName, setNewCustomerPhone, setCustomerId, setCustomerSummary, setOptionsTick, setNotice),
                    () => setShowCustomerModal(false), isCompact)
                    .GridRowSpan(3)
                : (VisualNode)BoxView().HeightRequest(0),

            // Server Drafts Modal
            showDraftsModal
                ? RenderDraftsModal(
                    options?.Drafts ?? [], currency,
                    id => _ = LoadDraftAsync(api, options, id, setShowDraftsModal, setError, setRequestId, setLocationId, setCustomerId, setCustomerSummary, setDiscountText, setNotes, setPayments, updateCart, setNotice),
                    id => _ = DiscardDraftAsync(api, optionsTick, id, setError, setNotice, setOptionsTick),
                    () => setShowDraftsModal(false), isCompact)
                    .GridRowSpan(3)
                : (VisualNode)BoxView().HeightRequest(0),

            // Picker Overlay
            RenderPickerOverlay(
                pickerMode, options, categories, locationId, customerId, categoryId, sortBy, currency, api,
                locId => { setLocationId(locId); setPage(1); },
                (custId, opt) =>
                {
                    setCustomerId(custId);
                    setCustomerSummary(opt is null ? null : new CustomerOption(opt.Id, opt.Title, 0m) { Phone = opt.Subtitle });
                },
                cat => { setCategoryId(cat); setPage(1); },
                s => { setSortBy(s); setPage(1); },
                () => setPickerMode(null), isCompact)
                .GridRowSpan(3)
        ), "POS Register", isCompact);
    }

    // ── Top Bar ───────────────────────────────────────────────────────────────

    private static MauiReactor.Border RenderTopBar(
        string locationName,
        bool locationOpen,
        decimal? drawerBalance,
        RealtimeConnectionState liveState,
        string currency,
        IReadOnlyList<PosHeldTab> heldTabs,
        int cartCount,
        int serverDraftCount,
        int? originalSaleId,
        bool isCompact,
        Action onPickLocation,
        Action onParkBill,
        Action<PosHeldTab> onResumeTab,
        Action onOpenDrafts,
        Action onOpenReceiptLookup,
        Action onClearReturnMode)
    {
        var liveBadge = liveState == RealtimeConnectionState.Connected
            ? PosUi.Pill("● Live", PosColors.SuccessSoft, PosColors.SuccessText, PosColors.SuccessBorder)
            : PosUi.Pill(liveState == RealtimeConnectionState.Reconnecting ? "○ Syncing" : "○ Offline", PosColors.WarningSoft, PosColors.WarningText);

        var drawerText = drawerBalance.HasValue
            ? $"Cash Book · {PosFormat.Money(drawerBalance.Value, currency)}"
            : "Continuous Drawer";

        var controls = HStack(
            PosUi.ChipButton($"📍 {locationName}", true, onPickLocation),
            PosUi.Pill(drawerText, PosColors.InfoSoft, PosColors.InfoText),
            liveBadge,
            PosUi.SecondaryButton(cartCount > 0 ? $"Hold Bill ({cartCount})" : "+ Hold", onParkBill, cartCount > 0),
            PosUi.SecondaryButton($"Drafts ({serverDraftCount})", onOpenDrafts),
            PosUi.SecondaryButton("Find Receipt", onOpenReceiptLookup),
            originalSaleId.HasValue
                ? PosUi.ChipButton($"Exchange #{originalSaleId.Value} ✕", true, onClearReturnMode, PosColors.Warning)
                : new MauiReactor.BoxView().WidthRequest(0)
        ).Spacing(6);

        var tabsRow = new MauiReactor.HStack().Spacing(6);
        foreach (var tab in heldTabs)
        {
            var captured = tab;
            tabsRow.Add(PosUi.ChipButton($"{captured.Label} ({captured.Cart.Count})", false, () => onResumeTab(captured), PosColors.Info));
        }

        return PosUi.Card(
            new MauiReactor.VStack
            {
                new MauiReactor.ScrollView(controls).Orientation(ScrollOrientation.Horizontal),
                heldTabs.Count > 0
                    ? new MauiReactor.ScrollView(tabsRow).Orientation(ScrollOrientation.Horizontal)
                    : (VisualNode)new MauiReactor.BoxView().HeightRequest(0),
                !isCompact
                    ? new MauiReactor.Label("Shortcuts: Enter Barcode = Quick Add · Tap Line = Override Price / Qty · Split Payments + Quick Denominations")
                        .FontSize(11)
                        .TextColor(PosColors.TextMuted)
                    : (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
            }.Spacing(6),
            padding: isCompact ? new Thickness(8, 5) : new Thickness(10, 8),
            background: PosColors.SurfaceMuted
        );
    }

    // ── Catalog Panel ─────────────────────────────────────────────────────────

    private static MauiReactor.Border RenderCatalogPanel(
        string search,
        Action<string> onSearchChanged,
        Action onBarcodeSubmit,
        IReadOnlyList<Lookup> categories,
        int? categoryId,
        string categoryName,
        bool inStockOnly,
        string sortBy,
        bool tableView,
        IReadOnlyList<SalesProduct> products,
        PosCartBadgeTracker badgeTracker,
        string currency,
        bool loading,
        bool searching,
        int page,
        int pageSize,
        int totalCount,
        bool isCompact,
        bool showMobileFilters,
        Action onToggleMobileFilters,
        Action<int?> onSelectCategory,
        Action onToggleInStock,
        Action onPickSort,
        Action onToggleView,
        Action<int> onPageChanged,
        Action<int> onPageSizeChanged,
        Action<SalesProduct> onAddProduct)
    {
        var catChips = new MauiReactor.HStack
        {
            PosUi.ChipButton("All", categoryId is null, () => onSelectCategory(null))
        }.Spacing(6);
        foreach (var cat in categories.Take(10))
        {
            var captured = cat;
            catChips.Add(PosUi.ChipButton(captured.Name, categoryId == captured.Id, () => onSelectCategory(captured.Id)));
        }

        var filterStrip = new MauiReactor.ScrollView(
            new MauiReactor.HStack
            {
                catChips,
                PosUi.ChipButton("In Stock", inStockOnly, onToggleInStock, PosColors.Success),
                PosUi.ChipButton($"Sort: {SortLabel(sortBy)}", false, onPickSort),
                !isCompact ? PosUi.ChipButton(tableView ? "View: Table" : "View: Grid", tableView, onToggleView) : new MauiReactor.BoxView().WidthRequest(0)
            }.Spacing(6)
        ).Orientation(ScrollOrientation.Horizontal);

        VisualNode bodyNode;
        if (loading && products.Count == 0)
        {
            bodyNode = new MauiReactor.VStack { PosUi.LoadingBox("Loading branch catalog…") }
                .VCenter()
                .GridRow(1);
        }
        else if (products.Count == 0)
        {
            bodyNode = PosUi.EmptyCard("No matching products", "Scan a barcode or adjust search & category filters.")
                .VStart()
                .GridRow(1);
        }
        else if (tableView && !isCompact)
        {
            bodyNode = RenderDenseProductTable(products, badgeTracker, currency, onAddProduct)
                .GridRow(1);
        }
        else
        {
            bodyNode = RenderProductGrid(products, badgeTracker, currency, isCompact, onAddProduct)
                .GridRow(1);
        }

        var activeFilters = (categoryId.HasValue ? 1 : 0) + (inStockOnly ? 1 : 0) + (sortBy != "name" ? 1 : 0);
        var searchRow = isCompact
            ? (VisualNode)new MauiReactor.Grid
            {
                PosUi.SearchInput(search, v => { onSearchChanged(v); }, "Scan barcode or search…", onBarcodeSubmit)
                    .GridColumn(0),
                PosUi.ChipButton(
                        activeFilters > 0
                            ? $"Filters ({activeFilters}) {(showMobileFilters ? "▴" : "▾")}"
                            : $"Filters {(showMobileFilters ? "▴" : "▾")}",
                        showMobileFilters || activeFilters > 0,
                        onToggleMobileFilters)
                    .VCenter()
                    .Margin(6, 0, 0, 0)
                    .GridColumn(1)
            }.Rows("Auto").Columns("*,Auto")
            : PosUi.SearchInput(search, v => { onSearchChanged(v); }, "Scan barcode or search name / SKU… (Enter to quick-add)", onBarcodeSubmit);

        return PosUi.Card(
            new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    searchRow,
                    (!isCompact || showMobileFilters)
                        ? filterStrip
                        : (VisualNode)new MauiReactor.BoxView().HeightRequest(0),
                    searching
                        ? new MauiReactor.Label("Updating catalog…").FontSize(11).TextColor(PosColors.Primary)
                        : (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
                }.Spacing(isCompact ? 5 : 8).GridRow(0).Margin(0, 0, 0, isCompact ? 5 : 8),

                bodyNode,

                PosUi.PaginationBar(page, pageSize, totalCount, onPageChanged, onPageSizeChanged, [12, 18, 30], isCompact)
                    .GridRow(2)
                    .Margin(0, isCompact ? 5 : 8, 0, 0)
            }
            .Rows("Auto,*,Auto")
            .Columns("*"),
            padding: new Thickness(isCompact ? 8 : 12)
        );
    }

    private static VisualNode RenderProductGrid(
        IReadOnlyList<SalesProduct> products,
        PosCartBadgeTracker badgeTracker,
        string currency,
        bool isCompact,
        Action<SalesProduct> onSelect) =>
        PosShinyWidgets.ProductVirtualizedGrid(products, badgeTracker, currency, isCompact, onSelect);

    private static MauiReactor.Border RenderProductCard(SalesProduct item, PosCartBadgeTracker badgeTracker, string currency, bool isCompact, Action<SalesProduct> onSelect)
    {
        var outOfStock = !item.IsNonStocked && item.Available <= 0;
        var stockText = item.IsNonStocked ? "Service" : $"{item.Available:0.##} {item.Unit}";
        var inCartQty = badgeTracker.GetQty(item.Id);
        var productId = item.Id;

        return PosUi.ClickableCard(
            new MauiReactor.Grid
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label(stockText)
                        .FontSize(10)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(outOfStock ? PosColors.DangerText : PosColors.TextSecondary)
                        .BackgroundColor(outOfStock ? PosColors.DangerSoft : PosColors.SurfaceMuted)
                        .Padding(6, 2)
                        .HStart()
                        .VCenter()
                        .GridColumn(0),
                    new MauiReactor.Label(inCartQty > 0 ? $"×{inCartQty:0.##}" : "")
                        .FontSize(10)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(Colors.White)
                        .BackgroundColor(PosColors.Primary)
                        .Padding(6, 2)
                        .VCenter()
                        .IsVisible(inCartQty > 0)
                        .GridColumn(1)
                }.Rows("Auto").Columns("*,Auto").GridRow(0),

                new MauiReactor.Label(item.Name)
                    .FontSize(isCompact ? 13 : 14)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextPrimary)
                    .MaxLines(2)
                    .LineBreakMode(LineBreakMode.TailTruncation)
                    .GridRow(1)
                    .Margin(0, 4, 0, 0),

                new MauiReactor.Grid
                {
                    new MauiReactor.Label(string.IsNullOrWhiteSpace(item.Barcode) ? $"#{item.Id}" : item.Barcode)
                        .FontSize(11)
                        .TextColor(PosColors.TextMuted)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                        .VCenter()
                        .GridColumn(0),

                    new MauiReactor.Label(PosFormat.Money(item.Price, currency))
                        .FontSize(isCompact ? 13 : 14)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.Primary)
                        .VCenter()
                        .GridColumn(1)
                }.Rows("Auto").Columns("*,Auto").GridRow(2).Margin(0, 4, 0, 0)
            }.Rows("Auto,*,Auto").Columns("*"),
            () => onSelect(item),
            padding: new Thickness(10, 8),
            background: inCartQty > 0 ? PosColors.PrimarySoft : PosColors.Surface,
            stroke: inCartQty > 0 ? PosColors.PrimaryBorder : PosColors.Border,
            cornerRadius: 12
        )
        .HeightRequest(isCompact ? 98 : 108)
        .OnLoaded((sender, _) =>
        {
            if (sender is MauiControls.Border border)
            {
                badgeTracker.Bind(border, productId, qty => ApplyGridCardBadge(border, qty));
            }
        })
        .OnUnloaded((sender, _) =>
        {
            if (sender is MauiControls.Border border)
            {
                badgeTracker.Unbind(border);
            }
        });
    }

    private static void ApplyGridCardBadge(MauiControls.Border border, decimal qty)
    {
        var active = qty > 0m;
        border.BackgroundColor = active ? PosColors.PrimarySoft : PosColors.Surface;
        border.Stroke = active ? PosColors.PrimaryBorder : PosColors.Border;
        if (border.Content is MauiControls.Grid root &&
            root.Children.Count > 0 &&
            root.Children[0] is MauiControls.Grid header &&
            header.Children.Count > 1 &&
            header.Children[1] is MauiControls.Label badge)
        {
            badge.IsVisible = active;
            if (active) badge.Text = $"×{qty:0.##}";
        }
    }

    private static MauiReactor.CollectionView RenderDenseProductTable(
        IReadOnlyList<SalesProduct> products,
        PosCartBadgeTracker badgeTracker,
        string currency,
        Action<SalesProduct> onSelect) =>
        new MauiReactor.CollectionView()
            .ItemSizingStrategy(ItemSizingStrategy.MeasureFirstItem)
            .ItemsSource(products, captured =>
            {
                var inCart = badgeTracker.GetQty(captured.Id);
                var productId = captured.Id;
                return PosUi.ClickableCard(
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label(captured.Name)
                                .FontSize(13)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary)
                                .LineBreakMode(LineBreakMode.TailTruncation),
                            new MauiReactor.Label($"{captured.Barcode ?? "#" + captured.Id} · Stock: {(captured.IsNonStocked ? "Service" : $"{captured.Available:0.##} {captured.Unit}")}")
                                .FontSize(11)
                                .TextColor(PosColors.TextMuted)
                                .LineBreakMode(LineBreakMode.TailTruncation)
                        }.VCenter().GridColumn(0),
                        new MauiReactor.HStack
                        {
                            new MauiReactor.Label(inCart > 0 ? $"×{inCart:0.##}" : "")
                                .FontSize(11)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(Colors.White)
                                .BackgroundColor(PosColors.Primary)
                                .Padding(6, 2)
                                .VCenter()
                                .IsVisible(inCart > 0),
                            new MauiReactor.Label(PosFormat.Money(captured.Price, currency))
                                .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).VCenter(),
                            new MauiReactor.Label("+ Add")
                                .FontSize(11)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.Primary)
                                .BackgroundColor(PosColors.PrimarySoft)
                                .Padding(8, 4)
                                .VCenter()
                        }.Spacing(8).VCenter().GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"),
                    () => onSelect(captured),
                    padding: new Thickness(10, 8),
                    background: inCart > 0 ? PosColors.PrimarySoft : PosColors.Surface,
                    cornerRadius: 10
                )
                .HeightRequest(58)
                .OnLoaded((sender, _) =>
                {
                    if (sender is MauiControls.Border border)
                    {
                        badgeTracker.Bind(border, productId, qty => ApplyTableRowBadge(border, qty));
                    }
                })
                .OnUnloaded((sender, _) =>
                {
                    if (sender is MauiControls.Border border)
                    {
                        badgeTracker.Unbind(border);
                    }
                });
            })
            .ItemsLayout(new MauiReactor.VerticalLinearItemsLayout().ItemSpacing(6));

    private static void ApplyTableRowBadge(MauiControls.Border border, decimal qty)
    {
        var active = qty > 0m;
        border.BackgroundColor = active ? PosColors.PrimarySoft : PosColors.Surface;
        if (border.Content is MauiControls.Grid root &&
            root.Children.Count > 1 &&
            root.Children[1] is MauiControls.HorizontalStackLayout right &&
            right.Children.Count > 0 &&
            right.Children[0] is MauiControls.Label badge)
        {
            badge.IsVisible = active;
            if (active) badge.Text = $"×{qty:0.##}";
        }
    }

    // ── Checkout Register ─────────────────────────────────────────────────────

    private static MauiReactor.Border RenderCheckoutRegister(
        AuthUserResponse user,
        string currency,
        int? customerId,
        string customerName,
        decimal customerBal,
        IReadOnlyList<PosCartLine> cart,
        decimal subtotal,
        decimal discount,
        string discountText,
        bool discountPercent,
        bool deliveryFeatureEnabled,
        bool requiresDelivery,
        decimal deliveryCharge,
        string deliveryChargeText,
        string deliveryCourier,
        string trackingNumber,
        decimal total,
        decimal tendered,
        decimal changeDue,
        decimal balanceDue,
        IReadOnlyList<PosPaymentRow> payments,
        int activePayIdx,
        string notes,
        bool showNumpad,
        bool submitting,
        bool locationOpen,
        int? originalSaleId,
        bool isCompact,
        Action onPickCustomer,
        Action onClearCustomer,
        Action onNewCustomer,
        Action<PosCartLine> onEditLine,
        Action<int, decimal> onAdjustQty,
        Action<int> onRemoveLine,
        Action<string> onDiscountText,
        Action onToggleDiscountMode,
        Action onToggleDelivery,
        Action<string> onDeliveryCharge,
        Action<string> onDeliveryCourier,
        Action<string> onTrackingNumber,
        Action<int> onSelectPayIdx,
        Action<int, PaymentMethod, string> onUpdatePayment,
        Action<int> onRemovePayment,
        Action<PaymentMethod> onAddPaymentMethod,
        Action<decimal> onDenomination,
        Action<string> onNumpadKey,
        Action onToggleNumpad,
        Action<string> onNotes,
        Action onSaveDraft,
        Action onCompleteSale,
        Action onClearCart)
    {
        var tape = new MauiReactor.VStack().Spacing(6);
        if (cart.Count == 0)
        {
            tape.Add(PosUi.EmptyCard("Cart is empty", "Tap items or scan barcodes on the left."));
        }
        else
        {
            foreach (var line in cart)
            {
                var captured = line;
                tape.Add(RenderCartLine(
                    captured,
                    currency,
                    isCompact,
                    () => onEditLine(captured),
                    d => onAdjustQty(captured.Product.Id, d),
                    () => onRemoveLine(captured.Product.Id)));
            }
        }

        var payList = new MauiReactor.VStack().Spacing(6);
        for (var i = 0; i < payments.Count; i++)
        {
            var idx = i;
            var p = payments[idx];
            var isSel = idx == activePayIdx;
            payList.Add(new MauiReactor.Border(
                new MauiReactor.Grid
                {
                    PosUi.ChipButton(PosFormat.PaymentMethodLabel(p.Method), isSel, () => onSelectPayIdx(idx), PosColors.Primary).GridColumn(0),
                    PosUi.StableEntry(
                        p.AmountText,
                        v => onUpdatePayment(idx, p.Method, v),
                        idx == 0 ? total.ToString("0.00", CultureInfo.InvariantCulture) : "0.00",
                        keyboard: Keyboard.Numeric,
                        onFocused: () => onSelectPayIdx(idx),
                        fontSize: 14,
                        fontAttributes: FontAttributes.Bold,
                        horizontalTextAlignment: TextAlignment.End)
                        .GridColumn(1),
                    payments.Count > 1
                        ? new MauiReactor.Label("✕").FontSize(13).TextColor(PosColors.Danger).Padding(8, 4).VCenter()
                            .OnClickableTap(() => onRemovePayment(idx)).GridColumn(2)
                        : (VisualNode)new MauiReactor.BoxView().WidthRequest(0).GridColumn(2)
                }.Rows("Auto").Columns("Auto,*,Auto")
            )
            .StrokeShape(new RoundRectangle().CornerRadius(10))
            .Stroke(isSel ? PosColors.Primary : PosColors.BorderStrong)
            .StrokeThickness(1)
            .BackgroundColor(PosColors.Surface)
            .Padding(8, 2));
        }

        var addMethodStrip = new MauiReactor.ScrollView(
            new MauiReactor.HStack
            {
                PosUi.ChipButton("+ Cash", false, () => onAddPaymentMethod(PaymentMethod.Cash)),
                PosUi.ChipButton("+ Card", false, () => onAddPaymentMethod(PaymentMethod.Card)),
                PosUi.ChipButton("+ Wallet", false, () => onAddPaymentMethod(PaymentMethod.MobileWallet)),
                PosUi.ChipButton("+ Bank", false, () => onAddPaymentMethod(PaymentMethod.BankTransfer)),
                requiresDelivery ? PosUi.ChipButton("+ COD", false, () => onAddPaymentMethod(PaymentMethod.CashOnDelivery), PosColors.Warning) : new MauiReactor.BoxView().WidthRequest(0)
            }.Spacing(6)
        ).Orientation(ScrollOrientation.Horizontal);

        var denomStrip = new MauiReactor.ScrollView(
            new MauiReactor.HStack
            {
                PosUi.ChipButton("Exact", false, () => onDenomination(total), PosColors.Success),
                PosUi.ChipButton("100", false, () => onDenomination(100)),
                PosUi.ChipButton("500", false, () => onDenomination(500)),
                PosUi.ChipButton("1000", false, () => onDenomination(1000)),
                PosUi.ChipButton("2000", false, () => onDenomination(2000)),
                PosUi.ChipButton("5000", false, () => onDenomination(5000))
            }.Spacing(6)
        ).Orientation(ScrollOrientation.Horizontal);

        var headerBlock = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.SelectorField(
                    "Customer",
                    customerName,
                    customerId.HasValue
                        ? (customerBal > 0 ? $"Previous Due: {PosFormat.Money(customerBal, currency)}" : (customerBal < 0 ? $"Credit: {PosFormat.Money(-customerBal, currency)}" : "Account Settled"))
                        : "Tap to select or add customer",
                    onPickCustomer,
                    customerId.HasValue ? onClearCustomer : null,
                    customerId.HasValue).GridColumn(0),
                PosUi.SecondaryButton("+ New", onNewCustomer).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,Auto"),

            originalSaleId.HasValue
                ? PosUi.Banner($"Return / Exchange Mode against Sale #{originalSaleId.Value}", isError: false)
                : (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
        }.Spacing(6);

        VisualNode deliveryFieldsNode = !requiresDelivery
            ? (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
            : isCompact
                ? new MauiReactor.VStack
                {
                    new MauiReactor.Grid
                    {
                        PosUi.InputField("Charge", deliveryChargeText, onDeliveryCharge, "0", keyboard: Keyboard.Numeric).GridColumn(0).Margin(0, 0, 4, 0),
                        PosUi.InputField("Courier", deliveryCourier, onDeliveryCourier, "Pathao / Steadfast").GridColumn(1).Margin(4, 0, 0, 0)
                    }.Rows("Auto").Columns("*,*"),
                    PosUi.InputField("Tracking", trackingNumber, onTrackingNumber, "TRK...")
                }.Spacing(6)
                : new MauiReactor.Grid
                {
                    PosUi.InputField("Charge", deliveryChargeText, onDeliveryCharge, "0", keyboard: Keyboard.Numeric).GridColumn(0),
                    PosUi.InputField("Courier", deliveryCourier, onDeliveryCourier, "Pathao / Steadfast").GridColumn(1).Margin(6, 0, 0, 0),
                    PosUi.InputField("Tracking", trackingNumber, onTrackingNumber, "TRK...").GridColumn(2).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("0.8*,1*,1*");

        var footerContent = new MauiReactor.VStack
        {
            new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

            user.HasPolicy(PosPolicies.ApplyDiscount)
                ? new MauiReactor.Grid
                {
                    PosUi.InputField(discountPercent ? "Discount (%)" : $"Discount ({currency})", discountText, onDiscountText, "0", keyboard: Keyboard.Numeric).GridColumn(0),
                    PosUi.SecondaryButton(discountPercent ? "Switch to Flat" : "Switch to %", onToggleDiscountMode).VEnd().GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,Auto")
                : (VisualNode)new MauiReactor.BoxView().HeightRequest(0),

            deliveryFeatureEnabled
                ? new MauiReactor.VStack
                {
                    new MauiReactor.HStack
                    {
                        PosUi.ChipButton(requiresDelivery ? "Delivery / COD: ON" : "+ Online Delivery / COD", requiresDelivery, onToggleDelivery, PosColors.Info)
                    },
                    deliveryFieldsNode
                }.Spacing(6)
                : (VisualNode)new MauiReactor.BoxView().HeightRequest(0),

            new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label("Subtotal").FontSize(12).TextColor(PosColors.TextSecondary).GridColumn(0),
                    new MauiReactor.Label(PosFormat.Money(subtotal, currency)).FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                discount > 0
                    ? new MauiReactor.Grid
                    {
                        new MauiReactor.Label("Discount").FontSize(12).TextColor(PosColors.SuccessText).GridColumn(0),
                        new MauiReactor.Label($"-{PosFormat.Money(discount, currency)}").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.SuccessText).GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto")
                    : (VisualNode)new MauiReactor.BoxView().HeightRequest(0),
                new ShinyShineBorder
                {
                    new MauiReactor.Border(
                        new MauiReactor.Grid
                        {
                            new MauiReactor.Label("NET PAYABLE").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter().GridColumn(0),
                            new MauiReactor.Label(PosFormat.Money(total, currency)).FontSize(20).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).VCenter().GridColumn(1)
                        }.Rows("Auto").Columns("*,Auto")
                    )
                    .StrokeShape(new RoundRectangle().CornerRadius(12))
                    .Stroke(cart.Count > 0 ? PosColors.PrimaryBorder : PosColors.Border)
                    .StrokeThickness(1)
                    .BackgroundColor(cart.Count > 0 ? PosColors.PrimarySoft : PosColors.SurfaceMuted)
                    .Padding(12, 8)
                }
                .CornerRadius(12)
                .BorderWidth(1.5)
                .IsRunning(cart.Count > 0)
                .RespectReducedMotion(true)
            }.Spacing(3),

            new MauiReactor.Grid
            {
                new MauiReactor.Label("SPLIT PAYMENTS").FontSize(11).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextMuted).VCenter().GridColumn(0),
                PosUi.ChipButton(showNumpad ? "Hide Keypad" : "Show Keypad", showNumpad, onToggleNumpad).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"),

            payList,
            addMethodStrip,
            denomStrip,
            showNumpad ? RenderTouchNumpad(onNumpadKey) : (VisualNode)new MauiReactor.BoxView().HeightRequest(0),

            new MauiReactor.Grid
            {
                new MauiReactor.Label(changeDue > 0 ? "Change Due" : "Balance Due")
                    .FontSize(12).FontAttributes(FontAttributes.Bold)
                    .TextColor(changeDue > 0 ? PosColors.SuccessText : (balanceDue > 0 ? PosColors.WarningText : PosColors.TextMuted))
                    .GridColumn(0),
                new MauiReactor.Label(PosFormat.Money(changeDue > 0 ? changeDue : balanceDue, currency))
                    .FontSize(14).FontAttributes(FontAttributes.Bold)
                    .TextColor(changeDue > 0 ? PosColors.SuccessText : (balanceDue > 0 ? PosColors.WarningText : PosColors.SuccessText))
                    .GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"),

            PosUi.InputField("Sale Notes (optional)", notes, onNotes, "Customer note / warranty ref"),

            new MauiReactor.Grid
            {
                PosUi.SecondaryButton("Draft", onSaveDraft, cart.Count > 0 && !submitting).GridColumn(0),
                PosUi.SecondaryButton("Clear", onClearCart, cart.Count > 0 && !submitting).GridColumn(1).Margin(6, 0),
                PosUi.PrimaryButton(
                    submitting ? "Processing…" : "Complete Sale",
                    onCompleteSale,
                    cart.Count > 0 && !submitting,
                    PosColors.Success).GridColumn(2)
            }.Rows("Auto").Columns("Auto,Auto,*")
        }.Spacing(8);

        if (isCompact)
        {
            return PosUi.Card(
                new MauiReactor.VStack
                {
                    headerBlock,
                    tape,
                    footerContent
                }.Spacing(10),
                padding: new Thickness(10)
            );
        }

        return PosUi.Card(
            new MauiReactor.Grid
            {
                headerBlock.GridRow(0).Margin(0, 0, 0, 8),
                new MauiReactor.ScrollView(tape).GridRow(1),
                new MauiReactor.ScrollView(footerContent).GridRow(2).MaximumHeightRequest(480)
            }
            .Rows("Auto,*,Auto")
            .Columns("*"),
            padding: new Thickness(12)
        );
    }

    private static MauiReactor.Border RenderCartLine(PosCartLine line, string currency, bool isCompact, Action onEdit, Action<decimal> onAdjustQty, Action onRemove)
    {
        var minusBtn = PosUi.SecondaryButton("-", () => onAdjustQty(-1))
            .MinimumHeightRequest(32)
            .MinimumWidthRequest(32)
            .Padding(10, 4);
        var plusBtn = PosUi.SecondaryButton("+", () => onAdjustQty(1))
            .MinimumHeightRequest(32)
            .MinimumWidthRequest(32)
            .Padding(10, 4);

        VisualNode body = isCompact
            ? new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label(line.Product.Name)
                        .FontSize(13)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                        .VCenter()
                        .OnClickableTap(onEdit)
                        .GridColumn(0),
                    new MauiReactor.Label(PosFormat.Money(line.LineTotal, currency))
                        .FontSize(13)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.Primary)
                        .VCenter()
                        .Margin(8, 0, 4, 0)
                        .GridColumn(1),
                    new MauiReactor.Label("✕")
                        .FontSize(13)
                        .TextColor(PosColors.Danger)
                        .Padding(6, 4)
                        .VCenter()
                        .OnClickableTap(onRemove)
                        .GridColumn(2)
                }.Rows("Auto").Columns("*,Auto,Auto"),

                new MauiReactor.Grid
                {
                    new MauiReactor.Label($"{PosFormat.Money(line.UnitPrice, currency)} / {line.Product.Unit} · Tap to edit")
                        .FontSize(11)
                        .TextColor(line.UnitPrice < line.BasePrice ? PosColors.SuccessText : PosColors.TextMuted)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                        .VCenter()
                        .OnClickableTap(onEdit)
                        .GridColumn(0),
                    new MauiReactor.HStack
                    {
                        minusBtn,
                        new MauiReactor.Label($"{line.Quantity:0.##}")
                            .FontSize(13)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary)
                            .VCenter()
                            .MinimumWidthRequest(26)
                            .HorizontalTextAlignment(TextAlignment.Center)
                            .OnClickableTap(onEdit),
                        plusBtn
                    }.Spacing(6).VCenter().GridColumn(1)
                }.Rows("Auto").Columns("*,Auto")
            }.Spacing(6)
            : new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(line.Product.Name)
                        .FontSize(13)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .LineBreakMode(LineBreakMode.TailTruncation),
                    new MauiReactor.Label($"{PosFormat.Money(line.UnitPrice, currency)} / {line.Product.Unit}  ·  Tap to edit price/qty")
                        .FontSize(11)
                        .TextColor(line.UnitPrice < line.BasePrice ? PosColors.SuccessText : PosColors.TextMuted)
                }
                .Spacing(2)
                .VCenter()
                .OnClickableTap(onEdit)
                .GridColumn(0),

                new MauiReactor.HStack
                {
                    minusBtn,
                    new MauiReactor.Label($"{line.Quantity:0.##}")
                        .FontSize(13)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .VCenter()
                        .MinimumWidthRequest(26)
                        .HorizontalTextAlignment(TextAlignment.Center)
                        .OnClickableTap(onEdit),
                    plusBtn,
                    new MauiReactor.Label(PosFormat.Money(line.LineTotal, currency))
                        .FontSize(13)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.Primary)
                        .VCenter()
                        .Margin(4, 0),
                    new MauiReactor.Label("✕")
                        .FontSize(13)
                        .TextColor(PosColors.Danger)
                        .Padding(6, 4)
                        .VCenter()
                        .OnClickableTap(onRemove)
                }
                .Spacing(4)
                .VCenter()
                .GridColumn(1)
            }.Rows("Auto").Columns("*,Auto");

        var border = new MauiReactor.Border(body)
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .Stroke(PosColors.Border)
        .StrokeThickness(1)
        .BackgroundColor(PosColors.SurfaceMuted)
        .Padding(8, 6)
        .WithContextMenu(
            new PosContextAction("+1 Quantity", () => onAdjustQty(1)),
            new PosContextAction("-1 Quantity", () => onAdjustQty(-1)),
            new PosContextAction("Edit Price / Qty / Discount", onEdit),
            PosContextAction.Separator,
            new PosContextAction("Remove Line", onRemove));
        border.Key = line.Product.Id;
        return border;
    }

    private static VisualNode RenderTouchNumpad(Action<string> onKey)
    {
        var keys = new[]
        {
            new[] { "7", "8", "9", "⌫" },
            new[] { "4", "5", "6", "CLR" },
            new[] { "1", "2", "3", "." },
            new[] { "0", "00", "000", "EXACT" }
        };
        var rows = new MauiReactor.VStack().Spacing(4);
        foreach (var rowKeys in keys)
        {
            var grid = new MauiReactor.Grid().Rows("Auto").Columns("*,*,*,*");
            for (var c = 0; c < rowKeys.Length; c++)
            {
                var k = rowKeys[c];
                grid.Add(PosUi.SecondaryButton(k, () => onKey(k)).GridColumn(c).Margin(c == 0 ? 0 : 2, 0, c == 3 ? 0 : 2, 0));
            }
            rows.Add(grid);
        }
        return rows;
    }

    private static MauiReactor.Border RenderMobileCheckoutBar(IReadOnlyList<PosCartLine> cart, decimal total, string currency, bool submitting, Action onOpenCheckout)
    {
        var totalQty = cart.Sum(l => l.Quantity);
        return PosUi.Card(
            new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{cart.Count} {(cart.Count == 1 ? "item" : "items")} · Total {PosFormat.Money(total, currency)}")
                        .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label("Tap to adjust split payment & complete")
                        .FontSize(11).TextColor(PosColors.TextMuted)
                }.VCenter().GridColumn(0),
                new ShinyBadgeView
                {
                    PosUi.PrimaryButton("Checkout →", onOpenCheckout, !submitting, PosColors.Success)
                }
                .Text(totalQty > 0 ? $"{totalQty:0.##}" : "")
                .BadgeColor(PosColors.Primary)
                .BadgeTextColor(Colors.White)
                .IsAnimated(true)
                .IsPulsing(cart.Count > 0)
                .GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"),
            padding: new Thickness(10, 7),
            background: PosColors.SurfaceMuted
        );
    }

    // ── Modals ────────────────────────────────────────────────────────────────

    private static VisualNode RenderLineEditModal(
        PosCartLine line,
        string currency,
        string qtyText,
        string priceText,
        string discText,
        Action<string> setQtyText,
        Action<string> setPriceText,
        Action<string> setDiscText,
        Action onApply,
        Action onCancel,
        bool isCompact) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                new MauiReactor.Label(line.Product.Name).FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField($"Quantity ({line.Product.Unit})", qtyText, setQtyText, "1", keyboard: Keyboard.Numeric),
                PosUi.InputField($"Unit Price ({currency})", priceText, setPriceText, line.Product.Price.ToString("0.00"), keyboard: Keyboard.Numeric),
                PosUi.InputField("Line Discount (%)", discText, setDiscText, "0", keyboard: Keyboard.Numeric),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onCancel),
                    PosUi.PrimaryButton("Apply Line Changes", onApply)
                }.Spacing(8)
            }.Spacing(12),
            onCancel,
            "Edit Cart Line",
            isCompact);

    private static VisualNode RenderBillModal(
        SaleBill bill,
        string currency,
        int widthMm,
        string? thermalText,
        bool loadingThermal,
        Action<int> setWidthMm,
        Action onCopy,
        Action onShare,
        Action onExchange,
        Action onClose,
        bool isCompact = false)
    {
        var linesStack = new MauiReactor.VStack().Spacing(4);
        foreach (var line in bill.Lines)
        {
            linesStack.Add(new MauiReactor.Grid
            {
                new MauiReactor.Label($"{line.Name} ({line.Quantity:0.##} × {PosFormat.Money(line.UnitPrice, currency)})")
                    .FontSize(12).TextColor(PosColors.TextPrimary).GridColumn(0),
                new MauiReactor.Label(PosFormat.Money(line.Total, currency))
                    .FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"));
        }

        return PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"Receipt {bill.Number}").FontSize(16).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{bill.At.ToLocalTime():yyyy-MM-dd HH:mm} · {bill.Location} · {bill.Cashier}")
                            .FontSize(11).TextColor(PosColors.TextMuted)
                    }.GridColumn(0),
                    PosUi.Pill(bill.IsVoided ? "VOIDED" : PosFormat.Money(bill.Total, currency),
                        bill.IsVoided ? PosColors.DangerSoft : PosColors.SuccessSoft,
                        bill.IsVoided ? PosColors.DangerText : PosColors.SuccessText).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),

                linesStack,
                new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

                new MauiReactor.FlexLayout
                {
                    PosUi.ChipButton("80mm Thermal", widthMm == 80, () => setWidthMm(80)).Margin(0, 0, 6, 6),
                    PosUi.ChipButton("58mm Thermal", widthMm == 58, () => setWidthMm(58)).Margin(0, 0, 6, 6),
                    PosUi.SecondaryButton("Copy Receipt", onCopy, !string.IsNullOrWhiteSpace(thermalText)).Margin(0, 0, 6, 6),
                    PosUi.SecondaryButton("Print / Share", onShare, !string.IsNullOrWhiteSpace(thermalText)).Margin(0, 0, 0, 6)
                }.Wrap(FlexWrap.Wrap),

                loadingThermal
                    ? PosUi.LoadingBox("Formatting thermal receipt…")
                    : !string.IsNullOrWhiteSpace(thermalText)
                        ? PosUi.Card(
                            new MauiReactor.Label(thermalText)
                                .FontFamily("Courier")
                                .FontSize(11)
                                .TextColor(PosColors.TextPrimary),
                            padding: new Thickness(10),
                            background: PosColors.SurfaceMuted)
                        : (VisualNode)new MauiReactor.BoxView().HeightRequest(0),

                new MauiReactor.HStack
                {
                    !bill.IsVoided
                        ? PosUi.SecondaryButton("Exchange / Return", onExchange)
                        : new MauiReactor.BoxView().WidthRequest(0),
                    PosUi.PrimaryButton("Done / New Sale", onClose)
                }.Spacing(8)
            }.Spacing(10),
            onClose,
            $"Invoice {bill.Number}",
            isCompact);
    }

    private static VisualNode RenderReceiptLookupModal(string text, bool busy, Action<string> setText, Action onFind, Action onCancel, bool isCompact) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Receipt Number", text, setText, "e.g. INV-20261218-0001", onCompleted: onFind),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onCancel),
                    PosUi.PrimaryButton(busy ? "Searching…" : "Find Receipt", onFind, !busy)
                }.Spacing(8)
            }.Spacing(12),
            onCancel,
            "Find Receipt",
            isCompact);

    private static VisualNode RenderNewCustomerModal(
        string name,
        string phone,
        bool saving,
        Action<string> setName,
        Action<string> setPhone,
        Action onSave,
        Action onCancel,
        bool isCompact) =>
        PosUi.ModalOverlay(
            new MauiReactor.VStack
            {
                PosUi.InputField("Customer Name", name, setName, "Full name"),
                PosUi.InputField("Phone Number", phone, setPhone, "Optional", keyboard: Keyboard.Telephone),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Cancel", onCancel),
                    PosUi.PrimaryButton(saving ? "Saving…" : "Save Customer", onSave, !saving)
                }.Spacing(8)
            }.Spacing(12),
            onCancel,
            "Add Customer",
            isCompact);

    private static VisualNode RenderDraftsModal(
        SalesDraftRow[] drafts,
        string currency,
        Action<Guid> onLoad,
        Action<Guid> onDiscard,
        Action onClose,
        bool isCompact)
    {
        var stack = new MauiReactor.VStack().Spacing(8);
        if (drafts.Length == 0)
        {
            stack.Add(PosUi.EmptyCard("No server drafts", "Save a draft from the register to resume it from any terminal."));
        }
        else
        {
            foreach (var d in drafts)
            {
                var captured = d;
                stack.Add(PosUi.Card(
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label(captured.Number).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label($"{captured.Customer ?? "Walk-in"} · {PosFormat.Money(captured.Total, currency)}")
                                .FontSize(12).TextColor(PosColors.TextSecondary)
                        }.GridColumn(0),
                        new MauiReactor.HStack
                        {
                            PosUi.SecondaryButton("Discard", () => onDiscard(captured.RequestId)),
                            PosUi.PrimaryButton("Load", () => onLoad(captured.RequestId))
                        }.Spacing(6).GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"),
                    padding: new Thickness(10)
                ));
            }
        }
        return PosUi.ModalOverlay(stack, onClose, "Server Held Drafts", isCompact);
    }

    private static VisualNode RenderPickerOverlay(
        string? mode,
        SalesOptions? options,
        IReadOnlyList<Lookup> categories,
        int locationId,
        int? customerId,
        int? categoryId,
        string sortBy,
        string currency,
        PosApiClient api,
        Action<int> onLocationSelected,
        Action<int?, PickerOption?> onCustomerSelected,
        Action<int?> onCategorySelected,
        Action<string> onSortSelected,
        Action onClose,
        bool isCompact)
    {
        if (mode is null) return new MauiReactor.BoxView().HeightRequest(0);
        return mode switch
        {
            "location" => new SearchablePickerModal()
                .Title("Select Selling Location")
                .StaticItems((options?.Locations ?? []).Select(l => new PickerOption(
                    l.Id, l.Name,
                    "Continuous Cash Drawer",
                    "Active",
                    PosColors.SuccessSoft,
                    PosColors.SuccessText)).ToArray())
                .SelectedId(locationId)
                .OnSelect(opt => { if (opt is not null) onLocationSelected(opt.Id); })
                .OnClose(onClose),
            "customer" => new SearchablePickerModal()
                .Title("Select Customer")
                .SelectedId(customerId)
                .OnSelect(opt => onCustomerSelected(opt?.Id, opt))
                .OnClose(onClose)
                .AllowClear(true)
                .ClearLabel("Walk-in Customer")
                .LoadPageAsync((q, p, s, ct) => LoadCustomersPickerPageAsync(api, currency, q, p, s, ct)),
            "category" => new SearchablePickerModal()
                .Title("Filter Category")
                .StaticItems(categories.Select(c => new PickerOption(c.Id, c.Name)).ToArray())
                .SelectedId(categoryId)
                .OnSelect(opt => onCategorySelected(opt?.Id))
                .OnClose(onClose)
                .AllowClear(true)
                .ClearLabel("All Categories"),
            "sort" => new SearchablePickerModal()
                .Title("Sort Catalog")
                .StaticItems([
                    new PickerOption(1, "Name (A–Z)", "Alphabetical"),
                    new PickerOption(2, "Price (Low → High)", "Cheapest first"),
                    new PickerOption(3, "Price (High → Low)", "Premium first"),
                    new PickerOption(4, "Stock (High → Low)", "Best availability")
                ])
                .SelectedId(sortBy switch { "price_asc" => 2, "price_desc" => 3, "stock_desc" => 4, _ => 1 })
                .OnSelect(opt => onSortSelected(opt?.Id switch { 2 => "price_asc", 3 => "price_desc", 4 => "stock_desc", _ => "name" }))
                .OnClose(onClose),
            _ => new MauiReactor.BoxView().HeightRequest(0)
        };
    }

    // ── Logic & Async Helpers ─────────────────────────────────────────────────

    private static string SortLabel(string sort) => sort switch
    {
        "price_asc" => "Price Low–High",
        "price_desc" => "Price High–Low",
        "stock_desc" => "Highest Stock",
        _ => "Name (A–Z)"
    };

    private static void AddProductToCart(SalesProduct item, Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart, Action clearError)
    {
        clearError();
        updateCart(prev =>
        {
            var idx = -1;
            for (var i = 0; i < prev.Count; i++)
            {
                if (prev[i].Product.Id == item.Id) { idx = i; break; }
            }
            if (idx < 0) return [.. prev, new PosCartLine(item, 1m, item.Price, item.Price)];
            var list = prev.ToList();
            list[idx] = list[idx] with { Quantity = list[idx].Quantity + 1m };
            return list;
        });
    }

    private static void AdjustCartQty(int productId, decimal delta, Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart, Action clearError)
    {
        clearError();
        updateCart(prev =>
        {
            var list = prev.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].Product.Id != productId) continue;
                var next = list[i].Quantity + delta;
                if (next <= 0) list.RemoveAt(i);
                else list[i] = list[i] with { Quantity = next };
                break;
            }
            return list;
        });
    }

    private static void OpenLineEditor(PosCartLine line, Action<PosCartLine?> setEditingLine, Action<string> setQty, Action<string> setPrice, Action<string> setDisc)
    {
        setQty(line.Quantity.ToString("0.###", CultureInfo.InvariantCulture));
        setPrice(line.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture));
        setDisc("");
        setEditingLine(line);
    }

    private static void ApplyLineEdit(
        PosCartLine line,
        string qtyText,
        string priceText,
        string discText,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action close,
        Action<string?> setError)
    {
        if (!decimal.TryParse(qtyText, NumberStyles.Number, CultureInfo.InvariantCulture, out var qty) || qty <= 0)
        {
            setError("Enter a valid positive quantity.");
            return;
        }
        if (!decimal.TryParse(priceText, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            setError("Enter a valid unit price.");
            return;
        }
        if (decimal.TryParse(discText, NumberStyles.Number, CultureInfo.InvariantCulture, out var pct) && pct > 0 && pct <= 100)
        {
            price = decimal.Round(price * (1m - pct / 100m), 2, MidpointRounding.AwayFromZero);
        }
        updateCart(prev => prev.Select(l => l.Product.Id == line.Product.Id ? l with { Quantity = qty, UnitPrice = price } : l).ToList());
        close();
    }

    private static void UpdatePaymentRow(int idx, PaymentMethod method, string amtText, IReadOnlyList<PosPaymentRow> payments, Action<IReadOnlyList<PosPaymentRow>> setPayments)
    {
        var list = payments.ToList();
        if (idx >= 0 && idx < list.Count)
        {
            list[idx] = new PosPaymentRow(method, amtText);
            setPayments(list);
        }
    }

    private static void RemovePaymentRow(int idx, IReadOnlyList<PosPaymentRow> payments, int activeIdx, Action<IReadOnlyList<PosPaymentRow>> setPayments, Action<int> setActiveIdx)
    {
        if (payments.Count <= 1) return;
        var list = payments.ToList();
        list.RemoveAt(idx);
        setPayments(list);
        setActiveIdx(Math.Clamp(activeIdx, 0, list.Count - 1));
    }

    private static void AddPaymentRow(PaymentMethod method, decimal remainingDue, IReadOnlyList<PosPaymentRow> payments, Action<IReadOnlyList<PosPaymentRow>> setPayments, Action<int> setActiveIdx)
    {
        var list = payments.ToList();
        list.Add(new PosPaymentRow(method, remainingDue > 0 ? remainingDue.ToString("0.00", CultureInfo.InvariantCulture) : ""));
        setPayments(list);
        setActiveIdx(list.Count - 1);
    }

    private static void ApplyDenomination(decimal amount, decimal total, int activeIdx, IReadOnlyList<PosPaymentRow> payments, Action<IReadOnlyList<PosPaymentRow>> setPayments)
    {
        var list = payments.ToList();
        var idx = Math.Clamp(activeIdx, 0, list.Count - 1);
        var val = Math.Max(0m, amount);
        list[idx] = list[idx] with { AmountText = val.ToString("0.##", CultureInfo.InvariantCulture) };
        setPayments(list);
    }

    private static void ApplyNumpadKey(string key, int activeIdx, IReadOnlyList<PosPaymentRow> payments, Action<IReadOnlyList<PosPaymentRow>> setPayments)
    {
        var list = payments.ToList();
        var idx = Math.Clamp(activeIdx, 0, list.Count - 1);
        var cur = list[idx].AmountText ?? "";
        var next = key switch
        {
            "CLR" => "",
            "⌫" => cur.Length > 0 ? cur[..^1] : "",
            "EXACT" => cur,
            "." => cur.Contains('.') ? cur : (cur.Length == 0 ? "0." : cur + "."),
            _ => cur + key
        };
        list[idx] = list[idx] with { AmountText = next };
        setPayments(list);
    }

    private static void ParkCurrentBill(
        IReadOnlyList<PosCartLine> cart,
        IReadOnlyList<PosHeldTab> heldTabs,
        int tabCounter,
        Guid requestId,
        int? customerId,
        CustomerOption? customerSummary,
        string discountText,
        bool discountPercent,
        IReadOnlyList<PosPaymentRow> payments,
        string notes,
        bool requiresDelivery,
        string deliveryChargeText,
        string deliveryCourier,
        string trackingNumber,
        int? originalSaleId,
        Action<IReadOnlyList<PosHeldTab>> setHeldTabs,
        Action<int> setTabCounter,
        Action resetSale,
        Action<string?> setNotice,
        Action<string?> setError)
    {
        if (cart.Count == 0)
        {
            setError("Add items to the cart before parking a bill.");
            return;
        }
        var label = customerSummary?.Name ?? $"Bill #{tabCounter}";
        var held = new PosHeldTab(
            Guid.NewGuid(), label, requestId, customerId, customerSummary, cart,
            discountText, discountPercent, payments, notes, requiresDelivery, deliveryChargeText,
            deliveryCourier, trackingNumber, originalSaleId);
        setHeldTabs([.. heldTabs, held]);
        setTabCounter(tabCounter + 1);
        resetSale();
        setNotice($"Parked '{label}'. You can switch back any time from the top bar.");
    }

    private static void ResumeParkedTab(
        PosHeldTab tab,
        IReadOnlyList<PosHeldTab> heldTabs,
        Action<IReadOnlyList<PosHeldTab>> setHeldTabs,
        Action<Guid> setRequestId,
        Action<int?> setCustomerId,
        Action<CustomerOption?> setCustomerSummary,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action<string> setDiscountText,
        Action<bool> setDiscountPercent,
        Action<IReadOnlyList<PosPaymentRow>> setPayments,
        Action<int> setActivePayIdx,
        Action<string> setNotes,
        Action<bool> setRequiresDelivery,
        Action<string> setDeliveryChargeText,
        Action<string> setDeliveryCourier,
        Action<string> setTrackingNumber,
        Action<int?> setOriginalSaleId,
        Action<string?> setNotice)
    {
        setHeldTabs(heldTabs.Where(t => t.TabId != tab.TabId).ToList());
        setRequestId(tab.RequestId);
        setCustomerId(tab.CustomerId);
        setCustomerSummary(tab.CustomerSummary);
        updateCart(_ => tab.Cart);
        setDiscountText(tab.DiscountText);
        setDiscountPercent(tab.DiscountPercent);
        setPayments(tab.Payments);
        setActivePayIdx(0);
        setNotes(tab.Notes);
        setRequiresDelivery(tab.RequiresDelivery);
        setDeliveryChargeText(tab.DeliveryChargeText);
        setDeliveryCourier(tab.DeliveryCourier);
        setTrackingNumber(tab.TrackingNumber);
        setOriginalSaleId(tab.OriginalSaleId);
        setNotice($"Resumed '{tab.Label}'.");
    }

    private static void StartExchangeFromBill(
        SaleBill bill,
        SalesOptions? options,
        Action<int?> setOriginalSaleId,
        Action<int?> setCustomerId,
        Action<CustomerOption?> setCustomerSummary,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action<SaleBill?> setCompletedBill,
        Action<string?> setNotice)
    {
        setOriginalSaleId(bill.Id);
        if (!string.IsNullOrWhiteSpace(bill.Customer))
        {
            var match = options?.Customers.FirstOrDefault(c => string.Equals(c.Name, bill.Customer, StringComparison.OrdinalIgnoreCase));
            setCustomerId(match?.Id);
            setCustomerSummary(match);
        }
        updateCart(_ => bill.Lines.Select(l => new PosCartLine(
            new SalesProduct(l.ProductId, l.Name, l.Barcode, l.Unit, l.UnitPrice, 0m, true),
            -Math.Abs(l.Quantity),
            l.UnitPrice,
            l.UnitPrice)).ToList());
        setCompletedBill(null);
        setNotice($"Exchange started against #{bill.Number}. Add replacement items or adjust return quantities.");
    }

    private static async Task LoadInitialAsync(
        PosApiClient api,
        PosRealtimeClient realtime,
        int currentLocationId,
        Action<SalesOptions?> setOptions,
        Action<IReadOnlyList<Lookup>> setCategories,
        Action<decimal?> setDrawerBalance,
        Action<int> setLocationId,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            var optTask = api.GetSalesOptionsAsync(ct);
            var catTask = api.GetCategoriesAsync(ct);
            var drawerTask = api.GetCashDrawerAsync(ct: ct);
            await Task.WhenAll(optTask, catTask, drawerTask);

            var opt = optTask.Result;
            setOptions(opt);
            setCategories(catTask.Result);

            var nextLocId = currentLocationId;
            if (nextLocId <= 0)
            {
                nextLocId = opt.DefaultLocationId
                    ?? opt.OpenLocationIds.FirstOrDefault();
                if (nextLocId <= 0 && opt.Locations.Length > 0)
                    nextLocId = opt.Locations[0].Id;
                if (nextLocId > 0) setLocationId(nextLocId);
            }

            var locDrawer = drawerTask.Result.Locations.FirstOrDefault(l => l.Id == nextLocId);
            setDrawerBalance(locDrawer?.Balance ?? drawerTask.Result.CurrentCash);
            if (nextLocId > 0) _ = realtime.JoinLocationAsync(nextLocId);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task LoadCatalogDebouncedAsync(
        PosApiClient api,
        int locationId,
        string search,
        int? categoryId,
        bool inStockOnly,
        string sort,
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
            if (!string.IsNullOrWhiteSpace(search))
            {
                await Task.Delay(180, ct).ConfigureAwait(false);
            }
            var res = await api.GetSalesCatalogAsync(locationId, search, categoryId, inStockOnly, sort, page, pageSize, ct).ConfigureAwait(false);
            if (!ct.IsCancellationRequested)
            {
                setProducts(res.Items);
                setTotalCount(res.Pagination.Total);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!ct.IsCancellationRequested) setError(ex.Message); }
        finally { if (!ct.IsCancellationRequested) setSearching(false); }
    }

    private static async Task QuickBarcodeScanAsync(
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
            catch (Exception ex) { setError(ex.Message); return; }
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
        IReadOnlyList<PosPaymentRow> payments,
        string notes,
        bool requiresDelivery,
        decimal deliveryCharge,
        string deliveryCourier,
        string trackingNumber,
        int? originalSaleId,
        bool complete,
        bool submitting,
        int optionsTick,
        string currency,
        IToaster toaster,
        IConfettiService confetti,
        IProgressLineService progress,
        Action<bool> setSubmitting,
        Action<string?> setError,
        Action<string?> setNotice,
        Action<SaleBill?> setCompletedBill,
        Action<int> setOptionsTick,
        Action<int> setCatalogTick,
        int catalogTick,
        Action resetSale)
    {
        if (submitting) return;
        if (locationId <= 0) { setError("Select a store location first."); return; }
        if (cart.Count == 0) { setError("Add at least one item to the cart."); return; }
        if (discount > 0 && !user.HasPolicy(PosPolicies.ApplyDiscount))
        {
            setError("Your account does not have permission to apply discounts.");
            return;
        }

        setSubmitting(true);
        setError(null);
        setNotice(null);
        using var progressHandle = progress.Start();
        try
        {
            var hasExplicit = payments.Any(p => p.Amount > 0);
            var splitInputs = hasExplicit
                ? payments.Where(p => p.Amount > 0).Select(p => new PaymentInput(p.Method, p.Amount)).ToArray()
                : (tendered > 0 ? [new PaymentInput(payments[0].Method, tendered)] : []);

            var primaryMethod = splitInputs.Length > 0 ? splitInputs[0].Method : payments[0].Method;
            var command = new SalesCommand(
                requestId,
                locationId,
                customerId,
                cart.Select(l => new SalesLine(l.Product.Id, l.Quantity, l.UnitPrice)).ToArray(),
                discount,
                tendered,
                primaryMethod,
                string.IsNullOrWhiteSpace(notes) ? null : notes.Trim())
            {
                WorkingDate = options?.WorkingDate,
                Payments = splitInputs,
                OriginalSaleId = originalSaleId,
                RequiresDelivery = requiresDelivery,
                DeliveryCharge = deliveryCharge,
                DeliveryCourier = string.IsNullOrWhiteSpace(deliveryCourier) ? null : deliveryCourier.Trim(),
                TrackingNumber = string.IsNullOrWhiteSpace(trackingNumber) ? null : trackingNumber.Trim()
            };

            var result = complete ? await api.CompleteSaleAsync(command) : await api.SaveDraftAsync(command);
            if (complete)
            {
                var bill = await api.GetBillAsync(result.Id);
                resetSale();
                setOptionsTick(optionsTick + 1);
                setCatalogTick(catalogTick + 1);
                _ = toaster.SuccessAsync($"Sale #{result.Number} completed ({PosFormat.Money(result.Total, currency)})");
                _ = confetti.FireAsync(ConfettiPreset.Burst);
                if (bill is not null) setCompletedBill(bill);
                else setNotice($"Sale #{result.Number} completed ({PosFormat.Money(result.Total, currency)}).");
            }
            else
            {
                var msg = $"Server draft {result.Number} saved.";
                setNotice(msg);
                _ = toaster.InfoAsync(msg);
                resetSale();
                setOptionsTick(optionsTick + 1);
            }
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            _ = toaster.DangerAsync(ex.Message);
        }
        finally { setSubmitting(false); }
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
        Action<IReadOnlyList<PosPaymentRow>> setPayments,
        Action<Func<IReadOnlyList<PosCartLine>, IReadOnlyList<PosCartLine>>> updateCart,
        Action<string?> setNotice)
    {
        setShowDraftsModal(false);
        setError(null);
        try
        {
            var draft = await api.GetDraftAsync(draftRequestId);
            if (draft is null) { setError("Draft could not be found."); return; }
            setRequestId(draft.RequestId);
            setLocationId(draft.LocationId);
            setCustomerId(draft.CustomerId);
            setCustomerSummary(options?.Customers.FirstOrDefault(c => c.Id == draft.CustomerId));
            setDiscountText(draft.Discount > 0 ? draft.Discount.ToString("0.##", CultureInfo.InvariantCulture) : "");
            setNotes(draft.Notes ?? "");
            if (draft.Payments is { Length: > 0 })
                setPayments(draft.Payments.Select(p => new PosPaymentRow(p.Method, p.Amount.ToString("0.##", CultureInfo.InvariantCulture))).ToArray());
            else
                setPayments([new PosPaymentRow(draft.Method, draft.Payment > 0 ? draft.Payment.ToString("0.##", CultureInfo.InvariantCulture) : "")]);
            updateCart(_ => draft.Lines.Select(l => new PosCartLine(l.Product, l.Quantity, l.UnitPrice, l.Product.Price)).ToList());
            setNotice("Held draft loaded into cart.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task DiscardDraftAsync(PosApiClient api, int optionsTick, Guid draftRequestId, Action<string?> setError, Action<string?> setNotice, Action<int> setOptionsTick)
    {
        setError(null);
        try
        {
            await api.DiscardDraftAsync(draftRequestId);
            setNotice("Draft discarded.");
            setOptionsTick(optionsTick + 1);
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task LookupReceiptAsync(
        PosApiClient api, string receiptLookupText, bool lookingUpReceipt,
        Action<bool> setLookingUpReceipt, Action<string?> setError,
        Action<bool> setShowReceiptLookupModal, Action<string> setReceiptLookupText,
        Action<SaleBill?> setCompletedBill)
    {
        var term = receiptLookupText.Trim();
        if (string.IsNullOrWhiteSpace(term) || lookingUpReceipt) return;
        setLookingUpReceipt(true);
        setError(null);
        try
        {
            var bill = await api.FindReceiptAsync(term);
            if (bill is null) { setError($"No receipt found matching '{term}'."); return; }
            setShowReceiptLookupModal(false);
            setReceiptLookupText("");
            setCompletedBill(bill);
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLookingUpReceipt(false); }
    }

    private static async Task CreateQuickCustomerAsync(
        PosApiClient api, int optionsTick, bool savingCustomer, string newCustomerName, string newCustomerPhone,
        IToaster toaster,
        Action<bool> setSavingCustomer, Action<string?> setError, Action<bool> setShowCustomerModal,
        Action<string> setNewCustomerName, Action<string> setNewCustomerPhone,
        Action<int?> setCustomerId, Action<CustomerOption?> setCustomerSummary,
        Action<int> setOptionsTick, Action<string?> setNotice)
    {
        if (savingCustomer) return;
        if (string.IsNullOrWhiteSpace(newCustomerName)) { setError("Customer name is required."); return; }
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
            _ = toaster.SuccessAsync($"Customer '{cleanName}' added.");
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            _ = toaster.DangerAsync(ex.Message);
        }
        finally { setSavingCustomer(false); }
    }

    private static async Task<PagedResult<PickerOption>> LoadCustomersPickerPageAsync(PosApiClient api, string currency, string q, int p, int size, CancellationToken ct)
    {
        var dir = await api.GetCustomersAsync(q, p, size, null, "name", ct);
        var mapped = dir.Listing.Items.Select(c => new PickerOption(
            c.Id, c.Name,
            string.IsNullOrWhiteSpace(c.Phone) ? "No phone recorded" : c.Phone,
            c.Balance == 0 ? "Settled" : (c.Balance > 0 ? $"Due {PosFormat.Money(c.Balance, currency)}" : $"Credit {PosFormat.Money(-c.Balance, currency)}"),
            c.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
            c.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText)).ToArray();
        return new PagedResult<PickerOption>(mapped, dir.Listing.Pagination);
    }
}
