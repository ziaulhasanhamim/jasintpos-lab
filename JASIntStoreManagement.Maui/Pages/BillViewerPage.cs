using JASIntStoreManagement.Maui.Components;
using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Resources.Styles;

namespace JASIntStoreManagement.Maui.Pages;

/// <summary>
/// Full-page invoice and thermal bill viewer pushed onto MauiReactor's Shell / Navigation stack.
/// Reads navigation payload from [Param] IParameter&lt;BillNavigationArgs&gt;.
/// </summary>
public sealed partial class BillViewerPage : HookComponent
{
    [Param] private readonly IParameter<BillNavigationArgs> _billArgs;
    [Param] private readonly IParameter<PosAppSession> _session;

    public override VisualNode Render()
    {
        var args = _billArgs.Value;
        var isCompact = _session.Value.IsCompact;
        var currency = !string.IsNullOrWhiteSpace(args.Currency)
            ? args.Currency
            : (_session.Value.User?.CurrencyCode ?? "BDT");

        var page = ContentPage(
            new BillViewerModal()
                .BillId(args.BillId)
                .Currency(currency)
                .InitialFormat(args.InitialFormat)
                .IsCompact(isCompact)
                .EmbeddedInPage(true)
                .OnVoided(updated => args.OnVoided?.Invoke(updated))
                .OnExchange(args.OnExchange is null
                    ? null
                    : bill =>
                    {
                        args.OnExchange(bill);
                        _ = ClosePageAsync();
                    })
                .OnClose(() => _ = ClosePageAsync())
        )
        .Title($"Invoice #{args.BillId}")
        .BackgroundColor(PosColors.Background);
        page.SetProperty(MauiControls.Shell.TabBarIsVisibleProperty, false);
        return page;
    }

    private async Task ClosePageAsync()
    {
        if (Navigation is { NavigationStack.Count: > 1 })
        {
            await Navigation.PopAsync();
            return;
        }
        if (CurrentShell is not null)
        {
            await CurrentShell.GoToAsync("..");
        }
    }
}
