using JASIntStoreManagement.Maui.Models;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace JASIntStoreManagement.Maui.Services;

public sealed class ReceiptPrintService(PosApiClient api)
{
    public async Task<string> LoadInvoicePdfFileAsync(int billId, string format = "a4", CancellationToken ct = default)
    {
        var bytes = await api.GetBillPdfAsync(billId, format, ct).ConfigureAwait(false);
        var normalized = string.Equals(format, "thermal", StringComparison.OrdinalIgnoreCase) ? "thermal" : "a4";
        var file = Path.Combine(FileSystem.CacheDirectory, $"JAS_Invoice_{billId}_{normalized}.pdf");
        await File.WriteAllBytesAsync(file, bytes, ct).ConfigureAwait(false);
        return file;
    }

    public async Task<string> LoadBarcodeLabelsPdfFileAsync(
        IReadOnlyList<int> ids,
        int copies = 1,
        string size = "40x25",
        CancellationToken ct = default)
    {
        var bytes = await api.GetBarcodeLabelsPdfAsync(ids, copies, size, ct).ConfigureAwait(false);
        var safeSize = string.Concat(size.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        var file = Path.Combine(FileSystem.CacheDirectory, $"JAS_BarcodeLabels_{safeSize}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.pdf");
        await File.WriteAllBytesAsync(file, bytes, ct).ConfigureAwait(false);
        return file;
    }

    public Task<IReadOnlyList<string>> RenderPdfPagesForPreviewAsync(string pdfPath, CancellationToken ct = default)
    {
#if ANDROID
        return Task.Run<IReadOnlyList<string>>(() =>
        {
            var pages = new List<string>();
            using var fd = Android.OS.ParcelFileDescriptor.Open(new Java.IO.File(pdfPath), Android.OS.ParcelFileMode.ReadOnly);
            if (fd is null) return pages;

            using var renderer = new Android.Graphics.Pdf.PdfRenderer(fd);
            var prefix = Path.GetFileNameWithoutExtension(pdfPath);
            for (var i = 0; i < renderer.PageCount; i++)
            {
                ct.ThrowIfCancellationRequested();
                using var page = renderer.OpenPage(i);
                var scale = page.Width < 350 ? 3 : 2;
                var width = Math.Max(1, page.Width * scale);
                var height = Math.Max(1, page.Height * scale);
                using var bitmap = Android.Graphics.Bitmap.CreateBitmap(width, height, Android.Graphics.Bitmap.Config.Argb8888!);
                if (bitmap is null) continue;
                using var canvas = new Android.Graphics.Canvas(bitmap);
                canvas.DrawColor(Android.Graphics.Color.White);
                page.Render(bitmap, null, null, Android.Graphics.Pdf.PdfRenderMode.ForDisplay);
                var outPath = Path.Combine(FileSystem.CacheDirectory, $"{prefix}_p{i}.png");
                using var fs = File.Create(outPath);
                bitmap.Compress(Android.Graphics.Bitmap.CompressFormat.Png!, 95, fs);
                pages.Add(outPath);
            }
            return pages;
        }, ct);
#else
        return Task.FromResult<IReadOnlyList<string>>([]);
#endif
    }

    public async Task PrintPdfAsync(string pdfPath, string jobName)
    {
#if MACCATALYST || IOS
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            var controller = UIKit.UIPrintInteractionController.SharedPrintController;
            var info = UIKit.UIPrintInfo.PrintInfo;
            info.JobName = jobName;
            info.OutputType = UIKit.UIPrintInfoOutputType.General;
            controller.PrintInfo = info;
            controller.PrintingItem = Foundation.NSUrl.FromFilename(pdfPath);
            controller.Present(true, (_, _, _) => { });
        });
#elif ANDROID
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            var activity = Platform.CurrentActivity;
            var printManager = activity?.GetSystemService(Android.Content.Context.PrintService) as Android.Print.PrintManager;
            if (printManager is null)
            {
                _ = Launcher.Default.OpenAsync(new OpenFileRequest { Title = jobName, File = new ReadOnlyFile(pdfPath) });
                return;
            }
            printManager.Print(jobName, new PdfFilePrintDocumentAdapter(pdfPath, jobName), null);
        });
