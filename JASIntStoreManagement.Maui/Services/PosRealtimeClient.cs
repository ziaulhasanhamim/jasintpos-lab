using JASIntStoreManagement.Maui.Models;
using Microsoft.AspNetCore.SignalR.Client;

namespace JASIntStoreManagement.Maui.Services;

public enum RealtimeConnectionState
{
    Disconnected,
    Connecting,
    Reconnecting,
    Connected
}

public sealed class PosRealtimeClient(PosApiClient api) : IAsyncDisposable
{
    private HubConnection? _connection;
    private int _currentLocationId;

    public RealtimeConnectionState State { get; private set; } = RealtimeConnectionState.Disconnected;
    public string? LastError { get; private set; }

    public event Action<RealtimeConnectionState>? StateChanged;
    public event Action<PosStockUpdatedEvent>? StockUpdated;
    public event Action<PosSaleChangedEvent>? SaleChanged;
    public event Action<PosCashDrawerUpdatedEvent>? CashDrawerUpdated;
    public event Action<PosDraftsChangedEvent>? DraftsChanged;
    public event Action<PosCatalogChangedEvent>? CatalogChanged;
    public event Action<PosDeliveryClearedEvent>? DeliveryCleared;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        await DisconnectAsync();

        SetState(RealtimeConnectionState.Connecting, null);
        try
        {
            var hubUrl = $"{api.BaseUrl.TrimEnd('/')}/hubs/pos";
            var connection = new HubConnectionBuilder()
                .WithUrl(hubUrl, options =>
                {
                    options.Cookies = api.Cookies;
                    options.Headers.TryAdd("X-Tunnel-Skip-AntiPhishing-Page", "true");
                    options.Headers.TryAdd("User-Agent", "JASPosMaui/1.0");
#if DEBUG
                    options.HttpMessageHandlerFactory = handler =>
                    {
                        if (handler is HttpClientHandler clientHandler)
                        {
                            clientHandler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
                        }
                        return handler;
                    };
#endif
                })
                .WithAutomaticReconnect([
                    TimeSpan.FromSeconds(2),
                    TimeSpan.FromSeconds(5),
                    TimeSpan.FromSeconds(10),
                    TimeSpan.FromSeconds(30)
                ])
                .Build();

            connection.On<PosStockUpdatedEvent>("StockUpdated", evt => StockUpdated?.Invoke(evt));
            connection.On<PosSaleChangedEvent>("SaleChanged", evt => SaleChanged?.Invoke(evt));
            connection.On<PosCashDrawerUpdatedEvent>("CashDrawerUpdated", evt => CashDrawerUpdated?.Invoke(evt));
            connection.On<PosDraftsChangedEvent>("DraftsChanged", evt => DraftsChanged?.Invoke(evt));
            connection.On<PosCatalogChangedEvent>("CatalogChanged", evt => CatalogChanged?.Invoke(evt));
            connection.On<PosDeliveryClearedEvent>("DeliveryCleared", evt => DeliveryCleared?.Invoke(evt));

            connection.Reconnecting += err =>
            {
                SetState(RealtimeConnectionState.Reconnecting, err?.Message);
                return Task.CompletedTask;
            };
            connection.Reconnected += async _ =>
            {
                SetState(RealtimeConnectionState.Connected, null);
                if (_currentLocationId > 0)
                {
                    await TryJoinLocationAsync(_currentLocationId);
                }
            };
            connection.Closed += err =>
            {
                SetState(RealtimeConnectionState.Disconnected, err?.Message);
                return Task.CompletedTask;
            };

            _connection = connection;
            await connection.StartAsync(ct);
            SetState(RealtimeConnectionState.Connected, null);
            if (_currentLocationId > 0)
            {
                await TryJoinLocationAsync(_currentLocationId);
            }
        }
        catch (Exception ex)
        {
            SetState(RealtimeConnectionState.Disconnected, ex.Message);
        }
    }

    public async Task JoinLocationAsync(int locationId)
    {
        if (locationId <= 0 || locationId == _currentLocationId) return;
        var prev = _currentLocationId;
        _currentLocationId = locationId;
        if (_connection?.State != HubConnectionState.Connected) return;

        try
        {
            if (prev > 0) await _connection.InvokeAsync("LeaveLocation", prev);
            await _connection.InvokeAsync("JoinLocation", locationId);
        }
        catch
        {
            // Ignore transient group update failures.
        }
    }

    public async Task DisconnectAsync()
    {
        var conn = Interlocked.Exchange(ref _connection, null);
        if (conn is not null)
        {
            try
            {
                await conn.StopAsync();
                await conn.DisposeAsync();
            }
            catch
            {
                // Ignore shutdown errors.
            }
        }
        SetState(RealtimeConnectionState.Disconnected, null);
    }

    private async Task TryJoinLocationAsync(int locationId)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try
        {
            await _connection.InvokeAsync("JoinLocation", locationId);
        }
        catch
        {
            // Ignore.
        }
    }

    private void SetState(RealtimeConnectionState state, string? error)
    {
        State = state;
        LastError = error;
        StateChanged?.Invoke(state);
    }

    public ValueTask DisposeAsync() => new(DisconnectAsync());
}
