using System.Runtime.CompilerServices;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed record NavItem(string Key, string Label, string Icon, string Group);

public sealed class AppRootPage : HookComponent
{
    private static readonly ConditionalWeakTable<MauiControls.ContentPage, string> s_menuSignatures = new();

    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var realtime = Services.GetRequiredService<PosRealtimeClient>();

        var (user, setUser) = UseState<AuthUserResponse?>(null);
        var (checkingSession, setCheckingSession) = UseState(true);
        var (activeNav, setActiveNav) = UseState("overview");
        var (subSection, setSubSection) = UseState<string?>(null);
        var (sidebarCollapsed, setSidebarCollapsed) = UseState(false);
        var (showMoreSheet, setShowMoreSheet) = UseState(false);
        var (liveState, setLiveState) = UseState(realtime.State);
        var (themeTick, setThemeTick) = UseState(0);
        var (isCompact, setIsCompact) = UseState(DeviceInfo.Idiom == DeviceIdiom.Phone);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            void HandleSessionExpired() => MainThread.BeginInvokeOnMainThread(() =>
            {
                _ = realtime.DisconnectAsync();
                setUser(null);
            });
            void HandleThemeChanged() => MainThread.BeginInvokeOnMainThread(() => setThemeTick(themeTick + 1));
            void HandleLiveState(RealtimeConnectionState st) => MainThread.BeginInvokeOnMainThread(() => setLiveState(st));

            api.SessionExpired += HandleSessionExpired;
            PosColors.ThemeChanged += HandleThemeChanged;
            realtime.StateChanged += HandleLiveState;

            _ = RestoreSessionAsync(api, realtime, setUser, setCheckingSession, cts.Token);

