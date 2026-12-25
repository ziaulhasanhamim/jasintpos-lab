using System.Net;
using System.Net.Http.Json;
using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Shared.Enums;
using JASIntStoreManagement.Tests.Integration.Infrastructure;

namespace JASIntStoreManagement.Tests.Integration.Endpoints;

public class MobilePosEndpointsTests : PosIntegrationTestBase
{
    [Test]
    public async Task AuthMe_WhenAnonymous_ReturnsUnauthorized()
    {
        var response = await AnonymousClient.GetAsync("/api/auth/me");
        await response.StatusCode.Should().BeEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Dashboard_WhenAuthenticated_ReturnsStoreOverview()
    {
        var response = await SalesClient.GetAsync("/api/dashboard?includeForecast=false");
        await response.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);

        var data = await response.Content.ReadFromJsonAsync<DashboardData>();
        await data.Should().NotBeNull();
        await data!.Items.Should().BeGreaterThanOrEqualTo(0);
    }

    [Test]
    public async Task Catalog_Endpoints_ReturnPagedItemsLocationsCategoriesAndSuppliers()
    {
        var listResponse = await SalesClient.GetAsync("/api/catalog?page=1&pageSize=20");
        await listResponse.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        var paged = await listResponse.Content.ReadFromJsonAsync<PagedResult<ItemRow>>();
        await paged.Should().NotBeNull();

        var locResponse = await SalesClient.GetAsync("/api/catalog/locations");
        await locResponse.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);

        var catResponse = await SalesClient.GetAsync("/api/catalog/categories");
        await catResponse.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);

        var supResponse = await SalesClient.GetAsync("/api/catalog/suppliers");
        await supResponse.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Customers_CreateListAndReadLedger_WorksEndToEnd()
    {
        var createResp = await SalesClient.PostAsJsonAsync("/api/customers", new CustomerInput("Walk-In VIP", "01711112222", 0m));
        await createResp.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        var customerId = await createResp.Content.ReadFromJsonAsync<int>();
        await customerId.Should().BeGreaterThan(0);

        var dirResp = await SalesClient.GetAsync("/api/customers?search=VIP");
        await dirResp.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        var dir = await dirResp.Content.ReadFromJsonAsync<CustomerDirectory>();
        await dir.Should().NotBeNull();
        await dir!.Listing.Items.Any(c => c.Id == customerId).Should().BeTrue();

        var accResp = await SalesClient.GetAsync($"/api/customers/{customerId}");
        await accResp.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        var account = await accResp.Content.ReadFromJsonAsync<CustomerAccount>();
        await account.Should().NotBeNull();
        await account!.Customer.Name.Should().BeEqualTo("Walk-In VIP");
    }

    [Test]
    public async Task CashDrawer_OpenReadAndClose_WorksEndToEnd()
    {
        var initialResp = await InventoryClient.GetAsync("/api/cash-drawer");
        await initialResp.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        var initial = await initialResp.Content.ReadFromJsonAsync<CashDrawerPage>();
        await initial.Should().NotBeNull();

        if (initial!.Current is null)
        {
            var openResp = await InventoryClient.PostAsJsonAsync("/api/cash-drawer/open", new OpenCashInput
            {
                StockLocationId = initial.SelectedLocationId ?? 1,
                OpeningCash = 500m
            });
            await openResp.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        }

        var activeResp = await InventoryClient.GetAsync("/api/cash-drawer");
        await activeResp.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        var active = await activeResp.Content.ReadFromJsonAsync<CashDrawerPage>();
        await active!.Current.Should().NotBeNull();

        var closeResp = await InventoryClient.PostAsJsonAsync("/api/cash-drawer/close", new CloseCashInput
        {
            SessionId = active.Current!.Id,
            ActualCash = active.Current.Expected,
            ExpectedCash = active.Current.Expected,
            Confirmed = true
        });
        await closeResp.StatusCode.Should().BeEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task SalesReportAndBillEndpoints_ReturnSalesAndBillDetails()
    {
        var reportResp = await SalesClient.GetAsync("/api/reports/sales?period=today&page=1&pageSize=10");
        await reportResp.StatusCode.Should().BeEqualTo(HttpStatusCode.OK);
        var report = await reportResp.Content.ReadFromJsonAsync<ReportPage>();
        await report.Should().NotBeNull();

        var missingBill = await SalesClient.GetAsync("/api/sales/bill/999999");
        await missingBill.StatusCode.Should().BeEqualTo(HttpStatusCode.NotFound);
    }
}
