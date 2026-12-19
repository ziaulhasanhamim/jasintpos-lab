using JASIntStoreManagement.Maui.Services;

namespace JASIntStoreManagement.Maui.Models;

/// <summary>
/// Shared reactive session and cross-page navigation context managed via MauiReactor's [Param] / IParameter&lt;T&gt;.
/// </summary>
public sealed class PosAppSession
{
    public AuthUserResponse? User { get; set; }
    public bool IsCompact { get; set; }
    public bool SidebarCollapsed { get; set; }
    public RealtimeConnectionState LiveState { get; set; } = RealtimeConnectionState.Disconnected;
    public int ThemeTick { get; set; }

    // Cross-page navigation handoff targets (set before GoToAsync, consumed by target page)
    public string? PendingFinanceTab { get; set; }
    public string? PendingAdminTab { get; set; }
    public string? PendingReportKey { get; set; }
    public string? PendingDashboardTab { get; set; }

    public Action<AuthUserResponse>? OnUserRefreshed { get; set; }
    public Action? OnSignedOut { get; set; }

    /// <summary>
    /// Top-level Shell routes active in the current desktop Flyout or mobile TabBar.
    /// Routes outside this set are pushed onto the active navigation stack on mobile.
    /// </summary>
    public HashSet<string> PrimaryRoutes { get; set; } = [];
}

/// <summary>
/// Parameter payload passed when navigating to BillViewerPage via MauiReactor Shell / Navigation.
/// </summary>
public sealed class BillNavigationArgs
{
    public int BillId { get; set; }
    public string Currency { get; set; } = "BDT";
    public string InitialFormat { get; set; } = "a4";
    public Action<SaleBill>? OnVoided { get; set; }
    public Action<SaleBill>? OnExchange { get; set; }
}
