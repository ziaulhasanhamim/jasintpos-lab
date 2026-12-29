using Android.App;
using Android.Content.PM;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Maui.Platform.Skia.Android;

namespace JASIntStoreManagement.Maui;

[Activity(
    Label = "JAS POS",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    Theme = "@style/Maui.SplashTheme",
    ConfigurationChanges = HandledConfigurationChanges)]
public sealed class MainActivity : SkiaActivity
{
    protected override MauiApp CreateMauiApp()
    {
        PosSkiaTheme.Apply();
        return MauiProgram.CreateMauiApp(builder =>
        {
            builder.UseMauiAppSkiaAndroid(MauiProgram.CreateReactorApp);
            builder.Services.AddSingleton<IPlatformPdfService>(_ => new AndroidPlatformPdfService());
        });
    }
}
