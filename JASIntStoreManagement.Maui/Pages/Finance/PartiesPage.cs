using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class PartiesPage : HookComponent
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
            return PosUi.HostPage(PosUi.LoadingBox("Loading directory…"), "Customers & Suppliers", _isCompact);
        }

        var api = _api;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;

        var (tab, setTab) = UseState("customers");
        var (search, setSearch) = UseState("");
        var (balFilter, setBalFilter) = UseState("all");
        var (sortBy, setSortBy) = UseState("name");
        var (page, setPage) = UseState(1);

        var (custDir, setCustDir) = UseState<CustomerDirectory?>(null);
        var (supPage, setSupPage) = UseState<PagedResult<SupplierRow>?>(null);
        var (selCustomer, setSelCustomer) = UseState<CustomerAccount?>(null);
        var (selSupplier, setSelSupplier) = UseState<SupplierDetail?>(null);

        var (payAmt, setPayAmt) = UseState("");
        var (payNotes, setPayNotes) = UseState("");
        var (payMethod, setPayMethod) = UseState(PaymentMethod.Cash);

        var (newName, setNewName) = UseState("");
        var (newPhone, setNewPhone) = UseState("");
        var (newOpening, setNewOpening) = UseState("");
        var (showNewModal, setShowNewModal) = UseState(false);

        var (loading, setLoading) = UseState(true);
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        Hooks.UseAsyncEffect(
            ct => LoadPartiesAsync(api, tab, search, balFilter, sortBy, page, setCustDir, setSupPage, setLoading, setError, ct),
            [tab, search, balFilter, sortBy, page, tick]);

        var padH = isCompact ? 14 : 20;

        return PosUi.HostPage(Grid("Auto,Auto,*,Auto", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Customers & Suppliers").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Credit balances, due collections, supplier payables & account ledgers.").FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    PosUi.PrimaryButton(tab == "customers" ? "+ New Customer" : "+ New Supplier", () => setShowNewModal(true)).GridColumn(1)
                ),
                ScrollView(
                    HStack(
                        PosUi.ChipButton("Customers", tab == "customers", () => { setTab("customers"); setPage(1); setBalFilter("all"); }),
                        PosUi.ChipButton("Suppliers", tab == "suppliers", () => { setTab("suppliers"); setPage(1); setBalFilter("all"); }),
                        PosUi.ChipButton("Due", balFilter == "due", () => { setBalFilter("due"); setPage(1); }, PosColors.Warning),
                        PosUi.ChipButton("Credit", balFilter == "credit", () => { setBalFilter("credit"); setPage(1); }, PosColors.Success),
                        PosUi.ChipButton("All", balFilter == "all", () => { setBalFilter("all"); setPage(1); }),
                        PosUi.ChipButton("Sort: A–Z", sortBy == "name", () => { setSortBy("name"); setPage(1); }),
                        PosUi.ChipButton("Highest Bal", sortBy == "balance_desc", () => { setSortBy("balance_desc"); setPage(1); }),
                        PosUi.ChipButton("Lowest Bal", sortBy == "balance_asc", () => { setSortBy("balance_asc"); setPage(1); })
                    ).Spacing(6)
                ).Orientation(ScrollOrientation.Horizontal),
                PosUi.SearchInput(search, v => { setSearch(v); setPage(1); }, tab == "customers" ? "Search customer name or phone…" : "Search supplier name or phone…")
            ).Spacing(8).GridRow(0).Margin(padH, 12, padH, 8),

            (error is not null || notice is not null)
                ? VStack(
                    error is not null ? PosUi.Banner(error, true, () => setError(null)) : BoxView().HeightRequest(0),
                    notice is not null ? PosUi.Banner(notice, false, () => setNotice(null)) : BoxView().HeightRequest(0)
                  ).Spacing(6).GridRow(1).Margin(padH, 0, padH, 8)
                : (VisualNode)BoxView().HeightRequest(0).GridRow(1),

            ScrollView(
                loading
                    ? PosUi.LoadingBox("Loading directory…")
                    : tab == "customers"
                        ? RenderCustomers(custDir, currency, c => _ = OpenCustomerAsync(api, c.Id, setSelCustomer, setError))
                        : RenderSuppliers(supPage, currency, s => _ = OpenSupplierAsync(api, s.Id, setSelSupplier, setError))
            ).GridRow(2).Margin(padH, 0, padH, 8),

            PosUi.PaginationBar(
                page,
                30,
                tab == "customers" ? (custDir?.Listing.Pagination.Total ?? 0) : (supPage?.Pagination.Total ?? 0),
                setPage,
                isCompact: isCompact).GridRow(3).Margin(padH, 0, padH, 12),

            selCustomer is not null
                ? PosUi.ModalOverlay(
                    RenderCustomerLedger(selCustomer, currency, payAmt, payNotes, payMethod, busy,
                        setPayAmt, setPayNotes, setPayMethod,
                        () => _ = CollectCustomerPaymentAsync(api, selCustomer.Customer.Id, payAmt, payNotes, payMethod, setBusy, setError, setNotice, setPayAmt, setPayNotes, setSelCustomer, setTick, tick),
                        () => setSelCustomer(null)),
                    () => setSelCustomer(null), selCustomer.Customer.Name, isCompact).GridRowSpan(4)
                : (VisualNode)BoxView().HeightRequest(0),

            selSupplier is not null
                ? PosUi.ModalOverlay(
                    RenderSupplierLedger(selSupplier, currency, payAmt, payNotes, payMethod, busy,
                        setPayAmt, setPayNotes, setPayMethod,
                        () => _ = PaySupplierAsync(api, selSupplier.Supplier.Id, payAmt, payNotes, payMethod, setBusy, setError, setNotice, setPayAmt, setPayNotes, setSelSupplier, setTick, tick),
                        () => setSelSupplier(null)),
                    () => setSelSupplier(null), selSupplier.Supplier.Name, isCompact).GridRowSpan(4)
                : (VisualNode)BoxView().HeightRequest(0),

            showNewModal
                ? PosUi.ModalOverlay(new VStack
                {
                    PosUi.InputField("Name", newName, setNewName, "Full name"),
                    PosUi.InputField("Phone", newPhone, setNewPhone, "Optional", keyboard: Keyboard.Telephone),
                    PosUi.InputField($"Opening Balance ({currency})", newOpening, setNewOpening, "0", keyboard: Keyboard.Numeric),
                    HStack(
                        PosUi.SecondaryButton("Cancel", () => setShowNewModal(false)),
                        PosUi.PrimaryButton(busy ? "Saving…" : "Save", () => _ = CreatePartyAsync(
                            api, tab == "customers", newName, newPhone, newOpening,
                            setBusy, setError, setNotice, setNewName, setNewPhone, setNewOpening, setShowNewModal, setTick, tick), !busy)
                    ).Spacing(8)
                }.Spacing(10), () => setShowNewModal(false), tab == "customers" ? "New Customer" : "New Supplier", isCompact).GridRowSpan(4)
                : (VisualNode)BoxView().HeightRequest(0)
        ), "Customers & Suppliers", isCompact);
    }

    private static VisualNode RenderCustomers(CustomerDirectory? dir, string currency, Action<CustomerRow> onOpen)
    {
        if (dir is null || dir.Listing.Items.Count == 0)
            return PosUi.EmptyCard("No customers found", "Try clearing filters or add a customer.");

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Customer Receivables (Due)", PosFormat.Money(dir.Due, currency), "Total outstanding", "Due", PosColors.Warning, PosColors.WarningSoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Store Credit Held", PosFormat.Money(dir.Credit, currency), "Customer advance credit", "Credit", PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*")
        }.Spacing(8);

        foreach (var c in dir.Listing.Items)
        {
            var cap = c;
            stack.Add(PosUi.ClickableCard(new MauiReactor.Grid
            {
                PosShinyWidgets.PartyAvatar(cap.Name, 36).VCenter().Margin(0, 0, 10, 0).GridColumn(0),
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(cap.Name).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label(cap.Phone ?? "No phone recorded").FontSize(11).TextColor(PosColors.TextMuted)
                }.VCenter().GridColumn(1),
                PosUi.Pill(
                    cap.Balance == 0 ? "Settled" : (cap.Balance > 0 ? $"Due {PosFormat.Money(cap.Balance, currency)}" : $"Credit {PosFormat.Money(-cap.Balance, currency)}"),
                    cap.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
                    cap.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText).VCenter().GridColumn(2)
            }.Rows("Auto").Columns("Auto,*,Auto"), () => onOpen(cap), padding: new Thickness(12))
            .WithContextMenu(new PosContextAction($"Open {cap.Name} Ledger", () => onOpen(cap))));
        }
        return stack;
    }

    private static VisualNode RenderSuppliers(PagedResult<SupplierRow>? page, string currency, Action<SupplierRow> onOpen)
    {
        if (page is null || page.Items.Count == 0)
            return PosUi.EmptyCard("No suppliers found", "Try clearing filters or add a supplier.");

        var stack = new MauiReactor.VStack().Spacing(8);
        foreach (var s in page.Items)
        {
            var cap = s;
            stack.Add(PosUi.ClickableCard(new MauiReactor.Grid
            {
                PosShinyWidgets.PartyAvatar(cap.Name, 36).VCenter().Margin(0, 0, 10, 0).GridColumn(0),
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(cap.Name).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{cap.Phone ?? "No phone"} · Stock Value: {PosFormat.Money(cap.StockValue, currency)}")
                        .FontSize(11).TextColor(PosColors.TextMuted)
                }.VCenter().GridColumn(1),
                PosUi.Pill(
                    cap.Balance == 0 ? "Settled" : $"Due {PosFormat.Money(cap.Balance, currency)}",
                    cap.Balance > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
                    cap.Balance > 0 ? PosColors.WarningText : PosColors.SuccessText).VCenter().GridColumn(2)
            }.Rows("Auto").Columns("Auto,*,Auto"), () => onOpen(cap), padding: new Thickness(12))
            .WithContextMenu(new PosContextAction($"Open {cap.Name} Ledger", () => onOpen(cap))));
        }
        return stack;
    }

    private static VisualNode RenderCustomerLedger(
        CustomerAccount acc, string currency, string amt, string notes, PaymentMethod method, bool busy,
        Action<string> setAmt, Action<string> setNotes, Action<PaymentMethod> setMethod, Action onPay, Action onClose)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Current Balance: {PosFormat.Money(acc.Customer.Balance, currency)}").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary),
                PosUi.InputField($"Receive Payment ({currency})", amt, setAmt, "0.00", keyboard: Keyboard.Numeric),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Cash", method == PaymentMethod.Cash, () => setMethod(PaymentMethod.Cash)),
                    PosUi.ChipButton("Bank", method == PaymentMethod.BankTransfer, () => setMethod(PaymentMethod.BankTransfer)),
                    PosUi.ChipButton("Wallet", method == PaymentMethod.MobileWallet, () => setMethod(PaymentMethod.MobileWallet))
                }.Spacing(6),
                PosUi.InputField("Notes", notes, setNotes, "Receipt ref"),
                PosUi.PrimaryButton(busy ? "Recording…" : "Record Customer Payment", onPay, !busy, PosColors.Success)
            }.Spacing(8))
        }.Spacing(8);

        foreach (var e in acc.History.Take(25))
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{e.Type} · {e.At.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label(e.Notes ?? "").FontSize(11).TextColor(PosColors.TextMuted)
                }.GridColumn(0),
                new MauiReactor.Label(PosFormat.Money(e.Amount, currency)).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderSupplierLedger(
        SupplierDetail detail, string currency, string amt, string notes, PaymentMethod method, bool busy,
        Action<string> setAmt, Action<string> setNotes, Action<PaymentMethod> setMethod, Action onPay, Action onClose)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Payable Balance: {PosFormat.Money(detail.Supplier.Balance, currency)}").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Warning),
                PosUi.InputField($"Pay Supplier ({currency})", amt, setAmt, "0.00", keyboard: Keyboard.Numeric),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Cash", method == PaymentMethod.Cash, () => setMethod(PaymentMethod.Cash)),
                    PosUi.ChipButton("Bank", method == PaymentMethod.BankTransfer, () => setMethod(PaymentMethod.BankTransfer))
                }.Spacing(6),
                PosUi.InputField("Notes", notes, setNotes, "Payment ref"),
                PosUi.PrimaryButton(busy ? "Paying…" : "Record Supplier Payment", onPay, !busy)
            }.Spacing(8))
        }.Spacing(8);

        foreach (var e in detail.Entries.Take(25))
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{e.Type} · {e.At.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label(e.Notes ?? "").FontSize(11).TextColor(PosColors.TextMuted)
                }.GridColumn(0),
                new MauiReactor.Label(PosFormat.Money(e.Amount, currency)).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static async Task LoadPartiesAsync(
        PosApiClient api, string tab, string search, string balFilter, string sort, int page,
        Action<CustomerDirectory?> setCust, Action<PagedResult<SupplierRow>?> setSup,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            if (!string.IsNullOrWhiteSpace(search))
            {
                await Task.Delay(180, ct).ConfigureAwait(false);
            }
            if (tab == "customers") setCust(await api.GetCustomersAsync(search, page, 30, balFilter, sort, ct).ConfigureAwait(false));
            else setSup(await api.GetSuppliersPagedAsync(search, balFilter, sort, page, 30, ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task OpenCustomerAsync(PosApiClient api, int id, Action<CustomerAccount?> setCust, Action<string?> setError)
    {
        try { setCust(await api.GetCustomerAsync(id)); }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task OpenSupplierAsync(PosApiClient api, int id, Action<SupplierDetail?> setSup, Action<string?> setError)
    {
        try { setSup(await api.GetSupplierDetailAsync(id)); }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task CollectCustomerPaymentAsync(
        PosApiClient api, int custId, string amtText, string notes, PaymentMethod method,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setAmt, Action<string> setNotes, Action<CustomerAccount?> setSel,
        Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive payment amount."); return; }
        setBusy(true);
        try
        {
            await api.RecordCustomerPaymentAsync(new MoneyEntryCommand(Guid.NewGuid(), DateOnly.FromDateTime(DateTime.Today), [new MoneyEntryInput
            {
                PartyId = custId, Amount = amt, Method = method, Notes = notes ?? ""
            }]));
            setAmt(""); setNotes(""); setSel(null); setTick(tick + 1);
            setNotice("Customer payment recorded.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task PaySupplierAsync(
        PosApiClient api, int supId, string amtText, string notes, PaymentMethod method,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setAmt, Action<string> setNotes, Action<SupplierDetail?> setSel,
        Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive payment amount."); return; }
        setBusy(true);
        try
        {
            await api.PaySupplierAsync(new SupplierPaymentInput { SupplierId = supId, Amount = amt, Method = method, Notes = notes });
            setAmt(""); setNotes(""); setSel(null); setTick(tick + 1);
            setNotice("Supplier payment recorded.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task CreatePartyAsync(
        PosApiClient api, bool isCustomer, string name, string phone, string openingText,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setName, Action<string> setPhone, Action<string> setOpening, Action<bool> setOpen,
        Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Name is required."); return; }
        _ = decimal.TryParse(openingText, NumberStyles.Number, CultureInfo.InvariantCulture, out var opening);
        setBusy(true);
        try
        {
            if (isCustomer) await api.AddCustomerAsync(new CustomerInput(name.Trim(), phone?.Trim(), opening));
            else await api.CreateSupplierAsync(new SupplierInput(name.Trim(), phone?.Trim(), opening));
            setName(""); setPhone(""); setOpening(""); setOpen(false); setTick(tick + 1);
            setNotice($"{(isCustomer ? "Customer" : "Supplier")} '{name.Trim()}' created.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }
}
