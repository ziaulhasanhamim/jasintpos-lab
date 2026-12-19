using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class MoreMenuPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Param] private readonly IParameter<PosAppSession> _session;

    private sealed record MoreModuleTile(string Key, string Title, string Subtitle, string Badge, Color Accent, Color AccentSoft);

    public override VisualNode Render()
    {
        var user = _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading menu…"), "More", true);
        }

        var (liveState, setLiveState) = UseState(_realtime.State);

        UseEffect(() =>
        {
            void OnState(RealtimeConnectionState st) => MainThread.BeginInvokeOnMainThread(() => setLiveState(st));
            _realtime.StateChanged += OnState;
            return () => _realtime.StateChanged -= OnState;
        });

        var modules = BuildSecondaryModules(user, _session.Value.PrimaryRoutes);
        var tileRows = new MauiReactor.VStack().Spacing(8);
        foreach (var tile in modules)
        {
            var cap = tile;
            tileRows.Add(
                PosUi.ClickableCard(
                    Grid("Auto", "Auto,*,Auto",
                        Border(
                            Label(cap.Badge)
                                .FontSize(13)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(cap.Accent)
                                .HCenter()
                                .VCenter()
                        )
                        .StrokeShape(new RoundRectangle().CornerRadius(10))
                        .BackgroundColor(cap.AccentSoft)
                        .HeightRequest(38)
                        .WidthRequest(38)
                        .VCenter()
                        .GridColumn(0),

                        VStack(
                            Label(cap.Title)
                                .FontSize(14)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary),
                            Label(cap.Subtitle)
                                .FontSize(12)
                                .TextColor(PosColors.TextSecondary)
                                .LineBreakMode(LineBreakMode.TailTruncation)
                        ).Spacing(2).VCenter().Margin(12, 0).GridColumn(1),

                        Label("›")
                            .FontSize(20)
                            .TextColor(PosColors.TextMuted)
                            .VCenter()
                            .GridColumn(2)
                    ),
                    () => _ = PosNavigation.GoToModuleAsync(CurrentShell, _session, cap.Key),
                    padding: new Thickness(12, 11)
                )
            );
        }

        var liveColor = liveState == RealtimeConnectionState.Connected ? PosColors.SuccessText : PosColors.WarningText;
        var liveBg = liveState == RealtimeConnectionState.Connected ? PosColors.SuccessSoft : PosColors.WarningSoft;

        var content = ScrollView(
            VStack(
                PosUi.Card(
                    VStack(
                        Grid("Auto", "*,Auto",
                            VStack(
                                Label(string.IsNullOrWhiteSpace(user.StoreName) ? "JAS International POS" : user.StoreName)
                                    .FontSize(16)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(PosColors.TextPrimary),
                                Label($"{user.Username} · {user.Roles.FirstOrDefault() ?? "Staff"} · {user.CurrencyCode}")
                                    .FontSize(12)
                                    .TextColor(PosColors.TextSecondary)
                            ).Spacing(2).GridColumn(0),

                            PosUi.Pill(
                                liveState == RealtimeConnectionState.Connected ? "● Live" : $"○ {liveState}",
                                liveBg,
                                liveColor)
                                .OnClickableTap(() => _ = _realtime.ConnectAsync())
                                .VCenter()
                                .GridColumn(1)
                        ),

                        Grid("Auto", "*,*",
                            PosUi.SecondaryButton(PosColors.IsDark ? "Light Theme" : "Dark Theme", PosColors.ToggleTheme)
                                .GridColumn(0)
                                .Margin(0, 0, 4, 0),
                            PosUi.SecondaryButton("Sign Out", () =>
                            {
                                _ = _api.LogoutAsync();
                                _ = _realtime.DisconnectAsync();
                                _session.Value.OnSignedOut?.Invoke();
                            })
                                .GridColumn(1)
                                .Margin(4, 0, 0, 0)
                        )
                    ).Spacing(12)
                ),

                Label("MORE MODULES")
                    .FontSize(11)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextMuted)
                    .Margin(4, 4, 0, 0),

                tileRows
            ).Spacing(10).Padding(14, 12, 14, 20)
        );

        return PosUi.HostPage(content, "More", true);
    }

    private static List<MoreModuleTile> BuildSecondaryModules(AuthUserResponse user, HashSet<string> primaryRoutes)
    {
        var list = new List<MoreModuleTile>();

        if (!primaryRoutes.Contains("finance") &&
            (user.HasPolicy(PosPolicies.ManageDrawer) || user.HasPolicy(PosPolicies.ManageCashTransfers)
            || user.HasPolicy(PosPolicies.ViewFinancialReports) || user.HasPolicy(PosPolicies.RecordExpense)
            || user.HasPolicy(PosPolicies.ManageDebtAndBanking) || user.HasPolicy(PosPolicies.ManagePayroll)
            || user.HasPolicy(PosPolicies.ManagePaymentClearing)))
        {
            list.Add(new("finance", "Finance & Drawer", "Cash drawer counts, expenses, bank & payroll", "৳", PosColors.Success, PosColors.SuccessSoft));
        }

        if (user.HasPolicy(PosPolicies.ManageInventory))
        {
            list.Add(new("receiving", "Receiving", "Purchase receipts, GRNs & supplier payables", "↓", PosColors.Info, PosColors.InfoSoft));
            list.Add(new("stockops", "Stock Operations", "Transfers, adjustments & stock takes", "⇄", PosColors.Warning, PosColors.WarningSoft));
        }

        if (user.HasPolicy(PosPolicies.ManageParties) || user.HasPolicy(PosPolicies.MakeSales) || user.HasPolicy(PosPolicies.ManageInventory))
        {
            list.Add(new("parties", "Customers & Suppliers", "Balances, ledgers & payments", "☺", PosColors.Primary, PosColors.PrimarySoft));
        }

        if (user.HasPolicy(PosPolicies.MakeSales) || user.HasPolicy(PosPolicies.ViewFinancialReports))
        {
            list.Add(new("reports", "Reports & Analytics", "Sales, inventory, profit & audit reports", "≡", PosColors.Success, PosColors.SuccessSoft));
        }

        if (user.HasPolicy(PosPolicies.ManageServicing) || user.HasPolicy(PosPolicies.ManageUsers))
        {
            list.Add(new("admin", "Servicing & Admin", "Service jobs, staff accounts & permissions", "⚙", PosColors.Danger, PosColors.DangerSoft));
        }

        list.Add(new("account", "Account & Theme", "Server URL, password, theme & diagnostics", "◔", PosColors.TextSecondary, PosColors.SurfaceMuted));
        return list;
    }
}
