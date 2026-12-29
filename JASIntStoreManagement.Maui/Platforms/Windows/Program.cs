using JASIntStoreManagement.Maui.Resources.Styles;
using Microsoft.Maui.Essentials.Skia.Windows;
using Microsoft.Maui.Platform.Skia.Windows;

namespace JASIntStoreManagement.Maui;

public sealed class WindowsPosApp : WindowsSkiaApplication
{
    protected override MauiApp CreateMauiApp()
    {
        PosSkiaTheme.Apply();
        return MauiProgram.CreateMauiApp(builder => builder
            .UseMauiAppSkiaWindows(MauiProgram.CreateReactorApp)
            .UseSkiaWindowsEssentials());
    }
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args) => WindowsSkiaApplication.Run<WindowsPosApp>(args);
}
