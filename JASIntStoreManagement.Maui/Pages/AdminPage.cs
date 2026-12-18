using System.Globalization;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed class AdminPage(AuthUserResponse user, string initialTab = "servicing", bool isCompact = false) : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var currency = user.CurrencyCode;
        var isAdmin = user.HasPolicy(PosPolicies.ManageUsers);

        var (tab, setTab) = UseState(string.IsNullOrWhiteSpace(initialTab) ? "servicing" : initialTab);
        var (servicing, setServicing) = UseState<MobileServicingPageData?>(null);
        var (settings, setSettings) = UseState<AppCustomizationSettings?>(null);
        var (usersPage, setUsersPage) = UseState<PagedResult<UserListItem>?>(null);
        var (calendar, setCalendar) = UseState<TradingCalendarPageData?>(null);
        var (auditPage, setAuditPage) = UseState<PagedResult<AuditLogRow>?>(null);

        // Servicing input
        var (techId, setTechId) = UseState(0);
        var (srvLocId, setSrvLocId) = UseState(0);
        var (srvTotal, setSrvTotal) = UseState("");
        var (srvCost, setSrvCost) = UseState("");
        var (srvNotes, setSrvNotes) = UseState("");
        var (newTechName, setNewTechName) = UseState("");

        // Settings input
        var (storeName, setStoreName) = UseState(user.StoreName);
        var (storeAddr, setStoreAddr) = UseState("");
        var (storePhone, setStorePhone) = UseState("");
        var (footerText, setFooterText) = UseState("");
        var (deliveryOn, setDeliveryOn) = UseState(true);

        // User form
        var (newUsername, setNewUsername) = UseState("");
        var (newUserPass, setNewUserPass) = UseState("");
        var (newUserRole, setNewUserRole) = UseState("SalesAssociate");

        // Calendar form
        var (closedReason, setClosedReason) = UseState("");

        var (loading, setLoading) = UseState(true);
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (tick, setTick) = UseState(0);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadAdminTabAsync(
                api, tab, isAdmin,
                setServicing, setSettings, setUsersPage, setCalendar, setAuditPage,
                setTechId, setSrvLocId, setStoreName, setStoreAddr, setStorePhone, setFooterText, setDeliveryOn,
                setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, tab, tick);

        var padH = isCompact ? 14 : 20;

        return Grid("Auto,Auto,*", "*",
            VStack(
                Grid("Auto", "*,Auto",
                    VStack(
                        Label("Servicing & Administration").FontSize(22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        Label("Mobile servicing workbench, store branding, staff users, trading calendar & audit trail.")
                            .FontSize(12).TextColor(PosColors.TextSecondary)
                    ).GridColumn(0),
                    PosUi.SecondaryButton("Refresh", () => setTick(tick + 1), !loading).GridColumn(1)
                ),
                ScrollView(
                    HStack(
                        user.HasPolicy(PosPolicies.ManageServicing) ? PosUi.ChipButton("Servicing", tab == "servicing", () => setTab("servicing")) : BoxView().WidthRequest(0),
                        isAdmin ? PosUi.ChipButton("Store Settings", tab == "settings", () => setTab("settings")) : BoxView().WidthRequest(0),
                        isAdmin ? PosUi.ChipButton("Users & Roles", tab == "users", () => setTab("users")) : BoxView().WidthRequest(0),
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
                            storeName, storeAddr, storePhone, footerText, deliveryOn, busy,
                            setStoreName, setStoreAddr, setStorePhone, setFooterText, () => setDeliveryOn(!deliveryOn),
                            () => _ = SaveSettingsAsync(api, settings, storeName, storeAddr, storePhone, footerText, deliveryOn, setBusy, setError, setNotice, setTick, tick)),
                        "users" => RenderUsers(
                            usersPage, newUsername, newUserPass, newUserRole, busy,
                            setNewUsername, setNewUserPass, setNewUserRole,
                            () => _ = CreateUserAsync(api, newUsername, newUserPass, newUserRole, setBusy, setError, setNotice, setNewUsername, setNewUserPass, setTick, tick)),
                        "calendar" => RenderCalendar(
                            calendar, closedReason, busy, setClosedReason,
                            () => _ = MarkTodayClosedAsync(api, closedReason, setBusy, setError, setNotice, setClosedReason, setTick, tick),
                            id => _ = RemoveClosureAsync(api, id, setError, setNotice, setTick, tick)),
                        "audit" => RenderAudit(auditPage),
                        _ => RenderServicing(
                            servicing, techId, srvLocId, srvTotal, srvCost, srvNotes, newTechName, busy, currency,
                            setTechId, setSrvLocId, setSrvTotal, setSrvCost, setSrvNotes, setNewTechName,
                            () => _ = AddTechnicianAsync(api, newTechName, setBusy, setError, setNotice, setNewTechName, setTick, tick),
                            () => _ = SaveServicingAsync(api, srvLocId, techId, srvTotal, srvCost, srvNotes, setBusy, setError, setNotice, setSrvTotal, setSrvCost, setSrvNotes, setTick, tick),
                            () => _ = DepositProfitAsync(api, servicing, setBusy, setError, setNotice, setTick, tick))
                    }
            ).GridRow(2).Margin(padH, 0, padH, 14)
        );
    }

    private static VisualNode RenderServicing(
        MobileServicingPageData? s, int techId, int locId, string total, string cost, string notes, string newTechName, bool busy, string currency,
        Action<int> setTechId, Action<int> setLocId, Action<string> setTotal, Action<string> setCost, Action<string> setNotes, Action<string> setNewTech,
        Action onAddTech, Action onSaveEntry, Action onDeposit)
    {
        if (s is null) return PosUi.EmptyCard("Servicing unavailable", "Tap Refresh to try again.");
        var techChips = new MauiReactor.HStack().Spacing(6);
        foreach (var t in s.Technicians)
        {
            var cap = t;
            techChips.Add(PosUi.ChipButton($"{cap.Name} ({cap.DefaultCommissionRate:0}%)", techId == cap.Id, () => setTechId(cap.Id)));
        }

        var stack = new MauiReactor.VStack
        {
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
                new MauiReactor.ScrollView(techChips).Orientation(ScrollOrientation.Horizontal),
                new MauiReactor.Grid
                {
                    PosUi.InputField($"Service Charge ({currency})", total, setTotal, "0.00", keyboard: Keyboard.Numeric).GridColumn(0),
                    PosUi.InputField($"Parts Cost ({currency})", cost, setCost, "0.00", keyboard: Keyboard.Numeric).GridColumn(1).Margin(6, 0, 0, 0)
                }.Rows("Auto").Columns("*,*"),
                PosUi.InputField("Job Notes / Device", notes, setNotes, "Screen / battery / IC repair"),
                new MauiReactor.HStack
                {
                    PosUi.PrimaryButton(busy ? "Saving…" : "Record Servicing Job", onSaveEntry, !busy && techId > 0),
                    s.Summary.UndepositedShopProfit > 0
                        ? PosUi.PrimaryButton("Deposit Profit to Drawer", onDeposit, !busy, PosColors.Success)
                        : (VisualNode)new MauiReactor.BoxView().WidthRequest(0)
                }.Spacing(8)
            }.Spacing(8))
        }.Spacing(10);

        foreach (var e in s.Entries)
        {
            stack.Add(PosUi.Card(new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label($"{e.TechnicianName} · {e.LocationName}").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                    new MauiReactor.Label($"Charge {PosFormat.Money(e.TotalAmount, currency)} · Shop Profit {PosFormat.Money(e.ShopProfit, currency)} · {e.Notes}")
                        .FontSize(11).TextColor(PosColors.TextSecondary)
                }.GridColumn(0),
                PosUi.Pill(e.IsDeposited ? "Deposited" : "Pending", e.IsDeposited ? PosColors.SuccessSoft : PosColors.WarningSoft, e.IsDeposited ? PosColors.SuccessText : PosColors.WarningText).GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
        }
        return stack;
    }

    private static VisualNode RenderSettings(
        string name, string addr, string phone, string footer, bool deliveryOn, bool busy,
        Action<string> setName, Action<string> setAddr, Action<string> setPhone, Action<string> setFooter,
        Action onToggleDelivery, Action onSave) =>
        PosUi.Card(new MauiReactor.VStack
        {
            new MauiReactor.Label("Store Branding & POS Behavior").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
            PosUi.InputField("Store Name", name, setName, "JAS International"),
            PosUi.InputField("Address", addr, setAddr, "Branch / store address"),
            PosUi.InputField("Phone", phone, setPhone, "Phone number"),
            PosUi.InputField("Invoice Footer", footer, setFooter, "Thank you for visiting!"),
            PosUi.ChipButton(deliveryOn ? "Online Delivery / COD: Enabled" : "Online Delivery / COD: Off", deliveryOn, onToggleDelivery, PosColors.Success),
            PosUi.PrimaryButton(busy ? "Saving…" : "Save Store Settings", onSave, !busy)
        }.Spacing(10));

    private static VisualNode RenderUsers(
        PagedResult<UserListItem>? u, string username, string pass, string role, bool busy,
        Action<string> setUser, Action<string> setPass, Action<string> setRole, Action onCreate)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Create Staff Account").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField("Username", username, setUser, "cashier1"),
                PosUi.InputField("Password", pass, setPass, "At least 8 chars + digit", isPassword: true),
                new MauiReactor.HStack
                {
                    PosUi.ChipButton("Admin", role == "Admin", () => setRole("Admin")),
                    PosUi.ChipButton("InventoryManager", role == "InventoryManager", () => setRole("InventoryManager")),
                    PosUi.ChipButton("SalesAssociate", role == "SalesAssociate", () => setRole("SalesAssociate")),
                    PosUi.ChipButton("InventoryViewer", role == "InventoryViewer", () => setRole("InventoryViewer"))
                }.Spacing(6),
                PosUi.PrimaryButton(busy ? "Creating…" : "+ Create User", onCreate, !busy)
            }.Spacing(8))
        }.Spacing(10);

        if (u is not null)
        {
            foreach (var row in u.Items)
            {
                stack.Add(PosUi.Card(new MauiReactor.Grid
                {
                    new MauiReactor.VStack
                    {
                        new MauiReactor.Label(row.Username).FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                        new MauiReactor.Label($"Roles: {string.Join(", ", row.Roles)} · Branch: {row.CashLocationName ?? "Any"}").FontSize(11).TextColor(PosColors.TextSecondary)
                    }.GridColumn(0),
                    PosUi.Pill($"#{row.Id}", PosColors.SurfaceMuted, PosColors.TextSecondary).GridColumn(1)
                }.Rows("Auto").Columns("*,Auto"), padding: new Thickness(10)));
            }
        }
        return stack;
    }

    private static VisualNode RenderCalendar(TradingCalendarPageData? cal, string reason, bool busy, Action<string> setReason, Action onMarkToday, Action<int> onRemove)
    {
        var stack = new MauiReactor.VStack
        {
            PosUi.Card(new MauiReactor.VStack
            {
                new MauiReactor.Label("Mark Today as Closed / Holiday").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary),
                PosUi.InputField("Reason", reason, setReason, "e.g. Eid Holiday / Weekly Off"),
                PosUi.PrimaryButton(busy ? "Marking…" : "Mark Today Closed (Store-wide)", onMarkToday, !busy, PosColors.Warning)
            }.Spacing(8))
        }.Spacing(8);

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

    private static VisualNode RenderAudit(PagedResult<AuditLogRow>? audit)
    {
        if (audit is null || audit.Items.Count == 0) return PosUi.EmptyCard("No audit events", "Changes and approvals appear here.");
        var stack = new MauiReactor.VStack().Spacing(8);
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
        return stack;
    }

    private static async Task LoadAdminTabAsync(
        PosApiClient api, string tab, bool isAdmin,
        Action<MobileServicingPageData?> setServicing, Action<AppCustomizationSettings?> setSettings,
        Action<PagedResult<UserListItem>?> setUsers, Action<TradingCalendarPageData?> setCal, Action<PagedResult<AuditLogRow>?> setAudit,
        Action<int> setTechId, Action<int> setSrvLocId,
        Action<string> setName, Action<string> setAddr, Action<string> setPhone, Action<string> setFooter, Action<bool> setDeliv,
        Action<bool> setLoading, Action<string?> setError, CancellationToken ct)
    {
        setLoading(true);
        try
        {
            if (tab == "settings" && isAdmin)
            {
                var st = await api.GetStoreSettingsAsync(ct);
                setSettings(st);
                setName(st.StoreName); setAddr(st.StoreAddress); setPhone(st.StorePhone); setFooter(st.InvoiceFooter); setDeliv(st.OnlineDeliveryEnabled);
            }
            else if (tab == "users" && isAdmin) setUsers(await api.GetAdminUsersAsync(1, 50, ct));
            else if (tab == "calendar" && isAdmin) setCal(await api.GetTradingCalendarAsync(null, ct));
            else if (tab == "audit" && isAdmin) setAudit(await api.GetAuditLogsAsync(null, null, 1, 50, ct));
            else
            {
                var srv = await api.GetServicingAsync(null, null, ct);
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

    private static async Task SaveServicingAsync(PosApiClient api, int locId, int techId, string totalText, string costText, string notes, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setTotal, Action<string> setCost, Action<string> setNotes, Action<int> setTick, int tick)
    {
        if (!decimal.TryParse(totalText, NumberStyles.Number, CultureInfo.InvariantCulture, out var total) || total < 0) { setError("Enter valid service charge."); return; }
        _ = decimal.TryParse(costText, NumberStyles.Number, CultureInfo.InvariantCulture, out var cost);
        setBusy(true);
        try
        {
            await api.SaveServicingEntryAsync(new MobileServicingEntryInput
            {
                Date = DateOnly.FromDateTime(DateTime.Today), LocationId = locId, TechnicianId = techId,
                TotalAmount = total, TotalCost = Math.Max(0m, cost), Notes = notes
            });
            setTotal(""); setCost(""); setNotes(""); setTick(tick + 1); setNotice("Servicing job saved.");
        }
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

    private static async Task SaveSettingsAsync(PosApiClient api, AppCustomizationSettings? cur, string name, string addr, string phone, string footer, bool deliv, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<int> setTick, int tick)
    {
        setBusy(true);
        try
        {
            await api.SaveStoreSettingsAsync(new AppCustomizationInput
            {
                StoreName = name, StoreAddress = addr, StorePhone = phone, InvoiceFooter = footer,
                OnlineDeliveryEnabled = deliv, CurrencyCode = cur?.CurrencyCode ?? "BDT",
                BusinessTimeZone = cur?.BusinessTimeZone ?? "Asia/Dhaka",
                DefaultDeliveryCharge = cur?.DefaultDeliveryCharge ?? 0m,
                ShowPaymentBreakdownOnBill = cur?.ShowPaymentBreakdownOnBill ?? true
            });
            setTick(tick + 1); setNotice("Store settings updated.");
        }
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

    private static async Task MarkTodayClosedAsync(PosApiClient api, string reason, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setReason, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(reason)) { setError("Enter a closure reason."); return; }
        setBusy(true);
        try
        {
            await api.MarkClosedDayAsync(new MarkNonTradingDayInput(DateOnly.FromDateTime(DateTime.Today), null, reason.Trim()));
            setReason(""); setTick(tick + 1); setNotice("Trading calendar updated.");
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
