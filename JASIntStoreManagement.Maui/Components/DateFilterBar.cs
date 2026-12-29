using JASIntStoreManagement.Maui.Resources.Styles;

namespace JASIntStoreManagement.Maui.Components;

public static class DateFilterBar
{
    public static VisualNode Render(
        string period,
        DateOnly? customStart,
        DateOnly? customEnd,
        Action<string, DateOnly?, DateOnly?> onRangeChanged,
        bool allowAllTime = false)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var effectiveStart = customStart ?? today;
        var effectiveEnd = customEnd ?? today;

        var presets = new MauiReactor.HStack
        {
            PosUi.ChipButton("Today", period == "today", () => onRangeChanged("today", null, null)),
            PosUi.ChipButton("Yesterday", period == "yesterday", () => onRangeChanged("yesterday", today.AddDays(-1), today.AddDays(-1))),
            PosUi.ChipButton("7 Days", period == "week", () => onRangeChanged("week", null, null)),
            PosUi.ChipButton("This Month", period == "month", () => onRangeChanged("month", null, null)),
            PosUi.ChipButton("Custom Range", period == "custom", () => onRangeChanged("custom", effectiveStart, effectiveEnd), PosColors.Info)
        }.Spacing(6);

        if (allowAllTime)
        {
            presets.Add(PosUi.ChipButton("All Dates", period == "all", () => onRangeChanged("all", null, null)));
        }

        var stack = new MauiReactor.VStack
        {
            new MauiReactor.ScrollView(presets).Orientation(ScrollOrientation.Horizontal)
        }.Spacing(8);

        if (period == "custom")
        {
            stack.Add(new ShinyFlex
            {
                PosUi.DatePickerField("From", effectiveStart, next => onRangeChanged("custom", next, effectiveEnd < next ? next : effectiveEnd))
                    .Margin(0, 0, 8, 6),
                PosUi.DatePickerField("To", effectiveEnd, next => onRangeChanged("custom", effectiveStart > next ? next : effectiveStart, next))
                    .Margin(0, 0, 8, 6),
                PosUi.SecondaryButton("Clear", () => onRangeChanged("today", null, null))
                    .Margin(0, 0, 0, 6)
            }.Wrap(FlexWrap.Wrap));
        }

        return stack;
    }
}