            return () =>
            {
                api.SessionExpired -= HandleSessionExpired;
                PosColors.ThemeChanged -= HandleThemeChanged;
                realtime.StateChanged -= HandleLiveState;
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
                _ = realtime.ConnectAsync();
            });
        }
        else
        {
            body = RenderShell(
                user,
                activeNav,
                subSection,
                sidebarCollapsed,
                showMoreSheet,
                liveState,
                isCompact,
                () => setSidebarCollapsed(!sidebarCollapsed),
                setShowMoreSheet,
                (nav, sub) => NavigateTo(nav, sub, setActiveNav, setSubSection, setShowMoreSheet),
                setUser);
        }

        return ContentPage(
            body
        )
        .OnLoaded((sender, _) =>
        {
            if (sender is MauiControls.ContentPage cp)
            {
                ConfigureDesktopMenuBar(
                    cp, api, realtime, user, isCompact, sidebarCollapsed,
                    () => setSidebarCollapsed(!sidebarCollapsed),
                    (nav, sub) => NavigateTo(nav, sub, setActiveNav, setSubSection, setShowMoreSheet),
                    () => setUser(null));
            }
        })
        .OnSizeChanged((sender, _) =>
        {
            if (sender is Microsoft.Maui.Controls.VisualElement element && element.Width > 0)
            {
                var nextCompact = element.Width < 820;
                if (nextCompact != isCompact)
                {
                    setIsCompact(nextCompact);
                }
            }
        })
        .BackgroundColor(PosColors.Background);
    }

    private static void ConfigureDesktopMenuBar(
        MauiControls.ContentPage cp,
        PosApiClient api,
        PosRealtimeClient realtime,
        AuthUserResponse? user,
        bool isCompact,
        bool sidebarCollapsed,
        Action onToggleSidebar,
        Action<string, string?> onNavigate,
        Action onSignedOut)
    {
        if (isCompact) return;
        var sig = $"{user?.Username}|{isCompact}|{sidebarCollapsed}|{PosColors.IsDark}|{user?.HasPolicy(PosPolicies.MakeSales)}";
        if (s_menuSignatures.TryGetValue(cp, out var prevSig) && string.Equals(prevSig, sig, StringComparison.Ordinal))
        {
            return;
        }
        s_menuSignatures.Remove(cp);
        s_menuSignatures.Add(cp, sig);
        cp.MenuBarItems.Clear();

        var fileMenu = new MauiControls.MenuBarItem { Text = "File" };
        if (user is not null && user.HasPolicy(PosPolicies.MakeSales))
        {
            var newSale = new MauiControls.MenuFlyoutItem { Text = "Open POS Register" };
            newSale.Clicked += (_, _) => onNavigate("pos", null);
            fileMenu.Add(newSale);
        }
        var reconnect = new MauiControls.MenuFlyoutItem { Text = "Reconnect Live Sync" };
        reconnect.Clicked += (_, _) => _ = realtime.ConnectAsync();
        fileMenu.Add(reconnect);
        if (user is not null)
        {
            fileMenu.Add(new MauiControls.MenuFlyoutSeparator());
            var signOut = new MauiControls.MenuFlyoutItem { Text = $"Sign Out ({user.Username})" };
            signOut.Clicked += (_, _) =>
            {
                _ = api.LogoutAsync();
                _ = realtime.DisconnectAsync();
                onSignedOut();
            };
            fileMenu.Add(signOut);
        }
        cp.MenuBarItems.Add(fileMenu);

        if (user is not null)
        {
            var navMenu = new MauiControls.MenuBarItem { Text = "Navigate" };
            foreach (var item in BuildNavItems(user))
            {
                var cap = item;
                var mi = new MauiControls.MenuFlyoutItem { Text = cap.Label };
                mi.Clicked += (_, _) => onNavigate(cap.Key, null);
                navMenu.Add(mi);
            }
            cp.MenuBarItems.Add(navMenu);

            if (user.HasPolicy(PosPolicies.MakeSales))
            {
                var posMenu = new MauiControls.MenuBarItem { Text = "POS" };
                var searchMi = new MauiControls.MenuFlyoutItem { Text = "Focus Search / Barcode" };
                searchMi.Clicked += (_, _) => { onNavigate("pos", null); KeyboardShortcutHelper.Trigger(PosShortcutAction.FocusSearch); };
                var custMi = new MauiControls.MenuFlyoutItem { Text = "Select Customer" };
                custMi.Clicked += (_, _) => { onNavigate("pos", null); KeyboardShortcutHelper.Trigger(PosShortcutAction.CustomerPicker); };
                var holdMi = new MauiControls.MenuFlyoutItem { Text = "Hold Current Bill" };
                holdMi.Clicked += (_, _) => { onNavigate("pos", null); KeyboardShortcutHelper.Trigger(PosShortcutAction.HoldBill); };
                var payMi = new MauiControls.MenuFlyoutItem { Text = "Complete Sale" };
                payMi.Clicked += (_, _) => { onNavigate("pos", null); KeyboardShortcutHelper.Trigger(PosShortcutAction.CompleteSale); };
                posMenu.Add(searchMi);
                posMenu.Add(custMi);
                posMenu.Add(holdMi);
                posMenu.Add(new MauiControls.MenuFlyoutSeparator());
                posMenu.Add(payMi);
                cp.MenuBarItems.Add(posMenu);
            }
        }

        var viewMenu = new MauiControls.MenuBarItem { Text = "View" };
        var themeMi = new MauiControls.MenuFlyoutItem { Text = PosColors.IsDark ? "Switch to Light Theme" : "Switch to Dark Theme" };
        themeMi.Clicked += (_, _) => PosColors.ToggleTheme();
        var sideMi = new MauiControls.MenuFlyoutItem { Text = sidebarCollapsed ? "Expand Sidebar" : "Collapse Sidebar" };
        sideMi.Clicked += (_, _) => onToggleSidebar();
        viewMenu.Add(themeMi);
        viewMenu.Add(sideMi);
        cp.MenuBarItems.Add(viewMenu);
    }

    private static void NavigateTo(
        string nav,
        string? sub,
        Action<string> setActiveNav,
        Action<string?> setSubSection,
        Action<bool> setShowMore)
    {
        setSubSection(sub);
        setActiveNav(nav);
        setShowMore(false);
    }

    private static async Task RestoreSessionAsync(
        PosApiClient api,
        PosRealtimeClient realtime,
        Action<AuthUserResponse?> setUser,
        Action<bool> setCheckingSession,
        CancellationToken ct)
    {
        try
        {
            var current = await api.TryGetMeAsync(ct);
            setUser(current);
            if (current is not null)
            {
                _ = realtime.ConnectAsync(ct);
            }
        }
        finally
        {
            setCheckingSession(false);
        }
    }

    private static VisualNode RenderConnectingState() =>
        Grid("*", "*",
            VStack(
                PosUi.Pill("JAS POS", PosColors.PrimarySoft, PosColors.Primary, PosColors.PrimaryBorder, 13).HCenter(),
                ActivityIndicator().IsRunning(true).HeightRequest(32).WidthRequest(32).HCenter(),
                Label("Connecting to store server…").FontSize(14).TextColor(PosColors.TextSecondary).HCenter()
            )
            .Spacing(14)
            .HCenter()
            .VCenter()
        );

    private static VisualNode RenderShell(
        AuthUserResponse user,
        string activeNav,
        string? subSection,
        bool sidebarCollapsed,
        bool showMoreSheet,
        RealtimeConnectionState liveState,
        bool isCompact,
        Action onToggleSidebar,
        Action<bool> setShowMore,
        Action<string, string?> onNavigate,
        Action<AuthUserResponse?> setUser)
    {
        var navItems = BuildNavItems(user);
        var effectiveNav = navItems.Any(i => i.Key == activeNav) ? activeNav : navItems[0].Key;

        VisualNode pageContent = effectiveNav switch
        {
            "overview" => new DashboardPage(user, onNavigate, isCompact),
            "pos" => new PosPage(user, isCompact),
            "catalog" => new CatalogPage(user, isCompact),
            "receiving" => new ReceivingPage(user, isCompact),
            "stockops" => new StockOperationsPage(user, isCompact),
            "finance" => new FinancePage(user, subSection ?? "drawer", isCompact),
            "parties" => new PartiesPage(user, isCompact),
            "reports" => new ReportsPage(user, subSection, isCompact),
            "admin" => new AdminPage(user, subSection ?? "servicing", isCompact),
            _ => new AccountPage(user, () => setUser(null), refreshed => setUser(refreshed), isCompact)
        };

        if (isCompact)
        {
            var bottomNavItems = new[]
            {
                ("overview", "Home", "⌂"),
                ("pos", "POS", "⚡"),
                ("catalog", "Stock", "◫"),
                ("finance", "Finance", "৳"),
                ("more", "More", "☰")
            };

            return Grid("*", "*",
                Grid("*,Auto", "*",
                    pageContent.GridRow(0),

                    Border(
                        Grid("Auto", "*,*,*,*,*",
                            bottomNavItems.Select((item, idx) =>
                            {
                                var isMore = item.Item1 == "more";
                                var active = isMore ? showMoreSheet : effectiveNav == item.Item1;
                                return VStack(
                                    Label(item.Item3)
                                        .FontSize(17)
                                        .TextColor(active ? PosColors.Primary : PosColors.TextMuted)
                                        .HCenter(),
                                    Label(item.Item2)
                                        .FontSize(11)
                                        .FontAttributes(active ? FontAttributes.Bold : FontAttributes.None)
                                        .TextColor(active ? PosColors.Primary : PosColors.TextMuted)
                                        .HCenter()
                                )
                                .Spacing(2)
                                .Padding(4, 8)
                                .OnClickableTap(() =>
                                {
                                    if (isMore) setShowMore(!showMoreSheet);
                                    else onNavigate(item.Item1, null);
                                })
                                .GridColumn(idx);
                            }).ToArray()
                        )
                    )
                    .BackgroundColor(PosColors.Surface)
                    .Stroke(PosColors.Border)
                    .StrokeThickness(1)
                    .GridRow(1)
                ),

                showMoreSheet
                    ? PosUi.ModalOverlay(
                        RenderMoreLauncher(navItems, effectiveNav, liveState, onNavigate),
                        () => setShowMore(false),
                        "Store Modules",
                        true)
                    : BoxView().WidthRequest(0)
            );
        }

        // Desktop Enterprise Grouped Sidebar (collapsible)
        var sideWidth = sidebarCollapsed ? 74 : 238;
        var groupedStack = new MauiReactor.VStack().Spacing(4);
        string? lastGroup = null;
        foreach (var item in navItems)
        {
            if (!sidebarCollapsed && item.Group != lastGroup)
            {
                groupedStack.Add(Label(item.Group.ToUpperInvariant())
                    .FontSize(10)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(Color.FromArgb("#64748B"))
                    .Margin(10, 10, 0, 2));
                lastGroup = item.Group;
            }
            var cap = item;
            var active = cap.Key == effectiveNav;
            groupedStack.Add(
                Border(
                    HStack(
                        Label(cap.Icon)
                            .FontSize(16)
                            .TextColor(active ? Colors.White : Color.FromArgb("#94A3B8"))
                            .VCenter()
                            .MinimumWidthRequest(22),
                        !sidebarCollapsed
                            ? Label(cap.Label)
                                .FontSize(13)
                                .FontAttributes(active ? FontAttributes.Bold : FontAttributes.None)
                                .TextColor(active ? Colors.White : Color.FromArgb("#CBD5E1"))
                                .VCenter()
                            : (VisualNode)BoxView().WidthRequest(0)
                    ).Spacing(10)
                )
                .StrokeShape(new RoundRectangle().CornerRadius(10))
                .BackgroundColor(active ? PosColors.Primary : Colors.Transparent)
                .Padding(12, 10)
                .OnClickableTap(() => onNavigate(cap.Key, null))
            );
        }

        var sidebar = Border(
            Grid("Auto,*,Auto", "*",
                Grid("Auto", "*,Auto",
                    !sidebarCollapsed
                        ? VStack(
                            Label(string.IsNullOrWhiteSpace(user.StoreName) ? "JAS POS" : user.StoreName)
                                .FontSize(15)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(Colors.White)
                                .LineBreakMode(LineBreakMode.TailTruncation),
                            Label($"{user.Username} · {user.Roles.FirstOrDefault() ?? "Staff"}")
                                .FontSize(11)
                                .TextColor(Color.FromArgb("#94A3B8"))
                          ).Spacing(2).GridColumn(0)
                        : (VisualNode)Label("JAS").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(Colors.White).VCenter().GridColumn(0),
                    Border(
                        Label(sidebarCollapsed ? "›" : "‹")
                            .FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(Color.FromArgb("#CBD5E1")).HCenter().VCenter()
                    )
                    .StrokeShape(new RoundRectangle().CornerRadius(8))
                    .BackgroundColor(PosColors.DarkNavActive)
                    .HeightRequest(28).WidthRequest(28)
                    .OnClickableTap(onToggleSidebar)
                    .GridColumn(1)
                ).Margin(14, 18, 12, 10).GridRow(0),

                ScrollView(groupedStack.Margin(10, 4)).GridRow(1),

                VStack(
                    PosUi.Pill(
                        liveState == RealtimeConnectionState.Connected
                            ? (sidebarCollapsed ? "●" : "● Live Sync")
                            : (sidebarCollapsed ? "○" : $"○ {liveState}"),
                        liveState == RealtimeConnectionState.Connected ? Color.FromArgb("#064E3B") : PosColors.DarkNavActive,
                        liveState == RealtimeConnectionState.Connected ? Color.FromArgb("#6EE7B7") : Color.FromArgb("#94A3B8"))
                ).Margin(12, 8, 12, 14).GridRow(2)
            )
        )
        .BackgroundColor(PosColors.DarkNav);

        return Grid("*", $"{sideWidth},*",
            sidebar.GridColumn(0),
            pageContent.GridColumn(1)
        )
        .OnLoaded((sender, _) =>
        {
            if (sender is MauiControls.VisualElement ve && ve.Parent is MauiControls.ContentPage cp)
            {
                ConfigureDesktopMenuBar(
                    cp,
                    Services.GetRequiredService<PosApiClient>(),
                    Services.GetRequiredService<PosRealtimeClient>(),
                    user, isCompact, sidebarCollapsed, onToggleSidebar, onNavigate, () => setUser(null));
            }
        });
    }

    private static VisualNode RenderMoreLauncher(
        IReadOnlyList<NavItem> items,
        string activeNav,
        RealtimeConnectionState liveState,
        Action<string, string?> onNavigate)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Pill(
                liveState == RealtimeConnectionState.Connected ? "● Live SignalR Connected" : $"○ SignalR: {liveState}",
                liveState == RealtimeConnectionState.Connected ? PosColors.SuccessSoft : PosColors.WarningSoft,
                liveState == RealtimeConnectionState.Connected ? PosColors.SuccessText : PosColors.WarningText)
        }.Spacing(8);

        foreach (var item in items)
        {
            var cap = item;
            var active = cap.Key == activeNav;
            stack.Add(PosUi.ClickableCard(
                new MauiReactor.Grid
                {
                    new MauiReactor.HStack
                    {
                        new MauiReactor.Label(cap.Icon).FontSize(17).TextColor(active ? PosColors.Primary : PosColors.TextSecondary).VCenter(),
                        new MauiReactor.Label(cap.Label).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter()
                    }.Spacing(10).GridColumn(0),
                    PosUi.Pill(cap.Group, PosColors.SurfaceMuted, PosColors.TextMuted).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                () => onNavigate(cap.Key, null),
                padding: new Thickness(12),
                background: active ? PosColors.PrimarySoft : PosColors.Surface));
        }
        return stack;
    }

    private static List<NavItem> BuildNavItems(AuthUserResponse user)
    {
        var list = new List<NavItem>
        {
            new("overview", "Dashboard", "⌂", "Operations")
        };

        if (user.HasPolicy(PosPolicies.MakeSales))
            list.Add(new("pos", "POS Register", "⚡", "Operations"));

        list.Add(new("catalog", "Catalog & Intel", "◫", "Inventory"));

        if (user.HasPolicy(PosPolicies.ManageInventory))
        {
            list.Add(new("receiving", "Receiving", "↓", "Inventory"));
            list.Add(new("stockops", "Stock Operations", "⇄", "Inventory"));
        }

        if (user.HasPolicy(PosPolicies.ManageDrawer) || user.HasPolicy(PosPolicies.ManageCashTransfers)
            || user.HasPolicy(PosPolicies.ViewFinancialReports) || user.HasPolicy(PosPolicies.RecordExpense)
            || user.HasPolicy(PosPolicies.ManageDebtAndBanking) || user.HasPolicy(PosPolicies.ManagePayroll)
            || user.HasPolicy(PosPolicies.ManagePaymentClearing))
        {
            list.Add(new("finance", "Finance & Drawer", "৳", "Finance"));
        }

        if (user.HasPolicy(PosPolicies.ManageParties) || user.HasPolicy(PosPolicies.MakeSales) || user.HasPolicy(PosPolicies.ManageInventory))
            list.Add(new("parties", "Customers & Suppliers", "☺", "Finance"));

        if (user.HasPolicy(PosPolicies.MakeSales) || user.HasPolicy(PosPolicies.ViewFinancialReports))
            list.Add(new("reports", "Reports & Analytics", "≡", "Finance"));

        if (user.HasPolicy(PosPolicies.ManageServicing) || user.HasPolicy(PosPolicies.ManageUsers))
            list.Add(new("admin", "Servicing & Admin", "⚙", "Management"));

        list.Add(new("account", "Account & Theme", "◔", "Management"));
        return list;
    }
}
