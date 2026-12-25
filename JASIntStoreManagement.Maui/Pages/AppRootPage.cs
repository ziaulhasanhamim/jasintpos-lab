using System.Runtime.CompilerServices;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;

namespace JASIntStoreManagement.Maui.Pages;

public sealed record NavItem(string Key, string Label, string Icon, string Group);

internal sealed partial class FlyoutRowItem : HookComponent
{
    [Prop] private MauiControls.BaseShellItem? _item;
    [Prop] private string _icon = "•";
    [Prop] private string _group = "";
    [Prop] private bool _collapsed;

    public override VisualNode Render()
    {
        var item = _item;
        var (isChecked, setIsChecked) = UseState(item?.IsChecked ?? false);

        UseEffect(() =>
        {
            if (item is null)
            {
                setIsChecked(false);
                return () => { };
            }

            setIsChecked(item.IsChecked);

            void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (string.IsNullOrEmpty(e.PropertyName) ||
                    e.PropertyName == nameof(MauiControls.BaseShellItem.IsChecked))
                {
                    var next = item.IsChecked;
                    MainThread.BeginInvokeOnMainThread(() => setIsChecked(next));
                }
            }

            item.PropertyChanged += OnPropertyChanged;
            return () => item.PropertyChanged -= OnPropertyChanged;
        }, item);

        return Border(
            HStack(
                Label(_icon)
                    .FontSize(16)
                    .TextColor(isChecked ? Colors.White : Color.FromArgb("#94A3B8"))
                    .VCenter()
                    .MinimumWidthRequest(22),
                !_collapsed
                    ? VStack(
                        Label(item?.Title ?? "")
                            .FontSize(13)
                            .FontAttributes(isChecked ? FontAttributes.Bold : FontAttributes.None)
                            .TextColor(isChecked ? Colors.White : Color.FromArgb("#CBD5E1")),
                        !string.IsNullOrWhiteSpace(_group) && !isChecked
                            ? Label(_group)
                                .FontSize(10)
                                .TextColor(Color.FromArgb("#64748B"))
                            : (VisualNode)BoxView().HeightRequest(0)
                      ).Spacing(1).VCenter()
                    : (VisualNode)BoxView().WidthRequest(0)
            ).Spacing(10)
        )
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .BackgroundColor(isChecked ? PosColors.Primary : Colors.Transparent)
        .Padding(12, 9)
        .Margin(8, 2);
    }
}

internal sealed partial class FlyoutFooterBar : HookComponent
{
    [Inject] private readonly PosRealtimeClient _realtime;

    [Prop] private string _accountName = "";
    [Prop] private bool _collapsed;
    [Prop] private Action? _onReconnect;
    [Prop] private Action? _onSignOut;

    public override VisualNode Render()
    {
        var (liveState, setLiveState) = UseState(_realtime.State);

        UseEffect(() =>
        {
            void OnState(RealtimeConnectionState st) => MainThread.BeginInvokeOnMainThread(() => setLiveState(st));
            _realtime.StateChanged += OnState;
            return () => _realtime.StateChanged -= OnState;
        });

        return Border(
            VStack(
                PosUi.Pill(
                    liveState == RealtimeConnectionState.Connected
                        ? (_collapsed ? "●" : "● Live Sync")
                        : (_collapsed ? "○" : $"○ {liveState}"),
                    liveState == RealtimeConnectionState.Connected ? Color.FromArgb("#064E3B") : PosColors.DarkNavActive,
                    liveState == RealtimeConnectionState.Connected ? Color.FromArgb("#6EE7B7") : Color.FromArgb("#94A3B8"))
                    .OnClickableTap(() => _onReconnect?.Invoke()),

                !_collapsed
                    ? Label($"Signed in: {_accountName}")
                        .FontSize(11)
                        .TextColor(Color.FromArgb("#64748B"))
                    : (VisualNode)BoxView().HeightRequest(0),

                !_collapsed
                    ? PosUi.SecondaryButton("Sign Out", () => _onSignOut?.Invoke())
                    : (VisualNode)BoxView().HeightRequest(0)
            ).Spacing(8).Padding(12, 10, 12, 16)
        ).BackgroundColor(PosColors.DarkNav);
    }
}

