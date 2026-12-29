using System.Collections;
using System.Runtime.CompilerServices;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Pages;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;
using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.DataGrid;
using NativeVirtualizedGrid = Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid;

namespace JASIntStoreManagement.Maui.Components;

internal static class PosShinyWidgets
{
    private static readonly ConditionalWeakTable<DataGrid, DataGridState> s_gridStates = new();
    private static readonly ConditionalWeakTable<NativeVirtualizedGrid, ProductGridState> s_productGridStates = new();

    private sealed class DataGridState
    {
        public bool ColumnsBuilt;
        public object? LastSource;
        public Action<object>? OnSelected;
    }

    private sealed class ProductGridState
    {
        public Action<SalesProduct>? OnSelect;
        public string Currency = "BDT";
        public bool IsCompact;
        public PosCartBadgeTracker? BadgeTracker;
        public object? LastSource;
    }

    public static MauiReactor.ContentView DataGrid<T>(
        IReadOnlyList<T> items,
        Func<IReadOnlyList<DataGridColumn>> buildColumns,
        Action<T>? onRowSelected = null,
        bool isCompact = false,
        string emptyText = "No records found",
        double? heightRequest = null,
        string key = "grid") where T : class
    {
        var view = new MauiReactor.ContentView(host =>
        {
            if (host is null) return;
            if (host.Content is not DataGrid grid)
            {
                grid = new DataGrid
                {
                    Striped = true,
                    Bordered = true,
                    SortMode = DataGridSortMode.Single,
                    ShowColumnHeaders = true,
                    AllowColumnResize = !isCompact,
                    ReadOnly = true
                };
                grid.SelectionChanged += (_, args) =>
                {
                    if (!s_gridStates.TryGetValue(grid, out var st)) return;
                    var selected = args.SelectedItems.Count > 0 ? args.SelectedItems[0] : null;
                    if (selected is not null && st.OnSelected is not null)
                    {
                        grid.SelectedItem = null;
                        st.OnSelected(selected);
                    }
                };
                host.Content = grid;
            }

            if (!s_gridStates.TryGetValue(grid, out var state))
            {
                state = new DataGridState();
                s_gridStates.Add(grid, state);
            }

            if (!state.ColumnsBuilt)
            {
                state.ColumnsBuilt = true;
                grid.Columns.Clear();
                foreach (var col in buildColumns())
                {
                    grid.Columns.Add(col);
                }
            }

            grid.Dense = isCompact;
            grid.HorizontalScroll = isCompact;
            grid.EmptyText = emptyText;
            grid.SelectionMode = onRowSelected is not null
                ? DataGridSelectionMode.Single
                : DataGridSelectionMode.None;
            state.OnSelected = onRowSelected is not null
                ? obj => { if (obj is T typed) onRowSelected(typed); }
                : null;

            if (!ReferenceEquals(state.LastSource, items))
            {
                state.LastSource = items;
                grid.ItemsSource = (IEnumerable)items;
            }
        });

        view.Key = key;
        if (heightRequest.HasValue)
        {
            view.HeightRequest(heightRequest.Value);
        }
        return view;
    }

    public static VisualNode ProductVirtualizedGrid(
        IReadOnlyList<SalesProduct> products,
        PosCartBadgeTracker badgeTracker,
        string currency,
        bool isCompact,
        Action<SalesProduct> onSelect)
    {
        var view = new MauiReactor.ContentView(host =>
        {
            if (host is null) return;
            if (host.Content is not NativeVirtualizedGrid grid)
            {
                grid = new NativeVirtualizedGrid
                {
                    PortraitColumnCount = 2,
                    LandscapeColumnCount = isCompact ? 3 : 4,
                    ColumnCount = isCompact ? 2 : 3,
                    CellPadding = new Thickness(4),
                    ItemSpacing = 0
                };

                var state = new ProductGridState
                {
                    OnSelect = onSelect,
                    Currency = currency,
                    IsCompact = isCompact,
                    BadgeTracker = badgeTracker
                };
                s_productGridStates.Add(grid, state);

                grid.ItemTemplate = new DataTemplate(() => CreateProductCell(state));
                host.Content = grid;
            }

            if (s_productGridStates.TryGetValue(grid, out var st))
            {
                st.OnSelect = onSelect;
                st.Currency = currency;
                st.IsCompact = isCompact;
                st.BadgeTracker = badgeTracker;

                grid.ColumnCount = isCompact ? 2 : 3;
                grid.LandscapeColumnCount = isCompact ? 3 : 4;

                if (!ReferenceEquals(st.LastSource, products))
                {
                    st.LastSource = products;
                    grid.ItemsSource = products;
                }
            }
        });

        view.Key = isCompact ? "pos-vgrid-compact" : "pos-vgrid-desktop";
        return view;
    }

