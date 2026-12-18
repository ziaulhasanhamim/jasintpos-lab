using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Pages;

public sealed class AccountPage(AuthUserResponse user, Action onSignedOut, Action<AuthUserResponse> onUserRefreshed, bool isCompact = false) : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var realtime = Services.GetRequiredService<PosRealtimeClient>();

        var (serverUrl, setServerUrl) = UseState(api.BaseUrl);
        var (liveState, setLiveState) = UseState(realtime.State);
        var (darkMode, setDarkMode) = UseState(PosColors.IsDark);
        var (currPass, setCurrPass) = UseState("");
        var (newPass, setNewPass) = UseState("");
        var (confirmPass, setConfirmPass) = UseState("");
        var (busy, setBusy) = UseState(false);
        var (notice, setNotice) = UseState<string?>(null);
        var (error, setError) = UseState<string?>(null);

        UseEffect(() =>
        {
            void OnState(RealtimeConnectionState s) => setLiveState(s);
            realtime.StateChanged += OnState;
            return () => realtime.StateChanged -= OnState;
        }, 0);

        return ScrollView(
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
                        Grid("Auto", "*,Auto",
                            VStack(
                                Label(user.Username)
                                    .FontSize(18)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(PosColors.TextPrimary),
                                Label($"{user.StoreName} · Currency: {user.CurrencyCode}")
                                    .FontSize(13)
                                    .TextColor(PosColors.TextSecondary)
                            ).Spacing(3).GridColumn(0),

                            PosUi.Pill(
                                string.Join(", ", user.Roles.Length > 0 ? user.Roles : ["Staff"]),
                                PosColors.PrimarySoft,
                                PosColors.Primary,
                                PosColors.PrimaryBorder).GridColumn(1)
                        ),

                        BoxView().HeightRequest(1).Color(PosColors.Border),

                        Label("Appearance & Live Sync")
                            .FontSize(12)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextSecondary),

                        FlexLayout(
                            PosUi.ChipButton(darkMode ? "Theme: Dark" : "Theme: Light", darkMode, () =>
                            {
                                PosColors.ToggleTheme();
                                setDarkMode(PosColors.IsDark);
                            }).Margin(0, 0, 8, 8),
                            PosUi.Pill(
                                liveState == RealtimeConnectionState.Connected && !string.IsNullOrWhiteSpace(realtime.ActiveTransport)
                                    ? $"SignalR: Connected ({realtime.ActiveTransport})"
                                    : $"SignalR: {liveState}",
                                liveState == RealtimeConnectionState.Connected ? PosColors.SuccessSoft : PosColors.WarningSoft,
                                liveState == RealtimeConnectionState.Connected ? PosColors.SuccessText : PosColors.WarningText).Margin(0, 0, 8, 8),
                            PosUi.SecondaryButton(
                                liveState == RealtimeConnectionState.Connecting ? "Connecting…" : "Reconnect Live Hub",
                                () => _ = realtime.ConnectAsync(),
                                !busy && liveState != RealtimeConnectionState.Connecting).Margin(0, 0, 8, 8)
                        ).Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap),

                        !string.IsNullOrWhiteSpace(realtime.LastError) && liveState != RealtimeConnectionState.Connected
                            ? PosUi.Banner($"Hub issue: {realtime.LastError}", isError: true)
                            : BoxView().HeightRequest(0),

                        realtime.LastConnectedAt.HasValue || realtime.RecentEvents.Count > 0
                            ? Label(realtime.RecentEvents.Count > 0
                                    ? $"Live feed: {string.Join("  |  ", realtime.RecentEvents.Take(3))}"
                                    : $"Last connected: {realtime.LastConnectedAt!.Value.ToLocalTime():HH:mm:ss}")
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
                                api.SetBaseUrl(PosApiClient.LabProductionServerUrl);
                                setNotice($"Server switched to {api.BaseUrl}.");
                            }).Margin(0, 0, 8, 8),
                            PosUi.SecondaryButton("Save Server URL", () =>
                            {
                                api.SetBaseUrl(serverUrl);
                                _ = realtime.ConnectAsync();
                                setNotice($"Server URL updated to {api.BaseUrl}.");
                            }, !busy).Margin(0, 0, 8, 8),
                            PosUi.SecondaryButton(busy ? "Refreshing…" : "Refresh Permissions", () => _ = RefreshProfileAsync(api, setBusy, setError, setNotice), !busy).Margin(0, 0, 8, 8),
                            PosUi.PrimaryButton("Sign Out", () => _ = SignOutAsync(api, realtime, setBusy), !busy, PosColors.Danger).Margin(0, 0, 8, 8)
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
                            api, currPass, newPass, confirmPass, setBusy, setCurrPass, setNewPass, setConfirmPass, setError, setNotice), !busy)
                    ).Spacing(10)
                )
            )
            .Spacing(16)
            .Padding(isCompact ? 14 : 20)
            .MaximumWidthRequest(780)
        );
    }

    private async Task RefreshProfileAsync(PosApiClient api, Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice)
    {
        setBusy(true);
        setError(null);
        setNotice(null);
        try
        {
            var fresh = await api.TryGetMeAsync();
            if (fresh is null)
            {
                onSignedOut();
                return;
            }
            onUserRefreshed(fresh);
            setNotice("Permissions and store settings refreshed.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private async Task ChangePasswordAsync(
        PosApiClient api,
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
            await api.ChangePasswordAsync(new ChangePasswordRequest(curr, next, confirm));
            setCurr("");
            setNext("");
            setConfirm("");
            setNotice("Password updated successfully.");
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }

    private async Task SignOutAsync(PosApiClient api, PosRealtimeClient realtime, Action<bool> setBusy)
    {
        setBusy(true);
        await realtime.DisconnectAsync();
        await api.LogoutAsync();
        setBusy(false);
        onSignedOut();
    }
}
