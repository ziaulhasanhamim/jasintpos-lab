using System.Text.Json.Serialization;

namespace JASIntStoreManagement.Maui.Models;

public enum PaymentMethod
{
    Cash = 1,
    Card = 2,
    MobileWallet = 3,
    BankTransfer = 4,
    CashOnDelivery = 5
}

public enum CashCountStatus
{
    Draft = 1,
    PendingReview = 2,
    Completed = 3,
    VarianceAccepted = 4,
    Voided = 5
}

public enum CashMovementKind
{
    Sale = 1,
    SupplierPayment,
    Expense,
    Payroll,
    CashIn,
    Payout,
    Reversal,
    OpeningBalance,
    Transfer,
    DebtBorrowing,
    DebtRepayment,
    OwnerContribution,
    OwnerWithdrawal,
    ServicingProfit,
    Variance
}

public enum InventoryMovementType
{
    Opening = 1,
    Purchase = 2,
    Sale = 3,
    Adjustment = 4,
    PurchaseReturn = 5,
    SaleReturn = 6,
    TransactionReversal = 7,
    TransferOut = 8,
    TransferIn = 9
}

public enum StockAdjustmentReason
{
    Damaged = 1,
    Expired = 2,
    PromotionalGift = 3,
    StoreUse = 4,
    LossShrinkage = 5,
    OpeningOrFound = 6
}

public sealed record Lookup(int Id, string Name);

public sealed record AntiforgeryResponse(string Token);

public sealed record ApiErrorResponse(string Message);

public sealed record LoginRequest(string Username, string Password, bool RememberMe = true);

public sealed record AuthUserResponse(
    int UserId,
    string Username,
    string[] Roles,
    string[] Policies,
    int? DefaultLocationId,
    string StoreName,
    string StoreSubtitle,
    string CurrencyCode,
    bool MustChangePassword)
{
    public bool HasPolicy(string policy) =>
        Roles.Contains("Admin", StringComparer.OrdinalIgnoreCase)
        || Policies.Contains(policy, StringComparer.OrdinalIgnoreCase);
}

public static class PosPolicies
{
    public const string ManageStockAdjustment = "ManageStockAdjustment";
    public const string ManageUsers = "ManageUsers";
    public const string ManageInventory = "ManageInventory";
    public const string ViewCostPrice = "ViewCostPrice";
    public const string MakeSales = "MakeSales";
    public const string ManageDrawer = "ManageDrawer";
    public const string RecordExpense = "RecordExpense";
    public const string ManagePayroll = "ManagePayroll";
    public const string ManageParties = "ManageParties";
    public const string ApplyDiscount = "ApplyDiscount";
    public const string VoidSale = "VoidSale";
    public const string ViewFinancialReports = "ViewFinancialReports";
    public const string ManageDebtAndBanking = "ManageDebtAndBanking";
    public const string ManagePaymentClearing = "ManagePaymentClearing";
    public const string ManageCashTransfers = "ManageCashTransfers";
    public const string ManageServicing = "ManageServicing";
}

// ── Dashboard ─────────────────────────────────────────────────────────────────

public sealed record DashboardData(
    int Items,
    decimal Stock,
    int OutOfStock,
    decimal? StockValue,
    decimal? SupplierDue,
    IReadOnlyList<ReceiptRow> Receipts)
{
    public decimal TodaySales { get; init; }
    public int TodayOrdersCount { get; init; }
    public decimal? TodayProfit { get; init; }
    public decimal OfficeCash { get; init; }
    public decimal? BankBalance { get; init; }
    public int OpenDrawersCount { get; init; }
    public int TotalDrawersCount { get; init; }
    public DateOnly BusinessDate { get; init; }
    public string? LocationName { get; init; }
    public IReadOnlyList<RecentSaleRow> RecentSales { get; init; } = [];
    public int TotalReceiptsCount { get; init; }
    public IReadOnlyList<StockAlertItem> StockAlerts { get; init; } = [];
    public int StockAlertsCount { get; init; }
    public decimal CodAwaitingClearing { get; init; }
    public int PendingDeliveryCount { get; init; }
    public decimal TotalAwaitingClearing { get; init; }
    public IReadOnlyList<BusinessAlertItem> BusinessAlerts { get; init; } = [];
}

