using System.Runtime.CompilerServices;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Resources.Styles;
using MauiReactor.Shapes;
using Microsoft.Maui.Platform.Skia;
using MauiReactor;

namespace JASIntStoreManagement.Maui.Components;

public static class PosUi
{
    private static readonly ConditionalWeakTable<MauiControls.VisualElement, object> s_animatedOnce = new();
    private static readonly ConditionalWeakTable<MauiControls.VisualElement, string> s_contextMenuKey = new();
    private static readonly object s_marker = new();

    public static MauiReactor.ContentPage HostPage(VisualNode content, string title, bool isCompact, bool showNavBarOnDesktop = false)
    {
        var page = new MauiReactor.ContentPage(content)
            .Title(title)
            .BackgroundColor(PosColors.Background);
        page.SetProperty(MauiControls.Shell.NavBarIsVisibleProperty, isCompact || showNavBarOnDesktop);
        return page;
    }

    public static MauiReactor.Border Card(
        VisualNode child,
        Thickness? padding = null,
        Color? background = null,
        Color? stroke = null,
        double cornerRadius = 14) =>
        new MauiReactor.Border(child)
            .StrokeShape(new RoundRectangle().CornerRadius(cornerRadius))
            .Stroke(stroke ?? PosColors.Border)
            .StrokeThickness(1)
            .BackgroundColor(background ?? PosColors.Surface)
            .Padding(padding ?? new Thickness(16));

    public static T AnimateEnter<T>(this T node, double slideY = 8, uint durationMs = 170) where T : MauiReactor.IVisualElement =>
        (T)node.OnLoaded((sender, args) =>
        {
            if (sender is MauiControls.VisualElement ve && s_animatedOnce.TryAdd(ve, s_marker))
            {
                ve.Opacity = 0;
                ve.TranslationY = slideY;
                _ = Task.WhenAll(
                    ve.FadeToAsync(1, durationMs, Easing.CubicOut),
                    ve.TranslateToAsync(0, 0, durationMs, Easing.CubicOut));
            }
        });

    public static T WithContextMenu<T>(this T node, params PosContextAction[] actions) where T : MauiReactor.IVisualElement
    {
        if (actions.Length == 0) return node;
        var sig = string.Join("|", actions.Select(a => $"{a.Label}:{a.Enabled}:{a.IsSeparator}"));
        return (T)node.OnLoaded((sender, _) =>
        {
            if (sender is not MauiControls.VisualElement ve) return;
            if (s_contextMenuKey.TryGetValue(ve, out var existing) && string.Equals(existing, sig, StringComparison.Ordinal))
            {
                return;
            }
            s_contextMenuKey.Remove(ve);
            s_contextMenuKey.Add(ve, sig);
            var flyout = new MauiControls.MenuFlyout();
            foreach (var action in actions)
            {
                if (action.IsSeparator)
                {
                    flyout.Add(new MauiControls.MenuFlyoutSeparator());
                    continue;
                }
                var item = new MauiControls.MenuFlyoutItem { Text = action.Label, IsEnabled = action.Enabled };
                var handler = action.Handler;
                if (handler is not null)
                {
                    item.Clicked += (_, _) => handler();
                }
                flyout.Add(item);
            }
            MauiControls.FlyoutBase.SetContextFlyout(ve, flyout);
        });
    }

    public static MauiReactor.Border ClickableCard(
        VisualNode child,
        Action onTap,
        Thickness? padding = null,
        Color? background = null,
        Color? stroke = null,
        double cornerRadius = 14) =>
        Card(child, padding, background, stroke, cornerRadius)
            .OnClickableTap(onTap);

    public static ShinyPillView Pill(
        string text,
        Color background,
        Color foreground,
        Color? border = null,
        double fontSize = 11) =>
        new ShinyPillView()
            .Text(text)
            .PillColor(background)
            .PillTextColor(foreground)
            .PillBorderColor(border ?? Colors.Transparent)
            .FontSize(fontSize)
            .FontAttributes(FontAttributes.Bold)
            .CornerRadius(999)
            .VStart();

    public static MauiReactor.Border ChipButton(
        string text,
        bool selected,
        Action onTap,
        Color? activeColor = null)
    {
        var accent = activeColor ?? PosColors.Primary;
        return new MauiReactor.Border(
            new MauiReactor.Label(text)
                .FontSize(12)
                .FontAttributes(selected ? FontAttributes.Bold : FontAttributes.None)
                .TextColor(selected ? Colors.White : PosColors.TextSecondary)
                .VCenter()
        )
        .StrokeShape(new RoundRectangle().CornerRadius(999))
        .Stroke(selected ? accent : PosColors.Border)
        .StrokeThickness(1)
        .BackgroundColor(selected ? accent : PosColors.Surface)
        .Padding(14, 7)
        .OnClickableTap(onTap);
    }

