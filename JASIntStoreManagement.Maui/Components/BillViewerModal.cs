using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Microsoft.Extensions.DependencyInjection;

namespace JASIntStoreManagement.Maui.Components;

public sealed class BillViewerModal(
    int billId,
    string currency,
    Action onClose,
    Action<SaleBill>? onVoided = null,
    Action<SaleBill>? onExchange = null,
    bool isCompact = false,
    string initialFormat = "a4") : HookComponent
{
    public override VisualNode Render()
    {
        var api = Services.GetRequiredService<PosApiClient>();
        var printService = Services.GetRequiredService<ReceiptPrintService>();

        var (format, setFormat) = UseState(string.IsNullOrWhiteSpace(initialFormat) ? "a4" : initialFormat);
        var (bill, setBill) = UseState<SaleBill?>(null);
        var (htmlContent, setHtmlContent) = UseState<string?>(null);
        var (thermalText, setThermalText) = UseState<string?>(null);
        var (loading, setLoading) = UseState(true);
        var (voidReason, setVoidReason) = UseState("");
        var (busy, setBusy) = UseState(false);
        var (error, setError) = UseState<string?>(null);
        var (notice, setNotice) = UseState<string?>(null);
        var (reloadTick, setReloadTick) = UseState(0);

        UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = LoadBillDataAsync(api, printService, billId, format, setBill, setHtmlContent, setThermalText, setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, billId, format, reloadTick);

        var title = bill is not null ? $"Invoice {bill.Number}" : $"Invoice #{billId}";

        var controls = ScrollView(
            HStack(
                PosUi.ChipButton("Full A4 Invoice", format == "a4", () => setFormat("a4")),
                PosUi.ChipButton("80mm Thermal HTML", format == "thermal", () => setFormat("thermal")),
                PosUi.ChipButton("80mm Text", format == "text80", () => setFormat("text80")),
                PosUi.ChipButton("58mm Text", format == "text58", () => setFormat("text58"))
            ).Spacing(6)
        ).Orientation(ScrollOrientation.Horizontal);

        VisualNode preview;
        if (loading)
        {
            preview = PosUi.LoadingBox("Generating bill from server…");
        }
        else if (format is "a4" or "thermal" && !string.IsNullOrWhiteSpace(htmlContent))
        {
            preview = Border(
                new MauiReactor.WebView()
                    .Source(new MauiControls.HtmlWebViewSource { Html = htmlContent })
                    .HeightRequest(isCompact ? 340 : 420)
            )
            .StrokeShape(new RoundRectangle().CornerRadius(10))
            .Stroke(PosColors.Border)
            .StrokeThickness(1)
            .BackgroundColor(Colors.White);
        }
        else if (!string.IsNullOrWhiteSpace(thermalText))
        {
            preview = Border(
                new MauiReactor.Label(thermalText)
                    .FontFamily("Courier")
                    .FontSize(12)
                    .TextColor(PosColors.TextPrimary)
            )
            .StrokeShape(new RoundRectangle().CornerRadius(10))
            .Stroke(PosColors.Border)
            .StrokeThickness(1)
            .BackgroundColor(PosColors.SurfaceMuted)
            .Padding(12);
        }
        else
        {
            preview = PosUi.EmptyCard("Bill preview unavailable", "Try refreshing or opening another format.");
        }

        var actionRow = FlexLayout(
            PosUi.PrimaryButton("Print / Open Browser", () => _ = OpenBrowserAsync(api, printService, billId, bill?.Number ?? $"INV-{billId}", format, setError, setNotice), !loading && bill is not null && bill.IsVoided != true)
                .Margin(0, 0, 6, 6),
            PosUi.SecondaryButton("Copy Text", () => _ = CopyTextAsync(printService, billId, setNotice, setError), bill is not null)
                .Margin(0, 0, 6, 6),
            PosUi.SecondaryButton("Share", () => _ = ShareAsync(api, printService, billId, bill?.Number ?? $"INV-{billId}", format, setError), bill is not null)
                .Margin(0, 0, 6, 6),
            onExchange is not null && bill is not null && !bill.IsVoided
                ? PosUi.SecondaryButton("Exchange / Return", () => onExchange(bill)).Margin(0, 0, 6, 6)
                : BoxView().WidthRequest(0)
        ).Wrap(Microsoft.Maui.Layouts.FlexWrap.Wrap);

        var body = VStack(
            controls,
            error is not null ? PosUi.Banner(error, true, () => setError(null)) : BoxView().HeightRequest(0),
            notice is not null ? PosUi.Banner(notice, false, () => setNotice(null)) : BoxView().HeightRequest(0),
            preview,
            actionRow
        ).Spacing(10);

        if (bill is not null && bill.CanVoid && !bill.IsVoided)
        {
            body.Add(PosUi.Card(new VStack
            {
                Label($"Void Invoice ({PosFormat.Money(bill.Total, currency)})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.DangerText),
                PosUi.InputField("Void Reason", voidReason, setVoidReason, "Enter reason (e.g. customer cancelled)"),
                PosUi.PrimaryButton(busy ? "Voiding…" : "Void Invoice", () => _ = VoidBillAsync(api, bill, voidReason, setBusy, setError, setNotice, setVoidReason, setBill, onVoided, setReloadTick, reloadTick), !busy, PosColors.Danger)
            }.Spacing(8), padding: new Thickness(12), background: PosColors.DangerSoft, stroke: PosColors.DangerBorder));
        }

        return PosUi.ModalOverlay(body, onClose, title, isCompact, maxWidth: isCompact ? 580 : 860);
    }

    private static async Task LoadBillDataAsync(
        PosApiClient api,
        ReceiptPrintService printService,
        int billId,
        string format,
        Action<SaleBill?> setBill,
        Action<string?> setHtml,
        Action<string?> setText,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            var billTask = api.GetBillAsync(billId, ct);
            if (format is "a4" or "thermal")
            {
                var htmlTask = printService.LoadInvoiceHtmlAsync(billId, format, ct);
                await Task.WhenAll(billTask, htmlTask).ConfigureAwait(false);
                if (!ct.IsCancellationRequested)
                {
                    setBill(billTask.Result);
                    setHtml(htmlTask.Result);
                }
            }
            else
            {
                var width = format == "text58" ? 58 : 80;
                var txtTask = printService.LoadThermalTextAsync(billId, width, ct);
                await Task.WhenAll(billTask, txtTask).ConfigureAwait(false);
                if (!ct.IsCancellationRequested)
                {
                    setBill(billTask.Result);
                    setText(txtTask.Result.Text);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) setError(ex.Message);
        }
        finally
        {
            if (!ct.IsCancellationRequested) setLoading(false);
        }
    }

    private static async Task OpenBrowserAsync(PosApiClient api, ReceiptPrintService ps, int billId, string number, string format, Action<string?> setError, Action<string?> setNotice)
    {
        try
        {
            var htmlFormat = format == "thermal" || format == "text80" || format == "text58" ? "thermal" : "a4";
            var html = await api.GetBillInvoiceHtmlAsync(billId, htmlFormat);
            await ps.OpenHtmlInBrowserAsync(number, html);
            setNotice($"Opened {number} ({htmlFormat.ToUpperInvariant()}) for printing.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task CopyTextAsync(ReceiptPrintService ps, int billId, Action<string?> setNotice, Action<string?> setError)
    {
        try
        {
            var txt = await ps.LoadThermalTextAsync(billId, 80);
            await ps.CopyReceiptAsync(txt.Text);
            setNotice("Receipt copied to clipboard.");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task ShareAsync(PosApiClient api, ReceiptPrintService ps, int billId, string number, string format, Action<string?> setError)
    {
        try
        {
            if (format is "a4" or "thermal")
            {
                var html = await api.GetBillInvoiceHtmlAsync(billId, format);
                var safeName = string.Concat(number.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));
                await ps.ShareTextFileAsync($"Invoice_{safeName}.html", html, $"Invoice {number}");
            }
            else
            {
                var txt = await ps.LoadThermalTextAsync(billId, format == "text58" ? 58 : 80);
                await ps.ShareReceiptAsync(number, txt.Text);
            }
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task VoidBillAsync(
        PosApiClient api, SaleBill bill, string reason,
        Action<bool> setBusy, Action<string?> setError, Action<string?> setNotice, Action<string> setReason,
        Action<SaleBill?> setBill, Action<SaleBill>? onVoided, Action<int> setTick, int tick)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            setError("Enter a void reason first.");
            return;
        }
        setBusy(true);
        try
        {
            var updated = await api.VoidSaleAsync(bill.Id, new VoidSaleRequest(reason.Trim(), bill.Revision));
            setBill(updated);
            setReason("");
            setTick(tick + 1);
            setNotice($"Invoice {bill.Number} voided.");
            onVoided?.Invoke(updated);
        }
        catch (Exception ex) { setError(ex.Message); }
        finally { setBusy(false); }
    }
}
