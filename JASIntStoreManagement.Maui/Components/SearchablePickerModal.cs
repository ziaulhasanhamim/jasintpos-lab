using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;

namespace JASIntStoreManagement.Maui.Components;

public sealed partial class SearchablePickerModal : HookComponent
{
    [Param] private readonly IParameter<PosAppSession> _session;

    [Prop] private string _title = "Select Option";
    [Prop] private IReadOnlyList<PickerOption> _staticItems = [];
    [Prop] private int? _selectedId;
    [Prop] private Action<PickerOption?>? _onSelect;
    [Prop] private Action? _onClose;
    [Prop] private bool _allowClear;
    [Prop] private string _clearLabel = "All / None";
    [Prop] private string _searchPlaceholder = "Search by name, phone, or code…";
    [Prop] private Func<string, int, int, CancellationToken, Task<PagedResult<PickerOption>>>? _loadPageAsync;
    [Prop] private string? _createButtonLabel;
    [Prop] private Action? _onCreateRequested;
    [Prop] private int _pageSize = 12;
    [Prop] private bool _isCompact;

    public override VisualNode Render()
    {
        var isCompact = _isCompact || _session.Value.IsCompact;
        var (search, setSearch) = UseState("");
        var (page, setPage) = UseState(1);
        var (loading, setLoading) = UseState(_loadPageAsync is not null);
        var (error, setError) = UseState<string?>(null);
        var (pagedResult, setPagedResult) = UseState<PagedResult<PickerOption>?>(null);

        var (staticSlice, setStaticSlice) = UseState<(IReadOnlyList<PickerOption> Items, int Total)>((_staticItems.Take(_pageSize).ToArray(), _staticItems.Count));

        UseEffect(() =>
        {
            if (_loadPageAsync is null)
            {
                var cts = new CancellationTokenSource();
                _ = FilterStaticAsync(_staticItems, search, page, _pageSize, setStaticSlice, cts.Token);
                return () => cts.Cancel();
            }
            var remoteCts = new CancellationTokenSource();
            _ = FetchPageAsync(_loadPageAsync, search, page, _pageSize, setPagedResult, setLoading, setError, remoteCts.Token);
            return () => remoteCts.Cancel();
        }, search, page, _loadPageAsync is not null, _staticItems.Count);

        var (visibleItems, totalCount) = _loadPageAsync is not null
            ? (pagedResult?.Items ?? [], pagedResult?.Pagination.Total ?? 0)
            : staticSlice;

        return PosUi.ModalOverlay(
            VStack(
                Grid("Auto", "*,Auto",
                    PosUi.SearchInput(search, v =>
                    {
                        setSearch(v);
                        setPage(1);
                    }, _searchPlaceholder).GridColumn(0),

                    !string.IsNullOrWhiteSpace(_createButtonLabel) && _onCreateRequested is not null
                        ? PosUi.PrimaryButton(_createButtonLabel, _onCreateRequested, bg: PosColors.Success)
                            .GridColumn(1).Margin(8, 0, 0, 0)
                        : BoxView().WidthRequest(0).GridColumn(1)
                ),

                _allowClear
                    ? PosUi.ChipButton(_clearLabel, _selectedId is null, () =>
                    {
                        _onSelect?.Invoke(null);
                        _onClose?.Invoke();
                    }).HStart()
                    : BoxView().HeightRequest(0),

                error is not null
                    ? PosUi.Banner(error, isError: true, () => setError(null))
                    : BoxView().HeightRequest(0),

                loading && visibleItems.Count == 0
                    ? PosUi.LoadingBox("Searching records…")
                    : visibleItems.Count == 0
                        ? PosUi.EmptyCard("No matching options", "Try another search keyword or create a new entry.")
                        : VStack(
                            visibleItems.Select(opt => RenderOptionRow(opt, _selectedId == opt.Id)).ToArray()
                          ).Spacing(8),

                totalCount > _pageSize
                    ? PosUi.PaginationBar(page, _pageSize, totalCount, setPage, isCompact: isCompact)
                    : BoxView().HeightRequest(0)
            ).Spacing(10),
            () => _onClose?.Invoke(),
            title: _title,
            isCompact: isCompact);
    }

    private VisualNode RenderOptionRow(PickerOption opt, bool isSelected) =>
        PosUi.ClickableCard(
            Grid("Auto", "*,Auto,Auto",
                VStack(
                    Label(opt.Title)
                        .FontSize(14)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary),
                    !string.IsNullOrWhiteSpace(opt.Subtitle)
                        ? Label(opt.Subtitle)
                            .FontSize(12)
                            .TextColor(PosColors.TextSecondary)
                        : BoxView().HeightRequest(0)
                ).Spacing(2).GridColumn(0),

                !string.IsNullOrWhiteSpace(opt.BadgeText)
                    ? PosUi.Pill(
                        opt.BadgeText,
                        opt.BadgeBackground ?? PosColors.SurfaceMuted,
                        opt.BadgeForeground ?? PosColors.TextSecondary)
                        .VCenter().GridColumn(1).Margin(8, 0)
                    : BoxView().WidthRequest(0).GridColumn(1),

                isSelected
                    ? Label("✓").FontSize(15).FontAttributes(FontAttributes.Bold).TextColor(PosColors.Primary).VCenter().GridColumn(2)
                    : BoxView().WidthRequest(0).GridColumn(2)
            ),
            () =>
            {
                _onSelect?.Invoke(opt);
                _onClose?.Invoke();
            },
            padding: new Thickness(12, 10),
            background: isSelected ? PosColors.PrimarySoft : PosColors.Surface,
            stroke: isSelected ? PosColors.Primary : PosColors.Border
        );

    private static async Task FilterStaticAsync(
        IReadOnlyList<PickerOption> staticItems,
        string search,
        int page,
        int pageSize,
        Action<(IReadOnlyList<PickerOption> Items, int Total)> setSlice,
        CancellationToken ct)
    {
        var result = await Task.Run(() =>
        {
            var term = search.Trim();
            var filtered = string.IsNullOrEmpty(term)
                ? staticItems
                : staticItems.Where(o =>
                    o.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(o.Subtitle) && o.Subtitle.Contains(term, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(o.BadgeText) && o.BadgeText.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    .ToArray();
            var totalPages = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)pageSize));
            var safePage = Math.Clamp(page, 1, totalPages);
            return (Items: (IReadOnlyList<PickerOption>)filtered.Skip((safePage - 1) * pageSize).Take(pageSize).ToArray(), Total: filtered.Count);
        }, ct);

        if (!ct.IsCancellationRequested)
        {
            setSlice(result);
        }
    }

    private static async Task FetchPageAsync(
        Func<string, int, int, CancellationToken, Task<PagedResult<PickerOption>>> loadPageAsync,
        string search,
        int page,
        int pageSize,
        Action<PagedResult<PickerOption>?> setPagedResult,
        Action<bool> setLoading,
        Action<string?> setError,
        CancellationToken ct)
    {
        setLoading(true);
        setError(null);
        try
        {
            await Task.Delay(120, ct);
            var res = await loadPageAsync(search, page, pageSize, ct);
            if (!ct.IsCancellationRequested)
            {
                setPagedResult(res);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) setError(ex.Message);
        }
        finally
        {
            if (!ct.IsCancellationRequested) setLoading(false);
        }
    }
}
