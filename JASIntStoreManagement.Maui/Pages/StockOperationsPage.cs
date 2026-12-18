using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class StockOperationsPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Param] private readonly IParameter<PosAppSession> _session;

    [Prop] private AuthUserResponse? _user;
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading stock operations…"), "Stock Operations", _isCompact);
        }

        var api = _api;
        var realtime = _realtime;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;

        var (tab, setTab) = UseState("transfers");
        var (page, setPage) = UseState(1);
        var (locations, setLocations) = UseState<IReadOnlyList<LocationRow>>([]);
        var (transfers, setTransfers) = UseState<PagedResult<TransferRow>?>(null);
        var (adjustments, setAdjustments) = UseState<PagedResult<StockAdjustmentHistory>?>(null);
        var (stockTakes, setStockTakes) = UseState<PagedResult<StockTakeRow>?>(null);
        var (activeTake, setActiveTake) = UseState<StockTakePage?>(null);
        var (takeCounts, setTakeCounts) = UseState<Dictionary<int, string>>([]);

        // Transfer draft
        var (srcLocId, setSrcLocId) = UseState(0);
        var (dstLocId, setDstLocId) = UseState(0);
        var (trSearch, setTrSearch) = UseState("");
        var (trResults, setTrResults) = UseState<IReadOnlyList<ItemRow>>([]);
        var (trProdId, setTrProdId) = UseState(0);
        var (trProdLabel, setTrProdLabel) = UseState("Search item below…");
        var (trQty, setTrQty) = UseState("1");
        var (trNotes, setTrNotes) = UseState("");

        // Adjustment / Waste draft
        var (adjLocId, setAdjLocId) = UseState(0);
        var (adjDate, setAdjDate) = UseState(DateOnly.FromDateTime(DateTime.Today));
        var (adjReason, setAdjReason) = UseState(StockAdjustmentReason.Damaged);
        var (adjSearch, setAdjSearch) = UseState("");
        var (adjResults, setAdjResults) = UseState<IReadOnlyList<StockAdjustmentProduct>>([]);
        var (adjProd, setAdjProd) = UseState<StockAdjustmentProduct?>(null);
        var (adjQty, setAdjQty) = UseState("-1");
        var (adjCost, setAdjCost) = UseState("");
        var (adjNotes, setAdjNotes) = UseState("");

        // Location form
        var (newLocName, setNewLocName) = UseState("");
        var (newLocCanSell, setNewLocCanSell) = UseState(true);

        var (loading, setLoading) = UseState(true);
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        UseEffect(() =>
        {
            void OnStock(PosStockUpdatedEvent _) => setTick(tick + 1);
            realtime.StockUpdated += OnStock;
            return () => realtime.StockUpdated -= OnStock;
        }, tick);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadTabAsync(
                api, tab, page, srcLocId, dstLocId, adjLocId,
                setLocations, setTransfers, setAdjustments, setStockTakes,
                setSrcLocId, setDstLocId, setAdjLocId, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, tab, page, tick);

        UseEffect(() =>
        {
            if (string.IsNullOrWhiteSpace(trSearch) || srcLocId <= 0)
            {
                setTrResults([]);
                return () => { };
            }
            var cts = new CancellationTokenSource();
            _ = SearchTransferItemsAsync(api, trSearch, srcLocId, setTrResults, cts.Token);
            return () => cts.Cancel();
        }, trSearch, srcLocId);

        UseEffect(() =>
        {
            if (string.IsNullOrWhiteSpace(adjSearch) || adjLocId <= 0)
            {
                setAdjResults([]);
                return () => { };
            }
            var cts = new CancellationTokenSource();
            _ = SearchAdjItemsAsync(api, adjSearch, adjLocId, setAdjResults, cts.Token);
            return () => cts.Cancel();
        }, adjSearch, adjLocId);

        var padH = isCompact ? 14 : 20;

        var root = Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Stock Operations").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Inter-branch transfers, stock adjustments / waste write-offs, stock takes & locations.")
                            .FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    PosUi.SecondaryButton("Refresh", () => setTick(tick + 1), !loading).GridColumn(1)
                ),
                ScrollView(
                    HStack(
                        PosUi.ChipButton("Transfers", tab == "transfers", () => { setTab("transfers"); setPage(1); }),
                        PosUi.ChipButton("Adjustments / Waste", tab == "adjustments", () => { setTab("adjustments"); setPage(1); }),
                        PosUi.ChipButton("Stock Takes", tab == "takes", () => { setTab("takes"); setPage(1); }),
                        PosUi.ChipButton("Locations", tab == "locations", () => { setTab("locations"); setPage(1); })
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
                loading && locations.Count == 0
                    ? PosUi.LoadingBox("Loading stock operations…")
                    : tab switch
                    {
                        "adjustments" => RenderAdjustmentsTab(
                            locations, adjustments, adjLocId, adjDate, adjReason, adjSearch, adjResults,
                            adjProd, adjQty, adjCost, adjNotes, busy, currency, page, isCompact,
                            setAdjLocId, setAdjDate, setAdjReason, setAdjSearch,
                            p =>
                            {
                                setAdjProd(p);
                                setAdjCost(p.Cost.ToString("0.##", CultureInfo.InvariantCulture));
                                setAdjSearch("");
                            },
                            setAdjQty, setAdjCost, setAdjNotes, setPage,
                            () => _ = SubmitAdjustmentAsync(api, adjLocId, adjDate, adjReason, adjProd, adjQty, adjCost, adjNotes, setBusy, setError, setNotice, setAdjProd, setAdjNotes, setTick, tick)),
                        "takes" => RenderStockTakesTab(
                            stockTakes, activeTake, takeCounts, locations, srcLocId, busy, currency, page, isCompact,
                            id => _ = OpenStockTakeAsync(api, id, setActiveTake, setTakeCounts, setError),
                            () => _ = StartStockTakeAsync(api, srcLocId, setBusy, setError, setNotice, setActiveTake, setTakeCounts, setTick, tick),
                            (prodId, val) =>
                            {
                                var next = new Dictionary<int, string>(takeCounts) { [prodId] = val };
                                setTakeCounts(next);
                            },
                            () => _ = SaveTakeCountsAsync(api, activeTake!, takeCounts, false, setBusy, setError, setNotice, setActiveTake, setTick, tick),
                            () => _ = SaveTakeCountsAsync(api, activeTake!, takeCounts, true, setBusy, setError, setNotice, setActiveTake, setTick, tick),
                            () => _ = DiscardTakeAsync(api, activeTake!.Id, setBusy, setError, setNotice, setActiveTake, setTick, tick),
                            () => setActiveTake(null),
                            setPage),
                        "locations" => RenderLocationsTab(
                            locations, newLocName, newLocCanSell, busy,
                            setNewLocName, () => setNewLocCanSell(!newLocCanSell),
                            () => _ = CreateLocationAsync(api, newLocName, newLocCanSell, setBusy, setError, setNotice, setNewLocName, setTick, tick),
                            loc => _ = ToggleSellingAsync(api, loc, setError, setNotice, setTick, tick)),
                        _ => RenderTransfersTab(
                            locations, transfers, srcLocId, dstLocId, trSearch, trResults, trProdId, trProdLabel, trQty, trNotes, busy, page, isCompact,
                            setSrcLocId, setDstLocId, setTrSearch,
                            item => { setTrProdId(item.Id); setTrProdLabel($"{item.Name} (Avail: {item.Stock:0.##})"); setTrSearch(""); },
                            setTrQty, setTrNotes, setPage,
                            () => _ = SubmitTransferAsync(api, srcLocId, dstLocId, trProdId, trQty, trNotes, setBusy, setError, setNotice, setTrNotes, setTick, tick))
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14)
        );

        return PosUi.HostPage(root, "Stock Operations", isCompact);
    }

    private static VisualNode RenderTransfersTab(
        IReadOnlyList<LocationRow> locations, PagedResult<TransferRow>? history,
        int srcId, int dstId, string search, IReadOnlyList<ItemRow> results,
        int prodId, string prodLabel, string qtyText, string notes, bool busy, int page, bool isCompact,
        Action<int> setSrc, Action<int> setDst, Action<string> setSearch,
        Action<ItemRow> onPickProd, Action<string> setQty, Action<string> setNotes, Action<int> setPage,
        Action onSubmit)
    {
        var stack = new MauiReactor.VStack().Spacing(10).AnimateEnter(6, 150);
        var srcRow = new MauiReactor.HStack().Spacing(6);
        var dstRow = new MauiReactor.HStack().Spacing(6);
        foreach (var loc in locations)
        {
            var cap = loc;
            srcRow.Add(PosUi.ChipButton(cap.Name, srcId == cap.Id, () => setSrc(cap.Id)));
            dstRow.Add(PosUi.ChipButton(cap.Name, dstId == cap.Id, () => setDst(cap.Id), PosColors.Success));
        }

        var pickerList = new MauiReactor.VStack().Spacing(4);
        foreach (var r in results.Take(6))
        {
            var cap = r;
            pickerList.Add(PosUi.ClickableCard(
                new MauiReactor.Label($"{cap.Name} · Stock: {cap.Stock:0.##} {cap.Unit}").FontSize(12).TextColor(PosColors.TextPrimary),
                () => onPickProd(cap),
                padding: new Thickness(8)));
        }

        stack.Add(PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label("Create Stock Transfer").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            new MauiReactor.Label("From Source Branch:").FontSize(12).TextColor(PosColors.TextSecondary),
            new MauiReactor.ScrollView(srcRow).Orientation(ScrollOrientation.Horizontal),
            new MauiReactor.Label("To Destination Branch:").FontSize(12).TextColor(PosColors.TextSecondary),
            new MauiReactor.ScrollView(dstRow).Orientation(ScrollOrientation.Horizontal),
            PosUi.SearchInput(search, setSearch, "Search item in source branch…"),
            pickerList,
            new MauiReactor.Label($"Selected Item: {prodLabel}").FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary),
            new MauiReactor.Grid
            {
                PosUi.InputField("Quantity", qtyText, setQty, "1", keyboard: Keyboard.Numeric).GridColumn(0),
                PosUi.InputField("Notes", notes, setNotes, "Dispatch note").GridColumn(1).Margin(8, 0, 0, 0)
            }.Rows("Auto").Columns("1*,2*"),
            PosUi.PrimaryButton(busy ? "Transferring…" : "Transfer Stock", onSubmit, !busy && prodId > 0 && srcId != dstId)
        }.Spacing(8)));

        stack.Add(new MauiReactor.Label("Transfer History").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
        if (history is null || history.Items.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No transfers recorded yet", "Use the form above to move stock between locations."));
        }
        else
        {
            foreach (var row in history.Items)
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{row.Product} (×{row.Quantity:0.##})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{row.Source} → {row.Destination} · {row.At.ToLocalTime():yyyy-MM-dd HH:mm} · {row.Notes}")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill($"#{row.Id}", PosColors.SurfaceMuted, PosColors.TextSecondary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12)));
            }
            stack.Add(PosUi.PaginationBar(page, history.Pagination.Size, history.Pagination.Total, setPage, isCompact: isCompact));
        }
        return stack;
    }

    private static VisualNode RenderAdjustmentsTab(
        IReadOnlyList<LocationRow> locations, PagedResult<StockAdjustmentHistory>? history,
        int locId, DateOnly date, StockAdjustmentReason reason,
        string search, IReadOnlyList<StockAdjustmentProduct> results,
        StockAdjustmentProduct? selectedProd, string qtyText, string costText, string notes,
        bool busy, string currency, int page, bool isCompact,
        Action<int> setLoc, Action<DateOnly> setDate, Action<StockAdjustmentReason> setReason,
        Action<string> setSearch, Action<StockAdjustmentProduct> onPickProd,
        Action<string> setQty, Action<string> setCost, Action<string> setNotes, Action<int> setPage,
        Action onSubmit)
    {
        var stack = new MauiReactor.VStack().Spacing(10).AnimateEnter(6, 150);

        var locRow = new MauiReactor.HStack().Spacing(6);
        foreach (var l in locations)
        {
            var cap = l;
            locRow.Add(PosUi.ChipButton(cap.Name, locId == cap.Id, () => setLoc(cap.Id)));
        }

        var reasons = new[]
        {
            (StockAdjustmentReason.Damaged, "Damaged"),
            (StockAdjustmentReason.Expired, "Expired"),
            (StockAdjustmentReason.LossShrinkage, "Loss / Shrinkage"),
            (StockAdjustmentReason.StoreUse, "Store Use"),
            (StockAdjustmentReason.PromotionalGift, "Promo Gift"),
            (StockAdjustmentReason.OpeningOrFound, "Opening / Found")
        };
        var reasonRow = new MauiReactor.HStack().Spacing(6);
        foreach (var (rVal, rLabel) in reasons)
        {
            var cap = rVal;
            reasonRow.Add(PosUi.ChipButton(rLabel, reason == cap, () => setReason(cap), PosColors.Warning));
        }

        var pickerList = new MauiReactor.VStack().Spacing(4);
        foreach (var p in results.Take(6))
        {
            var cap = p;
            pickerList.Add(PosUi.ClickableCard(
                new MauiReactor.Label($"{cap.Name} ({cap.Barcode ?? "#" + cap.Id}) · Cost {PosFormat.Money(cap.Cost, currency)}")
                    .FontSize(12).TextColor(PosColors.TextPrimary),
                () => onPickProd(cap),
                padding: new Thickness(8)));
        }

        stack.Add(PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label("Record Stock Adjustment / Waste").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            new MauiReactor.ScrollView(locRow).Orientation(ScrollOrientation.Horizontal),
            new MauiReactor.ScrollView(reasonRow).Orientation(ScrollOrientation.Horizontal),
            PosUi.DatePickerField("Adjustment Date", date, setDate),
            PosUi.SearchInput(search, setSearch, "Search item by name or barcode…"),
            pickerList,
            new MauiReactor.Label(selectedProd is not null ? $"Selected: {selectedProd.Name}" : "Pick an item above")
                .FontSize(12).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary),
            new MauiReactor.Grid
            {
                PosUi.InputField("Qty Delta (-out / +in)", qtyText, setQty, "-1", keyboard: Keyboard.Numeric).GridColumn(0),
                PosUi.InputField($"Unit Cost ({currency})", costText, setCost, "0.00", keyboard: Keyboard.Numeric).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),
            PosUi.InputField("Adjustment Reason / Notes", notes, setNotes, "Broken seal / expired batch / opening count"),
            PosUi.PrimaryButton(busy ? "Posting…" : "Post Adjustment", onSubmit, !busy && selectedProd is not null && locId > 0, PosColors.Warning)
        }.Spacing(8)));

        stack.Add(new MauiReactor.Label("Adjustment History").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
        if (history is null || history.Items.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No stock adjustments", "Adjustments and waste write-offs appear here."));
            return stack;
        }
        foreach (var row in history.Items)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"Adjustment #{row.Id} · {row.Location}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{row.Date:yyyy-MM-dd} · {row.ItemCount} items").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                new MauiReactor.Label(PosFormat.Money(row.Value, currency)).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).VCenter().GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12)));
        }
        stack.Add(PosUi.PaginationBar(page, history.Pagination.Size, history.Pagination.Total, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderStockTakesTab(
        PagedResult<StockTakeRow>? takes, StockTakePage? active, Dictionary<int, string> counts,
        IReadOnlyList<LocationRow> locations, int selectedLocId, bool busy, string currency, int page, bool isCompact,
        Action<int> onOpen, Action onStartNew, Action<int, string> onCountChange,
        Action onSaveDraft, Action onApply, Action onDiscard, Action onCloseActive, Action<int> setPage)
    {
        var stack = new MauiReactor.VStack().Spacing(10).AnimateEnter(6, 150);
        if (active is not null)
        {
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"Stock Take #{active.Id} · {active.Location}").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{active.Date:yyyy-MM-dd} · {(active.CompletedAt.HasValue ? "Completed" : "In Progress Draft")}")
                            .FontSize(12).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.SecondaryButton("Back to List", onCloseActive).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                active.CanEdit
                    ? new MauiReactor.FlexLayout
                    {
                        PosUi.SecondaryButton(busy ? "Saving…" : "Save Counts", onSaveDraft, !busy).Margin(0, 0, 6, 6),
                        PosUi.PrimaryButton("Finalize & Apply Variance", onApply, !busy, PosColors.Success).Margin(0, 0, 6, 6),
                        PosUi.SecondaryButton("Discard Draft", onDiscard, !busy).Margin(0, 0, 6, 6)
                    }.Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap)
                    : (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
            }.Spacing(8)));

            foreach (var line in active.Items.Take(80))
            {
                var cap = line;
                var txt = counts.GetValueOrDefault(cap.ProductId, cap.Counted?.ToString("0.##", CultureInfo.InvariantCulture) ?? "");
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label(cap.Name).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Expected: {cap.Expected:0.##} {cap.Unit} · Cost: {PosFormat.Money(cap.UnitCost, currency)}")
                            .FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    active.CanEdit
                        ? PosUi.InputField("Counted", txt, v => onCountChange(cap.ProductId, v), cap.Expected.ToString("0.##"), keyboard: Keyboard.Numeric)
                            .WidthRequest(110).GridColumn(1)
                        : PosUi.Pill($"{cap.Counted?.ToString("0.##") ?? "—"}", PosColors.SurfaceMuted, PosColors.TextPrimary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
            return stack;
        }

        var locName = locations.FirstOrDefault(l => l.Id == selectedLocId)?.Name ?? "Selected Location";
        stack.Add(PosUi.Card(new MauiReactor.Grid
        {
            new MauiReactor.Label($"Start Physical Stock Take ({locName})").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter().GridColumn(0),
            PosUi.PrimaryButton(busy ? "Starting…" : "+ Start Stock Take", onStartNew, !busy && selectedLocId > 0).GridColumn(1)
        }.Rows("Auto").Columns("*,Auto")));

        if (takes is null || takes.Items.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No stock takes yet", "Start a stock take to reconcile physical shelves."));
            return stack;
        }

        foreach (var row in takes.Items)
        {
            var cap = row;
            stack.Add(PosUi.ClickableCard(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"#{cap.Id} · {cap.Location}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"{cap.Date:yyyy-MM-dd} · {cap.Counted}/{cap.Items} counted · Variance: {PosFormat.Money(cap.VarianceValue, currency)}")
                        .FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(cap.CompletedAt.HasValue ? "Completed" : "Draft",
                    cap.CompletedAt.HasValue ? PosColors.SuccessSoft : PosColors.WarningSoft,
                    cap.CompletedAt.HasValue ? PosColors.SuccessText : PosColors.WarningText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), () => onOpen(cap.Id), padding: new Thickness(12))
            .WithContextMenu(new PosContextAction($"Open Stock Take #{cap.Id}", () => onOpen(cap.Id))));
        }
        stack.Add(PosUi.PaginationBar(page, takes.Pagination.Size, takes.Pagination.Total, setPage, isCompact: isCompact));
        return stack;
    }

    private static VisualNode RenderLocationsTab(
        IReadOnlyList<LocationRow> locations, string newName, bool newCanSell, bool busy,
        Action<string> setNewName, Action onToggleNewSell, Action onCreate, Action<LocationRow> onToggleExisting)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Add Store / Warehouse Location").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField("Location Name", newName, setNewName, "e.g. Banani Branch / Main Warehouse"),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton(newCanSell ? "POS Selling Enabled" : "Warehouse Only", newCanSell, onToggleNewSell, PosColors.Success),
                    PosUi.PrimaryButton(busy ? "Saving…" : "+ Add Location", onCreate, !busy)
                }.Spacing(8)
            }.Spacing(10))
        }.Spacing(10).AnimateEnter(6, 150);

        foreach (var loc in locations)
        {
            var cap = loc;
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(cap.Name).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label(cap.CanSell ? "Selling counter & stock location" : "Warehouse / storage only").FontSize(11).TextColor(PosColors.TextMuted)
                }.GridColumn(0),
                PosUi.ChipButton(cap.CanSell ? "Can Sell" : "Storage", cap.CanSell, () => onToggleExisting(cap), PosColors.Success).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(12))
            .WithContextMenu(new PosContextAction(cap.CanSell ? "Set Storage Only" : "Enable POS Selling", () => onToggleExisting(cap))));
        }
        return stack;
    }

    private static async Task LoadTabAsync(
        PosApiClient api, string tab, int page, int srcId, int dstId, int adjLocId,
        Action<IReadOnlyList<LocationRow>> setLocs,
        Action<PagedResult<TransferRow>?> setTransfers,
        Action<PagedResult<StockAdjustmentHistory>?> setAdjustments,
        Action<PagedResult<StockTakeRow>?> setTakes,
        Action<int> setSrc, Action<int> setDst, Action<int> setAdjLoc,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            var locs = await api.GetStockLocationsAsync(ct).ConfigureAwait(false);
            setLocs(locs);
            if (srcId <= 0 && locs.Count > 0) setSrc(locs[0].Id);
            if (adjLocId <= 0 && locs.Count > 0) setAdjLoc(locs[0].Id);
            if (dstId <= 0 && locs.Count > 1) setDst(locs[1].Id);
            else if (dstId <= 0 && locs.Count > 0) setDst(locs[0].Id);

            if (tab == "transfers") setTransfers(await api.GetTransfersAsync(page, 30, ct).ConfigureAwait(false));
            else if (tab == "adjustments") setAdjustments(await api.GetStockAdjustmentsAsync(page, 30, ct).ConfigureAwait(false));
            else if (tab == "takes") setTakes(await api.GetStockTakesAsync(page, 30, ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task SearchTransferItemsAsync(PosApiClient api, string q, int locId, Action<IReadOnlyList<ItemRow>> setResults, CancellationToken ct)
    {
        try
        {
            await Task.Delay(180, ct).ConfigureAwait(false);
            setResults(await api.SearchReceivingItemsAsync(q, locId, ct).ConfigureAwait(false));
        }
        catch { }
    }

    private static async Task SearchAdjItemsAsync(PosApiClient api, string q, int locId, Action<IReadOnlyList<StockAdjustmentProduct>> setResults, CancellationToken ct)
    {
        try
        {
            await Task.Delay(180, ct).ConfigureAwait(false);
            setResults(await api.SearchStockAdjustmentItemsAsync(locId, q, ct).ConfigureAwait(false));
        }
        catch { }
    }

    private static async Task SubmitTransferAsync(
        PosApiClient api, int srcId, int dstId, int prodId, string qtyText, string notes,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setNotes,
        Action<int> setTick, int tick)
    {
        if (srcId <= 0 || dstId <= 0 || srcId == dstId) { setError("Choose different source and destination locations."); return; }
        if (!decimal.TryParse(qtyText, NumberStyles.Number, CultureInfo.InvariantCulture, out var qty) || qty <= 0) { setError("Enter a valid positive quantity."); return; }
        setBusy(true);
        try
        {
            await api.CreateTransferAsync(new TransferCommand(Guid.NewGuid(), srcId, dstId, [new TransferLine(prodId, qty)], notes ?? ""));
            setNotes(""); setTick(tick + 1); setNotice("Stock transferred cleanly.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SubmitAdjustmentAsync(
        PosApiClient api, int locId, DateOnly date, StockAdjustmentReason reason,
        StockAdjustmentProduct? prod, string qtyText, string costText, string notes,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<StockAdjustmentProduct?> setProd, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (locId <= 0 || prod is null) { setError("Select a location and item first."); return; }
        if (!decimal.TryParse(qtyText, NumberStyles.Number, CultureInfo.InvariantCulture, out var qty) || qty == 0) { setError("Enter a non-zero quantity delta."); return; }
        _ = decimal.TryParse(costText, NumberStyles.Number, CultureInfo.InvariantCulture, out var cost);
        if (cost < 0) cost = 0;

        setBusy(true);
        try
        {
            await api.CreateStockAdjustmentAsync(new StockAdjustmentCommand(
                Guid.NewGuid(), locId, date, notes ?? "",
                [new StockAdjustmentEntry(prod.Id, qty, cost) { Reason = reason }])
            { Reason = reason });
            setProd(null); setNotes(""); setTick(tick + 1); setNotice($"Posted {reason} adjustment for {prod.Name}.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task OpenStockTakeAsync(PosApiClient api, int id, Action<StockTakePage?> setActive, Action<Dictionary<int, string>> setCounts, Action<string?> setError)
    {
        try
        {
            var page = await api.GetStockTakeAsync(id);
            if (page is null) return;
            setCounts(page.Items.Where(i => i.Counted.HasValue).ToDictionary(i => i.ProductId, i => i.Counted!.Value.ToString("0.##", CultureInfo.InvariantCulture)));
            setActive(page);
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task StartStockTakeAsync(
        PosApiClient api, int locId, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<StockTakePage?> setActive, Action<Dictionary<int, string>> setCounts, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            var id = await api.StartStockTakeAsync(locId);
            setTick(tick + 1);
            await OpenStockTakeAsync(api, id, setActive, setCounts, setError);
            setNotice($"Stock take #{id} started.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SaveTakeCountsAsync(
        PosApiClient api, StockTakePage active, Dictionary<int, string> counts, bool apply,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<StockTakePage?> setActive, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            var items = new List<StockTakeCount>();
            foreach (var kv in counts)
            {
                if (decimal.TryParse(kv.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var q) && q >= 0)
                    items.Add(new StockTakeCount(kv.Key, q));
            }
            var updated = await api.SaveStockTakeCountsAsync(active.Id, new StockTakeSave(active.Revision, active.Reason ?? "Stock Take", items));
            if (apply)
            {
                updated = await api.ApplyStockTakeAsync(updated.Id, new StockTakeApply(Guid.NewGuid(), updated.Revision, true));
                setNotice($"Stock take #{updated.Id} applied cleanly.");
                setTick(tick + 1);
            }
            else
            {
                setNotice("Stock take counts saved.");
            }
            setActive(updated);
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task DiscardTakeAsync(PosApiClient api, int id, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<StockTakePage?> setActive, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            await api.DiscardStockTakeAsync(id);
            setActive(null); setTick(tick + 1); setNotice($"Discarded stock take #{id}.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task CreateLocationAsync(
        PosApiClient api, string name, bool canSell, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setName, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Location name is required."); return; }
        setBusy(true);
        try
        {
            await api.CreateLocationAsync(new LocationInput(name.Trim(), canSell));
            setName(""); setTick(tick + 1); setNotice($"Location '{name.Trim()}' created.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task ToggleSellingAsync(PosApiClient api, LocationRow loc, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        try
        {
            await api.UpdateLocationSellingAsync(loc.Id, !loc.CanSell);
            setTick(tick + 1); setNotice($"Updated '{loc.Name}'.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }
}
