using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class DashboardPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Param] private readonly IParameter<PosAppSession> _session;
    [Param] private readonly IParameter<BillNavigationArgs> _billArgs;

    [Prop] private AuthUserResponse? _user;
    [Prop] private Action<string, string?>? _onNavigate;
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading overview…"), "Dashboard", _isCompact);
        }

        var isCompact = _isCompact || _session.Value.IsCompact;
        var (data, setData) = UseState<DashboardData?>(null);
        var (loading, setLoading) = UseState(true);
        var (error, setError) = UseState<string?>(null);
        var (activeTab, setActiveTab) = UseState("sales");
        var (refreshTick, refresh) = Hooks.UseRealtimeRefresh(_realtime, sales: true, drawer: true);

        Hooks.UseAsyncEffect(ct => LoadOverviewAsync(_api, setData, setLoading, setError, ct), refreshTick);

        void GoModule(string key, string? sub)
        {
            if (_onNavigate is not null)
            {
                _onNavigate(key, sub);
                return;
            }
            _ = PosNavigation.GoToModuleAsync(CurrentShell, _session, key, sub);
        }

        void OpenBill(int billId)
        {
            _billArgs.Set(args =>
            {
                args.BillId = billId;
                args.Currency = user.CurrencyCode;
                args.InitialFormat = "a4";
                args.OnVoided = _ => refresh();
                args.OnExchange = null;
            });
            _ = (CurrentShell is not null
                ? CurrentShell.GoToAsync<BillViewerPage>()
                : (Navigation?.PushAsync<BillViewerPage>() ?? Task.CompletedTask));
        }

        var currency = user.CurrencyCode;
        var padH = isCompact ? 14 : 20;
        var titleBlock = VStack(
            Label($"Hello, {user.Username}")
                .FontSize(12)
                .FontAttributes(FontAttributes.Bold)
                .TextColor(PosColors.Primary),
            Label("Store Overview")
                .FontSize(isCompact ? 20 : 24)
                .FontAttributes(FontAttributes.Bold)
                .TextColor(PosColors.TextPrimary),
            data is not null
                ? ScrollView(
                    HStack(
                        PosUi.Pill(data.BusinessDate.ToString("ddd, dd MMM"), PosColors.InfoSoft, PosColors.InfoText),
                        PosUi.Pill(data.LocationName ?? "All Locations", PosColors.SurfaceMuted, PosColors.TextSecondary),
                        PosUi.Pill("Continuous Drawers", PosColors.SuccessSoft, PosColors.SuccessText)
                    ).Spacing(6)
                  ).Orientation(ScrollOrientation.Horizontal).Margin(0, 4, 0, 0)
                : BoxView().HeightRequest(0)
        ).Spacing(2);

        var headerActions = HStack(
            PosUi.SecondaryButton("Refresh", refresh, !loading),
            user.HasPolicy(PosPolicies.MakeSales)
                ? PosUi.PrimaryButton("+ New Sale", () => GoModule("pos", null), bg: PosColors.Success)
                : BoxView().WidthRequest(0)
        ).Spacing(8);

        var root = Grid("Auto,Auto,*", "*",
            (isCompact
                ? (VisualNode)VStack(titleBlock, headerActions).Spacing(10).GridRow(0).Margin(padH, 12, padH, 8)
                : Grid("Auto", "*,Auto",
                    titleBlock.GridColumn(0),
                    headerActions.VStart().GridColumn(1)
                  ).GridRow(0).Margin(padH, 18, padH, 10)),

            error is not null
                ? PosUi.Banner(error, isError: true, () => setError(null)).GridRow(1).Margin(padH, 0, padH, 8)
                : (VisualNode)BoxView().HeightRequest(0).GridRow(1),

            ScrollView(
                loading && data is null
                    ? PosUi.LoadingBox("Loading today's store overview…")
                    : data is null
                        ? PosUi.EmptyCard("No overview data", "Tap Refresh to try loading store metrics again.")
                        : RenderOverviewBody(data, currency, activeTab, setActiveTab, GoModule, OpenBill, isCompact)
            ).GridRow(2).Margin(padH, 0, padH, isCompact ? 10 : 16)
        );

        return PosUi.HostPage(root, "Dashboard", isCompact);
    }

    private static async Task LoadOverviewAsync(
        PosApiClient api,
        Action<DashboardData?> setData,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            var result = await api.GetDashboardAsync(ct);
            if (!ct.IsCancellationRequested)
            {
                setData(result);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                setError(ex.Message);
            }
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                setLoading(false);
            }
        }
    }

    private static VisualNode RenderOverviewBody(
        DashboardData d,
        string currency,
        string activeTab,
        Action<string> setActiveTab,
        Action<string, string?> onNavigate,
        Action<int> onOpenBill,
        bool isCompact)
    {
        var gap = isCompact ? 4 : 6;
        var stockHealthPct = d.Items > 0 ? Math.Clamp((double)(d.Items - d.OutOfStock) / d.Items * 100.0, 0.0, 100.0) : 100.0;
        return new MauiReactor.VStack
        {
            new MauiReactor.Grid
            {
                new ShinyBorderBeam
                {
                    PosUi.KpiCard(
                        "TODAY'S SALES",
                        PosFormat.Money(d.TodaySales, currency),
                        $"{d.TodayOrdersCount} {(d.TodayOrdersCount == 1 ? "order" : "orders")}",
                        d.TodayProfit is not null ? $"+{PosFormat.Money(d.TodayProfit.Value, currency)}" : null,
                        PosColors.SuccessText,
                        PosColors.SuccessSoft,
                        () => onNavigate("reports", "sales"))
                }
                .CornerRadius(14)
                .BorderWidth(1.5)
                .ColorFrom(PosColors.Primary)
                .ColorTo(PosColors.Success)
                .Duration(TimeSpan.FromSeconds(6))
                .IsRunning(true)
                .RespectReducedMotion(true)
                .GridRow(0).GridColumn(0).Margin(0, 0, gap, gap),

                PosUi.KpiCard(
                    "PRESENT FUNDS",
                    PosFormat.Money(d.OfficeCash + (d.BankBalance ?? 0m), currency),
                    d.BankBalance is not null
                        ? $"Cash {PosFormat.Money(d.OfficeCash, currency)}"
                        : $"Continuous drawer total",
                    $"{d.TotalDrawersCount} {(d.TotalDrawersCount == 1 ? "drawer" : "drawers")}",
                    PosColors.InfoText,
                    PosColors.InfoSoft,
                    () => onNavigate("finance", "drawer"))
                    .GridRow(0).GridColumn(1).Margin(gap, 0, 0, gap),

                PosUi.KpiCard(
                    "UNITS IN STOCK",
                    $"{d.Stock:N0}",
                    $"{d.Items} items · tap to browse",
                    d.OutOfStock > 0 ? $"{d.OutOfStock} out of stock" : "All stocked",
                    d.OutOfStock > 0 ? PosColors.WarningText : PosColors.SuccessText,
                    d.OutOfStock > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft,
                    () => onNavigate("catalog", null))
                    .GridRow(1).GridColumn(0).Margin(0, gap, gap, 0),

                d.StockValue is not null
                    ? PosUi.KpiCard(
                        "STOCK VALUATION",
                        PosFormat.Money(d.StockValue.Value, currency),
                        "Inventory cost value",
                        d.SupplierDue is > 0 ? $"Due: {PosFormat.Money(d.SupplierDue.Value, currency)}" : "Suppliers settled",
                        d.SupplierDue is > 0 ? PosColors.DangerText : PosColors.SuccessText,
                        d.SupplierDue is > 0 ? PosColors.DangerSoft : PosColors.SuccessSoft,
                        () => onNavigate("receiving", null))
                        .GridRow(1).GridColumn(1).Margin(gap, gap, 0, 0)
                    : PosUi.KpiCard(
                        "COUNTER STATUS",
                        "Active",
                        d.LocationName ?? "Continuous drawer ready",
                        null,
                        PosColors.Primary,
                        PosColors.PrimarySoft,
                        () => onNavigate("pos", null))
                        .GridRow(1).GridColumn(1).Margin(gap, gap, 0, 0)
            }.Rows("Auto,Auto").Columns("*,*"),

            PosUi.Card(
                new MauiReactor.Grid
                {
                    PosShinyWidgets.StockHealthGauge(stockHealthPct, "IN STOCK", isCompact ? 96 : 112)
                        .VCenter()
                        .Margin(0, 0, 14, 0)
                        .GridColumn(0),
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label("Stock Health")
                            .FontSize(14)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{Math.Max(0, d.Items - d.OutOfStock)} of {d.Items} SKUs available · {d.OutOfStock} out of stock")
                            .FontSize(12)
                            .TextColor(PosColors.TextSecondary),
                        new MauiReactor.HStack
                        {
                            PosUi.Pill($"{d.StockAlertsCount} Alerts", d.StockAlertsCount > 0 ? PosColors.WarningSoft : PosColors.SuccessSoft, d.StockAlertsCount > 0 ? PosColors.WarningText : PosColors.SuccessText),
                            PosUi.SecondaryButton("Open Catalog", () => onNavigate("catalog", null))
                        }.Spacing(8).Margin(0, 4, 0, 0)
                    }.Spacing(4).VCenter().GridColumn(1)
                }.Rows("Auto").Columns("Auto,*"),
                padding: new Thickness(isCompact ? 12 : 16)
            ),

            d.BusinessAlerts.Count > 0
                ? PosUi.Card(
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"Attention Needed ({d.BusinessAlerts.Count})")
                            .FontSize(13)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextSecondary),
                        new MauiReactor.VStack
                        {
                            d.BusinessAlerts.Take(4).Select(alert =>
                                new MauiReactor.Border(
                                    new MauiReactor.VStack
                                    {
                                        new MauiReactor.Label(alert.Title)
                                            .FontSize(13)
                                            .FontAttributes(FontAttributes.Bold)
                                            .TextColor(alert.Severity == "warning" ? PosColors.WarningText : PosColors.TextPrimary),
                                        new MauiReactor.Label(alert.Detail)
                                            .FontSize(12)
                                            .TextColor(PosColors.TextSecondary)
                                    }.Spacing(2)
                                )
                                .StrokeShape(new RoundRectangle().CornerRadius(10))
                                .Stroke(alert.Severity == "warning" ? PosColors.WarningBorder : PosColors.PrimaryBorder)
                                .StrokeThickness(1)
                                .BackgroundColor(alert.Severity == "warning" ? PosColors.WarningSoft : PosColors.InfoSoft)
                                .Padding(12, 9)
                            ).ToArray()
                        }.Spacing(8)
                    }.Spacing(10)
                  )
                : new MauiReactor.BoxView().HeightRequest(0),

            PosUi.Card(
                new MauiReactor.VStack
                {
                    new MauiReactor.ScrollView(
                        new MauiReactor.HStack
                        {
                            PosUi.ChipButton($"Today's Sales ({d.TodayOrdersCount})", activeTab == "sales", () => setActiveTab("sales")),
                            PosUi.ChipButton($"Stock Alerts ({d.StockAlertsCount})", activeTab == "alerts", () => setActiveTab("alerts"), PosColors.Warning),
                            PosUi.ChipButton($"Deliveries ({d.TotalReceiptsCount})", activeTab == "deliveries", () => setActiveTab("deliveries"))
                        }.Spacing(8)
                    ).Orientation(ScrollOrientation.Horizontal),

                    new MauiReactor.BoxView().HeightRequest(1).Color(PosColors.Border),

                    activeTab switch
                    {
                        "alerts" => RenderStockAlerts(d.StockAlerts, () => onNavigate("catalog", null)),
                        "deliveries" => RenderReceipts(d.Receipts, currency),
                        _ => RenderRecentSales(d.RecentSales, currency, onOpenBill)
                    }
                }.Spacing(12)
            )
        }.Spacing(16);
    }

    private static VisualNode RenderRecentSales(IReadOnlyList<RecentSaleRow> sales, string currency, Action<int> onOpenBill)
    {
        if (sales.Count == 0)
        {
            return new MauiReactor.Label("No sales completed today yet.")
                .FontSize(13)
                .TextColor(PosColors.TextMuted)
                .Padding(0, 12);
        }

        return new MauiReactor.VStack
        {
            sales.Take(10).Select(s =>
            {
                var cap = s;
                return PosUi.ClickableCard(
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.HStack
                            {
                                new MauiReactor.Label(cap.ReceiptNumber)
                                    .FontSize(13)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(PosColors.TextPrimary),
                                PosUi.Pill(PosFormat.PaymentMethodLabel(cap.PaymentMethod), PosColors.SurfaceMuted, PosColors.TextSecondary)
                            }.Spacing(8),
                            new MauiReactor.Label($"{cap.Customer} · {cap.ItemCount} {(cap.ItemCount == 1 ? "item" : "items")} · {cap.SoldAt.LocalDateTime:HH:mm}")
                                .FontSize(12)
                                .TextColor(PosColors.TextSecondary)
                        }.Spacing(3).GridColumn(0),

                        new MauiReactor.Label(PosFormat.Money(cap.Total, currency))
                            .FontSize(14)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.SuccessText)
                            .VCenter()
                            .GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"),
                    () => onOpenBill(cap.Id),
                    padding: new Thickness(12, 10),
                    background: PosColors.Background
                ).WithContextMenu(new PosContextAction("View Invoice / Bill", () => onOpenBill(cap.Id)));
            }).ToArray()
        }.Spacing(8);
    }

    private static VisualNode RenderStockAlerts(IReadOnlyList<StockAlertItem> alerts, Action onOpenCatalog)
    {
        if (alerts.Count == 0)
        {
            return new MauiReactor.Label("All products are comfortably stocked.")
                .FontSize(13)
                .TextColor(PosColors.SuccessText)
                .Padding(0, 12);
        }

        return new MauiReactor.VStack
        {
            alerts.Take(12).Select(item =>
                PosUi.ClickableCard(
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label(item.Name)
                                .FontSize(13)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label($"{item.Supplier}{(string.IsNullOrWhiteSpace(item.Barcode) ? "" : $" · {item.Barcode}")}")
                                .FontSize(12)
                                .TextColor(PosColors.TextSecondary)
                        }.Spacing(2).GridColumn(0),

                        PosUi.Pill(
                            $"{item.Stock:0.##} {item.Unit}",
                            item.Stock <= 0 ? PosColors.DangerSoft : PosColors.WarningSoft,
                            item.Stock <= 0 ? PosColors.DangerText : PosColors.WarningText)
                        .VCenter()
                        .GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"),
                    onOpenCatalog,
                    padding: new Thickness(12, 10),
                    background: PosColors.Background
                )
            ).ToArray()
        }.Spacing(8);
    }

    private static VisualNode RenderReceipts(IReadOnlyList<ReceiptRow> receipts, string currency)
    {
        if (receipts.Count == 0)
        {
            return new MauiReactor.Label("No recent stock deliveries recorded.")
                .FontSize(13)
                .TextColor(PosColors.TextMuted)
                .Padding(0, 12);
        }

        return new MauiReactor.VStack
        {
            receipts.Take(10).Select(r =>
                PosUi.Card(
                    new MauiReactor.Grid
                    {
                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label($"{r.Number} · {r.Supplier}")
                                .FontSize(13)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary),
                            new MauiReactor.Label(r.At.LocalDateTime.ToString("dd MMM yyyy, HH:mm"))
                                .FontSize(12)
                                .TextColor(PosColors.TextSecondary)
                        }.Spacing(2).GridColumn(0),

                        new MauiReactor.Label(PosFormat.Money(r.Total, currency))
                            .FontSize(14)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary)
                            .VCenter()
                            .GridColumn(1)
                    }.Rows("Auto").Columns("*,Auto"),
                    padding: new Thickness(12, 10),
                    background: PosColors.Background
                )
            ).ToArray()
        }.Spacing(8);
    }
}
