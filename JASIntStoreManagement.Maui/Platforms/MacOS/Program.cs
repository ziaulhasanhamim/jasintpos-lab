using JASIntStoreManagement.Maui.Resources.Styles;
using Microsoft.Maui.Essentials.Skia.MacOS;
using Microsoft.Maui.Platform.Skia.MacOS;

namespace JASIntStoreManagement.Maui;

public sealed class MacPosApp : MacSkiaApplication
{
    protected override MauiApp CreateMauiApp()
    {
        PosSkiaTheme.Apply();
        return MauiProgram.CreateMauiApp(builder => builder
            .UseMauiAppSkiaMacOS(MauiProgram.CreateReactorApp)
            .UseSkiaMacOSEssentials());
    }
}

public static class Program
{
    public static void Main(string[] args) => MacSkiaApplication.Run<MacPosApp>(args);
}