    public static MauiReactor.VStack InputField(
        string label,
        string value,
        Action<string> onTextChanged,
        string? placeholder = null,
        bool isPassword = false,
        Keyboard? keyboard = null,
        Action? onCompleted = null) =>
        new MauiReactor.VStack
        {
            new MauiReactor.Label(label)
                .FontSize(12)
                .FontAttributes(FontAttributes.Bold)
                .TextColor(PosColors.TextSecondary),

            new MauiReactor.Border(
                StableEntry(
                    value,
                    onTextChanged,
                    placeholder,
                    isPassword,
                    keyboard ?? Keyboard.Default,
                    onCompleted)
            )
            .StrokeShape(new RoundRectangle().CornerRadius(10))
            .Stroke(PosColors.BorderStrong)
            .StrokeThickness(1)
            .BackgroundColor(PosColors.Surface)
            .Padding(12, 2)
        }
        .Spacing(6);

    public static VisualNode StableEntry(
        string value,
        Action<string> onTextChanged,
        string? placeholder = null,
        bool isPassword = false,
        Keyboard? keyboard = null,
        Action? onCompleted = null,
        Action? onFocused = null,
        double fontSize = 14,
        FontAttributes fontAttributes = FontAttributes.None,
        TextAlignment horizontalTextAlignment = TextAlignment.Start) =>
        new BufferedEntry(
            value,
            onTextChanged,
            placeholder,
            isPassword,
            keyboard ?? Keyboard.Default,
            onCompleted,
            onFocused,
            fontSize,
            fontAttributes,
            horizontalTextAlignment);

    public static MauiReactor.Border SearchInput(
        string value,
        Action<string> onTextChanged,
        string placeholder,
        Action? onCompleted = null) =>
        new MauiReactor.Border(
            new MauiReactor.Grid
            {
                new MauiReactor.Label("⌕")
                    .FontSize(17)
                    .TextColor(PosColors.TextMuted)
                    .VCenter()
                    .GridColumn(0)
                    .Margin(0, 0, 8, 0),

                StableEntry(
                    value,
                    onTextChanged,
                    placeholder,
                    onCompleted: onCompleted)
                    .GridColumn(1),

                new MauiReactor.Label("✕")
                    .FontSize(13)
                    .TextColor(PosColors.TextMuted)
                    .Padding(8, 4)
                    .VCenter()
                    .Opacity(string.IsNullOrEmpty(value) ? 0 : 1)
                    .InputTransparent(string.IsNullOrEmpty(value))
                    .OnClickableTap(() => onTextChanged(""))
                    .GridColumn(2)
            }
            .Rows("Auto")
            .Columns("Auto,*,Auto")
        )
        .StrokeShape(new RoundRectangle().CornerRadius(12))
        .Stroke(PosColors.BorderStrong)
        .StrokeThickness(1)
        .BackgroundColor(PosColors.Surface)
        .Padding(12, 2);

