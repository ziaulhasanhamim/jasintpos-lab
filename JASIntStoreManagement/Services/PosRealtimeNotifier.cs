using JASIntStoreManagement.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace JASIntStoreManagement.Services;

public interface IPosRealtimeNotifier
{
    Task NotifyStockUpdatedAsync(int? locationId, int[] productIds, CancellationToken ct = default);
    Task NotifySaleChangedAsync(int saleId, int locationId, string action, CancellationToken ct = default);
    Task NotifyCashDrawerUpdatedAsync(int locationId, string reason, CancellationToken ct = default);
    Task NotifyDraftsChangedAsync(int? locationId, CancellationToken ct = default);
    Task NotifyCatalogChangedAsync(int? productId, string action, CancellationToken ct = default);
    Task NotifyDeliveryClearedAsync(int locationId, CancellationToken ct = default);
}

public sealed class NullPosRealtimeNotifier : IPosRealtimeNotifier
{
    public static readonly NullPosRealtimeNotifier Instance = new();
    private NullPosRealtimeNotifier() { }

    public Task NotifyStockUpdatedAsync(int? locationId, int[] productIds, CancellationToken ct = default) => Task.CompletedTask;
    public Task NotifySaleChangedAsync(int saleId, int locationId, string action, CancellationToken ct = default) => Task.CompletedTask;
    public Task NotifyCashDrawerUpdatedAsync(int locationId, string reason, CancellationToken ct = default) => Task.CompletedTask;
    public Task NotifyDraftsChangedAsync(int? locationId, CancellationToken ct = default) => Task.CompletedTask;
    public Task NotifyCatalogChangedAsync(int? productId, string action, CancellationToken ct = default) => Task.CompletedTask;
    public Task NotifyDeliveryClearedAsync(int locationId, CancellationToken ct = default) => Task.CompletedTask;
}

public sealed record PosStockUpdatedEvent(int? LocationId, int[] ProductIds, DateTimeOffset AtUtc);
public sealed record PosSaleChangedEvent(int SaleId, int LocationId, string Action, DateTimeOffset AtUtc);
public sealed record PosCashDrawerUpdatedEvent(int LocationId, string Reason, DateTimeOffset AtUtc);
public sealed record PosDraftsChangedEvent(int? LocationId, DateTimeOffset AtUtc);
public sealed record PosCatalogChangedEvent(int? ProductId, string Action, DateTimeOffset AtUtc);
public sealed record PosDeliveryClearedEvent(int LocationId, DateTimeOffset AtUtc);

public sealed class PosRealtimeNotifier(IHubContext<PosHub> hub, ILogger<PosRealtimeNotifier> logger) : IPosRealtimeNotifier
{
    public Task NotifyStockUpdatedAsync(int? locationId, int[] productIds, CancellationToken ct = default) =>
        SafeSendAsync("StockUpdated", new PosStockUpdatedEvent(locationId, productIds, DateTimeOffset.UtcNow), ct);

    public Task NotifySaleChangedAsync(int saleId, int locationId, string action, CancellationToken ct = default) =>
        SafeSendAsync("SaleChanged", new PosSaleChangedEvent(saleId, locationId, action, DateTimeOffset.UtcNow), ct);

    public Task NotifyCashDrawerUpdatedAsync(int locationId, string reason, CancellationToken ct = default) =>
        SafeSendAsync("CashDrawerUpdated", new PosCashDrawerUpdatedEvent(locationId, reason, DateTimeOffset.UtcNow), ct);

    public Task NotifyDraftsChangedAsync(int? locationId, CancellationToken ct = default) =>
        SafeSendAsync("DraftsChanged", new PosDraftsChangedEvent(locationId, DateTimeOffset.UtcNow), ct);

    public Task NotifyCatalogChangedAsync(int? productId, string action, CancellationToken ct = default) =>
        SafeSendAsync("CatalogChanged", new PosCatalogChangedEvent(productId, action, DateTimeOffset.UtcNow), ct);

    public Task NotifyDeliveryClearedAsync(int locationId, CancellationToken ct = default) =>
        SafeSendAsync("DeliveryCleared", new PosDeliveryClearedEvent(locationId, DateTimeOffset.UtcNow), ct);

    private async Task SafeSendAsync<TPayload>(string method, TPayload payload, CancellationToken ct)
    {
        try
        {
            await hub.Clients.Group(PosHub.AllStoreGroup).SendAsync(method, payload, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Request was cancelled after commit; do not fail caller.
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SignalR broadcast {Method} failed.", method);
        }
    }
}
