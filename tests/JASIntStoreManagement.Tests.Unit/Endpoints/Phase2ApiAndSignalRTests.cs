using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using JASIntStoreManagement.Endpoints;
using JASIntStoreManagement.Hubs;
using JASIntStoreManagement.Persistence;
using JASIntStoreManagement.Persistence.Entities;
using JASIntStoreManagement.Security;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Tests.Unit.Endpoints;

public class Phase2ApiAndSignalRTests
{
    [Test]
    public async Task AllPhase2EndpointsAndSignalRHub_AreMapped()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString("N")));
        builder.Services.AddAuthentication().AddIdentityCookies();
        builder.Services.AddIdentityCore<User>()
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();
        builder.Services.AddSignalR();
        builder.Services.AddSingleton<IPosRealtimeNotifier, PosRealtimeNotifier>();
        builder.Services.AddInventoryUi();
        builder.Services.AddPosAuthorization();
        var app = builder.Build();

        app.MapGroup("/api/auth").MapAuthEndpoints();
        app.MapGroup("/api/inventory").MapInventoryEndpoints();
        app.MapGroup("/api/sales").MapSalesEndpoints();
        app.MapGroup("/api/finance").MapFinanceEndpoints();
        app.MapGroup("/api/reports").MapReportEndpoints();
        app.MapGroup("/api/servicing").MapServicingEndpoints();
        app.MapGroup("/api/admin").MapAdminEndpoints();
        app.MapHub<PosHub>("/hubs/pos").RequireAuthorization();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(ds => ds.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(e => (e.RoutePattern.RawText ?? "").TrimEnd('/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        await endpoints.Contains("/api/auth/change-password").Should().BeTrue();
        await endpoints.Contains("/api/auth/working-date").Should().BeTrue();
        await endpoints.Contains("/api/sales/bill/{id:int}/receipt-text").Should().BeTrue();
        await endpoints.Contains("/api/sales/bill/{id:int}/invoice-html").Should().BeTrue();
        await endpoints.Contains("/api/sales/bill/{id:int}/pdf").Should().BeTrue();
        await endpoints.Contains("/api/inventory/items/labels/pdf").Should().BeTrue();
        await endpoints.Contains("/api/inventory/items/labels/generate-missing").Should().BeTrue();
        await endpoints.Contains("/api/inventory/transfers").Should().BeTrue();
        await endpoints.Contains("/api/inventory/stock-takes").Should().BeTrue();
        await endpoints.Contains("/api/inventory/locations").Should().BeTrue();
        await endpoints.Contains("/api/inventory/locations/{id:int}").Should().BeTrue();
        await endpoints.Contains("/api/inventory/items/bulk-edit").Should().BeTrue();
        await endpoints.Contains("/api/inventory/items/intelligence").Should().BeTrue();
        await endpoints.Contains("/api/inventory/items/valuation").Should().BeTrue();
        await endpoints.Contains("/api/finance/summary").Should().BeTrue();
        await endpoints.Contains("/api/finance/month-range").Should().BeTrue();
        await endpoints.Contains("/api/finance/bank").Should().BeTrue();
        await endpoints.Contains("/api/finance/debts").Should().BeTrue();
        await endpoints.Contains("/api/finance/employees").Should().BeTrue();
        await endpoints.Contains("/api/finance/payroll").Should().BeTrue();
        await endpoints.Contains("/api/finance/statements/{account}").Should().BeTrue();
        await endpoints.Contains("/api/reports/receiving").Should().BeTrue();
        await endpoints.Contains("/api/reports/products").Should().BeTrue();
        await endpoints.Contains("/api/reports/expenses").Should().BeTrue();
        await endpoints.Contains("/api/reports/stock-loss").Should().BeTrue();
        await endpoints.Contains("/api/reports/analytics/categories").Should().BeTrue();
        await endpoints.Contains("/api/reports/analytics/suppliers").Should().BeTrue();
        await endpoints.Contains("/api/reports/analytics/velocity").Should().BeTrue();
        await endpoints.Contains("/api/reports/analytics/timeline").Should().BeTrue();
        await endpoints.Contains("/api/reports/analytics/customers").Should().BeTrue();
        await endpoints.Contains("/api/reports/analytics/margin-matrix").Should().BeTrue();
        await endpoints.Contains("/api/reports/sales-timing").Should().BeTrue();
        await endpoints.Contains("/api/reports/outstanding-accounts").Should().BeTrue();
        await endpoints.Contains("/api/reports/statements/stock").Should().BeTrue();
        await endpoints.Contains("/api/admin/date-corrections").Should().BeTrue();
        await endpoints.Contains("/api/admin/records/{kind}/{id:int}").Should().BeTrue();
        await endpoints.Contains("/api/servicing").Should().BeTrue();
        await endpoints.Contains("/api/servicing/technicians").Should().BeTrue();
        await endpoints.Contains("/api/servicing/entries").Should().BeTrue();
        await endpoints.Contains("/api/servicing/deposit-profit").Should().BeTrue();
        await endpoints.Contains("/api/admin/settings").Should().BeTrue();
        await endpoints.Contains("/api/admin/users").Should().BeTrue();
        await endpoints.Contains("/api/admin/roles/permissions").Should().BeTrue();
        await endpoints.Contains("/api/admin/trading-calendar").Should().BeTrue();
        await endpoints.Contains("/api/admin/audit").Should().BeTrue();
        await endpoints.Contains("/hubs/pos").Should().BeTrue();
    }

    [Test]
    public async Task PosRealtimeNotifier_BroadcastsToAllStoreGroupSafely()
    {
        var sent = new List<(string Method, object?[] Args)>();
        var proxy = new RecordingClientProxy(sent);
        var hubContext = new StubHubContext(proxy);
        var notifier = new PosRealtimeNotifier(hubContext, NullLogger<PosRealtimeNotifier>.Instance);

        await notifier.NotifyStockUpdatedAsync(1, [10, 20]);
        await notifier.NotifySaleChangedAsync(99, 1, "Completed");
        await notifier.NotifyCashDrawerUpdatedAsync(1, "DrawerOpened");
        await notifier.NotifyDraftsChangedAsync(1);
        await notifier.NotifyCatalogChangedAsync(10, "Updated");
        await notifier.NotifyDeliveryClearedAsync(1);

        await sent.Count.Should().BeEqualTo(6);
        await sent[0].Method.Should().BeEqualTo("StockUpdated");
        await sent[1].Method.Should().BeEqualTo("SaleChanged");
        await sent[2].Method.Should().BeEqualTo("CashDrawerUpdated");
        await sent[3].Method.Should().BeEqualTo("DraftsChanged");
        await sent[4].Method.Should().BeEqualTo("CatalogChanged");
        await sent[5].Method.Should().BeEqualTo("DeliveryCleared");
    }

    [Test]
    public async Task FormatInvoiceHtml_RendersA4AndThermalInvoicesWithEscaping()
    {
        var bill = new JASIntStoreManagement.Client.DTOs.SaleBill(
            42,
            "INV-2026-0042",
            DateTimeOffset.UtcNow,
            "Walk-in <VIP>",
            "Main Branch",
            "Cashier1",
            [new JASIntStoreManagement.Client.DTOs.BillLine("USB-C Cable", "DEMO-1", "piece", 2m, 300m, 600m)],
            600m,
            50m,
            550m,
            550m,
            600m,
            "Test note");
        var settings = new JASIntStoreManagement.Client.DTOs.AppCustomizationSettings
        {
            StoreName = "JAS POS",
            CurrencyCode = "BDT",
            InvoiceFooter = "No cash refunds"
        };

        var a4 = SalesEndpoints.FormatInvoiceHtml(bill, settings, thermal: false);
        var thermal = SalesEndpoints.FormatInvoiceHtml(bill, settings, thermal: true);

        await a4.Contains("INV-2026-0042").Should().BeTrue();
        await a4.Contains("Walk-in &lt;VIP&gt;").Should().BeTrue();
        await a4.Contains("860px").Should().BeTrue();
        await thermal.Contains("80mm").Should().BeTrue();
        await thermal.Contains("No cash refunds").Should().BeTrue();
    }

    [Test]
    public async Task InvoicePdfGenerator_ProducesValidA4ThermalAndBarcodeLabelPdfs()
    {
        var bill = new JASIntStoreManagement.Client.DTOs.SaleBill(
            42,
            "INV-2026-0042",
            DateTimeOffset.UtcNow,
            "Walk-in VIP",
            "Main Branch",
            "Cashier1",
            [new JASIntStoreManagement.Client.DTOs.BillLine("USB-C Cable", "DEMO-1", "piece", 2m, 300m, 600m) { Warranty = "1 Year" }],
            600m,
            50m,
            550m,
            550m,
            600m,
            "Test note");
        var settings = new JASIntStoreManagement.Client.DTOs.AppCustomizationSettings
        {
            StoreName = "JAS International",
            CurrencyCode = "BDT",
            InvoiceFooter = "No cash refunds",
            ShowPaymentBreakdownOnBill = true
        };

        var a4Pdf = InvoicePdfGenerator.GenerateSalePdf(bill, settings, null, thermal: false);
        var thermalPdf = InvoicePdfGenerator.GenerateSalePdf(bill, settings, null, thermal: true);
        var labelsPdf = InvoicePdfGenerator.GenerateBarcodeLabelsPdf([new JASIntStoreManagement.Client.DTOs.BarcodeLabel(1, "USB-C Cable", "DEMO-1")], 2, "40x25");

        await (a4Pdf.Length > 2000 && a4Pdf[0] == (byte)'%' && a4Pdf[1] == (byte)'P' && a4Pdf[2] == (byte)'D' && a4Pdf[3] == (byte)'F').Should().BeTrue();
        await (thermalPdf.Length > 2000 && thermalPdf[0] == (byte)'%' && thermalPdf[1] == (byte)'P' && thermalPdf[2] == (byte)'D' && thermalPdf[3] == (byte)'F').Should().BeTrue();
        await (labelsPdf.Length > 1500 && labelsPdf[0] == (byte)'%' && labelsPdf[1] == (byte)'P' && labelsPdf[2] == (byte)'D' && labelsPdf[3] == (byte)'F').Should().BeTrue();
    }

    private sealed class RecordingClientProxy(List<(string Method, object?[] Args)> sent) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            sent.Add((method, args));
            return Task.CompletedTask;
        }
    }

    private sealed class StubHubContext(IClientProxy proxy) : IHubContext<PosHub>
    {
        public IHubClients Clients => new StubHubClients(proxy);
        public IGroupManager Groups => throw new NotImplementedException();
    }

    private sealed class StubHubClients(IClientProxy proxy) : IHubClients
    {
        public IClientProxy All => proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => proxy;
        public IClientProxy Client(string connectionId) => proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => proxy;
        public IClientProxy Group(string groupName) => proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => proxy;
        public IClientProxy User(string userId) => proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => proxy;
    }
}
