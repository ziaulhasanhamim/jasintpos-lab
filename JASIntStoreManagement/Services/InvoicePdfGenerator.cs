using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Shared.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace JASIntStoreManagement.Services;

public static class InvoicePdfGenerator
{
    static InvoicePdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private static byte[]? LoadLogoBytes()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "wwwroot", "images", "jas-logo-icon.png"),
            Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "jas-logo-icon.png"),
            Path.Combine(Directory.GetCurrentDirectory(), "JASIntStoreManagement", "wwwroot", "images", "jas-logo-icon.png")
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return File.ReadAllBytes(path);
            }
        }
        return null;
    }

    private static string ExtractCleanSvg(string rawSvg)
    {
        var idx = rawSvg.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
        var clean = idx >= 0 ? rawSvg[idx..] : rawSvg;
        if (!clean.Contains("viewBox=", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean.Replace("<svg ", "<svg viewBox=\"0 0 300 65\" ", StringComparison.Ordinal);
        }
        return clean;
    }

    public static byte[] GenerateSalePdf(
        SaleBill data,
        AppCustomizationSettings settings,
        IConfiguration? configuration,
        bool thermal)
    {
        var logoBytes = LoadLogoBytes();
        var storeName = FirstNonEmpty(settings.StoreName, configuration?["StoreName"], "JAS International");
        var address = FirstNonEmpty(settings.StoreAddress, configuration?["Store:Address"], "Khulna Shopping Complex, Shop 40/41, 3rd Floor");
        var city = FirstNonEmpty(settings.StoreCity, configuration?["Store:City"], "Khulna 9100, Bangladesh");
        var phone = FirstNonEmpty(settings.StorePhone, configuration?["Store:Phone"], "01711465078");
        var email = FirstNonEmpty(settings.StoreEmail, configuration?["Store:Email"], "info@jasinternational.com.bd");
        var website = FirstNonEmpty(settings.StoreWebsite, configuration?["Store:Website"], "www.jasinternational.com.bd");
        var footer = FirstNonEmpty(settings.InvoiceFooter, configuration?["Store:InvoiceFooter"], AppSettingsService.DefaultInvoiceFooter);
        var showBreakdown = settings.ShowPaymentBreakdownOnBill;
        var localTime = data.At.ToBusinessTime(configuration);

        if (thermal)
        {
            return GenerateThermalReceiptPdf(
                data, storeName, address, city, phone, email, website, footer, showBreakdown, localTime, logoBytes);
        }

        return GenerateA4InvoicePdf(
            data, storeName, address, city, phone, email, website, footer, showBreakdown, localTime, logoBytes);
    }

    private static byte[] GenerateA4InvoicePdf(
        SaleBill data,
        string storeName,
        string address,
        string city,
        string phone,
        string email,
        string website,
        string footer,
        bool showBreakdown,
        DateTimeOffset localTime,
        byte[]? logoBytes)
    {
        var totalQty = data.Lines.Sum(l => l.Quantity);
        var collectedPayments = data.Payments
            .Where(p => p.Method != PaymentMethod.CashOnDelivery)
            .GroupBy(p => p.Method)
            .Select(g => new { Method = g.Key, Amount = g.Sum(x => x.Amount) })
            .Where(g => g.Amount != 0)
            .ToArray();
        var collectedPaid = collectedPayments.Sum(p => p.Amount);
        var codAmount = data.IsPendingDelivery
            ? data.PendingCodAmount
            : data.Payments.Where(p => p.Method == PaymentMethod.CashOnDelivery).Sum(p => p.Amount);
        var presentDue = data.IsPendingDelivery
            ? Math.Max(0m, data.Total + data.PreviousDue - collectedPaid - codAmount)
            : (data.IsDeliveryReturned || data.IsVoided)
                ? data.PreviousDue
                : data.Total + data.PreviousDue - data.Paid;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28, Unit.Point);
                page.PageColor("#FFFFFF");
                page.DefaultTextStyle(x => x.FontSize(9).FontColor("#1E293B"));

                page.Content().Column(col =>
                {
                    col.Spacing(0);

                    if (data.IsVoided)
                    {
                        col.Item().PaddingBottom(10).Border(1.5f).BorderColor("#DC2626").Background("#FEF2F2").Padding(6)
                            .AlignCenter().Text("*** VOIDED TRANSACTION ***").Bold().FontSize(10).FontColor("#B91C1C");
                    }
                    else if (data.IsPendingDelivery)
                    {
                        col.Item().PaddingBottom(10).Border(1).BorderColor("#F59E0B").Background("#FFFBEB").Padding(6)
                            .AlignCenter().Text("PENDING DELIVERY (IN TRANSIT)").Bold().FontSize(9.5f).FontColor("#92400E");
                    }
                    else if (data.IsDeliveryReturned)
                    {
                        col.Item().PaddingBottom(10).Border(1).BorderColor("#FDA4AF").Background("#FFF1F2").Padding(6)
                            .AlignCenter().Text("DELIVERY RETURNED (RTO)").Bold().FontSize(9.5f).FontColor("#9F1239");
                    }

                    // Top Header: Brand Logo + Store Contact Details
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(3).Row(left =>
                        {
                            if (logoBytes is not null)
                            {
                                left.ConstantItem(46).Height(46).Image(logoBytes).FitArea();
                                left.ConstantItem(10);
                            }
                            left.RelativeItem().Column(brand =>
                            {
                                brand.Item().Text(storeName.ToUpperInvariant()).FontSize(19).ExtraBold().FontColor("#0F172A");
                                if (!string.IsNullOrWhiteSpace(website))
                                {
                                    brand.Item().PaddingTop(1).Text(website).FontSize(8.5f).SemiBold().FontColor("#0284C7");
                                }
                            });
                        });

                        row.RelativeItem(2).AlignRight().Column(right =>
                        {
                            right.Item().AlignRight().Text(storeName).FontSize(10).Bold().FontColor("#0F172A");
                            if (!string.IsNullOrWhiteSpace(address))
                                right.Item().AlignRight().Text(address).FontSize(8.5f).FontColor("#475569");
                            if (!string.IsNullOrWhiteSpace(city))
                                right.Item().AlignRight().Text(city).FontSize(8.5f).FontColor("#475569");
                            if (!string.IsNullOrWhiteSpace(phone))
                                right.Item().AlignRight().Text($"Phone: {phone}").FontSize(8.5f).Bold().FontColor("#1E293B");
                            if (!string.IsNullOrWhiteSpace(email))
                                right.Item().AlignRight().Text(email).FontSize(8.5f).FontColor("#0284C7");
                        });
                    });

                    // Sky-Blue Horizontal Divider
                    col.Item().PaddingVertical(12).LineHorizontal(1.75f).LineColor("#38BDF8");

                    // Meta Section: INVOICE TO (Left) & INVOICE : ID (Right)
                    col.Item().PaddingBottom(14).Row(row =>
                    {
                        row.RelativeItem().BorderLeft(3).BorderColor("#0284C7").PaddingLeft(10).Column(cust =>
                        {
                            cust.Item().Text("INVOICE TO:").FontSize(8).Bold().FontColor("#94A3B8");
                            cust.Item().PaddingTop(1).Text(string.IsNullOrWhiteSpace(data.Customer) ? "Walk-in Customer" : data.Customer)
                                .FontSize(13.5f).ExtraBold().FontColor("#0F172A");
                            if (!string.IsNullOrWhiteSpace(data.CustomerAddress))
                                cust.Item().PaddingTop(1).Text(data.CustomerAddress).FontSize(8.5f).FontColor("#475569");
                            if (!string.IsNullOrWhiteSpace(data.CustomerPhone))
                                cust.Item().PaddingTop(1).Text(data.CustomerPhone).FontSize(8.5f).SemiBold().FontColor("#1E293B");
                        });

                        row.RelativeItem().AlignRight().Column(meta =>
                        {
                            meta.Item().AlignRight().Text($"INVOICE : {data.Id}").FontSize(19).ExtraBold().FontColor("#0284C7");
                            meta.Item().AlignRight().PaddingTop(2).Text(t =>
                            {
                                t.Span("Date of Invoice: ").FontSize(8.5f).FontColor("#334155");
                                t.Span(localTime.ToString("dd/MM/yyyy")).FontSize(8.5f).Bold().FontColor("#0F172A");
                            });
                            meta.Item().AlignRight().PaddingTop(1).Text(t =>
                            {
                                t.Span($"Time: {localTime:hh:mm:ss tt} · Sold by: ").FontSize(8.5f).FontColor("#64748B");
                                t.Span(data.Cashier).FontSize(8.5f).SemiBold().FontColor("#1E293B");
                            });
                            if (!string.IsNullOrWhiteSpace(data.DeliveryCourier) || !string.IsNullOrWhiteSpace(data.TrackingNumber))
                            {
                                meta.Item().AlignRight().PaddingTop(1).Text(t =>
                                {
                                    if (!string.IsNullOrWhiteSpace(data.DeliveryCourier))
                                    {
                                        t.Span("Courier: ").FontSize(8.5f).FontColor("#334155");
                                        t.Span(data.DeliveryCourier).FontSize(8.5f).Bold().FontColor("#0F172A");
                                    }
                                    if (!string.IsNullOrWhiteSpace(data.DeliveryCourier) && !string.IsNullOrWhiteSpace(data.TrackingNumber))
                                        t.Span(" · ").FontSize(8.5f).FontColor("#64748B");
                                    if (!string.IsNullOrWhiteSpace(data.TrackingNumber))
                                    {
                                        t.Span("Tracking: ").FontSize(8.5f).FontColor("#334155");
                                        t.Span(data.TrackingNumber).FontSize(8.5f).Bold().FontColor("#0F172A");
                                    }
                                });
                            }
                        });
                    });

                    // Line Items Table (Multi-page repeating headers)
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(26);
                            columns.RelativeColumn(5);
                            columns.ConstantColumn(60);
                            columns.ConstantColumn(78);
                            columns.ConstantColumn(78);
                        });

                        table.Header(header =>
                        {
                            static IContainer HeaderCell(IContainer c) =>
                                c.BorderTop(1.5f).BorderBottom(1.5f).BorderColor("#000000")
                                    .PaddingVertical(6).PaddingHorizontal(4);

                            header.Cell().Element(HeaderCell).Text("#").FontSize(8.5f).Bold().FontColor("#0F172A");
                            header.Cell().Element(HeaderCell).Text("DESCRIPTION").FontSize(8.5f).Bold().FontColor("#0F172A");
                            header.Cell().Element(HeaderCell).AlignCenter().Text("QUANTITY").FontSize(8.5f).Bold().FontColor("#0F172A");
                            header.Cell().Element(HeaderCell).AlignRight().Text("UNIT PRICE").FontSize(8.5f).Bold().FontColor("#0F172A");
                            header.Cell().Element(HeaderCell).AlignRight().Text("TOTAL").FontSize(8.5f).Bold().FontColor("#0F172A");
                        });

                        for (var i = 0; i < data.Lines.Length; i++)
                        {
                            var line = data.Lines[i];
                            static IContainer BodyCell(IContainer c) =>
                                c.BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(5.5f).PaddingHorizontal(4);

                            table.Cell().Element(BodyCell).Text($"{i + 1}").FontSize(8.5f).FontColor("#334155");
                            table.Cell().Element(BodyCell).Text(t =>
                            {
                                t.Span(line.Name).FontSize(8.5f).SemiBold().FontColor("#0F172A");
                                if (!string.IsNullOrWhiteSpace(line.Warranty))
                                {
                                    t.Span($"   [W: {line.Warranty}]").FontSize(7.5f).SemiBold().FontColor("#0369A1");
                                }
                            });
                            table.Cell().Element(BodyCell).AlignCenter().Text(line.Quantity.ToString("0.###")).FontSize(8.5f).FontColor("#1E293B");
                            table.Cell().Element(BodyCell).AlignRight().Text(line.UnitPrice.ToString("N2")).FontSize(8.5f).FontColor("#1E293B");
                            table.Cell().Element(BodyCell).AlignRight().Text(line.Total < 0 ? $"-{Math.Abs(line.Total):N2}" : line.Total.ToString("N2"))
                                .FontSize(8.5f).Bold().FontColor("#0F172A");
                        }

                        // Summary TOTAL QNTY Row
                        static IContainer TotalCell(IContainer c) =>
                            c.BorderTop(1.5f).BorderBottom(1.5f).BorderColor("#000000")
                                .PaddingVertical(6).PaddingHorizontal(4);

                        table.Cell().ColumnSpan(2).Element(TotalCell).AlignRight().Text("TOTAL QNTY").FontSize(8.5f).Bold().FontColor("#0F172A");
                        table.Cell().Element(TotalCell).AlignCenter().Text(totalQty.ToString("0.###")).FontSize(9.5f).ExtraBold().FontColor("#0F172A");
                        table.Cell().Element(TotalCell).Text("");
                        table.Cell().Element(TotalCell).AlignRight().Text(data.Subtotal.ToString("N2")).FontSize(9.5f).ExtraBold().FontColor("#0F172A");
                    });

                    // Financial Breakdown (Right-aligned)
                    col.Item().PaddingTop(14).AlignRight().ShowEntire().Width(235).Column(fin =>
                    {
                        void FinRow(string label, string value, string labelColor = "#475569", string valColor = "#0F172A", bool bold = true, bool showBottomBorder = true)
                        {
                            var row = fin.Item();
                            if (showBottomBorder)
                                row = row.BorderBottom(0.5f).BorderColor("#E2E8F0");
                            row.PaddingVertical(3.5f).Row(r =>
                            {
                                r.RelativeItem().Text(label).FontSize(8.5f).FontColor(labelColor).Bold();
                                r.ConstantItem(95).AlignRight().Text(value).FontSize(8.5f).FontColor(valColor).Bold();
                            });
                        }

                        FinRow("SUB TOTAL", data.Subtotal.ToString("N2"));
                        if (data.Discount > 0)
                            FinRow("DISCOUNT", $"-{data.Discount:N2}", "#E11D48", "#E11D48");
                        else
                            FinRow("DISCOUNT", "0.00", "#94A3B8", "#94A3B8", bold: false);

                        if (data.DeliveryCharge > 0)
                            FinRow("DELIVERY CHARGE", data.DeliveryCharge.ToString("N2"));

                        FinRow("INVOICE TOTAL", data.Total.ToString("N2"));
                        FinRow("PREVIOUS DUES", data.PreviousDue.ToString("N2"));
                        FinRow("GRAND TOTAL", (data.Total + data.PreviousDue).ToString("N2"), "#1E293B", "#0F172A");

                        var hasBreakdown = showBreakdown && collectedPayments.Length > 0;
                        FinRow("PAYMENT", collectedPaid.ToString("N2"), showBottomBorder: !hasBreakdown);
                        if (hasBreakdown)
                        {
                            for (var i = 0; i < collectedPayments.Length; i++)
                            {
                                var p = collectedPayments[i];
                                var isLast = i == collectedPayments.Length - 1;
                                var row = fin.Item();
                                if (isLast)
                                    row = row.BorderBottom(0.5f).BorderColor("#E2E8F0");
                                row.PaddingTop(1).PaddingBottom(isLast ? 4 : 1).Row(r =>
                                {
                                    r.RelativeItem().PaddingLeft(12).Text($"-> {PaymentMethods.DisplayName(p.Method)}").FontSize(8).FontColor("#64748B");
                                    r.ConstantItem(95).AlignRight().Text(p.Amount.ToString("N2")).FontSize(8).FontColor("#64748B");
                                });
                            }
                        }

                        // Highlight Bottom Bar
                        fin.Item().PaddingTop(4).BorderTop(1.5f).BorderColor("#000000").PaddingTop(5).Column(status =>
                        {
                            if (codAmount > 0)
                            {
                                status.Item().Row(r =>
                                {
                                    r.RelativeItem().Text("CASH ON DELIVERY, COLLECT").FontSize(10).ExtraBold().FontColor("#B45309");
                                    r.ConstantItem(90).AlignRight().Text(codAmount.ToString("N2")).FontSize(10).ExtraBold().FontColor("#B45309");
                                });
                                if (presentDue > 0)
                                {
                                    status.Item().PaddingTop(2).Row(r =>
                                    {
                                        r.RelativeItem().Text("PRESENT DUES").FontSize(8.5f).Bold().FontColor("#047857");
                                        r.ConstantItem(90).AlignRight().Text(presentDue.ToString("N2")).FontSize(8.5f).Bold().FontColor("#047857");
                                    });
                                }
                            }
                            else if (presentDue > 0)
                            {
                                status.Item().Row(r =>
                                {
                                    r.RelativeItem().Text("PRESENT DUES").FontSize(10).ExtraBold().FontColor("#047857");
                                    r.ConstantItem(90).AlignRight().Text(presentDue.ToString("N2")).FontSize(10).ExtraBold().FontColor("#047857");
                                });
                            }
                            else if (data.Tendered > data.Paid)
                            {
                                status.Item().Row(r =>
                                {
                                    r.RelativeItem().Text("CHANGE DUE").FontSize(10).ExtraBold().FontColor("#047857");
                                    r.ConstantItem(90).AlignRight().Text((data.Tendered - data.Paid).ToString("N2")).FontSize(10).ExtraBold().FontColor("#047857");
                                });
                            }
                            else
                            {
                                status.Item().Row(r =>
                                {
                                    r.RelativeItem().Text("PAID IN FULL").FontSize(10).ExtraBold().FontColor("#047857");
                                    r.ConstantItem(90).AlignRight().Text("0.00").FontSize(10).ExtraBold().FontColor("#047857");
                                });
                            }
                        });
                    });

                    // Closing / Thank You & Signatures
                    col.Item().PaddingTop(26).BorderTop(0.75f).BorderColor("#E2E8F0").PaddingTop(14).ShowEntire().Row(row =>
                    {
                        row.RelativeItem(3).Column(left =>
                        {
                            left.Item().Text("Thank you!").FontSize(20).Light().FontColor("#1E293B");
                            if (!string.IsNullOrWhiteSpace(data.Notes))
                                left.Item().PaddingTop(4).Text(data.Notes).FontSize(8.5f).FontColor("#475569");
                            if (!string.IsNullOrWhiteSpace(footer))
                                left.Item().PaddingTop(6).Text(footer).FontSize(7.5f).FontColor("#94A3B8");
                        });

                        row.ConstantItem(16);

                        row.RelativeItem(2).AlignBottom().PaddingTop(22).Row(sigs =>
                        {
                            sigs.RelativeItem().PaddingRight(10).Column(s =>
                            {
                                s.Item().LineHorizontal(0.75f).LineColor("#94A3B8");
                                s.Item().PaddingTop(3).AlignCenter().Text("CUSTOMER SIGNATURE").FontSize(7).SemiBold().FontColor("#64748B");
                            });
                            sigs.RelativeItem().PaddingLeft(10).Column(s =>
                            {
                                s.Item().LineHorizontal(0.75f).LineColor("#94A3B8");
                                s.Item().PaddingTop(3).AlignCenter().Text("AUTHORIZED SEAL & SIGNATURE").FontSize(7).SemiBold().FontColor("#64748B");
                            });
                        });
                    });
                });
            });
        }).GeneratePdf();
    }

    private static byte[] GenerateThermalReceiptPdf(
        SaleBill data,
        string storeName,
        string address,
        string city,
        string phone,
        string email,
        string website,
        string footer,
        bool showBreakdown,
        DateTimeOffset localTime,
        byte[]? logoBytes)
    {
        var fullAddress = string.IsNullOrWhiteSpace(city) ? address : $"{address}, {city}";
        var thermalCollectedPayments = data.Payments
            .Where(p => p.Method != PaymentMethod.CashOnDelivery)
            .GroupBy(p => p.Method)
            .Select(g => new { Method = g.Key, Amount = g.Sum(x => x.Amount) })
            .Where(g => g.Amount != 0)
            .ToArray();
        var thermalCollected = thermalCollectedPayments.Sum(p => p.Amount);
        var thermalCod = data.IsPendingDelivery
            ? data.PendingCodAmount
            : data.Payments.Where(p => p.Method == PaymentMethod.CashOnDelivery).Sum(p => p.Amount);
        var thermalDue = data.IsPendingDelivery
            ? Math.Max(0m, data.Total + data.PreviousDue - thermalCollected - thermalCod)
            : (data.IsDeliveryReturned || data.IsVoided)
                ? data.PreviousDue
                : data.Total + data.PreviousDue - data.Paid;

        var barcodeSvg = ExtractCleanSvg(BarcodeService.Svg($"POS {data.Id}"));

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.ContinuousSize(80, Unit.Millimetre);
                page.MarginHorizontal(4, Unit.Millimetre);
                page.MarginVertical(5, Unit.Millimetre);
                page.PageColor("#FFFFFF");
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontColor("#000000"));

                page.Content().Column(col =>
                {
                    if (data.IsVoided)
                    {
                        col.Item().PaddingBottom(6).Border(1).BorderColor("#DC2626").Background("#FEF2F2").Padding(4)
                            .AlignCenter().Text("*** VOIDED TRANSACTION ***").Bold().FontSize(8.5f).FontColor("#B91C1C");
                    }

                    // Store Header
                    col.Item().AlignCenter().Row(r =>
                    {
                        if (logoBytes is not null)
                        {
                            r.AutoItem().Width(20).Height(20).Image(logoBytes).FitArea();
                            r.AutoItem().Width(5);
                        }
                        r.AutoItem().AlignMiddle().Text(storeName.ToUpperInvariant()).FontSize(12).ExtraBold();
                    });

                    if (!string.IsNullOrWhiteSpace(fullAddress))
                        col.Item().PaddingTop(2).AlignCenter().Text(fullAddress).FontSize(7.5f);
                    if (!string.IsNullOrWhiteSpace(phone))
                        col.Item().AlignCenter().Text($"Phone: {phone}").FontSize(7.5f);
                    if (!string.IsNullOrWhiteSpace(email))
                        col.Item().AlignCenter().Text(email).FontSize(7f).FontColor("#475569");
                    if (!string.IsNullOrWhiteSpace(website))
                        col.Item().AlignCenter().Text(website).FontSize(7f).FontColor("#475569");

                    col.Item().PaddingTop(5).AlignCenter().Text("MINI INVOICE").FontSize(9).Bold();
                    col.Item().PaddingVertical(3).LineHorizontal(0.75f).LineColor("#94A3B8");
                    col.Item().AlignCenter().Text($"Sold by: {data.Cashier}").FontSize(7.5f);
                    col.Item().AlignCenter().Text(localTime.ToString("dd.MM.yyyy hh:mm:ss tt")).FontSize(7.5f);
                    if (!string.IsNullOrWhiteSpace(data.Customer))
                        col.Item().AlignCenter().Text($"Customer: {data.Customer}").FontSize(7.5f);
                    if (!string.IsNullOrWhiteSpace(data.DeliveryCourier))
                        col.Item().AlignCenter().Text($"Courier: {data.DeliveryCourier}").FontSize(7.5f);
                    if (!string.IsNullOrWhiteSpace(data.TrackingNumber))
                        col.Item().AlignCenter().Text($"Tracking: {data.TrackingNumber}").FontSize(7.5f);

                    // Line Items Table
                    col.Item().PaddingTop(6).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(4);
                            c.ConstantColumn(28);
                            c.ConstantColumn(52);
                        });

                        table.Header(h =>
                        {
                            static IContainer Cell(IContainer c) =>
                                c.BorderTop(1).BorderBottom(1).BorderColor("#000000").PaddingVertical(3);

                            h.Cell().Element(Cell).Text("Item").FontSize(8).Bold();
                            h.Cell().Element(Cell).AlignCenter().Text("Qty").FontSize(8).Bold();
                            h.Cell().Element(Cell).AlignRight().Text("Total").FontSize(8).Bold();
                        });

                        foreach (var line in data.Lines)
                        {
                            static IContainer Body(IContainer c) =>
                                c.BorderBottom(0.4f).BorderColor("#CBD5E1").PaddingVertical(3);

                            table.Cell().Element(Body).PaddingRight(3).Text(t =>
                            {
                                t.Span(line.Name).FontSize(8).SemiBold();
                                if (!string.IsNullOrWhiteSpace(line.Warranty))
                                    t.Span($" [W: {line.Warranty}]").FontSize(7);
                            });
                            table.Cell().Element(Body).AlignCenter().Text(line.Quantity.ToString("0.###")).FontSize(8);
                            table.Cell().Element(Body).AlignRight().Text(line.Total < 0 ? $"-{Math.Abs(line.Total):N2}" : line.Total.ToString("N2")).FontSize(8);
                        }
                    });

                    // Financial Breakdown
                    col.Item().PaddingTop(4).BorderTop(1).BorderColor("#000000").PaddingTop(4).Column(tot =>
                    {
                        void RowLine(string label, string value, bool bold = false, string color = "#000000", float fontSize = 8)
                        {
                            tot.Item().PaddingVertical(1).Row(r =>
                            {
                                var l = r.RelativeItem().Text(label).FontSize(fontSize).FontColor(color);
                                var v = r.ConstantItem(65).AlignRight().Text(value).FontSize(fontSize).FontColor(color);
                                if (bold)
                                {
                                    l.Bold();
                                    v.Bold();
                                }
                            });
                        }

                        RowLine("Sub Total", data.Subtotal.ToString("N2"));
                        RowLine("Discount", data.Discount > 0 ? $"-{data.Discount:N2}" : "0.00", color: "#E11D48");
                        if (data.DeliveryCharge > 0)
                            RowLine("Delivery Charge", data.DeliveryCharge.ToString("N2"));

                        tot.Item().PaddingTop(2).BorderTop(0.5f).BorderColor("#94A3B8").PaddingTop(2);
                        RowLine("Invoice Total", data.Total.ToString("N2"), bold: true, fontSize: 9.5f);

                        if (data.PreviousDue > 0)
                            RowLine("Previous Dues", data.PreviousDue.ToString("N2"));

                        if (thermalCollected != 0)
                        {
                            RowLine("Paid", thermalCollected.ToString("N2"));
                            if (showBreakdown && thermalCollectedPayments.Length > 0)
                            {
                                foreach (var p in thermalCollectedPayments)
                                    RowLine($"  -> {PaymentMethods.DisplayName(p.Method)}", p.Amount.ToString("N2"), color: "#475569", fontSize: 7.5f);
                            }
                        }

                        if (thermalCod > 0)
                            RowLine("Cash on Delivery, Collect", thermalCod.ToString("N2"), bold: true, color: "#B45309");
                        if (thermalDue > 0)
                            RowLine("Present Dues", thermalDue.ToString("N2"), bold: true, color: "#047857");
                        else if (data.Tendered > data.Paid)
                            RowLine("Change Due", (data.Tendered - data.Paid).ToString("N2"), bold: true);
                    });

                    if (!string.IsNullOrWhiteSpace(footer))
                    {
                        col.Item().PaddingTop(8).AlignCenter().Text(footer).FontSize(7).FontColor("#475569");
                    }

                    // Barcode
                    col.Item().PaddingTop(8).AlignCenter().Width(120).Height(26).Svg(barcodeSvg);
                    col.Item().PaddingTop(2).AlignCenter().Text($"POS {data.Id}").FontSize(8).Bold();
                });
            });
        }).GeneratePdf();
    }

    public static byte[] GenerateBarcodeLabelsPdf(IReadOnlyList<BarcodeLabel> labels, int copies, string sizeKey)
    {
        var count = Math.Clamp(copies, 1, 100);
        var normalizedSize = (sizeKey ?? "40x25").Trim().ToLowerInvariant();

        if (normalizedSize == "a4")
        {
            var expanded = labels.SelectMany(l => Enumerable.Repeat(l, count)).ToList();
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(14, Unit.Point);
                    page.PageColor("#FFFFFF");
                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn();
                            cols.RelativeColumn();
                            cols.RelativeColumn();
                        });

                        foreach (var label in expanded)
                        {
                            var svg = ExtractCleanSvg(BarcodeService.Svg(label.Barcode));
                            table.Cell().Padding(4).Border(0.5f).BorderColor("#CBD5E1").Padding(6).Column(c =>
                            {
                                c.Item().AlignCenter().Text(label.Name).FontSize(8).Bold().ClampLines(2);
                                c.Item().PaddingVertical(3).Height(26).AlignCenter().Svg(svg).FitArea();
                                c.Item().AlignCenter().Text(label.Barcode).FontSize(8).SemiBold();
                            });
                        }
                    });
                });
            }).GeneratePdf();
        }

        var (widthMm, heightMm) = normalizedSize switch
        {
            "30x20" => (30f, 20f),
            "50x30" => (50f, 30f),
            _ => (40f, 25f)
        };

        return Document.Create(container =>
        {
            foreach (var label in labels)
            {
                var svg = ExtractCleanSvg(BarcodeService.Svg(label.Barcode));
                for (var copy = 0; copy < count; copy++)
                {
                    container.Page(page =>
                    {
                        page.Size(new PageSize(widthMm, heightMm, Unit.Millimetre));
                        page.Margin(1.5f, Unit.Millimetre);
                        page.PageColor("#FFFFFF");
                        page.Content().AlignMiddle().Column(c =>
                        {
                            c.Item().AlignCenter().Text(label.Name).FontSize(widthMm <= 32 ? 6.5f : 7.5f).Bold().ClampLines(1);
                            c.Item().PaddingVertical(1, Unit.Millimetre).Height(heightMm <= 22 ? 7 : 9, Unit.Millimetre).AlignCenter().Svg(svg).FitArea();
                            c.Item().AlignCenter().Text(label.Barcode).FontSize(widthMm <= 32 ? 6.5f : 7.5f).SemiBold();
                        });
                    });
                }
            }
        }).GeneratePdf();
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v))
                return v.Trim();
        }
        return "";
    }
}
