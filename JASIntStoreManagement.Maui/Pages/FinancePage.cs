using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed class FinancePage(AuthUserResponse user, string initialTab = "drawer", bool isCompact = false) : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var realtime = Services.GetRequiredService<PosRealtimeClient>();
        var currency = user.CurrencyCode;

        var (tab, setTab) = UseState(string.IsNullOrWhiteSpace(initialTab) ? "drawer" : initialTab);
        var (drawer, setDrawer) = UseState<CashDrawerPage?>(null);
        var (countsPage, setCountsPage) = UseState(1);
        var (summary, setSummary) = UseState<ClosingTotals?>(null);
        var (summaryPeriod, setSummaryPeriod) = UseState("day");
        var (clearing, setClearing) = UseState<PaymentClearingPageData?>(null);
        var (delivery, setDelivery) = UseState<DeliveryClearingPageData?>(null);
        var (bank, setBank) = UseState<BankPage?>(null);
        var (debts, setDebts) = UseState<DebtPage?>(null);
        var (payroll, setPayroll) = UseState<PayrollSetup?>(null);

        // Cash drawer actions
        var (cashAmount, setCashAmount) = UseState("");
        var (cashNotes, setCashNotes) = UseState("");
        var (payoutFlag, setPayoutFlag) = UseState(true);
        var (varianceNote, setVarianceNote) = UseState("");

        // Expense entry
        var (expAmount, setExpAmount) = UseState("");
        var (expNotes, setExpNotes) = UseState("");
        var (expMethod, setExpMethod) = UseState(PaymentMethod.Cash);

        // Bank / Debt / Payroll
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
                api, tab, countsPage, summaryPeriod,
                setDrawer, setSummary, setClearing, setDelivery, setBank, setDebts, setPayroll,
                setDebtLenderId, setPayEmpId, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, tab, countsPage, summaryPeriod, tick);

        var padH = isCompact ? 14 : 20;

        return Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Finance & Accounting").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Cash drawers, physical counts, daily closing, clearing, bank, debt & payroll.").FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    PosUi.SecondaryButton("Refresh", () => setTick(tick + 1), !loading).GridColumn(1)
                ),
                ScrollView(
                    HStack(
                        PosUi.ChipButton("Cash Drawer", tab == "drawer", () => setTab("drawer")),
                        user.HasPolicy(PosPolicies.ViewFinancialReports) ? PosUi.ChipButton("Daily / Monthly", tab == "summary", () => setTab("summary")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.RecordExpense) ? PosUi.ChipButton("Expenses", tab == "expenses", () => setTab("expenses")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ManagePaymentClearing) ? PosUi.ChipButton("Clearing & COD", tab == "clearing", () => setTab("clearing")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ManageDebtAndBanking) ? PosUi.ChipButton("Bank & Debts", tab == "bank", () => setTab("bank")) : BoxView().WidthRequest(0),
                        user.HasPolicy(PosPolicies.ManagePayroll) ? PosUi.ChipButton("Employees & Payroll", tab == "payroll", () => setTab("payroll")) : BoxView().WidthRequest(0)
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
                        "summary" => RenderSummaryTab(summary, summaryPeriod, currency, setSummaryPeriod),
                        "expenses" => RenderExpenseTab(drawer, expAmount, expNotes, expMethod, busy, currency,
                            setExpAmount, setExpNotes, setExpMethod,
                            () => _ = SubmitExpenseAsync(api, drawer?.SelectedLocationId, expAmount, expNotes, expMethod, setBusy, setError, setNotice, setExpAmount, setExpNotes, setTick, tick)),
                        "clearing" => RenderClearingTab(clearing, delivery, currency),
                        "bank" => RenderBankDebtTab(
                            bank, debts, bankAmt, bankAction, bankNotes, lenderName, debtLenderId, debtAmt, debtKind, busy, currency,
                            setBankAmt, setBankAction, setBankNotes, setLenderName, setDebtLenderId, setDebtAmt, setDebtKind,
                            () => _ = SubmitBankAsync(api, bankAmt, bankAction, bankNotes, setBusy, setError, setNotice, setBankAmt, setBankNotes, setTick, tick),
                            () => _ = AddLenderAsync(api, lenderName, setBusy, setError, setNotice, setLenderName, setTick, tick),
                            () => _ = PostDebtAsync(api, debtLenderId, debtKind, debtAmt, setBusy, setError, setNotice, setDebtAmt, setTick, tick)),
                        "payroll" => RenderPayrollTab(
                            payroll, empName, empSalary, payEmpId, payEmpAmt, busy, currency,
                            setEmpName, setEmpSalary, setPayEmpId, setPayEmpAmt,
                            () => _ = AddEmployeeAsync(api, empName, empSalary, setBusy, setError, setNotice, setEmpName, setEmpSalary, setTick, tick),
                            () => _ = PaySalaryAsync(api, payEmpId, payEmpAmt, setBusy, setError, setNotice, setPayEmpAmt, setTick, tick)),
                        _ => RenderDrawerTab(
                            drawer, user, currency, cashAmount, cashNotes, payoutFlag, varianceNote, busy,
                            countsPage, setCountsPage,
                            locId => _ = SelectLocationAsync(api, locId, setError, setTick, tick),
                            setCashAmount, setCashNotes, setPayoutFlag, setVarianceNote,
                            () => _ = OpenDrawerAsync(api, drawer, cashAmount, setBusy, setError, setNotice, setCashAmount, setTick, tick),
                            () => _ = CloseDrawerAsync(api, drawer, cashAmount, cashNotes, setBusy, setError, setNotice, setCashAmount, setCashNotes, setTick, tick),
                            () => _ = SubmitCountAsync(api, drawer, cashAmount, cashNotes, setBusy, setError, setNotice, setCashAmount, setCashNotes, setTick, tick),
                            () => _ = AdjustCashAsync(api, drawer, cashAmount, cashNotes, payoutFlag, setBusy, setError, setNotice, setCashAmount, setCashNotes, setTick, tick),
                            countId => _ = AcceptVarianceAsync(api, countId, varianceNote, setBusy, setError, setNotice, setVarianceNote, setTick, tick),
                            countId => _ = DeleteCountAsync(api, countId, setBusy, setError, setNotice, setTick, tick))
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14)
        );
    }

    private static VisualNode RenderDrawerTab(
        CashDrawerPage? d, AuthUserResponse user, string currency,
        string amtText, string notesText, bool payoutFlag, string varianceNote, bool busy,
        int countsPage, Action<int> setCountsPage,
        Action<int> onPickLoc, Action<string> setAmt, Action<string> setNotes, Action<bool> setPayout, Action<string> setVarianceNote,
        Action onOpen, Action onClose, Action onCount, Action onAdjust, Action<int> onAcceptVar, Action<int> onVoidCount)
    {
        if (d is null) return PosUi.EmptyCard("Cash Drawer unavailable", "Tap Refresh to reload.");

        var locStrip = new MauiReactor.HStack().Spacing(6);
        foreach (var l in d.Locations)
        {
            var cap = l;
            var active = d.SelectedLocationId == cap.Id;
            locStrip.Add(PosUi.ChipButton($"{cap.Name} · {PosFormat.Money(cap.Balance, currency)}", active, () => onPickLoc(cap.Id)));
        }

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(locStrip).Orientation(ScrollOrientation.Horizontal),

            new MauiReactor.Grid
            {
                PosUi.KpiCard("Live Drawer Cash", PosFormat.Money(d.CurrentCash, currency),
                    d.Current is not null ? $"Open Session #{d.Current.Id} by {d.Current.Cashier}" : "Drawer Ready / Closed",
                    d.Current is not null ? "OPEN" : "CLOSED",
                    d.Current is not null ? PosColors.Success : PosColors.Warning,
                    d.Current is not null ? PosColors.SuccessSoft : PosColors.WarningSoft).GridColumn(0).Margin(0, 0, 6, 0),

                PosUi.KpiCard("Undeposited Servicing", PosFormat.Money(d.UndepositedServicingProfit, currency),
                    d.LastCount is not null ? $"Last count: {PosFormat.Money(d.LastCount.CountedCash, currency)}" : "No recent count",
                    null, PosColors.Info, PosColors.InfoSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),

            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Drawer Actions & Physical Cash Count").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField($"Cash Amount ({currency})", amtText, setAmt, "0.00", keyboard: Keyboard.Numeric),
                PosUi.InputField("Notes / Reason (required on variance)", notesText, setNotes, "Counting note or cash in/out reason"),
                new MauiReactor.HStack
                {
                    d.Current is null
                        ? PosUi.PrimaryButton("Open Drawer", onOpen, !busy, PosColors.Success)
                        : PosUi.PrimaryButton("Close Drawer", onClose, !busy, PosColors.Warning),
                    PosUi.PrimaryButton("Submit Physical Count", onCount, !busy),
                    PosUi.ChipButton(payoutFlag ? "Cash Out" : "Cash In", payoutFlag, () => setPayout(!payoutFlag)),
                    PosUi.SecondaryButton("Post Cash Adj", onAdjust, !busy)
                }.Spacing(6)
            }.Spacing(8))
        }.Spacing(10);

        if (d.PendingCount is not null)
        {
            var pc = d.PendingCount;
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Pending Variance Count #{pc.Id} · Variance {PosFormat.Money(pc.LiveVariance, currency)}")
                    .FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.WarningText),
                new MauiReactor.Label($"Counted {PosFormat.Money(pc.CountedCash, currency)} vs Expected {PosFormat.Money(pc.LiveExpectedCash, currency)} by {pc.CountedBy}")
                    .FontSize(12).TextColor(PosColors.TextSecondary),
                PosUi.InputField("Approval Note", varianceNote, setVarianceNote, "Explain shortage/overage"),
                new MauiReactor.HStack
                {
                    user.HasPolicy(PosPolicies.ManageCashTransfers)
                        ? PosUi.PrimaryButton("Accept Variance", () => onAcceptVar(pc.Id), !busy, PosColors.Success)
                        : (VisualNode)new MauiReactor.BoxView().WidthRequest(0),
                    d.Admin ? PosUi.SecondaryButton("Void Count", () => onVoidCount(pc.Id), !busy) : new MauiReactor.BoxView().WidthRequest(0)
                }.Spacing(8)
            }.Spacing(8), background: PosColors.WarningSoft, stroke: PosColors.WarningBorder));
        }

        if (d.CountHistory.Count > 0)
        {
            stack.Add(new MauiReactor.Label("Count Anchors & Variance History").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
            foreach (var c in d.CountHistory)
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"Count #{c.Id} · {c.Location} · {c.CountedAt.ToLocalTime():yyyy-MM-dd HH:mm}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Counted: {PosFormat.Money(c.CountedCash, currency)} · Expected: {PosFormat.Money(c.LiveExpectedCash, currency)} · By {c.CountedBy}")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(c.Status.ToString(), PosColors.SurfaceMuted, PosColors.TextPrimary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
            if (d.CountsPagination is not null)
            {
                stack.Add(PosUi.PaginationBar(countsPage, d.CountsPagination.Size, d.CountsPagination.Total, setCountsPage, isCompact: true));
            }
        }
        return stack;
    }

    private static VisualNode RenderSummaryTab(ClosingTotals? s, string period, string currency, Action<string> setPeriod)
    {
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.HStack
            {
                PosUi.ChipButton("Daily Summary", period == "day", () => setPeriod("day")),
                PosUi.ChipButton("Monthly Summary", period == "month", () => setPeriod("month"))
            }.Spacing(8)
        }.Spacing(10);

        if (s is null)
        {
            stack.Add(PosUi.EmptyCard("No closing summary available", "Try another period."));
            return stack;
        }

        stack.Add(new MauiReactor.Grid
        {
            PosUi.KpiCard("Revenue", PosFormat.Money(s.Revenue, currency), $"COGS: {PosFormat.Money(s.Cogs, currency)}", s.Start.ToString("yyyy-MM-dd"), PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
            PosUi.KpiCard("Closing Cash / Bank", PosFormat.Money(s.ClosingCash + s.ClosingBank, currency), $"Cash {PosFormat.Money(s.ClosingCash, currency)} · Bank {PosFormat.Money(s.ClosingBank, currency)}", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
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
        CashDrawerPage? d, string amt, string notes, PaymentMethod method, bool busy, string currency,
        Action<string> setAmt, Action<string> setNotes, Action<PaymentMethod> setMethod, Action onSubmit) =>
        new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Record Store Expense ({currency})").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField($"Amount ({currency})", amt, setAmt, "0.00", keyboard: Keyboard.Numeric),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Cash", method == PaymentMethod.Cash, () => setMethod(PaymentMethod.Cash)),
                    PosUi.ChipButton("Bank", method == PaymentMethod.BankTransfer, () => setMethod(PaymentMethod.BankTransfer)),
                    PosUi.ChipButton("Mobile Wallet", method == PaymentMethod.MobileWallet, () => setMethod(PaymentMethod.MobileWallet))
                }.Spacing(6),
                PosUi.InputField("Expense Reason / Category Note", notes, setNotes, "Rent, electricity, tea, courier, etc."),
                PosUi.PrimaryButton(busy ? "Recording…" : "Record Expense", onSubmit, !busy, PosColors.Warning)
            }.Spacing(10))
        }.Spacing(10);

    private static VisualNode RenderClearingTab(PaymentClearingPageData? c, DeliveryClearingPageData? d, string currency)
    {
        var stack = new MauiReactor.VStack().Spacing(10);
        if (c is not null)
        {
            stack.Add(PosUi.KpiCard("Card & Wallet Awaiting Payout", PosFormat.Money(c.Summary.TotalAwaiting, currency),
                $"Card {PosFormat.Money(c.Summary.CardAwaiting, currency)} · Wallet {PosFormat.Money(c.Summary.MobileWalletAwaiting, currency)} · {c.Summary.UnsettledCount} pending",
                "Clearing", PosColors.Info, PosColors.InfoSoft));
            foreach (var p in c.PendingSales.Take(20))
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{p.SaleNumber ?? "#" + p.Id} · {p.StockLocationName}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{PosFormat.PaymentMethodLabel(p.Method)} · {p.DaysWaiting}d waiting · {p.CustomerName ?? "Walk-in"}").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(PosFormat.Money(p.GrossAmount, currency), PosColors.WarningSoft, PosColors.WarningText).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
        }
        if (d is not null)
        {
            stack.Add(PosUi.KpiCard("Pending Online Deliveries & COD", PosFormat.Money(d.Summary.PendingDeliveryValue + d.Summary.CodAwaitingClearing, currency),
                $"{d.Summary.PendingDeliveryCount} in transit · {d.Summary.UnsettledCodCount} COD unsettled",
                "COD", PosColors.Warning, PosColors.WarningSoft));
            foreach (var o in d.PendingDeliveries.Take(20))
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{o.SaleNumber} · {o.DeliveryCourier ?? "Courier"} ({o.DaysInTransit}d)").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{o.CustomerName ?? "Customer"} · {o.TrackingNumber ?? "No tracking"}").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill(PosFormat.Money(o.PendingCodAmount > 0 ? o.PendingCodAmount : o.TotalAmount, currency), PosColors.InfoSoft, PosColors.InfoText).GridColumn(1)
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
        var stack = new MauiReactor.VStack().Spacing(10);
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
        }
        return stack;
    }

    private static VisualNode RenderPayrollTab(
        PayrollSetup? p, string empName, string empSalary, int payEmpId, string payAmt, bool busy, string currency,
        Action<string> setEmpName, Action<string> setEmpSalary, Action<int> setPayEmpId, Action<string> setPayAmt,
        Action onAddEmp, Action onPaySalary)
    {
        var stack = new MauiReactor.VStack().Spacing(10);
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
        return stack;
    }

    private static async Task LoadFinanceTabAsync(
        PosApiClient api, string tab, int countsPage, string summaryPeriod,
        Action<CashDrawerPage?> setDrawer, Action<ClosingTotals?> setSummary,
        Action<PaymentClearingPageData?> setClearing, Action<DeliveryClearingPageData?> setDelivery,
        Action<BankPage?> setBank, Action<DebtPage?> setDebts, Action<PayrollSetup?> setPayroll,
        Action<int> setDebtLenderId, Action<int> setPayEmpId,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            if (tab is "drawer" or "expenses")
            {
                setDrawer(await api.GetCashDrawerAsync(null, countsPage, ct));
            }
            else if (tab == "summary")
            {
                setSummary(await api.GetFinanceSummaryAsync(null, summaryPeriod, null, ct));
            }
            else if (tab == "clearing")
            {
                setClearing(await api.GetPaymentClearingAsync(null, ct));
                setDelivery(await api.GetDeliveryClearingAsync(null, ct));
            }
            else if (tab == "bank")
            {
                setBank(await api.GetBankAsync(ct));
                var d = await api.GetDebtsAsync(null, ct);
                setDebts(d);
                if (d.Lenders.Count > 0) setDebtLenderId(d.Lenders[0].Id);
            }
            else if (tab == "payroll")
            {
                var p = await api.GetPayrollAsync(null, null, 1, 50, ct);
                setPayroll(p);
                if (p.Employees.Count > 0) setPayEmpId(p.Employees[0].Id);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task SelectLocationAsync(PosApiClient api, int locId, Action<string?> setError, Action<int> setTick, int tick)
    {
        try { await api.SelectDrawerLocationAsync(locId); setTick(tick + 1); }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task OpenDrawerAsync(PosApiClient api, CashDrawerPage? d, string amtText, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<int> setTick, int tick)
    {
        _ = decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt);
        setBusy(true);
        try
        {
            await api.OpenDrawerAsync(new OpenCashInput { StockLocationId = d?.SelectedLocationId, OpeningCash = Math.Max(0m, amt) });
            setAmt(""); setTick(tick + 1); setNotice("Cash drawer opened.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task CloseDrawerAsync(PosApiClient api, CashDrawerPage? d, string amtText, string notes, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (d?.Current is null) return;
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var actual) || actual < 0) { setError("Enter counted cash to close drawer."); return; }
        setBusy(true);
        try
        {
            await api.CloseDrawerAsync(new CloseCashInput { SessionId = d.Current.Id, ActualCash = actual, ExpectedCash = d.CurrentCash, Notes = notes });
            setAmt(""); setNotes(""); setTick(tick + 1); setNotice("Cash drawer closed cleanly.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SubmitCountAsync(PosApiClient api, CashDrawerPage? d, string amtText, string notes, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (d?.SelectedLocationId is null) { setError("Select a branch drawer first."); return; }
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var counted) || counted < 0) { setError("Enter counted cash amount."); return; }
        setBusy(true);
        try
        {
            await api.SubmitCashCountAsync(new CashCountInput { LocationId = d.SelectedLocationId.Value, CountedCash = counted, ExpectedCash = d.CurrentCash, Notes = notes });
            setAmt(""); setNotes(""); setTick(tick + 1); setNotice("Physical cash count recorded.");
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
        try { await api.AcceptVarianceAsync(new AcceptVarianceInput { CountId = countId, Notes = note }); setNote(""); setTick(tick + 1); setNotice("Variance accepted."); }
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

    private static async Task SubmitExpenseAsync(PosApiClient api, int? locId, string amtText, string notes, PaymentMethod method, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setAmt, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(amtText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt) || amt <= 0) { setError("Enter a positive expense amount."); return; }
        if (string.IsNullOrWhiteSpace(notes)) { setError("Enter expense note."); return; }
        setBusy(true);
        try
        {
            await api.RecordExpenseAsync(new MoneyEntryCommand(Guid.NewGuid(), DateOnly.FromDateTime(DateTime.Today), [new MoneyEntryInput
            {
                StockLocationId = locId, Amount = amt, Method = method, Notes = notes.Trim()
            }]));
            setAmt(""); setNotes(""); setTick(tick + 1); setNotice("Expense recorded.");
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
