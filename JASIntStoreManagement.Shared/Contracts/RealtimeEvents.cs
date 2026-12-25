namespace JASIntStoreManagement.Shared.Contracts;

public sealed record PosStockUpdatedEvent(int? LocationId, int[] ProductIds, DateTimeOffset AtUtc);
public sealed record PosSaleChangedEvent(int SaleId, int LocationId, string Action, DateTimeOffset AtUtc);
public sealed record PosCashDrawerUpdatedEvent(int LocationId, string Reason, DateTimeOffset AtUtc);
public sealed record PosDraftsChangedEvent(int? LocationId, DateTimeOffset AtUtc);
public sealed record PosCatalogChangedEvent(int? ProductId, string Action, DateTimeOffset AtUtc);
public sealed record PosDeliveryClearedEvent(int LocationId, DateTimeOffset AtUtc);