    private static MauiControls.View CreateProductCell(ProductGridState state)
    {
        var stockLabel = new MauiControls.Label
        {
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(6, 2),
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Center
        };

        var badgeLabel = new MauiControls.Label
        {
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            BackgroundColor = PosColors.Primary,
            Padding = new Thickness(6, 2),
            VerticalOptions = LayoutOptions.Center,
            IsVisible = false
        };

        var header = new MauiControls.Grid
        {
            ColumnDefinitions =
            {
                new MauiControls.ColumnDefinition(GridLength.Star),
                new MauiControls.ColumnDefinition(GridLength.Auto)
            }
        };
        header.Add(stockLabel, 0, 0);
        header.Add(badgeLabel, 1, 0);

        var nameLabel = new MauiControls.Label
        {
            FontSize = state.IsCompact ? 13 : 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = PosColors.TextPrimary,
            MaxLines = 2,
            LineBreakMode = LineBreakMode.TailTruncation,
            Margin = new Thickness(0, 4, 0, 0)
        };

        var skuLabel = new MauiControls.Label
        {
            FontSize = 11,
            TextColor = PosColors.TextMuted,
            LineBreakMode = LineBreakMode.TailTruncation,
            VerticalOptions = LayoutOptions.Center
        };

        var priceLabel = new MauiControls.Label
        {
            FontSize = state.IsCompact ? 13 : 14,
            FontAttributes = FontAttributes.Bold,
            TextColor = PosColors.Primary,
            VerticalOptions = LayoutOptions.Center
        };

        var footer = new MauiControls.Grid
        {
            ColumnDefinitions =
            {
                new MauiControls.ColumnDefinition(GridLength.Star),
                new MauiControls.ColumnDefinition(GridLength.Auto)
            },
            Margin = new Thickness(0, 4, 0, 0)
        };
        footer.Add(skuLabel, 0, 0);
        footer.Add(priceLabel, 1, 0);

        var root = new MauiControls.Grid
        {
            RowDefinitions =
            {
                new MauiControls.RowDefinition(GridLength.Auto),
                new MauiControls.RowDefinition(GridLength.Star),
                new MauiControls.RowDefinition(GridLength.Auto)
            }
        };
        root.Add(header, 0, 0);
        root.Add(nameLabel, 0, 1);
        root.Add(footer, 0, 2);

        var border = new MauiControls.Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Stroke = PosColors.Border,
            StrokeThickness = 1,
            BackgroundColor = PosColors.Surface,
            Padding = new Thickness(10, 8),
            HeightRequest = state.IsCompact ? 98 : 108,
            Content = root
        };

