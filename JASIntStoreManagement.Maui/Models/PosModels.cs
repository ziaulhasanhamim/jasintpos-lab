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
    public bool IsBackdate { get; set; }
    public DateTimeOffset? CountedAt { get; set; }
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

// ── Phase 2 Extended Enterprise DTOs ──────────────────────────────────────────

public sealed record IdResponse(int Id);

public sealed record UpdatedCountResponse(int Updated);

public sealed record WorkingDateResponse(DateOnly Date);

public sealed record WorkingDateRequest(DateOnly Date, decimal? OpeningCash = null);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword, string ConfirmPassword);

public sealed record ReceiptTextResponse(int Id, string ReceiptNumber, int WidthMm, string Text);

public sealed record LocationInput(string Name, bool CanSell = true);

public sealed record LocationRow(int Id, string Name, bool CanSell);

public sealed record UpdateLocationSellingInput(bool CanSell);

public sealed record CategoryInput(string Name)
{
    public int? Id { get; init; }
}

public sealed class BulkEditInput
{
    public List<int> ProductIds { get; set; } = [];
    public int? SourceSupplierId { get; set; }
    public int? TargetSupplierId { get; set; }
    public int? TargetCategoryId { get; set; }
}

public sealed record TransferLine(int ProductId, decimal Quantity);

public sealed record TransferCommand(
    Guid RequestId,
    int SourceLocationId,
    int DestinationLocationId,
    IReadOnlyList<TransferLine> Lines,
    string Notes)
{
    public DateOnly? WorkingDate { get; init; }
}

public sealed record TransferResult(int Id, int ItemCount);

public sealed record TransferRow(int Id, DateTimeOffset At, string Product, string Source, string Destination, decimal Quantity, string Notes);

public sealed record StockAdjustmentHistory(int Id, string Location, DateOnly Date, int ItemCount, decimal Value);

public sealed record StockTakeStartInput(Guid RequestId, int LocationId);

public sealed record StockTakeRow(int Id, string Location, DateOnly Date, int Counted, int Items, decimal VarianceValue, DateTimeOffset? CompletedAt);

public sealed record StockTakeLine(int ProductId, string Name, string? Barcode, string Unit, bool AllowFractionUnit, decimal Expected, decimal? Counted, decimal UnitCost)
{
    public decimal? Difference => Counted - Expected;
    public decimal? Value => Difference is not null ? decimal.Round(Difference.Value * UnitCost, 2, MidpointRounding.AwayFromZero) : null;
}

public sealed record StockTakePage(
    int Id,
    int LocationId,
    string Location,
    DateOnly Date,
    long Revision,
    string Reason,
    DateTimeOffset? CompletedAt,
    string? CompletedBy,
    IReadOnlyList<StockTakeLine> Items)
{
    public bool CanEdit { get; init; }
}

public sealed record StockTakeCount(int ProductId, decimal? Quantity);

public sealed record StockTakeSave(long Revision, string Reason, IReadOnlyList<StockTakeCount> Counts);

public sealed record StockTakeApply(Guid RequestId, long Revision, bool Confirmed);

public sealed record StockTakeRefresh(long Revision);

public enum StockIntelligenceSegment
{
    CapitalCompounder = 1,
    CashFlowAnchor = 2,
    RareGem = 3,
    StandardActive = 4,
    DeadStockTrap = 5
}

public enum StockReorderUrgency
{
    Critical = 1,
    OrderSoon = 2,
    Healthy = 3,
    Overstocked = 4,
    Liquidate = 5,
    AwaitingStock = 6
}

public sealed record StockIntelligenceRow(
    int ProductId,
    string ProductName,
    string? Barcode,
    string CategoryName,
    string SupplierName,
    decimal CurrentStock,
    decimal CostPrice,
    decimal RealizedAvgPrice,
    decimal RealizedMarginPercent,
    decimal RealizedUnitProfit,
    decimal TotalUnitsSold,
    decimal TotalRevenue,
    decimal TotalGrossProfit,
    decimal DailyVelocity,
    decimal DaysOfSupply,
    int DaysSinceLastSale,
    decimal TiedUpCapital,
    decimal Gmroi,
    decimal ProfitPerInvestmentTk,
    StockIntelligenceSegment Segment,
    StockReorderUrgency ReorderUrgency,
    decimal RecommendedOrderQty,
    decimal EstimatedOrderCost,
    decimal ExpectedProfitReturn,
    bool IsDeadStock,
    bool? UserDeadStockOverride,
    float DeadStockProbability,
    int LeadTimeDays)
{
    public decimal UnitsSoldLast30Days { get; init; }
    public decimal ForecastUnitsNext30TradingDays { get; init; }
    public decimal TargetStock { get; init; }
}

