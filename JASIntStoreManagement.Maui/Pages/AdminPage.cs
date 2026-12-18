using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class AdminPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Param] private readonly IParameter<PosAppSession> _session;

    [Prop] private AuthUserResponse? _user;
    [Prop] private string _initialTab = "servicing";
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading admin…"), "Servicing & Admin", _isCompact);
        }

        var api = _api;
        var isCompact = _isCompact || _session.Value.IsCompact;
        var currency = user.CurrencyCode;
        var isAdmin = user.HasPolicy(PosPolicies.ManageUsers);

        var (tab, setTab) = UseState(string.IsNullOrWhiteSpace(_initialTab) ? "servicing" : _initialTab);
        var (servicing, setServicing) = UseState<MobileServicingPageData?>(null);
        var (settings, setSettings) = UseState<AppCustomizationSettings?>(null);
        var (usersPage, setUsersPage) = UseState<PagedResult<UserListItem>?>(null);
        var (roleMatrix, setRoleMatrix) = UseState<IReadOnlyList<RolePermissionMatrixRow>>([]);
        var (calendar, setCalendar) = UseState<TradingCalendarPageData?>(null);
        var (auditPage, setAuditPage) = UseState<PagedResult<AuditLogRow>?>(null);

        // Servicing input (with DatePicker & Commission)
        var (srvDate, setSrvDate) = UseState(DateOnly.FromDateTime(DateTime.Today));
        var (techId, setTechId) = UseState(0);
        var (srvLocId, setSrvLocId) = UseState(0);
        var (srvTotal, setSrvTotal) = UseState("");
        var (srvCost, setSrvCost) = UseState("");
        var (srvComm, setSrvComm) = UseState("50");
        var (srvNotes, setSrvNotes) = UseState("");
        var (newTechName, setNewTechName) = UseState("");

        // Full Settings input
        var (storeName, setStoreName) = UseState(user.StoreName);
        var (storeSubtitle, setStoreSubtitle) = UseState("");
        var (storeAddr, setStoreAddr) = UseState("");
        var (storeCity, setStoreCity) = UseState("");
        var (storePhone, setStorePhone) = UseState("");
        var (storeEmail, setStoreEmail) = UseState("");
        var (storeWebsite, setStoreWebsite) = UseState("");
        var (footerText, setFooterText) = UseState("");
        var (currencyCode, setCurrencyCode) = UseState(user.CurrencyCode);
        var (delivCharge, setDelivCharge) = UseState("0");
        var (deliveryOn, setDeliveryOn) = UseState(true);
        var (showPayBreakdown, setShowPayBreakdown) = UseState(true);

        // User form + Edit user modal
        var (newUsername, setNewUsername) = UseState("");
        var (newUserPass, setNewUserPass) = UseState("");
        var (newUserRole, setNewUserRole) = UseState("SalesAssociate");
        var (adminLocations, setAdminLocations) = UseState<IReadOnlyList<Lookup>>([]);
        var (editingUser, setEditingUser) = UseState<UserListItem?>(null);
        var (editUserRole, setEditUserRole) = UseState("SalesAssociate");
        var (editUserPass, setEditUserPass) = UseState("");
        var (editUserLocId, setEditUserLocId) = UseState<int?>(null);
        var (editUserMustChange, setEditUserMustChange) = UseState(false);

        // Date Corrections
        var (dcType, setDcType) = UseState("sale");
        var (dcSearch, setDcSearch) = UseState("");
        var (dcFrom, setDcFrom) = UseState<DateOnly?>(null);
        var (dcTo, setDcTo) = UseState<DateOnly?>(null);
        var (dcItems, setDcItems) = UseState<IReadOnlyList<DateCorrectionCandidate>>([]);
        var (dcSelectedIds, setDcSelectedIds) = UseState<HashSet<int>>([]);
        var (dcNewDate, setDcNewDate) = UseState(DateOnly.FromDateTime(DateTime.Today));
        var (dcNewTime, setDcNewTime) = UseState("12:00");
        var (dcReason, setDcReason) = UseState("");

        // Calendar form
        var (calYear, setCalYear) = UseState(DateTime.Today.Year);
        var (closedDate, setClosedDate) = UseState(DateOnly.FromDateTime(DateTime.Today));
        var (closedReason, setClosedReason) = UseState("");

        // Audit filters
        var (auditSearch, setAuditSearch) = UseState("");
        var (auditType, setAuditType) = UseState<string?>(null);
        var (auditPageNum, setAuditPageNum) = UseState(1);

        var (loading, setLoading) = UseState(true);
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        UseEffect(() =>
        {
            if (!string.IsNullOrWhiteSpace(_session.Value.PendingAdminTab))
            {
                var next = _session.Value.PendingAdminTab!;
                _session.Value.PendingAdminTab = null;
                setTab(next);
            }
        }, _session.Value.PendingAdminTab);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadAdminTabAsync(
                api, tab, isAdmin, srvDate, calYear, auditType, auditSearch, auditPageNum, dcType, dcSearch, dcFrom, dcTo,
                setServicing, setSettings, setUsersPage, setRoleMatrix, setAdminLocations, setCalendar, setAuditPage, setDcItems,
                setTechId, setSrvLocId, setStoreName, setStoreSubtitle, setStoreAddr, setStoreCity,
                setStorePhone, setStoreEmail, setStoreWebsite, setFooterText, setCurrencyCode, setDelivCharge,
                setDeliveryOn, setShowPayBreakdown, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, tab, srvDate, calYear, auditType, auditSearch, auditPageNum, dcType, dcSearch, dcFrom, dcTo, tick);

        var padH = isCompact ? 14 : 20;

        var root = Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Servicing & Administration").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Mobile servicing workbench, branding & receipt settings, users/permissions, calendar & audit trail.")
                            .FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    PosUi.SecondaryButton("Refresh", () => setTick(tick + 1), !loading).GridColumn(1)
                ),
                ScrollView(
                    HStack(
                        user.HasPolicy(PosPolicies.ManageServicing) ? PosUi.ChipButton("Servicing", tab == "servicing", () => setTab("servicing")) : BoxView().WidthRequest(0),
                        isAdmin ? PosUi.ChipButton("Store Settings", tab == "settings", () => setTab("settings")) : BoxView().WidthRequest(0),
                        isAdmin ? PosUi.ChipButton("Users & Roles", tab == "users", () => setTab("users")) : BoxView().WidthRequest(0),
                        isAdmin ? PosUi.ChipButton("Date Corrections", tab == "dates", () => setTab("dates")) : BoxView().WidthRequest(0),
                        isAdmin ? PosUi.ChipButton("Trading Calendar", tab == "calendar", () => setTab("calendar")) : BoxView().WidthRequest(0),
                        isAdmin ? PosUi.ChipButton("Audit Trail", tab == "audit", () => setTab("audit")) : BoxView().WidthRequest(0)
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
                    ? PosUi.LoadingBox("Loading module…")
                    : tab switch
                    {
                        "settings" => RenderSettings(
                            storeName, storeSubtitle, storeAddr, storeCity, storePhone, storeEmail, storeWebsite, footerText,
                            currencyCode, delivCharge, deliveryOn, showPayBreakdown, busy,
                            setStoreName, setStoreSubtitle, setStoreAddr, setStoreCity, setStorePhone, setStoreEmail, setStoreWebsite, setFooterText,
                            setCurrencyCode, setDelivCharge, () => setDeliveryOn(!deliveryOn), () => setShowPayBreakdown(!showPayBreakdown),
                            () => _ = SaveSettingsAsync(api, settings, storeName, storeSubtitle, storeAddr, storeCity, storePhone, storeEmail, storeWebsite, footerText, currencyCode, delivCharge, deliveryOn, showPayBreakdown, setBusy, setError, setNotice, setTick, tick),
                            () => _ = ResetSettingsAsync(api, setBusy, setError, setNotice, setTick, tick)),
                        "users" => RenderUsers(
                            usersPage, roleMatrix, adminLocations, newUsername, newUserPass, newUserRole,
                            editingUser, editUserRole, editUserPass, editUserLocId, editUserMustChange, busy,
                            setNewUsername, setNewUserPass, setNewUserRole,
                            u =>
                            {
                                setEditingUser(u);
                                setEditUserRole(u.Roles.FirstOrDefault() ?? "SalesAssociate");
                                setEditUserPass("");
                                setEditUserLocId(u.CashLocationId);
                                setEditUserMustChange(u.MustChangePassword);
                            },
                            () => setEditingUser(null),
                            setEditUserRole, setEditUserPass, setEditUserLocId, setEditUserMustChange,
                            () => _ = CreateUserAsync(api, newUsername, newUserPass, newUserRole, setBusy, setError, setNotice, setNewUsername, setNewUserPass, setTick, tick),
                            () => _ = UpdateUserAsync(api, editingUser, editUserRole, editUserPass, editUserLocId, editUserMustChange, setBusy, setError, setNotice, setEditingUser, setEditUserPass, setTick, tick),
                            (policy, role) => _ = ToggleRolePermissionAsync(api, roleMatrix, policy, role, setRoleMatrix, setError, setNotice)),
                        "dates" => RenderDateCorrections(
                            dcItems, dcType, dcSearch, dcFrom, dcTo, dcSelectedIds, dcNewDate, dcNewTime, dcReason, busy, currency,
                            t => { setDcType(t); setDcSelectedIds([]); }, setDcSearch, setDcFrom, setDcTo,
                            id =>
                            {
                                var next = new HashSet<int>(dcSelectedIds);
                                if (!next.Add(id)) next.Remove(id);
                                setDcSelectedIds(next);
                            },
                            () => setDcSelectedIds(dcItems.Select(x => x.Id).ToHashSet()),
                            () => setDcSelectedIds([]),
                            setDcNewDate, setDcNewTime, setDcReason,
                            () => _ = ApplyDateCorrectionAsync(api, dcType, dcSelectedIds, dcNewDate, dcNewTime, dcReason, setBusy, setError, setNotice, setDcReason, setDcSelectedIds, setTick, tick)),
                        "calendar" => RenderCalendar(
                            calendar, calYear, closedDate, closedReason, busy,
                            setCalYear, setClosedDate, setClosedReason,
                            () => _ = MarkDateClosedAsync(api, closedDate, closedReason, setBusy, setError, setNotice, setClosedReason, setTick, tick),
                            id => _ = RemoveClosureAsync(api, id, setError, setNotice, setTick, tick)),
                        "audit" => RenderAudit(auditPage, auditType, auditSearch, auditPageNum, isCompact,
                            t => { setAuditType(t); setAuditPageNum(1); },
                            s => { setAuditSearch(s); setAuditPageNum(1); },
                            setAuditPageNum),
                        _ => RenderServicing(
                            servicing, srvDate, techId, srvLocId, srvTotal, srvCost, srvComm, srvNotes, newTechName, busy, currency,
                            setSrvDate, t => { setTechId(t.Id); setSrvComm(t.DefaultCommissionRate.ToString("0.##", CultureInfo.InvariantCulture)); },
                            setSrvLocId, setSrvTotal, setSrvCost, setSrvComm, setSrvNotes, setNewTechName,
                            () => _ = AddTechnicianAsync(api, newTechName, setBusy, setError, setNotice, setNewTechName, setTick, tick),
                            () => _ = SaveServicingAsync(api, srvDate, srvLocId, techId, srvTotal, srvCost, srvComm, srvNotes, setBusy, setError, setNotice, setSrvTotal, setSrvCost, setSrvNotes, setTick, tick),
                            () => _ = DepositProfitAsync(api, servicing, setBusy, setError, setNotice, setTick, tick),
                            id => _ = VoidServicingAsync(api, id, setBusy, setError, setNotice, setTick, tick))
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14)
        );

        return PosUi.HostPage(root, "Servicing & Admin", isCompact);
    }

    private static VisualNode RenderServicing(
        MobileServicingPageData? s, DateOnly date, int techId, int locId, string total, string cost, string comm, string notes, string newTechName, bool busy, string currency,
        Action<DateOnly> setDate, Action<TechnicianDto> onPickTech, Action<int> setLocId,
        Action<string> setTotal, Action<string> setCost, Action<string> setComm, Action<string> setNotes, Action<string> setNewTech,
        Action onAddTech, Action onSaveEntry, Action onDeposit, Action<int> onVoidEntry)
    {
        if (s is null) return PosUi.EmptyCard("Servicing unavailable", "Tap Refresh to try again.");
        var techChips = new MauiReactor.HStack().Spacing(6);
        foreach (var t in s.Technicians)
        {
            var cap = t;
            techChips.Add(PosUi.ChipButton($"{cap.Name} ({cap.DefaultCommissionRate:0}%)", techId == cap.Id, () => onPickTech(cap)));
        }
        var locChips = new MauiReactor.HStack().Spacing(6);
        foreach (var l in s.Locations)
        {
            var cap = l;
            locChips.Add(PosUi.ChipButton(cap.Name, locId == cap.Id, () => setLocId(cap.Id)));
        }

        var stack = new MauiReactor.VStack
        {
            PosUi.DatePickerField("Servicing Date", date, setDate),
            new MauiReactor.Grid
            {
                PosUi.KpiCard("Servicing Total", PosFormat.Money(s.Summary.TotalServicingAmount, currency), $"Shop Profit: {PosFormat.Money(s.Summary.TotalShopProfit, currency)}", null, PosColors.Primary, PosColors.PrimarySoft).GridColumn(0).Margin(0, 0, 6, 0),
                PosUi.KpiCard("Undeposited Shop Profit", PosFormat.Money(s.Summary.UndepositedShopProfit, currency), "Ready to deposit to drawer", null, PosColors.Success, PosColors.SuccessSoft).GridColumn(1).Margin(6, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),

            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    PosUi.InputField("New Technician", newTechName, setNewTech, "Technician name").GridColumn(0),
                    PosUi.SecondaryButton("+ Add Tech", onAddTech, !busy).VEnd().GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.ScrollView(locChips).Orientation(ScrollOrientation.Horizontal),
                new MauiReactor.ScrollView(techChips).Orientation(ScrollOrientation.Horizontal),
                new MauiReactor.Grid
                {
                    PosUi.InputField($"Service Charge ({currency})", total, setTotal, "0.00", keyboard: Keyboard.Numeric).GridColumn(0),
                    PosUi.InputField($"Parts Cost ({currency})", cost, setCost, "0.00", keyboard: Keyboard.Numeric).GridColumn(1).Margin(6, 0, 6, 0),
                    PosUi.InputField("Tech %", comm, setComm, "50", keyboard: Keyboard.Numeric).GridColumn(2)
                }.Rows("Auto").Columns("1*,1*,0.7*"),
                PosUi.InputField("Job Notes / Device", notes, setNotes, "Screen / battery / IC repair"),
                new MauiReactor.HStack
                {
                    PosUi.PrimaryButton(busy ? "Saving…" : "Record Servicing Job", onSaveEntry, !busy && techId > 0),
                    s.Summary.UndepositedShopProfit > 0
                        ? PosUi.PrimaryButton("Deposit Profit to Drawer", onDeposit, !busy, PosColors.Success)
                        : (VisualNode)new MauiReactor.BoxView().WidthRequest(0)
                }.Spacing(8)
            }.Spacing(8))
        }.Spacing(10).AnimateEnter(6, 150);

        foreach (var e in s.Entries)
        {
            var cap = e;
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{cap.TechnicianName} · {cap.LocationName}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Charge {PosFormat.Money(cap.TotalAmount, currency)} · Shop Profit {PosFormat.Money(cap.ShopProfit, currency)} · {cap.Notes}")
                        .FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                new MauiReactor.HStack
                {
                    PosUi.Pill(cap.IsDeposited ? "Deposited" : "Pending", cap.IsDeposited ? PosColors.SuccessSoft : PosColors.WarningSoft, cap.IsDeposited ? PosColors.SuccessText : PosColors.WarningText),
                    !cap.IsDeposited ? PosUi.SecondaryButton("Void", () => onVoidEntry(cap.Id), !busy) : new MauiReactor.BoxView().WidthRequest(0)
                }.Spacing(6).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10))
            .WithContextMenu(new PosContextAction($"Void Entry #{cap.Id}", () => onVoidEntry(cap.Id), Enabled: !cap.IsDeposited)));
        }
        return stack;
    }

    private static VisualNode RenderSettings(
        string name, string subtitle, string addr, string city, string phone, string email, string website, string footer,
        string currency, string delivCharge, bool deliveryOn, bool showPayBreakdown, bool busy,
        Action<string> setName, Action<string> setSubtitle, Action<string> setAddr, Action<string> setCity,
        Action<string> setPhone, Action<string> setEmail, Action<string> setWebsite, Action<string> setFooter,
        Action<string> setCurrency, Action<string> setDelivCharge, Action onToggleDelivery, Action onTogglePayBreakdown,
        Action onSave, Action onReset) =>
        PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label("Store Branding, Bills & POS Behavior").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            new MauiReactor.Grid
            {
                PosUi.InputField("Store Name", name, setName, "JAS International").GridColumn(0),
                PosUi.InputField("Currency Code", currency, setCurrency, "BDT").GridColumn(1).Margin(8, 0, 0, 0)
            }.Rows("Auto").Columns("2*,1*"),
            PosUi.InputField("Subtitle / Tagline", subtitle, setSubtitle, "Retail & Wholesale Store"),
            PosUi.InputField("Address", addr, setAddr, "Shop / street address"),
            new MauiReactor.Grid
            {
                PosUi.InputField("City", city, setCity, "Khulna 9100").GridColumn(0),
                PosUi.InputField("Phone", phone, setPhone, "Phone number").GridColumn(1).Margin(8, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),
            new MauiReactor.Grid
            {
                PosUi.InputField("Email", email, setEmail, "store@example.com").GridColumn(0),
                PosUi.InputField("Website", website, setWebsite, "www.jasinternational.com.bd").GridColumn(1).Margin(8, 0, 0, 0)
            }.Rows("Auto").Columns("*,*"),
            PosUi.InputField("Invoice Footer Note", footer, setFooter, "Thank you for visiting!"),
            PosUi.InputField("Default Delivery Charge", delivCharge, setDelivCharge, "0", keyboard: Keyboard.Numeric),
            new MauiReactor.FlexLayout
            {
                PosUi.ChipButton(deliveryOn ? "Online Delivery / COD: ON" : "Online Delivery / COD: OFF", deliveryOn, onToggleDelivery, PosColors.Success).Margin(0, 0, 8, 8),
                PosUi.ChipButton(showPayBreakdown ? "Show Payment Split on Bill: ON" : "Show Payment Split on Bill: OFF", showPayBreakdown, onTogglePayBreakdown, PosColors.Primary).Margin(0, 0, 8, 8)
            }.Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap),
            new MauiReactor.HStack
            {
                PosUi.PrimaryButton(busy ? "Saving…" : "Save Store Settings", onSave, !busy),
                PosUi.SecondaryButton("Reset to Defaults", onReset, !busy)
            }.Spacing(8)
        }.Spacing(10)).AnimateEnter(6, 150);

    private static VisualNode RenderUsers(
        PagedResult<UserListItem>? u,
        IReadOnlyList<RolePermissionMatrixRow> matrix,
        IReadOnlyList<Lookup> locations,
        string username,
        string pass,
        string role,
        UserListItem? editingUser,
        string editRole,
        string editPass,
        int? editLocId,
        bool editMustChange,
        bool busy,
        Action<string> setUser,
        Action<string> setPass,
        Action<string> setRole,
        Action<UserListItem> onBeginEdit,
        Action onCancelEdit,
        Action<string> setEditRole,
        Action<string> setEditPass,
        Action<int?> setEditLocId,
        Action<bool> setEditMustChange,
        Action onCreate,
        Action onSaveEdit,
        Action<string, string> onToggleGrant)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Create Staff Account").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField("Username", username, setUser, "cashier1"),
                PosUi.InputField("Password", pass, setPass, "At least 8 chars + digit", isPassword: true),
                new MauiReactor.ScrollView(
                    new MauiReactor.HStack
                    {
                        PosUi.ChipButton("Admin", role == "Admin", () => setRole("Admin")),
                        PosUi.ChipButton("InventoryManager", role == "InventoryManager", () => setRole("InventoryManager")),
                        PosUi.ChipButton("SalesAssociate", role == "SalesAssociate", () => setRole("SalesAssociate")),
                        PosUi.ChipButton("Cashier", role == "Cashier", () => setRole("Cashier")),
                        PosUi.ChipButton("InventoryViewer", role == "InventoryViewer", () => setRole("InventoryViewer"))
                    }.Spacing(6)
                ).Orientation(ScrollOrientation.Horizontal),
                PosUi.PrimaryButton(busy ? "Creating…" : "+ Create User", onCreate, !busy)
            }.Spacing(8))
        }.Spacing(10).AnimateEnter(6, 150);

        if (editingUser is not null)
        {
            var locChips = new MauiReactor.HStack { PosUi.ChipButton("Any Branch", editLocId is null, () => setEditLocId(null)) }.Spacing(6);
            foreach (var loc in locations)
            {
                var capLoc = loc;
                locChips.Add(PosUi.ChipButton(capLoc.Name, editLocId == capLoc.Id, () => setEditLocId(capLoc.Id)));
            }

            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label($"Edit User: {editingUser.Username}").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).GridColumn(0),
                    PosUi.SecondaryButton("Cancel", onCancelEdit).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.Label("Role:").FontSize(11).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary),
                new MauiReactor.ScrollView(new MauiReactor.HStack
                {
                    PosUi.ChipButton("Admin", editRole == "Admin", () => setEditRole("Admin")),
                    PosUi.ChipButton("InventoryManager", editRole == "InventoryManager", () => setEditRole("InventoryManager")),
                    PosUi.ChipButton("SalesAssociate", editRole == "SalesAssociate", () => setEditRole("SalesAssociate")),
                    PosUi.ChipButton("Cashier", editRole == "Cashier", () => setEditRole("Cashier")),
                    PosUi.ChipButton("InventoryViewer", editRole == "InventoryViewer", () => setEditRole("InventoryViewer"))
                }.Spacing(6)).Orientation(ScrollOrientation.Horizontal),
                new MauiReactor.Label("Default Cash Drawer / Branch:").FontSize(11).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextSecondary),
                new MauiReactor.ScrollView(locChips).Orientation(ScrollOrientation.Horizontal),
                PosUi.InputField("New Password (optional reset)", editPass, setEditPass, "Leave blank to keep unchanged", isPassword: true),
                PosUi.ChipButton(editMustChange ? "✓ Force password change on next login" : "Allow existing password", editMustChange, () => setEditMustChange(!editMustChange)),
                PosUi.PrimaryButton(busy ? "Updating…" : "Save User Changes", onSaveEdit, !busy)
            }.Spacing(8), background: PosColors.PrimarySoft, stroke: PosColors.PrimaryBorder));
        }

        if (u is not null)
        {
            foreach (var row in u.Items)
            {
                var capRow = row;
                stack.Add(PosUi.ClickableCard(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label(capRow.Username).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Roles: {string.Join(", ", capRow.Roles)} · Branch: {capRow.CashLocationName ?? "Any"} · Tap to edit").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill($"Edit #{capRow.Id}", PosColors.SurfaceMuted, PosColors.Primary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), () => onBeginEdit(capRow), padding: new Thickness(10)));
            }
        }

        if (matrix.Count > 0)
        {
            stack.Add(new MauiReactor.Label("Role Permission Matrix").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary));
            foreach (var perm in matrix)
            {
                var cap = perm;
                stack.Add(PosUi.Card(new MauiReactor.VStack
                {
                    new MauiReactor.Label(cap.Title).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label(cap.Description).FontSize(11).TextColor(PosColors.TextSecondary),
                    new MauiReactor.HStack
                    {
                        PosUi.ChipButton("Cashier", cap.CashierGranted, () => onToggleGrant(cap.PolicyName, "Cashier"), PosColors.Success),
                        PosUi.ChipButton("SalesAssociate", cap.SalesAssociateGranted, () => onToggleGrant(cap.PolicyName, "SalesAssociate"), PosColors.Primary),
                        PosUi.ChipButton("InventoryViewer", cap.InventoryViewerGranted, () => onToggleGrant(cap.PolicyName, "InventoryViewer"), PosColors.Info)
                    }.Spacing(6)
                }.Spacing(6), padding: new Thickness(10)));
            }
        }
        return stack;
    }

    private static VisualNode RenderDateCorrections(
        IReadOnlyList<DateCorrectionCandidate> items,
        string type,
        string query,
        DateOnly? from,
        DateOnly? to,
        HashSet<int> selectedIds,
        DateOnly newDate,
        string newTime,
        string reason,
        bool busy,
        string currency,
        Action<string> setType,
        Action<string> setQuery,
        Action<DateOnly?> setFrom,
        Action<DateOnly?> setTo,
        Action<int> onToggle,
        Action onSelectAll,
        Action onClearAll,
        Action<DateOnly> setNewDate,
        Action<string> setNewTime,
        Action<string> setReason,
        Action onApply)
    {
        (string Key, string Label)[] types =
        [
            ("sale", "Sales"), ("expense", "Expenses"), ("payment", "Customer Pay"),
            ("supplier-payment", "Supplier Pay"), ("purchase", "Receiving"), ("debt", "Debts"),
            ("payroll", "Payroll"), ("stock-transfer", "Stock Xfer"), ("cash-transfer", "Cash Xfer"), ("servicing", "Servicing")
        ];
        var typeRow = new MauiReactor.HStack().Spacing(6);
        foreach (var (tKey, tLabel) in types)
        {
            var cap = tKey;
            typeRow.Add(PosUi.ChipButton(tLabel, type == cap, () => setType(cap)));
        }

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(typeRow).Orientation(ScrollOrientation.Horizontal),
            PosUi.SearchInput(query, setQuery, "Search receipt #, ID, party, note…"),
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label($"Apply New Timestamp ({selectedIds.Count} selected)").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                new MauiReactor.HStack
                {
                    PosUi.SecondaryButton("Select All Shown", onSelectAll, items.Count > 0),
                    PosUi.SecondaryButton("Clear Selection", onClearAll, selectedIds.Count > 0)
                }.Spacing(8),
                PosUi.DatePickerField("New Transaction Date", newDate, setNewDate),
                PosUi.InputField("New Time (HH:mm)", newTime, setNewTime, "14:30"),
                PosUi.InputField("Audit Reason", reason, setReason, "e.g. Backdated outage recovery"),
                PosUi.PrimaryButton(busy ? "Updating…" : $"Update {selectedIds.Count} Record(s)", onApply, selectedIds.Count > 0 && !busy && !string.IsNullOrWhiteSpace(reason))
            }.Spacing(8))
        }.Spacing(8).AnimateEnter(6, 150);

        foreach (var c in items)
        {
            var cap = c;
            var sel = selectedIds.Contains(cap.Id);
            stack.Add(PosUi.ClickableCard(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(cap.DisplayTitle).FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Current: {cap.CurrentTimestamp.ToLocalTime():yyyy-MM-dd HH:mm} · {PosFormat.Money(cap.Amount, currency)} · {cap.Details ?? ""}").FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(sel ? "Selected" : $"#{cap.Id}", sel ? PosColors.Primary : PosColors.SurfaceMuted, sel ? Colors.White : PosColors.TextSecondary).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), () => onToggle(cap.Id), padding: new Thickness(10), background: sel ? PosColors.PrimarySoft : PosColors.Surface));
        }
        return stack;
    }

    private static VisualNode RenderCalendar(
        TradingCalendarPageData? cal, int year, DateOnly closedDate, string reason, bool busy,
        Action<int> setYear, Action<DateOnly> setDate, Action<string> setReason,
        Action onMarkDate, Action<int> onRemove)
    {
        var stack = new MauiReactor.VStack
        {
            new MauiReactor.HStack
            {
                PosUi.ChipButton($"{DateTime.Today.Year - 1}", year == DateTime.Today.Year - 1, () => setYear(DateTime.Today.Year - 1)),
                PosUi.ChipButton($"{DateTime.Today.Year}", year == DateTime.Today.Year, () => setYear(DateTime.Today.Year)),
                PosUi.ChipButton($"{DateTime.Today.Year + 1}", year == DateTime.Today.Year + 1, () => setYear(DateTime.Today.Year + 1))
            }.Spacing(6),
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Mark Non-Trading / Holiday Date").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.DatePickerField("Closed Date", closedDate, setDate),
                PosUi.InputField("Reason", reason, setReason, "e.g. Eid Holiday / Weekly Off"),
                PosUi.PrimaryButton(busy ? "Marking…" : "Mark Date Closed (Store-wide)", onMarkDate, !busy, PosColors.Warning)
            }.Spacing(8))
        }.Spacing(8).AnimateEnter(6, 150);

        if (cal is not null)
        {
            foreach (var c in cal.Closures)
            {
                var cap = c;
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label($"{cap.Date:yyyy-MM-dd} · {cap.LocationName}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"{cap.Reason} · By {cap.MarkedBy}").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.SecondaryButton("Remove", () => onRemove(cap.Id)).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
        }
        return stack;
    }

    private static VisualNode RenderAudit(
        PagedResult<AuditLogRow>? audit, string? recordType, string search, int page, bool isCompact,
        Action<string?> setType, Action<string> setSearch, Action<int> setPage)
    {
        var types = new[] { ((string?)null, "All"), ("sale", "Sales"), ("purchase", "Receiving"), ("expense", "Expenses"), ("cash_count", "Cash Counts"), ("product", "Products") };
        var filterRow = new MauiReactor.HStack().Spacing(6);
        foreach (var (tKey, tLabel) in types)
        {
            var cap = tKey;
            filterRow.Add(PosUi.ChipButton(tLabel, recordType == cap, () => setType(cap)));
        }

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(filterRow).Orientation(ScrollOrientation.Horizontal),
            PosUi.SearchInput(search, setSearch, "Search actor, reason, or ID…")
        }.Spacing(8).AnimateEnter(6, 150);

        if (audit is null || audit.Items.Count == 0)
        {
            stack.Add(PosUi.EmptyCard("No audit events", "Changes and approvals matching your filter appear here."));
            return stack;
        }
        foreach (var row in audit.Items)
        {
            stack.Add(PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label($"{row.RecordType} #{row.RecordId} · {row.Action}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).GridColumn(0),
                    PosUi.Pill(row.CreatedBy, PosColors.SurfaceMuted, PosColors.TextSecondary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"),
                new MauiReactor.Label($"{row.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm} · {row.Reason}").FontSize(12).TextColor(PosColors.TextSecondary)
            }.Spacing(4), padding: new Thickness(10)));
        }
        stack.Add(PosUi.PaginationBar(page, audit.Pagination.Size, audit.Pagination.Total, setPage, isCompact: isCompact));
        return stack;
    }

    private static async Task LoadAdminTabAsync(
        PosApiClient api, string tab, bool isAdmin, DateOnly srvDate, int calYear, string? auditType, string auditSearch, int auditPageNum,
        string dcType, string dcSearch, DateOnly? dcFrom, DateOnly? dcTo,
        Action<MobileServicingPageData?> setServicing, Action<AppCustomizationSettings?> setSettings,
        Action<PagedResult<UserListItem>?> setUsers, Action<IReadOnlyList<RolePermissionMatrixRow>> setMatrix, Action<IReadOnlyList<Lookup>> setAdminLocs,
        Action<TradingCalendarPageData?> setCal, Action<PagedResult<AuditLogRow>?> setAudit, Action<IReadOnlyList<DateCorrectionCandidate>> setDcItems,
        Action<int> setTechId, Action<int> setSrvLocId,
        Action<string> setName, Action<string> setSub, Action<string> setAddr, Action<string> setCity,
        Action<string> setPhone, Action<string> setEmail, Action<string> setWebsite, Action<string> setFooter,
        Action<string> setCur, Action<string> setDelivCharge, Action<bool> setDeliv, Action<bool> setPaySplit,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            if (tab == "settings" && isAdmin)
            {
                var st = await api.GetStoreSettingsAsync(ct).ConfigureAwait(false);
                setSettings(st);
                setName(st.StoreName); setSub(st.StoreSubtitle); setAddr(st.StoreAddress); setCity(st.StoreCity);
                setPhone(st.StorePhone); setEmail(st.StoreEmail); setWebsite(st.StoreWebsite); setFooter(st.InvoiceFooter);
                setCur(st.CurrencyCode); setDelivCharge(st.DefaultDeliveryCharge.ToString("0.##", CultureInfo.InvariantCulture));
                setDeliv(st.OnlineDeliveryEnabled); setPaySplit(st.ShowPaymentBreakdownOnBill);
            }
            else if (tab == "users" && isAdmin)
            {
                var uTask = api.GetAdminUsersAsync(1, 50, ct);
                var mTask = api.GetRolePermissionsAsync(ct);
                var lTask = api.GetLocationsAsync(ct);
                await Task.WhenAll(uTask, mTask, lTask).ConfigureAwait(false);
                setUsers(uTask.Result);
                setMatrix(mTask.Result);
                setAdminLocs(lTask.Result.Locations);
            }
            else if (tab == "dates" && isAdmin)
            {
                if (!string.IsNullOrWhiteSpace(dcSearch)) await Task.Delay(180, ct).ConfigureAwait(false);
                setDcItems(await api.SearchDateCorrectionsAsync(dcType, dcSearch, dcFrom, dcTo, ct).ConfigureAwait(false));
            }
            else if (tab == "calendar" && isAdmin)
            {
                setCal(await api.GetTradingCalendarAsync(calYear, ct).ConfigureAwait(false));
            }
            else if (tab == "audit" && isAdmin)
            {
                if (!string.IsNullOrWhiteSpace(auditSearch)) await Task.Delay(180, ct).ConfigureAwait(false);
                setAudit(await api.GetAuditLogsAsync(auditType, auditSearch, auditPageNum, 30, ct).ConfigureAwait(false));
            }
            else
            {
                var srv = await api.GetServicingAsync(null, srvDate, ct).ConfigureAwait(false);
                setServicing(srv);
                if (srv.Technicians.Count > 0) setTechId(srv.Technicians[0].Id);
                if (srv.Locations.Count > 0) setSrvLocId(srv.LocationId ?? srv.Locations[0].Id);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { setError(ex.Message); }
        finally { setLoading(false); }
    }

    private static async Task AddTechnicianAsync(PosApiClient api, string name, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setName, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(name)) { setError("Technician name is required."); return; }
        setBusy(true);
        try { await api.SaveTechnicianAsync(new TechnicianInput { Name = name.Trim() }); setName(""); setTick(tick + 1); setNotice("Technician added."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SaveServicingAsync(
        PosApiClient api, DateOnly date, int locId, int techId, string totalText, string costText, string commText, string notes,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setTotal, Action<string> setCost, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(totalText, NumberStyles.Number, CultureInfo.InvariantCulture, out var total) || total < 0) { setError("Enter valid service charge."); return; }
        _ = decimal.TryParse(costText, NumberStyles.Number, CultureInfo.InvariantCulture, out var cost);
        if (!decimal.TryParse(commText, NumberStyles.Number, CultureInfo.InvariantCulture, out var comm)) comm = 50m;
        setBusy(true);
        try
        {
            await api.SaveServicingEntryAsync(new MobileServicingEntryInput
            {
                Date = date, LocationId = locId, TechnicianId = techId,
                TotalAmount = total, TotalCost = Math.Max(0m, cost), CommissionRate = Math.Clamp(comm, 0m, 100m), Notes = notes
            });
            setTotal(""); setCost(""); setNotes(""); setTick(tick + 1); setNotice("Servicing job saved.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task VoidServicingAsync(PosApiClient api, int id, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try { await api.VoidServicingEntryAsync(id, "Voided from app"); setTick(tick + 1); setNotice($"Servicing entry #{id} voided."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task DepositProfitAsync(PosApiClient api, MobileServicingPageData? s, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        if (s is null) return;
        var locId = s.LocationId ?? s.Locations.FirstOrDefault()?.Id ?? 0;
        if (locId <= 0) return;
        setBusy(true);
        try
        {
            var res = await api.DepositServicingProfitAsync(s.Date, locId);
            setTick(tick + 1); setNotice($"Deposited {res.DepositedAmount:N2} ({res.EntriesCount} entries) into drawer.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task SaveSettingsAsync(
        PosApiClient api, AppCustomizationSettings? cur,
        string name, string subtitle, string addr, string city, string phone, string email, string website, string footer,
        string currency, string delivChargeText, bool deliv, bool showPayBreakdown,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        _ = decimal.TryParse(delivChargeText, NumberStyles.Number, CultureInfo.InvariantCulture, out var charge);
        setBusy(true);
        try
        {
            await api.SaveStoreSettingsAsync(new AppCustomizationInput
            {
                StoreName = name, StoreSubtitle = subtitle, StoreAddress = addr, StoreCity = city,
                StorePhone = phone, StoreEmail = email, StoreWebsite = website, InvoiceFooter = footer,
                CurrencyCode = string.IsNullOrWhiteSpace(currency) ? (cur?.CurrencyCode ?? "BDT") : currency.Trim(),
                BusinessTimeZone = cur?.BusinessTimeZone ?? "Asia/Dhaka",
                DefaultDeliveryCharge = Math.Max(0m, charge),
                OnlineDeliveryEnabled = deliv,
                ShowPaymentBreakdownOnBill = showPayBreakdown
            });
            setTick(tick + 1); setNotice("Store settings updated.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task ResetSettingsAsync(PosApiClient api, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try { await api.ResetStoreSettingsAsync(); setTick(tick + 1); setNotice("Settings reset to defaults."); }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task CreateUserAsync(PosApiClient api, string username, string pass, string role, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setU, Action<string> setP, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(pass)) { setError("Username and password are required."); return; }
        setBusy(true);
        try
        {
            await api.CreateAdminUserAsync(new UserEditorInput { Username = username.Trim(), Password = pass, Role = role });
            setU(""); setP(""); setTick(tick + 1); setNotice($"User '{username.Trim()}' created.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task UpdateUserAsync(
        PosApiClient api, UserListItem? target, string role, string pass, int? cashLocationId, bool mustChange,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<UserListItem?> setEditing, Action<string> setPass, Action<int> setTick, int tick)
    {
        if (target is null) return;
        setBusy(true);
        try
        {
            await api.UpdateAdminUserAsync(target.Id, new UserEditorInput
            {
                Username = target.Username,
                Role = role,
                Password = string.IsNullOrWhiteSpace(pass) ? null : pass,
                CashLocationId = cashLocationId,
                MustChangePassword = mustChange
            });
            setEditing(null);
            setPass("");
            setTick(tick + 1);
            setNotice($"Updated user '{target.Username}'.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task ApplyDateCorrectionAsync(
        PosApiClient api, string type, HashSet<int> selectedIds, DateOnly date, string timeText, string reason,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice,
        Action<string> setReason, Action<HashSet<int>> setSelected, Action<int> setTick, int tick)
    {
        if (selectedIds.Count == 0) { setError("Select at least one record."); return; }
        if (!TimeOnly.TryParseExact(timeText.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            setError("Enter time as HH:mm (24h, e.g. 14:30).");
            return;
        }
        if (string.IsNullOrWhiteSpace(reason)) { setError("Enter an audit reason."); return; }
        setBusy(true);
        try
        {
            var dt = new DateTimeOffset(date.ToDateTime(time), DateTimeOffset.Now.Offset);
            var res = await api.ApplyDateCorrectionAsync(new DateCorrectionApplyRequest(type, null, [.. selectedIds], dt, reason.Trim()));
            setReason("");
            setSelected([]);
            setTick(tick + 1);
            setNotice($"Updated timestamp on {res.Updated} record(s).");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task ToggleRolePermissionAsync(
        PosApiClient api, IReadOnlyList<RolePermissionMatrixRow> current, string policy, string role,
        Action<IReadOnlyList<RolePermissionMatrixRow>> setMatrix, Action<string?> setError, Action<string?> setNotice)
    {
        var updated = current.Select(r =>
        {
            if (r.PolicyName != policy) return r;
            return role switch
            {
                "Cashier" => r with { CashierGranted = !r.CashierGranted },
                "SalesAssociate" => r with { SalesAssociateGranted = !r.SalesAssociateGranted },
                "InventoryViewer" => r with { InventoryViewerGranted = !r.InventoryViewerGranted },
                _ => r
            };
        }).ToList();

        var grants = new List<RolePermissionToggle>();
        foreach (var row in updated)
        {
            grants.Add(new RolePermissionToggle("Cashier", row.PolicyName, row.CashierGranted));
            grants.Add(new RolePermissionToggle("SalesAssociate", row.PolicyName, row.SalesAssociateGranted));
            grants.Add(new RolePermissionToggle("InventoryViewer", row.PolicyName, row.InventoryViewerGranted));
        }
        try
        {
            await api.SaveRolePermissionsAsync(new RolePermissionsUpdateRequest(grants));
            setMatrix(updated);
            setNotice($"Updated permission '{policy}' for {role}.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task MarkDateClosedAsync(PosApiClient api, DateOnly date, string reason, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setReason, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(reason)) { setError("Enter a closure reason."); return; }
        setBusy(true);
        try
        {
            await api.MarkClosedDayAsync(new MarkNonTradingDayInput(date, null, reason.Trim()));
            setReason(""); setTick(tick + 1); setNotice($"Marked {date:yyyy-MM-dd} closed.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private static async Task RemoveClosureAsync(PosApiClient api, int id, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        try { await api.RemoveClosedDayAsync(id); setTick(tick + 1); setNotice("Closure removed."); }
        catch (Exception ex) { setError(ex.Message); }
    }
}
