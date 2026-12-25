using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Pages;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.HotReload;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;

namespace JASIntStoreManagement.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiReactorApp<AppRootPage>(app =>
            {
                app.UseTheme<PosTheme>();
            },
            unhandledExceptionAction: e =>
            {
                System.Diagnostics.Debug.WriteLine(e.ExceptionObject);
            });
#if DEBUG
        builder.UseMauiReactorHotReload();
#endif

        builder.Services.AddSingleton<PosApiClient>();
        builder.Services.AddSingleton<PosRealtimeClient>();
        builder.Services.AddSingleton<ReceiptPrintService>();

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

#if MACCATALYST
        ButtonHandler.Mapper.AppendToMapping("HandCursor", (handler, _) =>
        {
            if (handler.PlatformView is UIKit.UIView nativeView)
            {
                var hover = new UIKit.UIHoverGestureRecognizer(recognizer =>
                {
                    if (recognizer.State is UIKit.UIGestureRecognizerState.Began or UIKit.UIGestureRecognizerState.Changed)
                    {
                        CursorHelper.SetHand();
                    }
                    else if (recognizer.State is UIKit.UIGestureRecognizerState.Ended or UIKit.UIGestureRecognizerState.Cancelled)
                    {
                        CursorHelper.SetArrow();
                    }
                });
                nativeView.AddGestureRecognizer(hover);
            }
        });
        WebViewHandler.Mapper.AppendToMapping("LocalPdfAccess", (handler, view) =>
        {
            if (handler.PlatformView is WebKit.WKWebView wk &&
                view.Source is UrlWebViewSource urlSource &&
                !string.IsNullOrWhiteSpace(urlSource.Url) &&
                urlSource.Url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                var fileUrl = Foundation.NSUrl.FromString(urlSource.Url);
                var cacheDir = Foundation.NSUrl.FromFilename(FileSystem.CacheDirectory);
                if (fileUrl is not null)
                {
                    wk.LoadFileUrl(fileUrl, cacheDir);
                }
            }
        });
#elif IOS
        WebViewHandler.Mapper.AppendToMapping("LocalPdfAccess", (handler, view) =>
        {
            if (handler.PlatformView is WebKit.WKWebView wk &&
                view.Source is UrlWebViewSource urlSource &&
                !string.IsNullOrWhiteSpace(urlSource.Url) &&
                urlSource.Url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                var fileUrl = Foundation.NSUrl.FromString(urlSource.Url);
                var cacheDir = Foundation.NSUrl.FromFilename(FileSystem.CacheDirectory);
                if (fileUrl is not null)
                {
                    wk.LoadFileUrl(fileUrl, cacheDir);
                }
            }
        });
#elif WINDOWS
        ButtonHandler.Mapper.AppendToMapping("HandCursor", (handler, _) =>
        {
            CursorHelper.ApplyWindowsHandCursor(handler.PlatformView);
        });
#endif

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