        var tap = new MauiControls.TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            if (border.BindingContext is SalesProduct product)
            {
                state.OnSelect?.Invoke(product);
            }
        };
        border.GestureRecognizers.Add(tap);

        border.BindingContextChanged += (_, _) =>
        {
            if (border.BindingContext is not SalesProduct item)
            {
                state.BadgeTracker?.Unbind(border);
                return;
            }

            var outOfStock = !item.IsNonStocked && item.Available <= 0;
            stockLabel.Text = item.IsNonStocked ? "Service" : $"{item.Available:0.##} {item.Unit}";
            stockLabel.TextColor = outOfStock ? PosColors.DangerText : PosColors.TextSecondary;
            stockLabel.BackgroundColor = outOfStock ? PosColors.DangerSoft : PosColors.SurfaceMuted;

            nameLabel.Text = item.Name;
            nameLabel.FontSize = state.IsCompact ? 13 : 14;
            nameLabel.TextColor = PosColors.TextPrimary;

            skuLabel.Text = string.IsNullOrWhiteSpace(item.Barcode) ? $"#{item.Id}" : item.Barcode;
            skuLabel.TextColor = PosColors.TextMuted;

            priceLabel.Text = PosFormat.Money(item.Price, state.Currency);
            priceLabel.FontSize = state.IsCompact ? 13 : 14;
            priceLabel.TextColor = PosColors.Primary;

            border.HeightRequest = state.IsCompact ? 98 : 108;

            state.BadgeTracker?.Bind(border, item.Id, qty =>
            {
                var active = qty > 0m;
                border.BackgroundColor = active ? PosColors.PrimarySoft : PosColors.Surface;
                border.Stroke = active ? PosColors.PrimaryBorder : PosColors.Border;
                badgeLabel.IsVisible = active;
                if (active) badgeLabel.Text = $"×{qty:0.##}";
            });
        };

        border.Unloaded += (_, _) => state.BadgeTracker?.Unbind(border);
        return border;
    }

    public static ShinyAvatar UserAvatar(string name, RealtimeConnectionState liveState, double size = 40) =>
        new ShinyAvatar()
            .Name(string.IsNullOrWhiteSpace(name) ? "User" : name)
            .Size(size)
            .ColorFromName(true)
            .Status(liveState switch
            {
                RealtimeConnectionState.Connected => AvatarStatus.Online,
                RealtimeConnectionState.Connecting or RealtimeConnectionState.Reconnecting => AvatarStatus.Away,
                _ => AvatarStatus.Offline
            });

    public static ShinyAvatar PartyAvatar(string name, double size = 36) =>
        new ShinyAvatar()
            .Name(string.IsNullOrWhiteSpace(name) ? "?" : name)
            .Size(size)
            .ColorFromName(true);

    public static MauiReactor.Grid StockHealthGauge(double percent, string label, double size = 110)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        var arcColor = clamped >= 80
            ? PosColors.Success
            : clamped >= 50
                ? PosColors.Warning
                : PosColors.Danger;

        return new MauiReactor.Grid
        {
            new ShinyGauge()
                .Minimum(0)
                .Maximum(100)
                .Value(clamped)
                .SweepAngle(240)
                .TrackThickness(10)
                .TrackColor(PosColors.SurfaceMuted)
                .ShowValueArc(true)
                .ValueArcColor(arcColor)
                .ShowTicks(false)
                .ShowTickLabels(false)
                .SweepOnLoad(true)
                .HeightRequest(size)
                .WidthRequest(size),

            new MauiReactor.VStack
            {
                new MauiReactor.Label($"{clamped:0}%")
                    .FontSize(18)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextPrimary)
                    .HCenter(),
                new MauiReactor.Label(label)
                    .FontSize(9)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextMuted)
                    .HCenter()
            }
            .Spacing(0)
            .HCenter()
            .VCenter()
        }
        .HeightRequest(size)
        .WidthRequest(size);
    }

    public static VisualNode ProductBarcode(string code, double height = 64) =>
        new MauiReactor.Border(
            new MauiReactor.VStack
            {
                new ShinyBarcodeView()
                    .Value(code)
                    .Format(Shiny.Controls.Barcodes.BarcodeFormat.Code128)
                    .PixelWidth(420)
                    .PixelHeight(120)
                    .MarginPixels(8)
                    .ForegroundColor(Colors.Black)
                    .BackgroundColor(Colors.White)
                    .HeightRequest(height)
                    .HFill(),
                new MauiReactor.Label(code)
                    .FontSize(11)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(Color.FromArgb("#0F172A"))
                    .HCenter()
            }
            .Spacing(4)
        )
        .StrokeShape(new MauiReactor.Shapes.RoundRectangle().CornerRadius(10))
        .Stroke(PosColors.Border)
        .StrokeThickness(1)
        .BackgroundColor(Colors.White)
        .Padding(10, 8);
}
