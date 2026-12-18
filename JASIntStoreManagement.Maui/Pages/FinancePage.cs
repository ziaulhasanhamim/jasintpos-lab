using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class FinancePage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Inject] private readonly ReceiptPrintService _printService;
    [Param] private readonly IParameter<PosAppSession> _session;

    [Prop] private AuthUserResponse? _user;
    [Prop] private string _initialTab = "drawer";
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading finance…"), "Finance & Drawer", _isCompact);
        }

        var api = _api;
        var realtime = _realtime;
        var printService = _printService;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;

        var (tab, setTab) = UseState(string.IsNullOrWhiteSpace(_initialTab) ? "drawer" : _initialTab);
        var (drawer, setDrawer) = UseState<CashDrawerPage?>(null);
        var (countsPage, setCountsPage) = UseState(1);
        var (countsPeriod, setCountsPeriod) = UseState("all");
        var (countsFrom, setCountsFrom) = UseState<DateOnly?>(null);
        var (countsTo, setCountsTo) = UseState<DateOnly?>(null);

        // Summary filters
        var (summary, setSummary) = UseState<ClosingTotals?>(null);
        var (summaryPeriod, setSummaryPeriod) = UseState("day");
        var (summaryDate, setSummaryDate) = UseState(DateOnly.FromDateTime(DateTime.Today));
        var (summaryLocId, setSummaryLocId) = UseState<int?>(null);

        // Clearing / Bank / Debts / Payroll
        var (clearing, setClearing) = UseState<PaymentClearingPageData?>(null);
        var (delivery, setDelivery) = UseState<DeliveryClearingPageData?>(null);
        var (clearingLocId, setClearingLocId) = UseState<int?>(null);
        var (bank, setBank) = UseState<BankPage?>(null);
        var (debts, setDebts) = UseState<DebtPage?>(null);
        var (payroll, setPayroll) = UseState<PayrollSetup?>(null);
        var (salaryPage, setSalaryPage) = UseState<MoneyEntryPage?>(null);

        // Continuous cash drawer count + transfer + adjustment
        var (cashAmount, setCashAmount) = UseState("");
        var (cashNotes, setCashNotes) = UseState("");
        var (isBackdate, setIsBackdate) = UseState(false);
        var (backdateDate, setBackdateDate) = UseState(DateOnly.FromDateTime(DateTime.Today));
        var (backdateHour, setBackdateHour) = UseState("18:00");
        var (historicalExpected, setHistoricalExpected) = UseState<decimal?>(null);
        var (payoutFlag, setPayoutFlag) = UseState(true);
        var (varianceNote, setVarianceNote) = UseState("");
        var (xferDstId, setXferDstId) = UseState(0);
        var (xferAmt, setXferAmt) = UseState("");
        var (xferNotes, setXferNotes) = UseState("");

        // Expenses tab (with Date, Category, Location, History & Delete)
        var (expenseDate, setExpenseDate) = UseState(DateOnly.FromDateTime(DateTime.Today));
        var (expensePage, setExpensePage) = UseState<MoneyEntryPage?>(null);
        var (expCategoryId, setExpCategoryId) = UseState(0);
        var (expLocId, setExpLocId) = UseState<int?>(null);
        var (expAmount, setExpAmount) = UseState("");
        var (expNotes, setExpNotes) = UseState("");
        var (expMethod, setExpMethod) = UseState(PaymentMethod.Cash);
        var (newExpCatName, setNewExpCatName) = UseState("");

        // Bank / Debt / Payroll form state
        var (bankAmt, setBankAmt) = UseState("");
        var (bankAction, setBankAction) = UseState("deposit");
        var (bankNotes, setBankNotes) = UseState("");
        var (lenderName, setLenderName) = UseState("");
        var (debtLenderId, setDebtLenderId) = UseState(0);
        var (debtAmt, setDebtAmt) = UseState("");
        var (debtKind, setDebtKind) = UseState(DebtEntryKind.Borrowing);
        var (empName, setEmpName) = UseState("");
        var (empSalary, setEmpSalary) = UseState("");
        var (payEmpId, setPayEmpId) = UseState(0);
        var (payEmpAmt, setPayEmpAmt) = UseState("");

        var (loading, setLoading) = UseState(true);
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        UseEffect(() =>
        {
            if (!string.IsNullOrWhiteSpace(_session.Value.PendingFinanceTab))
            {
                var next = _session.Value.PendingFinanceTab!;
                _session.Value.PendingFinanceTab = null;
                setTab(next);
            }
        }, _session.Value.PendingFinanceTab);

        UseEffect(() =>
        {
            void OnDrawer(PosCashDrawerUpdatedEvent _) => setTick(tick + 1);
            void OnDeliv(PosDeliveryClearedEvent _) => setTick(tick + 1);
            realtime.CashDrawerUpdated += OnDrawer;
            realtime.DeliveryCleared += OnDeliv;
            return () =>
            {
                realtime.CashDrawerUpdated -= OnDrawer;
                realtime.DeliveryCleared -= OnDeliv;
            };
        }, tick);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadFinanceTabAsync(
                api, tab, countsPage, countsFrom, countsTo, summaryDate, summaryPeriod, summaryLocId,
                expenseDate, clearingLocId,
                setDrawer, setSummary, setExpensePage, setExpCategoryId, setExpLocId,
                setClearing, setDelivery, setBank, setDebts, setPayroll, setSalaryPage,
                setDebtLenderId, setPayEmpId, setXferDstId, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, tab, countsPage, countsFrom, countsTo, summaryDate, summaryPeriod, summaryLocId, expenseDate, clearingLocId, tick);

        UseEffect(() =>
        {
            if (!isBackdate || drawer?.SelectedLocationId is null)
            {
                setHistoricalExpected(null);
                return () => { };
            }
            var cts = new CancellationTokenSource();
            _ = LoadHistoricalExpectedAsync(api, drawer.SelectedLocationId.Value, backdateDate, backdateHour, setHistoricalExpected, cts.Token);
            return () => cts.Cancel();
        }, isBackdate, backdateDate, backdateHour, drawer?.SelectedLocationId);

        var padH = isCompact ? 14 : 20;

        var root = Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Finance & Continuous Cash Drawers").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Continuous cash counts, variance approvals, financial overview, expenses, clearing, bank & payroll.")
                            .FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    HStack(
                        tab == "summary"
                            ? PosUi.SecondaryButton("Export Excel", () => _ = ExportSummaryExcelAsync(api, printService, summaryDate, summaryPeriod, summaryLocId, setError, setNotice), !loading)
                            : BoxView().WidthRequest(0),
                        PosUi.SecondaryButton("Refresh", () => setTick(tick + 1), !loading)
                    ).Spacing(6).GridColumn(1)
                ),
                ScrollView(
                    HStack(
                        PosUi.ChipButton("Cash Drawer & Counts", tab == "drawer", () => setTab("drawer")),
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Financial Overview", tab == "summary", () => setTab("summary")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.RecordExpense) ? PosUi.ChipButton("Expenses", tab == "expenses", () => setTab("expenses")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ManagePaymentClearing) ? PosUi.ChipButton("Clearing & COD", tab == "clearing", () => setTab("clearing")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ManageDebtAndBanking) ? PosUi.ChipButton("Bank & Debts", tab == "bank", () => setTab("bank")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ManagePayroll) ? PosUi.ChipButton("Payroll & Staff", tab == "payroll", () => setTab("payroll")) : BoxView().WidthRequest(0)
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
                    ? PosUi.LoadingBox("Loading finance data…")
                    : tab switch
                    {
                        "summary" => RenderSummaryTab(
                            summary, summaryPeriod, summaryDate, summaryLocId, currency,
                            setSummaryPeriod, setSummaryDate, setSummaryLocId),
                        "expenses" => RenderExpenseTab(
                            expensePage, expenseDate, expCategoryId, expLocId, expAmount, expNotes, expMethod, newExpCatName, busy, currency,
                            setExpenseDate, setExpCategoryId, setExpLocId, setExpAmount, setExpNotes, setExpMethod, setNewExpCatName,
                            () => _ = AddExpenseCategoryAsync(api, newExpCatName, setBusy, setError, setNotice, setNewExpCatName, setTick, tick),
                            () => _ = SubmitExpenseAsync(api, expensePage, expenseDate, expCategoryId, expLocId, expAmount, expNotes, expMethod, setBusy, setError, setNotice, setExpAmount, setExpNotes, setTick, tick),
                            id => _ = DeleteMoneyEntryAsync(api, "expense", id, setBusy, setError, setNotice, setTick, tick)),
                        "clearing" => RenderClearingTab(
                            clearing, delivery, clearingLocId, busy, currency,
                            setClearingLocId,
                            item => _ = SettleClearingAsync(api, item, clearing!.WorkingDate, setBusy, setError, setNotice, setTick, tick),
                            order => _ = MarkDeliveredAsync(api, order, delivery!.WorkingDate, setBusy, setError, setNotice, setTick, tick),
                            order => _ = ReturnDeliveryAsync(api, order, delivery!.WorkingDate, setBusy, setError, setNotice, setTick, tick),
                            cod => _ = SettleCodAsync(api, cod, delivery!.WorkingDate, setBusy, setError, setNotice, setTick, tick)),
                        "bank" => RenderBankDebtTab(
                            bank, debts, bankAmt, bankAction, bankNotes, lenderName, debtLenderId, debtAmt, debtKind, busy, currency,
                            setBankAmt, setBankAction, setBankNotes, setLenderName, setDebtLenderId, setDebtAmt, setDebtKind,
                            () => _ = SubmitBankAsync(api, bankAmt, bankAction, bankNotes, setBusy, setError, setNotice, setBankAmt, setBankNotes, setTick, tick),
                            () => _ = AddLenderAsync(api, lenderName, setBusy, setError, setNotice, setLenderName, setTick, tick),
                            () => _ = PostDebtAsync(api, debtLenderId, debtKind, debtAmt, setBusy, setError, setNotice, setDebtAmt, setTick, tick)),
                        "payroll" => RenderPayrollTab(
                            payroll, salaryPage, empName, empSalary, payEmpId, payEmpAmt, busy, currency,
                            setEmpName, setEmpSalary, setPayEmpId, setPayEmpAmt,
                            () => _ = AddEmployeeAsync(api, empName, empSalary, setBusy, setError, setNotice, setEmpName, setEmpSalary, setTick, tick),
                            () => _ = PaySalaryAsync(api, payEmpId, payEmpAmt, setBusy, setError, setNotice, setPayEmpAmt, setTick, tick),
                            id => _ = DeleteMoneyEntryAsync(api, "salary", id, setBusy, setError, setNotice, setTick, tick)),
                        _ => RenderDrawerTab(
                            drawer, user, currency, cashAmount, cashNotes, payoutFlag, varianceNote,
                            isBackdate, backdateDate, backdateHour, historicalExpected,
                            xferDstId, xferAmt, xferNotes,
                            busy, countsPage, countsPeriod, countsFrom, countsTo,
                            setCountsPage,
                            (p, f, t) => { setCountsPeriod(p); setCountsFrom(f); setCountsTo(t); setCountsPage(1); },
                            locId => _ = SelectLocationAsync(api, locId, setError, setTick, tick),
                            setCashAmount, setCashNotes, setPayoutFlag, setVarianceNote,
                            setIsBackdate, setBackdateDate, setBackdateHour,
                            setXferDstId, setXferAmt, setXferNotes,
                            () => _ = SubmitCountAsync(api, drawer, cashAmount, cashNotes, isBackdate, backdateDate, backdateHour, historicalExpected, setBusy, setError, setNotice, setCashAmount, setCashNotes, setIsBackdate, setTick, tick),
                            () => _ = DepositServicingFromDrawerAsync(api, drawer, setBusy, setError, setNotice, setTick, tick),
                            () => _ = AdjustCashAsync(api, drawer, cashAmount, cashNotes, payoutFlag, setBusy, setError, setNotice, setCashAmount, setCashNotes, setTick, tick),
                            () => _ = TransferCashAsync(api, drawer, xferDstId, xferAmt, xferNotes, setBusy, setError, setNotice, setXferAmt, setXferNotes, setTick, tick),
                            countId => _ = AcceptVarianceAsync(api, countId, varianceNote, setBusy, setError, setNotice, setVarianceNote, setTick, tick),
                            countId => _ = DeleteCountAsync(api, countId, setBusy, setError, setNotice, setTick, tick))
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14)
        );

        return PosUi.HostPage(root, "Finance & Drawer", isCompact);
    }

    private static VisualNode RenderDrawerTab(
        CashDrawerPage? d, AuthUserResponse user, string currency,
        string amtText, string notesText, bool payoutFlag, string varianceNote,
        bool isBackdate, DateOnly backdateDate, string backdateHour, decimal? historicalExpected,
        int xferDstId, string xferAmt, string xferNotes,
        bool busy, int countsPage, string countsPeriod, DateOnly? countsFrom, DateOnly? countsTo,
        Action<int> setCountsPage, Action<string, DateOnly?, DateOnly?> onCountsRange,
        Action<int> onPickLoc, Action<string> setAmt, Action<string> setNotes, Action<bool> setPayout, Action<string> setVarianceNote,
        Action<bool> setIsBackdate, Action<DateOnly> setBackdateDate, Action<string> setBackdateHour,
        Action<int> setXferDstId, Action<string> setXferAmt, Action<string> setXferNotes,
        Action onCount, Action onDepositServicing, Action onAdjust, Action onTransfer,
        Action<int> onAcceptVar, Action<int> onVoidCount)
    {
        if (d is null) return PosUi.EmptyCard("Cash Drawer unavailable", "Tap Refresh to reload.");

        var locStrip = new MauiReactor.HStack().Spacing(6);
        foreach (var l in d.Locations)
        {
            var cap = l;
            var active = d.SelectedLocationId == cap.Id;
            locStrip.Add(PosUi.ChipButton($"{cap.Name} · {PosFormat.Money(cap.Balance, currency)}", active, () => onPickLoc(cap.Id)));
        }

        _ = decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedCounted);
        var expectedRef = isBackdate && historicalExpected.HasValue ? historicalExpected.Value : d.CurrentCash;
        var hasCountedInput = !string.IsNullOrWhiteSpace(amtText) && parsedCounted >= 0;
        var liveDiff = parsedCounted - expectedRef;

        var countCardStack = new MauiReactor.VStack
        {
            new MauiReactor.Label("Physical Cash Count (Continuous)").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            new MauiReactor.Label($"Book cash: {PosFormat.Money(d.CurrentCash, currency)} · Enter actual physical cash in drawer. Matching counts reconcile immediately; variances queue for approval.")
                .FontSize(12).TextColor(PosColors.TextSecondary),
            PosUi.InputField($"Counted Cash ({currency})", amtText, setAmt, "0.00", keyboard: Keyboard.Numeric)
        }.Spacing(8);

        if (hasCountedInput)
        {
            var varLabel = liveDiff == 0
                ? $"✓ Balanced ({PosFormat.Money(expectedRef, currency)})"
                : liveDiff < 0
                    ? $"Shortage of {PosFormat.Money(Math.Abs(liveDiff), currency)} vs {PosFormat.Money(expectedRef, currency)}"
                    : $"Over by {PosFormat.Money(liveDiff, currency)} vs {PosFormat.Money(expectedRef, currency)}";
            countCardStack.Add(PosUi.Pill(
                varLabel,
                liveDiff == 0 ? PosColors.SuccessSoft : (liveDiff < 0 ? PosColors.DangerSoft : PosColors.InfoSoft),
                liveDiff == 0 ? PosColors.SuccessText : (liveDiff < 0 ? PosColors.DangerText : PosColors.InfoText)));
        }

        if (d.Admin)
        {
            countCardStack.Add(PosUi.ChipButton(isBackdate ? "✓ Recording Backdated Count" : "Record Historical Count (Backdate)", isBackdate, () => setIsBackdate(!isBackdate), PosColors.Warning));
            if (isBackdate)
            {
                countCardStack.Add(new MauiReactor.Grid
                {
                    PosUi.DatePickerField("Count Date", backdateDate, setBackdateDate).GridColumn(0),
                    PosUi.InputField("Time (HH:mm)", backdateHour, setBackdateHour, "18:00").GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*"));
                if (historicalExpected.HasValue)
                {
                    countCardStack.Add(PosUi.Pill($"Expected book cash at {backdateDate:yyyy-MM-dd} {backdateHour}: {PosFormat.Money(historicalExpected.Value, currency)}", PosColors.WarningSoft, PosColors.WarningText));
                }
            }
        }

        countCardStack.Add(PosUi.InputField("Count Notes / Cash Movement Reason", notesText, setNotes, "Required if variance exists or posting Cash In/Out"));
        countCardStack.Add(new MauiReactor.FlexLayout
        {
            PosUi.PrimaryButton(busy ? "Saving…" : "Submit Physical Count", onCount, !busy),
            PosUi.ChipButton(payoutFlag ? "Direction: Cash Out" : "Direction: Cash In", payoutFlag, () => setPayout(!payoutFlag)).Margin(6, 0, 0, 0),
            PosUi.SecondaryButton("Post Cash Adj", onAdjust, !busy).Margin(6, 0, 0, 0)
        }.Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap));

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(locStrip).Orientation(ScrollOrientation.Horizontal),

            new MauiReactor.Grid
            {
                PosUi.KpiCard("Book Cash Balance", PosFormat.Money(d.CurrentCash, currency),
                    d.LastCount is not null ? $"Last counted {d.LastCount.CountedAt.ToLocalTime():dd MMM HH:mm} by {d.LastCount.CountedBy}" : "Continuous location drawer",
                    "LIVE", PosColors.SuccessText, PosColors.SuccessSoft).GridColumn(0).Margin(0, 0, 6, 0),

                PosUi.KpiCard("Last Physically Counted", d.LastCount is not null ? PosFormat.Money(d.LastCount.CountedCash, currency) : "Never",
                    d.UndepositedServicingProfit > 0 ? $"Undeposited servicing: {PosFormat.Money(d.UndepositedServicingProfit, currency)}" : "Servicing profit up to date",
                    d.PendingCount is not null ? "REVIEW" : null, PosColors.InfoText, PosColors.InfoSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),

            PosUi.Card(countCardStack)
        }.Spacing(10).AnimateEnter(6, 150);

        if (d.UndepositedServicingProfit > 0)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"Undeposited Servicing Profit: {PosFormat.Money(d.UndepositedServicingProfit, currency)}")
                        .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.WarningText),
                    new MauiReactor.Label("Deposit servicing profit so drawer expected cash matches physical cash.")
                        .FontSize(12).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.PrimaryButton("Deposit Profit", onDepositServicing, !busy, PosColors.Warning).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), background: PosColors.WarningSoft, stroke: PosColors.WarningBorder));
        }

        if (d.PendingCount is not null)
        {
            var pc = d.PendingCount;
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Pending Variance Count #{pc.Id} · Variance {PosFormat.Money(pc.LiveVariance, currency)}")
                    .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.WarningText),
                new MauiReactor.Label($"Counted {PosFormat.Money(pc.CountedCash, currency)} vs Expected {PosFormat.Money(pc.LiveExpectedCash, currency)} by {pc.CountedBy}")
                    .FontSize(12).TextColor(PosColors.TextSecondary),
                PosUi.InputField("Approval Note", varianceNote, setVarianceNote, "Explain shortage or overage"),
                new MauiReactor.HStack
                {
                    user.HasPolicy(PosPolicies.ManageCashTransfers)
                        ? PosUi.PrimaryButton("Accept Variance (Set Anchor)", () => onAcceptVar(pc.Id), !busy && d.UndepositedServicingProfit <= 0, PosColors.Success)
                        : (VisualNode)new MauiReactor.BoxView().WidthRequest(0),
                    d.Admin ? PosUi.SecondaryButton("Void Count", () => onVoidCount(pc.Id), !busy) : new MauiReactor.BoxView().WidthRequest(0)
                }.Spacing(8)
            }.Spacing(8), background: PosColors.WarningSoft, stroke: PosColors.WarningBorder));
        }

        if ((d.CanManageCashTransfers || d.Admin) && d.Locations.Count > 1)
        {
            var dstStrip = new MauiReactor.HStack().Spacing(6);
            foreach (var l in d.Locations.Where(x => x.Id != d.SelectedLocationId))
            {
                var cap = l;
                dstStrip.Add(PosUi.ChipButton($"To: {cap.Name}", xferDstId == cap.Id, () => setXferDstId(cap.Id)));
            }
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Transfer Cash Between Branches").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                new MauiReactor.ScrollView(dstStrip).Orientation(ScrollOrientation.Horizontal),
                new MauiReactor.Grid
                {
                    PosUi.InputField($"Amount ({currency})", xferAmt, setXferAmt, "0.00", keyboard: Keyboard.Numeric).GridColumn(0),
                    PosUi.InputField("Reason / Reference", xferNotes, setXferNotes, "Branch deposit / transfer").GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("1*,2*"),
                PosUi.SecondaryButton(busy ? "Transferring…" : "Transfer Cash", onTransfer, !busy && xferDstId > 0)
            }.Spacing(8)));
        }

        stack.Add(PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label("Count Checkpoints & Variance Audit").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            DateFilterBar.Render(countsPeriod, countsFrom, countsTo, onCountsRange, allowAllTime: true)
        }.Spacing(8)));

        if (d.CountHistory.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No cash counts in range", "Submit a physical count above or clear the date range filter."));
        }
        else
        {
            foreach (var c in d.CountHistory)
            {
                var cap = c;
                var card = PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"Count #{cap.Id} · {cap.Location} · {cap.CountedAt.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Counted: {PosFormat.Money(cap.CountedCash, currency)} · Expected: {PosFormat.Money(cap.LiveExpectedCash, currency)} · Variance: {PosFormat.Money(cap.Variance, currency)} · By {cap.CountedBy}")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(cap.Status.ToString(), PosColors.SurfaceMuted, PosColors.TextPrimary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10));

                if (d.Admin)
                {
                    card.WithContextMenu(new PosContextAction($"Void Count #{cap.Id}", () => onVoidCount(cap.Id)));
                }
                stack.Add(card);
            }
            if (d.CountsPagination is not null)
            {
                stack.Add(PosUi.PaginationBar(countsPage, d.CountsPagination.Size, d.CountsPagination.Total, setCountsPage, isCompact: true));
            }
        }
        return stack;
    }

    private static VisualNode RenderSummaryTab(
        ClosingTotals? s, string period, DateOnly date, int? locationId, string currency,
        Action<string> setPeriod, Action<DateOnly> setDate, Action<int?> setLocId)
    {
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.HStack
            {
                PosUi.ChipButton("Daily Overview", period == "day", () => setPeriod("day")),
                PosUi.ChipButton("Monthly Overview", period == "month", () => setPeriod("month")),
                PosUi.DatePickerField("Target Date", date, setDate)
            }.Spacing(8)
        }.Spacing(10).AnimateEnter(6, 150);

        if (s is null)
        {
            stack.Add(PosUi.EmptyCard("No financial summary available", "Try another date or location."));
            return stack;
        }

        if (s.AvailableLocations.Count > 0)
        {
            var locRow = new MauiReactor.HStack { PosUi.ChipButton("All Locations", locationId is null, () => setLocId(null)) }.Spacing(6);
            foreach (var loc in s.AvailableLocations)
            {
                var cap = loc;
                locRow.Add(PosUi.ChipButton(cap.Name, locationId == cap.Id, () => setLocId(cap.Id)));
            }
            stack.Add(new MauiReactor.ScrollView(locRow).Orientation(ScrollOrientation.Horizontal));
        }

        stack.Add(new MauiReactor.Grid
        {
            PosUi.KpiCard("Revenue", PosFormat.Money(s.Revenue, currency), $"COGS: {PosFormat.Money(s.Cogs, currency)}", s.Start.ToString("yyyy-MM-dd"), PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
            PosUi.KpiCard("Cash & Bank Funds", PosFormat.Money(s.ClosingCash + s.ClosingBank, currency), $"Cash {PosFormat.Money(s.ClosingCash, currency)} · Bank {PosFormat.Money(s.ClosingBank, currency)}", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
        }.Rows("Auto").Columns("*,*"));

        stack.Add(PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label($"Expenses: {PosFormat.Money(s.Expenses, currency)} · Salaries: {PosFormat.Money(s.Salaries, currency)}").FontSize(13).TextColor(PosColors.TextPrimary),
            new MauiReactor.Label($"Supplier Paid: {PosFormat.Money(s.SupplierPaid, currency)} · Supplier Due: {PosFormat.Money(s.SupplierDue, currency)}").FontSize(13).TextColor(PosColors.TextSecondary),
            new MauiReactor.Label($"Customer Due: {PosFormat.Money(s.CustomerDue, currency)} · Stock Value: {PosFormat.Money(s.StockValue, currency)}").FontSize(13).TextColor(PosColors.TextSecondary),
            new MauiReactor.Label($"Servicing Profit: {PosFormat.Money(s.ServicingProfit, currency)} · Delivery Income: {PosFormat.Money(s.DeliveryIncome, currency)}").FontSize(13).TextColor(PosColors.SuccessText)
        }.Spacing(6)));

        foreach (var loc in s.LocationBreakdown)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(loc.LocationName).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Sales: {PosFormat.Money(loc.Sales, currency)} · Stock Value: {PosFormat.Money(loc.StockValue, currency)}").FontSize(12).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill($"Profit {PosFormat.Money(loc.SalesProfit, currency)}", PosColors.SuccessSoft, PosColors.SuccessText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12)));
        }
        return stack;
    }

    private static VisualNode RenderExpenseTab(
        MoneyEntryPage? page, DateOnly date, int categoryId, int? locId,
        string amt, string notes, PaymentMethod method, string newCatName, bool busy, string currency,
        Action<DateOnly> setDate, Action<int> setCategoryId, Action<int?> setLocId,
        Action<string> setAmt, Action<string> setNotes, Action<PaymentMethod> setMethod, Action<string> setNewCat,
        Action onAddCategory, Action onSubmit, Action<int> onDelete)
    {
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.HStack
            {
                PosUi.DatePickerField("Expense Date", date, setDate),
                page is not null
                    ? PosUi.KpiCard("Day Total", PosFormat.Money(page.Total, currency), $"{page.Count} entries on {page.Date:yyyy-MM-dd}", null, PosColors.Warning, PosColors.WarningSoft)
                    : (VisualNode)new MauiReactor.BoxView().WidthRequest(0)
            }.Spacing(10)
        }.Spacing(10).AnimateEnter(6, 150);

        if (page is not null && page.Categories.Count > 0)
        {
            var catStrip = new MauiReactor.HStack().Spacing(6);
            foreach (var c in page.Categories.Where(x => !x.IsArchived))
            {
                var cap = c;
                catStrip.Add(PosUi.ChipButton(cap.Name, categoryId == cap.Id, () => setCategoryId(cap.Id)));
            }
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Expense Category").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary),
                new MauiReactor.ScrollView(catStrip).Orientation(ScrollOrientation.Horizontal),
                page.CanManageCategories
                    ? new MauiReactor.Grid
                    {
                        PosUi.InputField("Add Category", newCatName, setNewCat, "Utilities / Courier / Packaging").GridColumn(0),
                        PosUi.SecondaryButton("+ Add", onAddCategory, !busy).VEnd().GridColumn(1).Margin(6, 0, 0, 0)
                    }.Rows("Auto").Columns("*,Auto")
                    : (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
            }.Spacing(8)));
        }

        if (page is not null && page.Locations.Count > 0)
        {
            var locStrip = new MauiReactor.HStack().Spacing(6);
            foreach (var l in page.Locations)
            {
                var cap = l;
                locStrip.Add(PosUi.ChipButton(cap.Name, locId == cap.Id, () => setLocId(cap.Id)));
            }
            stack.Add(new MauiReactor.ScrollView(locStrip).Orientation(ScrollOrientation.Horizontal));
        }

        stack.Add(PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label($"Record Store Expense ({currency})").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            PosUi.InputField($"Amount ({currency})", amt, setAmt, "0.00", keyboard: Keyboard.Numeric),
            new MauiReactor.HStack
            {
                PosUi.ChipButton("Cash", method == PaymentMethod.Cash, () => setMethod(PaymentMethod.Cash)),
                PosUi.ChipButton("Bank", method == PaymentMethod.BankTransfer, () => setMethod(PaymentMethod.BankTransfer)),
                PosUi.ChipButton("Mobile Wallet", method == PaymentMethod.MobileWallet, () => setMethod(PaymentMethod.MobileWallet))
            }.Spacing(6),
            PosUi.InputField("Expense Reason / Receipt Ref", notes, setNotes, "Electricity bill, tea, courier, etc."),
            PosUi.PrimaryButton(busy ? "Recording…" : "Record Expense", onSubmit, !busy, PosColors.Warning)
        }.Spacing(10)));

        if (page is not null && page.Rows.Count > 0)
        {
            stack.Add(new MauiReactor.Label($"Recorded Expenses ({page.Rows.Count})").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
            foreach (var row in page.Rows)
            {
                var cap = row;
                var card = PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{cap.Category} · {PosFormat.Money(cap.Amount, currency)}{(cap.IsVoided ? " (VOID)" : "")}")
                            .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{cap.StockLocationName ?? "Store"} · {PosFormat.PaymentMethodLabel(cap.Method)} · {cap.Notes}")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    !cap.IsVoided && cap.CanEdit
                        ? PosUi.SecondaryButton("Delete", () => onDelete(cap.Id), !busy).GridColumn(1)
                        : PosUi.Pill(PosFormat.PaymentMethodLabel(cap.Method), PosColors.SurfaceMuted, PosColors.TextMuted).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10));

                if (!cap.IsVoided && cap.CanEdit)
                {
                    card.WithContextMenu(new PosContextAction("Delete Expense", () => onDelete(cap.Id)));
                }
                stack.Add(card);
            }
        }
        return stack;
    }

    private static VisualNode RenderClearingTab(
        PaymentClearingPageData? c, DeliveryClearingPageData? d, int? locId, bool busy, string currency,
        Action<int?> setLocId, Action<ClearingSaleItemDto> onSettleCard,
        Action<PendingDeliveryOrderDto> onMarkDelivered, Action<PendingDeliveryOrderDto> onReturnDelivery,
        Action<ClearingSaleItemDto> onSettleCod)
    {
        var stack = new MauiReactor.VStack().Spacing(10).AnimateEnter(6, 150);
        var locs = c?.Locations ?? d?.Locations ?? [];
        if (locs.Count > 0)
        {
            var strip = new MauiReactor.HStack { PosUi.ChipButton("All Branches", locId is null, () => setLocId(null)) }.Spacing(6);
            foreach (var l in locs)
            {
                var cap = l;
                strip.Add(PosUi.ChipButton(cap.Name, locId == cap.Id, () => setLocId(cap.Id)));
            }
            stack.Add(new MauiReactor.ScrollView(strip).Orientation(ScrollOrientation.Horizontal));
        }

        if (c is not null)
        {
            stack.Add(PosUi.KpiCard("Card & Wallet Awaiting Payout", PosFormat.Money(c.Summary.TotalAwaiting, currency),
                $"Card {PosFormat.Money(c.Summary.CardAwaiting, currency)} · Wallet {PosFormat.Money(c.Summary.MobileWalletAwaiting, currency)} · {c.Summary.UnsettledCount} pending",
                "Clearing", PosColors.Info, PosColors.InfoSoft));
            foreach (var p in c.PendingSales.Take(25))
            {
                var cap = p;
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{cap.SaleNumber ?? "#" + cap.Id} · {cap.StockLocationName} · {PosFormat.Money(cap.GrossAmount, currency)}")
                            .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{PosFormat.PaymentMethodLabel(cap.Method)} · {cap.DaysWaiting}d waiting · {cap.CustomerName ?? "Walk-in"}")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    c.CanManagePayouts
                        ? PosUi.PrimaryButton("Settle", () => onSettleCard(cap), !busy, PosColors.Success).GridColumn(1)
                        : PosUi.Pill(PosFormat.Money(cap.GrossAmount, currency), PosColors.WarningSoft, PosColors.WarningText).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
        }
        if (d is not null)
        {
            stack.Add(PosUi.KpiCard("Pending Online Deliveries & COD", PosFormat.Money(d.Summary.PendingDeliveryValue + d.Summary.CodAwaitingClearing, currency),
                $"{d.Summary.PendingDeliveryCount} in transit · {d.Summary.UnsettledCodCount} COD unsettled",
                "COD", PosColors.Warning, PosColors.WarningSoft));
            foreach (var o in d.PendingDeliveries.Take(25))
            {
                var cap = o;
                stack.Add(PosUi.Card(new MauiReactor.VStack
                {
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label($"{cap.SaleNumber} · {cap.DeliveryCourier ?? "Courier"} ({cap.DaysInTransit}d)").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label($"{cap.CustomerName ?? "Customer"} · {cap.TrackingNumber ?? "No tracking"}").FontSize(11).TextColor(PosColors.TextSecondary)
                        }.GridColumn(0),
                        PosUi.Pill(PosFormat.Money(cap.PendingCodAmount > 0 ? cap.PendingCodAmount : cap.TotalAmount, currency), PosColors.InfoSoft, PosColors.InfoText).GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"),
                    d.CanManagePayouts
                        ? new MauiReactor.HStack
                        {
                            PosUi.PrimaryButton("Mark Delivered", () => onMarkDelivered(cap), !busy, PosColors.Success),
                            PosUi.SecondaryButton("Mark Returned (RTO)", () => onReturnDelivery(cap), !busy)
                        }.Spacing(6)
                        : (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
                }.Spacing(6), padding: new Thickness(10)));
            }
            foreach (var cod in d.UnsettledCodEntries.Take(20))
            {
                var cap = cod;
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"COD Payout · {cap.SaleNumber ?? "#" + cap.Id} · {PosFormat.Money(cap.GrossAmount, currency)}")
                            .FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{cap.StockLocationName} · {cap.DaysWaiting}d waiting")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    d.CanManagePayouts
                        ? PosUi.PrimaryButton("Settle COD", () => onSettleCod(cap), !busy, PosColors.Info).GridColumn(1)
                        : (VisualNode)new MauiReactor.BoxView().WidthRequest(0).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
        }
        return stack;
    }

    private static VisualNode RenderBankDebtTab(
        BankPage? bank, DebtPage? debts,
        string bankAmt, string bankAction, string bankNotes,
        string lenderName, int debtLenderId, string debtAmt, DebtEntryKind debtKind, bool busy, string currency,
        Action<string> setBankAmt, Action<string> setBankAction, Action<string> setBankNotes,
        Action<string> setLenderName, Action<int> setDebtLenderId, Action<string> setDebtAmt, Action<DebtEntryKind> setDebtKind,
        Action onSaveBank, Action onAddLender, Action onPostDebt)
    {
        var stack = new MauiReactor.VStack().Spacing(10).AnimateEnter(6, 150);
        if (bank is not null)
        {
            stack.Add(PosUi.KpiCard("Bank Account Balance", PosFormat.Money(bank.Balance, currency), $"Opening: {PosFormat.Money(bank.Opening, currency)}", "Bank", PosColors.Primary, PosColors.PrimarySoft));
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                PosUi.InputField($"Amount ({currency})", bankAmt, setBankAmt, "0.00", keyboard: Keyboard.Numeric),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Deposit", bankAction == "deposit", () => setBankAction("deposit")),
                    PosUi.ChipButton("Withdraw", bankAction == "withdraw", () => setBankAction("withdraw")),
                    PosUi.ChipButton("Opening", bankAction == "opening", () => setBankAction("opening"))
                }.Spacing(6),
                PosUi.InputField("Notes", bankNotes, setBankNotes, "Bank slip / reference"),
                PosUi.PrimaryButton(busy ? "Posting…" : "Post Bank Entry", onSaveBank, !busy)
            }.Spacing(8)));

            if (bank.History.Count > 0)
            {
                stack.Add(new MauiReactor.Label("Recent Bank Transactions").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
                foreach (var b in bank.History.Take(15))
                {
                    stack.Add(PosUi.Card(new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label($"{b.Kind} · {b.Date:yyyy-MM-dd}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label($"{b.Notes} · After: {PosFormat.Money(b.BalanceAfter, currency)}").FontSize(11).TextColor(PosColors.TextSecondary)
                        }.GridColumn(0),
                        PosUi.Pill(PosFormat.Money(b.Amount, currency), PosColors.PrimarySoft, PosColors.Primary).GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
                }
            }
        }
        if (debts is not null)
        {
            stack.Add(PosUi.KpiCard("Total Outstanding Debt", PosFormat.Money(debts.TotalOutstanding, currency), $"{debts.Lenders.Count} lenders", "Debts", PosColors.Danger, PosColors.DangerSoft));
            var lenderRow = new MauiReactor.HStack().Spacing(6);
            foreach (var l in debts.Lenders)
            {
                var cap = l;
                lenderRow.Add(PosUi.ChipButton($"{cap.Name} ({PosFormat.Money(cap.Balance, currency)})", debtLenderId == cap.Id, () => setDebtLenderId(cap.Id)));
            }
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Add Lender / Post Debt Entry").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                new MauiReactor.Grid
                {
                    PosUi.InputField("New Lender", lenderName, setLenderName, "Lender name").GridColumn(0),
                    PosUi.SecondaryButton("+ Add", onAddLender, !busy).VEnd().GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.ScrollView(lenderRow).Orientation(ScrollOrientation.Horizontal),
                PosUi.InputField($"Amount ({currency})", debtAmt, setDebtAmt, "0.00", keyboard: Keyboard.Numeric),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Borrow", debtKind == DebtEntryKind.Borrowing, () => setDebtKind(DebtEntryKind.Borrowing)),
                    PosUi.ChipButton("Repay", debtKind == DebtEntryKind.Repayment, () => setDebtKind(DebtEntryKind.Repayment))
                }.Spacing(6),
                PosUi.PrimaryButton(busy ? "Posting…" : "Post Debt Entry", onPostDebt, !busy && debtLenderId > 0)
            }.Spacing(8)));

            if (debts.History.Count > 0)
            {
                stack.Add(new MauiReactor.Label("Debt Ledger History").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
                foreach (var dh in debts.History.Take(15))
                {
                    stack.Add(PosUi.Card(new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label($"{dh.Lender} · {dh.Kind} · {dh.Date:yyyy-MM-dd}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label($"Balance After: {PosFormat.Money(dh.BalanceAfter, currency)} · {dh.Notes}").FontSize(11).TextColor(PosColors.TextSecondary)
                        }.GridColumn(0),
                        PosUi.Pill(PosFormat.Money(dh.Amount, currency), dh.Kind == DebtEntryKind.Borrowing ? PosColors.DangerSoft : PosColors.SuccessSoft,
                            dh.Kind == DebtEntryKind.Borrowing ? PosColors.DangerText : PosColors.SuccessText).GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
                }
            }
        }
        return stack;
    }

    private static VisualNode RenderPayrollTab(
        PayrollSetup? p, MoneyEntryPage? salaryPage, string empName, string empSalary, int payEmpId, string payAmt, bool busy, string currency,
        Action<string> setEmpName, Action<string> setEmpSalary, Action<int> setPayEmpId, Action<string> setPayAmt,
        Action onAddEmp, Action onPaySalary, Action<int> onDeleteSalary)
    {
        var stack = new MauiReactor.VStack().Spacing(10).AnimateEnter(6, 150);
        stack.Add(PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label("Add Employee").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            new MauiReactor.Grid
            {
                PosUi.InputField("Name", empName, setEmpName, "Staff name").GridColumn(0),
                PosUi.InputField($"Salary ({currency})", empSalary, setEmpSalary, "15000", keyboard: Keyboard.Numeric).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("1.5*,1*"),
            PosUi.PrimaryButton("+ Save Employee", onAddEmp, !busy)
        }.Spacing(8)));

        if (p is not null)
        {
            var chips = new MauiReactor.HStack().Spacing(6);
            foreach (var e in p.Employees)
            {
                var cap = e;
                chips.Add(PosUi.ChipButton($"{cap.Name} ({PosFormat.Money(cap.MonthlySalary, currency)})", payEmpId == cap.Id, () => setPayEmpId(cap.Id)));
            }
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Disburse Salary / Advance").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                new MauiReactor.ScrollView(chips).Orientation(ScrollOrientation.Horizontal),
                PosUi.InputField($"Payment Amount ({currency})", payAmt, setPayAmt, "0.00", keyboard: Keyboard.Numeric),
                PosUi.PrimaryButton(busy ? "Paying…" : "Post Salary Payment", onPaySalary, !busy && payEmpId > 0, PosColors.Success)
            }.Spacing(8)));
        }

        if (salaryPage is not null && salaryPage.Rows.Count > 0)
        {
            stack.Add(new MauiReactor.Label($"Salary Disbursements ({salaryPage.Rows.Count})").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
            foreach (var row in salaryPage.Rows)
            {
                var cap = row;
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{cap.Party} · {PosFormat.Money(cap.Amount, currency)}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{cap.At.ToLocalTime():yyyy-MM-dd HH:mm} · {PosFormat.PaymentMethodLabel(cap.Method)} · {cap.Notes}")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    cap.CanEdit && !cap.IsVoided
                        ? PosUi.SecondaryButton("Delete", () => onDeleteSalary(cap.Id), !busy).GridColumn(1)
                        : (VisualNode)new MauiReactor.BoxView().WidthRequest(0).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
        }
        return stack;
    }

    private static async Task LoadFinanceTabAsync(
        PosApiClient api, string tab, int countsPage, DateOnly? countsFrom, DateOnly? countsTo,
        DateOnly summaryDate, string summaryPeriod, int? summaryLocId,
        DateOnly expenseDate, int? clearingLocId,
        Action<CashDrawerPage?> setDrawer, Action<ClosingTotals?> setSummary,
        Action<MoneyEntryPage?> setExpensePage, Action<int> setExpCatId, Action<int?> setExpLocId,
        Action<PaymentClearingPageData?> setClearing, Action<DeliveryClearingPageData?> setDelivery,
        Action<BankPage?> setBank, Action<DebtPage?> setDebts, Action<PayrollSetup?> setPayroll, Action<MoneyEntryPage?> setSalaryPage,
        Action<int> setDebtLenderId, Action<int> setPayEmpId, Action<int> setXferDstId,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            if (tab == "drawer")
            {
                var dr = await api.GetCashDrawerAsync(null, countsPage, countsFrom, countsTo, ct: ct).ConfigureAwait(false);
                setDrawer(dr);
                var nextDst = dr.Locations.FirstOrDefault(l => l.Id != dr.SelectedLocationId);
                if (nextDst is not null) setXferDstId(nextDst.Id);
            }
            else if (tab == "expenses")
            {
                var exp = await api.GetMoneyEntriesAsync("expense", expenseDate, 1, 50, ct).ConfigureAwait(false);
                setExpensePage(exp);
                if (exp.Categories.Count > 0) setExpCatId(exp.Categories.First(c => !c.IsArchived).Id);
                if (exp.ResolvedCashLocationId.HasValue) setExpLocId(exp.ResolvedCashLocationId.Value);
            }
            else if (tab == "summary")
            {
                setSummary(await api.GetFinanceSummaryAsync(summaryDate, summaryPeriod, summaryLocId, ct).ConfigureAwait(false));
            }
            else if (tab == "clearing")
            {
                var clrTask = api.GetPaymentClearingAsync(clearingLocId, ct: ct);
                var delivTask = api.GetDeliveryClearingAsync(clearingLocId, ct);
                await Task.WhenAll(clrTask, delivTask).ConfigureAwait(false);
                setClearing(clrTask.Result);
                setDelivery(delivTask.Result);
            }
            else if (tab == "bank")
            {
                var bankTask = api.GetBankAsync(ct);
                var debtTask = api.GetDebtsAsync(null, ct);
                await Task.WhenAll(bankTask, debtTask).ConfigureAwait(false);
                setBank(bankTask.Result);
                setDebts(debtTask.Result);
                if (debtTask.Result.Lenders.Count > 0) setDebtLenderId(debtTask.Result.Lenders[0].Id);
            }
            else if (tab == "payroll")
            {
                var payTask = api.GetPayrollAsync(null, null, 1, 50, ct);
                var salTask = api.GetMoneyEntriesAsync("salary", null, 1, 30, ct);
                await Task.WhenAll(payTask, salTask).ConfigureAwait(false);
                setPayroll(payTask.Result);
                setSalaryPage(salTask.Result);
                if (payTask.Result.Employees.Count > 0) setPayEmpId(payTask.Result.Employees[0].Id);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task LoadHistoricalExpectedAsync(PosApiClient api, int locationId, DateOnly date, string hourText, Action<decimal?> setExpected, CancellationToken ct)
    {
        if (!TimeOnly.TryParse(hourText, out var t)) t = new TimeOnly(18, 0);
        try
        {
            var asOf = new DateTimeOffset(date.ToDateTime(t), TimeZoneInfo.Local.GetUtcOffset(date.ToDateTime(t)));
            var res = await api.GetHistoricalExpectedCashAsync(locationId, asOf, ct).ConfigureAwait(false);
            if (!ct.IsCancellationRequested) setExpected(res.ExpectedCash);
        }
        catch { if (!ct.IsCancellationRequested) setExpected(null); }
    }

    private static async Task SelectLocationAsync(PosApiClient api, int locId, Action<string?> setError, Action<int> setTick, int tick)
    {
        try { await api.SelectDrawerLocationAsync(locId); setTick(tick + 1); }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task SubmitCountAsync(
        PosApiClient api, CashDrawerPage? d, string amtText, string notes,
        bool isBackdate, DateOnly backdateDate, string backdateHour, decimal? historicalExpected,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setAmt, Action<string> setNotes, Action<bool> setBackdate, Action<int> setTick, int tick)
    {
        if (d?.SelectedLocationId is null) { setError("Select a branch drawer first."); return; }
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var counted) || counted < 0) { setError("Enter counted cash amount."); return; }

        DateTimeOffset? countedAt = null;
        if (isBackdate)
        {
            if (!TimeOnly.TryParse(backdateHour, out var t)) { setError("Enter a valid time (HH:mm) for backdated count."); return; }
            var dt = backdateDate.ToDateTime(t);
            countedAt = new DateTimeOffset(dt, TimeZoneInfo.Local.GetUtcOffset(dt));
        }

        setBusy(true);
        try
        {
            await api.SubmitCashCountAsync(new CashCountInput
            {
                LocationId = d.SelectedLocationId.Value,
                CountedCash = counted,
                ExpectedCash = isBackdate && historicalExpected.HasValue ? historicalExpected.Value : d.CurrentCash,
                Notes = notes,
                IsBackdate = isBackdate,
                CountedAt = countedAt
            });
            setAmt(""); setNotes(""); setBackdate(false); setTick(tick + 1); setNotice("Physical cash count saved.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task DepositServicingFromDrawerAsync(PosApiClient api, CashDrawerPage? d, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        if (d?.SelectedLocationId is null) return;
        setBusy(true);
        try
        {
            var res = await api.DepositServicingProfitAsync(DateOnly.FromDateTime(DateTime.Today), d.SelectedLocationId.Value);
            setTick(tick + 1);
            setNotice($"Deposited {res.DepositedAmount:N2} servicing profit into drawer.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task TransferCashAsync(
        PosApiClient api, CashDrawerPage? d, int dstId, string amtText, string notes,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setAmt, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (d?.SelectedLocationId is null || dstId <= 0) { setError("Pick destination branch."); return; }
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter transfer amount."); return; }
        if (string.IsNullOrWhiteSpace(notes)) { setError("Enter transfer reason/note."); return; }
        setBusy(true);
        try
        {
            await api.TransferCashAsync(new CashTransferInput { SourceLocationId = d.SelectedLocationId.Value, DestinationLocationId = dstId, Amount = amt, Notes = notes.Trim() });
            setAmt(""); setNotes(""); setTick(tick + 1); setNotice("Cash transfer completed.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task AdjustCashAsync(PosApiClient api, CashDrawerPage? d, string amtText, string notes, bool payout, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive amount."); return; }
        if (string.IsNullOrWhiteSpace(notes)) { setError("Enter a reason note."); return; }
        setBusy(true);
        try
        {
            await api.AdjustCashAsync(new CashAdjustmentInput { LocationId = d?.SelectedLocationId, SessionId = d?.Current?.Id, Payout = payout, Amount = amt, Notes = notes });
            setAmt(""); setNotes(""); setTick(tick + 1); setNotice("Cash drawer adjustment posted.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task AcceptVarianceAsync(PosApiClient api, int countId, string note, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setNote, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(note)) { setError("Approval note is required."); return; }
        setBusy(true);
        try { await api.AcceptVarianceAsync(new AcceptVarianceInput { CountId = countId, Notes = note }); setNote(""); setTick(tick + 1); setNotice("Variance accepted and anchor set."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task DeleteCountAsync(PosApiClient api, int countId, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try { await api.DeleteCashCountAsync(countId); setTick(tick + 1); setNotice("Count voided."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task AddExpenseCategoryAsync(PosApiClient api, string name, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setName, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Enter category name."); return; }
        setBusy(true);
        try { await api.SaveExpenseCategoryAsync(new ExpenseCategoryInput(null, name.Trim())); setName(""); setTick(tick + 1); setNotice($"Category '{name.Trim()}' added."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SubmitExpenseAsync(
        PosApiClient api, MoneyEntryPage? page, DateOnly date, int categoryId, int? locId,
        string amtText, string notes, PaymentMethod method,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setAmt, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive expense amount."); return; }
        if (string.IsNullOrWhiteSpace(notes)) { setError("Enter expense note."); return; }
        setBusy(true);
        try
        {
            await api.RecordExpenseAsync(new MoneyEntryCommand(Guid.NewGuid(), date, [new MoneyEntryInput
            {
                CategoryId = categoryId > 0 ? categoryId : (page?.Categories.FirstOrDefault()?.Id ?? 0),
                StockLocationId = locId ?? page?.ResolvedCashLocationId,
                Amount = amt,
                Method = method,
                Notes = notes.Trim()
            }]));
            setAmt(""); setNotes(""); setTick(tick + 1); setNotice("Expense recorded.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task DeleteMoneyEntryAsync(PosApiClient api, string kind, int id, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try { await api.DeleteMoneyEntryAsync(kind, id); setTick(tick + 1); setNotice("Entry deleted."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task ExportSummaryExcelAsync(PosApiClient api, ReceiptPrintService ps, DateOnly date, string period, int? locId, Action<string?> setError, Action<string?> setNotice)
    {
        try
        {
            var bytes = await api.DownloadClosingExcelAsync(date, period, locId);
            await ps.ShareBinaryFileAsync($"JAS_Finance_{period}_{date:yyyy-MM-dd}.xlsx", bytes, "Export Financial Excel");
            setNotice("Exported financial Excel report.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task SettleClearingAsync(PosApiClient api, ClearingSaleItemDto item, DateOnly workingDate, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            await api.RecordClearingPayoutAsync(new RecordPayoutInput
            {
                StockLocationId = item.StockLocationId,
                Method = item.Method,
                ClearingEntryIds = [item.Id],
                GrossAmount = item.GrossAmount,
                NetAmount = item.GrossAmount,
                BusinessDate = workingDate,
                Notes = $"Settled {item.SaleNumber ?? "#" + item.Id} from app"
            });
            setTick(tick + 1); setNotice($"Settled payout for {item.SaleNumber ?? "#" + item.Id}.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task MarkDeliveredAsync(PosApiClient api, PendingDeliveryOrderDto order, DateOnly workingDate, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            await api.MarkDeliveryDeliveredAsync(new MarkDeliveredInput
            {
                SaleId = order.SaleId,
                DeliveryDate = workingDate,
                SettleCodNow = false,
                Notes = "Marked delivered via app"
            });
            setTick(tick + 1); setNotice($"Marked {order.SaleNumber} delivered.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task ReturnDeliveryAsync(PosApiClient api, PendingDeliveryOrderDto order, DateOnly workingDate, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            await api.ReturnDeliveryAsync(new ReturnDeliveryInput
            {
                SaleId = order.SaleId,
                ReturnDate = workingDate,
                Notes = "Marked returned (RTO) via app"
            });
            setTick(tick + 1); setNotice($"Marked {order.SaleNumber} returned to stock.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SettleCodAsync(PosApiClient api, ClearingSaleItemDto item, DateOnly workingDate, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            await api.RecordCodPayoutAsync(new RecordPayoutInput
            {
                StockLocationId = item.StockLocationId,
                Method = item.Method,
                ClearingEntryIds = [item.Id],
                GrossAmount = item.GrossAmount,
                NetAmount = item.GrossAmount,
                BusinessDate = workingDate,
                Notes = $"COD settled for {item.SaleNumber ?? "#" + item.Id}"
            });
            setTick(tick + 1); setNotice($"Settled COD payout for {item.SaleNumber ?? "#" + item.Id}.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SubmitBankAsync(PosApiClient api, string amtText, string action, string notes, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive bank amount."); return; }
        setBusy(true);
        try
        {
            await api.SaveBankAsync(new BankInput { Amount = amt, Action = action, Date = DateOnly.FromDateTime(DateTime.Today), Notes = notes ?? "" });
            setAmt(""); setNotes(""); setTick(tick + 1); setNotice("Bank transaction saved.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task AddLenderAsync(PosApiClient api, string name, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setName, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Enter lender name."); return; }
        setBusy(true);
        try { await api.AddLenderAsync(new LenderInput { Name = name.Trim(), WorkingDate = DateOnly.FromDateTime(DateTime.Today) }); setName(""); setTick(tick + 1); setNotice("Lender added."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task PostDebtAsync(PosApiClient api, int lenderId, DebtEntryKind kind, string amtText, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive amount."); return; }
        setBusy(true);
        try
        {
            await api.PostDebtAsync(new DebtPaymentInput { LenderId = lenderId, Kind = kind, Amount = amt, WorkingDate = DateOnly.FromDateTime(DateTime.Today), Method = PaymentMethod.Cash });
            setAmt(""); setTick(tick + 1); setNotice("Debt entry posted.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task AddEmployeeAsync(PosApiClient api, string name, string salaryText, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setName, Action<string> setSalary, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Enter employee name."); return; }
        _ = decimal.TryParse(salaryText, NumberStyles.Number, CultureInfo.InvariantCulture, out var sal);
        setBusy(true);
        try
        {
            await api.SaveEmployeeAsync(new EmployeeInput { Name = name.Trim(), MonthlySalary = Math.Max(0m, sal) });
            setName(""); setSalary(""); setTick(tick + 1); setNotice("Employee saved.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task PaySalaryAsync(PosApiClient api, int empId, string amtText, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive salary amount."); return; }
        setBusy(true);
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            await api.CreateSalaryAsync(new SalaryInput { EmployeeId = empId, Amount = amt, Month = new DateOnly(today.Year, today.Month, 1), WorkingDate = today, Method = PaymentMethod.Cash });
            setAmt(""); setTick(tick + 1); setNotice("Salary payment recorded.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }
}
