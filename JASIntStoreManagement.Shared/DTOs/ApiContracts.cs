namespace JASIntStoreManagement.Shared.DTOs;

public sealed record ApiErrorResponse(string Message);
public sealed record IdResponse(int Id);
public sealed record UpdatedCountResponse(int Updated);
public sealed record WorkingDateResponse(DateOnly WorkingDate);
public sealed record WorkingDateRequest(DateOnly Date, decimal? OpeningCash = null);
public sealed record CashExpectedAtResponse(decimal ExpectedCash);
public sealed record ReceiptTextResponse(string Text, int WidthMm);
public sealed record VoidReasonRequest(string Reason);
public sealed record UpdateLocationSellingInput(bool CanSell);
public sealed record GenerateBarcodesRequest(List<int> Ids);
public sealed record DepositServicingRequest(DateOnly Date, int LocationId);
public sealed record DepositServicingResponse(decimal DepositedAmount, int EntriesCount = 0);

public sealed record RolePermissionToggle(string RoleName, string PolicyName, bool Granted);
public sealed record RolePermissionsUpdateRequest(List<RolePermissionToggle> Grants);

public sealed record AuditLogRow(
    int Id,
    string RecordType,
    int RecordId,
    string Action,
    string Reason,
    string Before,
    string After,
    DateTimeOffset CreatedAt,
    string CreatedBy);

public sealed record DateCorrectionCandidate(
    int Id,
    string RecordType,
    string DisplayTitle,
    DateTimeOffset CurrentTimestamp,
    DateOnly BusinessDate,
    decimal Amount,
    string? Reference,
    string? Details);

public sealed record DateCorrectionApplyRequest(
    string RecordType,
    int? RecordId,
    List<int>? RecordIds,
    DateTimeOffset NewTimestamp,
    string Reason);

public sealed record EditableRecordActionRequest(
    int? PartyId,
    string? NewTimestamp,
    string Reason,
    string ExpectedRevision,
    bool Delete = false);

public sealed record SalesTimingReport(
    ReportRange Range,
    string TimeZone,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<SalesTimingBucket> Weekdays,
    IReadOnlyList<SalesTimingBucket> Hours);

public readonly record struct SalesTimingBucket(int Sales, int Returns, decimal NetSales)
{
    public SalesTimingBucket Add(decimal amount, bool isReturn) =>
        new(Sales + (isReturn ? 0 : 1), Returns + (isReturn ? 1 : 0), NetSales + amount);
}

public sealed record OutstandingAccount(int Id, string Name, decimal Balance);
public sealed record OutstandingAccountsReport(PagedResult<OutstandingAccount> Rows, decimal Due, decimal Credit);
