using Microsoft.AspNetCore.SignalR;

namespace NotificationService.Hubs;

public sealed class OrderHub : Hub
{
    public Task WatchOrder(int orderId)
    {
        if (orderId <= 0)
        {
            throw new HubException("Ma don hang khong hop le.");
        }

        return Groups.AddToGroupAsync(Context.ConnectionId, OrderGroups.ForOrder(orderId));
    }

    public Task UnwatchOrder(int orderId)
    {
        if (orderId <= 0)
        {
            throw new HubException("Ma don hang khong hop le.");
        }

        return Groups.RemoveFromGroupAsync(Context.ConnectionId, OrderGroups.ForOrder(orderId));
    }
}

public static class OrderGroups
{
    public static string ForOrder(int orderId) => $"order:{orderId}";
}
