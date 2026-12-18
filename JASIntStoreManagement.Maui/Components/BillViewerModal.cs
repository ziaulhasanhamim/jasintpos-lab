using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;

namespace JASIntStoreManagement.Maui.Components;

public sealed partial class BillViewerModal : HookComponent
{
    [Inject] private readonly PosApiClient _api;
    [Inject] private readonly ReceiptPrintService _printService;

    [Prop] private int _billId;
    [Prop] private string _currency = "BDT";
    [Prop] private Action? _onClose;
    [Prop] private Action<SaleBill>? _onVoided;
    [Prop] private Action<SaleBill>? _onExchange;
    [Prop] private bool _isCompact;
    [Prop] private string _initialFormat = "a4";
    [Prop] private bool _embeddedInPage;

    public override VisualNode Render()
    {
        var (format, setFormat) = UseState(string.IsNullOrWhiteSpace(_initialFormat) ? "a4" : _initialFormat);
        var (bill, setBill) = UseState<SaleBill?>(null);
        var (pdfPath, setPdfPath) = UseState<string?>(null);
        var (androidPages, setAndroidPages) = UseState<IReadOnlyList<string>>([]);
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
            _ = LoadBillDataAsync(
                _api, _printService, _billId, format,
                setBill, setPdfPath, setAndroidPages, setThermalText,
                setLoading, setError, cts.Token);
            return () => cts.Cancel();
        }, _billId, format, reloadTick);

        var title = bill is not null ? $"Invoice #{bill.Id} ({bill.Number})" : $"Invoice #{_billId}";

        var controls = ScrollView(
            HStack(
                PosUi.ChipButton("Full A4 Invoice (PDF)", format == "a4", () => setFormat("a4")),
                PosUi.ChipButton("80mm Thermal (PDF)", format == "thermal", () => setFormat("thermal")),
                PosUi.ChipButton("80mm Text", format == "text80", () => setFormat("text80")),
                PosUi.ChipButton("58mm Text", format == "text58", () => setFormat("text58"))
            ).Spacing(6)
        ).Orientation(ScrollOrientation.Horizontal);

        VisualNode preview;
        if (loading)
        {
            preview = PosUi.LoadingBox("Generating PDF invoice from server…");
        }
        else if (format is "a4" or "thermal" && !string.IsNullOrWhiteSpace(pdfPath))
        {
            if (androidPages.Count > 0)
            {
                var pagesStack = new MauiReactor.VStack().Spacing(8);
                foreach (var imgPath in androidPages)
                {
                    pagesStack.Add(Border(
                        Image(MauiControls.ImageSource.FromFile(imgPath)).Aspect(Aspect.AspectFit)
                    )
                    .StrokeShape(new RoundRectangle().CornerRadius(8))
                    .Stroke(PosColors.Border)
                    .StrokeThickness(1)
                    .BackgroundColor(Colors.White));
                }

                preview = ScrollView(pagesStack).HeightRequest(_embeddedInPage ? (_isCompact ? 420 : 560) : (_isCompact ? 340 : 440));
            }
            else
            {
                preview = Border(
                    new MauiReactor.WebView()
                        .Source(new MauiControls.UrlWebViewSource { Url = new Uri(pdfPath).AbsoluteUri })
                        .HeightRequest(_embeddedInPage ? (_isCompact ? 420 : 560) : (_isCompact ? 360 : 460))
                )
                .StrokeShape(new RoundRectangle().CornerRadius(10))
                .Stroke(PosColors.Border)
                .StrokeThickness(1)
                .BackgroundColor(Colors.White);
            }
        }
        else if (!string.IsNullOrWhiteSpace(thermalText))
        {
            preview = Border(
                ScrollView(
                    new MauiReactor.Label(thermalText)
                        .FontFamily("Courier")
                        .FontSize(12)
                        .TextColor(PosColors.TextPrimary)
                ).HeightRequest(_isCompact ? 320 : 440)
            )
            .StrokeShape(new RoundRectangle().CornerRadius(10))
            .Stroke(PosColors.Border)
            .StrokeThickness(1)
            .BackgroundColor(PosColors.SurfaceMuted)
            .Padding(12);
        }
        else
        {
            preview = PosUi.EmptyCard("PDF preview unavailable", "Try refreshing or tapping Open PDF.");
        }

        var canPrintOrShare = !loading && bill is not null && !bill.IsVoided;
        var actionRow = FlexLayout(
            PosUi.PrimaryButton("Print PDF", () => _ = PrintPdfAsync(_printService, _billId, bill?.Number ?? $"INV-{_billId}", format, pdfPath, setError, setNotice), canPrintOrShare)
                .Margin(0, 0, 6, 6),
            PosUi.SecondaryButton("Open PDF", () => _ = OpenPdfAsync(_printService, _billId, bill?.Number ?? $"INV-{_billId}", format, pdfPath, setError, setNotice), !loading && bill is not null)
                .Margin(0, 0, 6, 6),
            PosUi.SecondaryButton("Share PDF", () => _ = ShareAsync(_printService, _billId, bill?.Number ?? $"INV-{_billId}", format, pdfPath, setError), bill is not null)
                .Margin(0, 0, 6, 6),
            PosUi.SecondaryButton("Copy Text", () => _ = CopyTextAsync(_printService, _billId, setNotice, setError), bill is not null)
                .Margin(0, 0, 6, 6),
            _onExchange is not null && bill is not null && !bill.IsVoided
                ? PosUi.SecondaryButton("Exchange / Return", () => _onExchange(bill)).Margin(0, 0, 6, 6)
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
                Label($"Void Invoice ({PosFormat.Money(bill.Total, _currency)})").FontSize(13).FontAttributes(FontAttributes.Bold).TextColor(PosColors.DangerText),
                PosUi.InputField("Void Reason", voidReason, setVoidReason, "Enter reason (e.g. customer cancelled)"),
                PosUi.PrimaryButton(busy ? "Voiding…" : "Void Invoice", () => _ = VoidBillAsync(_api, bill, voidReason, setBusy, setError, setNotice, setVoidReason, setBill, _onVoided, setReloadTick, reloadTick), !busy, PosColors.Danger)
            }.Spacing(8), padding: new Thickness(12), background: PosColors.DangerSoft, stroke: PosColors.DangerBorder));
        }

        if (_embeddedInPage)
        {
            return ScrollView(
                VStack(
                    Grid("Auto", "*,Auto",
                        Label(title).FontSize(_isCompact ? 18 : 22).FontAttributes(FontAttributes.Bold).TextColor(PosColors.TextPrimary).VCenter().GridColumn(0),
                        _onClose is not null
                            ? PosUi.SecondaryButton("← Back", _onClose).GridColumn(1)
                            : BoxView().WidthRequest(0).GridColumn(1)
                    ),
                    body
                ).Spacing(12).Padding(_isCompact ? 14 : 22)
            );
        }

        return PosUi.ModalOverlay(body, () => _onClose?.Invoke(), title, _isCompact, maxWidth: _isCompact ? 580 : 900);
    }

    private static async Task LoadBillDataAsync(
        PosApiClient api,
        ReceiptPrintService printService,
        int billId,
        string format,
        Action<SaleBill?> setBill,
        Action<string?> setPdfPath,
        Action<IReadOnlyList<string>> setAndroidPages,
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
                var pdfTask = printService.LoadInvoicePdfFileAsync(billId, format, ct);
                await Task.WhenAll(billTask, pdfTask).ConfigureAwait(false);
                var renderedPages = await printService.RenderPdfPagesForPreviewAsync(pdfTask.Result, ct).ConfigureAwait(false);
                if (!ct.IsCancellationRequested)
                {
                    setBill(billTask.Result);
                    setPdfPath(pdfTask.Result);
                    setAndroidPages(renderedPages);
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
                    setPdfPath(null);
                    setAndroidPages([]);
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

    private static async Task<string> EnsurePdfPathAsync(ReceiptPrintService ps, int billId, string format, string? currentPath)
    {
        var pdfFormat = format is "thermal" or "text80" or "text58" ? "thermal" : "a4";
        if (!string.IsNullOrWhiteSpace(currentPath) && File.Exists(currentPath) &&
            currentPath.EndsWith($"_{pdfFormat}.pdf", StringComparison.OrdinalIgnoreCase))
        {
            return currentPath;
        }
        return await ps.LoadInvoicePdfFileAsync(billId, pdfFormat);
    }

    private static async Task PrintPdfAsync(
        ReceiptPrintService ps,
        int billId,
        string number,
        string format,
        string? currentPath,
        Action<string?> setError,
        Action<string?> setNotice)
    {
        try
        {
            var path = await EnsurePdfPathAsync(ps, billId, format, currentPath);
            await ps.PrintPdfAsync(path, $"JAS Invoice {number}");
            setNotice($"Opened system print dialog for Invoice {number} (PDF).");
        }
        catch (Exception ex) { setError(ex.Message); }
    }

    private static async Task OpenPdfAsync(
        ReceiptPrintService ps,
        int billId,
        string number,
        string format,
        string? currentPath,
        Action<string?> setError,
        Action<string?> setNotice)
    {
        try
        {
            var path = await EnsurePdfPathAsync(ps, billId, format, currentPath);
            await ps.OpenFileAsync(path, $"Invoice {number}");
            setNotice($"Opened {System.IO.Path.GetFileName(path)}.");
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

    private static async Task ShareAsync(
        ReceiptPrintService ps,
        int billId,
        string number,
        string format,
        string? currentPath,
        Action<string?> setError)
    {
        try
        {
            if (format is "text80" or "text58")
            {
                var txt = await ps.LoadThermalTextAsync(billId, format == "text58" ? 58 : 80);
                await ps.ShareReceiptAsync(number, txt.Text);
            }
            else
            {
                var path = await EnsurePdfPathAsync(ps, billId, format, currentPath);
                await ps.ShareFileAsync(path, $"Invoice {number}.pdf");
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
