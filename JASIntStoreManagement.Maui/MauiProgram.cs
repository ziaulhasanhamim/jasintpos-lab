using JASIntStoreManagement.Maui.Pages;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Platform.Drawn.Skia;
using Platform.Maui.Themes.Skia;
using Shiny;

namespace JASIntStoreManagement.Maui;

public static class MauiProgram
{
    public static ReactorApplication<AppRootPage> CreateReactorApp(IServiceProvider sp)
    {
        var app = new ReactorApplication<AppRootPage>(sp)
        {
            UserAppTheme = PosColors.IsDark ? AppTheme.Dark : AppTheme.Light
        };
        app.UseTheme<PosTheme>();
        app.OnUnhandledException(e => System.Diagnostics.Debug.WriteLine(e.ExceptionObject));
        return app;
    }

    public static MauiApp CreateMauiApp(Action<MauiAppBuilder> configureHost)
    {
        var builder = MauiApp.CreateBuilder();
        configureHost(builder);

        builder
            .UseSkiaThemes()
            .UseShinyControls(cfg => cfg
                .UseAuroraTheme()
                .UsePageTransitions(
                    Shiny.Maui.Controls.PageTransitionType.FadeThrough,
                    duration: TimeSpan.FromMilliseconds(220)))
            .UseDrawnSkia()
            .UseShinyControlsDrawn();

        ConfigureServices(builder.Services);

        MauiReactor.Routing.RegisterRoute<BillViewerPage>();
        MauiReactor.Routing.RegisterRoute<DashboardPage>();
        MauiReactor.Routing.RegisterRoute<PosPage>();
        MauiReactor.Routing.RegisterRoute<CatalogPage>();
        MauiReactor.Routing.RegisterRoute<ReceivingPage>();
        MauiReactor.Routing.RegisterRoute<StockOperationsPage>();
        MauiReactor.Routing.RegisterRoute<Pages.FinancePage>();
        MauiReactor.Routing.RegisterRoute<PartiesPage>();
        MauiReactor.Routing.RegisterRoute<ReportsPage>();
        MauiReactor.Routing.RegisterRoute<AdminPage>();
        MauiReactor.Routing.RegisterRoute<AccountPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    public static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton(_ => new PosApiClient());
        services.AddSingleton(sp => new PosRealtimeClient(sp.GetRequiredService<PosApiClient>()));
        services.AddSingleton(sp => new ReceiptPrintService(
            sp.GetRequiredService<PosApiClient>(),
            sp.GetService<IPlatformPdfService>()));
    }
}
