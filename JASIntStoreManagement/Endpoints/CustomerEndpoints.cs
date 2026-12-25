using JASIntStoreManagement.Shared.DTOs;
using JASIntStoreManagement.Security;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Endpoints;

public static class CustomerEndpoints
{
    public static RouteGroupBuilder MapCustomerEndpoints(this RouteGroupBuilder group)
    {
        group.RequireAuthorization(AppPolicies.MakeSales);
        group.AddEndpointFilter<StoreRequestFilter>();
        group.MapGet("", ListAsync);
        group.MapGet("/{id:int}", GetAsync);
        group.MapPost("", CreateAsync);
        return group;
    }

    public static Task<CustomerDirectory> ListAsync(
        string? search,
        int? page,
        int? pageSize,
        HttpContext context,
        CustomerService customers,
        string? balanceFilter = null,
        string? sort = null)
    {
        return customers.PageAsync(
            context.User,
            search,
            Math.Max(1, page ?? 1),
            Math.Clamp(pageSize ?? 30, 1, 100),
            context.RequestAborted,
            balanceFilter,
            sort);
    }

    public static async Task<IResult> GetAsync(
        int id,
        int? page,
        int? pageSize,
        HttpContext context,
        CustomerService customers)
    {
        var account = await customers.ReadAsync(
            context.User,
            id,
            context.RequestAborted,
            Math.Max(1, page ?? 1),
            Math.Clamp(pageSize ?? 30, 1, 100));

        return account is null
            ? Results.NotFound(new InventoryApiError("Customer not found."))
            : Results.Ok(account);
    }

    public static Task<int> CreateAsync(CustomerInput input, HttpContext context, SalesService sales)
    {
        return sales.AddCustomerAsync(context.User, input, context.RequestAborted);
    }
}