public sealed record StockIntelligenceReportData(
    decimal TotalInventoryInvestment,
    decimal UrgentReorderValue,
    int UrgentReorderSkuCount,
    decimal TrappedDeadStockValue,
    int DeadStockSkuCount,
    int CashFlowAnchorCount,
    int CapitalCompounderCount,
    int RareGemCount,
    DateTimeOffset ModelTrainedAt,
    bool IsCached,
    IReadOnlyList<StockIntelligenceRow> Items,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<Lookup> Categories)
{
    public IReadOnlyList<Lookup> Suppliers { get; init; } = [];
}

public sealed record InventoryValueRow(
    int Id,
    string Name,
    string? Barcode,
    string Unit,
    string Supplier,
    decimal Quantity,
    decimal UnitCost,
    decimal Value,
    bool Archived)
{
    public string? Category { get; init; }
}

public sealed record InventoryValueReport(
    IReadOnlyList<InventoryValueRow> Rows,
    int Count,
    int Page,
    decimal TotalValue,
    decimal? SupplierDue,
    IReadOnlyList<Lookup> Suppliers,
    IReadOnlyList<Lookup> Locations)
{
    public IReadOnlyList<Lookup> Categories { get; init; } = [];
}

public sealed record LocationFinanceSummary(
    int LocationId,
    string LocationName,
    decimal Sales,
    decimal Cogs,
    decimal SalesProfit,
    decimal StockReceived,
    decimal StockValue)
{
    public decimal ServicingProfit { get; init; }
    public decimal DeliveryIncome { get; init; }
    public decimal DeliveryFines { get; init; }
}

public sealed record ClosingTotals(
    DateOnly Start,
    DateOnly End,
    decimal OpeningCash,
    decimal OpeningBank,
    decimal CashIn,
    decimal CashOut,
    decimal BankIn,
    decimal BankOut,
    decimal ClosingCash,
    decimal ClosingBank,
    decimal Revenue,
    decimal Cogs,
    decimal Expenses,
    decimal Salaries,
    decimal SupplierPaid,
    decimal PayrollPaid,
    decimal SupplierDue,
    decimal CustomerDue,
    decimal StockValue,
    DateTimeOffset? ClosedAt,
    string? Notes)
{
    public int? SelectedLocationId { get; init; }
    public string? SelectedLocationName { get; init; }
    public IReadOnlyList<Lookup> AvailableLocations { get; init; } = [];
    public IReadOnlyList<LocationFinanceSummary> LocationBreakdown { get; init; } = [];
    public decimal ServicingProfit { get; init; }
    public decimal SalesReceipts { get; init; }
    public decimal CustomerCollections { get; init; }
    public decimal PurchaseTotal { get; init; }
    public decimal DeliveryIncome { get; init; }
    public decimal DeliveryFines { get; init; }
}

public sealed class BankInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public decimal Amount { get; set; }
    public DateOnly Date { get; set; }
    public string Notes { get; set; } = "";
    public string Action { get; set; } = "opening";
}

public sealed record BankRow(DateOnly Date, string Kind, PaymentMethod Method, decimal Amount, decimal BalanceAfter, string Notes);

public sealed record BankPage(decimal Opening, decimal Balance, DateOnly? OpeningDate, IReadOnlyList<BankRow> History, decimal MonthOpening = 0, DateOnly? MonthDate = null);

public enum DebtEntryKind
{
    Borrowing = 1,
    Repayment = 2
}

public sealed class LenderInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public DateOnly WorkingDate { get; set; }
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public decimal OpeningBalance { get; set; }
}

public sealed class DebtPaymentInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public DateOnly WorkingDate { get; set; }
    public int LenderId { get; set; }
    public DebtEntryKind Kind { get; set; } = DebtEntryKind.Borrowing;
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public int? CashLocationId { get; set; }
    public string Notes { get; set; } = "";
}

public sealed record LenderRow(int Id, string Name, string? Phone, decimal Opening, decimal Balance);

public sealed record DebtHistoryRow(int Id, DateOnly Date, int LenderId, string Lender, DebtEntryKind Kind, decimal Amount, decimal BalanceAfter, PaymentMethod? Method, string? CashLocation, string Notes);

public sealed record DebtPage(
    DateOnly WorkingDate,
    bool CanPost,
    IReadOnlyList<LenderRow> Lenders,
    IReadOnlyList<Lookup> Locations,
    decimal BorrowedToday,
    decimal RepaidToday,
    IReadOnlyList<DebtHistoryRow> History)
{
    public decimal TotalOutstanding { get; init; }
}

public sealed record EmployeeRow(int Id, string Name, string? Phone, decimal MonthlySalary, decimal Advance);