#else
        await OpenFileAsync(pdfPath, jobName);
#endif
    }

    public Task<string> LoadInvoiceHtmlAsync(int billId, string format = "a4", CancellationToken ct = default) =>
        api.GetBillInvoiceHtmlAsync(billId, format, ct);

    public async Task<ReceiptTextResponse> LoadThermalTextAsync(int billId, int widthMm = 80, CancellationToken ct = default)
    {
        var resp = await api.GetReceiptTextAsync(billId, widthMm, ct).ConfigureAwait(false);
        return resp ?? throw new PosApiException("Receipt text could not be loaded.");
    }

    public async Task CopyReceiptAsync(string text)
    {
        await Clipboard.Default.SetTextAsync(text);
    }

    public Task OpenFileAsync(string filePath, string title) =>
        Launcher.Default.OpenAsync(new OpenFileRequest
        {
            Title = title,
            File = new ReadOnlyFile(filePath)
        });

    public Task ShareFileAsync(string filePath, string title) =>
        Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = title,
            File = new ShareFile(filePath)
        });

    public async Task OpenHtmlInBrowserAsync(string receiptNumber, string html)
    {
        var safeName = string.Concat(receiptNumber.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));
        var file = Path.Combine(FileSystem.CacheDirectory, $"Invoice_{safeName}.html");
        await File.WriteAllTextAsync(file, html);
        await OpenFileAsync(file, $"Invoice {receiptNumber}");
    }

    public async Task ShareReceiptAsync(string receiptNumber, string text)
    {
        var safeName = string.Concat(receiptNumber.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));
        var file = Path.Combine(FileSystem.CacheDirectory, $"Receipt_{safeName}.txt");
        await File.WriteAllTextAsync(file, text);
        await ShareFileAsync(file, $"Receipt {receiptNumber}");
    }

    public async Task ShareBinaryFileAsync(string filename, byte[] bytes, string title)
    {
        var file = Path.Combine(FileSystem.CacheDirectory, filename);
        await File.WriteAllBytesAsync(file, bytes);
        await ShareFileAsync(file, title);
    }

    public async Task ShareTextFileAsync(string filename, string content, string title)
    {
        var file = Path.Combine(FileSystem.CacheDirectory, filename);
        await File.WriteAllTextAsync(file, content);
        await ShareFileAsync(file, title);
    }

#if ANDROID
    private sealed class PdfFilePrintDocumentAdapter(string pdfPath, string jobName) : Android.Print.PrintDocumentAdapter
    {
        public override void OnLayout(
            Android.Print.PrintAttributes? oldAttributes,
            Android.Print.PrintAttributes? newAttributes,
            Android.OS.CancellationSignal? cancellationSignal,
            LayoutResultCallback? callback,
            Android.OS.Bundle? extras)
        {
            if (cancellationSignal?.IsCanceled == true)
            {
                callback?.OnLayoutCancelled();
                return;
            }

            var info = new Android.Print.PrintDocumentInfo.Builder(jobName)
                .SetContentType(Android.Print.PrintContentType.Document)
                .Build();
            callback?.OnLayoutFinished(info, true);
        }

        public override void OnWrite(
            Android.Print.PageRange[]? pages,
            Android.OS.ParcelFileDescriptor? destination,
            Android.OS.CancellationSignal? cancellationSignal,
            WriteResultCallback? callback)
        {
            try
            {
                if (destination is null)
                {
                    callback?.OnWriteFailed("No destination descriptor.");
                    return;
                }

                using var input = File.OpenRead(pdfPath);
                using var output = new Java.IO.FileOutputStream(destination.FileDescriptor);
                var buffer = new byte[8192];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (cancellationSignal?.IsCanceled == true)
                    {
                        callback?.OnWriteCancelled();
                        return;
                    }
                    output.Write(buffer, 0, read);
                }
                callback?.OnWriteFinished([Android.Print.PageRange.AllPages!]);
            }
            catch (Exception ex)
            {
                callback?.OnWriteFailed(ex.Message);
            }
        }
    }
#endif
}
