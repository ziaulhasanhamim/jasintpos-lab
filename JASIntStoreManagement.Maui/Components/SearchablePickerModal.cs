using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;

namespace JASIntStoreManagement.Maui.Components;

public sealed class SearchablePickerModal(
    string title,
    IReadOnlyList<PickerOption> staticItems,
    int? selectedId,
    Action<PickerOption?> onSelect,
    Action onClose,
    bool allowClear = false,
    string clearLabel = "All / None",
    string searchPlaceholder = "Search by name, phone, or code…",
    Func<string, int, int, CancellationToken, Task<PagedResult<PickerOption>>>? loadPageAsync = null,
    string? createButtonLabel = null,
    Action? onCreateRequested = null,
    int pageSize = 12) : HookComponent
{
    public override VisualNode Render()
    {
        var (search, setSearch) = UseState("");
        var (page, setPage) = UseState(1);
        var (loading, setLoading) = UseState(loadPageAsync is not null);
        var (error, setError) = UseState<string?>(null);
        var (pagedResult, setPagedResult) = UseState<PagedResult<PickerOption>?>(null);

        var (staticSlice, setStaticSlice) = UseState<(IReadOnlyList<PickerOption> Items, int Total)>((staticItems.Take(pageSize).ToArray(), staticItems.Count));

        UseEffect(() =>
        {
            if (loadPageAsync is null)
            {
                var cts = new CancellationTokenSource();
                _ = FilterStaticAsync(staticItems, search, page, pageSize, setStaticSlice, cts.Token);
                return () => cts.Cancel();
            }
            var remoteCts = new CancellationTokenSource();
            _ = FetchPageAsync(loadPageAsync, search, page, pageSize, setPagedResult, setLoading, setError, remoteCts.Token);
            return () => remoteCts.Cancel();
        }, search, page, loadPageAsync is not null, staticItems.Count);

        var (visibleItems, totalCount) = loadPageAsync is not null
            ? (pagedResult?.Items ?? [], pagedResult?.Pagination.Total ?? 0)
            : staticSlice;

        return PosUi.ModalOverlay(
            VStack(
                Grid("Auto", "*,Auto",
                    PosUi.SearchInput(search, v =>
                    {
                        setSearch(v);
                        setPage(1);
                    }, searchPlaceholder).GridColumn(0),

                    !string.IsNullOrWhiteSpace(createButtonLabel) && onCreateRequested is not null
                        ? PosUi.PrimaryButton(createButtonLabel, onCreateRequested, bg: PosColors.Success)
                            .GridColumn(1).Margin(8, 0, 0, 0)
                        : BoxView().WidthRequest(0).GridColumn(1)
                ),

                allowClear
                    ? PosUi.ChipButton(clearLabel, selectedId is null, () =>
                    {
                        onSelect(null);
                        onClose();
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
                            visibleItems.Select(opt => RenderOptionRow(opt, selectedId == opt.Id)).ToArray()
                          ).Spacing(8),

                totalCount > pageSize
                    ? PosUi.PaginationBar(page, pageSize, totalCount, setPage)
                    : BoxView().HeightRequest(0)
            ).Spacing(10),
            onClose,
            title: title);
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
                onSelect(opt);
                onClose();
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