public sealed record SalaryRow(int Id, int EmployeeId, string Employee, DateOnly Month, decimal Amount, decimal Settled);

public sealed class EmployeeInput
{
    public int? Id { get; set; }
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public decimal MonthlySalary { get; set; }
}

public sealed class SalaryInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int EmployeeId { get; set; }
    public DateOnly Month { get; set; }
    public DateOnly WorkingDate { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public int? CashLocationId { get; set; }
    public bool Advance { get; set; }
    public string Notes { get; set; } = "";
}

public sealed record PayrollSetup(IReadOnlyList<EmployeeRow> Employees, IReadOnlyList<SalaryRow> Salaries)
{
    public PageInfo? Pagination { get; init; }
    public IReadOnlyList<EmployeeRow>? AllEmployees { get; init; }
}

public sealed record StatementRow(DateOnly Date, DateTimeOffset PostedAt, string Type, string Reference, string Notes, decimal Amount, decimal Balance);

public sealed record BalanceStatement(
    string Account,
    ReportRange Range,
    IReadOnlyList<Lookup> Drawers,
    int? DrawerId,
    decimal Opening,
    decimal MoneyIn,
    decimal MoneyOut,
    decimal Closing,
    decimal OwnerContributions,
    decimal OwnerWithdrawals,
    IReadOnlyList<StatementRow> Rows,
    int Count,
    int Page);

public sealed record ProfitPeriod(string Label, decimal Revenue, decimal Cogs, decimal Expenses, decimal Salaries)
{
    public decimal StockVariance { get; init; }
    public decimal ServicingProfit { get; init; }
    public decimal DeliveryIncome { get; init; }
    public decimal DeliveryFines { get; init; }
}

public sealed record ProfitReport(
    ReportRange Range,
    decimal GrossSales,
    decimal Returns,
    decimal Discount,
    decimal Revenue,
    decimal Cogs,
    decimal Expenses,
    decimal Salaries,
    decimal AdvancesPaid,
    IReadOnlyList<ProfitPeriod> Periods)
{
    public decimal StockVariance { get; init; }
    public decimal ServicingProfit { get; init; }
    public decimal DeliveryIncome { get; init; }
    public decimal DeliveryFines { get; init; }
}

public sealed record ReceivingActivityRow(
    int Id,
    bool IsTransfer,
    DateTimeOffset At,
    string Product,
    string? Barcode,
    string Unit,
    string Source,
    string Destination,
    decimal Quantity,
    decimal UnitCost,
    decimal Value)
{
    public string? Number { get; init; }
    public decimal Paid { get; init; }
    public decimal Unpaid { get; init; }
}

public sealed record ReceivingActivityReport(
    IReadOnlyList<ReceivingActivityRow> Rows,
    ReportRange Range,
    IReadOnlyList<Lookup> Locations,
    int Count,
    int Page,
    decimal PurchaseValue,
    decimal TransferInValue,
    decimal TransferOutValue,
    decimal SupplierPaid,
    decimal SupplierUnpaid)
{
    public IReadOnlyList<Lookup> Suppliers { get; init; } = [];
    public IReadOnlyList<Lookup> Categories { get; init; } = [];
}

public sealed record ProductSalesRow(int ProductId, string Name, string Barcode, string Unit, decimal Quantity, decimal Cost, decimal Subtotal, decimal Discount, decimal Total)
{
    public string? Category { get; init; }
    public string? Supplier { get; init; }
    public decimal Profit => Total - Cost;
}

public sealed record ProductSalesReport(
    IReadOnlyList<ProductSalesRow> Rows,
    ReportRange Range,
    int Count,
    int Page,
    decimal Cost,
    decimal Subtotal,
    decimal Discount,
    decimal Total)
{
    public IReadOnlyList<Lookup> Locations { get; init; } = [];
    public IReadOnlyList<Lookup> Suppliers { get; init; } = [];
    public IReadOnlyList<Lookup> Categories { get; init; } = [];
    public decimal Profit => Total - Cost;
}

public sealed record ExpenseReportItemDto(
    int Id,
    DateTimeOffset OccurredAt,
    string CategoryName,
    string? LocationName,
    decimal Amount,
    PaymentMethod Method,
    string? ReceiptReference,
    string Notes);

public sealed record ExpenseReportDto(
    ReportRange Range,
    decimal TotalExpenses,
    string? TopLocationName,
    decimal TopLocationAmount,
    decimal TopLocationPercentage,
    string? TopCategoryName,
    decimal TopCategoryAmount,
    decimal TopCategoryPercentage,
    decimal ProcessingFeesTotal,
    IReadOnlyList<ExpenseReportItemDto> Items);

