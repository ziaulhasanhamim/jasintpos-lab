using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace JASIntStoreManagement.Hubs;

[Authorize]
public sealed class PosHub : Hub
{
    public const string AllStoreGroup = "store:all";

    public static string LocationGroup(int locationId) => $"loc:{locationId}";

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, AllStoreGroup);
        await base.OnConnectedAsync();
    }

    public Task JoinLocation(int locationId)
    {
        if (locationId <= 0)
        {
            return Task.CompletedTask;
        }
        return Groups.AddToGroupAsync(Context.ConnectionId, LocationGroup(locationId));
    }

    public Task LeaveLocation(int locationId)
    {
        if (locationId <= 0)
        {
            return Task.CompletedTask;
        }
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, LocationGroup(locationId));
    }
}
