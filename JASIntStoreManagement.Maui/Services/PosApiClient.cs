using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using JASIntStoreManagement.Maui.Models;
using Microsoft.Maui.Storage;

namespace JASIntStoreManagement.Maui.Services;

public sealed class PosApiException(string message, HttpStatusCode? statusCode = null) : Exception(message)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
    public bool IsUnauthorized => StatusCode == HttpStatusCode.Unauthorized;
}

public sealed class PosApiClient
{
    public const string LabProductionServerUrl = "https://jasintpos-lab.onrender.com";
    private const string ServerUrlPrefKey = "jas_pos_server_url";
    private const string UsernamePrefKey = "jas_pos_saved_username";
    private static string CookieCachePath => Path.Combine(FileSystem.AppDataDirectory, "jas_pos_session.json");

    private readonly CookieContainer _cookies = new();
    private HttpClient _http;
    private string? _csrfToken;
    private string _baseUrl;

    private static readonly JsonSerializerOptions JsonOptions = new(PosJsonContext.Default.Options);

    public PosApiClient()
    {
        var bundledUrl = typeof(PosApiClient).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "PosDefaultServerUrl")?.Value;

        var defaultUrl = !string.IsNullOrWhiteSpace(bundledUrl)
            ? bundledUrl
            : LabProductionServerUrl;

        var saved = Preferences.Default.Get(ServerUrlPrefKey, "");
        if (!string.IsNullOrWhiteSpace(bundledUrl) && (string.IsNullOrWhiteSpace(saved) || saved.Contains("10.0.2.2", StringComparison.Ordinal)))
        {
            saved = bundledUrl;
        }

