using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Shared.Security;
using JASIntStoreManagement.Endpoints;
using JASIntStoreManagement.Persistence;
using JASIntStoreManagement.Persistence.Entities;
using JASIntStoreManagement.Security;
using JASIntStoreManagement.Services;
using System.Security.Claims;

namespace JASIntStoreManagement.Tests.Unit.Endpoints;

public class PosEndpointTests
{
    private static (IServiceScopeFactory ScopeFactory, ServiceProvider Provider) BuildInMemoryServices()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddLogging();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["StoreName"] = "JAS Test Store",
                ["CurrencyCode"] = "BDT",
                ["BusinessTimeZone"] = "Asia/Dhaka"
            })
            .Build();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<AppSettingsConfigurationProvider>();
        services.AddScoped<AppSettingsService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<SalesService>();

        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<IServiceScopeFactory>(), provider);
    }

    private static ClaimsPrincipal CreateUserPrincipal(int userId = 1, string role = AppRoles.Admin) =>
        new(new ClaimsIdentity([
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, "tester"),
            new(ClaimTypes.Role, role)
        ], "TestAuth"));

    private static async Task SeedCatalogAsync(IServiceScopeFactory scopes)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var role = new Microsoft.AspNetCore.Identity.IdentityRole<int> { Id = 1, Name = AppRoles.Admin, NormalizedName = "ADMIN" };
        db.Roles.Add(role);
        db.Users.Add(new User { Id = 1, UserName = "tester", NormalizedUserName = "TESTER", CashLocationId = 1 });
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<int> { UserId = 1, RoleId = 1 });

        var loc = new StockLocation { Id = 1, Code = "MAIN", Name = "Main Store", NormalizedName = "MAINSTORE", CanSell = true };
        var cat = new Category { Id = 1, Name = "Electronics", NormalizedName = "ELECTRONICS" };
        var sup = new Supplier { Id = 1, Name = "Default Supplier", NormalizedName = "DEFAULTSUPPLIER" };
        db.StockLocations.Add(loc);
        db.Categories.Add(cat);
        db.Suppliers.Add(sup);

        var prod = new Product
        {
            Id = 10,
            Name = "USB-C Cable",
            NormalizedName = "USBCCABLE",
            Barcode = "8900010",
            Unit = "piece",
            CostPrice = 100m,
            SellingPrice = 250m,
            SupplierId = 1,
            CategoryId = 1,
            ReorderLevel = 2
        };
        db.Products.Add(prod);
        db.InventoryBalances.Add(new InventoryBalance { Id = 1, ProductId = 10, StockLocationId = 1, QuantityOnHand = 15m });
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task EndpointGroups_MapAllMobilePosRoutes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString("N")));
        builder.Services.AddAuthentication().AddIdentityCookies();
        builder.Services.AddIdentityCore<User>()
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();
        builder.Services.AddInventoryUi();
        builder.Services.AddPosAuthorization();
        var app = builder.Build();

        app.MapGroup("/api/auth").MapAuthEndpoints();
        app.MapGroup("/api/dashboard").MapDashboardEndpoints();
        app.MapGroup("/api/catalog").MapCatalogEndpoints();
        app.MapGroup("/api/customers").MapCustomerEndpoints();
        app.MapGroup("/api/cash-drawer").MapCashDrawerEndpoints();
        app.MapGroup("/api/sales").MapSalesEndpoints();
        app.MapGroup("/api/reports").MapReportEndpoints();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(ds => ds.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(e => (e.RoutePattern.RawText ?? "").TrimEnd('/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        await endpoints.Contains("/api/auth/login").Should().BeTrue();
        await endpoints.Contains("/api/auth/me").Should().BeTrue();
        await endpoints.Contains("/api/auth/antiforgery").Should().BeTrue();
        await endpoints.Contains("/api/dashboard").Should().BeTrue();
        await endpoints.Contains("/api/catalog").Should().BeTrue();
        await endpoints.Contains("/api/catalog/{id:int}").Should().BeTrue();
        await endpoints.Contains("/api/customers").Should().BeTrue();
        await endpoints.Contains("/api/customers/{id:int}").Should().BeTrue();
        await endpoints.Contains("/api/cash-drawer").Should().BeTrue();
        await endpoints.Contains("/api/cash-drawer/open").Should().BeTrue();
        await endpoints.Contains("/api/cash-drawer/close").Should().BeTrue();
        await endpoints.Contains("/api/sales/bill/{id:int}").Should().BeTrue();
        await endpoints.Contains("/api/sales/bill/{id:int}/void").Should().BeTrue();
        await endpoints.Contains("/api/reports/sales").Should().BeTrue();
        await endpoints.Contains("/api/reports/profit").Should().BeTrue();
    }

    [Test]
    public async Task CatalogEndpoints_ListAsync_ReturnsPagedResultWithMatchingProduct()
    {
        var (scopes, provider) = BuildInMemoryServices();
        using var _ = provider;
        await SeedCatalogAsync(scopes);

        await using var scope = scopes.CreateAsyncScope();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var ctx = new DefaultHttpContext { User = CreateUserPrincipal() };

        var paged = await CatalogEndpoints.ListAsync("USB", null, null, null, null, null, 1, 20, ctx, inventory);

        await paged.Pagination.Total.Should().BeEqualTo(1);
        await paged.Items.Count.Should().BeEqualTo(1);
        await paged.Items[0].Name.Should().BeEqualTo("USB-C Cable");
        await paged.Items[0].Stock.Should().BeEqualTo(15m);
    }

    [Test]
    public async Task CatalogEndpoints_DetailAsync_ReturnsNotFoundForMissingProduct()
    {
        var (scopes, provider) = BuildInMemoryServices();
        using var _ = provider;
        await SeedCatalogAsync(scopes);

        await using var scope = scopes.CreateAsyncScope();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
        var ctx = new DefaultHttpContext { User = CreateUserPrincipal() };

        var result = await CatalogEndpoints.DetailAsync(9999, null, 1, ctx, inventory);

        await (result is Microsoft.AspNetCore.Http.HttpResults.NotFound<InventoryApiError>).Should().BeTrue();
    }

    [Test]
    public async Task CustomerEndpoints_ListAsync_ReturnsEmptyDirectoryInitially()
    {
        var (scopes, provider) = BuildInMemoryServices();
        using var _ = provider;
        await SeedCatalogAsync(scopes);

        await using var scope = scopes.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();
        var ctx = new DefaultHttpContext { User = CreateUserPrincipal() };

        var dir = await CustomerEndpoints.ListAsync(null, 1, 30, ctx, customers);

        await dir.Listing.Items.Count.Should().BeEqualTo(0);
        await dir.Due.Should().BeEqualTo(0m);
    }
}