public sealed record ReceiptRow(int Id, string Number, string Supplier, DateTimeOffset At, decimal Total, decimal Paid);

public sealed record RecentSaleRow(
    int Id,
    string ReceiptNumber,
    DateTimeOffset SoldAt,
    string Cashier,
    string Customer,
    decimal Total,
    PaymentMethod PaymentMethod,
    int ItemCount);

public sealed record StockAlertItem(
    int Id,
    string Name,
    string? Barcode,
    decimal Stock,
    string Unit,
    string Supplier,
    int ReorderLevel = 0);

public sealed record BusinessAlertItem(
    string Kind,
    string Severity,
    string Title,
    string Detail,
    string ActionHref,
    string ActionLabel);

// ── POS / Sales ───────────────────────────────────────────────────────────────

public sealed record CustomerOption(int Id, string Name, decimal Balance)
{
    public string? Phone { get; init; }
    public string? Address { get; init; }
}

public sealed record CustomerInput(string Name, string? Phone, decimal OpeningBalance)
{
    public string? Address { get; init; }
}

public sealed record ItemAttributeDisplay(
    string Key,
    string DisplayName,
    string Value,
    bool ShowInItems,
    bool ShowInSales,
    bool ShowInReceiving,
    bool ShowInStockAdjustment,
    string? StoredValue = null);

public sealed record SalesProduct(
    int Id,
    string Name,
    string? Barcode,
    string Unit,
    decimal Price,
    decimal Available,
    bool AllowFractionUnit,
    bool IsNonStocked = false)
{
    public IReadOnlyList<ItemAttributeDisplay> Attributes { get; init; } = [];
}

public sealed record SalesDraftRow(Guid RequestId, string Number, string? Customer, decimal Total);

public sealed record SalesOptions(
    Lookup[] Locations,
    CustomerOption[] Customers,
    SalesDraftRow[] Drafts)
{
    public DateOnly? WorkingDate { get; init; }
    public bool CanSetOpeningBalance { get; init; }
    public int? DefaultLocationId { get; init; }
    public int[] OpenLocationIds { get; init; } = [];
    public bool CanBackdate { get; init; }
    public bool OnlineDeliveryEnabled { get; init; } = true;
    public decimal DefaultDeliveryCharge { get; init; }
}

public sealed record PaymentInput(PaymentMethod Method, decimal Amount);

public sealed record PaymentDetail(PaymentMethod Method, decimal Amount, decimal Tendered);

public sealed record SalesLine(int ProductId, decimal Quantity, decimal UnitPrice);

public sealed record SalesCommand(
    Guid RequestId,
    int LocationId,
    int? CustomerId,
    SalesLine[] Lines,
    decimal Discount,
    decimal Payment,
    PaymentMethod Method,
    string? Notes)
{
    public DateOnly? WorkingDate { get; init; }
    public DateTimeOffset? TransactionTime { get; init; }
    public long Revision { get; init; }
    public PaymentInput[]? Payments { get; init; }
    public int? OriginalSaleId { get; init; }
    public bool RequiresDelivery { get; init; }
    public decimal DeliveryCharge { get; init; }
    public string? DeliveryCourier { get; init; }
    public string? TrackingNumber { get; init; }
}

public sealed record SalesResult(
    int Id,
    string Number,
    bool Completed,
    decimal Total,
    decimal Paid,
    decimal Due)
{
    public long Revision { get; init; }
    public bool PendingDelivery { get; init; }
}

public sealed record DraftLine(SalesProduct Product, decimal Quantity, decimal UnitPrice);

public sealed record SalesDraft(
    Guid RequestId,
    int LocationId,
    int? CustomerId,
    DraftLine[] Lines,
    decimal Discount,
    decimal Payment,
    PaymentMethod Method,
    string? Notes)
{
    public long Revision { get; init; }
    public PaymentInput[]? Payments { get; init; }
    public int? OriginalSaleId { get; init; }
    public bool RequiresDelivery { get; init; }
    public decimal DeliveryCharge { get; init; }
    public string? DeliveryCourier { get; init; }
    public string? TrackingNumber { get; init; }
}

