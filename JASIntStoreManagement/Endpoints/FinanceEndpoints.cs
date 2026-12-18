using JASIntStoreManagement.Client.DTOs;
using JASIntStoreManagement.Client.Enums;
using JASIntStoreManagement.Services;

namespace JASIntStoreManagement.Endpoints;

public static class FinanceEndpoints
{
    public static RouteGroupBuilder MapFinanceEndpoints(this RouteGroupBuilder group)
    {
        group.AddEndpointFilter<StoreRequestFilter>();
        group.MapGet("/report.xlsx", ExportMonthRangeExcelAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);
        group.MapGet("/month-range.xlsx", ExportMonthRangeExcelAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);
        group.MapGet("/summary.xlsx", ExportClosingExcelAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);
        group.MapGet("/closing.xlsx", ExportClosingExcelAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);
        group.MapGet("/cash-drawer/expected-at", GetHistoricalExpectedCashAsync).RequireAuthorization(AppPolicies.ManageDrawer);

        group.MapGet("/summary", SummaryAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);
        group.MapGet("/month-range", MonthRangeAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);
        group.MapGet("/bank", BankAsync).RequireAuthorization(AppPolicies.ManageDebtAndBanking);
        group.MapPost("/bank", SaveBankAsync).RequireAuthorization(AppPolicies.ManageDebtAndBanking);
        group.MapGet("/debts", DebtsAsync).RequireAuthorization(AppPolicies.ManageDebtAndBanking);
        group.MapPost("/debts/lenders", AddLenderAsync).RequireAuthorization(AppPolicies.ManageDebtAndBanking);
        group.MapPost("/debts/post", PostDebtAsync).RequireAuthorization(AppPolicies.ManageDebtAndBanking);
        group.MapGet("/employees", PayrollAsync).RequireAuthorization(AppPolicies.ManagePayroll);
        group.MapPost("/employees", SaveEmployeeAsync).RequireAuthorization(AppPolicies.ManagePayroll);
        group.MapPost("/payroll", CreateSalaryAsync).RequireAuthorization(AppPolicies.ManagePayroll);
        group.MapGet("/statements/{account}", StatementAsync).RequireAuthorization(AppPolicies.ViewFinancialReports);

        return group;
    }

    public static async Task<IResult> GetHistoricalExpectedCashAsync(
        int? locationId, string asOf, HttpContext context, CashDrawerService drawerService, IConfiguration config)
    {
        if (string.IsNullOrWhiteSpace(asOf))
        {
            return Results.BadRequest(new { error = "asOf timestamp is required." });
        }

        DateTimeOffset targetTime;
        var zone = AccountingCalendar.Zone(config);

        if (DateTimeOffset.TryParse(asOf, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedOffset))
        {
            if (!asOf.Contains('+') && !asOf.EndsWith("Z", StringComparison.OrdinalIgnoreCase) && !(asOf.Length > 19 && (asOf[19] == '-' || asOf[19] == '+')))
            {
                var dt = DateTime.Parse(asOf, System.Globalization.CultureInfo.InvariantCulture);
                var offset = zone.GetUtcOffset(dt);
                targetTime = new DateTimeOffset(dt, offset);
            }
            else
            {
                targetTime = parsedOffset;
            }
        }
        else if (DateTime.TryParse(asOf, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedDt))
        {
            var offset = zone.GetUtcOffset(parsedDt);
            targetTime = new DateTimeOffset(parsedDt, offset);
        }
        else
        {
            return Results.BadRequest(new { error = "Invalid date/time format." });
        }

        var expected = await drawerService.GetExpectedAtAsync(context.User, locationId ?? 0, targetTime, context.RequestAborted);
        return Results.Ok(new { expectedCash = expected });
    }

    public static async Task<IResult> ExportMonthRangeExcelAsync(
        string from, string to, int? locationId, HttpContext context, ClosingService closings, IConfiguration configuration)
    {
        if (!FinancialMonthRange.TryParseMonth(from, out var first) || !FinancialMonthRange.TryParseMonth(to, out var last))
        {
            return Results.BadRequest(new { error = "Enter both months in the YYYY-MM format." });
        }
        var data = await closings.ReadMonthRangeAsync(context.User, first, last, locationId, context.RequestAborted);
        var bytes = FinanceExportService.GenerateMonthRangeExcel(data, configuration["CurrencyCode"] ?? "BDT");
        return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Finance_Report_{first:yyyy-MM}_to_{last:yyyy-MM}.xlsx");
    }

