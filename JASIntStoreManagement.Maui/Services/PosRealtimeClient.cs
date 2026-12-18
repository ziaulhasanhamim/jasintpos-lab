using JASIntStoreManagement.Maui.Models;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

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
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private HubConnection? _connection;
    private CancellationTokenSource? _retryLoopCts;
    private bool _stayConnected;
    private int _currentLocationId;

    public RealtimeConnectionState State { get; private set; } = RealtimeConnectionState.Disconnected;
    public string? LastError { get; private set; }
    public string? ActiveTransport { get; private set; }
    public DateTimeOffset? LastConnectedAt { get; private set; }
    public IReadOnlyList<string> RecentEvents { get; private set; } = [];

    public event Action<RealtimeConnectionState>? StateChanged;
    public event Action<PosStockUpdatedEvent>? StockUpdated;
    public event Action<PosSaleChangedEvent>? SaleChanged;
    public event Action<PosCashDrawerUpdatedEvent>? CashDrawerUpdated;
    public event Action<PosDraftsChangedEvent>? DraftsChanged;
    public event Action<PosCatalogChangedEvent>? CatalogChanged;
    public event Action<PosDeliveryClearedEvent>? DeliveryCleared;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        _stayConnected = true;
        CancelRetryLoop();

        await _lifecycleLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await DisposeConnectionAsync().ConfigureAwait(false);
            SetState(RealtimeConnectionState.Connecting, null, null);

            var hubUrl = $"{api.BaseUrl.TrimEnd('/')}/hubs/pos";
            var cookieHeader = api.GetCookieHeaderFor(api.BaseUrl);

            // Attempt preferred transports first (WebSockets -> SSE -> LongPolling), then fallback
            // to SSE/LongPolling and pure LongPolling if proxies/Cloudflare reject WebSockets.
            (string Name, HttpTransportType Transports)[] attempts =
            [
                ("Auto (WebSockets)", HttpTransportType.WebSockets | HttpTransportType.ServerSentEvents | HttpTransportType.LongPolling),
                ("SSE / LongPolling", HttpTransportType.ServerSentEvents | HttpTransportType.LongPolling),
                ("LongPolling", HttpTransportType.LongPolling)
            ];

            Exception? lastException = null;
            foreach (var (transportName, transports) in attempts)
            {
                if (ct.IsCancellationRequested || !_stayConnected) return;

                var candidate = BuildConnection(hubUrl, transports, cookieHeader);
                try
                {
                    await candidate.StartAsync(ct).ConfigureAwait(false);
                    _connection = candidate;
                    LastConnectedAt = DateTimeOffset.UtcNow;
                    SetState(RealtimeConnectionState.Connected, null, transportName);
                    RecordEvent($"Connected via {transportName}");
                    if (_currentLocationId > 0)
                    {
                        await TryJoinLocationAsync(_currentLocationId).ConfigureAwait(false);
                    }
                    return;
                }
                catch (Exception ex)
                {
                    lastException = ex;
                    try { await candidate.DisposeAsync().ConfigureAwait(false); } catch { }
                }
            }

            var message = FormatError(lastException);
            SetState(RealtimeConnectionState.Disconnected, message, null);
            RecordEvent($"Connect failed: {message}");
            if (_stayConnected)
            {
                StartRetryLoop();
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private HubConnection BuildConnection(string hubUrl, HttpTransportType transports, string cookieHeader)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.Transports = transports;
                options.Cookies = api.Cookies;
                options.CloseTimeout = TimeSpan.FromSeconds(10);
                options.Headers.TryAdd("X-Tunnel-Skip-AntiPhishing-Page", "true");
                options.Headers.TryAdd("User-Agent", "JASPosMaui/1.0");
                if (!string.IsNullOrWhiteSpace(cookieHeader))
                {
                    options.Headers.TryAdd("Cookie", cookieHeader);
                }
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
            .AddJsonProtocol(options =>
            {
                options.PayloadSerializerOptions = api.SerializerOptions;
            })
            .WithAutomaticReconnect([
                TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(20),
                TimeSpan.FromSeconds(30)
            ])
            .Build();

        connection.KeepAliveInterval = TimeSpan.FromSeconds(15);
        connection.ServerTimeout = TimeSpan.FromSeconds(60);

        connection.On<PosStockUpdatedEvent>("StockUpdated", evt =>
        {
            RecordEvent($"Stock updated ({evt.ProductIds.Length} items)");
            DispatchToUi(() => StockUpdated?.Invoke(evt));
        });
        connection.On<PosSaleChangedEvent>("SaleChanged", evt =>
        {
            RecordEvent($"Sale #{evt.SaleId} {evt.Action}");
            DispatchToUi(() => SaleChanged?.Invoke(evt));
        });
        connection.On<PosCashDrawerUpdatedEvent>("CashDrawerUpdated", evt =>
        {
            RecordEvent($"Drawer #{evt.LocationId}: {evt.Reason}");
            DispatchToUi(() => CashDrawerUpdated?.Invoke(evt));
        });
        connection.On<PosDraftsChangedEvent>("DraftsChanged", evt =>
        {
            RecordEvent("Drafts synced");
            DispatchToUi(() => DraftsChanged?.Invoke(evt));
        });
        connection.On<PosCatalogChangedEvent>("CatalogChanged", evt =>
        {
            RecordEvent($"Catalog {evt.Action}");
            DispatchToUi(() => CatalogChanged?.Invoke(evt));
        });
        connection.On<PosDeliveryClearedEvent>("DeliveryCleared", evt =>
        {
            RecordEvent($"Delivery cleared (#{evt.LocationId})");
            DispatchToUi(() => DeliveryCleared?.Invoke(evt));
        });

        connection.Reconnecting += err =>
        {
            SetState(RealtimeConnectionState.Reconnecting, err is null ? "Reconnecting…" : FormatError(err), ActiveTransport);
            return Task.CompletedTask;
        };
        connection.Reconnected += async _ =>
        {
            LastConnectedAt = DateTimeOffset.UtcNow;
            SetState(RealtimeConnectionState.Connected, null, ActiveTransport);
            RecordEvent("Reconnected to live hub");
            if (_currentLocationId > 0)
            {
                await TryJoinLocationAsync(_currentLocationId).ConfigureAwait(false);
            }
        };
        connection.Closed += err =>
        {
            var reason = err is null ? "Connection closed" : FormatError(err);
            SetState(RealtimeConnectionState.Disconnected, reason, null);
            if (_stayConnected)
            {
                StartRetryLoop();
            }
            return Task.CompletedTask;
        };

        return connection;
    }

    public async Task JoinLocationAsync(int locationId)
    {
        if (locationId <= 0 || locationId == _currentLocationId) return;
        var prev = _currentLocationId;
        _currentLocationId = locationId;
        if (_connection?.State != HubConnectionState.Connected) return;

        try
        {
            if (prev > 0) await _connection.InvokeAsync("LeaveLocation", prev).ConfigureAwait(false);
            await _connection.InvokeAsync("JoinLocation", locationId).ConfigureAwait(false);
        }
        catch
        {
            // Ignore transient group update failures.
        }
    }

    public async Task DisconnectAsync()
    {
        _stayConnected = false;
        CancelRetryLoop();

        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await DisposeConnectionAsync().ConfigureAwait(false);
            SetState(RealtimeConnectionState.Disconnected, null, null);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private async Task DisposeConnectionAsync()
    {
        var conn = Interlocked.Exchange(ref _connection, null);
        if (conn is not null)
        {
            try
            {
                await conn.StopAsync().ConfigureAwait(false);
                await conn.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown errors.
            }
        }
    }

    private void StartRetryLoop()
    {
        CancelRetryLoop();
        var cts = new CancellationTokenSource();
        _retryLoopCts = cts;
        _ = Task.Run(async () =>
        {
            int[] delaysSec = [5, 10, 20, 30];
            for (var i = 0; _stayConnected && !cts.IsCancellationRequested; i++)
            {
                var delay = delaysSec[Math.Min(i, delaysSec.Length - 1)];
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(delay), cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (!_stayConnected || cts.IsCancellationRequested || State == RealtimeConnectionState.Connected)
                {
                    return;
                }

                await ConnectAsync(cts.Token).ConfigureAwait(false);
                if (State == RealtimeConnectionState.Connected)
                {
                    return;
                }
            }
        }, cts.Token);
    }

    private void CancelRetryLoop()
    {
        var old = Interlocked.Exchange(ref _retryLoopCts, null);
        if (old is not null)
        {
            try
            {
                old.Cancel();
                old.Dispose();
            }
            catch
            {
                // Ignore.
            }
        }
    }

    private async Task TryJoinLocationAsync(int locationId)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try
        {
            await _connection.InvokeAsync("JoinLocation", locationId).ConfigureAwait(false);
        }
        catch
        {
            // Ignore.
        }
    }

    private void SetState(RealtimeConnectionState state, string? error, string? transport)
    {
        State = state;
        LastError = error;
        ActiveTransport = transport;
        DispatchToUi(() => StateChanged?.Invoke(state));
    }

    private void RecordEvent(string line)
    {
        var stamp = $"{DateTime.Now:HH:mm:ss} · {line}";
        RecentEvents = new[] { stamp }.Concat(RecentEvents).Take(8).ToArray();
    }

    private static string FormatError(Exception? ex)
    {
        if (ex is null) return "Disconnected";
        var msg = ex.InnerException is not null ? $"{ex.Message} ({ex.InnerException.Message})" : ex.Message;
        return msg.Length > 180 ? msg[..180] + "…" : msg;
    }

    private static void DispatchToUi(Action action)
    {
        try
        {
            if (MainThread.IsMainThread)
            {
                action();
            }
            else
            {
                MainThread.BeginInvokeOnMainThread(action);
            }
        }
        catch
        {
            action();
        }
    }

    public ValueTask DisposeAsync() => new(DisconnectAsync());
}