public sealed record BillLine(
    string Name,
    string Barcode,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal Total)
{
    public int ProductId { get; init; }
    public string? Warranty { get; init; }
    public decimal UnitDiscount { get; init; }
}

public sealed record SaleBill(
    int Id,
    string Number,
    DateTimeOffset At,
    string? Customer,
    string Location,
    string Cashier,
    BillLine[] Lines,
    decimal Subtotal,
    decimal Discount,
    decimal Total,
    decimal Paid,
    decimal Tendered,
    string? Notes)
{
    public PaymentDetail[] Payments { get; init; } = [];
    public bool IsVoided { get; init; }
    public DateTimeOffset? VoidedAt { get; init; }
    public string? CustomerPhone { get; init; }
    public string? CustomerAddress { get; init; }
    public decimal PreviousDue { get; init; }
    public bool CanVoid { get; init; }
    public int CashierId { get; init; }
    public string Revision { get; init; } = "";
    public bool RequiresDelivery { get; init; }
    public decimal DeliveryCharge { get; init; }
    public string? DeliveryCourier { get; init; }
    public string? TrackingNumber { get; init; }
    public bool IsPendingDelivery { get; init; }
    public bool IsDeliveryReturned { get; init; }
    public decimal PendingCodAmount { get; init; }
}

public sealed record VoidSaleRequest(string Reason, string ExpectedRevision);

// ── Catalog / Inventory ───────────────────────────────────────────────────────

public sealed record PageInfo(int Number, int Size, int Total)
{
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)Size));
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, PageInfo Pagination);

public sealed record ItemLocationOptions(IReadOnlyList<Lookup> Locations, int? SelectedLocationId);

public sealed record ItemRow(
    int Id,
    string Name,
    string? Barcode,
    string Unit,
    string? Category,
    decimal Price,
    decimal? Cost,
    decimal Stock,
    bool AllowFractionUnit = false,
    int SupplierId = 0,
    string Supplier = "",
    bool IsNonStocked = false,
    int ReorderLevel = 0)
{
    public IReadOnlyList<ItemAttributeDisplay> Attributes { get; init; } = [];
}

public sealed record StockEvent(
    int Id,
    DateTimeOffset At,
    InventoryMovementType Type,
    decimal Quantity,
    decimal? Cost,
    string Location,
    string? Receipt,
    string? Notes);

public sealed record ProductStockLocation(int Id, string Name, decimal Quantity, bool IsDeleted);

public sealed record ProductCostHistoryRow(
    int Id,
    DateTimeOffset At,
    decimal OldCost,
    decimal NewCost,
    string Reason,
    string? User = null);

public sealed record ItemDetail(
    ItemRow Item,
    string? Description,
    int CategoryId,
    IReadOnlyList<StockEvent> History,
    IReadOnlyList<ProductStockLocation> Locations,
    int? SelectedHistoryLocationId)
{
    public PageInfo? HistoryPagination { get; init; }
    public IReadOnlyList<ItemAttributeDisplay> Attributes { get; init; } = [];
    public IReadOnlyList<ProductCostHistoryRow> CostHistory { get; init; } = [];
}

public sealed class ProductInput
{
    public string Name { get; set; } = "";
    public string? Barcode { get; set; }
    public bool GenerateBarcodeWhenEmpty { get; set; } = true;
    public string Unit { get; set; } = "piece";
    public bool AllowFractionUnit { get; set; }
    public bool IsNonStocked { get; set; }
    public decimal CostPrice { get; set; }
    public decimal SellingPrice { get; set; }
    public int ReorderLevel { get; set; }
    public string? Description { get; set; }
    public int SupplierId { get; set; }
    public int CategoryId { get; set; }
}

// ── Customers ─────────────────────────────────────────────────────────────────

public sealed record CustomerRow(int Id, string Name, string? Phone, decimal OpeningBalance, decimal Balance);

public sealed record CustomerLedgerRow(DateTimeOffset At, string Type, decimal Amount, decimal BalanceAfter, string? Notes);

public sealed record CustomerAccount(CustomerRow Customer, IReadOnlyList<CustomerLedgerRow> History)
{
    public PageInfo? Pagination { get; init; }
}

