using System.ComponentModel;
using System.Runtime.CompilerServices;
using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Helpers;
using JASIntStoreManagement.Maui.Resources.Styles;
using JASIntStoreManagement.Maui.Services;
using MauiReactor.Shapes;

namespace JASIntStoreManagement.Maui.Pages;

internal static class FlyoutRowBuilder
{
    private static readonly ConditionalWeakTable<MauiControls.Border, PropertyChangedEventHandler> s_handlers = new();

    public static VisualNode Build(
        MauiControls.BaseShellItem item,
        string icon,
        string group,
        bool collapsed)
    {
        var isChecked = item.IsChecked;
        var hasGroup = !string.IsNullOrWhiteSpace(group);

        return new MauiReactor.Border
        {
            new MauiReactor.HStack
            {
                new MauiReactor.Label(icon)
                    .FontSize(16)
                    .TextColor(isChecked ? Colors.White : Color.FromArgb("#94A3B8"))
                    .VCenter()
                    .MinimumWidthRequest(22),
                !collapsed
                    ? new MauiReactor.VStack
                    {
                        new MauiReactor.Label(item.Title ?? "")
                            .FontSize(13)
                            .FontAttributes(isChecked ? FontAttributes.Bold : FontAttributes.None)
                            .TextColor(isChecked ? Colors.White : Color.FromArgb("#CBD5E1")),
                        hasGroup
                            ? new MauiReactor.Label(group)
                                .FontSize(10)
                                .TextColor(Color.FromArgb("#64748B"))
                                .IsVisible(!isChecked)
                            : (VisualNode)new MauiReactor.BoxView().HeightRequest(0)
                    }.Spacing(1).VCenter()
                    : (VisualNode)new MauiReactor.BoxView().WidthRequest(0)
            }.Spacing(10)
        }
        .StrokeShape(new RoundRectangle().CornerRadius(10))
        .BackgroundColor(isChecked ? PosColors.Primary : Colors.Transparent)
        .Padding(12, 9)
        .Margin(8, 2)
        .OnLoaded((sender, _) =>
        {
            if (sender is not MauiControls.Border border) return;
            Detach(border, item);

            ApplyHighlight(border, item.IsChecked);

            PropertyChangedEventHandler handler = (_, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) ||
                    e.PropertyName == nameof(MauiControls.BaseShellItem.IsChecked))
                {
                    var next = item.IsChecked;
                    MainThread.BeginInvokeOnMainThread(() => ApplyHighlight(border, next));
                }
            };
            s_handlers.Add(border, handler);
            item.PropertyChanged += handler;
        })
        .OnUnloaded((sender, _) =>
        {
            if (sender is MauiControls.Border border)
            {
                Detach(border, item);
            }
        });
    }

    private static void Detach(MauiControls.Border border, MauiControls.BaseShellItem item)
    {
        if (s_handlers.TryGetValue(border, out var existing))
        {
            item.PropertyChanged -= existing;
            s_handlers.Remove(border);
        }
    }

    private static void ApplyHighlight(MauiControls.Border border, bool isChecked)
    {
        border.BackgroundColor = isChecked ? PosColors.Primary : Colors.Transparent;
        if (border.Content is not MauiControls.HorizontalStackLayout row) return;

        if (row.Children.Count > 0 && row.Children[0] is MauiControls.Label iconLabel)
        {
            iconLabel.TextColor = isChecked ? Colors.White : Color.FromArgb("#94A3B8");
        }

        if (row.Children.Count > 1 && row.Children[1] is MauiControls.VerticalStackLayout textStack)
        {
            if (textStack.Children.Count > 0 && textStack.Children[0] is MauiControls.Label titleLabel)
            {
                titleLabel.TextColor = isChecked ? Colors.White : Color.FromArgb("#CBD5E1");
                titleLabel.FontAttributes = isChecked ? FontAttributes.Bold : FontAttributes.None;
            }
            if (textStack.Children.Count > 1 && textStack.Children[1] is MauiControls.Label groupLabel)
            {
                groupLabel.IsVisible = !isChecked;
            }
        }
    }
}

internal sealed partial class FlyoutFooterBar : HookComponent
{
    [Inject] private readonly PosRealtimeClient _realtime;

    [Prop] private string _accountName = "";
    [Prop] private bool _collapsed;
    [Prop] private Action? _onReconnect;
    [Prop] private Action? _onSignOut;

    public override VisualNode Render()
    {
        var liveState = Hooks.UseLiveState(_realtime);

        return Border(
            VStack(
                PosUi.Pill(
                    liveState == RealtimeConnectionState.Connected
                        ? (_collapsed ? "●" : "● Live Sync")
                        : (_collapsed ? "○" : $"○ {liveState}"),
                    liveState == RealtimeConnectionState.Connected ? Color.FromArgb("#064E3B") : PosColors.DarkNavActive,
                    liveState == RealtimeConnectionState.Connected ? Color.FromArgb("#6EE7B7") : Color.FromArgb("#94A3B8"))
                    .OnClickableTap(() => _onReconnect?.Invoke()),

                !_collapsed
                    ? Label($"Signed in: {_accountName}")
                        .FontSize(11)
                        .TextColor(Color.FromArgb("#64748B"))
                    : (VisualNode)BoxView().HeightRequest(0),

                !_collapsed
                    ? PosUi.SecondaryButton("Sign Out", () => _onSignOut?.Invoke())
                    : (VisualNode)BoxView().HeightRequest(0)
            ).Spacing(8).Padding(12, 10, 12, 16)
        ).BackgroundColor(PosColors.DarkNav);
    }
}