    private sealed class BufferedEntry(
        string value,
        Action<string> onTextChanged,
        string? placeholder,
        bool isPassword,
        Keyboard keyboard,
        Action? onCompleted,
        Action? onFocused,
        double fontSize,
        FontAttributes fontAttributes,
        TextAlignment horizontalTextAlignment) : HookComponent
    {
        private sealed class Holder
        {
            public MauiControls.Entry? Native;
            public string? LastFromUser;
            public string LastSynced = "";
            public Action<string>? OnChanged;
            public Action? OnCompleted;
            public Action? OnFocused;
        }

        public override VisualNode Render()
        {
            var (holder, _) = UseState(new Holder());
            holder.OnChanged = onTextChanged;
            holder.OnCompleted = onCompleted;
            holder.OnFocused = onFocused;

            if (holder.Native is not null && !string.Equals(value, holder.LastSynced, StringComparison.Ordinal))
            {
                holder.LastSynced = value;
                if (!holder.Native.IsFocused || !string.Equals(value, holder.LastFromUser, StringComparison.Ordinal))
                {
                    if (!string.Equals(holder.Native.Text ?? "", value, StringComparison.Ordinal))
                    {
                        holder.Native.Text = value;
                    }
                    holder.LastFromUser = null;
                }
            }

            return new MauiReactor.Entry(entry =>
            {
                if (entry is null || ReferenceEquals(holder.Native, entry)) return;
                holder.Native = entry;
                holder.LastSynced = value;
                SkiaViewProperties.SetShowFrame(entry, false);
                entry.Text = value;
                entry.TextChanged += (_, args) =>
                {
                    var next = args.NewTextValue ?? "";
                    if (string.Equals(next, holder.LastFromUser, StringComparison.Ordinal)) return;
                    holder.LastFromUser = next;
                    holder.LastSynced = next;
                    holder.OnChanged?.Invoke(next);
                };
                entry.Completed += (_, _) => holder.OnCompleted?.Invoke();
                entry.Focused += (_, _) => holder.OnFocused?.Invoke();
            })
            .Placeholder(placeholder ?? "")
            .IsPassword(isPassword)
            .Keyboard(keyboard)
            .TextColor(PosColors.TextPrimary)
            .PlaceholderColor(PosColors.TextMuted)
            .BackgroundColor(Colors.Transparent)
            .FontSize(fontSize)
            .FontAttributes(fontAttributes)
            .HorizontalTextAlignment(horizontalTextAlignment);
        }
    }

    public static MauiReactor.Border Banner(string message, bool isError = true, Action? onDismiss = null) =>
        new MauiReactor.Border(
            new MauiReactor.Grid
            {
                new MauiReactor.Label(message)
                    .FontSize(13)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(isError ? PosColors.DangerText : PosColors.SuccessText)
                    .VCenter()
                    .GridColumn(0),

                onDismiss is null
                    ? new MauiReactor.Label("").GridColumn(1)
                    : new MauiReactor.Label("✕")
                        .FontSize(14)
                        .TextColor(isError ? PosColors.DangerText : PosColors.SuccessText)
                        .Padding(8, 2)
                        .OnClickableTap(onDismiss)
                        .GridColumn(1)
            }
            .Rows("Auto")
            .Columns("*,Auto")
        )
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .Stroke(isError ? PosColors.DangerBorder : PosColors.SuccessBorder)
        .StrokeThickness(1)
        .BackgroundColor(isError ? PosColors.DangerSoft : PosColors.SuccessSoft)
        .Padding(14, 10);

