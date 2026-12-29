using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Shiny.Maui.Controls.Toast;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class AccountPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly PosRealtimeClient _realtime;
    [Inject] private readonly IToaster _toaster;
    [Param] private readonly IParameter<PosAppSession> _session;

    [Prop] private AuthUserResponse? _user;
    [Prop] private Action? _onSignedOut;
    [Prop] private Action<AuthUserResponse>? _onUserRefreshed;
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var user = _user ?? _session.Value.User;
        if (user is null)
        {
            return PosUi.HostPage(PosUi.LoadingBox("Loading account…"), "Account & Theme", _isCompact);
        }

        var isCompact = _isCompact || _session.Value.IsCompact;
        var (serverUrl, setServerUrl) = UseState(_api.BaseUrl);
        var liveState = Hooks.UseLiveState(_realtime);
        var (currPass, setCurrPass) = UseState("");
        var (newPass, setNewPass) = UseState("");
        var (confirmPass, setConfirmPass) = UseState("");
        var (busy, setBusy) = UseState(false);
        var (notice, setNotice) = UseState<string?>(null);
        var (error, setError) = UseState<string?>(null);

        var content = ScrollView(
            VStack(
                VStack(
                    Label("Account & Terminal")
                        .FontSize(22)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary),
                    Label("Session profile, live SignalR sync, Light/Dark theme, password, and server settings.")
                        .FontSize(13)
                        .TextColor(PosColors.TextSecondary)
                ).Spacing(4),

                notice is not null ? PosUi.Banner(notice, isError: false, () => setNotice(null)) : BoxView().HeightRequest(0),
                error is not null ? PosUi.Banner(error, isError: true, () => setError(null)) : BoxView().HeightRequest(0),

                PosUi.Card(
                    VStack(
                        Grid("Auto", "Auto,*,Auto",
                            PosShinyWidgets.UserAvatar(user.Username, liveState, 44)
                                .VCenter()
                                .Margin(0, 0, 12, 0)
                                .GridColumn(0),

                            VStack(
                                Label(user.Username)
                                    .FontSize(18)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(PosColors.TextPrimary),
                                Label($"{user.StoreName} · Currency: {user.CurrencyCode}")
                                    .FontSize(13)
                                    .TextColor(PosColors.TextSecondary)
                            ).Spacing(3).VCenter().GridColumn(1),

                            PosUi.Pill(
                                string.Join(", ", user.Roles.Length > 0 ? user.Roles : ["Staff"]),
                                PosColors.PrimarySoft,
                                PosColors.Primary,
                                PosColors.PrimaryBorder).VCenter().GridColumn(2)
                        ),

                        BoxView().HeightRequest(1).Color(PosColors.Border),

                        Label("Appearance & Live Sync")
                            .FontSize(12)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextSecondary),

                        FlexLayout(
                            PosUi.ChipButton(PosColors.IsDark ? "Theme: Dark" : "Theme: Light", PosColors.IsDark, PosColors.ToggleTheme)
                                .Margin(0, 0, 8, 8),
                            PosUi.Pill(
                                liveState == RealtimeConnectionState.Connected && !string.IsNullOrWhiteSpace(_realtime.ActiveTransport)
                                    ? $"SignalR: Connected ({_realtime.ActiveTransport})"
                                    : $"SignalR: {liveState}",
                                liveState == RealtimeConnectionState.Connected ? PosColors.SuccessSoft : PosColors.WarningSoft,
                                liveState == RealtimeConnectionState.Connected ? PosColors.SuccessText : PosColors.WarningText).Margin(0, 0, 8, 8),
                            PosUi.SecondaryButton(
                                liveState == RealtimeConnectionState.Connecting ? "Connecting…" : "Reconnect Live Hub",
                                () => _ = _realtime.ConnectAsync(),
                                !busy && liveState != RealtimeConnectionState.Connecting).Margin(0, 0, 8, 8)
                        ).Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap),

                        !string.IsNullOrWhiteSpace(_realtime.LastError) && liveState != RealtimeConnectionState.Connected
                            ? PosUi.Banner($"Hub issue: {_realtime.LastError}", isError: true)
                            : BoxView().HeightRequest(0),

                        _realtime.LastConnectedAt.HasValue || _realtime.RecentEvents.Count > 0
                            ? Label(_realtime.RecentEvents.Count > 0
                                    ? $"Live feed: {string.Join("  |  ", _realtime.RecentEvents.Take(3))}"
                                    : $"Last connected: {_realtime.LastConnectedAt!.Value.ToLocalTime():HH:mm:ss}")
                                .FontSize(11)
                                .TextColor(PosColors.TextMuted)
                            : BoxView().HeightRequest(0),

                        Label("Granted Policies")
                            .FontSize(12)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextSecondary),

                        FlexLayout(
                            user.Policies.Select(policy =>
                                PosUi.Pill(policy, PosColors.SurfaceMuted, PosColors.TextSecondary, PosColors.Border)
                                    .Margin(0, 0, 6, 6)
                            ).ToArray()
                        ).Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap)
                    ).Spacing(12)
                ),

                PosUi.Card(
                    VStack(
                        Label("Server Connection")
                            .FontSize(15)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary),
                        PosUi.InputField("Connected Server URL", serverUrl, setServerUrl, PosApiClient.LabProductionServerUrl, keyboard: Keyboard.Url),
                        FlexLayout(
                            PosUi.ChipButton("Lab Cloud (Render)", serverUrl.Contains("jasintpos-lab", StringComparison.OrdinalIgnoreCase), () =>
                            {
                                setServerUrl(PosApiClient.LabProductionServerUrl);
                                _api.SetBaseUrl(PosApiClient.LabProductionServerUrl);
                                var msg = $"Server switched to {_api.BaseUrl}.";
                                setNotice(msg);
                                _ = _toaster.SuccessAsync(msg);
                            }).Margin(0, 0, 8, 8),
                            PosUi.SecondaryButton("Save Server URL", () =>
                            {
                                _api.SetBaseUrl(serverUrl);
                                _ = _realtime.ConnectAsync();
                                var msg = $"Server URL updated to {_api.BaseUrl}.";
                                setNotice(msg);
                                _ = _toaster.SuccessAsync(msg);
                            }, !busy).Margin(0, 0, 8, 8),
                            PosUi.SecondaryButton(busy ? "Refreshing…" : "Refresh Permissions", () => _ = RefreshProfileAsync(setBusy, setError, setNotice), !busy).Margin(0, 0, 8, 8),
                            PosUi.PrimaryButton("Sign Out", () => _ = SignOutAsync(setBusy), !busy, PosColors.Danger).Margin(0, 0, 8, 8)
                        ).Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap)
                    ).Spacing(12)
                ),

                PosUi.Card(
                    VStack(
                        Label("Change Password")
                            .FontSize(15)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextPrimary),
                        PosUi.InputField("Current Password", currPass, setCurrPass, "••••••••", isPassword: true),
                        PosUi.InputField("New Password", newPass, setNewPass, "At least 8 characters", isPassword: true),
                        PosUi.InputField("Confirm New Password", confirmPass, setConfirmPass, "Re-enter new password", isPassword: true),
                        PosUi.PrimaryButton("Update Password", () => _ = ChangePasswordAsync(
                            currPass, newPass, confirmPass, setBusy, setCurrPass, setNewPass, setConfirmPass, setError, setNotice), !busy)
                    ).Spacing(10)
                )
            )
            .Spacing(16)
            .Padding(isCompact ? 14 : 20)
            .MaximumWidthRequest(780)
        );

        return PosUi.HostPage(content, "Account & Theme", isCompact);
    }

    private void NotifySignedOut()
    {
        if (_onSignedOut is not null) _onSignedOut();
        else _session.Value.OnSignedOut?.Invoke();
    }

    private void NotifyUserRefreshed(AuthUserResponse refreshed)
    {
        if (_onUserRefreshed is not null) _onUserRefreshed(refreshed);
        else _session.Value.OnUserRefreshed?.Invoke(refreshed);
    }

    private async Task RefreshProfileAsync(Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice)
    {
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            var fresh = await _api.TryGetMeAsync();
            if (fresh is null)
            {
                NotifySignedOut();
                return;
            }
            NotifyUserRefreshed(fresh);
            setNotice("Permissions and store settings refreshed.");
            _ = _toaster.SuccessAsync("Permissions refreshed.");
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            _ = _toaster.DangerAsync(ex.Message);
        }
        finally { setBusy(false); }
    }

    private async Task ChangePasswordAsync(
        string curr,
        string next,
        string confirm,
        Action<bool> setBusy,
        Action<string> setCurr,
        Action<string> setNext,
        Action<string> setConfirm,
        Action<string?> setError,
        Action<string?> setNotice)
    {
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            await _api.ChangePasswordAsync(new ChangePasswordInput { CurrentPassword = curr, NewPassword = next, ConfirmPassword = confirm });
            setCurr("");
            setNext("");
            setConfirm("");
            setNotice("Password updated successfully.");
            _ = _toaster.SuccessAsync("Password updated.");
        }
        catch (Exception ex)
        {
            setError(ex.Message);
            _ = _toaster.DangerAsync(ex.Message);
        }
        finally { setBusy(false); }
    }

    private async Task SignOutAsync(Action<bool> setBusy)
    {
        setBusy(true);
        await _realtime.DisconnectAsync();
        await _api.LogoutAsync();
        setBusy(false);
        NotifySignedOut();
    }
}
