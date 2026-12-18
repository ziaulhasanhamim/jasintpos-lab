using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Pages;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using Microsoft.Extensions.Logging;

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

        builder.Services.AddSingleton<PosApiClient>();
        builder.Services.AddSingleton<PosRealtimeClient>();
        builder.Services.AddSingleton<ReceiptPrintService>();

#if MACCATALYST
        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping("HandCursor", (handler, _) =>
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
        Microsoft.Maui.Handlers.WebViewHandler.Mapper.AppendToMapping("LocalPdfAccess", (handler, view) =>
        {
            if (handler.PlatformView is WebKit.WKWebView wk &&
                view.Source is Microsoft.Maui.Controls.UrlWebViewSource urlSource &&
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
        Microsoft.Maui.Handlers.WebViewHandler.Mapper.AppendToMapping("LocalPdfAccess", (handler, view) =>
        {
            if (handler.PlatformView is WebKit.WKWebView wk &&
                view.Source is Microsoft.Maui.Controls.UrlWebViewSource urlSource &&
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
        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping("HandCursor", (handler, _) =>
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