    public static MauiReactor.Border KpiCard(
        string label,
        string value,
        string subtitle,
        string? badge,
        Color accentColor,
        Color accentSoft,
        Action? onTap = null)
    {
        var content = Card(
            new MauiReactor.VStack
            {
                new MauiReactor.Grid
                {
                    new MauiReactor.Label(label)
                        .FontSize(12)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextSecondary)
                        .LineBreakMode(LineBreakMode.TailTruncation)
                        .VCenter()
                        .GridColumn(0),

                    string.IsNullOrWhiteSpace(badge)
                        ? new MauiReactor.BoxView().WidthRequest(0).GridColumn(1)
                        : Pill(badge, accentSoft, accentColor).GridColumn(1).Margin(6, 0, 0, 0)
                }
                .Rows("Auto")
                .Columns("*,Auto"),

                new MauiReactor.Label(value)
                    .FontSize(22)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextPrimary)
                    .LineBreakMode(LineBreakMode.TailTruncation),

                new MauiReactor.Label(subtitle)
                    .FontSize(12)
                    .TextColor(PosColors.TextMuted)
                    .LineBreakMode(LineBreakMode.TailTruncation)
            }
            .Spacing(6)
        );

        return onTap is null ? content : content.OnClickableTap(onTap);
    }

    public static MauiReactor.Button PrimaryButton(string text, Action onClick, bool enabled = true, Color? bg = null) =>
        new MauiReactor.Button(text)
            .OnClicked(onClick)
            .IsEnabled(enabled)
            .BackgroundColor(enabled ? (bg ?? PosColors.Primary) : PosColors.BorderStrong)
            .TextColor(Colors.White)
            .FontAttributes(FontAttributes.Bold)
            .FontSize(14)
            .CornerRadius(10)
            .Padding(16, 10)
            .MinimumHeightRequest(44);

    public static MauiReactor.Button SecondaryButton(string text, Action onClick, bool enabled = true) =>
        new MauiReactor.Button(text)
            .OnClicked(onClick)
            .IsEnabled(enabled)
            .BackgroundColor(PosColors.SurfaceMuted)
            .TextColor(PosColors.TextPrimary)
            .FontAttributes(FontAttributes.Bold)
            .FontSize(13)
            .CornerRadius(10)
            .Padding(14, 9)
            .MinimumHeightRequest(40);

    public static VisualNode LoadingBox(string message = "Loading…") =>
        new MauiReactor.VStack
        {
            new ShinySkeletonView()
                .IsBusy(true)
                .ItemCount(3)
                .ItemHeight(18)
                .ItemSpacing(10)
                .CornerRadius(8)
                .BaseColor(PosColors.SurfaceMuted)
                .ShimmerColor(PosColors.SurfaceHover)
                .ShimmerEnabled(true)
                .HeightRequest(82)
                .HFill()
                .MaximumWidthRequest(460)
                .HCenter(),

            new MauiReactor.Label(message)
                .FontSize(12)
                .TextColor(PosColors.TextSecondary)
                .HCenter()
        }
        .Spacing(10)
        .Padding(4, 12);

    public static VisualNode ModalOverlay(VisualNode dialog, Action onBackdropTap, string? title = null, bool isCompact = false, double maxWidth = 580)
    {
        var modalCard = new MauiReactor.Border(
                new MauiReactor.Grid
                {
                    new MauiReactor.Grid
                    {
                        title is not null
                            ? new MauiReactor.Label(title)
                                .FontSize(isCompact ? 16 : 18)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextPrimary)
                                .LineBreakMode(LineBreakMode.TailTruncation)
                                .VCenter()
                                .GridColumn(0)
                            : new MauiReactor.Label("").GridColumn(0),

                        new MauiReactor.Border(
                            new MauiReactor.Label("✕")
                                .FontSize(14)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.TextSecondary)
                                .HCenter()
                                .VCenter()
                        )
                        .StrokeShape(new RoundRectangle().CornerRadius(999))
                        .BackgroundColor(PosColors.SurfaceMuted)
                        .HeightRequest(32)
                        .WidthRequest(32)
                        .OnClickableTap(onBackdropTap)
                        .GridColumn(1)
                    }
                    .Rows("Auto")
                    .Columns("*,Auto")
                    .GridRow(0)
                    .Margin(0, 0, 0, title is not null ? 10 : 4),

                    new MauiReactor.ScrollView(dialog)
                        .GridRow(1)
                }
                .Rows("Auto,*")
                .Columns("*")
            )
            .StrokeShape(new RoundRectangle().CornerRadius(18))
            .Stroke(PosColors.Border)
            .StrokeThickness(1)
            .BackgroundColor(PosColors.Surface)
            .Padding(isCompact ? 14 : 20)
            .VCenter()
            .AnimateEnter(14, 180);

        if (isCompact)
        {
            modalCard
                .HFill()
                .Margin(10, 14);
        }
        else
        {
            modalCard
                .HCenter()
                .MaximumWidthRequest(maxWidth)
                .MaximumHeightRequest(740)
                .Margin(20, 20);
        }

        return new MauiReactor.Grid
        {
            new ShinyFrostedGlassView()
                .BlurRadius(10)
                .TintColor(Color.FromRgb(15, 23, 42))
                .TintOpacity(0.45)
                .InputTransparent(true),

            new MauiReactor.BoxView()
                .Color(Colors.Transparent)
                .OnTapped(onBackdropTap),

            modalCard
        }
        .Rows("*")
        .Columns("*");
    }

    public static MauiReactor.Border DatePickerField(string label, DateOnly date, Action<DateOnly> onChange)
    {
        var picker = new MauiReactor.DatePicker()
            .Date(date.ToDateTime(TimeOnly.MinValue))
            .Format("yyyy-MM-dd")
            .TextColor(PosColors.TextPrimary)
            .FontSize(13)
            .OnDateSelected((_, args) =>
            {
                if (args.NewDate is DateTime dt)
                {
                    onChange(DateOnly.FromDateTime(dt));
                }
            });
        picker.SetProperty(SkiaViewProperties.ShowFrameProperty, false);

        return new MauiReactor.Border(
            new MauiReactor.VStack
            {
                new MauiReactor.Label(label.ToUpperInvariant())
                    .FontSize(10)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextMuted),
                picker
            }.Spacing(1)
        )
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .Stroke(PosColors.BorderStrong)
        .StrokeThickness(1)
        .BackgroundColor(PosColors.Surface)
        .Padding(10, 4);
    }

    public static MauiReactor.Border EmptyCard(string title, string subtitle) =>
        Card(
            new MauiReactor.VStack
            {
                new MauiReactor.Label(title)
                    .FontSize(15)
                    .FontAttributes(FontAttributes.Bold)
                    .TextColor(PosColors.TextPrimary)
                    .HCenter(),
                new MauiReactor.Label(subtitle)
                    .FontSize(13)
                    .TextColor(PosColors.TextMuted)
                    .HCenter()
            }
            .Spacing(4)
            .Padding(12, 24)
        );

    public static MauiReactor.Border SelectorField(
        string label,
        string value,
        string? subtitle,
        Action onOpen,
        Action? onClear = null,
        bool isActiveFilter = false) =>
        new MauiReactor.Border(
            new MauiReactor.Grid
            {
                new MauiReactor.VStack
                {
                    new MauiReactor.Label(label.ToUpperInvariant())
                        .FontSize(10)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(isActiveFilter ? PosColors.Primary : PosColors.TextMuted),
                    new MauiReactor.Label(value)
                        .FontSize(13)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextPrimary)
                        .LineBreakMode(LineBreakMode.TailTruncation),
                    !string.IsNullOrWhiteSpace(subtitle)
                        ? new MauiReactor.Label(subtitle)
                            .FontSize(11)
                            .TextColor(PosColors.TextSecondary)
                            .LineBreakMode(LineBreakMode.TailTruncation)
                        : new MauiReactor.BoxView().HeightRequest(0)
                }.Spacing(1).VCenter().GridColumn(0),

                onClear is not null
                    ? new MauiReactor.Label("✕")
                        .FontSize(13)
                        .TextColor(PosColors.TextMuted)
                        .Padding(8, 4)
                        .VCenter()
                        .OnClickableTap(onClear)
                        .GridColumn(1)
                    : new MauiReactor.BoxView().WidthRequest(0).GridColumn(1),

                new MauiReactor.Label("▾")
                    .FontSize(14)
                    .TextColor(PosColors.TextSecondary)
                    .VCenter()
                    .Margin(4, 0, 0, 0)
                    .GridColumn(2)
            }.Rows("Auto").Columns("*,Auto,Auto")
        )
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .Stroke(isActiveFilter ? PosColors.PrimaryBorder : PosColors.BorderStrong)
        .StrokeThickness(1)
        .BackgroundColor(isActiveFilter ? PosColors.PrimarySoft : PosColors.Surface)
        .Padding(12, 8)
        .OnClickableTap(onOpen);

    public static MauiReactor.Border PaginationBar(
        int page,
        int pageSize,
        int totalCount,
        Action<int> onPageChanged,
        Action<int>? onPageSizeChanged = null,
        int[]? pageSizeOptions = null,
        bool isCompact = false)
    {
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)Math.Max(1, pageSize)));
        var currentPage = Math.Clamp(page, 1, totalPages);
        var startItem = totalCount == 0 ? 0 : ((currentPage - 1) * pageSize) + 1;
        var endItem = Math.Min(totalCount, currentPage * pageSize);

        var windowRadius = isCompact ? 1 : 2;
        var startWindow = Math.Max(1, currentPage - windowRadius);
        var endWindow = Math.Min(totalPages, startWindow + (windowRadius * 2));
        startWindow = Math.Max(1, endWindow - (windowRadius * 2));
        var pageNumbers = Enumerable.Range(startWindow, Math.Max(1, endWindow - startWindow + 1)).ToArray();
        var sizes = pageSizeOptions ?? [15, 30, 50];

        var sizeRow = new MauiReactor.HStack().Spacing(4);
        if (onPageSizeChanged is not null)
        {
            foreach (var s in sizes)
            {
                var capturedSize = s;
                sizeRow.Add(ChipButton(s.ToString(), pageSize == s, () => onPageSizeChanged(capturedSize)));
            }
        }

        var pageRow = new MauiReactor.HStack().Spacing(4);
        foreach (var p in pageNumbers)
        {
            var capturedPage = p;
            pageRow.Add(ChipButton(p.ToString(), p == currentPage, () => onPageChanged(capturedPage)));
        }

        var infoText = totalCount == 0
            ? "0 items"
            : (isCompact
                ? $"{startItem}–{endItem} of {totalCount} · P{currentPage}/{totalPages}"
                : $"Showing {startItem}–{endItem} of {totalCount} · Page {currentPage} of {totalPages}");

        var controlsRow = new MauiReactor.HStack
        {
            SecondaryButton("‹ Prev", () => onPageChanged(Math.Max(1, currentPage - 1)), currentPage > 1),
            pageRow,
            SecondaryButton("Next ›", () => onPageChanged(Math.Min(totalPages, currentPage + 1)), currentPage < totalPages)
        }.Spacing(6);

        if (isCompact)
        {
            var nextSize = sizes[(Array.IndexOf(sizes, pageSize) + 1) % sizes.Length];
            var compactInfo = totalCount == 0
                ? "0 items"
                : $"{startItem}–{endItem}/{totalCount} · P{currentPage}/{totalPages}";

            return Card(
                new MauiReactor.Grid
                {
                    new MauiReactor.Border(
                        new MauiReactor.Label("‹ Prev")
                            .FontSize(12)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(currentPage > 1 ? PosColors.TextPrimary : PosColors.TextMuted)
                            .VCenter()
                            .HCenter()
                    )
                    .StrokeShape(new RoundRectangle().CornerRadius(8))
                    .Stroke(PosColors.Border)
                    .StrokeThickness(1)
                    .BackgroundColor(PosColors.Surface)
                    .Padding(10, 6)
                    .Opacity(currentPage > 1 ? 1 : 0.45)
                    .OnClickableTap(() => { if (currentPage > 1) onPageChanged(currentPage - 1); })
                    .GridColumn(0),

                    new MauiReactor.HStack
                    {
                        new MauiReactor.Label(compactInfo)
                            .FontSize(11)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(PosColors.TextSecondary)
                            .VCenter(),
                        onPageSizeChanged is not null
                            ? new MauiReactor.Label($"{pageSize}/pg")
                                .FontSize(11)
                                .FontAttributes(FontAttributes.Bold)
                                .TextColor(PosColors.Primary)
                                .BackgroundColor(PosColors.PrimarySoft)
                                .Padding(6, 3)
                                .VCenter()
                                .OnClickableTap(() => onPageSizeChanged(nextSize))
                            : new MauiReactor.BoxView().WidthRequest(0)
                    }.Spacing(6).HCenter().VCenter().GridColumn(1),

                    new MauiReactor.Border(
                        new MauiReactor.Label("Next ›")
                            .FontSize(12)
                            .FontAttributes(FontAttributes.Bold)
                            .TextColor(currentPage < totalPages ? PosColors.TextPrimary : PosColors.TextMuted)
                            .VCenter()
                            .HCenter()
                    )
                    .StrokeShape(new RoundRectangle().CornerRadius(8))
                    .Stroke(PosColors.Border)
                    .StrokeThickness(1)
                    .BackgroundColor(PosColors.Surface)
                    .Padding(10, 6)
                    .Opacity(currentPage < totalPages ? 1 : 0.45)
                    .OnClickableTap(() => { if (currentPage < totalPages) onPageChanged(currentPage + 1); })
                    .GridColumn(2)
                }.Rows("Auto").Columns("Auto,*,Auto"),
                padding: new Thickness(8, 5),
                background: PosColors.SurfaceMuted
            );
        }

        return Card(
            new MauiReactor.Grid
            {
                new MauiReactor.HStack
                {
                    new MauiReactor.Label(infoText)
                        .FontSize(12)
                        .FontAttributes(FontAttributes.Bold)
                        .TextColor(PosColors.TextSecondary)
                        .VCenter(),

                    onPageSizeChanged is not null
                        ? new MauiReactor.HStack
                        {
                            new MauiReactor.Label("Per page:")
                                .FontSize(11)
                                .TextColor(PosColors.TextMuted)
                                .VCenter(),
                            sizeRow
                        }.Spacing(6).Margin(12, 0, 0, 0)
                        : new MauiReactor.BoxView().WidthRequest(0)
                }.Spacing(8).VCenter().GridColumn(0),

                controlsRow.VCenter().GridColumn(1)
            }.Rows("Auto").Columns("*,Auto"),
            padding: new Thickness(12, 8),
            background: PosColors.SurfaceMuted
        );
    }
}

public sealed record PosContextAction(string Label, Action? Handler, bool Enabled = true, bool IsSeparator = false)
{
    public static PosContextAction Separator => new("", null, false, true);
}

public sealed record PickerOption(
    int Id,
    string Title,
    string? Subtitle = null,
    string? BadgeText = null,
    Color? BadgeBackground = null,
    Color? BadgeForeground = null);