    public static async Task<IResult> ExportClosingExcelAsync(
        DateOnly date, string? period, int? locationId, HttpContext context, ClosingService closings, AppSettingsService appSettings, IConfiguration configuration)
    {
        var kind = period == "month" ? ClosingKind.Month : ClosingKind.Day;
        var settings = await appSettings.GetAsync(context.RequestAborted);
        var data = await closings.ReadAsync(context.User, date, kind, context.RequestAborted, locationId);
        var currency = configuration["CurrencyCode"] ?? "BDT";
        var storeName = configuration["StoreName"] ?? "JAS International";
        var bytes = kind == ClosingKind.Month
            ? FinanceExportService.GenerateMonthExcel(data, currency, storeName, settings.OnlineDeliveryEnabled)
            : FinanceExportService.GenerateDayExcel(data, currency, storeName, settings.OnlineDeliveryEnabled);
        var locationSuffix = data.SelectedLocationName != null
            ? $"_{NameNormalization.Normalize(data.SelectedLocationName).Replace(' ', '_')}"
            : "";
        var storePrefix = storeName.Replace(" ", "");
        var filename = $"{storePrefix}_Finance_{kind}_{date:yyyy-MM-dd}{locationSuffix}.xlsx";
        return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", filename);
    }

    public static async Task<IResult> SummaryAsync(
        DateOnly? date, string? period, int? locationId,
        HttpContext context, ClosingService closings, IConfiguration configuration)
    {
        var targetDate = date ?? AccountingCalendar.Today(configuration);
        var kind = period == "month" ? ClosingKind.Month : ClosingKind.Day;
        var result = await closings.ReadAsync(context.User, targetDate, kind, context.RequestAborted, locationId);
        return Results.Ok(result);
    }

    public static async Task<IResult> MonthRangeAsync(
        string? from, string? to, int? locationId,
        HttpContext context, ClosingService closings, IConfiguration configuration)
    {
        var today = AccountingCalendar.Today(configuration);
        var first = !string.IsNullOrWhiteSpace(from) && FinancialMonthRange.TryParseMonth(from, out var parsedFrom)
            ? parsedFrom
            : new DateOnly(today.Year, today.Month, 1).AddMonths(-5);
        var last = !string.IsNullOrWhiteSpace(to) && FinancialMonthRange.TryParseMonth(to, out var parsedTo)
            ? parsedTo
            : new DateOnly(today.Year, today.Month, 1);
        var result = await closings.ReadMonthRangeAsync(context.User, first, last, locationId, context.RequestAborted);
        return Results.Ok(result);
    }

    public static Task<BankPage> BankAsync(HttpContext context, BankService bank) =>
        bank.ReadAsync(context.User, context.RequestAborted);

    public static async Task<IResult> SaveBankAsync(BankInput input, HttpContext context, BankService bank)
    {
        await bank.SaveAsync(context.User, input, context.RequestAborted);
        return Results.NoContent();
    }

    public static Task<DebtPage> DebtsAsync(
        int? lenderId, DateOnly? date, int? page, int? pageSize, int? historyPage,
        HttpContext context, DebtService debts) =>
        debts.ReadAsync(context.User, lenderId, context.RequestAborted, page, Math.Clamp(pageSize ?? 30, 1, 100), historyPage, date);

    public static async Task<IResult> AddLenderAsync(LenderInput input, HttpContext context, DebtService debts)
    {
        var id = await debts.AddLenderAsync(context.User, input, context.RequestAborted);
        return Results.Ok(new { id });
    }

    public static async Task<IResult> PostDebtAsync(DebtPaymentInput input, HttpContext context, DebtService debts)
    {
        var id = await debts.PostAsync(context.User, input, context.RequestAborted);
        return Results.Ok(new { id });
    }

    public static Task<PayrollSetup> PayrollAsync(
        DateOnly? month, string? search, int? page, int? pageSize,
        HttpContext context, EmployeeService employees, IConfiguration configuration)
    {
        var m = month ?? AccountingCalendar.Today(configuration);
        return employees.ReadAsync(context.User, m, context.RequestAborted, page, Math.Clamp(pageSize ?? 30, 1, 100), search);
    }

    public static async Task<IResult> SaveEmployeeAsync(EmployeeInput input, HttpContext context, EmployeeService employees)
    {
        var id = await employees.SaveAsync(context.User, input, context.RequestAborted);
        return Results.Ok(new { id });
    }

    public static async Task<IResult> CreateSalaryAsync(SalaryInput input, HttpContext context, EmployeeService employees)
    {
        await employees.CreateSalaryAsync(context.User, input, context.RequestAborted);
        return Results.NoContent();
    }

    public static Task<BalanceStatement> StatementAsync(
        string account, string? period, DateOnly? start, DateOnly? end, int? drawerId, int? page,
        HttpContext context, StatementService statements) =>
        statements.ReadAsync(context.User, account, period ?? "today", start, end, drawerId, Math.Max(1, page ?? 1), context.RequestAborted);
}
