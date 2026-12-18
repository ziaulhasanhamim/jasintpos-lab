using JASIntStoreManagement.Maui.Models;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace JASIntStoreManagement.Maui.Services;

public sealed class ReceiptPrintService(PosApiClient api)
{
    public async Task<ReceiptTextResponse> LoadThermalTextAsync(int billId, int widthMm = 80, CancellationToken ct = default)
    {
        var resp = await api.GetReceiptTextAsync(billId, widthMm, ct);
        return resp ?? throw new PosApiException("Receipt text could not be loaded.");
    }

    public async Task CopyReceiptAsync(string text)
    {
        await Clipboard.Default.SetTextAsync(text);
    }

    public async Task ShareReceiptAsync(string receiptNumber, string text)
    {
        var safeName = string.Concat(receiptNumber.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));
        var file = Path.Combine(FileSystem.CacheDirectory, $"Receipt_{safeName}.txt");
        await File.WriteAllTextAsync(file, text);
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"Receipt {receiptNumber}",
            File = new ShareFile(file)
        });
    }

    public async Task ShareTextFileAsync(string filename, string content, string title)
    {
        var file = Path.Combine(FileSystem.CacheDirectory, filename);
        await File.WriteAllTextAsync(file, content);
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = title,
            File = new ShareFile(file)
        });
    }
}