public sealed record StockLossReasonTotal(string Reason, decimal Quantity, decimal Amount);

public sealed record StockLossReportRow(
    DateTimeOffset OccurredAt,
    string LocationName,
    int ProductId,
    string ProductName,
    string? Barcode,
    string Unit,
    string Reason,
    decimal Quantity,
    decimal UnitCost,
    decimal FinancialLoss,
    string? Notes);

public sealed record StockLossReportPage(
    IReadOnlyList<StockLossReportRow> Rows,
    ReportRange Range,
    decimal TotalQuantity,
    decimal TotalFinancialLoss,
    IReadOnlyList<StockLossReasonTotal> Reasons,
    int Page)
{
    public PageInfo? Pagination { get; init; }
}

public sealed record CategoryPerformanceRow(
    int CategoryId,
    string CategoryName,
    int ProductCount,
    decimal UnitsSold,
    decimal TotalRevenue,
    decimal TotalCost,
    decimal GrossProfit,
    decimal MarginPercent,
    decimal RevenueSharePercent,
    string TopProductName);

public sealed record CategoryPerformanceReportData(
    DateOnly StartDate,
    DateOnly EndDate,
    int? LocationId,
    decimal TotalRevenue,
    decimal TotalCost,
    decimal TotalProfit,
    decimal OverallMarginPercent,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<CategoryPerformanceRow> Categories);

public sealed record ClearingSummaryDto(
    decimal CardAwaiting,
    decimal MobileWalletAwaiting,
    decimal TotalAwaiting,
    int UnsettledCount,
    DateOnly? OldestUnsettledDate,
    int OverdueCount,
    decimal OverdueAmount);

public sealed record ClearingSaleItemDto(
    int Id,
    int PaymentId,
    int? SaleId,
    DateOnly BusinessDate,
    DateTimeOffset SoldAt,
    int StockLocationId,
    string StockLocationName,
    PaymentMethod Method,
    decimal GrossAmount,
    int DaysWaiting)
{
    public string? SaleNumber { get; init; }
    public string? CustomerName { get; init; }
}

public sealed class RecordPayoutInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int StockLocationId { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Card;
    public List<int> ClearingEntryIds { get; set; } = [];
    public decimal GrossAmount { get; set; }
    public decimal NetAmount { get; set; }
    public int BankAccountId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public string? Reference { get; set; }
    public string Notes { get; set; } = "";
}

public sealed record PaymentClearingPageData(
    ClearingSummaryDto Summary,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<ClearingSaleItemDto> PendingSales,
    DateOnly WorkingDate,
    bool CanManagePayouts);

public sealed record DeliveryClearingSummaryDto(
    decimal PendingDeliveryValue,
    int PendingDeliveryCount,
    decimal CodAwaitingClearing,
    int UnsettledCodCount,
    decimal OverdueAmount);

public sealed record PendingDeliveryOrderDto(
    int SaleId,
    string SaleNumber,
    DateOnly BusinessDate,
    DateTimeOffset SoldAt,
    int StockLocationId,
    string StockLocationName,
    string? CustomerName,
    string? CustomerPhone,
    string? CustomerAddress,
    string? DeliveryCourier,
    string? TrackingNumber,
    decimal TotalAmount,
    decimal DeliveryCharge,
    decimal PendingCodAmount,
    int DaysInTransit);

public sealed record DeliveryClearingPageData(
    DeliveryClearingSummaryDto Summary,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<PendingDeliveryOrderDto> PendingDeliveries,
    IReadOnlyList<ClearingSaleItemDto> UnsettledCodEntries,
    DateOnly WorkingDate,
    bool CanManagePayouts);

public sealed record TechnicianDto(int Id, string Name, string? Phone, decimal DefaultCommissionRate, bool IsArchived);

public sealed class TechnicianInput
{
    public int? Id { get; set; }
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public decimal DefaultCommissionRate { get; set; } = 50m;
    public bool IsArchived { get; set; }
}

public sealed record MobileServicingEntryDto(
    int Id,
    DateOnly Date,
    int LocationId,
    string LocationName,
    int TechnicianId,
    string TechnicianName,
    decimal TotalAmount,
    decimal TotalCost,
    decimal Profit,
    decimal CommissionRate,
    decimal TechnicianCut,
    decimal ShopProfit,
    bool IsDeposited,
    string? Notes);

