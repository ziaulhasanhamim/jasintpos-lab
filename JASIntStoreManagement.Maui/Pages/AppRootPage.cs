using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed class AppRootPage : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();

        var (user, setUser) = UseState<AuthUserResponse?>(null);
        var (checkingSession, setCheckingSession) = UseState(true);
        var (activeNav, setActiveNav) = UseState("overview");
        var (operationsSection, setOperationsSection) = UseState("drawer");
        var (isCompact, setIsCompact) = UseState(DeviceInfo.Idiom == DeviceIdiom.Phone);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            void HandleSessionExpired() => setUser(null);
            api.SessionExpired += HandleSessionExpired;

            _ = RestoreSessionAsync(api, setUser, setCheckingSession, cts.Token);

            return () =>
            {
                api.SessionExpired -= HandleSessionExpired;
                cts.Cancel();
            };
        }, 0);

        VisualNode body;
        if (checkingSession)
        {
            body = RenderConnectingState();
        }
        else if (user is null)
        {
            body = new LoginPage(signedIn =>
            {
                setActiveNav(signedIn.HasPolicy(PosPolicies.MakeSales) ? "pos" : "overview");
                setUser(signedIn);
            });
        }
        else
        {
            body = RenderShell(
                user,
                activeNav,
                operationsSection,
                isCompact,
                setActiveNav,
                (nav, sub) => NavigateTo(nav, sub, setActiveNav, setOperationsSection),
                setUser);
        }

        return ContentPage(body)
            .BackgroundColor(PosColors.Background)
            .OnSizeChanged((sender, _) =>
            {
                if (sender is MauiControls.VisualElement element && element.Width > 0)
                {
                    var nextCompact = element.Width < 820;
                    if (nextCompact != isCompact)
                    {
                        setIsCompact(nextCompact);
                    }
                }
            });
    }

    private static async Task RestoreSessionAsync(
        PosApiClient api,
        Action<AuthUserResponse?> setUser,
        Action<bool> setCheckingSession,
        CancellationToken ct)
    {
        var me = await api.TryGetMeAsync(ct);
        if (!ct.IsCancellationRequested)
        {
            setUser(me);
            setCheckingSession(false);
        }
    }

    private static void NavigateTo(
        string nav,
        string? subSection,
        Action<string> setActiveNav,
        Action<string> setOperationsSection)
    {
        if (subSection is not null)
        {
            setOperationsSection(subSection);
        }
        setActiveNav(nav);
    }

    private static VisualNode RenderConnectingState() =>
        new MauiReactor.VStack
        {
            new MauiReactor.Image("jas_mark.svg")
                .HeightRequest(56)
                .WidthRequest(56)
                .Aspect(Aspect.AspectFit)
                .HCenter(),
            new MauiReactor.ActivityIndicator().IsRunning(true).HCenter(),
            new MauiReactor.Label("Connecting to JAS Store…")
                .FontSize(14)
                .TextColor(PosColors.TextSecondary)
                .HCenter()
        }
        .Spacing(14)
        .VCenter()
        .HCenter();

    private static VisualNode RenderShell(
        AuthUserResponse currentUser,
        string activeNav,
        string operationsSection,
        bool isCompact,
        Action<string> setActiveNav,
        Action<string, string?> onNavigate,
        Action<AuthUserResponse?> setUser)
    {
        var navItems = new List<(string Key, string Icon, string Label, string ShortLabel)>
        {
            ("overview", "◫", "Overview", "Home")
        };
        if (currentUser.HasPolicy(PosPolicies.MakeSales))
        {
            navItems.Add(("pos", "▤", "POS", "POS"));
        }
        if (currentUser.HasPolicy(PosPolicies.ManageInventory))
        {
            navItems.Add(("receiving", "⇣", "Receiving", "Recv"));
        }
        navItems.Add(("catalog", "◧", "Catalog", "Items"));
        navItems.Add(("operations", "◈", "Operations", "Ops"));
        navItems.Add(("account", "◎", "Account", "Me"));

        VisualNode activePage = activeNav switch
        {
            "pos" => new PosPage(currentUser, isCompact),
            "receiving" => new ReceivingPage(currentUser, isCompact),
            "catalog" => new CatalogPage(currentUser, isCompact),
            "operations" => new OperationsPage(currentUser, operationsSection, isCompact),
            "account" => new AccountPage(currentUser, () => setUser(null), refreshed => setUser(refreshed), isCompact),
            _ => new DashboardPage(currentUser, onNavigate, isCompact)
        };

        if (isCompact)
        {
            return new MauiReactor.Grid
            {
                new MauiReactor.ContentView(activePage)
                    .BackgroundColor(PosColors.Background)
                    .GridRow(0),

                new MauiReactor.Border(
                    new MauiReactor.Grid(
                        navItems.Select((item, idx) =>
                        {
                            var selected = activeNav == item.Key;
                            return new MauiReactor.VStack
                            {
                                new MauiReactor.Label(item.Icon)
                                    .FontSize(17)
                                    .TextColor(selected ? PosColors.Primary : PosColors.TextMuted)
                                    .HCenter(),
                                new MauiReactor.Label(item.ShortLabel)
                                    .FontSize(10)
                                    .FontAttributes(selected ? FontAttributes.Bold : FontAttributes.None)
                                    .TextColor(selected ? PosColors.Primary : PosColors.TextMuted)
                                    .MaxLines(1)
                                    .LineBreakMode(LineBreakMode.TailTruncation)
                                    .HCenter()
                            }
                            .Spacing(2)
                            .Padding(2, 6)
                            .OnClickableTap(() => setActiveNav(item.Key))
                            .GridColumn(idx);
                        }).ToArray()
                    ).Rows("Auto").Columns(string.Join(",", navItems.Select(_ => "*")))
                )
                .BackgroundColor(PosColors.Surface)
                .Stroke(PosColors.Border)
                .StrokeThickness(1)
                .Padding(4, 4)
                .GridRow(1)
            }.Rows("*,Auto").Columns("*");
        }

        return new MauiReactor.Grid
        {
            new MauiReactor.Border(
                new MauiReactor.Grid
                {
                    new MauiReactor.HStack
                    {
                        new MauiReactor.Border(
                            new MauiReactor.Image("jas_mark.svg")
                                .HeightRequest(22)
                                .WidthRequest(22)
                                .Aspect(Aspect.AspectFit)
                        )
                        .StrokeShape(new RoundRectangle().CornerRadius(8))
                        .BackgroundColor(Colors.White)
                        .Padding(6),

                        new MauiReactor.VStack
                        {
                            new MauiReactor.Label(currentUser.StoreName)
                                .FontSize(14)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(Colors.White),
                            new MauiReactor.Label(currentUser.StoreSubtitle)
                                .FontSize(11)
                                .TextColor(PosColors.TextMuted)
                        }.Spacing(1).VCenter()
                    }.Spacing(10).GridRow(0).Margin(0, 4, 0, 20),

                    VStack(
                        navItems.Select(item =>
                        {
                            var selected = activeNav == item.Key;
                            return new MauiReactor.Border(
                                new MauiReactor.HStack
                                {
                                    new MauiReactor.Label(item.Icon)
                                        .FontSize(16)
                                        .TextColor(selected ? Colors.White : PosColors.TextMuted)
                                        .VCenter(),
                                    new MauiReactor.Label(item.Label)
                                        .FontSize(14)
                                        .FontAttributes(selected ? FontAttributes.Bold : FontAttributes.None)
                                        .TextColor(selected ? Colors.White : PosColors.TextMuted)
                                        .VCenter()
                                }.Spacing(12)
                            )
                            .StrokeShape(new RoundRectangle().CornerRadius(10))
                            .BackgroundColor(selected ? PosColors.Primary : Colors.Transparent)
                            .Padding(14, 11)
                            .OnClickableTap(() => setActiveNav(item.Key));
                        }).ToArray()
                    ).Spacing(6).GridRow(1),

                    new MauiReactor.Border(
                        new MauiReactor.HStack
                        {
                            new MauiReactor.Border(
                                new MauiReactor.Label(currentUser.Username.Length > 0 ? currentUser.Username[..1].ToUpperInvariant() : "U")
                                    .FontSize(13)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(Colors.White)
                                    .HCenter()
                                    .VCenter()
                            )
                            .StrokeShape(new RoundRectangle().CornerRadius(999))
                            .BackgroundColor(PosColors.Primary)
                            .HeightRequest(32)
                            .WidthRequest(32),

                            new MauiReactor.VStack
                            {
                                new MauiReactor.Label(currentUser.Username)
                                    .FontSize(13)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(Colors.White),
                                new MauiReactor.Label(currentUser.Roles.FirstOrDefault() ?? "Staff")
                                    .FontSize(11)
                                    .TextColor(PosColors.TextMuted)
                            }.Spacing(1).VCenter()
                        }.Spacing(10)
                    )
                    .StrokeShape(new RoundRectangle().CornerRadius(10))
                    .BackgroundColor(PosColors.DarkNavActive)
                    .Padding(10)
                    .OnClickableTap(() => setActiveNav("account"))
                    .GridRow(2)
                }.Rows("Auto,*,Auto").Columns("*")
            )
            .BackgroundColor(PosColors.DarkNav)
            .Padding(14, 18)
            .GridColumn(0),

            new MauiReactor.ContentView(activePage)
                .BackgroundColor(PosColors.Background)
                .GridColumn(1)
        }.Rows("*").Columns("220,*");
    }
}
