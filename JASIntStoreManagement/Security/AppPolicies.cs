using JASIntStoreManagement.Shared.Security;
using Microsoft.AspNetCore.Authorization;

namespace JASIntStoreManagement.Security;

public static class AppPolicies
{
    public const string ManageStockAdjustment = AppPolicyNames.ManageStockAdjustment;
    public const string ManageUsers = AppPolicyNames.ManageUsers;
    public const string ManageInventory = AppPolicyNames.ManageInventory;
    public const string ViewCostPrice = AppPolicyNames.ViewCostPrice;
    public const string MakeSales = AppPolicyNames.MakeSales;
    public const string ManageDrawer = AppPolicyNames.ManageDrawer;
    public const string RecordExpense = AppPolicyNames.RecordExpense;
    public const string ManagePayroll = AppPolicyNames.ManagePayroll;
    public const string ManageParties = AppPolicyNames.ManageParties;
    public const string ApplyDiscount = AppPolicyNames.ApplyDiscount;
    public const string VoidSale = AppPolicyNames.VoidSale;
    public const string ViewFinancialReports = AppPolicyNames.ViewFinancialReports;
    public const string ManageDebtAndBanking = AppPolicyNames.ManageDebtAndBanking;
    public const string ManageDebt = AppPolicyNames.ManageDebt;
    public const string ManagePaymentClearing = AppPolicyNames.ManagePaymentClearing;
    public const string ManageCashTransfers = AppPolicyNames.ManageCashTransfers;
    public const string ManageServicing = AppPolicyNames.ManageServicing;

    public static IServiceCollection AddPosAuthorization(this IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, DynamicPolicyAuthorizationHandler>();
        return services.AddAuthorization(options =>
        {
            options.AddPolicy(ManageStockAdjustment, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManageStockAdjustment)));
            options.AddPolicy(ManageUsers, policy => policy.RequireRole(AppRoles.Admin));
            options.AddPolicy(ManageInventory, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManageInventory)));
            options.AddPolicy(ViewCostPrice, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ViewCostPrice)));
            options.AddPolicy(MakeSales, policy => policy.Requirements.Add(new DynamicPolicyRequirement(MakeSales)));
            options.AddPolicy(ManageDrawer, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManageDrawer)));
            options.AddPolicy(RecordExpense, policy => policy.Requirements.Add(new DynamicPolicyRequirement(RecordExpense)));
            options.AddPolicy(ManagePayroll, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManagePayroll)));
            options.AddPolicy(ManageParties, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManageParties)));
            options.AddPolicy(ApplyDiscount, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ApplyDiscount)));
            options.AddPolicy(VoidSale, policy => policy.RequireRole(AppRoles.Admin));
            options.AddPolicy(ViewFinancialReports, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ViewFinancialReports)));
            options.AddPolicy(ManageDebtAndBanking, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManageDebtAndBanking)));
            options.AddPolicy(ManagePaymentClearing, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManagePaymentClearing)));
            options.AddPolicy(ManageCashTransfers, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManageCashTransfers)));
            options.AddPolicy(ManageServicing, policy => policy.Requirements.Add(new DynamicPolicyRequirement(ManageServicing)));
        });
    }
}
