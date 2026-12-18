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

        var (serverUrl, setServerUrl) = UseState(api.BaseUrl);
        var (busy, setBusy) = UseState(false);
        var (notice, setNotice) = UseState<string?>(null);
        var (error, setError) = UseState<string?>(null);

        return ScrollView(
            VStack(
                VStack(
                    Label("Account & Terminal")
                        .FontSize(22)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary),
                    Label("Session details, granted store permissions, and backend connection.")
                        .FontSize(13)
                        .TextColor(PosColors.TextSecondary)
                )
                .Spacing(4),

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
                            )
                            .Spacing(3)
                            .GridColumn(0),

                            PosUi.Pill(
                                string.Join(", ", user.Roles.Length > 0 ? user.Roles : ["Staff"]),
                                PosColors.PrimarySoft,
                                PosColors.Primary,
                                PosColors.PrimaryBorder)
                            .GridColumn(1)
                        ),

                        BoxView().HeightRequest(1).Color(PosColors.Border),

                        Label("Granted Policies")
                            .FontSize(12)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextSecondary),

                        FlexLayout(
                            user.Policies.Select(policy =>
                                PosUi.Pill(policy, PosColors.SurfaceMuted, PosColors.TextSecondary, PosColors.Border)
                                    .Margin(0, 0, 6, 6)
                            ).ToArray()
                        )
                        .Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap)
                    )
                    .Spacing(12)
                ),

                PosUi.Card(
                    VStack(
                        PosUi.InputField("Connected Server URL", serverUrl, setServerUrl, "http://localhost:5168", keyboard: Keyboard.Url),
                        FlexLayout(
                            PosUi.SecondaryButton("Save Server URL", () =>
                            {
                                api.SetBaseUrl(serverUrl);
                                setNotice($"Server URL updated to {api.BaseUrl}.");
                            }, !busy).Margin(0, 0, 8, 8),
                            PosUi.SecondaryButton(
                                busy ? "Refreshing…" : "Refresh Permissions",
                                () => _ = RefreshProfileAsync(api, setBusy, setError, setNotice),
                                !busy).Margin(0, 0, 8, 8),
                            PosUi.PrimaryButton(
                                "Sign Out",
                                () => _ = SignOutAsync(api, setBusy),
                                !busy,
                                PosColors.Danger).Margin(0, 0, 8, 8)
                        )
                        .Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap)
                    )
                    .Spacing(12)
                )
            )
            .Spacing(16)
            .Padding(isCompact ? 14 : 20)
            .MaximumWidthRequest(760)
        );
    }

    private async Task RefreshProfileAsync(
        PosApiClient api,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string?> setNotice)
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
        catch (Exception ex)
        {
            setError(ex.Message);
        }
        finally
        {
            setBusy(false);
        }
    }

    private async Task SignOutAsync(PosApiClient api, Action<bool> setBusy)
    {
        setBusy(true);
        await api.LogoutAsync();
        setBusy(false);
        onSignedOut();
    }
}
