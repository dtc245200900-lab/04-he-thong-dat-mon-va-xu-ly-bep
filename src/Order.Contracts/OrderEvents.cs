namespace Order.Contracts;

public static class OrderQueues
{
    public const string OrdersCreated = "orders.created";
    public const string OrderStatusChanged = "orders.status.changed";
}

public static class OrderEventNames
{
    public const string OrderCreated = "OrderCreated";
    public const string OrderStatusChanged = "OrderStatusChanged";
}

public sealed record OrderCreatedMessage(int OrderId, DateTimeOffset CreatedAt);

public sealed record OrderStatusChangedMessage(
    int OrderId,
    string CustomerName,
    string OldStatus,
    string NewStatus,
    string Message,
    DateTimeOffset UpdatedAt);
