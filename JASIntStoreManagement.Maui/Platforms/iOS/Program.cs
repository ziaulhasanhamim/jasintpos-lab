using JASIntStoreManagement.Maui.Resources.Styles;
using Microsoft.Maui.Platform.Skia.iOS;

namespace JASIntStoreManagement.Maui;

public sealed class IosPosApp : IosSkiaApplication
{
    protected override MauiApp CreateMauiApp()
    {
        PosSkiaTheme.Apply();
        return MauiProgram.CreateMauiApp(builder => builder
            .UseMauiAppSkiaIos(MauiProgram.CreateReactorApp));
    }
}

public static class Program
{
    public static void Main(string[] args) => IosSkiaApplication.Run<IosPosApp>(args);
}