public sealed partial class AppRootPage : HookComponent
{
    private static readonly ConditionalWeakTable<MauiControls.Page, string> s_menuSignatures = new();

    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Param] private readonly IParameter<PosAppSession> _session;

    public override VisualNode Render()
    {
        var (user, setUser) = UseState<AuthUserResponse?>(null);
        var (checkingSession, setCheckingSession) = UseState(true);
        var (sidebarCollapsed, setSidebarCollapsed) = UseState(false);
        var (_, setThemeTick) = UseState(0);
        var themeTickRef = UseRef(0);
        var (isCompact, setIsCompact) = UseState(DeviceInfo.Idiom == DeviceIdiom.Phone);
        var initialRouteApplied = UseRef(false);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            var handleSessionExpired = () => MainThread.BeginInvokeOnMainThread(() =>
            {
                _ = _realtime.DisconnectAsync();
                initialRouteApplied.Current = false;
                _session.Set(s => s.User = null);
                setUser(null);
            });
            var handleThemeChanged = () => MainThread.BeginInvokeOnMainThread(() =>
            {
                var next = ++themeTickRef.Current;
                _session.Set(s => s.ThemeTick = next);
                setThemeTick(next);
            });
            var handleLiveState = (RealtimeConnectionState st) => MainThread.BeginInvokeOnMainThread(() =>
            {
                _session.Value.LiveState = st;
            });

            _api.SessionExpired += handleSessionExpired;
            PosColors.ThemeChanged += handleThemeChanged;
            _realtime.StateChanged += handleLiveState;

            _session.Value.IsCompact = isCompact;
            _session.Value.SidebarCollapsed = sidebarCollapsed;
            _session.Value.LiveState = _realtime.State;
            _session.Value.OnUserRefreshed = refreshed =>
            {
                _session.Set(s => s.User = refreshed);
                setUser(refreshed);
            };
            _session.Value.OnSignedOut = () =>
            {
                initialRouteApplied.Current = false;
                _session.Set(s => s.User = null);
                setUser(null);
            };

            _ = RestoreSessionAsync(_api, _realtime, _session, setUser, setCheckingSession, cts.Token);

            return () =>
            {
                _api.SessionExpired -= handleSessionExpired;
                PosColors.ThemeChanged -= handleThemeChanged;
                _realtime.StateChanged -= handleLiveState;
                cts.Cancel();
            };
        });

        if (checkingSession)
        {
            return ContentPage(RenderConnectingState())
                .Title("JAS POS")
                .BackgroundColor(PosColors.Background);
        }

        if (user is null)
        {
            return new LoginPage()
                .OnSignedIn(signedIn =>
                {
                    initialRouteApplied.Current = false;
                    _session.Set(s =>
                    {
                        s.User = signedIn;
                        s.IsCompact = isCompact;
                    });
                    setUser(signedIn);
                    _ = _realtime.ConnectAsync();
                });
        }

        var shell = new MauiReactor.Shell()
            .BackgroundColor(PosColors.Background)
            .OnSizeChanged((sender, _sizeArgs) =>
            {
                if (sender is VisualElement element && element.Width > 0)
                {
                    var nextCompact = element.Width < 820;
                    if (nextCompact != isCompact)
                    {
                        _session.Set(s => s.IsCompact = nextCompact);
                        setIsCompact(nextCompact);
                    }
                }
            });

        if (isCompact)
        {
            var mobileTabs = BuildMobileTabs(user);
            _session.Value.PrimaryRoutes = mobileTabs.Select(t => t.Key).ToHashSet(StringComparer.Ordinal);

            shell.FlyoutBehavior(FlyoutBehavior.Disabled);
            shell.SetProperty(MauiControls.Shell.TabBarBackgroundColorProperty, PosColors.Surface);
            shell.SetProperty(MauiControls.Shell.TabBarForegroundColorProperty, PosColors.Primary);
            shell.SetProperty(MauiControls.Shell.TabBarTitleColorProperty, PosColors.Primary);
            shell.SetProperty(MauiControls.Shell.TabBarUnselectedColorProperty, PosColors.TextMuted);
            shell.SetProperty(MauiControls.Shell.BackgroundColorProperty, PosColors.Surface);
            shell.SetProperty(MauiControls.Shell.TitleColorProperty, PosColors.TextPrimary);
            shell.SetProperty(MauiControls.Shell.ForegroundColorProperty, PosColors.TextPrimary);

            var tabBar = TabBar();
            foreach (var tabItem in mobileTabs)
            {
                var key = tabItem.Key;
                tabBar.AddChildren(
                    Tab(
                        ShellContent(tabItem.Label)
                            .Route(key)
                            .RenderContent(() => CreateModulePage(key))
                    )
                    .Title(tabItem.Label)
                    .Icon(tabItem.Icon)
                );
            }
            shell.AddChildren(tabBar);
        }
        else
        {
            var navItems = BuildNavItems(user);
            _session.Value.PrimaryRoutes = navItems.Select(n => n.Key).ToHashSet(StringComparer.Ordinal);
            var iconByKey = navItems.ToDictionary(n => n.Key, n => n.Icon);
            var groupByKey = navItems.ToDictionary(n => n.Key, n => n.Group);
            var iconByTitle = navItems.ToDictionary(n => n.Label, n => n.Icon, StringComparer.Ordinal);
            var groupByTitle = navItems.ToDictionary(n => n.Label, n => n.Group, StringComparer.Ordinal);
            var flyoutBehavior = sidebarCollapsed ? FlyoutBehavior.Flyout : FlyoutBehavior.Locked;

            shell
                .FlyoutBackgroundColor(PosColors.DarkNav)
                .FlyoutBehavior(flyoutBehavior)
                .FlyoutWidth(sidebarCollapsed ? 78 : 242)
                .FlyoutHeader(RenderFlyoutHeader(user, isCompact, sidebarCollapsed, () =>
                {
                    var next = !sidebarCollapsed;
                    _session.Set(s => s.SidebarCollapsed = next);
                    setSidebarCollapsed(next);
                }))
                .FlyoutFooter(
                    new FlyoutFooterBar()
                        .AccountName(user.Username)
                        .Collapsed(sidebarCollapsed)
                        .OnReconnect(() => _ = _realtime.ConnectAsync())
                        .OnSignOut(() =>
                        {
                            _ = _api.LogoutAsync();
                            _ = _realtime.DisconnectAsync();
                            initialRouteApplied.Current = false;
                            _session.Set(s => s.User = null);
                            setUser(null);
                        })
                )
                .ItemTemplate(item => RenderFlyoutRow(item, iconByKey, groupByKey, iconByTitle, groupByTitle, sidebarCollapsed))
                .OnLoaded((sender, _args) =>
                {
                    if (sender is MauiControls.Shell nativeShell)
                    {
                        ConfigureDesktopMenuBar(
                            nativeShell, _api, _realtime, user, isCompact, sidebarCollapsed,
                            () =>
                            {
                                var next = !sidebarCollapsed;
                                _session.Set(s => s.SidebarCollapsed = next);
                                setSidebarCollapsed(next);
                            },
                            key => _ = PosNavigation.GoToModuleAsync(nativeShell, _session, key),
                            () =>
                            {
                                initialRouteApplied.Current = false;
                                _session.Set(s => s.User = null);
                                setUser(null);
                            }
                        );

                        if (!initialRouteApplied.Current)
                        {
                            initialRouteApplied.Current = true;
                            var startRoute = user.HasPolicy(PosPolicies.MakeSales) ? "pos" : "overview";
                            if (startRoute != navItems[0].Key)
                            {
                                MainThread.BeginInvokeOnMainThread(() => _ = NavigateShellAsync(nativeShell, startRoute));
                            }
                        }
                    }
                });

            foreach (var item in navItems)
            {
                var key = item.Key;
                shell.AddChildren(
                    FlyoutItem(
                        ShellContent(item.Label)
                            .Route(key)
                            .RenderContent(() => CreateModulePage(key))
                    )
                    .Title(item.Label)
                    .FlyoutDisplayOptions(FlyoutDisplayOptions.AsSingleItem)
                );
            }
        }

        return shell;
    }

    private static VisualNode CreateModulePage(string key) => key switch
    {
        "overview" => new DashboardPage(),
        "pos" => new PosPage(),
        "catalog" => new CatalogPage(),
        "receiving" => new ReceivingPage(),
        "stockops" => new StockOperationsPage(),
        "finance" => new FinancePage(),
        "parties" => new PartiesPage(),
        "reports" => new ReportsPage(),
        "admin" => new AdminPage(),
        "more" => new MoreMenuPage(),
        _ => new AccountPage()
    };

    private static async Task NavigateShellAsync(MauiControls.Shell shell, string route)
    {
        try
        {
            await shell.GoToAsync($"//{route}", animate: false);
        }
        catch
        {
            // Ignore navigation race during sign-out or startup transitions.
        }
    }

    private static List<NavItem> BuildMobileTabs(AuthUserResponse user)
    {
        var tabs = new List<NavItem>();

        if (user.HasPolicy(PosPolicies.MakeSales))
            tabs.Add(new("pos", "POS", "nav_pos.png", "Operations"));

        tabs.Add(new("overview", "Overview", "nav_overview.png", "Operations"));
        tabs.Add(new("catalog", "Catalog", "nav_catalog.png", "Inventory"));

        if (tabs.Count < 4 &&
            (user.HasPolicy(PosPolicies.ManageDrawer) || user.HasPolicy(PosPolicies.ManageCashTransfers)
            || user.HasPolicy(PosPolicies.ViewFinancialReports) || user.HasPolicy(PosPolicies.RecordExpense)
            || user.HasPolicy(PosPolicies.ManageDebtAndBanking) || user.HasPolicy(PosPolicies.ManagePayroll)
            || user.HasPolicy(PosPolicies.ManagePaymentClearing)))
        {
            tabs.Add(new("finance", "Finance", "nav_finance.png", "Finance"));
        }

        tabs.Add(new("more", "More", "nav_more.png", "Management"));
        return tabs;
    }

    private static VisualNode RenderFlyoutHeader(
        AuthUserResponse user,
        bool isCompact,
        bool collapsed,
        Action onToggleSidebar) =>
        Border(
            Grid("Auto", "*,Auto",
                !collapsed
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
                    : (VisualNode)Label("JAS")
                        .FontSize(14)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(Colors.White)
                        .VCenter()
                        .GridColumn(0),

                !isCompact
                    ? Border(
                        Label(collapsed ? "›" : "‹")
                            .FontSize(15)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(Color.FromArgb("#CBD5E1"))
                            .HCenter()
                            .VCenter()
                      )
                      .StrokeShape(new RoundRectangle().CornerRadius(8))
                      .BackgroundColor(PosColors.DarkNavActive)
                      .HeightRequest(28)
                      .WidthRequest(28)
                      .OnClickableTap(onToggleSidebar)
                      .GridColumn(1)
                    : (VisualNode)BoxView().WidthRequest(0).GridColumn(1)
            ).Padding(14, 18, 12, 12)
        ).BackgroundColor(PosColors.DarkNav);

    private static VisualNode RenderFlyoutRow(
        MauiControls.BaseShellItem item,
        IReadOnlyDictionary<string, string> iconByKey,
        IReadOnlyDictionary<string, string> groupByKey,
        IReadOnlyDictionary<string, string> iconByTitle,
        IReadOnlyDictionary<string, string> groupByTitle,
        bool collapsed)
    {
        var route = item switch
        {
            MauiControls.ShellItem si => si.CurrentItem?.CurrentItem?.Route
                ?? si.Items.FirstOrDefault()?.Items.FirstOrDefault()?.Route
                ?? item.Route
                ?? "",
            _ => item.Route ?? ""
        };
        var title = item.Title ?? "";
        var icon = iconByKey.TryGetValue(route, out var ic) ? ic : (iconByTitle.TryGetValue(title, out var ic2) ? ic2 : "•");
        var group = groupByKey.TryGetValue(route, out var grp) ? grp : (groupByTitle.TryGetValue(title, out var grp2) ? grp2 : "");

        return new FlyoutRowItem()
            .Item(item)
            .Icon(icon)
            .Group(group)
            .Collapsed(collapsed);
    }

    private static void ConfigureDesktopMenuBar(
        MauiControls.Page hostPage,
        PosApiClient api,
        PosRealtimeClient realtime,
        AuthUserResponse? user,
        bool isCompact,
        bool sidebarCollapsed,
        Action onToggleSidebar,
        Action<string> onNavigateRoute,
        Action onSignedOut)
    {
        if (isCompact) return;
        var sig = $"{user?.Username}|{isCompact}|{sidebarCollapsed}|{PosColors.IsDark}|{user?.HasPolicy(PosPolicies.MakeSales)}";
        if (s_menuSignatures.TryGetValue(hostPage, out var prevSig) && string.Equals(prevSig, sig, StringComparison.Ordinal))
        {
            return;
        }
        s_menuSignatures.Remove(hostPage);
        s_menuSignatures.Add(hostPage, sig);
        hostPage.MenuBarItems.Clear();

        var fileMenu = new MauiControls.MenuBarItem { Text = "File" };
        if (user is not null && user.HasPolicy(PosPolicies.MakeSales))
        {
            var newSale = new MauiControls.MenuFlyoutItem { Text = "Open POS Register" };
            newSale.Clicked += (_, _) => onNavigateRoute("pos");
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
        hostPage.MenuBarItems.Add(fileMenu);

        if (user is not null)
        {
            var navMenu = new MauiControls.MenuBarItem { Text = "Navigate" };
            foreach (var item in BuildNavItems(user))
            {
                var cap = item;
                var mi = new MauiControls.MenuFlyoutItem { Text = cap.Label };
                mi.Clicked += (_, _) => onNavigateRoute(cap.Key);
                navMenu.Add(mi);
            }
            hostPage.MenuBarItems.Add(navMenu);

            if (user.HasPolicy(PosPolicies.MakeSales))
            {
                var posMenu = new MauiControls.MenuBarItem { Text = "POS" };
                var searchMi = new MauiControls.MenuFlyoutItem { Text = "Focus Search / Barcode" };
                searchMi.Clicked += (_, _) => { onNavigateRoute("pos"); KeyboardShortcutHelper.Trigger(PosShortcutAction.FocusSearch); };
                var custMi = new MauiControls.MenuFlyoutItem { Text = "Select Customer" };
                custMi.Clicked += (_, _) => { onNavigateRoute("pos"); KeyboardShortcutHelper.Trigger(PosShortcutAction.CustomerPicker); };
                var holdMi = new MauiControls.MenuFlyoutItem { Text = "Hold Current Bill" };
                holdMi.Clicked += (_, _) => { onNavigateRoute("pos"); KeyboardShortcutHelper.Trigger(PosShortcutAction.HoldBill); };
                var payMi = new MauiControls.MenuFlyoutItem { Text = "Complete Sale" };
                payMi.Clicked += (_, _) => { onNavigateRoute("pos"); KeyboardShortcutHelper.Trigger(PosShortcutAction.CompleteSale); };
                posMenu.Add(searchMi);
                posMenu.Add(custMi);
                posMenu.Add(holdMi);
                posMenu.Add(new MauiControls.MenuFlyoutSeparator());
                posMenu.Add(payMi);
                hostPage.MenuBarItems.Add(posMenu);
            }
        }

        var viewMenu = new MauiControls.MenuBarItem { Text = "View" };
        var themeMi = new MauiControls.MenuFlyoutItem { Text = PosColors.IsDark ? "Switch to Light Theme" : "Switch to Dark Theme" };
        themeMi.Clicked += (_, _) => PosColors.ToggleTheme();
        var sideMi = new MauiControls.MenuFlyoutItem { Text = sidebarCollapsed ? "Expand Sidebar" : "Collapse Sidebar" };
        sideMi.Clicked += (_, _) => onToggleSidebar();
        viewMenu.Add(themeMi);
        viewMenu.Add(sideMi);
        hostPage.MenuBarItems.Add(viewMenu);
    }

    private static async Task RestoreSessionAsync(
        PosApiClient api,
        PosRealtimeClient realtime,
        IParameter<PosAppSession> session,
        Action<AuthUserResponse?> setUser,
        Action<bool> setCheckingSession,
        CancellationToken ct)
    {
        try
        {
            var current = await api.TryGetMeAsync(ct);
            session.Set(s => s.User = current);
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
