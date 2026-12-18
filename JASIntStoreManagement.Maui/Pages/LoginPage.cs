using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;

namespace JASIntStoreManagement.Maui.Pages;

public sealed partial class LoginPage : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Prop] private Action<AuthUserResponse>? _onSignedIn;

    public override VisualNode Render()
    {
        var (username, setUsername) = UseState(_api.SavedUsername);
        var (password, setPassword) = UseState("");
        var (rememberMe, setRememberMe) = UseState(true);
        var (serverUrl, setServerUrl) = UseState(_api.BaseUrl);
        var (showServer, setShowServer) = UseState(
            DeviceInfo.Platform == DevicePlatform.Android && _api.BaseUrl.Contains("10.0.2.2", StringComparison.Ordinal));
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);

        void TriggerSignIn() =>
            _ = SignInAsync(_api, username, password, serverUrl, rememberMe, busy, setBusy, setError, setPassword);

        return ContentPage(
            ScrollView(
                VStack(
                    Border(
                        VStack(
                            HStack(
                                Border(
                                    Image("jas_mark.svg")
                                        .HeightRequest(32)
                                        .WidthRequest(32)
                                        .Aspect(Aspect.AspectFit)
                                )
                                .StrokeShape(new RoundRectangle().CornerRadius(12))
                                .Stroke(PosColors.PrimaryBorder)
                                .StrokeThickness(1)
                                .BackgroundColor(PosColors.PrimarySoft)
                                .Padding(10),

                                VStack(
                                    Label("JAS International")
                                        .FontSize(20)
                                        .FontAttributes(FontAttributes.Bold)
                                        .TextColor(PosColors.TextPrimary),
                                    Label("Point of Sale & Store Terminal")
                                        .FontSize(12)
                                        .TextColor(PosColors.TextSecondary)
                                )
                                .Spacing(2)
                                .VCenter()
                            )
                            .Spacing(14),

                            BoxView().HeightRequest(1).Color(PosColors.Border),

                            VStack(
                                Label("Sign in to your counter")
                                    .FontSize(17)
                                    .FontAttributes(FontAttributes.Bold)
                                    .TextColor(PosColors.TextPrimary),
                                Label("Use your store staff account to access sales, stock, and cash drawer.")
                                    .FontSize(13)
                                    .TextColor(PosColors.TextSecondary)
                            )
                            .Spacing(4),

                            error is not null
                                ? PosUi.Banner(error, isError: true, () => setError(null))
                                : BoxView().HeightRequest(0),

                            PosUi.InputField("Username", username, setUsername, "e.g. admin or cashier"),
                            PosUi.InputField("Password", password, setPassword, "Enter your password", isPassword: true, onCompleted: TriggerSignIn),

                            HStack(
                                PosUi.ChipButton(rememberMe ? "✓ Keep me signed in" : "Keep me signed in", rememberMe, () => setRememberMe(!rememberMe))
                            ),

                            VStack(
                                HStack(
                                    Label($"Server: {serverUrl}")
                                        .FontSize(12)
                                        .TextColor(PosColors.TextMuted)
                                        .VCenter(),
                                    Label(showServer ? "Hide" : "Change")
                                        .FontSize(12)
                                        .FontAttributes(FontAttributes.Bold)
                                        .TextColor(PosColors.Primary)
                                        .VCenter()
                                        .OnClickableTap(() => setShowServer(!showServer))
                                )
                                .Spacing(8),

                                showServer
                                    ? PosUi.InputField("Store Server URL", serverUrl, setServerUrl, "http://localhost:5168", keyboard: Keyboard.Url)
                                    : BoxView().HeightRequest(0)
                            )
                            .Spacing(8),

                            busy
                                ? HStack(
                                    ActivityIndicator().IsRunning(true).HeightRequest(24).WidthRequest(24),
                                    Label("Signing in…").FontSize(14).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).VCenter()
                                  )
                                  .Spacing(10)
                                  .HCenter()
                                  .Padding(0, 8)
                                : PosUi.PrimaryButton("Sign In", TriggerSignIn)
                        )
                        .Spacing(16)
                    )
                    .StrokeShape(new RoundRectangle().CornerRadius(18))
                    .Stroke(PosColors.Border)
                    .StrokeThickness(1)
                    .BackgroundColor(PosColors.Surface)
                    .Padding(28)
                    .MaximumWidthRequest(440)
                    .HCenter()
                )
                .VCenter()
                .Padding(20, 32)
            )
        )
        .Title("Sign In")
        .BackgroundColor(PosColors.Background);
    }

    private async Task SignInAsync(
        PosApiClient api,
        string username,
        string password,
        string serverUrl,
        bool rememberMe,
        bool busy,
        Action<bool> setBusy,
        Action<string?> setError,
        Action<string> setPassword)
    {
        if (busy) return;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            setError("Enter both username and password.");
            return;
        }

        setBusy(true);
        setError(null);
        try
        {
            api.SetBaseUrl(serverUrl);
            var user = await api.LoginAsync(username.Trim(), password, rememberMe: rememberMe);
            setPassword("");
            _onSignedIn?.Invoke(user);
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
}
