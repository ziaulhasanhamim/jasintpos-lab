using Android.Content;
using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using Android.Print;
using JASIntStoreManagement.Maui.Services;

namespace JASIntStoreManagement.Maui;

public sealed class AndroidPlatformPdfService : IPlatformPdfService
{
    public Task<IReadOnlyList<string>> RenderPdfPagesForPreviewAsync(string pdfPath, CancellationToken ct = default) =>
        Task.Run<IReadOnlyList<string>>(() =>
        {
            var pages = new List<string>();
            using var fd = ParcelFileDescriptor.Open(new Java.IO.File(pdfPath), ParcelFileMode.ReadOnly);
            if (fd is null) return pages;

            using var renderer = new PdfRenderer(fd);
            var prefix = System.IO.Path.GetFileNameWithoutExtension(pdfPath);
            for (var i = 0; i < renderer.PageCount; i++)
            {
                ct.ThrowIfCancellationRequested();
                using var page = renderer.OpenPage(i);
                var scale = page.Width < 350 ? 3 : 2;
                var width = Math.Max(1, page.Width * scale);
                var height = Math.Max(1, page.Height * scale);
                using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
                if (bitmap is null) continue;
                using var canvas = new Canvas(bitmap);
                canvas.DrawColor(Android.Graphics.Color.White);
                page.Render(bitmap, null, null, PdfRenderMode.ForDisplay);
                var outPath = System.IO.Path.Combine(FileSystem.CacheDirectory, $"{prefix}_p{i}.png");
                using var fs = File.Create(outPath);
                bitmap.Compress(Bitmap.CompressFormat.Png!, 95, fs);
                pages.Add(outPath);
            }
            return pages;
        }, ct);

    public async Task<bool> TryPrintPdfAsync(string pdfPath, string jobName)
    {
        var printed = false;
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
            var printManager = activity?.GetSystemService(Context.PrintService) as PrintManager;
            if (printManager is null) return;
            printManager.Print(jobName, new PdfFilePrintDocumentAdapter(pdfPath, jobName), null);
            printed = true;
        });
        return printed;
    }

    private sealed class PdfFilePrintDocumentAdapter(string pdfPath, string jobName) : PrintDocumentAdapter
    {
        public override void OnLayout(
            PrintAttributes? oldAttributes,
            PrintAttributes? newAttributes,
            CancellationSignal? cancellationSignal,
            LayoutResultCallback? callback,
            Bundle? extras)
        {
            if (cancellationSignal?.IsCanceled == true)
            {
                callback?.OnLayoutCancelled();
                return;
            }

            var info = new PrintDocumentInfo.Builder(jobName)
                .SetContentType(PrintContentType.Document)
                .Build();
            callback?.OnLayoutFinished(info, true);
        }

        public override void OnWrite(
            PageRange[]? pages,
            ParcelFileDescriptor? destination,
            CancellationSignal? cancellationSignal,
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
                callback?.OnWriteFinished([PageRange.AllPages!]);
            }
            catch (Exception ex)
            {
                callback?.OnWriteFailed(ex.Message);
            }
        }
    }
}
