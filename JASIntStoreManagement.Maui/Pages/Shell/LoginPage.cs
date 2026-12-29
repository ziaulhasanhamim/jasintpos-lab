using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Microsoft.Maui.Layouts;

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

        var auroraColors = PosColors.IsDark
            ? new[] { Color.FromArgb("#312E81"), Color.FromArgb("#4F46E5"), Color.FromArgb("#0F766E") }
            : new[] { Color.FromArgb("#E0E7FF"), Color.FromArgb("#C7D2FE"), Color.FromArgb("#CCFBF1") };

        return ContentPage(
            Grid("*", "*",
                new ShinyAnimatedBackground()
                    .Effect(new Shiny.Maui.Controls.AuroraEffect
                    {
                        Colors = auroraColors,
                        Intensity = PosColors.IsDark ? 0.35 : 0.45
                    })
                    .IsRunning(true)
                    .RespectReducedMotion(true)
                    .InputTransparent(true),

                ScrollView(
                    VStack(
                        new ShinyBorderBeam
                        {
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
                                    PosUi.InputField("Password", password, setPassword, "Enter your password", isPassword: true, onCompleted: () => _=  signIn()),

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
                                        : PosUi.PrimaryButton("Sign In", async ()=> await signIn())
                                )
                                .Spacing(16)
                            )
                            .StrokeShape(new RoundRectangle().CornerRadius(25))
                            .Stroke(PosColors.Border)
                            .StrokeThickness(1)
                            .BackgroundColor(PosColors.Surface)
                            .Padding(28)
                        }
                        .CornerRadius(25)
                        .BorderWidth(2)
                        .ColorFrom(PosColors.Primary)
                        .ColorTo(PosColors.Success)
                        .Duration(TimeSpan.FromSeconds(5))
                        .IsRunning(true)
                        .RespectReducedMotion(true)
                        .MaximumWidthRequest(440)
                        .HCenter()
                    )
                    .VCenter()
                    .Padding(20, 32)
                )
            )
        )
        .Title("Sign In")
        .BackgroundColor(PosColors.Background);

        async Task signIn()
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
                _api.SetBaseUrl(serverUrl);
                var user = await _api.LoginAsync(username.Trim(), password, rememberMe: rememberMe);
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

}