        _baseUrl = NormalizeUrl(string.IsNullOrWhiteSpace(saved) ? defaultUrl : saved);
        LoadPersistedCookies(_baseUrl);
        _http = BuildClient(_baseUrl);
    }

    public string BaseUrl => _baseUrl;
    public CookieContainer Cookies => _cookies;
    public string SavedUsername => Preferences.Default.Get(UsernamePrefKey, "");
    public JsonSerializerOptions SerializerOptions => JsonOptions;

    public string GetCookieHeaderFor(string url)
    {
        try
        {
            var header = _cookies.GetCookieHeader(new Uri(url));
            return header ?? "";
        }
        catch
        {
            return "";
        }
    }

    public event Action? SessionExpired;

    public void SetBaseUrl(string url)
    {
        var normalized = NormalizeUrl(url);
        if (string.Equals(normalized, _baseUrl, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _baseUrl = normalized;
        Preferences.Default.Set(ServerUrlPrefKey, normalized);
        _csrfToken = null;
        LoadPersistedCookies(_baseUrl);
        _http = BuildClient(_baseUrl);
    }

    private HttpClient BuildClient(string baseUrl)
    {
        var handler = new HttpClientHandler
        {
            CookieContainer = _cookies,
            UseCookies = true,
            AllowAutoRedirect = false,
#if DEBUG
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
#endif
        };

        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(30)
        };
        // Skip Microsoft Dev Tunnels browser interstitial HTML warning on API calls.
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Tunnel-Skip-AntiPhishing-Page", "true");
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "JASPosMaui/1.0");
        return client;
    }

    private static string NormalizeUrl(string? raw)
    {
        var trimmed = (raw ?? "").Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return "http://localhost:5168";
        }
        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed;
        }
        return trimmed;
    }

    // ── Auth ──────────────────────────────────────────────────────────────────

    public async Task<AuthUserResponse> LoginAsync(string username, string password, bool rememberMe = true, CancellationToken ct = default)
    {
        _csrfToken = null;
        using var response = await _http.PostAsJsonAsync("api/auth/login", new LoginRequest { Username = username, Password = password, RememberMe = rememberMe }, JsonOptions, ct).ConfigureAwait(false);
        var user = await ReadResponseAsync<AuthUserResponse>(response, suppressUnauthorizedEvent: true, ct).ConfigureAwait(false);
        Preferences.Default.Set(UsernamePrefKey, username.Trim());
        await RefreshAntiforgeryTokenAsync(ct).ConfigureAwait(false);
        PersistCookies();
        return user;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            using var request = await CreateProtectedRequestAsync(HttpMethod.Post, "api/auth/logout", ct).ConfigureAwait(false);
            await _http.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch
        {
            // Ignore network errors when clearing local session.
        }
        finally
        {
            _csrfToken = null;
            ClearPersistedCookies();
        }
    }

    public async Task<AuthUserResponse?> TryGetMeAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _http.GetAsync("api/auth/me", ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    ClearPersistedCookies();
                }
                return null;
            }
            var user = await DeserializeBodyAsync<AuthUserResponse>(response, ct).ConfigureAwait(false);
            if (user is not null)
            {
                Preferences.Default.Set(UsernamePrefKey, user.Username);
                PersistCookies();
            }
            return user;
        }
        catch
        {
            return null;
        }
    }

    // ── Dashboard ─────────────────────────────────────────────────────────────

    public Task<DashboardData> GetDashboardAsync(CancellationToken ct = default) =>
        GetAsync<DashboardData>("api/dashboard?includeForecast=false", ct);

    // ── POS / Sales ───────────────────────────────────────────────────────────

    public Task<SalesOptions> GetSalesOptionsAsync(CancellationToken ct = default) =>
        GetAsync<SalesOptions>("api/sales/options", ct);

    public Task<IReadOnlyList<SalesProduct>> SearchSalesItemsAsync(int locationId, string? search, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<SalesProduct>>($"api/sales/items?locationId={locationId}&search={Uri.EscapeDataString(search ?? "")}", ct);

    public Task<PagedResult<SalesProduct>> GetSalesCatalogAsync(
        int locationId,
        string? search = null,
        int? categoryId = null,
        bool inStockOnly = false,
        string? sort = null,
        int page = 1,
        int pageSize = 24,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"locationId={locationId}",
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (!string.IsNullOrWhiteSpace(search))
            query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (categoryId.HasValue)
            query.Add($"categoryId={categoryId.Value}");
        if (inStockOnly)
            query.Add("inStockOnly=true");
        if (!string.IsNullOrWhiteSpace(sort))
            query.Add($"sort={Uri.EscapeDataString(sort)}");
        return GetAsync<PagedResult<SalesProduct>>($"api/sales/catalog?{string.Join('&', query)}", ct);
    }

    public Task<SalesResult> CompleteSaleAsync(SalesCommand command, CancellationToken ct = default) =>
        SendAsync<SalesCommand, SalesResult>(HttpMethod.Post, "api/sales/complete", command, ct);

    public Task<SalesResult> SaveDraftAsync(SalesCommand command, CancellationToken ct = default) =>
        SendAsync<SalesCommand, SalesResult>(HttpMethod.Post, "api/sales/drafts", command, ct);

    public Task<SalesDraft?> GetDraftAsync(Guid id, CancellationToken ct = default) =>
        GetOptionalAsync<SalesDraft>($"api/sales/drafts/{id}", ct);

    public Task DiscardDraftAsync(Guid id, CancellationToken ct = default) =>
        DeleteAsync($"api/sales/drafts/{id}", ct);

    public Task<SaleBill?> GetBillAsync(int id, CancellationToken ct = default) =>
        GetOptionalAsync<SaleBill>($"api/sales/bill/{id}", ct);

    public Task<SaleBill?> FindReceiptAsync(string receiptNumber, CancellationToken ct = default) =>
        GetOptionalAsync<SaleBill>($"api/sales/receipt/{Uri.EscapeDataString(receiptNumber)}", ct);

    public Task<SaleBill> VoidSaleAsync(int id, VoidSaleRequest request, CancellationToken ct = default) =>
        SendAsync<VoidSaleRequest, SaleBill>(HttpMethod.Post, $"api/sales/bill/{id}/void", request, ct);

    public Task<int> AddCustomerAsync(CustomerInput input, CancellationToken ct = default) =>
        SendAsync<CustomerInput, int>(HttpMethod.Post, "api/sales/customers", input, ct);

    // ── Catalog / Inventory ───────────────────────────────────────────────────

    public Task<PagedResult<ItemRow>> GetCatalogAsync(
        string? search = null,
        int? locationId = null,
        int? categoryId = null,
        int? supplierId = null,
        decimal? minStock = null,
        decimal? maxStock = null,
        bool? stockedOnly = null,
        bool? lowStockOnly = null,
        bool? nonStockedOnly = null,
        string? sort = null,
        int page = 1,
        int pageSize = 40,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (!string.IsNullOrWhiteSpace(search))
            query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (locationId.HasValue)
            query.Add($"locationId={locationId.Value}");
        if (categoryId.HasValue)
            query.Add($"categoryId={categoryId.Value}");
        if (supplierId.HasValue)
            query.Add($"supplierId={supplierId.Value}");
        if (minStock.HasValue)
            query.Add($"minStock={minStock.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (maxStock.HasValue)
            query.Add($"maxStock={maxStock.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (stockedOnly.HasValue)
            query.Add($"stockedOnly={stockedOnly.Value.ToString().ToLowerInvariant()}");
        if (lowStockOnly == true)
            query.Add("lowStockOnly=true");
        if (nonStockedOnly == true)
            query.Add("nonStockedOnly=true");
        if (!string.IsNullOrWhiteSpace(sort))
            query.Add($"sort={Uri.EscapeDataString(sort)}");

        return GetAsync<PagedResult<ItemRow>>($"api/catalog?{string.Join('&', query)}", ct);
    }

    public Task<ItemDetail?> GetItemDetailAsync(int id, int? locationId = null, CancellationToken ct = default)
    {
        var url = locationId.HasValue ? $"api/catalog/{id}?locationId={locationId.Value}" : $"api/catalog/{id}";
        return GetOptionalAsync<ItemDetail>(url, ct);
    }

    public Task<IReadOnlyList<Lookup>> GetCategoriesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<Lookup>>("api/catalog/categories", ct);

    public Task<ItemLocationOptions> GetLocationsAsync(CancellationToken ct = default) =>
        GetAsync<ItemLocationOptions>("api/catalog/locations", ct);

    public Task<IReadOnlyList<Lookup>> GetSuppliersAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<Lookup>>("api/catalog/suppliers", ct);

    public Task<ItemRow> CreateItemAsync(ProductInput input, CancellationToken ct = default) =>
        SendAsync<ProductInput, ItemRow>(HttpMethod.Post, "api/inventory/items", input, ct);

    public Task<ItemRow> UpdateItemAsync(int id, ProductInput input, CancellationToken ct = default) =>
        SendAsync<ProductInput, ItemRow>(HttpMethod.Put, $"api/inventory/items/{id}", input, ct);

    // ── Customers ─────────────────────────────────────────────────────────────

    public Task<CustomerDirectory> GetCustomersAsync(
        string? search = null,
        int page = 1,
        int pageSize = 30,
        string? balanceFilter = null,
        string? sort = null,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (!string.IsNullOrWhiteSpace(search))
            query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(balanceFilter) && balanceFilter != "all")
            query.Add($"balanceFilter={Uri.EscapeDataString(balanceFilter)}");
        if (!string.IsNullOrWhiteSpace(sort))
            query.Add($"sort={Uri.EscapeDataString(sort)}");
        return GetAsync<CustomerDirectory>($"api/customers?{string.Join('&', query)}", ct);
    }

    public Task<CustomerAccount?> GetCustomerAsync(int id, int page = 1, int pageSize = 30, CancellationToken ct = default) =>
        GetOptionalAsync<CustomerAccount>($"api/customers/{id}?page={page}&pageSize={pageSize}", ct);

    public Task<MoneyEntryResult> RecordCustomerPaymentAsync(MoneyEntryCommand command, CancellationToken ct = default) =>
        SendAsync<MoneyEntryCommand, MoneyEntryResult>(HttpMethod.Post, "api/entries/customer-payments", command, ct);

    // ── Cash Drawer & Reports ─────────────────────────────────────────────────

    public Task<CashDrawerPage> GetCashDrawerAsync(
        int? sessionId = null,
        int countsPage = 1,
        DateOnly? countsFrom = null,
        DateOnly? countsTo = null,
        int movementPage = 1,
        int sessionPage = 1,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"countsPage={Math.Max(1, countsPage)}",
            $"movementPage={Math.Max(1, movementPage)}",
            $"sessionPage={Math.Max(1, sessionPage)}",
            $"pageSize={Math.Clamp(pageSize, 1, 100)}"
        };
        if (sessionId.HasValue)
            query.Add($"sessionId={sessionId.Value}");
        if (countsFrom.HasValue)
            query.Add($"countsFrom={countsFrom.Value:yyyy-MM-dd}");
        if (countsTo.HasValue)
            query.Add($"countsTo={countsTo.Value:yyyy-MM-dd}");
        return GetAsync<CashDrawerPage>($"api/cash-drawer?{string.Join('&', query)}", ct);
    }

    public Task<CashExpectedAtResponse> GetHistoricalExpectedCashAsync(int locationId, DateTimeOffset asOf, CancellationToken ct = default) =>
        GetAsync<CashExpectedAtResponse>($"api/finance/cash-drawer/expected-at?locationId={locationId}&asOf={Uri.EscapeDataString(asOf.ToString("O"))}", ct);

    public Task SelectDrawerLocationAsync(int locationId, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/cash-drawer/select-location", new SelectLocationRequest(locationId), ct);

    public Task<int> OpenDrawerAsync(OpenCashInput input, CancellationToken ct = default) =>
        SendAsync<OpenCashInput, int>(HttpMethod.Post, "api/cash-drawer/open", input, ct);

    public Task CloseDrawerAsync(CloseCashInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/cash-drawer/close", input, ct);

    public Task<int> SubmitCashCountAsync(CashCountInput input, CancellationToken ct = default) =>
        SendAsync<CashCountInput, int>(HttpMethod.Post, "api/cash-drawer/count", input, ct);

    public Task AcceptVarianceAsync(AcceptVarianceInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/cash-drawer/accept-variance", input, ct);

    public Task DeleteCashCountAsync(int countId, CancellationToken ct = default) =>
        DeleteAsync($"api/cash-drawer/count/{countId}", ct);

    public Task TransferCashAsync(CashTransferInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/cash-drawer/transfer", input, ct);

    public Task AdjustCashAsync(CashAdjustmentInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/cash-drawer/adjust", input, ct);

    // ── Receiving, Suppliers & Stock Adjustments ──────────────────────────────

    public Task<ReceivingOptions> GetReceivingOptionsAsync(CancellationToken ct = default) =>
        GetAsync<ReceivingOptions>("api/inventory/options", ct);

    public Task<PagedResult<SupplierRow>> GetSuppliersPagedAsync(
        string? search = null,
        string? balanceFilter = null,
        string? sort = null,
        int page = 1,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (!string.IsNullOrWhiteSpace(search))
            query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(balanceFilter) && balanceFilter != "all")
            query.Add($"balanceFilter={Uri.EscapeDataString(balanceFilter)}");
        if (!string.IsNullOrWhiteSpace(sort))
            query.Add($"sort={Uri.EscapeDataString(sort)}");
        return GetAsync<PagedResult<SupplierRow>>($"api/inventory/suppliers?{string.Join('&', query)}", ct);
    }

    public Task<SupplierDetail?> GetSupplierDetailAsync(int id, int page = 1, int pageSize = 30, CancellationToken ct = default) =>
        GetOptionalAsync<SupplierDetail>($"api/inventory/suppliers/{id}?page={page}&pageSize={pageSize}", ct);

    public Task<int> CreateSupplierAsync(SupplierInput input, CancellationToken ct = default) =>
        SendAsync<SupplierInput, int>(HttpMethod.Post, "api/inventory/suppliers", input, ct);

    public Task<int> PaySupplierAsync(SupplierPaymentInput input, CancellationToken ct = default) =>
        SendAsync<SupplierPaymentInput, int>(HttpMethod.Post, "api/inventory/suppliers/pay", input, ct);

    public Task<StockAdjustmentResult> CreateStockAdjustmentAsync(StockAdjustmentCommand command, CancellationToken ct = default) =>
        SendAsync<StockAdjustmentCommand, StockAdjustmentResult>(HttpMethod.Post, "api/inventory/adjustments", command, ct);

    public Task<IReadOnlyList<ItemRow>> SearchReceivingItemsAsync(string search, int? locationId = null, CancellationToken ct = default)
    {
        var url = $"api/inventory/items?search={Uri.EscapeDataString(search ?? "")}";
        if (locationId.HasValue)
            url += $"&locationId={locationId.Value}";
        return GetAsync<IReadOnlyList<ItemRow>>(url, ct);
    }

    public Task<ReceiveResult> ReceiveStockAsync(ReceiveCommand command, CancellationToken ct = default) =>
        SendAsync<ReceiveCommand, ReceiveResult>(HttpMethod.Post, "api/inventory/receipts", command, ct);

    public Task<ReportPage> GetSalesReportAsync(
        string period = "today",
        DateOnly? start = null,
        DateOnly? end = null,
        string? search = null,
        int page = 1,
        int pageSize = 30,
        int? locationId = null,
        int? categoryId = null,
        int? supplierId = null,
        string? sort = null,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"period={Uri.EscapeDataString(period)}",
            $"page={page}",
            $"pageSize={pageSize}"
        };
        if (start.HasValue) query.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) query.Add($"end={end.Value:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (locationId.HasValue) query.Add($"locationId={locationId.Value}");
        if (categoryId.HasValue) query.Add($"categoryId={categoryId.Value}");
        if (supplierId.HasValue) query.Add($"supplierId={supplierId.Value}");
        if (!string.IsNullOrWhiteSpace(sort)) query.Add($"sort={Uri.EscapeDataString(sort)}");
        return GetAsync<ReportPage>($"api/reports/sales?{string.Join('&', query)}", ct);
    }

    public async Task<string> GetBillInvoiceHtmlAsync(int billId, string format = "a4", CancellationToken ct = default)
    {
        try
        {
            using var response = await _http.GetAsync($"api/sales/bill/{billId}/invoice-html?format={Uri.EscapeDataString(format)}", ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct).ConfigureAwait(false);
            }
            return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new PosApiException($"Cannot reach store server at {_baseUrl}. {ex.Message}");
        }
    }

    public Task<IReadOnlyList<ProductAttributeDefinitionOption>> GetAttributesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ProductAttributeDefinitionOption>>("api/inventory/items/attributes", ct);

    public Task<int> SaveAttributeAsync(ProductAttributeDefinitionInput input, CancellationToken ct = default) =>
        SendAsync<ProductAttributeDefinitionInput, int>(HttpMethod.Post, "api/inventory/items/attributes", input, ct);

    public Task<IReadOnlyList<StockAdjustmentProduct>> SearchStockAdjustmentItemsAsync(int locationId, string? search = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<StockAdjustmentProduct>>($"api/inventory/adjustments/items?locationId={locationId}&search={Uri.EscapeDataString(search ?? "")}", ct);

    // ── Phase 2 Enterprise APIs ───────────────────────────────────────────────

    public Task ChangePasswordAsync(ChangePasswordInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/auth/change-password", input, ct);

    public Task<WorkingDateResponse> GetWorkingDateAsync(CancellationToken ct = default) =>
        GetAsync<WorkingDateResponse>("api/auth/working-date", ct);

    public Task<WorkingDateResponse> SetWorkingDateAsync(DateOnly date, decimal? openingCash = null, CancellationToken ct = default) =>
        SendAsync<WorkingDateRequest, WorkingDateResponse>(HttpMethod.Post, "api/auth/working-date", new WorkingDateRequest(date, openingCash), ct);

    public Task<ReceiptTextResponse?> GetReceiptTextAsync(int billId, int widthMm = 80, CancellationToken ct = default) =>
        GetOptionalAsync<ReceiptTextResponse>($"api/sales/bill/{billId}/receipt-text?width={widthMm}", ct);

    public Task<int> SaveCategoryAsync(CategoryInput input, CancellationToken ct = default) =>
        SendAsync<CategoryInput, int>(HttpMethod.Post, "api/inventory/items/categories", input, ct);

    public Task<UpdatedCountResponse> BulkEditProductsAsync(BulkEditInput input, CancellationToken ct = default) =>
        SendAsync<BulkEditInput, UpdatedCountResponse>(HttpMethod.Post, "api/inventory/items/bulk-edit", input, ct);

    public Task<StockIntelligenceReportData> GetStockIntelligenceAsync(int? locationId = null, bool forceRefresh = false, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (forceRefresh) qs.Add("forceRefresh=true");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<StockIntelligenceReportData>($"api/inventory/items/intelligence{suffix}", ct);
    }

    public Task<InventoryValueReport> GetInventoryValuationAsync(int? locationId = null, int? supplierId = null, int? categoryId = null, string? search = null, int page = 1, int pageSize = 30, CancellationToken ct = default)
    {
        var qs = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (supplierId.HasValue) qs.Add($"supplierId={supplierId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<InventoryValueReport>($"api/inventory/items/valuation?{string.Join('&', qs)}", ct);
    }

    public Task<PagedResult<TransferRow>> GetTransfersAsync(int page = 1, int pageSize = 30, CancellationToken ct = default) =>
        GetAsync<PagedResult<TransferRow>>($"api/inventory/transfers?page={page}&pageSize={pageSize}", ct);

    public Task<TransferResult> CreateTransferAsync(TransferCommand command, CancellationToken ct = default) =>
        SendAsync<TransferCommand, TransferResult>(HttpMethod.Post, "api/inventory/transfers", command, ct);

    public Task<PagedResult<StockAdjustmentHistory>> GetStockAdjustmentsAsync(int page = 1, int pageSize = 30, CancellationToken ct = default) =>
        GetAsync<PagedResult<StockAdjustmentHistory>>($"api/inventory/adjustments/history?page={page}&pageSize={pageSize}", ct);

    public Task<PagedResult<StockTakeRow>> GetStockTakesAsync(int page = 1, int pageSize = 30, CancellationToken ct = default) =>
        GetAsync<PagedResult<StockTakeRow>>($"api/inventory/stock-takes?page={page}&pageSize={pageSize}", ct);

    public Task<StockTakePage?> GetStockTakeAsync(int id, CancellationToken ct = default) =>
        GetOptionalAsync<StockTakePage>($"api/inventory/stock-takes/{id}", ct);

    public Task<int> StartStockTakeAsync(int locationId, CancellationToken ct = default) =>
        SendAsync<StockTakeStartInput, int>(HttpMethod.Post, "api/inventory/stock-takes", new StockTakeStartInput { RequestId = Guid.NewGuid(), LocationId = locationId }, ct);

    public Task<StockTakePage> SaveStockTakeCountsAsync(int id, StockTakeSave input, CancellationToken ct = default) =>
        SendAsync<StockTakeSave, StockTakePage>(HttpMethod.Post, $"api/inventory/stock-takes/{id}/counts", input, ct);

    public Task<StockTakePage> ApplyStockTakeAsync(int id, StockTakeApply input, CancellationToken ct = default) =>
        SendAsync<StockTakeApply, StockTakePage>(HttpMethod.Post, $"api/inventory/stock-takes/{id}/apply", input, ct);

    public Task DiscardStockTakeAsync(int id, CancellationToken ct = default) =>
        DeleteAsync($"api/inventory/stock-takes/{id}", ct);

    public Task<IReadOnlyList<LocationRow>> GetStockLocationsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<LocationRow>>("api/inventory/locations", ct);

    public Task<int> CreateLocationAsync(LocationInput input, CancellationToken ct = default) =>
        SendAsync<LocationInput, int>(HttpMethod.Post, "api/inventory/locations", input, ct);

    public Task UpdateLocationSellingAsync(int id, bool canSell, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Put, $"api/inventory/locations/{id}", new UpdateLocationSellingInput(canSell), ct);

    public Task<ClosingTotals> GetFinanceSummaryAsync(DateOnly? date = null, string period = "day", int? locationId = null, CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (date.HasValue) qs.Add($"date={date.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        return GetAsync<ClosingTotals>($"api/finance/summary?{string.Join('&', qs)}", ct);
    }

    public Task<MoneyEntryPage> GetMoneyEntriesAsync(string kind, DateOnly? date = null, int page = 1, int pageSize = 30, CancellationToken ct = default)
    {
        var qs = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (date.HasValue) qs.Add($"date={date.Value:yyyy-MM-dd}");
        return GetAsync<MoneyEntryPage>($"api/entries/{Uri.EscapeDataString(kind)}?{string.Join('&', qs)}", ct);
    }

    public Task<MoneyEntryResult> RecordExpenseAsync(MoneyEntryCommand command, CancellationToken ct = default) =>
        SendAsync<MoneyEntryCommand, MoneyEntryResult>(HttpMethod.Post, "api/entries/expense", command, ct);

    public Task DeleteMoneyEntryAsync(string kind, int id, CancellationToken ct = default) =>
        DeleteAsync($"api/entries/{Uri.EscapeDataString(kind)}/{id}", ct);

    public Task<int> SaveExpenseCategoryAsync(ExpenseCategoryInput input, CancellationToken ct = default) =>
        SendAsync<ExpenseCategoryInput, int>(HttpMethod.Post, "api/entries/categories", input, ct);

    public Task<PaymentClearingPageData> GetPaymentClearingAsync(int? locationId = null, PaymentMethod? method = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (method.HasValue) qs.Add($"method={method.Value}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<PaymentClearingPageData>($"api/finance/clearing{suffix}", ct);
    }

    public Task<int> RecordClearingPayoutAsync(RecordPayoutInput input, CancellationToken ct = default) =>
        SendAsync<RecordPayoutInput, int>(HttpMethod.Post, "api/finance/clearing/payout", input, ct);

    public Task<DeliveryClearingPageData> GetDeliveryClearingAsync(int? locationId = null, CancellationToken ct = default)
    {
        var qs = locationId.HasValue ? $"?locationId={locationId.Value}" : "";
        return GetAsync<DeliveryClearingPageData>($"api/delivery/clearing{qs}", ct);
    }

    public Task<int> MarkDeliveryDeliveredAsync(MarkDeliveredInput input, CancellationToken ct = default) =>
        SendAsync<MarkDeliveredInput, int>(HttpMethod.Post, "api/delivery/clearing/deliver", input, ct);

    public Task<int> ReturnDeliveryAsync(ReturnDeliveryInput input, CancellationToken ct = default) =>
        SendAsync<ReturnDeliveryInput, int>(HttpMethod.Post, "api/delivery/clearing/return", input, ct);

    public Task<int> RecordCodPayoutAsync(RecordPayoutInput input, CancellationToken ct = default) =>
        SendAsync<RecordPayoutInput, int>(HttpMethod.Post, "api/delivery/clearing/payout", input, ct);

    public async Task<byte[]> DownloadClosingExcelAsync(DateOnly date, string period = "day", int? locationId = null, CancellationToken ct = default)
    {
        var qs = new List<string> { $"date={date:yyyy-MM-dd}", $"period={Uri.EscapeDataString(period)}" };
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        using var response = await _http.GetAsync($"api/finance/summary.xlsx?{string.Join('&', qs)}", ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct).ConfigureAwait(false);
        }
        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    public Task<BankPage> GetBankAsync(CancellationToken ct = default) =>
        GetAsync<BankPage>("api/finance/bank", ct);

    public Task SaveBankAsync(BankInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/finance/bank", input, ct);

    public Task<DebtPage> GetDebtsAsync(int? lenderId = null, CancellationToken ct = default)
    {
        var qs = lenderId.HasValue ? $"?lenderId={lenderId.Value}" : "";
        return GetAsync<DebtPage>($"api/finance/debts{qs}", ct);
    }

    public Task<IdResponse> AddLenderAsync(LenderInput input, CancellationToken ct = default) =>
        SendAsync<LenderInput, IdResponse>(HttpMethod.Post, "api/finance/debts/lenders", input, ct);

    public Task<IdResponse> PostDebtAsync(DebtPaymentInput input, CancellationToken ct = default) =>
        SendAsync<DebtPaymentInput, IdResponse>(HttpMethod.Post, "api/finance/debts/post", input, ct);

    public Task<PayrollSetup> GetPayrollAsync(DateOnly? month = null, string? search = null, int page = 1, int pageSize = 30, CancellationToken ct = default)
    {
        var qs = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (month.HasValue) qs.Add($"month={month.Value:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<PayrollSetup>($"api/finance/employees?{string.Join('&', qs)}", ct);
    }

    public Task<IdResponse> SaveEmployeeAsync(EmployeeInput input, CancellationToken ct = default) =>
        SendAsync<EmployeeInput, IdResponse>(HttpMethod.Post, "api/finance/employees", input, ct);

    public Task CreateSalaryAsync(SalaryInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/finance/payroll", input, ct);

    public Task<BalanceStatement> GetStatementAsync(
        string account,
        string period = "today",
        DateOnly? start = null,
        DateOnly? end = null,
        int? drawerId = null,
        int page = 1,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}", $"page={page}", $"pageSize={pageSize}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (drawerId.HasValue) qs.Add($"drawerId={drawerId.Value}");
        return GetAsync<BalanceStatement>($"api/finance/statements/{account}?{string.Join('&', qs)}", ct);
    }

    public Task<ProfitReport> GetProfitReportAsync(string period = "today", DateOnly? start = null, DateOnly? end = null, string? groupBy = null, CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(groupBy)) qs.Add($"groupBy={Uri.EscapeDataString(groupBy)}");
        return GetAsync<ProfitReport>($"api/reports/profit?{string.Join('&', qs)}", ct);
    }

    public Task<ReceivingActivityReport> GetReceivingReportAsync(
        string period = "today",
        DateOnly? start = null,
        DateOnly? end = null,
        int? locationId = null,
        int? supplierId = null,
        int? categoryId = null,
        string? search = null,
        string? sort = null,
        int page = 1,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}", $"page={page}", $"pageSize={pageSize}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (supplierId.HasValue) qs.Add($"supplierId={supplierId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(sort)) qs.Add($"sort={Uri.EscapeDataString(sort)}");
        return GetAsync<ReceivingActivityReport>($"api/reports/receiving?{string.Join('&', qs)}", ct);
    }

    public Task<ProductSalesReport> GetProductSalesReportAsync(
        string period = "today",
        DateOnly? start = null,
        DateOnly? end = null,
        int? locationId = null,
        int? supplierId = null,
        int? categoryId = null,
        string? search = null,
        string? sort = null,
        int page = 1,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}", $"page={page}", $"pageSize={pageSize}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (supplierId.HasValue) qs.Add($"supplierId={supplierId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(sort)) qs.Add($"sort={Uri.EscapeDataString(sort)}");
        return GetAsync<ProductSalesReport>($"api/reports/products?{string.Join('&', qs)}", ct);
    }

    public Task<ExpenseReportDto> GetExpenseReportAsync(
        string period = "month",
        DateOnly? start = null,
        DateOnly? end = null,
        int? locationId = null,
        int? categoryId = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<ExpenseReportDto>($"api/reports/expenses?{string.Join('&', qs)}", ct);
    }

    public Task<StockLossReportPage> GetStockLossReportAsync(
        string period = "month",
        DateOnly? start = null,
        DateOnly? end = null,
        int? locationId = null,
        int? supplierId = null,
        int? categoryId = null,
        string? search = null,
        int page = 1,
        int pageSize = 30,
        CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}", $"page={page}", $"pageSize={pageSize}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (supplierId.HasValue) qs.Add($"supplierId={supplierId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<StockLossReportPage>($"api/reports/stock-loss?{string.Join('&', qs)}", ct);
    }

    public Task<CategoryPerformanceReportData> GetCategoryAnalyticsAsync(
        DateOnly? start = null, DateOnly? end = null, int? locationId = null, int? supplierId = null, string? search = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (supplierId.HasValue) qs.Add($"supplierId={supplierId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<CategoryPerformanceReportData>($"api/reports/analytics/categories{suffix}", ct);
    }

    public Task<SupplierSalesPerformanceReportData> GetSupplierAnalyticsAsync(
        DateOnly? start = null, DateOnly? end = null, int? locationId = null, int? categoryId = null, string? search = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<SupplierSalesPerformanceReportData>($"api/reports/analytics/suppliers{suffix}", ct);
    }

    public Task<InventoryVelocityReportData> GetVelocityAnalyticsAsync(
        int daysThreshold = 60, int? locationId = null, int? categoryId = null, int? supplierId = null, string? search = null, CancellationToken ct = default)
    {
        var qs = new List<string> { $"daysThreshold={daysThreshold}" };
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (supplierId.HasValue) qs.Add($"supplierId={supplierId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<InventoryVelocityReportData>($"api/reports/analytics/velocity?{string.Join('&', qs)}", ct);
    }

    public Task<SalesTimelineReportData> GetTimelineAnalyticsAsync(
        DateOnly? start = null, DateOnly? end = null, int? locationId = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<SalesTimelineReportData>($"api/reports/analytics/timeline{suffix}", ct);
    }

    public Task<CustomerAnalyticsReport> GetCustomerAnalyticsAsync(
        string period = "all", DateOnly? start = null, DateOnly? end = null, string? segment = null, string? search = null, string? sort = null, CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(segment) && segment != "all") qs.Add($"segment={Uri.EscapeDataString(segment)}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(sort)) qs.Add($"sort={Uri.EscapeDataString(sort)}");
        return GetAsync<CustomerAnalyticsReport>($"api/reports/analytics/customers?{string.Join('&', qs)}", ct);
    }

    public Task<MarginMatrixReportData> GetMarginMatrixAsync(
        DateOnly? start = null, DateOnly? end = null, int? locationId = null, int? categoryId = null, int? supplierId = null, string? search = null, string mode = "ai", CancellationToken ct = default)
    {
        var qs = new List<string> { $"mode={Uri.EscapeDataString(mode)}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (categoryId.HasValue) qs.Add($"categoryId={categoryId.Value}");
        if (supplierId.HasValue) qs.Add($"supplierId={supplierId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<MarginMatrixReportData>($"api/reports/analytics/margin-matrix?{string.Join('&', qs)}", ct);
    }

    public Task<SalesTimingReport> GetSalesTimingAsync(
        DateOnly? start = null, DateOnly? end = null, int? locationId = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<SalesTimingReport>($"api/reports/sales-timing{suffix}", ct);
    }

    public Task<OutstandingAccountsReport> GetOutstandingAccountsAsync(
        bool suppliers = false, bool credits = false, string? search = null, int page = 1, CancellationToken ct = default)
    {
        var qs = new List<string> { $"suppliers={suppliers.ToString().ToLowerInvariant()}", $"credits={credits.ToString().ToLowerInvariant()}", $"page={page}" };
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<OutstandingAccountsReport>($"api/reports/outstanding-accounts?{string.Join('&', qs)}", ct);
    }

    public Task<StockStatement> GetStockStatementAsync(
        int? productId = null, int? locationId = null, string period = "month", DateOnly? start = null, DateOnly? end = null, int page = 1, CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}", $"page={page}" };
        if (productId.HasValue) qs.Add($"productId={productId.Value}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        return GetAsync<StockStatement>($"api/reports/statements/stock?{string.Join('&', qs)}", ct);
    }

    public Task<ServicingReportData> GetServicingReportAsync(
        DateOnly? start = null, DateOnly? end = null, int? locationId = null, int? technicianId = null, string? search = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (technicianId.HasValue) qs.Add($"technicianId={technicianId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<ServicingReportData>($"api/servicing/report{suffix}", ct);
    }

    public Task<DeliveryMarginReportDto> GetDeliveryMarginReportAsync(
        DateOnly? start = null, DateOnly? end = null, int? locationId = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<DeliveryMarginReportDto>($"api/delivery/clearing/margin{suffix}", ct);
    }

    public Task<FinancialMonthRange> GetMonthRangeAsync(
        string? from = null, string? to = null, int? locationId = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(from)) qs.Add($"from={Uri.EscapeDataString(from)}");
        if (!string.IsNullOrWhiteSpace(to)) qs.Add($"to={Uri.EscapeDataString(to)}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<FinancialMonthRange>($"api/finance/month-range{suffix}", ct);
    }

    public async Task<byte[]> DownloadMonthRangeExcelAsync(string from, string to, int? locationId = null, CancellationToken ct = default)
    {
        var qs = new List<string> { $"from={Uri.EscapeDataString(from)}", $"to={Uri.EscapeDataString(to)}" };
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        using var response = await _http.GetAsync($"api/finance/report.xlsx?{string.Join('&', qs)}", ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct).ConfigureAwait(false);
        }
        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    public async Task<byte[]> GetBillPdfAsync(int id, string format = "a4", CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"api/sales/bill/{id}/pdf?format={Uri.EscapeDataString(format)}", ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct).ConfigureAwait(false);
        }
        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    public Task GenerateMissingBarcodesAsync(IReadOnlyList<int> ids, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/inventory/items/labels/generate-missing", new GenerateBarcodesRequest([.. ids]), ct);

    public async Task<byte[]> GetBarcodeLabelsPdfAsync(IReadOnlyList<int> ids, int copies = 1, string size = "40x25", CancellationToken ct = default)
    {
        var idsParam = string.Join(',', ids.Distinct());
        using var response = await _http.GetAsync($"api/inventory/items/labels/pdf?ids={Uri.EscapeDataString(idsParam)}&copies={copies}&size={Uri.EscapeDataString(size)}", ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct).ConfigureAwait(false);
        }
        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<ImportStatus>> GetImportsAsync(string kind, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ImportStatus>>($"api/imports/{Uri.EscapeDataString(kind)}", ct);

    public Task<ImportStatus> EnqueueImportAsync(string kind, ImportInput input, CancellationToken ct = default) =>
        SendAsync<ImportInput, ImportStatus>(HttpMethod.Post, $"api/imports/{Uri.EscapeDataString(kind)}", input, ct);

    public Task<IReadOnlyList<DateCorrectionCandidate>> SearchDateCorrectionsAsync(
        string type = "sale", string? query = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        var qs = new List<string> { $"type={Uri.EscapeDataString(type)}" };
        if (!string.IsNullOrWhiteSpace(query)) qs.Add($"q={Uri.EscapeDataString(query.Trim())}");
        if (from.HasValue) qs.Add($"from={from.Value:yyyy-MM-dd}");
        if (to.HasValue) qs.Add($"to={to.Value:yyyy-MM-dd}");
        return GetAsync<IReadOnlyList<DateCorrectionCandidate>>($"api/admin/date-corrections?{string.Join('&', qs)}", ct);
    }

    public Task<UpdatedCountResponse> ApplyDateCorrectionAsync(DateCorrectionApplyRequest request, CancellationToken ct = default) =>
        SendAsync<DateCorrectionApplyRequest, UpdatedCountResponse>(HttpMethod.Post, "api/admin/date-corrections", request, ct);

    public Task<EditableRecord?> GetEditableRecordAsync(string kind, int id, CancellationToken ct = default) =>
        GetOptionalAsync<EditableRecord>($"api/admin/records/{Uri.EscapeDataString(kind)}/{id}", ct);

    public Task UpdateEditableRecordAsync(string kind, int id, EditableRecordActionRequest request, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, $"api/admin/records/{Uri.EscapeDataString(kind)}/{id}", request, ct);

    public async Task<string> DownloadCsvReportAsync(
        string kind,
        string period = "month",
        DateOnly? start = null,
        DateOnly? end = null,
        int? locationId = null,
        string? search = null,
        string? sort = null,
        CancellationToken ct = default)
    {
        var qs = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (start.HasValue) qs.Add($"start={start.Value:yyyy-MM-dd}");
        if (end.HasValue) qs.Add($"end={end.Value:yyyy-MM-dd}");
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(sort)) qs.Add($"sort={Uri.EscapeDataString(sort)}");
        using var response = await _http.GetAsync($"api/reports/export/{Uri.EscapeDataString(kind)}?{string.Join('&', qs)}", ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct).ConfigureAwait(false);
        }
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    public Task<MobileServicingPageData> GetServicingAsync(int? locationId = null, DateOnly? date = null, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (locationId.HasValue) qs.Add($"locationId={locationId.Value}");
        if (date.HasValue) qs.Add($"date={date.Value:yyyy-MM-dd}");
        var suffix = qs.Count > 0 ? "?" + string.Join('&', qs) : "";
        return GetAsync<MobileServicingPageData>($"api/servicing{suffix}", ct);
    }

    public Task<IdResponse> SaveTechnicianAsync(TechnicianInput input, CancellationToken ct = default) =>
        SendAsync<TechnicianInput, IdResponse>(HttpMethod.Post, "api/servicing/technicians", input, ct);

    public Task<IdResponse> SaveServicingEntryAsync(MobileServicingEntryInput input, CancellationToken ct = default) =>
        SendAsync<MobileServicingEntryInput, IdResponse>(HttpMethod.Post, "api/servicing/entries", input, ct);

    public Task VoidServicingEntryAsync(int id, string reason, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, $"api/servicing/entries/{id}/void", new VoidReasonRequest(reason), ct);

    public Task<DepositServicingResponse> DepositServicingProfitAsync(DateOnly date, int locationId, CancellationToken ct = default) =>
        SendAsync<DepositServicingRequest, DepositServicingResponse>(HttpMethod.Post, "api/servicing/deposit-profit", new DepositServicingRequest(date, locationId), ct);

    public Task<AppCustomizationSettings> GetStoreSettingsAsync(CancellationToken ct = default) =>
        GetAsync<AppCustomizationSettings>("api/admin/settings", ct);

    public Task<AppCustomizationSettings> SaveStoreSettingsAsync(AppCustomizationInput input, CancellationToken ct = default) =>
        SendAsync<AppCustomizationInput, AppCustomizationSettings>(HttpMethod.Put, "api/admin/settings", input, ct);

    public async Task<AppCustomizationSettings> ResetStoreSettingsAsync(CancellationToken ct = default)
    {
        using var request = await CreateProtectedRequestAsync(HttpMethod.Post, "api/admin/settings/reset", ct).ConfigureAwait(false);
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        return await ReadResponseAsync<AppCustomizationSettings>(response, suppressUnauthorizedEvent: false, ct).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<RolePermissionMatrixRow>> GetRolePermissionsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<RolePermissionMatrixRow>>("api/admin/roles/permissions", ct);

    public Task SaveRolePermissionsAsync(RolePermissionsUpdateRequest input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Put, "api/admin/roles/permissions", input, ct);

    public Task<PagedResult<UserListItem>> GetAdminUsersAsync(int page = 1, int pageSize = 30, CancellationToken ct = default) =>
        GetAsync<PagedResult<UserListItem>>($"api/admin/users?page={page}&pageSize={pageSize}", ct);

    public Task CreateAdminUserAsync(UserEditorInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/admin/users", input, ct);

    public Task UpdateAdminUserAsync(int id, UserEditorInput input, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Put, $"api/admin/users/{id}", input, ct);

    public Task<TradingCalendarPageData> GetTradingCalendarAsync(int? year = null, CancellationToken ct = default)
    {
        var qs = year.HasValue ? $"?year={year.Value}" : "";
        return GetAsync<TradingCalendarPageData>($"api/admin/trading-calendar{qs}", ct);
    }

    public Task<NonTradingDayDto> MarkClosedDayAsync(MarkNonTradingDayInput input, CancellationToken ct = default) =>
        SendAsync<MarkNonTradingDayInput, NonTradingDayDto>(HttpMethod.Post, "api/admin/trading-calendar/closed", input, ct);

    public Task RemoveClosedDayAsync(int id, CancellationToken ct = default) =>
        DeleteAsync($"api/admin/trading-calendar/closed/{id}", ct);

    public Task<PagedResult<AuditLogRow>> GetAuditLogsAsync(string? recordType = null, string? search = null, int page = 1, int pageSize = 30, CancellationToken ct = default)
    {
        var qs = new List<string> { $"page={page}", $"pageSize={pageSize}" };
        if (!string.IsNullOrWhiteSpace(recordType)) qs.Add($"recordType={Uri.EscapeDataString(recordType)}");
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search.Trim())}");
        return GetAsync<PagedResult<AuditLogRow>>($"api/admin/audit?{string.Join('&', qs)}", ct);
    }

    // ── HTTP helpers ──────────────────────────────────────────────────────────

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync(path, ct);
            return await ReadResponseAsync<T>(response, suppressUnauthorizedEvent: false, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new PosApiException($"Cannot reach store server at {_baseUrl}. {ex.Message}");
        }
    }

    private async Task<T?> GetOptionalAsync<T>(string path, CancellationToken ct) where T : class
    {
        try
        {
            using var response = await _http.GetAsync(path, ct);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent)
            {
                return null;
            }
            return await ReadResponseAsync<T>(response, suppressUnauthorizedEvent: false, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new PosApiException($"Cannot reach store server at {_baseUrl}. {ex.Message}");
        }
    }

    private async Task<TResult> SendAsync<TInput, TResult>(HttpMethod method, string path, TInput payload, CancellationToken ct)
    {
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                using var request = await CreateProtectedRequestAsync(method, path, ct);
                request.Content = JsonContent.Create(payload, options: JsonOptions);
                using var response = await _http.SendAsync(request, ct);
                if (response.StatusCode == HttpStatusCode.BadRequest && attempt == 0)
                {
                    _csrfToken = null;
                    continue;
                }
                return await ReadResponseAsync<TResult>(response, suppressUnauthorizedEvent: false, ct);
            }
            throw new PosApiException("Request could not be completed.");
        }
        catch (HttpRequestException ex)
        {
            throw new PosApiException($"Cannot reach store server at {_baseUrl}. {ex.Message}");
        }
    }

    private async Task SendNoContentAsync<TInput>(HttpMethod method, string path, TInput payload, CancellationToken ct)
    {
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                using var request = await CreateProtectedRequestAsync(method, path, ct);
                request.Content = JsonContent.Create(payload, options: JsonOptions);
                using var response = await _http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
                if (response.StatusCode == HttpStatusCode.BadRequest && attempt == 0)
                {
                    _csrfToken = null;
                    continue;
                }
                await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct);
            }
        }
        catch (HttpRequestException ex)
        {
            throw new PosApiException($"Cannot reach store server at {_baseUrl}. {ex.Message}");
        }
    }

    private async Task DeleteAsync(string path, CancellationToken ct)
    {
        try
        {
            using var request = await CreateProtectedRequestAsync(HttpMethod.Delete, path, ct);
            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                _csrfToken = null;
                await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent: false, ct);
            }
        }
        catch (HttpRequestException ex)
        {
            throw new PosApiException($"Cannot reach store server at {_baseUrl}. {ex.Message}");
        }
    }

    private async Task<HttpRequestMessage> CreateProtectedRequestAsync(HttpMethod method, string path, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(_csrfToken))
        {
            await RefreshAntiforgeryTokenAsync(ct);
        }

        var request = new HttpRequestMessage(method, path);
        if (!string.IsNullOrEmpty(_csrfToken))
        {
            request.Headers.Add("X-CSRF-TOKEN", _csrfToken);
        }
        return request;
    }

    private async Task RefreshAntiforgeryTokenAsync(CancellationToken ct)
    {
        using var response = await _http.GetAsync("api/auth/antiforgery", ct);
        if (response.IsSuccessStatusCode)
        {
            var token = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>(JsonOptions, ct);
            _csrfToken = token?.Token;
        }
    }

    private async Task<T?> DeserializeBodyAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        if (bytes.Length == 0)
        {
            return default;
        }
        return await Task.Run(() => JsonSerializer.Deserialize<T>(bytes, JsonOptions), ct).ConfigureAwait(false);
    }

    private void LoadPersistedCookies(string baseUrl)
    {
        try
        {
            if (!File.Exists(CookieCachePath)) return;
            var json = File.ReadAllText(CookieCachePath);
            var saved = JsonSerializer.Deserialize<List<SavedSessionCookie>>(json, JsonOptions);
            if (saved is null || saved.Count == 0) return;

            var uri = new Uri(baseUrl.TrimEnd('/') + "/");
            foreach (var c in saved)
            {
                if (string.IsNullOrWhiteSpace(c.Name)) continue;
                var domain = string.IsNullOrWhiteSpace(c.Domain) ? uri.Host : c.Domain;
                if (!string.Equals(domain.TrimStart('.'), uri.Host, StringComparison.OrdinalIgnoreCase) &&
                    !uri.Host.EndsWith("." + domain.TrimStart('.'), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                _cookies.Add(uri, new Cookie(c.Name, c.Value, string.IsNullOrWhiteSpace(c.Path) ? "/" : c.Path, uri.Host));
            }
        }
        catch
        {
            // Ignore corrupt/unreadable session cache.
        }
    }

    private void PersistCookies()
    {
        try
        {
            var uri = new Uri(_baseUrl.TrimEnd('/') + "/");
            var list = new List<SavedSessionCookie>();
            foreach (Cookie c in _cookies.GetCookies(uri))
            {
                if (!c.Expired && !string.IsNullOrEmpty(c.Name))
                {
                    list.Add(new SavedSessionCookie(c.Name, c.Value, c.Path, c.Domain));
                }
            }
            var json = JsonSerializer.Serialize(list, JsonOptions);
            File.WriteAllText(CookieCachePath, json);
        }
        catch
        {
            // Ignore non-fatal storage failures.
        }
    }

    private static void ClearPersistedCookies()
    {
        try
        {
            if (File.Exists(CookieCachePath))
            {
                File.Delete(CookieCachePath);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }

    private async Task<T> ReadResponseAsync<T>(HttpResponseMessage response, bool suppressUnauthorizedEvent, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            await ReadErrorAndThrowAsync(response, suppressUnauthorizedEvent, ct).ConfigureAwait(false);
        }

        var data = await DeserializeBodyAsync<T>(response, ct).ConfigureAwait(false);
        return data ?? throw new PosApiException("The server returned an empty response.", response.StatusCode);
    }

    private async Task ReadErrorAndThrowAsync(HttpResponseMessage response, bool suppressUnauthorizedEvent, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized && !suppressUnauthorizedEvent)
        {
            ClearPersistedCookies();
            SessionExpired?.Invoke();
        }

        var fallback = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Your session expired. Sign in again.",
            HttpStatusCode.Forbidden => "Your account does not have permission for this action.",
            HttpStatusCode.NotFound => "The requested record was not found.",
            (HttpStatusCode)423 => "This account is temporarily locked.",
            _ => $"Request failed ({(int)response.StatusCode})."
        };

        try
        {
            var err = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions, ct);
            if (!string.IsNullOrWhiteSpace(err?.Message))
            {
                fallback = err.Message;
            }
        }
        catch (JsonException)
        {
            // Ignore non-JSON error bodies.
        }

        throw new PosApiException(fallback, response.StatusCode);
    }
}
