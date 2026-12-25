using JASIntStoreManagement.Maui.Models;
using JASIntStoreManagement.Maui.Pages;

namespace JASIntStoreManagement.Maui.Helpers;

/// <summary>
/// Shared Shell navigation helper that keeps top-level tab/flyout switches instant (animate: false)
/// and pushes secondary modules cleanly on mobile when using the 5-tab bottom navigation bar.
/// </summary>
public static class PosNavigation
{
    public static async Task GoToModuleAsync(
        MauiControls.Shell? shell,
        IParameter<PosAppSession>? session,
        string key,
        string? subTab = null)
    {
        if (shell is null || string.IsNullOrWhiteSpace(key)) return;

        if (session is not null && !string.IsNullOrWhiteSpace(subTab))
        {
            session.Set(s =>
            {
                if (key == "finance") s.PendingFinanceTab = subTab;
                else if (key == "admin") s.PendingAdminTab = subTab;
                else if (key == "reports") s.PendingReportKey = subTab;
            });
        }

        try
        {
            if (session is null || session.Value.PrimaryRoutes.Contains(key))
            {
                await shell.GoToAsync($"//{key}", animate: false);
                return;
            }

            Task push = key switch
            {
                "overview" => shell.GoToAsync<DashboardPage>(),
                "pos" => shell.GoToAsync<PosPage>(),
                "catalog" => shell.GoToAsync<CatalogPage>(),
                "receiving" => shell.GoToAsync<ReceivingPage>(),
                "stockops" => shell.GoToAsync<StockOperationsPage>(),
                "finance" => shell.GoToAsync<Pages.FinancePage>(),
                "parties" => shell.GoToAsync<PartiesPage>(),
                "reports" => shell.GoToAsync<ReportsPage>(),
                "admin" => shell.GoToAsync<AdminPage>(),
                _ => shell.GoToAsync<AccountPage>()
            };
            await push;
        }
        catch
        {
            // Ignore navigation races during sign-out or layout mode transitions.
        }
    }
}
