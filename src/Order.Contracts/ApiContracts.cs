namespace Order.Contracts;

public static class OrderStatuses
{
    public const string Pending = "Pending";
    public const string Preparing = "Preparing";
    public const string Ready = "Ready";
    public const string Cancelled = "Cancelled";

    public static readonly string[] All = [Pending, Preparing, Ready, Cancelled];
}

public sealed record MenuItemDto(
    int Id,
    string Name,
    string Category,
    string Description,
    decimal Price);

public sealed record OrderItemRequest(int MenuItemId, int Quantity);

public sealed record CreateOrderRequest(
    string CustomerName,
    List<OrderItemRequest>? Items);

public sealed record OrderDetailResponseDto(
    int MenuItemId,
    string MenuItemName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

public sealed record OrderResponseDto(
    int Id,
    string CustomerName,
    List<OrderDetailResponseDto> Items,
    decimal TotalAmount,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record OrderCreatedResponseDto(
    int Id,
    string CustomerName,
    List<OrderDetailResponseDto> Items,
    decimal TotalAmount,
    string Status,
    DateTimeOffset CreatedAt,
    int EstimatedPreparationMinutes,
    string KitchenNote,
    string KitchenService);

public sealed record OrderStatusResponseDto(
    int OrderId,
    string Status,
    DateTimeOffset UpdatedAt);

public sealed record UpdateOrderStatusRequest(string Status);

public sealed record ApiError(string Code, string Message);