public sealed record CustomerDirectory(PagedResult<CustomerRow> Listing, decimal Due, decimal Credit);

// ── Cash Drawer & Reports ─────────────────────────────────────────────────────

public sealed record SelectLocationRequest(int LocationId);

public sealed class OpenCashInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int? StockLocationId { get; set; }
    public decimal OpeningCash { get; set; }
}

public sealed class CloseCashInput
{
    public bool Confirmed { get; set; } = true;
    public decimal? ExpectedCash { get; set; }
    public int SessionId { get; set; }
    public decimal? ActualCash { get; set; }
    public string? Notes { get; set; }
}

public sealed class CashCountInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int LocationId { get; set; }
    public int CashDrawerId { get; set; }
    public decimal? CountedCash { get; set; }
    public decimal? ExpectedCash { get; set; }
    public string? Notes { get; set; }
}

public sealed record CashSummary(CashMovementKind Kind, decimal Amount);

public sealed record CashMovementRow(DateTimeOffset At, CashMovementKind Kind, decimal Amount, string Notes);

public sealed record CashSessionRow(
    int Id,
    string Cashier,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    decimal Opening,
    decimal Expected,
    decimal? Actual,
    decimal? Difference,
    string? Notes)
{
    public int DrawerId { get; init; }
    public int? LocationId { get; init; }
    public string Location { get; init; } = "Store Drawer";
    public DateOnly BusinessDate { get; init; }
}

public sealed record CashCountRow(
    int Id,
    int LocationId,
    string Location,
    string CountedBy,
    DateTimeOffset CountedAt,
    decimal CountedCash,
    decimal ExpectedCash,
    decimal Difference,
    CashCountStatus Status,
    string? Notes,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VarianceAcceptedAt,
    bool IsVoided)
{
    public DateTimeOffset RecordedAt { get; init; } = CountedAt;
    public decimal? AcceptedVariance { get; init; }
    public decimal LiveExpectedCash { get; init; } = ExpectedCash;
    public decimal LiveVariance { get; init; } = Difference;
    public decimal Variance => AcceptedVariance ?? Difference;
    public bool HasVarianceDrift => AcceptedVariance.HasValue && Math.Round(AcceptedVariance.Value, 2) != Math.Round(LiveVariance, 2);
    public string? CompletedBy { get; init; }
}

public sealed class AcceptVarianceInput
{
    public int CountId { get; set; }
    public bool Confirmed { get; set; } = true;
    public string? Notes { get; set; }
}

public sealed class CashTransferInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int SourceLocationId { get; set; }
    public int DestinationLocationId { get; set; }
    public decimal Amount { get; set; }
    public string Notes { get; set; } = "";
}

public sealed class CashAdjustmentInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int? SessionId { get; set; }
    public int? LocationId { get; set; }
    public bool Payout { get; set; }
    public decimal Amount { get; set; }
    public string Notes { get; set; } = "";
}

public sealed record CashLocationRow(int Id, string Name, decimal Balance, bool Initialized, int? SessionId, bool ClosedToday)
{
    public int? ClosedSessionId { get; init; }
    public DateTimeOffset? LastCountedAt { get; init; }
    public string? LastCountedBy { get; init; }
    public decimal? LastCountedCash { get; init; }
}

public sealed record CashDrawerPage(
    CashSessionRow? Current,
    CashSessionRow? Viewed,
    IReadOnlyList<CashMovementRow> Movements,
    IReadOnlyList<CashSummary> Breakdown,
    IReadOnlyList<CashSessionRow> Recent,
    bool Admin)
{
    public decimal CurrentCash { get; init; }
    public PageInfo? MovementPagination { get; init; }
    public PageInfo? SessionPagination { get; init; }
    public int? SelectedLocationId { get; init; }
    public decimal UndepositedServicingProfit { get; init; }
    public IReadOnlyList<CashLocationRow> Locations { get; init; } = [];
    public CashSessionRow? ClosedTodaySession { get; init; }
    public CashCountRow? PendingCount { get; init; }
    public CashCountRow? LastCount { get; init; }
    public IReadOnlyList<CashCountRow> CountHistory { get; init; } = [];
    public PageInfo? CountsPagination { get; init; }
    public bool CanManageCashTransfers { get; init; }
}

