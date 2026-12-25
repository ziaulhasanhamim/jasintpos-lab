using System.ComponentModel;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Services;

namespace JASIntStoreManagement.Maui.Hooks;

/// <summary>
/// Reusable MauiReactor 5 custom hooks for SignalR sync, async cancellation,
/// Shell state tracking, and cross-page navigation handoff.
/// </summary>
public static class PosHooks
{
    /// <summary>
    /// Tracks a monotonic refresh counter backed by a Ref so event handlers never read stale state.
    /// </summary>
    public static (int Tick, Action Refresh) UseRefreshTick(this MauiReactor.Hooks hooks)
    {
        var (tick, setTick) = hooks.UseState(0);
        var refTick = hooks.UseRef(0);
        return (tick, () => setTick(++refTick.Current));
    }

    /// <summary>
    /// Subscribes once to SignalR connection state changes and returns the current state.
    /// </summary>
    public static RealtimeConnectionState UseLiveState(this MauiReactor.Hooks hooks, PosRealtimeClient realtime)
    {
        var (state, setState) = hooks.UseState(realtime.State);
        var lastRef = hooks.UseRef(realtime.State);

        hooks.UseEffect(() =>
        {
            void OnState(RealtimeConnectionState next)
            {
                if (lastRef.Current != next)
                {
                    lastRef.Current = next;
                    setState(next);
                }
            }

            if (lastRef.Current != realtime.State)
            {
                lastRef.Current = realtime.State;
                setState(realtime.State);
            }

            realtime.StateChanged += OnState;
            return () => realtime.StateChanged -= OnState;
        }, []);

        return state;
    }

    /// <summary>
    /// Returns a refresh tick and trigger that automatically increments when selected SignalR events fire.
    /// Subscribes once on mount without re-subscribing on every tick.
    /// </summary>
    public static (int Tick, Action Refresh) UseRealtimeRefresh(
        this MauiReactor.Hooks hooks,
        PosRealtimeClient realtime,
        bool sales = false,
        bool drawer = false,
        bool stock = false,
        bool catalog = false,
        bool delivery = false)
    {
        var (tick, refresh) = hooks.UseRefreshTick();
        var refreshRef = hooks.UseRef(refresh);
        refreshRef.Current = refresh;

        hooks.UseEffect(() =>
        {
            void HandleSale(PosSaleChangedEvent _) => refreshRef.Current?.Invoke();
            void HandleDrawer(PosCashDrawerUpdatedEvent _) => refreshRef.Current?.Invoke();
            void HandleStock(PosStockUpdatedEvent _) => refreshRef.Current?.Invoke();
            void HandleCatalog(PosCatalogChangedEvent _) => refreshRef.Current?.Invoke();
            void HandleDelivery(PosDeliveryClearedEvent _) => refreshRef.Current?.Invoke();

            if (sales) realtime.SaleChanged += HandleSale;
            if (drawer) realtime.CashDrawerUpdated += HandleDrawer;
            if (stock) realtime.StockUpdated += HandleStock;
            if (catalog) realtime.CatalogChanged += HandleCatalog;
            if (delivery) realtime.DeliveryCleared += HandleDelivery;

            return () =>
            {
                if (sales) realtime.SaleChanged -= HandleSale;
                if (drawer) realtime.CashDrawerUpdated -= HandleDrawer;
                if (stock) realtime.StockUpdated -= HandleStock;
                if (catalog) realtime.CatalogChanged -= HandleCatalog;
                if (delivery) realtime.DeliveryCleared -= HandleDelivery;
            };
        }, []);

        return (tick, refresh);
    }

    /// <summary>
    /// Runs an async loader tied to a CancellationTokenSource that cancels on dependency change or unmount.
    /// </summary>
    public static void UseAsyncEffect(this MauiReactor.Hooks hooks, Func<CancellationToken, Task> load, object?[] dependencies)
    {
        hooks.UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = load(cts.Token);
            return () => cts.Cancel();
        }, dependencies!);
    }

    /// <summary>
    /// Runs an async loader tied to a CancellationTokenSource when a single dependency changes.
    /// </summary>
    public static void UseAsyncEffect<T1>(this MauiReactor.Hooks hooks, Func<CancellationToken, Task> load, T1 d1)
    {
        hooks.UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = load(cts.Token);
            return () => cts.Cancel();
        }, d1);
    }

    /// <summary>
    /// Runs an async loader tied to a CancellationTokenSource when either dependency changes.
    /// </summary>
    public static void UseAsyncEffect<T1, T2>(this MauiReactor.Hooks hooks, Func<CancellationToken, Task> load, T1 d1, T2 d2)
    {
        hooks.UseEffect(() =>
        {
            var cts = new CancellationTokenSource();
            _ = load(cts.Token);
            return () => cts.Cancel();
        }, d1, d2);
    }

    /// <summary>
    /// Consumes a one-shot pending tab/report handoff from PosAppSession.
    /// </summary>
    public static void UsePendingTab(
        this MauiReactor.Hooks hooks,
        IParameter<PosAppSession> session,
        Func<PosAppSession, string?> selector,
        Action<PosAppSession> clear,
        Action<string> apply)
    {
        var pending = selector(session.Value);
        hooks.UseEffect(() =>
        {
            if (!string.IsNullOrWhiteSpace(pending))
            {
                clear(session.Value);
                apply(pending);
            }
        }, pending);
    }

    /// <summary>
    /// Reactively tracks BaseShellItem.IsChecked for custom Shell Flyout item templates.
    /// </summary>
    public static bool UseIsChecked(this MauiReactor.Hooks hooks, MauiControls.BaseShellItem? item)
    {
        var (isChecked, setIsChecked) = hooks.UseState(item?.IsChecked ?? false);
        var lastRef = hooks.UseRef(item?.IsChecked ?? false);

        hooks.UseEffect(() =>
        {
            if (item is null)
            {
                if (lastRef.Current)
                {
                    lastRef.Current = false;
                    setIsChecked(false);
                }
                return () => { };
            }

            if (lastRef.Current != item.IsChecked)
            {
                lastRef.Current = item.IsChecked;
                setIsChecked(item.IsChecked);
            }

            void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
            {
                if (string.IsNullOrEmpty(e.PropertyName) ||
                    e.PropertyName == nameof(MauiControls.BaseShellItem.IsChecked))
                {
                    var next = item.IsChecked;
                    if (lastRef.Current != next)
                    {
                        lastRef.Current = next;
                        setIsChecked(next);
                    }
                }
            }

            item.PropertyChanged += OnPropertyChanged;
            return () => item.PropertyChanged -= OnPropertyChanged;
        }, item);

        return isChecked;
    }
}
