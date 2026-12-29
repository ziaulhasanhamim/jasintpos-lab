using JASIntStoreManagement.Maui.Models;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace JASIntStoreManagement.Maui.Services;

public interface IPlatformPdfService
{
    Task<IReadOnlyList<string>> RenderPdfPagesForPreviewAsync(string pdfPath, CancellationToken ct = default);
    Task<bool> TryPrintPdfAsync(string pdfPath, string jobName);
}

public sealed class ReceiptPrintService(PosApiClient api, IPlatformPdfService? platformPdf = null)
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

    public Task<IReadOnlyList<string>> RenderPdfPagesForPreviewAsync(string pdfPath, CancellationToken ct = default) =>
        platformPdf is null
            ? Task.FromResult<IReadOnlyList<string>>([])
            : platformPdf.RenderPdfPagesForPreviewAsync(pdfPath, ct);

    public async Task PrintPdfAsync(string pdfPath, string jobName)
    {
        if (platformPdf is not null && await platformPdf.TryPrintPdfAsync(pdfPath, jobName).ConfigureAwait(false))
        {
            return;
        }

        await OpenFileAsync(pdfPath, jobName).ConfigureAwait(false);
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
}