// ── Receiving ─────────────────────────────────────────────────────────────────

public sealed record SupplierInput(string Name, string? Phone, decimal OpeningDue);

public sealed record SupplierRow(
    int Id,
    string Name,
    string? Phone,
    decimal OpeningBalance,
    decimal Balance,
    decimal StockValue = 0);

public sealed record SupplierLedgerRow(
    DateTimeOffset At,
    string Type,
    decimal Amount,
    decimal BalanceAfter,
    string? Notes);

public sealed record SupplierDetail(SupplierRow Supplier, IReadOnlyList<SupplierLedgerRow> Entries)
{
    public PageInfo? Pagination { get; init; }
}

public sealed class SupplierPaymentInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int SupplierId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public string? Notes { get; set; }
}

public sealed record MoneyEntryInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int? Id { get; set; }
    public long Revision { get; set; }
    public int PartyId { get; set; }
    public int CategoryId { get; set; }
    public int? StockLocationId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public string Notes { get; set; } = "";
    public string? Receipt { get; set; }
    public DateTimeOffset? TransactionTime { get; set; }
}

public sealed record MoneyEntryCommand(Guid RequestId, DateOnly WorkingDate, IReadOnlyList<MoneyEntryInput> Rows);
public sealed record MoneyEntryResult(IReadOnlyList<int> Ids);

public sealed record StockAdjustmentEntry(int ProductId, decimal Quantity, decimal UnitCost)
{
    public StockAdjustmentReason Reason { get; init; } = StockAdjustmentReason.OpeningOrFound;
}

public sealed record StockAdjustmentCommand(
    Guid RequestId,
    int LocationId,
    DateOnly Date,
    string Notes,
    IReadOnlyList<StockAdjustmentEntry> Items)
{
    public StockAdjustmentReason Reason { get; init; } = StockAdjustmentReason.OpeningOrFound;
}

public sealed record StockAdjustmentResult(int Id, int ItemCount, decimal Value)
{
    public StockAdjustmentReason Reason { get; init; } = StockAdjustmentReason.OpeningOrFound;
}

public sealed record SupplierOption(int Id, string Name, decimal Balance)
{
    public string? Phone { get; init; }
}

public sealed record ReceivingOptions(
    IReadOnlyList<SupplierOption> Suppliers,
    IReadOnlyList<Lookup> Locations)
{
    public DateOnly? WorkingDate { get; init; }
    public bool CanBackdate { get; init; }
}

public sealed record ReceiveLine(int ProductId, decimal Quantity, decimal UnitCost);

public sealed record ReceiveCommand(
    Guid RequestId,
    int SupplierId,
    int LocationId,
    IReadOnlyList<ReceiveLine> Lines,
    decimal Payment,
    PaymentMethod Method,
    string? Invoice,
    string? Notes)
{
    public DateOnly? WorkingDate { get; init; }
    public bool AllowDuplicateInvoice { get; init; }
    public PaymentInput[]? Payments { get; init; }
    public DateTimeOffset? TransactionTime { get; init; }
    public int? CashLocationId { get; init; }
}

public sealed record ReceiveResult(
    int Id,
    string Number,
    decimal Total,
    decimal Paid,
    decimal SupplierDue);

public sealed record ReportRange(DateOnly Start, DateOnly End, DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed record ReportRow(
    int Id,
    string Number,
    string Party,
    DateTimeOffset At,
    decimal Total,
    decimal Paid)
{
    public decimal? Cost { get; init; }
    public decimal? Profit { get; init; }
    public decimal DeliveryCharge { get; init; }
}

public sealed record ReportPage(
    IReadOnlyList<ReportRow> Rows,
    int Count,
    decimal Total,
    decimal Paid,
    ReportRange Range,
    int Page)
{
    public IReadOnlyList<Lookup> Locations { get; init; } = [];
    public bool CanViewCosts { get; init; }
    public decimal? Cost { get; init; }
    public decimal? Profit { get; init; }
}