public sealed class MobileServicingEntryInput
{
    public int? Id { get; set; }
    public DateOnly Date { get; set; }
    public int LocationId { get; set; }
    public int TechnicianId { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal TotalCost { get; set; }
    public decimal CommissionRate { get; set; } = 50m;
    public string? Notes { get; set; }
}

public sealed record MobileServicingSummaryDto(
    int TechnicianCount,
    decimal TotalServicingAmount,
    decimal TotalCost,
    decimal TotalProfit,
    decimal TotalTechnicianCut,
    decimal TotalShopProfit,
    decimal UndepositedShopProfit,
    decimal DepositedShopProfit);

public sealed record MobileServicingPageData(
    DateOnly Date,
    int? LocationId,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<TechnicianDto> Technicians,
    IReadOnlyList<MobileServicingEntryDto> Entries,
    MobileServicingSummaryDto Summary,
    bool CanBackdate = false,
    DateOnly WorkingDate = default,
    bool IsAdmin = false);

public sealed record DepositServicingRequest(DateOnly Date, int LocationId);

public sealed record DepositServicingResponse(decimal DepositedAmount, int EntriesCount);

public sealed record VoidReasonRequest(string Reason);

public sealed record AppCustomizationSettings
{
    public bool OnlineDeliveryEnabled { get; init; }
    public bool ShowPaymentBreakdownOnBill { get; init; }
    public decimal DefaultDeliveryCharge { get; init; }
    public string StoreName { get; init; } = "";
    public string StoreSubtitle { get; init; } = "";
    public string StoreAddress { get; init; } = "";
    public string StoreCity { get; init; } = "";
    public string StorePhone { get; init; } = "";
    public string StoreEmail { get; init; } = "";
    public string StoreWebsite { get; init; } = "";
    public string InvoiceFooter { get; init; } = "";
    public string CurrencyCode { get; init; } = "BDT";
    public string BusinessTimeZone { get; init; } = "Asia/Dhaka";
}

public sealed class AppCustomizationInput
{
    public bool OnlineDeliveryEnabled { get; set; }
    public bool ShowPaymentBreakdownOnBill { get; set; }
    public decimal DefaultDeliveryCharge { get; set; }
    public string? StoreName { get; set; }
    public string? StoreSubtitle { get; set; }
    public string? StoreAddress { get; set; }
    public string? StoreCity { get; set; }
    public string? StorePhone { get; set; }
    public string? StoreEmail { get; set; }
    public string? StoreWebsite { get; set; }
    public string? InvoiceFooter { get; set; }
    public string? CurrencyCode { get; set; }
    public string? BusinessTimeZone { get; set; }
}

public sealed record UserListItem(int Id, string Username, string[] Roles, bool MustChangePassword = false)
{
    public int? CashLocationId { get; init; }
    public string? CashLocationName { get; init; }
}

public sealed class UserEditorInput
{
    public string Username { get; set; } = string.Empty;
    public string Role { get; set; } = "SalesAssociate";
    public string? Password { get; set; }
    public bool MustChangePassword { get; set; }
    public int? CashLocationId { get; set; }
}

public sealed record NonTradingDayDto(int Id, DateOnly Date, int? StockLocationId, string LocationName, string Reason, string MarkedBy, DateTimeOffset CreatedAt);

public sealed record MarkNonTradingDayInput(DateOnly Date, int? StockLocationId, string Reason);

public sealed record TradingCalendarPageData(IReadOnlyList<NonTradingDayDto> Closures, IReadOnlyList<Lookup> Locations);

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

public sealed record PosStockUpdatedEvent(int? LocationId, int[] ProductIds, DateTimeOffset AtUtc);
public sealed record PosSaleChangedEvent(int SaleId, int LocationId, string Action, DateTimeOffset AtUtc);
public sealed record PosCashDrawerUpdatedEvent(int LocationId, string Reason, DateTimeOffset AtUtc);
public sealed record PosDraftsChangedEvent(int? LocationId, DateTimeOffset AtUtc);
public sealed record PosCatalogChangedEvent(int? ProductId, string Action, DateTimeOffset AtUtc);
public sealed record PosDeliveryClearedEvent(int LocationId, DateTimeOffset AtUtc);

public sealed record SavedSessionCookie(string Name, string Value, string Path, string Domain);

public sealed record CashExpectedAtResponse(decimal ExpectedCash);

public sealed record ProductAttributeDefinitionOption(int Id, string Name, bool IsArchived = false);
public sealed record ProductAttributeDefinitionInput(int? Id, string Name, bool IsArchived = false);

public sealed record ExpenseCategoryOption(int Id, string Name, bool IsArchived = false);
public sealed record ExpenseCategoryInput(int? Id, string Name, bool IsArchived = false);
public sealed record EntryParty(int Id, string Name, decimal Balance);
public sealed record MoneyEntryRow(
    int Id, DateTimeOffset At, int PartyId, string Party,
    int CategoryId, string Category, decimal Amount, PaymentMethod Method, string Notes,
    string? Receipt, long Revision, bool CanEdit, string? LockedReason)
{
    public int? PurchaseId { get; init; }
    public int? StockLocationId { get; init; }
    public string? StockLocationName { get; init; }
    public bool IsVoided { get; init; }
    public string? VoidReason { get; init; }
}

public sealed record MoneyEntryPage(
    string Kind, DateOnly WorkingDate, DateOnly Date,
    bool CanCreate, bool CanManageCategories, decimal Total, int Count,
    IReadOnlyList<ExpenseCategoryOption> Categories, IReadOnlyList<EntryParty> Parties,
    IReadOnlyList<MoneyEntryRow> Rows)
{
    public bool CanBackdate { get; init; }
    public PageInfo? Pagination { get; init; }
    public IReadOnlyList<Lookup> Locations { get; init; } = [];
    public int? UserDefaultLocationId { get; init; }
    public int? ResolvedCashLocationId { get; init; }
    public decimal? BankBalance { get; init; }
}

public sealed record StockAdjustmentProduct(int Id, string Name, string? Barcode, string Unit, bool AllowFractionUnit, decimal Cost);

public sealed class MarkDeliveredInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int SaleId { get; set; }
    public DateOnly? DeliveryDate { get; set; }
    public bool SettleCodNow { get; set; }
    public decimal? CodNetAmount { get; set; }
    public int? BankAccountId { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
}

public sealed class ReturnDeliveryInput
{
    public Guid RequestId { get; set; } = Guid.NewGuid();
    public int SaleId { get; set; }
    public DateOnly? ReturnDate { get; set; }
    public decimal RefundAmount { get; set; }
    public PaymentMethod RefundMethod { get; set; } = PaymentMethod.BankTransfer;
    public decimal CourierChargeExpense { get; set; }
    public PaymentMethod CourierChargeMethod { get; set; } = PaymentMethod.BankTransfer;
    public decimal CustomerFineAmount { get; set; }
    public PaymentMethod FineMethod { get; set; } = PaymentMethod.BankTransfer;
    public string? Reference { get; set; }
    public string Notes { get; set; } = "";
}

public sealed record SupplierSalesRow(
    int SupplierId, string SupplierName, int ProductsSoldDistinct, decimal UnitsSold,
    decimal TotalRevenue, decimal TotalCost, decimal GrossProfit, decimal MarginPercent,
    decimal CurrentStockUnits, decimal CurrentStockValue);

public sealed record SupplierSalesPerformanceReportData(
    DateOnly StartDate, DateOnly EndDate, int? LocationId,
    decimal TotalRevenue, decimal TotalProfit, decimal TotalStockValue,
    IReadOnlyList<Lookup> Locations, IReadOnlyList<SupplierSalesRow> Suppliers);

public enum StockVelocityTier { Fast, Normal, Slow, Dead }

public sealed record InventoryVelocityRow(
    int ProductId, string ProductName, string? Barcode, string CategoryName, string SupplierName,
    decimal QuantityOnHand, decimal CostPrice, decimal SellingPrice, decimal TiedUpCapital,
    DateOnly? LastSoldDate, int DaysSinceLastSale, decimal UnitsSoldPeriod, StockVelocityTier Tier);

public sealed record InventoryVelocityReportData(
    int DaysThreshold, int? LocationId, int? CategoryId,
    decimal TotalDeadStockCapital, int DeadStockItemsCount, int FastMoversCount,
    IReadOnlyList<Lookup> Locations, IReadOnlyList<Lookup> Categories,
    IReadOnlyList<InventoryVelocityRow> Items);

public sealed record SalesTimelinePoint(DateOnly Date, decimal SalesRevenue, decimal GrossProfit, int OrdersCount);
public sealed record SalesTimelineReportData(IReadOnlyList<SalesTimelinePoint> Points, int ClosedDaysExcludedCount = 0);

public sealed record RolePermissionMatrixRow(
    string PolicyName, string Title, string Description,
    bool CashierGranted, bool SalesAssociateGranted, bool InventoryViewerGranted);

public sealed record RolePermissionToggle(string RoleName, string PolicyName, bool Granted);
public sealed record RolePermissionsUpdateRequest(List<RolePermissionToggle> Grants);

public enum CustomerSegment
{
    Vip = 0,
    Loyal = 1,
    Regular = 2,
    New = 3,
    AtRisk = 4,
    Dormant = 5,
    NoOrders = 6
}

public sealed record CustomerAnalyticsRow(
    int CustomerId,
    string Name,
    string? Phone,
    int OrderCount,
    decimal TotalSpend,
    decimal? EstimatedProfit,
    decimal AverageOrderValue,
    DateTimeOffset? FirstOrderAt,
    DateTimeOffset? LastOrderAt,
    int? DaysSinceLastOrder,
    decimal CurrentBalance,
    CustomerSegment Segment);

public sealed record CustomerSegmentSummary(
    CustomerSegment Segment,
    string Label,
    int CustomerCount,
    decimal TotalSpend,
    decimal SharePercent);

public sealed record CustomerAnalyticsReport
{
    public DateOnly? StartDate { get; init; }
    public DateOnly? EndDate { get; init; }
    public bool CanSeeProfit { get; init; }
    public int TotalCustomers { get; init; }
    public int ActiveCustomers { get; init; }
    public int RepeatCustomers { get; init; }
    public decimal RepeatBuyerRatePercent { get; init; }
    public decimal NamedCustomerSales { get; init; }
    public decimal WalkInSales { get; init; }
    public int WalkInOrders { get; init; }
    public decimal WalkInSharePercent { get; init; }
    public decimal TotalOutstandingDue { get; init; }
    public decimal AverageCustomerLifetimeValue { get; init; }
    public IReadOnlyList<CustomerSegmentSummary> Segments { get; init; } = [];
    public IReadOnlyList<CustomerAnalyticsRow> Customers { get; init; } = [];
}

public enum MarginQuadrant { Star, CashCow, Opportunity, Laggard }
public enum ProductTrendStatus { Stable = 0, RisingToStar = 1, ImprovingMargin = 2, DecliningVolume = 3, SlippingToLaggard = 4, NewOrInsufficientData = 5 }

public sealed record MarginMatrixRow(
    int ProductId,
    string ProductName,
    string CategoryName,
    decimal UnitsSold,
    decimal TotalRevenue,
    decimal TotalCost,
    decimal TotalProfit,
    decimal MarginPercent,
    MarginQuadrant Quadrant,
    decimal ForecastUnitsSold = 0m,
    decimal ForecastMarginPercent = 0m,
    ProductTrendStatus TrendStatus = ProductTrendStatus.Stable,
    MarginQuadrant? ForecastQuadrant = null,
    float ClusterDistance = 0f)
{
    public string? SupplierName { get; init; }
    public string? Barcode { get; init; }
}

public sealed record MarginMatrixReportData(
    DateOnly StartDate,
    DateOnly EndDate,
    int? LocationId,
    decimal MedianVolume,
    decimal MedianMargin,
    int StarsCount,
    int CashCowsCount,
    int OpportunitiesCount,
    int LaggardsCount,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<MarginMatrixRow> Items,
    bool IsMlPowered = false,
    bool IsFallback = false,
    string AnalysisMode = "ai");

public sealed record SalesTimingBucket(int Sales, int Returns, decimal NetSales);
public sealed record SalesTimingReport(
    ReportRange Range,
    string TimeZone,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<SalesTimingBucket> Weekdays,
    IReadOnlyList<SalesTimingBucket> Hours);

public sealed record OutstandingAccount(int Id, string Name, decimal Balance);
public sealed record OutstandingAccountsReport(PagedResult<OutstandingAccount> Rows, decimal Due, decimal Credit);

public sealed record StockStatementRow(
    DateOnly Date,
    DateTimeOffset OccurredAt,
    string Type,
    string Reference,
    string? ReferenceUrl,
    string LocationName,
    decimal QuantityChange,
    decimal RunningBalance,
    decimal UnitCost,
    decimal ValueChange,
    string? Notes);

public sealed record StockStatement(
    int ProductId,
    string ProductName,
    string? Sku,
    string Unit,
    int? LocationId,
    string? LocationName,
    ReportRange Range,
    decimal OpeningQuantity,
    decimal InQuantity,
    decimal OutQuantity,
    decimal ClosingQuantity,
    decimal CurrentCostPrice,
    decimal ClosingValue,
    IReadOnlyList<StockStatementRow> Rows,
    int TotalCount,
    int CurrentPage,
    IReadOnlyList<Lookup> AvailableProducts,
    IReadOnlyList<Lookup> AvailableLocations);

public sealed record ServicingReportTechnicianRow(
    int TechnicianId,
    string TechnicianName,
    string LocationName,
    decimal CommissionRate,
    int DaysWorked,
    decimal TotalServicing,
    decimal TotalCost,
    decimal TotalProfit,
    decimal TechnicianCut,
    decimal ShopProfit);

public sealed record ServicingReportData(
    DateOnly StartDate,
    DateOnly EndDate,
    int? LocationId,
    int? TechnicianId,
    string? Search,
    MobileServicingSummaryDto Summary,
    IReadOnlyList<Lookup> Locations,
    IReadOnlyList<TechnicianDto> Technicians,
    IReadOnlyList<ServicingReportTechnicianRow> TechnicianSummaries,
    IReadOnlyList<MobileServicingEntryDto> Entries);

public sealed record DeliveryMarginOrderDto(
    int ClearingEntryId, int SaleId, string SaleNumber, DateOnly BusinessDate, DateOnly SettledDate,
    string StockLocationName, string? CustomerName, string? DeliveryCourier, string? TrackingNumber,
    decimal CodAmount, decimal DeliveryCharged, decimal? ActualDeliveryCost, decimal? Margin,
    bool PaidViaCourierExpense, bool IsProportionalAllocation);

public sealed record DeliveryMarginCourierSummaryDto(
    string Courier, int OrderCount, int DeductedOrderCount,
    decimal TotalCodAmount, decimal TotalDeliveryCharged, decimal TotalActualCost, decimal TotalMargin);

public sealed record DeliveryMarginMonthSummaryDto(
    DateOnly Month, int OrderCount, int DeductedOrderCount,
    decimal TotalCodAmount, decimal TotalDeliveryCharged, decimal TotalActualCost, decimal TotalMargin);

public sealed record DeliveryMarginReportDto(
    DateOnly StartDate, DateOnly EndDate, int? LocationId,
    IReadOnlyList<DeliveryMarginOrderDto> Orders,
    IReadOnlyList<DeliveryMarginCourierSummaryDto> ByCourier,
    IReadOnlyList<DeliveryMarginMonthSummaryDto> ByMonth,
    decimal TotalDeliveryChargedOnDeductedOrders,
    decimal TotalActualDeliveryCostOnOrders,
    decimal TotalOrderMargin,
    decimal TotalCourierCategoryExpense)
{
    public decimal TotalDeliveryFines { get; init; }
    public decimal TotalCourierReturnExpense { get; init; }
    public int ReturnedOrderCount { get; init; }
    public decimal TotalDeliveryChargedAllOrders { get; init; }
}

public sealed record DateCorrectionCandidate(
    int Id, string RecordType, string DisplayTitle, DateTimeOffset CurrentTimestamp,
    DateOnly BusinessDate, decimal Amount, string? Reference, string? Details);

public sealed record DateCorrectionApplyRequest(
    string RecordType, int? RecordId, List<int>? RecordIds, DateTimeOffset NewTimestamp, string Reason);

public sealed record RecordChangeRow(DateTimeOffset At, string Action, string Reason, string Actor);
public sealed record RecordStockEffect(string Product, decimal Quantity, string Unit);
public sealed record EditableRecord(
    string Kind, int Id, string Name, DateTimeOffset At, int? PartyId, bool Deleted, string Revision,
    IReadOnlyList<Lookup> Parties, IReadOnlyList<RecordChangeRow> History)
{
    public decimal? Total { get; init; }
    public decimal? Paid { get; init; }
    public IReadOnlyList<RecordStockEffect> StockEffects { get; init; } = [];
}

public sealed record EditableRecordActionRequest(int? PartyId, string? NewTimestamp, string Reason, string ExpectedRevision, bool Delete = false);

public sealed record ImportInput(Guid RequestId, string FileName, string Json, int? LocationId = null, DateOnly? Date = null, string Notes = "");
public sealed record ImportStatus(Guid Id, string Kind, string FileName, string Status, string? Message, DateTimeOffset CreatedAt, DateTimeOffset? FinishedAt)
{
    public bool Active => Status is "Queued" or "Processing";
}
public sealed record GenerateBarcodesRequest(List<int> Ids);

public sealed record FinancialMonthValues(
    decimal Sales, decimal Cogs, decimal Expenses, decimal Payroll,
    decimal Delivery, decimal Servicing, decimal StockVariance, decimal CashVariance)
{
    public decimal GrossProfit => Sales - Cogs;
    public decimal NetProfit => GrossProfit + Delivery + Servicing - Expenses - Payroll + StockVariance + CashVariance;
}

public sealed record FinancialMonthRow(DateOnly Month, FinancialMonthValues Actual);

public sealed record FinancialMonthRange(
    DateOnly First, DateOnly Last, DateOnly Today, int? LocationId,
    string LocationName, IReadOnlyList<FinancialMonthRow> Months, bool DeliveryEnabled)
{
    public FinancialMonthValues Actual => new(
        Months.Sum(m => m.Actual.Sales),
        Months.Sum(m => m.Actual.Cogs),
        Months.Sum(m => m.Actual.Expenses),
        Months.Sum(m => m.Actual.Payroll),
        Months.Sum(m => m.Actual.Delivery),
        Months.Sum(m => m.Actual.Servicing),
        Months.Sum(m => m.Actual.StockVariance),
        Months.Sum(m => m.Actual.CashVariance));
}
